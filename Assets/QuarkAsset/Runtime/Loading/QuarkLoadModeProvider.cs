using Quark.Asset;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Quark.Loader
{
    internal class QuarkLoadModeProvider
    {
        Dictionary<QuarkLoadMode, QuarkAssetLoader> quarkLoaderDict;
        QuarkAssetDatabaseLoader assetDatabaseLoader;
        QuarkAssetBundleLoader assetBundleLoader;
        public QuarkLoadModeProvider()
        {
            quarkLoaderDict = new Dictionary<QuarkLoadMode, QuarkAssetLoader>();
            assetDatabaseLoader = new QuarkAssetDatabaseLoader();
            assetBundleLoader = new QuarkAssetBundleLoader();
            quarkLoaderDict[QuarkLoadMode.AssetDatabase] = assetDatabaseLoader;
            quarkLoaderDict[QuarkLoadMode.AssetBundle] = assetBundleLoader;
        }
        internal void SetAssetBundleModeMergedManifest(QuarkMergedManifest mergedManifest)
        {
            assetBundleLoader.SetMergedManifest(mergedManifest);
        }
        /// <summary>
        /// 设置Manifest；
        /// 用于assetbundle模式；
        /// </summary>
        /// <param name="manifest">Manifest文件</param>
        internal void SetAssetBundleModeManifest(QuarkManifest manifest)
        {
            assetBundleLoader.SetManifest(manifest);
        }
        /// <summary>
        /// 用于Editor开发模式；
        /// 对QuarkAssetDataset进行编码
        /// </summary>
        /// <param name="dataset">QuarkAssetDataset对象</param>
        internal void SetAssetDatabaseModeDataset(QuarkDataset dataset)
        {
            assetDatabaseLoader.SetDataset(dataset);
        }
        internal QuarkOperationHandle<bool> PreloadAssetBundles(IEnumerable<string> bundleNames, bool async)
        {
            switch (QuarkDataProxy.QuarkAssetLoadMode)
            {
                case QuarkLoadMode.AssetBundle:
                    return assetBundleLoader.PreloadAssetBundles(bundleNames, async);
                case QuarkLoadMode.AssetDatabase:
                    // AssetDatabase 模式下没有需要预热的包体；保持调用方代码两种模式行为一致。
                    return SucceededBool();
                default:
                    return QuarkBatchLoadUtil.Failed<bool>("Quark load mode is not initialized.");
            }
        }
        internal QuarkOperationHandle<bool> Preload(IEnumerable<string> addresses, bool async)
        {
            switch (QuarkDataProxy.QuarkAssetLoadMode)
            {
                case QuarkLoadMode.AssetBundle:
                    return assetBundleLoader.Preload(addresses, async);
                case QuarkLoadMode.AssetDatabase:
                    return SucceededBool();
                default:
                    return QuarkBatchLoadUtil.Failed<bool>("Quark load mode is not initialized.");
            }
        }
        internal QuarkOperationHandle<Object[]> LoadAssets(IEnumerable<string> addresses, Type type, bool async)
        {
            switch (QuarkDataProxy.QuarkAssetLoadMode)
            {
                case QuarkLoadMode.AssetBundle:
                    return assetBundleLoader.LoadAssets(addresses, type, async);
                case QuarkLoadMode.AssetDatabase:
                    return assetDatabaseLoader.LoadAssets(addresses, type);
                default:
                    return QuarkBatchLoadUtil.Failed<Object[]>("Quark load mode is not initialized.");
            }
        }
        internal QuarkOperationHandle<T[]> LoadAssets<T>(IEnumerable<string> addresses, bool async) where T : Object
        {
            switch (QuarkDataProxy.QuarkAssetLoadMode)
            {
                case QuarkLoadMode.AssetBundle:
                    return assetBundleLoader.LoadAssets<T>(addresses, async);
                case QuarkLoadMode.AssetDatabase:
                    return assetDatabaseLoader.LoadAssets<T>(addresses);
                default:
                    return QuarkBatchLoadUtil.Failed<T[]>("Quark load mode is not initialized.");
            }
        }
        static QuarkOperationHandle<bool> SucceededBool()
        {
            var operation = new QuarkOperationHandle<bool>();
            operation.Complete(true);
            return operation;
        }
        internal string GetBuildVersion()
        {
            string version = QuarkConstant.NONE;
            switch (QuarkDataProxy.QuarkAssetLoadMode)
            {
                case QuarkLoadMode.None:
                    version = QuarkConstant.LOAD_MODE_NONE;
                    break;
                case QuarkLoadMode.AssetDatabase:
                    version = QuarkDataProxy.QuarkAssetDataset == null ? QuarkConstant.NO_ASSET_DATASET : QuarkConstant.ASSET_DATASET;
                    break;
                case QuarkLoadMode.AssetBundle:
                    version = $"{ QuarkDataProxy.BuildVersion}_{QuarkDataProxy.InternalBuildVersion}";
                    break;
            }
            return version;
        }
        internal T LoadAsset<T>(string assetName)
where T : UnityEngine.Object
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAsset<T>(assetName);
            return null;
        }
        internal Object LoadAsset(string assetName, Type type)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAsset(assetName, type);
            return null;
        }
        internal GameObject LoadPrefab(string assetName, bool instantiate)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadPrefab(assetName, instantiate);
            return null;
        }
        internal T[] LoadMainAndSubAssets<T>(string assetName) where T : Object
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadMainAndSubAssets<T>(assetName);
            return null;
        }
        internal Object[] LoadMainAndSubAssets(string assetName, Type type)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadMainAndSubAssets(assetName, type);
            return null;
        }
        internal Object[] LoadAllAssets(string assetBundleName)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAllAssets(assetBundleName);
            return null;
        }
        internal QuarkOperationHandle<T> LoadAssetAsync<T>(string assetName)
            where T : UnityEngine.Object
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAssetAsync<T>(assetName);
            return QuarkBatchLoadUtil.Failed<T>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<Object> LoadAssetAsync(string assetName, Type type)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAssetAsync(assetName, type);
            return QuarkBatchLoadUtil.Failed<Object>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, bool instantiate)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadPrefabAsync(assetName, instantiate);
            return QuarkBatchLoadUtil.Failed<GameObject>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<T[]> LoadMainAndSubAssetsAsync<T>(string assetName) where T : Object
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadMainAndSubAssetsAsync<T>(assetName);
            return QuarkBatchLoadUtil.Failed<T[]>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<Object[]> LoadMainAndSubAssetsAsync(string assetName, Type type)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadMainAndSubAssetsAsync(assetName, type);
            return QuarkBatchLoadUtil.Failed<Object[]>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<Object[]> LoadAllAssetAsync(string assetBundleName)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadAllAssetAsync(assetBundleName);
            return QuarkBatchLoadUtil.Failed<Object[]>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Func<float> progressProvider, Action<float> progress, Func<bool> condition, bool additive = false)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.LoadSceneAsync(sceneName, progressProvider, progress, condition, additive);
            return QuarkBatchLoadUtil.Failed<Scene>("Quark load mode is not initialized.");
        }
        internal void UnloadAsset(string assetName)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                loader.UnloadAsset(assetName);
        }
        internal void UnloadAllAssetBundle(bool unloadAllLoadedObjects = true)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                loader.UnloadAllAssetBundle(unloadAllLoadedObjects);
        }
        internal void UnloadAssetBundle(string assetBundleName, bool unloadAllLoadedObjects = true)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                loader.UnloadAssetBundle(assetBundleName, unloadAllLoadedObjects);
        }
        internal void ResetLoader(QuarkLoadMode loadMode)
        {
            if (quarkLoaderDict.TryGetValue(loadMode, out var loader))
                loader.ResetLoader();
        }
        internal QuarkOperationHandle<bool> UnloadSceneAsync(string sceneName, Action<float> progress)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.UnloadSceneAsync(sceneName, progress);
            return QuarkBatchLoadUtil.Failed<bool>("Quark load mode is not initialized.");
        }
        internal QuarkOperationHandle<bool> UnloadAllSceneAsync(Action<float> progress)
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.UnloadAllSceneAsync(progress);
            return QuarkBatchLoadUtil.Failed<bool>("Quark load mode is not initialized.");
        }
        internal bool GetObjectInfo(string assetName, out QuarkObjectState info)
        {
            info = QuarkObjectState.None;
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.GetObjectInfo(assetName, out info);
            return false;
        }
        internal bool GetBundleInfo(string bundleName, out QuarkBundleState info)
        {
            info = QuarkBundleState.None;
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.GetBundleInfo(bundleName, out info);
            return false;
        }
        internal QuarkObjectState[] GetAllLoadedObjectInfo()
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.GetAllLoadedObjectInfo();
            return new QuarkObjectState[0];
        }
        internal QuarkBundleState[] GetAllBundleInfo()
        {
            if (quarkLoaderDict.TryGetValue(QuarkDataProxy.QuarkAssetLoadMode, out var loader))
                return loader.GetAllBundleInfo();
            return new QuarkBundleState[0];
        }
    }
}
