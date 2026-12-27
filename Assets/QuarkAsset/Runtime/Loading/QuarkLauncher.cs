using System;
using System.IO;
using Quark.Asset;
using UnityEngine;

namespace Quark
{
    /// <summary>
    /// QuarkAsset 统一启动器：一个组件完成“检查更新 → 下载 → 校验 → 安装清单 → 启动加载”。
    /// <para>不更新时可直接从 StreamingAssets 或 persistentDataPath 的本地清单启动。</para>
    /// </summary>
    [AddComponentMenu("QuarkAsset/Quark Launcher")]
    [DisallowMultipleComponent]
    public sealed class QuarkLauncher : MonoBehaviour
    {
        public enum LaunchMode
        {
            /// <summary>清单与 Bundle 随包发布在 StreamingAssets 下。</summary>
            StreamingAssets = 0,
            /// <summary>清单在 persistentDataPath 下（通常是之前更新安装的版本）。</summary>
            PersistentDataPath = 1,
            /// <summary>先从远端检查更新并安装，再从本地清单加载。</summary>
            RemoteUpdate = 2,
            /// <summary>仅编辑器：直接读工程资源（需要 QuarkDataset）。</summary>
            AssetDatabase = 3
        }

        [Header("启动")]
        public LaunchMode launchMode = LaunchMode.StreamingAssets;
        public bool autoStart = true;
        [Tooltip("AssetDatabase 模式使用的 dataset（由 Quark Play Mode 页签生成）")]
        public QuarkDataset assetDatabaseDataset;
        [Tooltip("StreamingAssets 下的相对根目录；留空表示 StreamingAssets 根")]
        public string streamingRelativePath = QuarkConstant.SYSTEM_NAME;
        [Tooltip("persistentDataPath 下的相对根目录；留空表示 persistentDataPath 根")]
        public string persistentRelativePath = QuarkConstant.SYSTEM_NAME;
        public string manifestAesKey = string.Empty;
        public ulong encryptionOffset = 0;

        [Header("远端更新（launchMode = RemoteUpdate）")]
        public string remoteUrl = string.Empty;
        [Tooltip("更新检查/下载失败时，回退到随包的 StreamingAssets 版本启动")]
        public bool fallbackToStreamingOnUpdateFailure = true;
        public int retryCount = 3;
        public int timeoutSeconds = 30;
        public int maxConcurrentDownloads = 3;
        public bool verifyLocalBundles = true;
        public bool deleteObsoleteBundles = true;
        public bool deleteBrokenFiles = true;
        public float retryIntervalSeconds = 1f;

        bool launching;
        bool ready;
        QuarkUpdateManager updater;
        string lastError;
        string lastUpdateError;

        /// <summary>启动并加载清单成功。</summary>
        public event Action OnReady;
        /// <summary>最终启动失败；配置或下载错误即使已经回退成功，也保存在 <see cref="LastUpdateError"/>。</summary>
        public event Action<string> OnError;
        public event Action<string, float> OnCheckProgress;
        public event Action<QuarkUpdateProgress> OnUpdateProgress;

        public bool IsReady { get { return ready; } }
        public bool IsBusy { get { return launching; } }
        public string Error { get { return lastError; } }
        public string LastUpdateError { get { return lastUpdateError; } }
        public QuarkUpdateManager Updater { get { return updater; } }

        public string StreamingRoot
        {
            get { return CombineRoot(Application.streamingAssetsPath, streamingRelativePath); }
        }

        public string PersistentRoot
        {
            get { return CombineRoot(Application.persistentDataPath, persistentRelativePath); }
        }

        void Awake()
        {
            if (autoStart)
                Launch();
        }

        /// <summary>
        /// 执行启动；重复调用在启动中或已就绪时会被忽略。
        /// </summary>
        public void Launch()
        {
            if (ready || launching)
                return;
            launching = true;
            lastError = null;
            lastUpdateError = null;
            switch (launchMode)
            {
                case LaunchMode.AssetDatabase:
#if UNITY_EDITOR
                    QuarkResources.LaunchEditorAsync(assetDatabaseDataset, HandleLaunchSuccess, HandleLaunchFailure);
#else
                    HandleLaunchFailure("AssetDatabase 模式只能在编辑器中运行");
#endif
                    break;
                case LaunchMode.PersistentDataPath:
                    QuarkResources.LaunchAsync(CreateLaunchOptions(QuarkLaunchSource.PersistentDataPath),
                        HandleLaunchSuccess, HandleLaunchFailure);
                    break;
                case LaunchMode.RemoteUpdate:
                    StartRemoteUpdate();
                    break;
                default:
                    QuarkResources.LaunchAsync(CreateLaunchOptions(QuarkLaunchSource.StreamingAssets),
                        HandleLaunchSuccess, HandleLaunchFailure);
                    break;
            }
        }

