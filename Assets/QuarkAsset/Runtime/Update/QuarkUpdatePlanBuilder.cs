using System;
using System.Collections.Generic;
using Quark.Asset;

namespace Quark
{
    /// <summary>
    /// 更新计划的构建器；
    /// <para>把“远端清单 vs 本地清单”的差异计算独立出来，便于单测与编辑器侧复用。</para>
    /// </summary>
    public static class QuarkUpdatePlanBuilder
    {
        /// <summary>
        /// 检查随包资源是否已经随安装包发布且内容匹配；
        /// 匹配则视为 Unchanged，否则标记为 Corrupted（需要重新安装，不能靠热更修复）。
        /// </summary>
        static QuarkBundleUpdateState CheckShippedBundle(QuarkBundleAsset bundle, string bundleKey, QuarkUpdateSettings settings)
        {
            var path = settings.GetStreamingBundlePath(bundleKey);
            if (string.IsNullOrEmpty(path))
                return QuarkBundleUpdateState.Corrupted;
            string reason;
            if (QuarkLocalStorage.VerifyFile(path, bundle.BundleSize, bundle.Hash, out reason))
                return QuarkBundleUpdateState.Unchanged;
            return QuarkBundleUpdateState.Corrupted;
        }

        /// <summary>
        /// 计算更新计划
        /// </summary>
        /// <param name="remote">远端清单</param>
        /// <param name="local">本地清单（可为 null）</param>
        /// <param name="settings">更新配置</param>
        /// <param name="remoteHash">远端清单哈希</param>
        /// <param name="localHash">本地清单哈希</param>
        /// <param name="deferLocalVerification">为 true 时，新随包资源先标记为 Unchanged，由调用方随后统一校验，避免重复计算 MD5</param>
        /// <returns>更新计划</returns>
        public static QuarkUpdatePlan Build(QuarkManifest remote, QuarkManifest local, QuarkUpdateSettings settings, string remoteHash, string localHash, bool deferLocalVerification = false)
        {
            var plan = new QuarkUpdatePlan
            {
                RemoteManifest = remote,
                LocalManifest = local,
                RemoteCatalogHash = remoteHash,
                LocalCatalogHash = localHash
            };
            if (remote == null || settings == null)
                return plan;

            if (remote.BundleInfoDict != null)
            {
                foreach (var pair in remote.BundleInfoDict)
                {
                    var bundleKey = pair.Key;
                    var remoteBundle = pair.Value;
                    if (remoteBundle == null)
                        continue;
                    QuarkBundleAsset localBundle = null;
                    if (local != null && local.BundleInfoDict != null)
                        local.BundleInfoDict.TryGetValue(bundleKey, out localBundle);
                    var state = QuarkBundleUpdateState.Unchanged;
                    if (localBundle == null)
                    {
                        if (remoteBundle.Remote)
                            state = QuarkBundleUpdateState.Added;
                        else if (deferLocalVerification)
                            state = QuarkBundleUpdateState.Unchanged;
                        else
                            state = CheckShippedBundle(remoteBundle, bundleKey, settings);
                    }
                    else if (!string.Equals(localBundle.Hash, remoteBundle.Hash, StringComparison.OrdinalIgnoreCase)
                        || localBundle.BundleSize != remoteBundle.BundleSize)
                        state = QuarkBundleUpdateState.Changed;
                    plan.Changes.Add(new QuarkBundleChange
                    {
                        BundleKey = bundleKey,
                        BundleName = remoteBundle.QuarkAssetBundle != null ? remoteBundle.QuarkAssetBundle.BundleName : bundleKey,
                        Url = remoteBundle.Remote ? settings.GetRemoteUrl(bundleKey) : string.Empty,
                        LocalPath = settings.GetBundlePath(bundleKey),
                        Size = remoteBundle.BundleSize,
                        Hash = remoteBundle.Hash,
                        Remote = remoteBundle.Remote,
                        State = state
                    });
                }
            }

            //过期包体：本地有、远端没有
            if (local != null && local.BundleInfoDict != null)
            {
                foreach (var pair in local.BundleInfoDict)
                {
                    if (remote.BundleInfoDict != null && remote.BundleInfoDict.ContainsKey(pair.Key))
                        continue;
                    var localBundle = pair.Value;
                    plan.Changes.Add(new QuarkBundleChange
                    {
                        BundleKey = pair.Key,
                        BundleName = localBundle != null && localBundle.QuarkAssetBundle != null ? localBundle.QuarkAssetBundle.BundleName : pair.Key,
                        LocalPath = settings.GetBundlePath(pair.Key),
                        Size = localBundle == null ? 0 : localBundle.BundleSize,
                        Hash = localBundle == null ? string.Empty : localBundle.Hash,
                        Remote = localBundle != null && localBundle.Remote,
                        State = QuarkBundleUpdateState.Removed
                    });
                }
            }
            plan.RecalculateSize();
            return plan;
        }
    }
}
