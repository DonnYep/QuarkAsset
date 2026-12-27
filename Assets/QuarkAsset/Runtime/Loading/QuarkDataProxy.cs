using Quark.Asset;
namespace Quark
{
    /// <summary>
    /// 数据代理类；
    /// </summary>
    internal class QuarkDataProxy
    {
        static string quarkAesEncryptionKey;
        static byte[] quarkAesEncryptionKeyBytes;
        /// <summary>
        /// AssetBundle加密偏移量；
        /// </summary>
        public static ulong QuarkEncryptionOffset { get; set; }
        /// <summary>
        /// manifest对称加密密钥bytes；
        /// </summary>
        public static byte[] QuarkAesEncryptionKeyBytes
        {
            get
            {
                if (quarkAesEncryptionKeyBytes == null)
                {
                    quarkAesEncryptionKeyBytes = new byte[0];
                }
                return quarkAesEncryptionKeyBytes;
            }
        }
        /// <summary>
        /// manifest对称加密密钥
        /// </summary>
        public static string QuarkAesEncryptionKey
        {
            get { return quarkAesEncryptionKey; }
            set
            {
                if (!string.IsNullOrEmpty(value))
                {
                    quarkAesEncryptionKeyBytes = QuarkUtility.GenerateBytesAESKey(value);
                    quarkAesEncryptionKey = value;
                    //同步到公共层，供 QuarkUtility.Manifest 的默认反序列化使用
                    QuarkUtility.DefaultManifestAesKey = value;
                }
            }
        }
        /// <summary>
        /// 远端存储的地址；
        /// </summary>
        public static string URL { get; set; }
        /// <summary>
        /// 本地持久化路径；
        /// </summary>
        public static string PersistentPath { get; set; }
        /// <summary>
        /// 随包（StreamingAssets）Bundle 根路径；
        /// 为空时所有 Bundle 均从 <see cref="PersistentPath"/> 加载（旧行为）。
        /// 设置后，清单中 Remote=true 的 Bundle 从 PersistentPath 加载，其余从本路径加载。
        /// </summary>
        public static string StreamingPath { get; set; }
        /// <summary>
        /// 差异文件持久优化路径
        /// </summary>
        public static string DiffPersistentPath { get; set; }
        public static QuarkDataset QuarkAssetDataset { get; internal set; }
        public static QuarkManifest QuarkManifest { get; internal set; }
        public static string BuildVersion { get; internal set; }
        public static int InternalBuildVersion { get; internal set; }
        public static QuarkLoadMode QuarkAssetLoadMode { get; internal set; }
    }
}
