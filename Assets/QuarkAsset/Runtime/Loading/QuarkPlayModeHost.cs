#if UNITY_EDITOR
using System;
using System.IO;
using Quark.Asset;
using UnityEngine;

namespace Quark
{
    /// <summary>
    /// 编辑器内调试用的启动宿主（只在 Editor 下编译，不会进入播放器包）。
    /// <para>三种模式：</para>
    /// <list type="bullet">
    /// <item>AssetDatabase：不打包，直接按  分组生成的 dataset 走 v1 的 AssetDatabase 加载，改资源即可见。</item>
    /// <item>LocalBundles：加载 StreamingAssets 下已构建好的  产物（模拟随包发布）。</item>
    /// <item>RemoteUpdate：先跑  的清单校验/下载（可指向本地 http 或 file://），再从持久化目录加载。</item>
    /// </list>
    /// </summary>
    [AddComponentMenu("QuarkAsset/Quark  Play Mode Host (Editor Only)")]
    [DisallowMultipleComponent]
    public class QuarkPlayModeHost : MonoBehaviour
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
        [Tooltip("AssetDatabase 模式使用的 dataset（由 QuarkAsset 的 Play Mode 页签生成）")]
        [SerializeField] QuarkDataset dataset;
        [Tooltip("StreamingAssets 下的子目录，例如 QuarkAsset")]
        [SerializeField] string streamingRelativePath = "QuarkAsset";
        [Tooltip("RemoteUpdate 模式的远端根地址，例如 http://127.0.0.1:8000/quark/StandaloneWindows64 或 file:///<工程根目录>/ServerData/StandaloneWindows64")]
        [SerializeField] string remoteUrl = string.Empty;
        [Tooltip("清单 AES 密钥；与构建配置一致，不加密则留空")]
        [SerializeField] string aesKey = string.Empty;
        [SerializeField] int retryCount = 3;
        [SerializeField] int maxConcurrentDownloads = 3;
        [SerializeField] bool verifyLocalBundles = true;

        QuarkUpdateManager updater;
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
                QuarkUtility.LogError("[Quark] AssetDatabase 模式缺少 dataset：请在 QuarkAsset 的 Play Mode 页签点击“Regenerate Dataset”，或在 Inspector 里指定。");
                return;
            }
            QuarkUtility.LogInfo("[Quark] 以 AssetDatabase 模式启动（不打包）");
            QuarkResources.LaunchEditorAsync(dataset, () =>
            {
                QuarkUtility.LogInfo("[Quark] AssetDatabase 模式启动完成");
            }, error =>
            {
                QuarkUtility.LogError("[Quark] AssetDatabase 模式启动失败：" + error);
            });
        }

        void LaunchLocalBundles()
        {
            var path = Path.Combine(Application.streamingAssetsPath, streamingRelativePath ?? string.Empty);
            QuarkUtility.LogInfo("[Quark] 以 LocalBundles 模式启动：" + path);
            var options = new QuarkLaunchOptions
            {
                Source = QuarkLaunchSource.StreamingAssets,
                StreamingRoot = path,
                // Play Mode 只查看这份本地构建产物：Remote 标记的 Bundle 也从同一目录读取。
                PersistentRoot = path,
                AesKey = aesKey ?? string.Empty
            };
            QuarkResources.LaunchAsync(options, () =>
            {
                QuarkUtility.LogInfo("[Quark] LocalBundles 模式启动完成");
            }, error =>
            {
                QuarkUtility.LogError("[Quark] LocalBundles 模式启动失败：" + error + "（确认已执行过 Build，且 StreamingAssets 子目录正确）");
            });
        }

        void StartRemoteUpdate()
        {
            var settings = QuarkUpdateSettings.CreateDefault();
            settings.RemoteUrl = remoteUrl;
            settings.PersistentRoot = GetPersistentRoot();
            settings.StreamingBundleRoot = GetStreamingRoot();
            settings.AesKey = aesKey;
            settings.RetryCount = Mathf.Max(0, retryCount);
            settings.MaxConcurrentDownloads = Mathf.Max(1, maxConcurrentDownloads);
            settings.VerifyLocalBundles = verifyLocalBundles;
            updater = new QuarkUpdateManager(settings);
            updater.OnCheckProgress += (phase, progress) =>
            {
                QuarkUtility.LogInfo(string.Format("[Quark] {0} {1:P0}", phase, progress));
            };
            updater.OnCheckCompleted += plan =>
            {
                if (plan == null)
                {
                    QuarkUtility.LogError("[Quark] 更新检查失败，请看上一条错误日志");
                    return;
                }
                QuarkUtility.LogInfo("[Quark] " + plan.GetSummary());
                for (int i = 0; i < plan.Warnings.Count; i++)
                    QuarkUtility.LogWarning("[Quark] " + plan.Warnings[i]);
                //即使没有需要下载的包体，也执行 StartUpdate 以保存/安装本地清单
                //（首次安装且全部为随包资源时同样需要这份持久化清单）。
                updater.StartUpdate();
            };
            updater.OnUpdateProgress += progress =>
            {
                QuarkUtility.LogInfo(string.Format("[Quark] 下载 {0}/{1}  {2}  {3:P0}",
                    progress.CompletedCount, progress.TotalCount,
                    QuarkUtility.FormatBytes(progress.DownloadedBytes), progress.Progress));
            };
            updater.OnUpdateCompleted += result =>
            {
                if (result.Success)
                    LaunchPersistentBundles();
                else
                    QuarkUtility.LogError("[Quark] 更新失败：" + result.Error);
            };
            updater.OnError += error => QuarkUtility.LogError("[Quark] " + error);
            QuarkUtility.LogInfo("[Quark] 以 RemoteUpdate 模式启动，远端：" + remoteUrl);
            updater.CheckForUpdates();
        }

        void LaunchPersistentBundles()
        {
            var persistentRoot = GetPersistentRoot();
            var streamingRoot = GetStreamingRoot();
            var manifest = updater != null ? updater.LocalManifest : null;
            if (manifest == null)
            {
                QuarkUtility.LogError("[Quark] 更新后缺少本地清单，无法启动 AssetBundle 模式");
                return;
            }
            QuarkUtility.LogInfo("[Quark] 加载本地清单：" + persistentRoot + "，随包目录：" + streamingRoot);
            try
            {
                QuarkResources.Launch(manifest, new QuarkLaunchOptions
                {
                    StreamingRoot = streamingRoot,
                    PersistentRoot = persistentRoot,
                    AesKey = aesKey ?? string.Empty
                });
                QuarkUtility.LogInfo("[Quark] 持久化目录加载完成");
            }
            catch (Exception e)
            {
                QuarkUtility.LogError("[Quark] 持久化目录启动失败：" + e.Message);
            }
        }

        string GetStreamingRoot()
        {
            return string.IsNullOrEmpty(streamingRelativePath)
                ? Application.streamingAssetsPath
                : Path.Combine(Application.streamingAssetsPath, streamingRelativePath);
        }

        string GetPersistentRoot()
        {
            return Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME);
        }
    }
}
#endif
