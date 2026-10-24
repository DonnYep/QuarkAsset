using System;
using System.IO;
using UnityEngine;

namespace Quark.V2
{
    /// <summary>
    /// v2 热更新的运行时配置；
    /// <para>由启动流程构造后交给 <see cref="QuarkV2UpdateManager"/> 使用。</para>
    /// </summary>
    [Serializable]
    public class QuarkV2UpdateSettings
    {
        /// <summary>
        /// 远端资源根地址；
        /// 例如 https://cdn.example.com/quark/Android
        /// </summary>
        public string RemoteUrl;

        /// <summary>
        /// 本地持久化根目录；
        /// 清单与下载的包体都放在这里。
        /// </summary>
        public string PersistentRoot;

        /// <summary>
        /// 随包体发布的包体根目录（只读，通常是 StreamingAssets 下的某目录）
        /// </summary>
        public string StreamingBundleRoot;

        /// <summary>
        /// 清单对称加密密钥；
        /// 为空表示清单不加密。
        /// </summary>
        public string AesKey;

        /// <summary>
        /// 单个包体下载失败后的重试次数
        /// </summary>
        public int RetryCount = 3;

        /// <summary>
        /// 单次下载的超时时间（秒）
        /// </summary>
        public int TimeoutSeconds = 30;

        /// <summary>
        /// 最大并发下载数
        /// </summary>
        public int MaxConcurrentDownloads = 3;

        /// <summary>
        /// 是否对未变更的本地包体做 MD5 校验；
        /// 开启后可以发现磁盘损坏/下载中断留下的坏文件（v1 只用 Content-Length 判断，是错的）。
        /// </summary>
        public bool VerifyLocalBundles = true;

        /// <summary>
        /// 更新完成后是否删除清单中已不存在的包体
        /// </summary>
        public bool DeleteObsoleteBundles = true;

        /// <summary>
        /// 下载失败时是否删除半成品文件
        /// </summary>
        public bool DeleteBrokenFiles = true;

        /// <summary>
        /// 下载失败后的重试间隔（秒），按次数线性递增
        /// </summary>
        public float RetryIntervalSeconds = 1f;

        /// <summary>
        /// 清单文件在本地的完整路径
        /// </summary>
        public string GetCatalogPath()
        {
            return Path.Combine(PersistentRoot, QuarkV2Constants.CATALOG_FILE_NAME);
        }

        /// <summary>
        /// 清单哈希文件在本地的完整路径
        /// </summary>
        public string GetCatalogHashPath()
        {
            return Path.Combine(PersistentRoot, QuarkV2Constants.CATALOG_HASH_FILE_NAME);
        }

        /// <summary>
        /// 某个包体在持久化目录中的完整路径
        /// </summary>
        /// <param name="bundleKey">包体键名（相对路径）</param>
        public string GetBundlePath(string bundleKey)
        {
            return Path.Combine(PersistentRoot, bundleKey);
        }

        /// <summary>
        /// 某个包体在随包目录中的完整路径
        /// </summary>
        /// <param name="bundleKey">包体键名（相对路径）</param>
        public string GetStreamingBundlePath(string bundleKey)
        {
            if (string.IsNullOrEmpty(StreamingBundleRoot))
                return string.Empty;
            return Path.Combine(StreamingBundleRoot, bundleKey);
        }

        /// <summary>
        /// 某个包体的下载临时文件路径
        /// </summary>
        /// <param name="bundleKey">包体键名</param>
        public string GetDownloadingPath(string bundleKey)
        {
            return GetBundlePath(bundleKey) + QuarkV2Constants.DOWNLOADING_EXTENSION;
        }

        /// <summary>
        /// 拼接远端地址
        /// </summary>
        /// <param name="relativePath">相对路径</param>
        public string GetRemoteUrl(string relativePath)
        {
            return QuarkUtility.WebPathCombine(RemoteUrl ?? string.Empty, relativePath);
        }

        /// <summary>
        /// 创建一份默认配置：
        /// 持久化目录为 persistentDataPath/QuarkAsset，随包目录为 streamingAssetsPath/QuarkAsset。
        /// </summary>
        public static QuarkV2UpdateSettings CreateDefault()
        {
            return new QuarkV2UpdateSettings
            {
                PersistentRoot = Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME),
                StreamingBundleRoot = Path.Combine(Application.streamingAssetsPath, QuarkConstant.SYSTEM_NAME)
            };
        }

        /// <summary>
        /// 校验配置是否可用
        /// </summary>
        /// <param name="error">错误信息</param>
        /// <returns>是否可用</returns>
        public bool Validate(out string error)
        {
            if (string.IsNullOrEmpty(RemoteUrl))
            {
                error = "RemoteUrl 未配置";
                return false;
            }
            if (string.IsNullOrEmpty(PersistentRoot))
            {
                error = "PersistentRoot 未配置";
                return false;
            }
            if (RetryCount < 0)
                RetryCount = 0;
            if (TimeoutSeconds <= 0)
                TimeoutSeconds = 30;
            if (MaxConcurrentDownloads <= 0)
                MaxConcurrentDownloads = 1;
            error = string.Empty;
            return true;
        }
    }
}
