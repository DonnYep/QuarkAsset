using System;

namespace Quark
{
    /// <summary>
    /// 本地启动时读取清单的来源。
    /// </summary>
    public enum QuarkLaunchSource
    {
        /// <summary>
        /// 优先使用已安装清单（persistentDataPath 下的清单）；不存在或损坏时改用随包清单。
        /// </summary>
        Auto = 0,
        /// <summary>
        /// 只从随包清单（StreamingAssets 下的清单）启动；清单中的 Remote 包体仍从已安装根读取。
        /// </summary>
        StreamingAssets = 1,
        /// <summary>
        /// 只从已安装清单（persistentDataPath 下的清单）启动；不存在时启动失败。
        /// </summary>
        PersistentDataPath = 2
    }

    /// <summary>
    /// <see cref="QuarkResources"/> 的启动参数。
    /// <para>所有字段都有默认值；默认目录与构建工具一致，清单不加密，不访问远端。
    /// 常见启动无需创建本对象：直接调用 <c>QuarkResources.LaunchAsync()</c>，
    /// 热更新启动调用 <c>QuarkResources.LaunchAsync(remoteUrl)</c> 即可。</para>
    /// <para>本对象只在启动调用开始时读取一次，之后修改不会影响已经发起的启动。</para>
    /// </summary>
    [Serializable]
    public sealed class QuarkLaunchOptions
    {
        /// <summary>
        /// 本地启动时优先读取哪一份清单；仅在没有设置 <see cref="RemoteUrl"/> 时生效。
        /// 默认 <see cref="QuarkLaunchSource.Auto"/>：有已安装清单就用已安装清单，否则用随包清单。
        /// </summary>
        public QuarkLaunchSource Source = QuarkLaunchSource.Auto;

        /// <summary>
        /// 远端资源根地址，例如 https://cdn.example.com/quark/Android。
        /// <para>为空时只启动本地版本；非空时先检查、下载并安装更新，再用安装后的清单启动。
        /// 更新失败是否回退由 <see cref="FallbackToStreaming"/> 控制。</para>
        /// </summary>
        public string RemoteUrl = string.Empty;

        /// <summary>
        /// 清单的 AES 密钥；清单未加密时留空。
        /// 非空时必须是 UTF-8 长度 16、24 或 32 的字符串（与构建配置一致）。
        /// </summary>
        public string AesKey = string.Empty;

        /// <summary>
        /// AssetBundle 的偏移加密值；构建时未启用偏移加密则为 0。
        /// </summary>
        public ulong EncryptionOffset = 0;

        /// <summary>
        /// StreamingAssets 资源根目录（完整路径，即 QuarkManifest.json 与 Local 包体所在目录）。
        /// 留空时使用 <c>Application.streamingAssetsPath/QuarkAsset</c>，与构建工具默认输出一致。
        /// </summary>
        public string StreamingRoot = string.Empty;

        /// <summary>
        /// 热更安装根目录（完整路径，即已安装的 QuarkManifest.json 与 Remote 包体所在目录）。
        /// 留空时使用 <c>Application.persistentDataPath/QuarkAsset</c>，与构建工具默认输出一致。
        /// </summary>
        public string PersistentRoot = string.Empty;

        /// <summary>
        /// 远端更新失败时是否回退到随包版本启动；默认 true。
        /// 设为 false 时更新失败会直接让启动失败。
        /// </summary>
        public bool FallbackToStreaming = true;

        /// <summary>
        /// 复制一份参数，避免异步启动期间被调用方修改。
        /// </summary>
        internal QuarkLaunchOptions Clone()
        {
            return (QuarkLaunchOptions)MemberwiseClone();
        }
    }
}
