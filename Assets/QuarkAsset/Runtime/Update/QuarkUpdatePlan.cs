using System;
using System.Collections.Generic;
using Quark.Asset;

namespace Quark
{
    /// <summary>
    /// 单个包体的更新状态
    /// </summary>
    public enum QuarkBundleUpdateState
    {
        /// <summary>
        /// 无需更新
        /// </summary>
        Unchanged = 0,
        /// <summary>
        /// 本地不存在，需要新增
        /// </summary>
        Added = 1,
        /// <summary>
        /// 本地存在但与远端不一致，需要更新
        /// </summary>
        Changed = 2,
        /// <summary>
        /// 本地文件损坏（大小或 MD5 与清单不符），需要重新下载
        /// </summary>
        Corrupted = 3,
        /// <summary>
        /// 远端已不存在，属于过期包体，可删除
        /// </summary>
        Removed = 4
    }

    /// <summary>
    /// 单个包体的变更信息
    /// </summary>
    public class QuarkBundleChange
    {
        /// <summary>
        /// 包体键名（相对路径）
        /// </summary>
        public string BundleKey;
        /// <summary>
        /// 包体名称（用于显示）
        /// </summary>
        public string BundleName;
        /// <summary>
        /// 下载地址
        /// </summary>
        public string Url;
        /// <summary>
        /// 本地目标路径
        /// </summary>
        public string LocalPath;
        /// <summary>
        /// 包体字节数
        /// </summary>
        public long Size;
        /// <summary>
        /// 包体内容 MD5
        /// </summary>
        public string Hash;
        /// <summary>
        /// 是否为远端包体
        /// </summary>
        public bool Remote;
        /// <summary>
        /// 变更状态
        /// </summary>
        public QuarkBundleUpdateState State;

        /// <summary>
        /// 是否需要下载
        /// </summary>
        public bool RequireDownload
        {
            get
            {
                //随包（Local）资源无法通过热更补齐，只能随安装包发布；
                //因此只有远端包体才计入“待下载”。
                if (!Remote || string.IsNullOrEmpty(Url))
                    return false;
                return State == QuarkBundleUpdateState.Added
                    || State == QuarkBundleUpdateState.Changed
                    || State == QuarkBundleUpdateState.Corrupted;
            }
        }

        /// <summary>
        /// 转为字符串
        /// </summary>
        public override string ToString()
        {
            return string.Format("[{0}] {1} {2}", State, BundleName, QuarkUtility.FormatBytes(Size));
        }
    }

    /// <summary>
    /// 更新计划；
    /// 由 <see cref="QuarkUpdateManager"/> 在校验清单与本地文件后产出。
    /// </summary>
    public class QuarkUpdatePlan
    {
        /// <summary>
        /// 远端清单
        /// </summary>
        public QuarkManifest RemoteManifest;
        /// <summary>
        /// 本地清单
        /// </summary>
        public QuarkManifest LocalManifest;
        /// <summary>
        /// 远端清单的哈希（明文 JSON 的 MD5）
        /// </summary>
        public string RemoteCatalogHash;
        /// <summary>
        /// 本地清单的哈希
        /// </summary>
        public string LocalCatalogHash;
        /// <summary>
        /// 所有包体的变更列表
        /// </summary>
        public List<QuarkBundleChange> Changes = new List<QuarkBundleChange>();
        /// <summary>
        /// 需要下载的字节数
        /// </summary>
        public long TotalDownloadSize;
        /// <summary>
        /// 需要删除的字节数
        /// </summary>
        public long TotalObsoleteSize;

        /// <summary>
        /// 非致命的告警（例如随包资源缺失、需要整包更新等）
        /// </summary>
        public List<string> Warnings = new List<string>();

        /// <summary>
        /// 远端版本
        /// </summary>
        public string RemoteVersion
        {
            get { return RemoteManifest == null ? string.Empty : RemoteManifest.BuildVersion; }
        }

        /// <summary>
        /// 本地版本
        /// </summary>
        public string LocalVersion
        {
            get { return LocalManifest == null ? string.Empty : LocalManifest.BuildVersion; }
        }

        /// <summary>
        /// 版本号是否发生变化
        /// </summary>
        public bool VersionChanged
        {
            get
            {
                if (RemoteManifest == null)
                    return false;
                if (LocalManifest == null)
                    return true;
                var remote = QuarkVersion.Parse(RemoteManifest.BuildVersion, RemoteManifest.InternalBuildVersion);
                var local = QuarkVersion.Parse(LocalManifest.BuildVersion, LocalManifest.InternalBuildVersion);
                return !remote.Equals(local);
            }
        }

        /// <summary>
        /// 是否存在需要下载的包体
        /// </summary>
        public bool HasDownload
        {
            get { return GetDownloadCount() > 0; }
        }

        /// <summary>
        /// 是否存在任何变化（含过期包体）
        /// </summary>
        public bool HasAnyChange
        {
            get
            {
                for (int i = 0; i < Changes.Count; i++)
                {
                    if (Changes[i].State != QuarkBundleUpdateState.Unchanged)
                        return true;
                }
                return false;
            }
        }

        /// <summary>
        /// 需要下载的包体数量
        /// </summary>
        public int GetDownloadCount()
        {
            var count = 0;
            for (int i = 0; i < Changes.Count; i++)
            {
                if (Changes[i].RequireDownload)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// 需要删除的包体数量
        /// </summary>
        public int GetObsoleteCount()
        {
            var count = 0;
            for (int i = 0; i < Changes.Count; i++)
            {
                if (Changes[i].State == QuarkBundleUpdateState.Removed)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// 取出所有需要下载的包体
        /// </summary>
        public List<QuarkBundleChange> GetDownloadChanges()
        {
            var list = new List<QuarkBundleChange>();
            for (int i = 0; i < Changes.Count; i++)
            {
                if (Changes[i].RequireDownload)
                    list.Add(Changes[i]);
            }
            return list;
        }

        /// <summary>
        /// 重新统计下载与删除的字节数
        /// </summary>
        public void RecalculateSize()
        {
            TotalDownloadSize = 0;
            TotalObsoleteSize = 0;
            for (int i = 0; i < Changes.Count; i++)
            {
                var change = Changes[i];
                if (change.RequireDownload)
                    TotalDownloadSize += change.Size;
                else if (change.State == QuarkBundleUpdateState.Removed)
                    TotalObsoleteSize += change.Size;
            }
        }

        /// <summary>
        /// 生成可读的摘要
        /// </summary>
        public string GetSummary()
        {
            var download = GetDownloadCount();
            var obsolete = GetObsoleteCount();
            return string.Format("版本 {0} -> {1}；待下载 {2} 个 / {3}；待清理 {4} 个",
                string.IsNullOrEmpty(LocalVersion) ? "无" : LocalVersion,
                string.IsNullOrEmpty(RemoteVersion) ? "无" : RemoteVersion,
                download, QuarkUtility.FormatBytes(TotalDownloadSize), obsolete);
        }
    }
}