        /// <summary>
        /// 用 Inspector 中的路径、密钥与偏移构建 QuarkResources 的启动参数。
        /// </summary>
        QuarkLaunchOptions CreateLaunchOptions(QuarkLaunchSource source)
        {
            return new QuarkLaunchOptions
            {
                Source = source,
                StreamingRoot = StreamingRoot,
                PersistentRoot = PersistentRoot,
                AesKey = manifestAesKey ?? string.Empty,
                EncryptionOffset = encryptionOffset
            };
        }

        /// <summary>用当前字段构建一份运行时更新配置。</summary>
        public QuarkUpdateSettings CreateUpdateSettings()
        {
            var settings = QuarkUpdateSettings.CreateDefault();
            settings.RemoteUrl = remoteUrl;
            settings.PersistentRoot = PersistentRoot;
            settings.StreamingBundleRoot = StreamingRoot;
            settings.AesKey = manifestAesKey ?? string.Empty;
            settings.RetryCount = Mathf.Max(0, retryCount);
            settings.TimeoutSeconds = Mathf.Max(1, timeoutSeconds);
            settings.MaxConcurrentDownloads = Mathf.Max(1, maxConcurrentDownloads);
            settings.VerifyLocalBundles = verifyLocalBundles;
            settings.DeleteObsoleteBundles = deleteObsoleteBundles;
            settings.DeleteBrokenFiles = deleteBrokenFiles;
            settings.RetryIntervalSeconds = Mathf.Max(0f, retryIntervalSeconds);
            return settings;
        }

        void StartRemoteUpdate()
        {
            if (string.IsNullOrEmpty(remoteUrl))
            {
                HandleUpdateFailure("remoteUrl 未配置");
                return;
            }
            updater = new QuarkUpdateManager(CreateUpdateSettings());
            updater.OnCheckProgress += (phase, progress) =>
            {
                if (OnCheckProgress != null)
                    OnCheckProgress(phase, progress);
            };
            updater.OnError += error =>
            {
                // 终止结果由 OnCheckCompleted(null) / OnUpdateCompleted(false) 处理，避免重复回退。
                lastUpdateError = error;
            };
            updater.OnCheckCompleted += plan =>
            {
                if (plan == null)
                {
                    HandleUpdateFailure(lastUpdateError ?? "更新检查失败");
                    return;
                }
                // 没有下载项时也必须 StartUpdate：它会安装/保存本地清单，并应用过期包体清理。
                updater.StartUpdate();
            };
            updater.OnUpdateProgress += progress =>
            {
                if (OnUpdateProgress != null)
                    OnUpdateProgress(progress);
            };
            updater.OnUpdateCompleted += result =>
            {
                if (result != null && result.Success)
                    LaunchFromInstalledManifest();
                else
                    HandleUpdateFailure(result != null && !string.IsNullOrEmpty(result.Error) ? result.Error : (lastUpdateError ?? "资源更新失败"));
            };
            updater.CheckForUpdates();
        }

        void LaunchFromInstalledManifest()
        {
            var manifest = updater != null ? updater.LocalManifest : null;
            if (manifest == null)
            {
                HandleUpdateFailure("更新成功但本地清单为空");
                return;
            }
            // Remote=true 的包从 PersistentRoot 加载；随包 Local 的包继续从 StreamingRoot 加载。
            try
            {
                QuarkResources.Launch(manifest, CreateLaunchOptions(QuarkLaunchSource.Auto));
                HandleLaunchSuccess();
            }
            catch (Exception e)
            {
                HandleLaunchFailure(e.Message);
            }
        }

        void HandleUpdateFailure(string error)
        {
            lastUpdateError = string.IsNullOrEmpty(error) ? "资源更新失败" : error;
            if (fallbackToStreamingOnUpdateFailure)
            {
                Debug.LogWarning("[QuarkAsset] 更新失败，回退到 StreamingAssets 本地版本：" + lastUpdateError);
                QuarkResources.LaunchAsync(CreateLaunchOptions(QuarkLaunchSource.StreamingAssets),
                    HandleLaunchSuccess,
                    fallbackError => HandleLaunchFailure("更新失败：" + lastUpdateError + "；回退启动失败：" + fallbackError));
                return;
            }
            HandleLaunchFailure(lastUpdateError);
        }

        void HandleLaunchSuccess()
        {
            launching = false;
            ready = true;
            lastError = null;
            if (OnReady != null)
                OnReady();
        }

        void HandleLaunchFailure(string error)
        {
            launching = false;
            ready = false;
            lastError = string.IsNullOrEmpty(error) ? "QuarkAsset 启动失败" : error;
            Debug.LogError("[QuarkAsset] 启动失败：" + lastError);
            if (OnError != null)
                OnError(lastError);
        }

        static string CombineRoot(string basePath, string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
                return basePath;
            return Path.Combine(basePath, relativePath.TrimStart('/', '\\'));
        }
    }
}
