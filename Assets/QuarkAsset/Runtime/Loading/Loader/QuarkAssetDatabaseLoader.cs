using Quark.Asset;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
namespace Quark.Loader
{
    internal class QuarkAssetDatabaseLoader : QuarkAssetLoader
    {
        /// <summary>
        /// bundleKey===bundleName
        /// </summary>
        readonly Dictionary<string, string> nameBundleKeyDict = new Dictionary<string, string>();
        public QuarkAssetDatabaseLoader()
        {
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        public void SetDataset(QuarkDataset dataset)
        {
            InitDataset(dataset);
        }
        internal QuarkOperationHandle<Object[]> LoadAssets(IEnumerable<string> addresses, Type type)
        {
            var operation = new QuarkOperationHandle<Object[]>();
            string[] addressArray;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(addresses, out addressArray, out error))
            {
                operation.Fail(error);
                return operation;
            }
            if (type == null)
            {
                operation.Fail("Asset type is null.");
                return operation;
            }
            var results = new Object[addressArray.Length];
            int loadedCount = 0;
            for (int i = 0; i < addressArray.Length; i++)
            {
                var address = addressArray[i];
                if (string.IsNullOrEmpty(address))
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Asset address is null or empty at index " + i + ".");
                    return operation;
                }
                Object asset;
                try
                {
                    asset = LoadAsset(address, type);
                }
                catch (Exception e)
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Failed to load asset " + address + ": " + e.Message);
                    return operation;
                }
                if (asset == null)
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Asset not found: " + address);
                    return operation;
                }
                results[i] = asset;
                loadedCount++;
            }
            operation.SetRelease(() =>
            {
                for (int i = 0; i < addressArray.Length; i++)
                    UnloadAsset(addressArray[i]);
                return true;
            });
            operation.Complete(results);
            return operation;
        }
        internal QuarkOperationHandle<T[]> LoadAssets<T>(IEnumerable<string> addresses) where T : Object
        {
            var operation = new QuarkOperationHandle<T[]>();
            string[] addressArray;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(addresses, out addressArray, out error))
            {
                operation.Fail(error);
                return operation;
            }
            var results = new T[addressArray.Length];
            int loadedCount = 0;
            for (int i = 0; i < addressArray.Length; i++)
            {
                var address = addressArray[i];
                if (string.IsNullOrEmpty(address))
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Asset address is null or empty at index " + i + ".");
                    return operation;
                }
                T asset;
                try
                {
                    asset = LoadAsset<T>(address);
                }
                catch (Exception e)
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Failed to load asset " + address + ": " + e.Message);
                    return operation;
                }
                if (asset == null)
                {
                    RollbackLoadedAssets(addressArray, loadedCount);
                    operation.Fail("Asset not found: " + address);
                    return operation;
                }
                results[i] = asset;
                loadedCount++;
            }
            operation.SetRelease(() =>
            {
                for (int i = 0; i < addressArray.Length; i++)
                    UnloadAsset(addressArray[i]);
                return true;
            });
            operation.Complete(results);
            return operation;
        }
        void RollbackLoadedAssets(string[] addresses, int loadedCount)
        {
            for (int i = 0; i < loadedCount; i++)
                UnloadAsset(addresses[i]);
        }
        public override T LoadAsset<T>(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
                throw new ArgumentNullException("Asset name is invalid!");
            T asset = null;
#if UNITY_EDITOR
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
            {
                asset = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(quarkObject.ObjectPath);
                if (asset != null)
                    OnResourceObjectLoad(quarkObject);
            }
#endif
            return asset;
        }
        public override Object LoadAsset(string assetName, Type type)
        {
            if (string.IsNullOrEmpty(assetName))
                throw new ArgumentNullException("Asset name is invalid!");
            Object asset = null;
#if UNITY_EDITOR
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
            {
                asset = UnityEditor.AssetDatabase.LoadAssetAtPath(quarkObject.ObjectPath, type);
                if (asset != null)
                    OnResourceObjectLoad(quarkObject);
            }
#endif
            return asset;
        }
        public override GameObject LoadPrefab(string assetName, bool instantiate)
        {
            var resGGo = LoadAsset<GameObject>(assetName);
            if (instantiate)
                return GameObject.Instantiate(resGGo);
            else
                return resGGo;
        }
        public override T[] LoadMainAndSubAssets<T>(string assetName)
        {
            if (string.IsNullOrEmpty(assetName))
                throw new ArgumentNullException("Asset name is invalid!");
            T[] assets = null;
#if UNITY_EDITOR
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
            {
                var assetObj = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(quarkObject.ObjectPath);
                var length = assetObj.Length;
                assets = new T[length];
                for (int i = 0; i < length; i++)
                {
                    assets[i] = assetObj[i] as T;
                }
                if (assetObj != null)
                    OnResourceObjectLoad(quarkObject);
            }
#endif
            return assets;
        }
        public override Object[] LoadMainAndSubAssets(string assetName, Type type)
        {
            if (string.IsNullOrEmpty(assetName))
                throw new ArgumentNullException("Asset name is invalid!");
            Object[] assets = null;
#if UNITY_EDITOR
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
            {
                var assetObj = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(quarkObject.ObjectPath);
                var length = assetObj.Length;
                assets = new Object[length];
                for (int i = 0; i < length; i++)
                {
                    assets[i] = assetObj[i];
                }
                if (assetObj != null)
                    OnResourceObjectLoad(quarkObject);
                return assets;
            }
#endif
            return assets;
        }
        public override Object[] LoadAllAssets(string assetBundleName)
        {
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            List<Object> assetList = new List<Object>();
#if UNITY_EDITOR
            LoadAssetBundleWithDepend(assetBundleName);
            if (bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper))
            {
                var bundle = bundleWarpper.QuarkAssetBundle;
                var warppers = bundle.ObjectList;
                foreach (var w in warppers)
                {
                    var asset = UnityEditor.AssetDatabase.LoadAssetAtPath(w.ObjectPath, typeof(Object));
                    assetList.Add(asset);
                }
            }
            OnResourceBundleAllAssetLoad(assetBundleName);
