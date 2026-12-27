using Quark.Asset;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
namespace Quark.Loader
{
    /// <summary>
    /// Runtime加载时的方案；
    /// <see cref="QuarkLoadMode"/>
    /// </summary>
    internal abstract class QuarkAssetLoader
    {
        /// <summary>
        /// BundleName===QuarkBundleWarpper
        /// </summary>
        protected Dictionary<string, QuarkBundleWarpper> bundleWarpperDict
            = new Dictionary<string, QuarkBundleWarpper>();
        /// <summary>
        /// AssetName===Lnk[QuarkObjectWapper]
        /// </summary>
        protected Dictionary<string, LinkedList<QuarkObject>> objectLnkDict
            = new Dictionary<string, LinkedList<QuarkObject>>();
        /// <summary>
        /// AssetPath===QuarkObjectWapper
        /// </summary>
        protected Dictionary<string, QuarkObjectWapper> objectWarpperDict
            = new Dictionary<string, QuarkObjectWapper>();
        /// <summary>
        /// 被加载的场景字典；
        /// SceneName===Scene
        /// </summary>
        protected Dictionary<string, Scene> loadedSceneDict = new Dictionary<string, Scene>();
        /// <summary>
        /// 主动加载的场景列表；
        /// </summary>
        protected List<string> loadSceneList = new List<string>();
        public abstract T LoadAsset<T>(string assetName) where T : Object;
        public abstract Object LoadAsset(string assetName, Type type);
        public abstract GameObject LoadPrefab(string assetName, bool instantiate);
        public abstract T[] LoadMainAndSubAssets<T>(string assetName) where T : Object;
        public abstract Object[] LoadMainAndSubAssets(string assetName, Type type);
        public abstract Object[] LoadAllAssets(string assetBundleName);
        public abstract QuarkOperationHandle<T> LoadAssetAsync<T>(string assetName) where T : Object;
        public abstract QuarkOperationHandle<Object> LoadAssetAsync(string assetName, Type type);
        public abstract QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, bool instantiate);
        public abstract QuarkOperationHandle<T[]> LoadMainAndSubAssetsAsync<T>(string assetName) where T : Object;
        public abstract QuarkOperationHandle<Object[]> LoadMainAndSubAssetsAsync(string assetName, Type type);
        public abstract QuarkOperationHandle<Object[]> LoadAllAssetAsync(string assetBundleName);
        public abstract QuarkOperationHandle<Scene> LoadSceneAsync(string sceneName, Func<float> progressProvider, Action<float> progress, Func<bool> condition, bool additive = false);
        public abstract void ReleaseAsset(string assetName);
        public abstract void UnloadAsset(string assetName);
        public abstract void UnloadAssetBundle(string assetBundleName, bool unloadAllLoadedObjects = true);
        public abstract void UnloadAllAssetBundle(bool unloadAllLoadedObjects = true);
        public abstract QuarkOperationHandle<bool> UnloadSceneAsync(string sceneName, Action<float> progress);
        public abstract QuarkOperationHandle<bool> UnloadAllSceneAsync(Action<float> progress);
        /// <summary>
        /// 重置清空寻址信息；
        /// </summary>
        public abstract void ResetLoader();
        public bool GetObjectInfo(string assetName, out QuarkObjectState info)
        {
            info = QuarkObjectState.None;
            var hasWapper = GetQuarkObject(assetName, out var wapper);
            if (hasWapper)
            {
                var referenceCount = objectWarpperDict[wapper.ObjectPath].ReferenceCount;
                info = QuarkObjectState.Create(wapper.ObjectName, wapper.ObjectPath, wapper.BundleName, wapper.ObjectExtension, wapper.ObjectType, referenceCount);
                return true;
            }
            return false;
        }
        public bool GetBundleInfo(string bundleName, out QuarkBundleState info)
        {
            info = QuarkBundleState.None;
            var hasWapper = bundleWarpperDict.TryGetValue(bundleName, out var warpper);
            if (hasWapper)
            {
                var referenceCount = warpper.ReferenceCount;
                info = QuarkBundleState.Create(bundleName, referenceCount, warpper.QuarkAssetBundle.ObjectList.Count);
                return true;
            }
            return false;
        }
        public QuarkObjectState[] GetAllLoadedObjectInfo()
        {
            QuarkObjectState[] quarkAssetObjectInfos = new QuarkObjectState[objectWarpperDict.Count];
            int idx = 0;
            foreach (var objectWarpper in objectWarpperDict.Values)
            {
                var obj = objectWarpper.QuarkObject;
                var info = QuarkObjectState.Create(obj.ObjectName, obj.ObjectPath, obj.BundleName, obj.ObjectExtension, obj.ObjectType, objectWarpper.ReferenceCount);
                quarkAssetObjectInfos[idx] = info;
                idx++;
            }
            return quarkAssetObjectInfos;
        }
        public QuarkBundleState[] GetAllBundleInfo()
        {
            QuarkBundleState[] quarkBundleStates = new QuarkBundleState[bundleWarpperDict.Count];
            int idx = 0;
            foreach (var warpper in bundleWarpperDict.Values)
            {
                var referenceCount = warpper.ReferenceCount;
                var info = QuarkBundleState.Create(warpper.QuarkAssetBundle.BundleName, referenceCount, warpper.QuarkAssetBundle.ObjectList.Count);
                quarkBundleStates[idx] = info;
                idx++;
            }
            return quarkBundleStates;
        }
        protected bool GetQuarkObject(string assetName, Type type, out QuarkObject quarkObject)
        {
            quarkObject = null;
            if (string.IsNullOrEmpty(assetName))
                return false;
            //v2 的 Address 直接作为寻址键（同时也是 AssetPath）
            QuarkObjectWapper addressWapper;
            if (objectWarpperDict.TryGetValue(assetName, out addressWapper))
            {
                quarkObject = addressWapper.QuarkObject;
                return true;
            }
            var ext = Path.GetExtension(assetName);
            if (string.IsNullOrEmpty(ext))
            {
                if (objectLnkDict.TryGetValue(assetName, out var abLnk))
                    quarkObject = abLnk.First.Value;
            }
            else
            {
                var lowerExt = ext.ToLowerInvariant();
                var typeString = type.ToString();
                var nameWithoutExt = Path.GetFileNameWithoutExtension(assetName);
                if (objectLnkDict.TryGetValue(nameWithoutExt, out var lnk))
                {
                    foreach (var qObject in lnk)
                    {
                        if (qObject.ObjectExtension == lowerExt && qObject.ObjectType == typeString)
                        {
                            quarkObject = qObject;
                            break;
                        }
                    }
                }
            }
            return quarkObject != null;
        }
        protected bool GetQuarkObject(string assetName, out QuarkObject quarkObject)
        {
            quarkObject = null;
            if (string.IsNullOrEmpty(assetName))
                return false;
            //v2 的 Address 直接作为寻址键（同时也是 AssetPath）
            QuarkObjectWapper addressWapper;
            if (objectWarpperDict.TryGetValue(assetName, out addressWapper))
            {
                quarkObject = addressWapper.QuarkObject;
                return true;
            }
            var ext = Path.GetExtension(assetName);
            if (string.IsNullOrEmpty(ext))
            {
                if (objectLnkDict.TryGetValue(assetName, out var abLnk))
                    quarkObject = abLnk.First.Value;
            }
            else
            {
                var lowerExt = ext.ToLowerInvariant();
                var nameWithoutExt = Path.GetFileNameWithoutExtension(assetName);
                if (objectLnkDict.TryGetValue(nameWithoutExt, out var lnk))
                {
                    foreach (var qObject in lnk)
                    {
                        if (qObject.ObjectExtension == lowerExt)
                        {
                            quarkObject = qObject;
                            break;
                        }
                    }
                }
            }
            return quarkObject != null;
        }
        protected bool GetSceneObject(string assetName, out QuarkObject quarkObject)
        {
            quarkObject = null;
            if (string.IsNullOrEmpty(assetName))
                return false;
            QuarkObjectWapper addressWapper;
            if (objectWarpperDict.TryGetValue(assetName, out addressWapper)
                && addressWapper.QuarkObject.ObjectExtension == ".unity")
            {
                quarkObject = addressWapper.QuarkObject;
                return true;
            }
            if (objectLnkDict.TryGetValue(assetName, out var abLnk))
            {
                foreach (var quarkObj in abLnk)
                {
                    if (quarkObj.ObjectExtension == ".unity")
                    {
                        quarkObject = quarkObj;
                        break;
                    }
                }
            }
            return quarkObject != null;
        }
        internal bool TryResolveSceneObject(string sceneName, out QuarkObject quarkObject)
        {
            return GetSceneObject(sceneName, out quarkObject);
        }
        internal bool TryGetLoadedScene(string sceneName, out Scene scene)
        {
            scene = default(Scene);
            if (string.IsNullOrEmpty(sceneName))
                return false;
            return loadedSceneDict.TryGetValue(sceneName, out scene);
        }
        internal void RegisterLoadedScene(string sceneName, Scene scene)
        {
            if (!string.IsNullOrEmpty(sceneName))
                loadedSceneDict[sceneName] = scene;
        }
        internal void UnregisterLoadedScene(string sceneName)
        {
            if (!string.IsNullOrEmpty(sceneName))
                loadedSceneDict.Remove(sceneName);
        }
        internal string[] GetLoadedSceneNames()
        {
            var names = new string[loadedSceneDict.Count];
            loadedSceneDict.Keys.CopyTo(names, 0);
            return names;
        }
        internal void AddObjectReferenceOnly(QuarkObject quarkObject)
        {
            OnResourceObjectLoad(quarkObject);
        }
        internal void RemoveObjectReferenceOnly(QuarkObject quarkObject)
        {
            QuarkObjectWapper wrapper;
            if (quarkObject != null && objectWarpperDict.TryGetValue(quarkObject.ObjectPath, out wrapper) && wrapper.ReferenceCount > 0)
                wrapper.ReferenceCount--;
        }
        /// <summary>
        /// 当场景被加载；
        /// </summary>
        protected virtual void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
        {
            var sceneName = scene.name;
            if (loadSceneList.Contains(sceneName))
            {
                var hasObject = GetSceneObject(sceneName, out var quarkObject);
                if (hasObject)
                    OnResourceObjectLoad(quarkObject);
                loadedSceneDict[sceneName] = scene;
            }
        }
        /// <summary>
        /// 当场景被卸载；
        /// </summary>
        protected virtual void OnSceneUnloaded(Scene scene)
        {
            var sceneName = scene.name;
            if (loadSceneList.Remove(sceneName))
            {
                var hasObject = GetSceneObject(sceneName, out var quarkObject);
                if (hasObject)
                    OnResourceObjectUnload(quarkObject);
            }
            loadedSceneDict.Remove(sceneName);
        }
        /// <summary>
        /// 只负责计算引用计数
        /// </summary>
        protected virtual void OnResourceObjectLoad(QuarkObject quarkObject)
        {
            if (!objectWarpperDict.TryGetValue(quarkObject.ObjectPath, out var resourceObjectWarpper))
                return;
            resourceObjectWarpper.ReferenceCount++;
        }
        /// <summary>
        /// 当资源对象被卸载；
        /// </summary>
        protected virtual void OnResourceObjectUnload(QuarkObject quarkObject)
        {
            if (!objectWarpperDict.TryGetValue(quarkObject.ObjectPath, out var resourceObjectWarpper))
                return;
            if (!bundleWarpperDict.TryGetValue(resourceObjectWarpper.QuarkObject.BundleName, out var resourceBundleWarpper))
                return;
            resourceObjectWarpper.ReferenceCount--;
            UnloadAssetBundleWithDependencies(resourceBundleWarpper);
        }
        protected abstract void UnloadAssetBundleWithDependencies(QuarkBundleWarpper bundleWarpper, int count = 1, bool unloadAllLoadedObjects = true);
    }
}
