using UnityEngine;

namespace Quark.Examples
{
    /// <summary>
    /// QuarkAsset 统一启动示例。
    /// <para>实际使用时直接把 <see cref="QuarkLauncher"/> 组件挂到场景物体并在 Inspector 里配置即可；
    /// 本示例演示如何在代码中设置启动字段并监听结果。</para>
    /// </summary>
    public class HotUpdateExample : MonoBehaviour
    {
        [Header("远端资源地址（例如 https://cdn.example.com/quark/Android）")]
        public string remoteUrl = "https://your.cdn.here/quark/Android";

        [Header("与构建配置一致的 StreamingAssets 子目录")]
        public string streamingRelativePath = QuarkConstant.SYSTEM_NAME;

        [Header("清单 AES 密钥（与构建配置一致；不加密则留空）")]
        public string aesKey = string.Empty;

        void Start()
        {
            var launcher = GetComponent<QuarkLauncher>();
            if (launcher == null)
                launcher = gameObject.AddComponent<QuarkLauncher>();

            // 禁用 Awake 自动启动，先设置字段再由本示例显式启动。
            launcher.autoStart = false;
            launcher.launchMode = QuarkLauncher.LaunchMode.RemoteUpdate;
            launcher.remoteUrl = remoteUrl;
            launcher.streamingRelativePath = streamingRelativePath;
            launcher.manifestAesKey = aesKey;
            launcher.fallbackToStreamingOnUpdateFailure = true;

            launcher.OnCheckProgress += (phase, progress) => Debug.Log("[QuarkAsset] " + phase + " " + progress);
            launcher.OnUpdateProgress += progress => Debug.Log("[QuarkAsset] " + progress.Progress.ToString("P0"));
            launcher.OnReady += () =>
            {
                // 启动完成；之后可使用同步、异步或批量 API 加载：QuarkResources.LoadAsset<T>("address")。
                Debug.Log("[QuarkAsset] ready");
            };
            launcher.OnError += error => Debug.LogError("[QuarkAsset] " + error);
            launcher.Launch();
        }
    }
}
