using System.Collections;
using UnityEngine;

namespace Quark.Examples
{
    /// <summary>
    /// QuarkAsset 启动示例：直接调用 <see cref="QuarkResources"/> 的启动入口，无需配置任何目录。
    /// <para>远端地址留空时启动本地版本（有已安装版本用已安装版本，否则用 StreamingAssets 随包版本）；
    /// 填写远端地址时先检查并下载更新，再启动，更新失败默认回退到随包版本。</para>
    /// </summary>
    public class HotUpdateExample : MonoBehaviour
    {
        [Header("远端资源根地址；留空表示只进行本地启动")]
        public string remoteUrl = string.Empty;

        [Header("清单 AES 密钥；清单未加密则留空")]
        public string aesKey = string.Empty;

        IEnumerator Start()
        {
            // 只传远端地址即可；本地启动时 remoteUrl 留空。
            var launch = QuarkResources.LaunchAsync(remoteUrl, aesKey);
            yield return launch;

            if (!launch.IsSucceeded)
            {
                Debug.LogError("[QuarkAsset] 启动失败：" + launch.Error);
                yield break;
            }

            // 启动完成后可直接使用同步 / 异步 / 批量加载 API，
            // 例如 QuarkResources.LoadAsset<Texture2D>("ui/icons/logo")。
            Debug.Log("[QuarkAsset] 启动完成：" + QuarkResources.GetBuildVersion());
        }
    }
}
