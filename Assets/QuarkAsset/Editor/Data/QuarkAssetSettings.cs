using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor
{
    /// <summary>
    ///  的全局配置（ScriptableObject）；
    /// <para>一个工程一份，保存分组列表、版本号、构建/远端路径、下载参数。</para>
    /// <para>对应 Addressables 的 AddressableAssetSettings + Profiles 的常用部分。</para>
    /// </summary>
    public class QuarkAssetSettings : ScriptableObject
    {
        public const string BUILD_TARGET_TOKEN = "[BuildTarget]";
        public const string BUILD_VERSION_TOKEN = "[BuildVersion]";

        [SerializeField] List<QuarkAssetGroup> groups = new List<QuarkAssetGroup>();

        [Header("版本")]
        [SerializeField] string buildVersion = "1.0.0";
        [SerializeField] int internalBuildVersion = 1;
        [SerializeField] bool autoIncrementInternalVersion = true;

        [Header("构建")]
        [SerializeField] BuildTarget buildTarget = BuildTarget.StandaloneWindows64;
        [SerializeField] Quark.AssetBundleCompressType compression = Quark.AssetBundleCompressType.LZ4;
        [SerializeField] bool cleanBuild = true;
        [SerializeField] string stagingBuildPath = "QuarkAssetBuild/[BuildTarget]";
        [SerializeField] bool copyToStreamingAssets = true;
        [SerializeField] string streamingAssetsRelativePath = "QuarkAsset";
        [SerializeField] bool clearStreamingAssetsDestination = true;
        [SerializeField] bool buildRemoteCatalog = true;
        [SerializeField] string remoteBuildPath = "ServerData/[BuildTarget]";

        [Header("远端")]
        [SerializeField] string remoteLoadUrl = "https://your.cdn.here/quark/[BuildTarget]";
        [SerializeField] bool encryptManifest = false;
        [SerializeField] string manifestAesKey = string.Empty;

        [Header("下载")]
        [SerializeField] int downloadRetryCount = 3;
        [SerializeField] int downloadTimeoutSeconds = 30;
        [SerializeField] int maxConcurrentDownloads = 3;
        [SerializeField] bool verifyLocalBundles = true;
        [SerializeField] bool deleteObsoleteBundles = true;

        [Header("标签")]
        [SerializeField] List<string> labels = new List<string>();

        [Header("最近一次构建")]
        [SerializeField] string lastBuildVersion = string.Empty;
        [SerializeField] int lastInternalBuildVersion;
        [SerializeField] string lastBuildTime = string.Empty;
        [SerializeField] string lastBuildOutputPath = string.Empty;
        [SerializeField] string lastBuildRemotePath = string.Empty;
        [SerializeField] long lastBuildTotalSize;

        #region 分组

        /// <summary>
        /// 分组列表
        /// </summary>
        public List<QuarkAssetGroup> Groups
        {
            get
            {
                if (groups == null)
                    groups = new List<QuarkAssetGroup>();
                return groups;
            }
        }

        /// <summary>
        /// 添加分组
        /// </summary>
        /// <param name="group">分组</param>
        public void AddGroup(QuarkAssetGroup group)
        {
            if (group == null || Groups.Contains(group))
                return;
            Groups.Add(group);
        }

        /// <summary>
        /// 移除分组
        /// </summary>
        /// <param name="group">分组</param>
        public void RemoveGroup(QuarkAssetGroup group)
        {
            Groups.Remove(group);
        }

        /// <summary>
        /// 组名是否已经存在
        /// </summary>
        /// <param name="groupName">组名</param>
        /// <param name="exclude">排除的分组</param>
        /// <returns>是否存在</returns>
        public bool ContainsGroupName(string groupName, QuarkAssetGroup exclude = null)
        {
            for (int i = 0; i < Groups.Count; i++)
            {
                var group = Groups[i];
                if (group == null || group == exclude)
                    continue;
                if (string.Equals(group.GroupName, groupName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 生成一个不冲突的组名
        /// </summary>
        /// <param name="baseName">基础名称</param>
        /// <returns>可用的组名</returns>
        public string GenerateUniqueGroupName(string baseName)
        {
            if (string.IsNullOrEmpty(baseName))
                baseName = "New Group";
            if (!ContainsGroupName(baseName))
                return baseName;
            for (int i = 1; i < 1000; i++)
            {
                var candidate = string.Format("{0} {1}", baseName, i);
                if (!ContainsGroupName(candidate))
                    return candidate;
            }
            return baseName + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        /// <summary>
        /// 找出某个资源所属的分组
        /// </summary>
        /// <param name="guid">资源 GUID</param>
        /// <param name="entry">命中的条目</param>
        /// <returns>分组</returns>
        public QuarkAssetGroup FindGroupByGuid(string guid, out QuarkAssetEntry entry)
        {
            entry = null;
            for (int i = 0; i < Groups.Count; i++)
            {
                var group = Groups[i];
                if (group == null)
                    continue;
                var found = group.FindEntry(guid);
                if (found != null)
                {
                    entry = found;
                    return group;
                }
            }
            return null;
        }

        /// <summary>
        /// 清理空引用/资源丢失的分组与条目
        /// </summary>
        /// <returns>清理的组数量</returns>
        public int RemoveMissingGroups()
        {
            return RemoveMissingGroups(false);
        }

        /// <summary>
        /// 清理空引用/资源丢失的分组与条目；
        /// checkAssetPath=true 时连同“对象还在但资产已被删除”的分组一起清掉（由删除回调触发，避免导入期间的误判）。
        /// </summary>
        /// <param name="checkAssetPath">是否检查资产路径</param>
        /// <returns>清理的组数量</returns>
        public int RemoveMissingGroups(bool checkAssetPath)
        {
            var removed = 0;
            for (int i = Groups.Count - 1; i >= 0; i--)
            {
                var group = Groups[i];
                if (group == null || (checkAssetPath && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(group))))
                {
                    Groups.RemoveAt(i);
                    removed++;
                }
            }
            if (removed > 0)
                EditorUtility.SetDirty(this);
            return removed;
        }

        /// <summary>
        /// 标签表
        /// </summary>
        public List<string> Labels
        {
            get
            {
                if (labels == null)
                    labels = new List<string>();
                return labels;
            }
        }

        #endregion

        #region 版本与路径

        /// <summary>
        /// 玩家可见版本号
        /// </summary>
        public string BuildVersion
        {
            get { return buildVersion; }
            set { buildVersion = string.IsNullOrEmpty(value) ? "1.0.0" : value.Trim(); }
        }

        /// <summary>
        /// 内部构建号；每次构建自增（可关闭）
        /// </summary>
        public int InternalBuildVersion
        {
            get { return internalBuildVersion; }
            set { internalBuildVersion = value < 0 ? 0 : value; }
        }

        /// <summary>
        /// 构建成功后是否自增内部构建号
        /// </summary>
        public bool AutoIncrementInternalVersion
        {
            get { return autoIncrementInternalVersion; }
            set { autoIncrementInternalVersion = value; }
        }

        /// <summary>
        /// 构建目标平台
        /// </summary>
        public BuildTarget TargetPlatform
        {
            get { return buildTarget; }
            set { buildTarget = value; }
        }

        /// <summary>
        /// 默认压缩方式（分组可覆盖）
        /// </summary>
        public Quark.AssetBundleCompressType Compression
        {
            get { return compression; }
            set { compression = value; }
        }

        /// <summary>
        /// 构建前是否清空中间目录
        /// </summary>
        public bool CleanBuild
        {
            get { return cleanBuild; }
            set { cleanBuild = value; }
        }

        /// <summary>
        /// 中间产物目录（工程相对路径，支持 [BuildTarget] 占位）
        /// </summary>
        public string StagingBuildPath
        {
            get { return stagingBuildPath; }
            set { stagingBuildPath = value; }
        }

        /// <summary>
        /// 是否把随包资源复制到 StreamingAssets
        /// </summary>
        public bool CopyToStreamingAssets
        {
            get { return copyToStreamingAssets; }
            set { copyToStreamingAssets = value; }
        }

        /// <summary>
        /// StreamingAssets 下的相对目录；
        /// 不允许为空，避免误清空整个 StreamingAssets。
        /// </summary>
        public string StreamingAssetsRelativePath
        {
            get { return streamingAssetsRelativePath; }
            set { streamingAssetsRelativePath = value; }
        }

        /// <summary>
        /// 复制前是否清空目标目录
        /// </summary>
        public bool ClearStreamingAssetsDestination
        {
            get { return clearStreamingAssetsDestination; }
            set { clearStreamingAssetsDestination = value; }
        }

        /// <summary>
        /// 是否生成远端清单（远端包体的发布目录）
        /// </summary>
        public bool BuildRemoteCatalog
        {
            get { return buildRemoteCatalog; }
            set { buildRemoteCatalog = value; }
        }

        /// <summary>
        /// 远端产物目录（工程相对路径，支持 [BuildTarget]）
        /// </summary>
        public string RemoteBuildPath
        {
            get { return remoteBuildPath; }
            set { remoteBuildPath = value; }
        }

        /// <summary>
        /// 远端加载地址（运行期 base url，支持 [BuildTarget]/[BuildVersion]）
        /// </summary>
        /// <summary>
        /// 远端配置是否可用（生成远端清单、产物目录、非占位加载地址）
        /// </summary>
        public bool HasRemoteConfiguration
        {
            get
            {
                if (!buildRemoteCatalog)
                    return false;
                if (string.IsNullOrEmpty(remoteBuildPath) || string.IsNullOrEmpty(remoteLoadUrl))
                    return false;
                if (remoteLoadUrl.IndexOf("your.cdn.here", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
                if (remoteLoadUrl.IndexOf("example.com", StringComparison.OrdinalIgnoreCase) >= 0)
                    return false;
                return true;
            }
        }
        public string RemoteLoadUrl
        {
            get { return remoteLoadUrl; }
            set { remoteLoadUrl = value; }
        }

        /// <summary>
        /// 是否加密清单
        /// </summary>
        public bool EncryptManifest
        {
            get { return encryptManifest; }
            set { encryptManifest = value; }
        }

        /// <summary>
        /// 清单加密密钥（UTF-8 长度必须是 16/24/32）
        /// </summary>
        public string ManifestAesKey
        {
            get { return manifestAesKey; }
            set { manifestAesKey = value; }
        }

        /// <summary>
        /// 下载失败重试次数
        /// </summary>
        public int DownloadRetryCount
        {
            get { return downloadRetryCount; }
            set { downloadRetryCount = Mathf.Max(0, value); }
        }

        /// <summary>
        /// 下载超时（秒）
        /// </summary>
        public int DownloadTimeoutSeconds
        {
            get { return downloadTimeoutSeconds; }
            set { downloadTimeoutSeconds = Mathf.Max(1, value); }
        }

        /// <summary>
        /// 最大并发下载数
        /// </summary>
        public int MaxConcurrentDownloads
        {
            get { return maxConcurrentDownloads; }
            set { maxConcurrentDownloads = Mathf.Clamp(value, 1, 16); }
        }

        /// <summary>
        /// 是否校验本地包体的 MD5
        /// </summary>
        public bool VerifyLocalBundles
        {
            get { return verifyLocalBundles; }
            set { verifyLocalBundles = value; }
        }

        /// <summary>
        /// 更新后是否删除过期包体
        /// </summary>
        public bool DeleteObsoleteBundles
        {
            get { return deleteObsoleteBundles; }
            set { deleteObsoleteBundles = value; }
        }

        /// <summary>
        /// 最近一次构建的版本号
        /// </summary>
        public string LastBuildVersion
        {
            get { return lastBuildVersion; }
            set { lastBuildVersion = value; }
        }

        /// <summary>
        /// 最近一次构建的内部版本号
        /// </summary>
        public int LastInternalBuildVersion
        {
            get { return lastInternalBuildVersion; }
            set { lastInternalBuildVersion = value; }
        }

        /// <summary>
        /// 最近一次构建时间
        /// </summary>
        public string LastBuildTime
        {
            get { return lastBuildTime; }
            set { lastBuildTime = value; }
        }

        /// <summary>
        /// 最近一次构建的本地输出目录
        /// </summary>
        public string LastBuildOutputPath
        {
            get { return lastBuildOutputPath; }
            set { lastBuildOutputPath = value; }
        }

        /// <summary>
        /// 最近一次构建的远端输出目录
        /// </summary>
        public string LastBuildRemotePath
        {
            get { return lastBuildRemotePath; }
            set { lastBuildRemotePath = value; }
        }

        /// <summary>
        /// 最近一次构建的总大小
        /// </summary>
        public long LastBuildTotalSize
        {
            get { return lastBuildTotalSize; }
            set { lastBuildTotalSize = value; }
        }

        #endregion

        #region 校验

        /// <summary>
        /// 校验配置是否可以构建
        /// </summary>
        /// <param name="errors">错误列表</param>
        /// <param name="warnings">告警列表</param>
        /// <returns>是否可以构建</returns>
        public bool ValidateForBuild(List<string> errors, List<string> warnings)
        {
            if (errors == null)
                errors = new List<string>();
            if (warnings == null)
                warnings = new List<string>();
            if (string.IsNullOrEmpty(buildVersion))
                errors.Add("版本号为空");
            else if (!Regex.IsMatch(buildVersion, @"^\d+(\.\d+){0,3}$"))
                warnings.Add("版本号建议使用 1.0.0 这类格式：" + buildVersion);
            if (internalBuildVersion < 0)
                errors.Add("内部构建号不能为负数");
            if (string.IsNullOrEmpty(stagingBuildPath))
                errors.Add("中间产物目录为空");
            if (copyToStreamingAssets && string.IsNullOrEmpty(streamingAssetsRelativePath))
                errors.Add("StreamingAssets 相对目录为空（会误清空整个 StreamingAssets）");
            if (string.IsNullOrEmpty(remoteBuildPath))
                errors.Add("远端产物目录为空");

            var includedGroups = 0;
            var addressMap = new Dictionary<string, QuarkAssetGroup>();
            var guidMap = new Dictionary<string, QuarkAssetGroup>();
            var hasRemote = false;
            for (int i = 0; i < Groups.Count; i++)
            {
                var group = Groups[i];
                if (group == null)
                {
                    errors.Add("分组列表中存在空引用");
                    continue;
                }
                if (!group.IncludeInBuild)
                    continue;
                includedGroups++;
                if (group.EntryCount == 0)
                    warnings.Add(string.Format("分组 {0} 没有任何资源", group.GroupName));
                if (group.ContentSource == QuarkContentSource.Remote)
                    hasRemote = true;
                for (int j = 0; j < group.Entries.Count; j++)
                {
                    var entry = group.Entries[j];
                    if (entry == null)
                    {
                        errors.Add(string.Format("分组 {0} 存在空条目", group.GroupName));
                        continue;
                    }
                    if (!entry.IsValid)
                    {
                        errors.Add(string.Format("分组 {0} 中的资源已丢失：{1}", group.GroupName, entry.AssetPath));
                        continue;
                    }
                    var address = entry.Address;
                    if (string.IsNullOrEmpty(address))
                    {
                        errors.Add(string.Format("分组 {0} 中的资源 address 为空：{1}", group.GroupName, entry.AssetPath));
                        continue;
                    }
                    if (addressMap.TryGetValue(address, out var addressOwner))
                    {
                        errors.Add(string.Format("address 重复：{0}（该 address 是全清单唯一键）", address));
                        continue;
                    }
                    addressMap.Add(address, group);
                    //同一个资源只能出现在一个包里，否则 Unity 构建会报 “already in bundle”
                    if (guidMap.TryGetValue(entry.Guid, out var guidOwner))
                    {
                        errors.Add(string.Format("资源被多个分组引用：{0}（{1} 与 {2}）", entry.AssetPath, guidOwner.GroupName, group.GroupName));
                        continue;
                    }
                    guidMap.Add(entry.Guid, group);
                }
            }
            if (includedGroups == 0)
                errors.Add("没有参与构建的分组");
            if (hasRemote)
            {
                if (!buildRemoteCatalog)
                    warnings.Add("存在远端分组，但未开启“生成远端清单”");
                if (string.IsNullOrEmpty(remoteLoadUrl))
                    errors.Add("存在远端分组，但远端加载地址为空");
                else if (remoteLoadUrl.IndexOf("your.cdn.here", StringComparison.OrdinalIgnoreCase) >= 0 || remoteLoadUrl.IndexOf("example.com", StringComparison.OrdinalIgnoreCase) >= 0)
                    errors.Add("存在远端分组，但远端加载地址仍是示例地址：" + remoteLoadUrl);
            }
            if (encryptManifest)
            {
                if (string.IsNullOrEmpty(manifestAesKey))
                    errors.Add("已开启清单加密，但密钥为空");
                else
                {
                    var keyLength = System.Text.Encoding.UTF8.GetBytes(manifestAesKey).Length;
                    if (keyLength != 16 && keyLength != 24 && keyLength != 32)
                        errors.Add(string.Format("清单加密密钥长度非法：{0} 字节（必须是 16/24/32）", keyLength));
                }
            }
            return errors.Count == 0;
        }

        /// <summary>
        /// 展开路径中的占位符
        /// </summary>
        /// <param name="template">路径模板</param>
        /// <returns>展开后的路径</returns>
        public string ExpandPath(string template)
        {
            if (string.IsNullOrEmpty(template))
                return string.Empty;
            var result = template
                .Replace(BUILD_TARGET_TOKEN, buildTarget.ToString())
                .Replace(BUILD_VERSION_TOKEN, buildVersion ?? string.Empty);
            return result.Replace("\\", "/");
        }

        /// <summary>
        /// 展开远端加载地址
        /// </summary>
        /// <returns>运行期可用的 base url</returns>
        public string GetExpandedRemoteLoadUrl()
        {
            return ExpandPath(remoteLoadUrl);
        }

        /// <summary>
        /// 保存配置；
        /// 这里刻意不调用 AssetDatabase.Refresh()——刷新会让内存里的分组引用变成“假空”，
        /// 导致构建完成后 UI 立即变成空列表。
        /// </summary>
        public void SaveSettings()
        {
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssets();
        }

        #endregion
    }
}
