#if UNITY_EDITOR
using System;
using System.IO;
using Quark.Asset;
using Quark.V2;
using UnityEngine;

namespace Quark.V2
{
    /// <summary>
    /// 编辑器内调试用的启动宿主（只在 Editor 下编译，不会进入播放器包）。
    /// <para>三种模式：</para>
    /// <list type="bullet">
    /// <item>AssetDatabase：不打包，直接按 v2 分组生成的 dataset 走 v1 的 AssetDatabase 加载，改资源即可见。</item>
    /// <item>LocalBundles：加载 StreamingAssets 下已构建好的 v2 产物（模拟随包发布）。</item>
    /// <item>RemoteUpdate：先跑 v2 的清单校验/下载（可指向本地 http 或 file://），再从持久化目录加载。</item>
    /// </list>
    /// </summary>
    [AddComponentMenu("QuarkAsset/Quark v2 Play Mode Host (Editor Only)")]
    [DisallowMultipleComponent]
    public class QuarkV2PlayModeHost : MonoBehaviour
    {
        /// <summary>
        /// 启动模式
        /// </summary>
        public enum PlayMode
        {
            /// <summary>
            /// 不打包，直接走 AssetDatabase
            /// </summary>
            AssetDatabase = 0,
            /// <summary>
            /// 加载 StreamingAssets 下的构建产物
            /// </summary>
            LocalBundles = 1,
            /// <summary>
            /// 先检查/下载远端资源，再加载持久化目录
            /// </summary>
            RemoteUpdate = 2
        }

        [SerializeField] PlayMode playMode = PlayMode.AssetDatabase;
        [Tooltip("AssetDatabase 模式使用的 dataset（由 QuarkAsset v2 的 Play Mode 页签生成）")]
        [SerializeField] QuarkDataset dataset;
        [Tooltip("StreamingAssets 下的子目录，例如 QuarkAsset")]
        [SerializeField] string streamingRelativePath = "QuarkAsset";
        [Tooltip("RemoteUpdate 模式的远端根地址，例如 http://127.0.0.1:8000/quark/StandaloneWindows64 或 file:///E:/.../ServerData/StandaloneWindows64")]
        [SerializeField] string remoteUrl = string.Empty;
        [Tooltip("清单 AES 密钥；与构建配置一致，不加密则留空")]
        [SerializeField] string aesKey = string.Empty;
        [SerializeField] int retryCount = 3;
        [SerializeField] int maxConcurrentDownloads = 3;
        [SerializeField] bool verifyLocalBundles = true;

        QuarkV2UpdateManager updater;
        bool launchRequested;

        /// <summary>
        /// 当前模式
        /// </summary>
        public PlayMode Mode
        {
            get { return playMode; }
        }

        /// <summary>
        /// 由编辑器的 Play Mode 页签在进入播放前配置
        /// </summary>
        /// <param name="mode">模式</param>
        /// <param name="quarkDataset">AssetDatabase 模式的 dataset</param>
        /// <param name="streamingRelative">StreamingAssets 子目录</param>
        /// <param name="remote">远端地址</param>
        /// <param name="key">清单 AES 密钥</param>
        /// <param name="retry">重试次数</param>
        /// <param name="maxConcurrent">最大并发下载数</param>
        /// <param name="verifyLocal">是否校验本地文件</param>
        public void Configure(PlayMode mode, QuarkDataset quarkDataset, string streamingRelative, string remote, string key, int retry, int maxConcurrent, bool verifyLocal)
        {
            playMode = mode;
            dataset = quarkDataset;
            streamingRelativePath = streamingRelative;
            remoteUrl = remote;
            aesKey = key;
            retryCount = retry;
            maxConcurrentDownloads = maxConcurrent;
            verifyLocalBundles = verifyLocal;
        }

        void Awake()
        {
            DontDestroyOnLoad(gameObject);
        }

        void Start()
        {
            Launch();
        }

        /// <summary>
        /// 执行启动
        /// </summary>
        public void Launch()
        {
            if (launchRequested)
                return;
            launchRequested = true;
            switch (playMode)
            {
                case PlayMode.LocalBundles:
                    LaunchLocalBundles();
                    break;
                case PlayMode.RemoteUpdate:
                    StartRemoteUpdate();
                    break;
                default:
                    LaunchAssetDatabase();
                    break;
            }
        }

