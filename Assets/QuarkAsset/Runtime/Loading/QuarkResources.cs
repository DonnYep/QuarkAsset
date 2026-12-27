using Quark.Asset;
using Quark.Loader;
using Quark.Manifest;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
namespace Quark
{
    public static partial class QuarkResources
    {
        static QuarkManifestRequester quarkManifestRequester;
        static QuarkLoadModeProvider quarkLoadModeProvider
            = new QuarkLoadModeProvider();
        public static QuarkLoadMode QuarkLoadMode
        {
            get { return QuarkDataProxy.QuarkAssetLoadMode; }
            set { QuarkDataProxy.QuarkAssetLoadMode = value; }
        }
        /// <summary>
        /// 文件清单获取器
        /// </summary>
        public static QuarkManifestRequester QuarkManifestRequester
        {
            get
            {
                if (quarkManifestRequester == null)
                    quarkManifestRequester = new QuarkManifestRequester();
                return quarkManifestRequester;
            }
        }
        public static void LaunchAssetBundleMode(QuarkMergedManifest mergedManifest, string persistentPath, string diffPersistentPath, string manifestAesKey = "", ulong encryptionOffset = 0)
        {
            QuarkLoadMode = QuarkLoadMode.AssetBundle;
            QuarkDataProxy.QuarkEncryptionOffset = encryptionOffset;
            QuarkDataProxy.QuarkAesEncryptionKey = manifestAesKey;
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = string.Empty;
            QuarkDataProxy.DiffPersistentPath = diffPersistentPath;
            quarkLoadModeProvider.SetAssetBundleModeMergedManifest(mergedManifest);
        }
        public static void LaunchAssetBundleMode(QuarkManifest manifest, string persistentPath, QuarkManifest diffManifest, string diffPersistentPath, string manifestAesKey = "", ulong encryptionOffset = 0)
        {
            QuarkLoadMode = QuarkLoadMode.AssetBundle;
            QuarkDataProxy.QuarkEncryptionOffset = encryptionOffset;
            QuarkDataProxy.QuarkAesEncryptionKey = manifestAesKey;
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = string.Empty;
            QuarkDataProxy.DiffPersistentPath = diffPersistentPath;
            QuarkUtility.Manifest.MergeManifest(manifest, diffManifest, out var mergeManifest);
            quarkLoadModeProvider.SetAssetBundleModeMergedManifest(mergeManifest);
        }
        /// <summary>
        /// launch quark assetBundle mode, local file only!
        /// </summary>
        /// <param name="persistentPath">directory path</param>
        /// <param name="manifestAesKey">ase key for manifest file</param>
        /// <param name="encryptionOffset">bundle encryption offset</param>
        public static void LaunchAssetBundleMode(string persistentPath, Action onSuccess, Action<string> onFailure, string manifestAesKey = "", ulong encryptionOffset = 0)
        {
            QuarkLoadMode = QuarkLoadMode.AssetBundle;
            QuarkDataProxy.QuarkEncryptionOffset = encryptionOffset;
            QuarkDataProxy.QuarkAesEncryptionKey = manifestAesKey;
            var aesKeyBytes = QuarkUtility.GenerateBytesAESKey(manifestAesKey);
            string uri = string.Empty;
            uri = QuarkUtility.PlatformPerfix + Path.Combine(persistentPath, QuarkConstant.MANIFEST_NAME);
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = string.Empty;
            QuarkManifestRequester.AddTask(uri, aesKeyBytes, (manifest) =>
            {
                quarkLoadModeProvider.SetAssetBundleModeManifest(manifest);
                onSuccess?.Invoke();
            },
            (error) =>
            {
                onFailure?.Invoke(error);
            });
            QuarkManifestRequester.StartRequestManifest();
        }
        /// <summary>
        /// launch quark assetBundle mode, local file only!
        /// </summary>
        /// <param name="manifest">quark manifest</param>
        /// <param name="persistentPath">directory path</param>
        /// <param name="manifestAesKey">ase key for manifest file</param>
        /// <param name="encryptionOffset">bundle encryption offset</param>
        public static void LaunchAssetBundleMode(QuarkManifest manifest, string persistentPath, string manifestAesKey = "", ulong encryptionOffset = 0)
        {
            QuarkLoadMode = QuarkLoadMode.AssetBundle;
            QuarkDataProxy.QuarkEncryptionOffset = encryptionOffset;
            QuarkDataProxy.QuarkAesEncryptionKey = manifestAesKey;
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = string.Empty;
            quarkLoadModeProvider.SetAssetBundleModeManifest(manifest);
        }
        /// <summary>
        /// 使用已加载的清单启动 AssetBundle 模式，并显式区分随包与热更根目录。
        /// <para>清单中 Remote=true 的 Bundle 从 persistentPath 加载，其余从 streamingPath 加载。</para>
        /// </summary>
        public static void LaunchAssetBundleMode(QuarkManifest manifest, string persistentPath, string streamingPath, string manifestAesKey, ulong encryptionOffset)
        {
            QuarkLoadMode = QuarkLoadMode.AssetBundle;
            QuarkDataProxy.QuarkEncryptionOffset = encryptionOffset;
            QuarkDataProxy.QuarkAesEncryptionKey = manifestAesKey;
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = streamingPath;
            QuarkDataProxy.DiffPersistentPath = string.Empty;
            quarkLoadModeProvider.SetAssetBundleModeManifest(manifest);
        }
        /// <summary>
        /// 从指定目录读取清单后启动 AssetBundle 模式；
        /// 清单目录与 Bundle 的持久化 / 随包根可以不同（用于统一热更启动流程）。
        /// </summary>
        public static void LaunchAssetBundleModeFromPath(string manifestRoot, string persistentPath, string streamingPath, Action onSuccess, Action<string> onFailure, string manifestAesKey = "", ulong encryptionOffset = 0)
        {
            var aesKeyBytes = QuarkUtility.GenerateBytesAESKey(manifestAesKey);
            string uri = QuarkUtility.PlatformPerfix + Path.Combine(manifestRoot, QuarkConstant.MANIFEST_NAME);
            QuarkManifestRequester.AddTask(uri, aesKeyBytes, manifest =>
            {
                LaunchAssetBundleMode(manifest, persistentPath, streamingPath, manifestAesKey, encryptionOffset);
                onSuccess?.Invoke();
            }, error =>
            {
                onFailure?.Invoke(error);
            });
            QuarkManifestRequester.StartRequestManifest();
        }
        /// <summary>
        /// launch quark assetDatabase mode, editor only!
        /// </summary>
        /// <param name="quarkDataset">dataset</param>
        public static void LaunchAssetDatabaseMode(QuarkDataset quarkDataset, Action onSuccess, Action<string> onFailure)
        {
            QuarkLoadMode = QuarkLoadMode.AssetDatabase;
            if (quarkDataset == null)
            {
                onFailure?.Invoke("quarkDataset is null !");
                return;
            }
            SetAssetDatabaseModeDataset(quarkDataset);
            onSuccess?.Invoke();
        }
        /// <summary>
        /// 设置Manifest；
        /// 用于assetbundle模式；
        /// </summary>
        /// <param name="manifest">Manifest文件</param>
        /// <param name="persistentPath">local persistent path</param>
        public static void SetAssetBundleModeManifest(QuarkManifest manifest, string persistentPath)
        {
            QuarkDataProxy.PersistentPath = persistentPath;
            QuarkDataProxy.StreamingPath = string.Empty;
            quarkLoadModeProvider.SetAssetBundleModeManifest(manifest);
        }
        /// <summary>
        /// 用于Editor开发模式；
        /// 对QuarkAssetDataset进行编码
        /// </summary>
        /// <param name="dataset">QuarkAssetDataset对象</param>
        public static void SetAssetDatabaseModeDataset(QuarkDataset dataset)
        {
            quarkLoadModeProvider.SetAssetDatabaseModeDataset(dataset);
        }
        public static string GetBuildVersion()
        {
            return quarkLoadModeProvider.GetBuildVersion();
        }
        public static T LoadAsset<T>(string assetName)
where T : Object
        {
            return quarkLoadModeProvider.LoadAsset<T>(assetName);
        }
        public static Object LoadAsset(string assetName, Type type)
        {
            return quarkLoadModeProvider.LoadAsset(assetName, type);
        }
        /// <summary>
        /// 异步加载单个资源并返回句柄；使用 <c>await handle</c>、<c>yield return handle</c> 或 <c>handle.Completed</c> 等待。
        /// </summary>
        public static QuarkOperationHandle<T> LoadAssetAsync<T>(string assetName, Action<T> callback = null)
            where T : Object
        {
            var handle = quarkLoadModeProvider.LoadAssetAsync<T>(assetName);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        public static QuarkOperationHandle<Object> LoadAssetAsync(string assetName, Type type, Action<Object> callback = null)
        {
            var handle = quarkLoadModeProvider.LoadAssetAsync(assetName, type);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        public static GameObject LoadPrefab(string assetName, bool instantiate = false)
        {
            return quarkLoadModeProvider.LoadPrefab(assetName, instantiate);
        }
        public static T[] LoadMainAndSubAssets<T>(string assetName) where T : Object
        {
            return quarkLoadModeProvider.LoadMainAndSubAssets<T>(assetName);
        }
        public static Object[] LoadMainAndSubAssets(string assetName, Type type)
        {
            return quarkLoadModeProvider.LoadMainAndSubAssets(assetName, type);
        }
        public static Object[] LoadAllAssets(string assetBundleName)
        {
            return quarkLoadModeProvider.LoadAllAssets(assetBundleName);
        }
        public static QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, bool instantiate = false)
        {
            return quarkLoadModeProvider.LoadPrefabAsync(assetName, instantiate);
        }
        public static QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, Action<GameObject> callback, bool instantiate = false)
        {
            var handle = quarkLoadModeProvider.LoadPrefabAsync(assetName, instantiate);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        public static QuarkOperationHandle<T[]> LoadMainAndSubAssetsAsync<T>(string assetName, Action<T[]> callback = null) where T : UnityEngine.Object
        {
            var handle = quarkLoadModeProvider.LoadMainAndSubAssetsAsync<T>(assetName);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        public static QuarkOperationHandle<Object[]> LoadMainAndSubAssetsAsync(string assetName, Type type, Action<Object[]> callback = null)
        {
            var handle = quarkLoadModeProvider.LoadMainAndSubAssetsAsync(assetName, type);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        public static QuarkOperationHandle<Object[]> LoadAllAssetAsync(string assetBundleName, Action<Object[]> callback = null)
        {
            var handle = quarkLoadModeProvider.LoadAllAssetAsync(assetBundleName);
            if (callback != null)
                handle.Completed += op => callback(op.Result);
            return handle;
        }
        /// <summary>
        /// 按 Bundle 名同步预加载（包体 + 全部传递依赖）。
        /// <para>返回的句柄在成功完成时持有这些 Bundle 的引用，使用完毕后调用 <see cref="QuarkOperationHandle{T}.Release"/>。</para>
        /// </summary>
        public static QuarkOperationHandle<bool> PreloadAssetBundles(IEnumerable<string> bundleNames)
        {
            return quarkLoadModeProvider.PreloadAssetBundles(bundleNames, false);
        }
        /// <summary>
        /// 按 Bundle 名异步预加载（包体 + 全部传递依赖）。同一包只发起一次加载，多个等待方共享结果。
        /// </summary>
        public static QuarkOperationHandle<bool> PreloadAssetBundlesAsync(IEnumerable<string> bundleNames, Action<bool> callback = null)
        {
            var operation = quarkLoadModeProvider.PreloadAssetBundles(bundleNames, true);
            if (callback != null)
                operation.Completed += op => callback(op.Result);
            return operation;
        }
        /// <summary>
        /// 按资源 Address 同步预加载其所需 Bundle（包体 + 全部传递依赖），不加载资产本体。
        /// </summary>
        public static QuarkOperationHandle<bool> Preload(IEnumerable<string> addresses)
        {
            return quarkLoadModeProvider.Preload(addresses, false);
        }
        /// <summary>
        /// 按资源 Address 异步预加载其所需 Bundle（包体 + 全部传递依赖），不加载资产本体。
        /// <para>完成后可直接使用同步 <see cref="LoadAsset{T}(string)"/> 逐个加载/实例化，避免每个对象各起一个协程。</para>
        /// </summary>
        public static QuarkOperationHandle<bool> PreloadAsync(IEnumerable<string> addresses, Action<bool> callback = null)
        {
            var operation = quarkLoadModeProvider.Preload(addresses, true);
            if (callback != null)
                operation.Completed += op => callback(op.Result);
            return operation;
        }
        /// <summary>一次性批量加载一组 Address 对应的资产，结果顺序与入参一致。</summary>
        public static QuarkOperationHandle<Object[]> LoadAssets(IEnumerable<string> addresses, Type type)
        {
            return quarkLoadModeProvider.LoadAssets(addresses, type, false);
        }
        /// <summary>一次性批量异步加载一组 Address 对应的资产，结果顺序与入参一致。</summary>
        public static QuarkOperationHandle<Object[]> LoadAssetsAsync(IEnumerable<string> addresses, Type type, Action<Object[]> callback = null)
        {
            var operation = quarkLoadModeProvider.LoadAssets(addresses, type, true);
            if (callback != null)
                operation.Completed += op => callback(op.Result);
            return operation;
        }
        /// <summary>一次性批量加载一组 Address 对应的资产，结果顺序与入参一致。</summary>
        public static QuarkOperationHandle<T[]> LoadAssets<T>(IEnumerable<string> addresses) where T : Object
        {
            return quarkLoadModeProvider.LoadAssets<T>(addresses, false);
        }
        /// <summary>一次性批量异步加载一组 Address 对应的资产，结果顺序与入参一致。</summary>
        public static QuarkOperationHandle<T[]> LoadAssetsAsync<T>(IEnumerable<string> addresses, Action<T[]> callback = null) where T : Object
        {
            var operation = quarkLoadModeProvider.LoadAssets<T>(addresses, true);
            if (callback != null)
                operation.Completed += op => callback(op.Result);
            return operation;
        }
        public static QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, bool additive = false)
        {
            return quarkLoadModeProvider.LoadSceneAsync(sceneName, null, null, null, additive);
        }
        public static QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Action<float> progress, Action callback, bool additive = false)
        {
            var handle = quarkLoadModeProvider.LoadSceneAsync(sceneName, null, progress, null, additive);
            if (callback != null)
                handle.Completed += op => callback();
            return handle;
        }
        public static QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Action<float> progress, Func<bool> condition, Action callback, bool additive = false)
        {
            var handle = quarkLoadModeProvider.LoadSceneAsync(sceneName, null, progress, condition, additive);
            if (callback != null)
                handle.Completed += op => callback();
            return handle;
        }
        public static QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Func<float> progressProvider, Action<float> progress, Func<bool> condition, Action callback, bool additive = false)
        {
            var handle = quarkLoadModeProvider.LoadSceneAsync(sceneName, progressProvider, progress, condition, additive);
            if (callback != null)
                handle.Completed += op => callback();
            return handle;
        }
        public static void UnloadAsset(string assetName)
        {
            quarkLoadModeProvider.UnloadAsset(assetName);
        }
        public static void UnloadAllAssetBundle(bool unloadAllLoadedObjects = true)
        {
            quarkLoadModeProvider.UnloadAllAssetBundle(unloadAllLoadedObjects);
        }
        public static void UnloadAssetBundle(string assetBundleName, bool unloadAllLoadedObjects = true)
        {
            quarkLoadModeProvider.UnloadAssetBundle(assetBundleName, unloadAllLoadedObjects);
        }
        public static QuarkOperationHandle<bool> UnloadSceneAsync(string sceneName, Action<float> progress = null, Action callback = null)
        {
            var handle = quarkLoadModeProvider.UnloadSceneAsync(sceneName, progress);
            if (callback != null)
                handle.Completed += op => callback();
            return handle;
        }
        public static QuarkOperationHandle<bool> UnloadAllSceneAsync(Action<float> progress = null, Action callback = null)
        {
            var handle = quarkLoadModeProvider.UnloadAllSceneAsync(progress);
            if (callback != null)
                handle.Completed += op => callback();
            return handle;
        }
        /// <summary>
        /// 重置清空寻址信息。
        /// </summary>
        public static void ResetLoader(QuarkLoadMode loadMode)
        {
            quarkLoadModeProvider.ResetLoader(loadMode);
        }
        public static bool GetObjectInfo(string assetName, out QuarkObjectState info)
        {
            return quarkLoadModeProvider.GetObjectInfo(assetName, out info);
        }
        public static bool GetBundleInfo(string bundleName, out QuarkBundleState info)
        {
            return quarkLoadModeProvider.GetBundleInfo(bundleName, out info);
        }
        public static QuarkObjectState[] GetAllLoadedObjectInfo()
        {
            return quarkLoadModeProvider.GetAllLoadedObjectInfo();
        }
        public static QuarkBundleState[] GetAllBundleInfo()
        {
            return quarkLoadModeProvider.GetAllBundleInfo();
        }
    }
}
