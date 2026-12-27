using Quark.Asset;
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Quark
{
    public static partial class QuarkResources
    {
        static QuarkOperationHandle<bool> activeLaunch;

        /// <summary>
        /// 是否有一次异步启动正在进行。
        /// </summary>
        public static bool IsLaunching
        {
            get { return activeLaunch != null && !activeLaunch.IsDone; }
        }

        /// <summary>
        /// 启动 QuarkAsset；这是最常用的启动入口。
        /// <para>三种典型调用：</para>
        /// <list type="bullet">
        /// <item><description><c>LaunchAsync()</c>：零配置启动。有已安装版本（persistentDataPath/QuarkAsset）时用已安装版本，
        /// 否则用随包版本（streamingAssetsPath/QuarkAsset）。</description></item>
        /// <item><description><c>LaunchAsync(remoteUrl)</c>：先检查并下载远端更新，安装清单后启动；
        /// 更新失败时默认回退到随包版本。</description></item>
        /// <item><description><c>LaunchAsync(aesKey: "你的密钥")</c>：清单加密时补充密钥，其余保持默认。</description></item>
        /// </list>
        /// <para>启动过程中，Local 包体始终从随包根读取；Remote 包体始终从已安装根读取。
        /// 重复启动会先释放旧模式的 Bundle 与寻址信息，已有的加载句柄随资源一起失效。</para>
        /// <para>返回的句柄支持 <c>yield return</c>、<c>await</c>、<c>Task</c> 和 <c>Completed</c>；
        /// 用 <c>IsSucceeded</c> / <c>Error</c> 判断结果。</para>
        /// </summary>
        /// <param name="remoteUrl">远端资源根地址；为空或 null 时只启动本地版本</param>
        /// <param name="aesKey">清单加密密钥；清单未加密或 null 时留空</param>
        /// <param name="encryptionOffset">AssetBundle 偏移加密值；未加密为 0</param>
        /// <param name="fallbackToStreaming">远端更新失败时是否回退到随包版本</param>
        /// <param name="onSuccess">启动成功回调，可为 null</param>
        /// <param name="onFailure">启动失败回调，参数为错误信息，可为 null</param>
        /// <returns>本次启动的操作句柄</returns>
        public static QuarkOperationHandle<bool> LaunchAsync(
            string remoteUrl = null,
            string aesKey = null,
            ulong encryptionOffset = 0,
            bool fallbackToStreaming = true,
            Action onSuccess = null,
            Action<string> onFailure = null)
        {
            var options = new QuarkLaunchOptions
            {
                RemoteUrl = remoteUrl ?? string.Empty,
                AesKey = aesKey ?? string.Empty,
                EncryptionOffset = encryptionOffset,
                FallbackToStreaming = fallbackToStreaming
            };
            return LaunchAsync(options, onSuccess, onFailure);
        }

        /// <summary>
        /// 使用完整参数启动 QuarkAsset。
        /// <para>未修改的默认参数等价于 <c>LaunchAsync()</c>；设置 <see cref="QuarkLaunchOptions.RemoteUrl"/>
        /// 等价于传入远端地址进行更新后启动。只有在需要指定自定义根目录、强制读取某一侧清单或
        /// 同时配置多项参数时才需要本重载。</para>
        /// </summary>
        /// <param name="options">启动参数；为 null 时使用默认值</param>
        /// <param name="onSuccess">启动成功回调，可为 null</param>
        /// <param name="onFailure">启动失败回调，参数为错误信息，可为 null</param>
        /// <returns>本次启动的操作句柄</returns>
        public static QuarkOperationHandle<bool> LaunchAsync(
            QuarkLaunchOptions options,
            Action onSuccess = null,
            Action<string> onFailure = null)
        {
            var handle = new QuarkOperationHandle<bool>();
            AttachLaunchCallbacks(handle, onSuccess, onFailure);
            if (IsLaunching)
            {
                handle.Fail("QuarkResources 正在启动中，请等待当前启动完成。");
                return handle;
            }
            var launchOptions = (options ?? new QuarkLaunchOptions()).Clone();
            string validationError;
            if (!TryValidateLaunchOptions(launchOptions, out validationError))
            {
                handle.Fail(validationError);
                return handle;
            }
            activeLaunch = handle;
            try
            {
                QuarkUtility.Unity.CheckCoroutineProvider();
                var routine = string.IsNullOrEmpty(launchOptions.RemoteUrl)
                    ? EnumLocalLaunch(handle, launchOptions)
                    : EnumRemoteUpdateLaunch(handle, launchOptions);
                QuarkUtility.Unity.StartCoroutine(routine);
            }
            catch (Exception e)
            {
                FinishLaunch(handle, false, "启动失败：" + e.Message);
            }
            return handle;
        }

        /// <summary>
        /// 使用已经加载好的清单立即启动 AssetBundle 模式（同步）。
        /// <para>一般不需要调用：<c>LaunchAsync(QuarkLaunchOptions, ...)</c> 会读取清单。
        /// 只有需要自行加载清单或自定义 Bundle 根目录时才使用本方法。</para>
        /// <para>参数中只使用 <see cref="QuarkLaunchOptions.AesKey"/>、
        /// <see cref="QuarkLaunchOptions.EncryptionOffset"/>、
        /// <see cref="QuarkLaunchOptions.StreamingRoot"/> 与
        /// <see cref="QuarkLaunchOptions.PersistentRoot"/>；
        /// <see cref="QuarkLaunchOptions.Source"/> 不生效，<see cref="QuarkLaunchOptions.RemoteUrl"/>
        /// 必须为空（本方法不执行更新）。</para>
        /// <para>Local（Remote=false）包体从 StreamingRoot 读取，Remote（Remote=true）包体从 PersistentRoot 读取。</para>
        /// </summary>
        /// <param name="manifest">已经解析的清单</param>
        /// <param name="options">Bundle 根目录、密钥与偏移；为 null 时使用默认值</param>
        public static void Launch(QuarkManifest manifest, QuarkLaunchOptions options = null)
        {
            if (manifest == null)
                throw new ArgumentNullException("manifest");
            if (manifest.BundleInfoDict == null)
                throw new ArgumentException("清单的 BundleInfoDict 为空，无法启动。", "manifest");
            if (IsLaunching)
                throw new InvalidOperationException("QuarkResources 正在启动中，请等待当前启动完成。");
            var launchOptions = (options ?? new QuarkLaunchOptions()).Clone();
            if (!string.IsNullOrEmpty(launchOptions.RemoteUrl))
                throw new ArgumentException("Launch(manifest, options) 不执行远端更新；请清空 RemoteUrl，或使用 LaunchAsync。", "options");
            string validationError;
            if (!TryValidateLaunchOptions(launchOptions, out validationError))
                throw new ArgumentException(validationError, "options");
            try
            {
                LaunchManifestInternal(manifest, launchOptions);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException("启动 AssetBundle 模式失败：" + e.Message, e);
            }
        }

#if UNITY_EDITOR
        /// <summary>
        /// 仅编辑器使用：用 Play Mode 生成的 <see cref="QuarkDataset"/> 直接加载工程资源，不打包。
        /// <para>初始化是同步完成的，返回的句柄立即处于完成状态，仍支持 <c>yield return</c> / <c>await</c> / 回调。</para>
        /// </summary>
        /// <param name="dataset">由 QuarkAsset 的 Play Mode 页签生成的 Dataset</param>
        /// <param name="onSuccess">启动成功回调，可为 null</param>
        /// <param name="onFailure">启动失败回调，参数为错误信息，可为 null</param>
        /// <returns>已完成的操作句柄</returns>
        public static QuarkOperationHandle<bool> LaunchEditorAsync(
            QuarkDataset dataset,
            Action onSuccess = null,
            Action<string> onFailure = null)
        {
            var handle = new QuarkOperationHandle<bool>();
            AttachLaunchCallbacks(handle, onSuccess, onFailure);
            if (IsLaunching)
            {
                handle.Fail("QuarkResources 正在启动中，请等待当前启动完成。");
                return handle;
            }
            if (dataset == null)
            {
                handle.Fail("dataset 为空：请先在 QuarkAsset 的 Play Mode 页签生成 Dataset，或在 Inspector 中指定。");
                return handle;
            }
            try
            {
                LaunchDatasetInternal(dataset);
            }
            catch (Exception e)
            {
                handle.Fail("启动 AssetDatabase 模式失败：" + e.Message);
                return handle;
            }
            handle.Complete(true);
            return handle;
        }
#endif

        /// <summary>
        /// 本地启动：按 Source 读取清单并启动；Auto 在已安装清单不可用时自动回退到随包清单。
        /// </summary>
        static IEnumerator EnumLocalLaunch(QuarkOperationHandle<bool> handle, QuarkLaunchOptions options)
        {
            handle.SetProgress(0.05f);
            string persistentRoot = ResolvePersistentRoot(options);
            string streamingRoot = ResolveStreamingRoot(options);
            QuarkManifest manifest = null;
            string error = null;
            bool loaded = false;

            if (options.Source == QuarkLaunchSource.Auto || options.Source == QuarkLaunchSource.PersistentDataPath)
            {
                string persistentManifestPath = Path.Combine(persistentRoot, QuarkConstant.MANIFEST_NAME);
                if (options.Source == QuarkLaunchSource.PersistentDataPath || File.Exists(persistentManifestPath))
                {
                    string persistentError;
                    loaded = TryLoadManifestFromFile(persistentManifestPath, options.AesKey, out manifest, out persistentError);
                    if (!loaded)
                    {
                        if (options.Source == QuarkLaunchSource.PersistentDataPath)
                            error = persistentError;
                        else
                            QuarkUtility.LogWarning("[QuarkAsset] 已安装清单不可用，改用随包清单：" + persistentError);
                    }
                }
            }

            if (!loaded && options.Source != QuarkLaunchSource.PersistentDataPath)
            {
                handle.SetProgress(0.2f);
                QuarkManifest streamingManifest = null;
                string streamingError = null;
                yield return LoadStreamingManifest(streamingRoot, options.AesKey, (loadedManifest, loadError) =>
                {
                    streamingManifest = loadedManifest;
                    streamingError = loadError;
                });
                manifest = streamingManifest;
                loaded = manifest != null;
                error = streamingError;
            }

            if (!loaded)
            {
                FinishLaunch(handle, false, string.IsNullOrEmpty(error) ? "未找到可用的资源清单。" : error);
                yield break;
            }

            handle.SetProgress(0.85f);
            try
            {
                LaunchManifestInternal(manifest, options);
            }
            catch (Exception e)
            {
                FinishLaunch(handle, false, "启动 AssetBundle 模式失败：" + e.Message);
                yield break;
            }
            FinishLaunch(handle, true, null);
        }

        /// <summary>
        /// 远端更新后启动：检查 → 下载并安装清单 → 启动；失败时按参数回退到随包清单。
        /// </summary>
        static IEnumerator EnumRemoteUpdateLaunch(QuarkOperationHandle<bool> handle, QuarkLaunchOptions options)
        {
            handle.SetProgress(0.02f);
            string streamingRoot = ResolveStreamingRoot(options);
            string persistentRoot = ResolvePersistentRoot(options);
            var settings = QuarkUpdateSettings.CreateDefault();
            settings.RemoteUrl = options.RemoteUrl;
            settings.PersistentRoot = persistentRoot;
            settings.StreamingBundleRoot = streamingRoot;
            settings.AesKey = options.AesKey ?? string.Empty;

            QuarkUpdateManager updater = new QuarkUpdateManager(settings);
            QuarkManifest manifest = null;
            string updateError = null;
            string lastError = null;
            bool completed = false;
            bool updateStarted = false;

            updater.OnCheckProgress += (phase, progress) =>
                handle.SetProgress(Mathf.Clamp01(progress) * 0.2f);
            updater.OnUpdateProgress += progress =>
                handle.SetProgress(0.2f + Mathf.Clamp01(progress.Progress) * 0.65f);
            updater.OnError += error => { lastError = error; };
            updater.OnCheckCompleted += plan =>
            {
                if (completed)
                    return;
                if (plan == null)
                {
                    updateError = string.IsNullOrEmpty(lastError) ? "更新检查失败" : lastError;
                    completed = true;
                    return;
                }
                if (updateStarted)
                    return;
                updateStarted = true;
                try
                {
                    // 没有下载项时也会同步走安装流程，因此调用后 completed 可能已经为 true。
                    updater.StartUpdate();
                }
                catch (Exception e)
                {
                    if (!completed)
                    {
                        updateError = "资源更新失败：" + e.Message;
                        completed = true;
                    }
                }
            };
            updater.OnUpdateCompleted += result =>
            {
                if (completed)
                    return;
                if (result != null && result.Success)
                {
                    manifest = result.Manifest != null ? result.Manifest : updater.LocalManifest;
                    if (manifest == null)
                        updateError = "更新成功但未取得本地清单";
                }
                else
                {
                    updateError = result != null && !string.IsNullOrEmpty(result.Error)
                        ? result.Error
                        : (string.IsNullOrEmpty(lastError) ? "资源更新失败" : lastError);
                }
                completed = true;
            };

            try
            {
                updater.CheckForUpdates();
            }
            catch (Exception e)
            {
                completed = true;
                updateError = "更新检查失败：" + e.Message;
            }
            while (!completed)
                yield return null;

            if (manifest != null)
            {
                handle.SetProgress(0.9f);
                try
                {
                    LaunchManifestInternal(manifest, options);
                }
                catch (Exception e)
                {
                    FinishLaunch(handle, false, "更新完成但启动 AssetBundle 模式失败：" + e.Message);
                    yield break;
                }
                FinishLaunch(handle, true, null);
                yield break;
            }

            updateError = string.IsNullOrEmpty(updateError) ? "资源更新失败" : updateError;
            if (!options.FallbackToStreaming)
            {
                FinishLaunch(handle, false, "更新失败：" + updateError);
                yield break;
            }

            QuarkUtility.LogWarning("[QuarkAsset] 更新失败，回退到随包版本：" + updateError);
            handle.SetProgress(0.9f);
            QuarkManifest fallbackManifest = null;
            string fallbackError = null;
            yield return LoadStreamingManifest(streamingRoot, options.AesKey, (loadedManifest, loadError) =>
            {
                fallbackManifest = loadedManifest;
                fallbackError = loadError;
            });
            if (fallbackManifest == null)
            {
                FinishLaunch(handle, false,
                    "更新失败：" + updateError + "；回退启动失败：" +
                    (string.IsNullOrEmpty(fallbackError) ? "未找到可用的随包清单" : fallbackError));
                yield break;
            }
            try
            {
                LaunchManifestInternal(fallbackManifest, options);
            }
            catch (Exception e)
            {
                FinishLaunch(handle, false, "更新失败：" + updateError + "；回退启动失败：" + e.Message);
                yield break;
            }
            FinishLaunch(handle, true, null);
        }

        /// <summary>
        /// 把清单与路径写入运行时并切换为 AssetBundle 模式。
        /// 先清空上一轮的两种 Loader，避免重复启动后仍留下旧寻址信息或旧 Bundle。
        /// </summary>
        static void LaunchManifestInternal(QuarkManifest manifest, QuarkLaunchOptions options)
        {
            string persistentRoot = ResolvePersistentRoot(options);
            string streamingRoot = ResolveStreamingRoot(options);

            quarkLoadModeProvider.ResetLoader(QuarkLoadMode.AssetBundle);
            quarkLoadModeProvider.ResetLoader(QuarkLoadMode.AssetDatabase);
            QuarkDataProxy.QuarkAssetLoadMode = QuarkLoadMode.None;

            QuarkDataProxy.QuarkAesEncryptionKey = options.AesKey ?? string.Empty;
            QuarkDataProxy.QuarkEncryptionOffset = options.EncryptionOffset;
            QuarkDataProxy.PersistentPath = persistentRoot;
            // 始终显式设置随包根：Remote=true 的 Bundle 来自 PersistentPath，其余来自 StreamingPath。
            QuarkDataProxy.StreamingPath = streamingRoot;
            QuarkDataProxy.QuarkAssetDataset = null;
            QuarkDataProxy.QuarkManifest = manifest;
            quarkLoadModeProvider.SetAssetBundleModeManifest(manifest);
            QuarkDataProxy.QuarkAssetLoadMode = QuarkLoadMode.AssetBundle;
        }

#if UNITY_EDITOR
        static void LaunchDatasetInternal(QuarkDataset dataset)
        {
            quarkLoadModeProvider.ResetLoader(QuarkLoadMode.AssetDatabase);
            quarkLoadModeProvider.ResetLoader(QuarkLoadMode.AssetBundle);
            QuarkDataProxy.QuarkAssetLoadMode = QuarkLoadMode.None;

            QuarkDataProxy.PersistentPath = string.Empty;
            QuarkDataProxy.StreamingPath = string.Empty;
            QuarkDataProxy.QuarkAesEncryptionKey = string.Empty;
            QuarkDataProxy.QuarkEncryptionOffset = 0;
            QuarkDataProxy.QuarkManifest = null;
            QuarkDataProxy.QuarkAssetDataset = dataset;
            quarkLoadModeProvider.SetAssetDatabaseModeDataset(dataset);
            QuarkDataProxy.QuarkAssetLoadMode = QuarkLoadMode.AssetDatabase;
        }
#endif

        static bool TryValidateLaunchOptions(QuarkLaunchOptions options, out string error)
        {
            error = null;
            if (!string.IsNullOrEmpty(options.AesKey))
            {
                try
                {
                    QuarkUtility.GenerateBytesAESKey(options.AesKey);
                }
                catch (Exception e)
                {
                    error = "AesKey 无效：必须是 UTF-8 长度 16/24/32 的字符串（" + e.Message + "）";
                    return false;
                }
            }
            if (options.Source != QuarkLaunchSource.Auto
                && options.Source != QuarkLaunchSource.StreamingAssets
                && options.Source != QuarkLaunchSource.PersistentDataPath)
            {
                error = "未知的本地清单来源：" + options.Source;
                return false;
            }
            return true;
        }

        static string ResolveStreamingRoot(QuarkLaunchOptions options)
        {
            return string.IsNullOrEmpty(options.StreamingRoot)
                ? Path.Combine(Application.streamingAssetsPath, QuarkConstant.SYSTEM_NAME)
                : options.StreamingRoot;
        }

        static string ResolvePersistentRoot(QuarkLaunchOptions options)
        {
            return string.IsNullOrEmpty(options.PersistentRoot)
                ? Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME)
                : options.PersistentRoot;
        }

        static bool TryLoadManifestFromFile(string manifestPath, string aesKey, out QuarkManifest manifest, out string error)
        {
            manifest = null;
            if (!File.Exists(manifestPath))
            {
                error = "未找到本地清单：" + manifestPath;
                return false;
            }
            string content;
            if (!QuarkManifestIO.TryReadText(manifestPath, out content))
            {
                error = "读取本地清单失败：" + manifestPath;
                return false;
            }
            if (!QuarkManifestIO.TryParse(content, aesKey, out manifest, out error))
            {
                error = "解析本地清单失败：" + manifestPath + "：" + error;
                return false;
            }
            return true;
        }

        /// <summary>
        /// 用 UnityWebRequest 读取随包清单，兼容 Editor / 桌面文件路径与移动端的 StreamingAssets URL。
        /// </summary>
        static IEnumerator LoadStreamingManifest(string root, string aesKey, Action<QuarkManifest, string> onDone)
        {
            string url = QuarkUtility.PlatformPerfix + Path.Combine(root, QuarkConstant.MANIFEST_NAME);
            UnityWebRequest request = null;
            string createError = null;
            try
            {
                request = UnityWebRequest.Get(url);
            }
            catch (Exception e)
            {
                createError = e.Message;
            }
            if (request == null)
            {
                onDone(null, "创建清单请求失败：" + url + "：" + (createError ?? "未知错误"));
                yield break;
            }

            using (request)
            {
                UnityWebRequestAsyncOperation operation = null;
                string sendError = null;
                try
                {
                    operation = request.SendWebRequest();
                }
                catch (Exception e)
                {
                    sendError = e.Message;
                }
                if (operation == null)
                {
                    onDone(null, "读取随包清单失败：" + url + "：" + (sendError ?? "未知错误"));
                    yield break;
                }
                while (!operation.isDone)
                    yield return null;

                bool failed;
#if UNITY_2020_1_OR_NEWER
                failed = request.result == UnityWebRequest.Result.ConnectionError
                    || request.result == UnityWebRequest.Result.ProtocolError;
#else
                failed = request.isNetworkError || request.isHttpError;
#endif
                if (failed)
                {
                    string requestError = request.error;
                    if (string.IsNullOrEmpty(requestError))
                        requestError = "HTTP " + request.responseCode;
                    onDone(null, "读取随包清单失败：" + url + "：" + requestError);
                    yield break;
                }

                QuarkManifest manifest;
                string parseError;
                if (!QuarkManifestIO.TryParse(request.downloadHandler.text, aesKey, out manifest, out parseError))
                {
                    onDone(null, "解析随包清单失败：" + url + "：" + parseError);
                    yield break;
                }
                onDone(manifest, null);
            }
        }

        static void AttachLaunchCallbacks(QuarkOperationHandle<bool> handle, Action onSuccess, Action<string> onFailure)
        {
            if (onSuccess == null && onFailure == null)
                return;
            handle.Completed += operation =>
            {
                if (operation.IsSucceeded)
                {
                    if (onSuccess != null)
                        onSuccess();
                }
                else if (onFailure != null)
                {
                    onFailure(operation.Error);
                }
            };
        }

        static void FinishLaunch(QuarkOperationHandle<bool> handle, bool succeeded, string error)
        {
            if (ReferenceEquals(activeLaunch, handle))
                activeLaunch = null;
            if (succeeded)
                handle.Complete(true);
            else
                handle.Fail(error);
        }
    }
}
