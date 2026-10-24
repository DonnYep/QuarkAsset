using System;

namespace Quark.V2
{
    /// <summary>
    /// QuarkAsset v2 热更新相关的常量；
    /// </summary>
    public static class QuarkV2Constants
    {
        /// <summary>
        /// 资源清单文件名；
        /// 与 v1 保持一致，v1 的 loader 可直接消费 v2 产物。
        /// </summary>
        public const string CATALOG_FILE_NAME = "QuarkManifest.json";

        /// <summary>
        /// 资源清单哈希文件名；
        /// 内容为清单明文 JSON 的 MD5，用于廉价的更新检测。
        /// </summary>
        public const string CATALOG_HASH_FILE_NAME = "QuarkManifest.hash";

        /// <summary>
        /// 下载中的临时文件后缀；
        /// </summary>
        public const string DOWNLOADING_EXTENSION = ".downloading";

        /// <summary>
        /// 本地包体目录名（位于持久化根目录下）
        /// </summary>
        public const string BUNDLE_FOLDER_NAME = "Bundles";

        /// <summary>
        /// 清单结构版本
        /// </summary>
        public const int SCHEMA_VERSION = 2;
    }

    /// <summary>
    /// v2 的版本号工具；
    /// <para>版本号形如 1.2.3，内部版本号为自增整数；两者共同决定是否需要更新。</para>
    /// </summary>
    public struct QuarkV2Version : IComparable<QuarkV2Version>, IEquatable<QuarkV2Version>
    {
        /// <summary>
        /// 原始版本字符串
        /// </summary>
        public string Raw;
        /// <summary>
        /// 主版本号
        /// </summary>
        public int Major;
        /// <summary>
        /// 次版本号
        /// </summary>
        public int Minor;
        /// <summary>
        /// 修订号
        /// </summary>
        public int Patch;
        /// <summary>
        /// 内部构建版本号
        /// </summary>
        public int InternalVersion;

        /// <summary>
        /// 解析版本字符串；
        /// 非法内容会被当作 0.0.0 处理，不会抛异常。
        /// </summary>
        /// <param name="version">版本字符串</param>
        /// <param name="internalVersion">内部版本号</param>
        /// <returns>版本结构</returns>
        public static QuarkV2Version Parse(string version, int internalVersion)
        {
            var result = new QuarkV2Version
            {
                Raw = version ?? string.Empty,
                InternalVersion = internalVersion
            };
            if (string.IsNullOrEmpty(version))
                return result;
            var parts = version.Trim().Split('.');
            if (parts.Length > 0 && !int.TryParse(parts[0], out result.Major))
                result.Major = 0;
            if (parts.Length > 1 && !int.TryParse(parts[1], out result.Minor))
                result.Minor = 0;
            if (parts.Length > 2 && !int.TryParse(parts[2], out result.Patch))
                result.Patch = 0;
            return result;
        }

        /// <summary>
        /// 比较两个版本；
        /// 先比较语义版本，再比较内部版本号。
        /// </summary>
        /// <param name="other">另一个版本</param>
        /// <returns>大于 0 表示当前版本更新</returns>
        public int CompareTo(QuarkV2Version other)
        {
            var code = Major.CompareTo(other.Major);
            if (code != 0)
                return code;
            code = Minor.CompareTo(other.Minor);
            if (code != 0)
                return code;
            code = Patch.CompareTo(other.Patch);
            if (code != 0)
                return code;
            return InternalVersion.CompareTo(other.InternalVersion);
        }

        /// <summary>
        /// 相等比较
        /// </summary>
        public bool Equals(QuarkV2Version other)
        {
            return Major == other.Major && Minor == other.Minor && Patch == other.Patch && InternalVersion == other.InternalVersion;
        }

        /// <summary>
        /// 相等比较
        /// </summary>
        public override bool Equals(object obj)
        {
            return obj is QuarkV2Version && Equals((QuarkV2Version)obj);
        }

        /// <summary>
        /// 获取哈希码
        /// </summary>
        public override int GetHashCode()
        {
            var hashCode = 17;
            hashCode = hashCode * 31 + Major;
            hashCode = hashCode * 31 + Minor;
            hashCode = hashCode * 31 + Patch;
            hashCode = hashCode * 31 + InternalVersion;
            return hashCode;
        }

        /// <summary>
        /// 转为字符串
        /// </summary>
        public override string ToString()
        {
            if (string.IsNullOrEmpty(Raw))
                return string.Format("{0}.{1}.{2}({3})", Major, Minor, Patch, InternalVersion);
            return string.Format("{0}({1})", Raw, InternalVersion);
        }
    }
}
