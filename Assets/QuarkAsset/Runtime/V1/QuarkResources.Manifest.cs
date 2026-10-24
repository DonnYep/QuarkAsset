using Quark.Asset;
using Quark.Manifest;

namespace Quark
{
    public static partial class QuarkResources
    {
        /// <summary>
        /// 下载远程清单；
        /// 清单会保存到默认持久化目录；
        /// </summary>
        /// <param name="url">远程URL</param>
        /// <returns>下载远程清单的操作</returns>
        public static DownloadRemoteManifestOperation DownloadRemoteManifest(string url)
        {
            return DownloadRemoteManifest(url, QuarkConstant.DefaultPersistentPath, null);
        }

        /// <summary>
        /// 下载远程清单（使用AES加密）
        /// </summary>
        /// <param name="url">远程URL</param>
        /// <param name="aesKey">AES加密密钥</param>
        /// <returns>下载远程清单的操作</returns>
        public static DownloadRemoteManifestOperation DownloadRemoteManifest(string url, string aesKey)
        {
            return DownloadRemoteManifest(url, QuarkConstant.DefaultPersistentPath, QuarkUtility.GenerateBytesAESKey(aesKey));
        }

        /// <summary>
        /// 下载远程清单（使用AES加密）
        /// </summary>
        /// <param name="url">远程URL</param>
        /// <param name="aesKeyBytes">AES加密密钥字节数组</param>
        /// <returns>下载远程清单的操作</returns>
        public static DownloadRemoteManifestOperation DownloadRemoteManifest(string url, byte[] aesKeyBytes)
        {
            return DownloadRemoteManifest(url, QuarkConstant.DefaultPersistentPath, aesKeyBytes);
        }

        /// <summary>
        /// 下载远程清单（指定清单的持久化目录）
        /// </summary>
        /// <param name="url">远程URL</param>
        /// <param name="persistentPath">清单保存的本地目录</param>
        /// <param name="aesKeyBytes">AES加密密钥字节数组，可为null</param>
        /// <returns>下载远程清单的操作</returns>
        public static DownloadRemoteManifestOperation DownloadRemoteManifest(string url, string persistentPath, byte[] aesKeyBytes)
        {
            var op = new DownloadRemoteManifestOperation(url, persistentPath, aesKeyBytes ?? new byte[0]);
            QuarkUtility.Unity.CheckCoroutineProvider();
            OperationSystem.StartOperation(op);
            return op;
        }

        /// <summary>
        /// 下载更新资源；
        /// 需要先通过清单校验取得待下载的包体列表；
        /// </summary>
        /// <param name="remoteUrl">远程资源URL</param>
        /// <param name="persistentPath">本地持久化路径</param>
        /// <param name="verifyResult">清单校验结果，其中列出需要下载的包体</param>
        /// <returns>下载更新资源的操作</returns>
        public static DownloadUpdateAssetOperation DownloadUpdateAsset(string remoteUrl, string persistentPath, QuarkManifestVerifyResult verifyResult)
        {
            var op = new DownloadUpdateAssetOperation(remoteUrl, persistentPath, verifyResult);
            QuarkUtility.Unity.CheckCoroutineProvider();
            OperationSystem.StartOperation(op);
            return op;
        }

        /// <summary>
        /// 创建合并清单
        /// 用于增量更新，将本地清单与远程清单合并成一个合并清单
        /// </summary>
        /// <param name="srcManifest">源清单（本地清单）</param>
        /// <param name="diffManifest">差异清单（远程清单）</param>
        /// <returns>合并后的清单</returns>
        public static QuarkMergedManifest CreateMergedManifest(QuarkManifest srcManifest, QuarkManifest diffManifest)
        {
            if (srcManifest == null || diffManifest == null)
                return null;

            QuarkMergedManifest mergedManifest;
            QuarkUtility.Manifest.MergeManifest(srcManifest, diffManifest, out mergedManifest);
            return mergedManifest;
        }

        /// <summary>
        /// 创建合并清单
        /// 用于增量更新，将本地合并清单与远程清单合并成一个新的合并清单
        /// </summary>
        /// <param name="srcMergedManifest">源合并清单（本地合并清单）</param>
        /// <param name="diffManifest">差异清单（远程清单）</param>
        /// <returns>合并后的清单</returns>
        public static QuarkMergedManifest CreateMergedManifest(QuarkMergedManifest srcMergedManifest, QuarkManifest diffManifest)
        {
            if (srcMergedManifest == null || diffManifest == null)
                return null;

            QuarkMergedManifest mergedManifest;
            QuarkUtility.Manifest.MergeManifest(srcMergedManifest, diffManifest, out mergedManifest);
            return mergedManifest;
        }

        /// <summary>
        /// 创建合并清单
        /// 用于增量更新，将本地合并清单与远程合并清单合并成一个新的合并清单
        /// </summary>
        /// <param name="srcMergedManifest">源合并清单（本地合并清单）</param>
        /// <param name="diffMergedManifest">差异合并清单（远程合并清单）</param>
        /// <returns>合并后的清单</returns>
        public static QuarkMergedManifest CreateMergedManifest(QuarkMergedManifest srcMergedManifest, QuarkMergedManifest diffMergedManifest)
        {
            if (srcMergedManifest == null || diffMergedManifest == null)
                return null;

            QuarkMergedManifest mergedManifest;
            QuarkUtility.Manifest.MergeManifest(srcMergedManifest, diffMergedManifest, out mergedManifest);
            return mergedManifest;
        }

        /// <summary>
        /// 比较两个清单
        /// </summary>
        /// <param name="sourceManifest">源清单</param>
        /// <param name="comparisonManifest">比较清单</param>
        /// <returns>比较结果</returns>
        public static QuarkManifestCompareResult CompareManifest(QuarkManifest sourceManifest, QuarkManifest comparisonManifest)
        {
            if (sourceManifest == null || comparisonManifest == null)
                return null;

            QuarkManifestCompareResult result;
            QuarkUtility.Manifest.CompareManifest(sourceManifest, comparisonManifest, out result);
            return result;
        }

        /// <summary>
        /// 按Bundle名称比较两个清单
        /// </summary>
        /// <param name="sourceManifest">源清单</param>
        /// <param name="comparisonManifest">比较清单</param>
        /// <returns>比较结果</returns>
        public static QuarkManifestCompareResult CompareManifestByBundleName(QuarkManifest sourceManifest, QuarkManifest comparisonManifest)
        {
            if (sourceManifest == null || comparisonManifest == null)
                return null;

            QuarkManifestCompareResult result;
            QuarkUtility.Manifest.CompareManifestByBundleName(sourceManifest, comparisonManifest, out result);
            return result;
        }

        /// <summary>
        /// 将操作添加到操作系统队列中
        /// </summary>
        /// <param name="operation">异步操作</param>
        public static void EnqueueOperation(AsyncOperationBase operation)
        {
            QuarkUtility.Unity.CheckCoroutineProvider();
            OperationSystem.StartOperation(operation);
        }
    }
}
