using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using Quark.Asset;
using Quark.V2;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// 远端检查结果
    /// </summary>
    public class QuarkAssetRemoteInspectResultV2
    {
        /// <summary>
        /// 是否成功
        /// </summary>
        public bool Success;
        /// <summary>
        /// 错误信息
        /// </summary>
        public string Error;
        /// <summary>
        /// 远端版本
        /// </summary>
        public string RemoteVersion;
        /// <summary>
        /// 远端内部版本
        /// </summary>
        public int RemoteInternalVersion;
        /// <summary>
        /// 远端清单哈希
        /// </summary>
        public string RemoteCatalogHash;
        /// <summary>
        /// 远端包体数量
        /// </summary>
        public int RemoteBundleCount;
        /// <summary>
        /// 远端包体总大小
        /// </summary>
        public long RemoteTotalSize;
        /// <summary>
        /// 本地发布目录的包体数量
        /// </summary>
        public int LocalBundleCount;
        /// <summary>
        /// 本地发布目录的包体总大小
        /// </summary>
        public long LocalTotalSize;
        /// <summary>
        /// 明细行
        /// </summary>
        public List<string> Lines = new List<string>();
    }

    /// <summary>
    /// 发布前/运行前的远端清单检查（编辑器侧）；
    /// <para>只做同步 HTTP 读取，供手动点击使用；运行期的检查在 <see cref="QuarkV2UpdateManager"/> 中。</para>
    /// </summary>
    public static class QuarkAssetRemoteCheckerV2
    {
        /// <summary>
        /// 检查远端装载点与本地发布目录是否一致
        /// </summary>
        /// <param name="settings">配置</param>
        /// <returns>检查结果</returns>
        public static QuarkAssetRemoteInspectResultV2 Inspect(QuarkAssetSettingsV2 settings)
        {
            var result = new QuarkAssetRemoteInspectResultV2();
            if (settings == null)
            {
                result.Error = "配置为空";
                return result;
            }
            var baseUrl = settings.GetExpandedRemoteLoadUrl();
            if (string.IsNullOrEmpty(baseUrl))
            {
                result.Error = "远端加载地址为空";
                return result;
            }
            var cacheBuster = "?ts=" + DateTime.UtcNow.Ticks;
            var hashUrl = QuarkUtility.WebPathCombine(baseUrl, QuarkV2Constants.CATALOG_HASH_FILE_NAME) + cacheBuster;
            var catalogUrl = QuarkUtility.WebPathCombine(baseUrl, QuarkV2Constants.CATALOG_FILE_NAME) + cacheBuster;

            string remoteHash;
            string error;
            if (!TryDownloadText(hashUrl, 10000, out remoteHash, out error))
            {
                result.Error = "下载远端清单哈希失败：" + error;
                return result;
            }
            remoteHash = remoteHash.Trim();
            result.RemoteCatalogHash = remoteHash;

            string catalogText;
            if (!TryDownloadText(catalogUrl, 20000, out catalogText, out error))
            {
                result.Error = "下载远端清单失败：" + error;
                return result;
            }
            QuarkManifest remote;
            string parseError;
            var aesKey = settings.EncryptManifest ? settings.ManifestAesKey : string.Empty;
            if (!QuarkV2ManifestIO.TryParse(catalogText, aesKey, out remote, out parseError))
            {
                result.Error = "远端清单解析失败：" + parseError;
                return result;
            }
            result.RemoteVersion = remote.BuildVersion;
            result.RemoteInternalVersion = remote.InternalBuildVersion;
            result.RemoteBundleCount = remote.BundleInfoDict.Count;
            result.RemoteTotalSize = remote.GetTotalBundleSize();
            result.Lines.Add(string.Format("远端版本：{0}（{1}）  清单哈希：{2}", remote.BuildVersion, remote.InternalBuildVersion, remoteHash));
            result.Lines.Add(string.Format("远端包体：{0} 个 / {1}", result.RemoteBundleCount, QuarkUtility.FormatBytes(result.RemoteTotalSize)));

            //本地刚构建的发布目录
            var publishPath = QuarkAssetBuilderV2.GetRemoteOutputPath(settings, QuarkAssetBuilderV2.GetProjectRoot());
            QuarkManifest local = null;
            if (!string.IsNullOrEmpty(publishPath))
            {
                var localCatalogPath = Path.Combine(publishPath, QuarkV2Constants.CATALOG_FILE_NAME);
                string localText;
                if (QuarkV2ManifestIO.TryReadText(localCatalogPath, out localText))
                {
                    QuarkV2ManifestIO.TryParse(localText, aesKey, out local, out parseError);
                }
            }
            if (local != null)
            {
                result.LocalBundleCount = local.BundleInfoDict.Count;
                result.LocalTotalSize = local.GetTotalBundleSize();
                result.Lines.Add(string.Format("本地发布目录：{0}（{1}）  {2} 个包体 / {3}",
                    local.BuildVersion, local.InternalBuildVersion, result.LocalBundleCount, QuarkUtility.FormatBytes(result.LocalTotalSize)));
                AppendDiff(result, local, remote, publishPath);
            }
            else
            {
                result.Lines.Add("本地发布目录没有清单（尚未执行远端构建，或路径不一致）。");
            }
            result.Success = true;
            return result;
        }

        static void AppendDiff(QuarkAssetRemoteInspectResultV2 result, QuarkManifest local, QuarkManifest remote, string publishPath)
        {
            var added = 0;
            var changed = 0;
            var same = 0;
            foreach (var pair in remote.BundleInfoDict)
            {
                var remoteBundle = pair.Value;
                QuarkBundleAsset localBundle;
                if (!local.BundleInfoDict.TryGetValue(pair.Key, out localBundle) || localBundle == null)
                {
                    added++;
                    result.Lines.Add("[NEW ] " + pair.Key);
                    continue;
                }
                if (!string.Equals(localBundle.Hash, remoteBundle.Hash, StringComparison.OrdinalIgnoreCase)
                    || localBundle.BundleSize != remoteBundle.BundleSize)
                {
                    changed++;
                    result.Lines.Add("[DIFF] " + pair.Key);
                }
                else
                {
                    same++;
                }
            }
            var removed = 0;
            foreach (var pair in local.BundleInfoDict)
            {
                if (!remote.BundleInfoDict.ContainsKey(pair.Key))
                {
                    removed++;
                    result.Lines.Add("[GONE] " + pair.Key + "（远端已不存在）");
                }
            }
            result.Lines.Add(string.Format("对比结果：相同 {0}，新增 {1}，变化 {2}，远端缺失 {3}", same, added, changed, removed));

            //校验本地发布目录里的文件是否与远端清单一致（发布前自检）
            if (string.IsNullOrEmpty(publishPath) || !Directory.Exists(publishPath))
                return;
            var bad = 0;
            long checkedSize = 0;
            foreach (var pair in remote.BundleInfoDict)
            {
                var bundle = pair.Value;
                var path = Path.Combine(publishPath, pair.Key);
                string reason;
                if (!QuarkV2LocalStorage.VerifyFile(path, bundle.BundleSize, bundle.Hash, out reason))
                {
                    bad++;
                    result.Lines.Add("[FILE] " + pair.Key + "：" + reason);
                }
                else
                {
                    checkedSize += bundle.BundleSize;
                }
            }
            if (bad == 0)
                result.Lines.Add(string.Format("发布目录文件校验通过（{0}）", QuarkUtility.FormatBytes(checkedSize)));
            else
                result.Lines.Add(string.Format("发布目录有 {0} 个文件与远端清单不一致！", bad));
        }

        static bool TryDownloadText(string url, int timeoutMs, out string text, out string error)
        {
            text = null;
            error = null;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(url);
                request.Timeout = timeoutMs;
                request.ReadWriteTimeout = timeoutMs;
                request.UserAgent = "QuarkAsset/2.0";
                request.KeepAlive = false;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
                    text = reader.ReadToEnd();
                return true;
            }
            catch (WebException e)
            {
                error = e.Status + " " + e.Message;
                return false;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }
    }
}
