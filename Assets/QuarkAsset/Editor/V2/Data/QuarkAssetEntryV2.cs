using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Quark.Editor.V2
{
    /// <summary>
    /// v2 的分组条目；
    /// <para>与 v1 不同：条目是<b>显式</b>加入的，不再按后缀名扫描文件夹。</para>
    /// <para>GUID 是身份，address 是可改的寻址键。</para>
    /// </summary>
    [Serializable]
    public class QuarkAssetEntryV2
    {
        [SerializeField] string guid;
        [SerializeField] string address;
        [SerializeField] List<string> labels;

        [NonSerialized] string cachedAssetPath;
        [NonSerialized] int cachedPathVersion = -1;

        static int pathCacheVersion;

        /// <summary>
        /// 无参构造（序列化用）
        /// </summary>
        public QuarkAssetEntryV2()
        {
        }

        /// <summary>
        /// 构造一个条目
        /// </summary>
        /// <param name="guid">资源的 GUID</param>
        /// <param name="address">寻址键</param>
        public QuarkAssetEntryV2(string guid, string address)
        {
            this.guid = guid;
            this.address = address;
        }

        /// <summary>
        /// 资源的 GUID
        /// </summary>
        public string Guid
        {
            get { return guid; }
        }

        /// <summary>
        /// 寻址键；
        /// 为空时回退为资源路径。
        /// </summary>
        public string Address
        {
            get
            {
                if (string.IsNullOrEmpty(address))
                    return AssetPath;
                return address;
            }
            set
            {
                var newValue = value == null ? string.Empty : value.Trim();
                //运行时用 key[subObject] 语法定位子资源，方括号需要保留给引擎
                if (newValue.IndexOf('[') >= 0 || newValue.IndexOf(']') >= 0)
                {
                    QuarkUtility.LogError("Address 不能包含 [ 或 ] ：" + newValue);
                    return;
                }
                address = newValue;
            }
        }

        /// <summary>
        /// 标签集合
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

        /// <summary>
        /// 资源在工程中的路径
        /// </summary>
        public string AssetPath
        {
            get
            {
                //GUID 才是身份：文件夹重命名/资源移动后 GUID 不变，路径缓存需要重新解析
                if (cachedAssetPath == null || cachedPathVersion != pathCacheVersion)
                {
                    cachedAssetPath = string.IsNullOrEmpty(guid) ? string.Empty : AssetDatabase.GUIDToAssetPath(guid);
                    cachedPathVersion = pathCacheVersion;
                }
                return cachedAssetPath;
            }
        }

        /// <summary>
        /// 让所有条目的路径缓存失效；资源移动/删除后由 AssetPostprocessor 调用。
        /// </summary>
        internal static void InvalidatePathCache()
        {
            pathCacheVersion++;
        }

        /// <summary>
        /// 资源名（不含扩展名）
        /// </summary>
        public string AssetName
        {
            get
            {
                var path = AssetPath;
                return string.IsNullOrEmpty(path) ? string.Empty : Path.GetFileNameWithoutExtension(path);
            }
        }

        /// <summary>
        /// 资源扩展名（小写，含点）
        /// </summary>
        public string AssetExtension
        {
            get
            {
                var path = AssetPath;
                return string.IsNullOrEmpty(path) ? string.Empty : Path.GetExtension(path).ToLower();
            }
        }

        /// <summary>
        /// 资源的主类型
        /// </summary>
        public Type AssetType
        {
            get
            {
                var path = AssetPath;
                if (string.IsNullOrEmpty(path))
                    return null;
                return AssetDatabase.GetMainAssetTypeAtPath(path);
            }
        }

        /// <summary>
        /// 资源是否仍然存在
        /// </summary>
        public bool IsValid
        {
            get
            {
                var path = AssetPath;
                return !string.IsNullOrEmpty(path) && File.Exists(path);
            }
        }

        /// <summary>
        /// 是否为场景资源
        /// </summary>
        public bool IsScene
        {
            get { return string.Equals(AssetExtension, ".unity", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>
        /// 资源文件大小（字节）
        /// </summary>
        /// <returns>字节数</returns>
        public long GetFileSize()
        {
            var path = AssetPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return 0;
            try
            {
                return new FileInfo(path).Length;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// 地址是否与某个条目重复
        /// </summary>
        /// <param name="other">另一个条目</param>
        /// <returns>是否重复</returns>
        public bool HasSameAddress(QuarkAssetEntryV2 other)
        {
            if (other == null)
                return false;
            return string.Equals(Address, other.Address, StringComparison.Ordinal);
        }

        /// <summary>
        /// 转为字符串
        /// </summary>
        public override string ToString()
        {
            return string.Format("{0} -> {1}", AssetPath, Address);
        }
    }
}
