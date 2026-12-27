using Quark.Loader;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
namespace Quark
{
    /// <summary>
    /// QuarkAsset 运行时统一入口：启动、资源加载、卸载与状态查询。
    /// <para>启动通常只需要一句 <c>QuarkResources.LaunchAsync()</c>；
    /// 需要远端热更新时使用 <c>QuarkResources.LaunchAsync(remoteUrl)</c>。
    /// 启动参数与完整流程见 <see cref="QuarkLaunchOptions"/> 和 QuarkResources.Launch.cs。</para>
    /// </summary>
    public static partial class QuarkResources
    {
        static QuarkLoadModeProvider quarkLoadModeProvider
            = new QuarkLoadModeProvider();
        /// <summary>
        /// 当前加载模式；由启动入口维护，启动前为 <see cref="QuarkLoadMode.None"/>。
        /// </summary>
        public static QuarkLoadMode QuarkLoadMode
        {
            get { return QuarkDataProxy.QuarkAssetLoadMode; }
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
