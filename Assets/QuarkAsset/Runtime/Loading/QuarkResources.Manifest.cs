using Quark.Asset;
using Quark.Manifest;

namespace Quark
{
    public static partial class QuarkResources
    {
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