        void LaunchAssetDatabase()
        {
            if (dataset == null)
            {
                QuarkUtility.LogError("[QuarkV2] AssetDatabase 模式缺少 dataset：请在 QuarkAsset v2 的 Play Mode 页签点击“Regenerate Dataset”，或在 Inspector 里指定。");
                return;
            }
            QuarkUtility.LogInfo("[QuarkV2] 以 AssetDatabase 模式启动（不打包）");
            QuarkResources.LaunchAssetDatabaseMode(dataset, () =>
            {
                QuarkUtility.LogInfo("[QuarkV2] AssetDatabase 模式启动完成");
            }, error =>
            {
                QuarkUtility.LogError("[QuarkV2] AssetDatabase 模式启动失败：" + error);
            });
        }

        void LaunchLocalBundles()
        {
            var path = Path.Combine(Application.streamingAssetsPath, streamingRelativePath ?? string.Empty);
            QuarkUtility.LogInfo("[QuarkV2] 以 LocalBundles 模式启动：" + path);
            QuarkResources.LaunchAssetBundleMode(path, () =>
            {
                QuarkUtility.LogInfo("[QuarkV2] LocalBundles 模式启动完成");
            }, error =>
            {
                QuarkUtility.LogError("[QuarkV2] LocalBundles 模式启动失败：" + error + "（确认已执行过 Build，且 StreamingAssets 子目录正确）");
            }, aesKey, 0);
        }

        void StartRemoteUpdate()
        {
            var settings = QuarkV2UpdateSettings.CreateDefault();
            settings.RemoteUrl = remoteUrl;
            settings.AesKey = aesKey;
            settings.RetryCount = Mathf.Max(0, retryCount);
            settings.MaxConcurrentDownloads = Mathf.Max(1, maxConcurrentDownloads);
            settings.VerifyLocalBundles = verifyLocalBundles;
            updater = new QuarkV2UpdateManager(settings);
            updater.OnCheckProgress += (phase, progress) =>
            {
                QuarkUtility.LogInfo(string.Format("[QuarkV2] {0} {1:P0}", phase, progress));
            };
            updater.OnCheckCompleted += plan =>
            {
                if (plan == null)
                {
                    QuarkUtility.LogError("[QuarkV2] 更新检查失败，请看上一条错误日志");
                    return;
                }
                QuarkUtility.LogInfo("[QuarkV2] " + plan.GetSummary());
                for (int i = 0; i < plan.Warnings.Count; i++)
                    QuarkUtility.LogWarning("[QuarkV2] " + plan.Warnings[i]);
                if (plan.HasDownload)
                    updater.StartUpdate();
                else
                    LaunchPersistentBundles();
            };
            updater.OnUpdateProgress += progress =>
            {
                QuarkUtility.LogInfo(string.Format("[QuarkV2] 下载 {0}/{1}  {2}  {3:P0}",
                    progress.CompletedCount, progress.TotalCount,
                    QuarkUtility.FormatBytes(progress.DownloadedBytes), progress.Progress));
            };
            updater.OnUpdateCompleted += result =>
            {
                if (result.Success)
                    LaunchPersistentBundles();
                else
                    QuarkUtility.LogError("[QuarkV2] 更新失败：" + result.Error);
            };
            updater.OnError += error => QuarkUtility.LogError("[QuarkV2] " + error);
            QuarkUtility.LogInfo("[QuarkV2] 以 RemoteUpdate 模式启动，远端：" + remoteUrl);
            updater.CheckForUpdates();
        }

        void LaunchPersistentBundles()
        {
            var path = Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME);
            QuarkUtility.LogInfo("[QuarkV2] 从持久化目录加载：" + path);
            QuarkResources.LaunchAssetBundleMode(path, () =>
            {
                QuarkUtility.LogInfo("[QuarkV2] 持久化目录加载完成");
            }, error =>
            {
                QuarkUtility.LogError("[QuarkV2] 持久化目录加载失败：" + error);
            }, aesKey, 0);
        }
    }
}
#endif
