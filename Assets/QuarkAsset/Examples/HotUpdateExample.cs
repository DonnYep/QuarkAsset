using Quark.V2;
using UnityEngine;

namespace Quark.Examples
{
    /// <summary>
    /// QuarkAsset v2 热更新示例；
    /// <para>流程：检查远端清单 → 比对本地清单/本地文件 → 下载差异 → 校验 MD5 → 安装清单。</para>
    /// <para>更新完成后，v1 的 <c>QuarkResources.LaunchAssetBundleMode</c> 可以直接加载 v2 产物
    /// （v2 的清单是 v1 清单的超集）。</para>
    /// </summary>
    public class HotUpdateExample : MonoBehaviour
    {
        [Header("远端资源地址（例如 https://cdn.example.com/quark/Android）")]
        [SerializeField] string remoteUrl = "https://your.cdn.here/quark/Android";

        [Header("清单 AES 密钥（与构建配置一致；不加密则留空）")]
        [SerializeField] string aesKey = string.Empty;

        [Header("启动时自动检查")]
        [SerializeField] bool checkOnStart = true;

        [Header("下载失败重试次数")]
        [SerializeField] int retryCount = 3;

        [Header("最大并发下载数")]
        [SerializeField] int maxConcurrent = 3;

        QuarkV2UpdateManager updater;

        void Start()
        {
            if (checkOnStart)
                CheckAndUpdate();
        }

        /// <summary>
        /// 检查并（如有必要）开始更新
        /// </summary>
        [ContextMenu("Check And Update")]
        public void CheckAndUpdate()
        {
            if (updater != null && updater.State == QuarkV2UpdateState.Downloading)
                return;

            var settings = QuarkV2UpdateSettings.CreateDefault();
            settings.RemoteUrl = remoteUrl;
            settings.AesKey = aesKey;
            settings.RetryCount = retryCount;
            settings.MaxConcurrentDownloads = maxConcurrent;
            //打开本地 MD5 校验：可以发现磁盘损坏或上次下载中断留下的坏文件
            settings.VerifyLocalBundles = true;
            //清单安装后清理远端已下架的旧包体
            settings.DeleteObsoleteBundles = true;

            updater = new QuarkV2UpdateManager(settings);
            updater.OnCheckProgress += OnCheckProgress;
            updater.OnCheckCompleted += OnCheckCompleted;
            updater.OnUpdateProgress += OnUpdateProgress;
            updater.OnUpdateCompleted += OnUpdateCompleted;
            updater.OnError += OnError;
            updater.CheckForUpdates();
        }

        /// <summary>
        /// 取消当前更新
        /// </summary>
        [ContextMenu("Cancel")]
        public void Cancel()
        {
            if (updater != null)
                updater.Cancel();
        }

        void OnCheckProgress(string phase, float progress)
        {
            Debug.Log(string.Format("[QuarkV2] {0} {1:P0}", phase, progress));
        }

        void OnCheckCompleted(QuarkV2UpdatePlan plan)
        {
            if (plan == null)
                return;
            Debug.Log("[QuarkV2] " + plan.GetSummary());
            for (int i = 0; i < plan.Warnings.Count; i++)
                Debug.LogWarning("[QuarkV2] " + plan.Warnings[i]);
            if (plan.HasDownload)
            {
                updater.StartUpdate();
            }
            else
            {
                Debug.Log("[QuarkV2] 资源已是最新");
                OnReady();
            }
        }

        void OnUpdateProgress(QuarkV2UpdateProgress progress)
        {
            Debug.Log(string.Format("[QuarkV2] 下载 {0}/{1}  {2}  {3:P0}",
                progress.CompletedCount, progress.TotalCount,
                QuarkUtility.FormatBytes(progress.DownloadedBytes), progress.Progress));
        }

        void OnUpdateCompleted(QuarkV2UpdateResult result)
        {
            if (result.Success)
            {
                Debug.Log(string.Format("[QuarkV2] 更新完成：{0} 个包体 / {1}，清理 {2} 个过期包体",
                    result.DownloadedCount, QuarkUtility.FormatBytes(result.DownloadedBytes), result.RemovedCount));
                OnReady();
            }
            else
            {
                Debug.LogError("[QuarkV2] 更新失败：" + result.Error);
            }
        }

        void OnReady()
        {
            //此处接游戏启动逻辑；
            //v2 的清单与 v1 一致，可以交给 v1 的 QuarkResources 加载：
            //QuarkResources.LaunchAssetBundleMode(QuarkConstant.DefaultPersistentPath, () => { }, err => { });
        }

        void OnError(string error)
        {
            Debug.LogError("[QuarkV2] " + error);
        }
    }
}
