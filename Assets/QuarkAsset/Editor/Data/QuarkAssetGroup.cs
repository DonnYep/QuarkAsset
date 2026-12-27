using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor
{
    /// <summary>
    /// 资源包的分组方式
    /// </summary>
    public enum QuarkBundleMode
    {
        /// <summary>
        /// 整组打成若干包体（场景与普通资源分开）
        /// </summary>
        PackTogether = 0,
        /// <summary>
        /// 每个资源单独一个包体
        /// </summary>
        PackSeparately = 1,
        /// <summary>
        /// 按标签集合分组打包
        /// </summary>
        PackTogetherByLabel = 2
    }

    /// <summary>
    /// 包体命名方式
    /// </summary>
    public enum QuarkBundleNaming
    {
        /// <summary>
        /// 组名 + 序号
        /// </summary>
        GroupName = 0,
        /// <summary>
        /// 组名 + 内容哈希（内容变化时文件名随之变化，便于 CDN 缓存击穿）
        /// </summary>
        AppendHash = 1,
        /// <summary>
        /// 仅内容哈希
        /// </summary>
        OnlyHash = 2
    }

    /// <summary>
    /// 包体的发布位置
    /// </summary>
    public enum QuarkContentSource
    {
        /// <summary>
        /// 随包体发布（StreamingAssets）
        /// </summary>
        Local = 0,
        /// <summary>
        /// 远端 CDN，运行期下载
        /// </summary>
        Remote = 1
    }

    /// <summary>
    ///  的资源分组（ScriptableObject，一组一个资产文件）；
    /// <para>组的设置决定“这一组资源怎么打包”，条目本身不持有包体信息。</para>
    /// </summary>
    public class QuarkAssetGroup : ScriptableObject
    {
        [SerializeField] string groupName = "New Group";
        [SerializeField] List<QuarkAssetEntry> entries = new List<QuarkAssetEntry>();
        [SerializeField] QuarkBundleMode bundleMode = QuarkBundleMode.PackTogether;
        [SerializeField] QuarkBundleNaming bundleNaming = QuarkBundleNaming.AppendHash;
        [SerializeField] QuarkContentSource contentSource = QuarkContentSource.Remote;
        [SerializeField] bool includeInBuild = true;
        [SerializeField] bool staticContent = true;
        [SerializeField] string bundleNamePrefix = string.Empty;
        [SerializeField] Color groupColor = new Color(0f, 0f, 0f, 0f);

        /// <summary>
        /// 分组标识色（仅编辑器识别用，不参与构建）
        /// </summary>
        public Color GroupColor
        {
            get { return groupColor; }
            set { groupColor = value; }
        }

        /// <summary>
        /// 是否已分配标识色
        /// </summary>
        public bool HasGroupColor
        {
            get { return groupColor.a > 0.01f; }
        }

        [NonSerialized] long cachedTotalSize;
        [NonSerialized] bool sizeDirty = true;

        /// <summary>
        /// 组名
        /// </summary>
        public string GroupName
        {
            get { return string.IsNullOrEmpty(groupName) ? name : groupName; }
            set
            {
                var newValue = value == null ? string.Empty : value.Trim();
                if (string.IsNullOrEmpty(newValue))
                    newValue = "New Group";
                groupName = newValue;
            }
        }

        /// <summary>
        /// 组内的条目
        /// </summary>
        public List<QuarkAssetEntry> Entries
        {
            get
            {
                if (entries == null)
                    entries = new List<QuarkAssetEntry>();
                return entries;
            }
        }

        /// <summary>
        /// 条目数量
        /// </summary>
        public int EntryCount
        {
            get { return Entries.Count; }
        }

        /// <summary>
        /// 打包方式
        /// </summary>
        public QuarkBundleMode BundleMode
        {
            get { return bundleMode; }
            set { bundleMode = value; }
        }

        /// <summary>
        /// 包体命名方式
        /// </summary>
        public QuarkBundleNaming BundleNaming
        {
            get { return bundleNaming; }
            set { bundleNaming = value; }
        }

        /// <summary>
        /// 发布位置
        /// </summary>
        public QuarkContentSource ContentSource
        {
            get { return contentSource; }
            set { contentSource = value; }
        }

        /// <summary>
        /// 是否参与构建
        /// </summary>
        public bool IncludeInBuild
        {
            get { return includeInBuild; }
            set { includeInBuild = value; }
        }

        /// <summary>
        /// 是否为静态资源；
        /// true 表示“本次包体内容不会被热更覆盖”（Addressables 的 Prevent Updates）。
        /// </summary>
        public bool StaticContent
        {
            get { return staticContent; }
            set { staticContent = value; }
        }

        /// <summary>
        /// 包体名前缀（留空则使用组名）
        /// </summary>
        public string BundleNamePrefix
        {
            get { return bundleNamePrefix; }
            set { bundleNamePrefix = value == null ? string.Empty : value.Trim(); }
        }

        /// <summary>
        /// 组内所有资源的总大小（字节）
        /// </summary>
        public long TotalSize
        {
            get
            {
                if (sizeDirty)
                {
                    long size = 0;
                    var list = Entries;
                    for (int i = 0; i < list.Count; i++)
                        size += list[i] == null ? 0 : list[i].GetFileSize();
                    cachedTotalSize = size;
                    sizeDirty = false;
                }
                return cachedTotalSize;
            }
        }

        /// <summary>
        /// 有效条目数量（资源仍存在）
        /// </summary>
        public int ValidEntryCount
        {
            get
            {
                var count = 0;
                var list = Entries;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].IsValid)
                        count++;
                }
                return count;
            }
        }

        /// <summary>
        /// 是否包含某个资源
        /// </summary>
        /// <param name="guid">资源 GUID</param>
        /// <returns>是否存在</returns>
        public bool ContainsGuid(string guid)
        {
            return FindEntry(guid) != null;
        }

        /// <summary>
        /// 查找条目
        /// </summary>
        /// <param name="guid">资源 GUID</param>
        /// <returns>条目，找不到返回 null</returns>
        public QuarkAssetEntry FindEntry(string guid)
        {
            if (string.IsNullOrEmpty(guid))
                return null;
            var list = Entries;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].Guid == guid)
                    return list[i];
            }
            return null;
        }

        /// <summary>
        /// 添加条目（按 GUID 去重）
        /// </summary>
        /// <param name="guid">资源 GUID</param>
        /// <param name="address">寻址键，为空时使用资源路径</param>
        /// <returns>是否添加成功</returns>
        public bool AddEntry(string guid, string address)
        {
            if (string.IsNullOrEmpty(guid) || ContainsGuid(guid))
                return false;
            var entry = new QuarkAssetEntry(guid, string.IsNullOrEmpty(address) ? AssetDatabase.GUIDToAssetPath(guid) : address);
            Entries.Add(entry);
            InvalidateSize();
            return true;
        }

        /// <summary>
        /// 添加条目
        /// </summary>
        /// <param name="entry">条目</param>
        /// <returns>是否添加成功</returns>
        public bool AddEntry(QuarkAssetEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Guid) || ContainsGuid(entry.Guid))
                return false;
            Entries.Add(entry);
            InvalidateSize();
            return true;
        }

        /// <summary>
        /// 移除条目
        /// </summary>
        /// <param name="guid">资源 GUID</param>
        /// <returns>是否移除成功</returns>
        public bool RemoveEntry(string guid)
        {
            var list = Entries;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].Guid == guid)
                {
                    list.RemoveAt(i);
                    InvalidateSize();
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 移除所有条目
        /// </summary>
        public void RemoveAllEntries()
        {
            Entries.Clear();
            InvalidateSize();
        }

        /// <summary>
        /// 清理资源已丢失的条目
        /// </summary>
        /// <returns>清理数量</returns>
        public int RemoveInvalidEntries()
        {
            var removed = 0;
            var list = Entries;
            var write = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                if (entry == null || !entry.IsValid)
                {
                    removed++;
                    continue;
                }
                if (write != i)
                    list[write] = entry;
                write++;
            }
            if (write < list.Count)
                list.RemoveRange(write, list.Count - write);
            if (removed > 0)
                InvalidateSize();
            return removed;
        }

        /// <summary>
        /// 标记大小缓存失效
        /// </summary>
        public void InvalidateSize()
        {
            sizeDirty = true;
        }

        /// <summary>
        /// 排序：按 GUID 排序，保证 YAML 序列化稳定（避免无意义的版本控制 diff）
        /// </summary>
        public void SortEntries()
        {
            Entries.Sort((lhs, rhs) =>
            {
                var l = lhs == null ? string.Empty : lhs.Guid;
                var r = rhs == null ? string.Empty : rhs.Guid;
                return string.CompareOrdinal(l, r);
            });
        }

        void OnBeforeSerialize()
        {
            SortEntries();
        }

        void OnValidate()
        {
            if (string.IsNullOrEmpty(groupName))
                groupName = name;
            if (entries == null)
                entries = new List<QuarkAssetEntry>();
            sizeDirty = true;
        }
    }
}