#endif
            return assetList.ToArray();
        }
        public override QuarkOperationHandle<T> LoadAssetAsync<T>(string assetName)
        {
            QuarkOperationHandle<T> handle = new QuarkOperationHandle<T>();
            T asset;
            try
            {
                asset = LoadAsset<T>(assetName);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load asset " + assetName + ": " + e.Message);
                return handle;
            }
            QuarkObject quarkObject;
            if (asset == null || !GetQuarkObject(assetName, out quarkObject))
            {
                handle.Fail("Asset not found: " + assetName);
                return handle;
            }
            handle.SetRelease(() => { OnResourceObjectUnload(quarkObject); return true; });
            handle.Complete(asset);
            return handle;
        }
        public override QuarkOperationHandle<Object> LoadAssetAsync(string assetName, Type type)
        {
            QuarkOperationHandle<Object> handle = new QuarkOperationHandle<Object>();
            Object asset;
            try
            {
                asset = LoadAsset(assetName, type);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load asset " + assetName + ": " + e.Message);
                return handle;
            }
            QuarkObject quarkObject;
            if (asset == null || !GetQuarkObject(assetName, out quarkObject))
            {
                handle.Fail("Asset not found: " + assetName);
                return handle;
            }
            handle.SetRelease(() => { OnResourceObjectUnload(quarkObject); return true; });
            handle.Complete(asset);
            return handle;
        }
        public override QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, bool instantiate)
        {
            QuarkOperationHandle<GameObject> handle = new QuarkOperationHandle<GameObject>();
            GameObject asset;
            try
            {
                asset = LoadAsset<GameObject>(assetName);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load prefab " + assetName + ": " + e.Message);
                return handle;
            }
            QuarkObject quarkObject;
            if (asset == null || !GetQuarkObject(assetName, out quarkObject))
            {
                handle.Fail("Prefab not found: " + assetName);
                return handle;
            }
            var result = instantiate ? GameObject.Instantiate(asset) : asset;
            handle.SetRelease(() => { OnResourceObjectUnload(quarkObject); return true; });
            handle.Complete(result);
            return handle;
        }
        public override QuarkOperationHandle<T[]> LoadMainAndSubAssetsAsync<T>(string assetName)
        {
            QuarkOperationHandle<T[]> handle = new QuarkOperationHandle<T[]>();
            T[] assets;
            try
            {
                assets = LoadMainAndSubAssets<T>(assetName);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load asset with sub assets " + assetName + ": " + e.Message);
                return handle;
            }
            QuarkObject quarkObject;
            if (assets == null || !GetQuarkObject(assetName, out quarkObject))
            {
                handle.Fail("Asset not found: " + assetName);
                return handle;
            }
            handle.SetRelease(() => { OnResourceObjectUnload(quarkObject); return true; });
            handle.Complete(assets);
            return handle;
        }
        public override QuarkOperationHandle<Object[]> LoadMainAndSubAssetsAsync(string assetName, Type type)
        {
            QuarkOperationHandle<Object[]> handle = new QuarkOperationHandle<Object[]>();
            Object[] assets;
            try
            {
                assets = LoadMainAndSubAssets(assetName, type);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load asset with sub assets " + assetName + ": " + e.Message);
                return handle;
            }
            QuarkObject quarkObject;
            if (assets == null || !GetQuarkObject(assetName, out quarkObject))
            {
                handle.Fail("Asset not found: " + assetName);
                return handle;
            }
            handle.SetRelease(() => { OnResourceObjectUnload(quarkObject); return true; });
            handle.Complete(assets);
            return handle;
        }
        public override QuarkOperationHandle<Object[]> LoadAllAssetAsync(string assetBundleName)
        {
            QuarkOperationHandle<Object[]> handle = new QuarkOperationHandle<Object[]>();
            Object[] assets;
            try
            {
                assets = LoadAllAssets(assetBundleName);
            }
            catch (Exception e)
            {
                handle.Fail("Failed to load all assets from bundle " + assetBundleName + ": " + e.Message);
                return handle;
            }
            if (assets == null)
            {
                handle.Fail("Failed to load all assets from bundle: " + assetBundleName);
                return handle;
            }
            QuarkBundleWarpper bundleWarpper;
            bundleWarpperDict.TryGetValue(assetBundleName, out bundleWarpper);
            handle.SetRelease(() => { ReleaseAllAssetsHandle(bundleWarpper); return true; });
            handle.Complete(assets);
            return handle;
        }
        void ReleaseAllAssetsHandle(QuarkBundleWarpper bundleWarpper)
        {
            if (bundleWarpper == null)
                return;
            var objectList = bundleWarpper.QuarkAssetBundle.ObjectList;
            for (int i = 0; i < objectList.Count; i++)
            {
                QuarkObjectWapper objectWapper;
                if (objectWarpperDict.TryGetValue(objectList[i].ObjectPath, out objectWapper) && objectWapper.ReferenceCount > 0)
                    objectWapper.ReferenceCount--;
            }
            bundleWarpper.ReferenceCount -= objectList.Count;
            UnloadAssetBundleWithDependencies(bundleWarpper, 1);
        }
        public override QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Func<float> progressProvider, Action<float> progress, Func<bool> condition, bool additive = false)
        {
            QuarkOperationHandle<Scene> handle = new QuarkOperationHandle<Scene>();
            QuarkObject sceneObject;
            if (!TryResolveSceneObject(sceneName, out sceneObject))
            {
                handle.Fail("Scene not found: " + sceneName);
                return handle;
            }
            var mode = additive ? LoadSceneMode.Additive : LoadSceneMode.Single;
#if UNITY_EDITOR
            QuarkSceneLoadTask task = new QuarkSceneLoadTask(this, null, sceneObject, sceneName, additive,
                so => UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(so.ObjectPath, new LoadSceneParameters(mode)),
                progressProvider, progress, condition, out handle);
#else
            handle.Fail("AssetDatabase mode is editor only.");
#endif
            return handle;
        }
        public override QuarkOperationHandle<bool> UnloadSceneAsync(string sceneName, Action<float> progress)
        {
            QuarkOperationHandle<bool> handle;
            var task = new QuarkSceneUnloadTask(this, sceneName, progress, out handle);
            return handle;
        }
        public override QuarkOperationHandle<bool> UnloadAllSceneAsync(Action<float> progress)
        {
            QuarkOperationHandle<bool> handle;
            var task = new QuarkUnloadAllSceneTask(this, progress, out handle);
            return handle;
        }
        public override void ReleaseAsset(string assetName)
        {
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
            {
                if (objectWarpperDict.TryGetValue(quarkObject.ObjectPath, out var objectWapper))
                    OnResoucreObjectRelease(objectWapper);
            }
        }
        public override void UnloadAsset(string assetName)
        {
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (hasObject)
                OnResourceObjectUnload(quarkObject);
        }
        public override void UnloadAllAssetBundle(bool unloadAllLoadedObjects = true)
        {
            //这里是卸载，保留寻址信息，清空引用计数
            foreach (var objectWarpper in objectWarpperDict.Values)
            {
                objectWarpper.ReferenceCount = 0;
            }
            foreach (var bundleWarpper in bundleWarpperDict.Values)
            {
                bundleWarpper.ReferenceCount = 0;
            }
        }
        public override void UnloadAssetBundle(string assetBundleName, bool unloadAllLoadedObjects = true)
        {
            if (bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper))
            {
                UnloadAssetBundleWithDependencies(bundleWarpper, bundleWarpper.ReferenceCount, unloadAllLoadedObjects);
            }
        }
        public override void ResetLoader()
        {
            loadedSceneDict.Clear();
            loadSceneList.Clear();
            bundleWarpperDict.Clear();
            objectWarpperDict.Clear();
            objectLnkDict.Clear();
            nameBundleKeyDict.Clear();
        }
        /// <summary>
        /// 递归减少包体引用计数；
        /// </summary>
        /// <param name="bundleWarpper">资源包的壳</param>
        /// <param name="count">减少的数量</param>
        protected override void UnloadAssetBundleWithDependencies(QuarkBundleWarpper bundleWarpper, int count = 1, bool unloadAllLoadedObjects = true)
        {
            bundleWarpper.ReferenceCount -= count;
            var dependentList = bundleWarpper.QuarkAssetBundle.DependentBundleKeyList;
            var dependentLength = dependentList.Count;
            //遍历查询依赖包
            for (int i = 0; i < dependentLength; i++)
            {
                var dependBundleKey = dependentList[i];
                nameBundleKeyDict.TryGetValue(dependBundleKey.BundleKey, out var dependentBundleName);
                if (string.IsNullOrEmpty(dependentBundleName))
                    continue;
                if (bundleWarpperDict.TryGetValue(dependentBundleName, out var dependentBundleWarpper))
                {
                    dependentBundleWarpper.ReferenceCount -= count;
                }
            }
        }
        void InitDataset(QuarkDataset assetDataset)
        {
            var bundleInfos = assetDataset.QuarkBundleInfoList;
            foreach (var bundleInfo in bundleInfos)
            {
                var objectInfos = bundleInfo.ObjectInfoList;
                var bundle = new QuarkBundle()
                {
                    BundleKey = bundleInfo.BundleKey,
                    BundleName = bundleInfo.BundleName,
                    BundlePath = bundleInfo.BundlePath
                };
                bundle.DependentBundleKeyList.AddRange(bundleInfo.DependentBundleKeyList);
                foreach (var objectInfo in objectInfos)
                {
                    var quarkObject = new QuarkObject()
                    {
                        BundleName = objectInfo.BundleName,
                        ObjectExtension = objectInfo.ObjectExtension,
                        ObjectName = objectInfo.ObjectName,
                        ObjectPath = objectInfo.ObjectPath,
                        ObjectType = objectInfo.ObjectType,
                        Address = objectInfo.Address
                    };
                    bundle.ObjectList.Add(quarkObject);
                    QuarkObjectWapper wapper = new QuarkObjectWapper();
                    wapper.QuarkObject = quarkObject;

                    if (!objectLnkDict.TryGetValue(quarkObject.ObjectName, out var lnkList))
                    {
                        lnkList = new LinkedList<QuarkObject>();
                        objectLnkDict.Add(quarkObject.ObjectName, lnkList);
                    }
                    lnkList.AddLast(quarkObject);
                    objectWarpperDict[objectInfo.ObjectPath] = wapper;//AssetPath与QuarkObject映射地址。理论上地址不可能重复。
                    if (!string.IsNullOrEmpty(quarkObject.Address))
                        objectWarpperDict[quarkObject.Address] = wapper;//v2 的 Address 也作为寻址键
                }
                var bundleName = bundleInfo.BundleName;
                if (!bundleWarpperDict.ContainsKey(bundleName))
                {
                    var bundleWarpper = new QuarkBundleWarpper(bundle, string.Empty);
                    bundleWarpperDict.Add(bundleName, bundleWarpper);
                }
                if (!nameBundleKeyDict.ContainsKey(bundleInfo.BundleKey))
                {
                    nameBundleKeyDict.Add(bundleInfo.BundleKey, bundleName);
                }
            }
        }
        void LoadAssetBundleWithDepend(string assetBundleName)
        {
            var hasBundle = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundle)
                return; //若bundle信息为空，则终止；
            bundleWarpper.ReferenceCount++; //AB包引用计数增加
            var dependList = bundleWarpper.QuarkAssetBundle.DependentBundleKeyList;
            var length = dependList.Count;
            for (int i = 0; i < length; i++)
            {
                var dependentBundleKey = dependList[i];
                nameBundleKeyDict.TryGetValue(dependentBundleKey.BundleKey, out var dependentBundleName);
                if (string.IsNullOrEmpty(dependentBundleName))
                    continue;
                if (bundleWarpperDict.TryGetValue(dependentBundleName, out var dependBundleWarpper))
                {
                    dependBundleWarpper.ReferenceCount++;
                }
            }
        }
        void OnResoucreObjectRelease(QuarkObjectWapper objectWarpper)
        {
            var count = objectWarpper.ReferenceCount;
            objectWarpper.ReferenceCount = 0;
            if (bundleWarpperDict.TryGetValue(objectWarpper.QuarkObject.ObjectName, out var bundleWarpper))
            {
                UnloadAssetBundleWithDependencies(bundleWarpper, count);
            }
        }
        /// <summary>
        /// 当资源包中的所有对象被加载；
        /// </summary>
        void OnResourceBundleAllAssetLoad(string bundleName)
        {
            if (!bundleWarpperDict.TryGetValue(bundleName, out var bundleWarpper))
                return;
            var objectList = bundleWarpper.QuarkAssetBundle.ObjectList;
            foreach (var resourceObject in objectList)
            {
                OnResourceObjectLoad(resourceObject);
            }
            bundleWarpper.ReferenceCount += objectList.Count;
        }
    }
}
