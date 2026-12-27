using Quark.Asset;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
namespace Quark.Loader
{
    /// <summary>
    /// 一个在途的 AssetBundle 异步加载请求；同一 Bundle 的所有批量加载共享同一个请求。
    /// </summary>
    internal sealed class BundleLoadState
    {
        internal readonly string BundleName;
        internal readonly QuarkBundleWarpper Wrapper;
        internal readonly string BundlePath;
        internal readonly AssetBundleCreateRequest Request;
        internal bool IsFinished;
        internal bool Failed;
        internal string Error;
        internal BundleLoadState(string bundleName, QuarkBundleWarpper wrapper, string bundlePath, AssetBundleCreateRequest request)
        {
            BundleName = bundleName;
            Wrapper = wrapper;
            BundlePath = bundlePath;
            Request = request;
        }
    }

    internal class QuarkAssetBundleLoader : QuarkAssetLoader
    {
        /// <summary>
        /// bundleKey===bundleName
        /// </summary>
        readonly Dictionary<string, string> nameBundleKeyDict = new Dictionary<string, string>();

        readonly Dictionary<string, BundleLoadState> pendingBundleLoads = new Dictionary<string, BundleLoadState>(StringComparer.Ordinal);
        readonly Dictionary<string, string[]> bundleClosureCache = new Dictionary<string, string[]>(StringComparer.Ordinal);
        internal QuarkAssetBundleLoader()
        {
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }
        public void SetMergedManifest(QuarkMergedManifest mergedManifest)
        {
            InitMergedManifest(mergedManifest);
        }
        public void SetManifest(QuarkManifest manifest)
        {
            InitManifest(manifest);
        }
        internal QuarkOperationHandle<bool> PreloadAssetBundles(IEnumerable<string> bundleNames, bool async)
        {
            string[] roots;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(bundleNames, out roots, out error))
                return QuarkBatchLoadUtil.Failed<bool>(error);
            QuarkOperationHandle<bool> operation;
            var task = new QuarkBundlePreloadTask(this, roots, async, out operation);
            return operation;
        }
        internal QuarkOperationHandle<bool> Preload(IEnumerable<string> addresses, bool async)
        {
            string[] addressArray;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(addresses, out addressArray, out error))
                return QuarkBatchLoadUtil.Failed<bool>(error);
            var roots = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < addressArray.Length; i++)
            {
                QuarkObject quarkObject;
                if (!TryResolveAsset(addressArray[i], null, out quarkObject))
                    return QuarkBatchLoadUtil.Failed<bool>("Asset not found: " + addressArray[i]);
                if (seen.Add(quarkObject.BundleName))
                    roots.Add(quarkObject.BundleName);
            }
            return PreloadAssetBundles(roots, async);
        }
        internal QuarkOperationHandle<Object[]> LoadAssets(IEnumerable<string> addresses, Type type, bool async)
        {
            string[] addressArray;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(addresses, out addressArray, out error))
                return QuarkBatchLoadUtil.Failed<Object[]>(error);
            QuarkOperationHandle<Object[]> operation;
            var task = new QuarkAssetBatchTask<Object[]>(this, addressArray, type, Identity, async, out operation);
            return operation;
        }
        internal QuarkOperationHandle<T[]> LoadAssets<T>(IEnumerable<string> addresses, bool async) where T : Object
        {
            string[] addressArray;
            string error;
            if (!QuarkBatchLoadUtil.TryMaterialize(addresses, out addressArray, out error))
                return QuarkBatchLoadUtil.Failed<T[]>(error);
            QuarkOperationHandle<T[]> operation;
            var task = new QuarkAssetBatchTask<T[]>(this, addressArray, typeof(T), CastArray<T>, async, out operation);
            return operation;
        }
        static Object[] Identity(Object[] objects)
        {
            return objects;
        }
        static T[] CastArray<T>(Object[] objects) where T : Object
        {
            var result = new T[objects.Length];
            for (int i = 0; i < objects.Length; i++)
                result[i] = objects[i] as T;
            return result;
        }
        static T SingleAsset<T>(Object asset) where T : Object
        {
            return asset as T;
        }
        static Object FirstAsset(Object asset)
        {
            return asset;
        }
        static GameObject InstantiateFirstAsset(Object asset)
        {
            var prefab = asset as GameObject;
            return prefab == null ? null : Object.Instantiate(prefab);
        }
        public override T LoadAsset<T>(string assetName)
        {
            T asset = null;
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (!hasObject)
                return null;
            var assetBundleName = quarkObject.BundleName;
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            LoadAssetBundleWithDependencies(assetBundleName);
            var hasBundleWarpper = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundleWarpper)
                return null;
            var assetBundle = bundleWarpper.AssetBundle;
            if (assetBundle != null)
            {
                asset = assetBundle.LoadAsset<T>(GetAssetLoadName(quarkObject));
                if (asset != null)
                    OnResourceObjectLoad(quarkObject);
            }
            return asset;
        }
        public override Object LoadAsset(string assetName, Type type)
        {
            Object asset = null;
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (!hasObject)
                return null;
            var assetBundleName = quarkObject.BundleName;
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            LoadAssetBundleWithDependencies(assetBundleName);
            var hasBundleWarpper = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundleWarpper)
                return null;
            var assetBundle = bundleWarpper.AssetBundle;
            if (assetBundle != null)
            {
                asset = assetBundle.LoadAsset(GetAssetLoadName(quarkObject), type);
                if (asset != null)
                    OnResourceObjectLoad(quarkObject);
            }
            return asset;
        }
        public override GameObject LoadPrefab(string assetName, bool instantiate)
        {
            var resGo = LoadAsset<GameObject>(assetName);
            if (instantiate)
            {
                GameObject go = null;
                if (resGo != null)
                    go = GameObject.Instantiate(resGo);
                return go;
            }
            else
                return resGo;
        }
        public override T[] LoadMainAndSubAssets<T>(string assetName)
        {
            T[] assets = null;
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (!hasObject)
                return null;
            var assetBundleName = quarkObject.BundleName;
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            LoadAssetBundleWithDependencies(assetBundleName);
            var hasBundleWarpper = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundleWarpper)
                return null;
            var assetBundle = bundleWarpper.AssetBundle;
            if (assetBundle != null)
            {
                assets = assetBundle.LoadAssetWithSubAssets<T>(GetAssetLoadName(quarkObject));
                if (assets != null)
                    OnResourceObjectLoad(quarkObject);
            }
            return assets;
        }
        public override Object[] LoadMainAndSubAssets(string assetName, Type type)
        {
            Object[] assets = null;
            var hasObject = GetQuarkObject(assetName, out var quarkObject);
            if (!hasObject)
                return null;
            var assetBundleName = quarkObject.BundleName;
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            LoadAssetBundleWithDependencies(assetBundleName);
            var hasBundleWarpper = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundleWarpper)
                return null;
            var assetBundle = bundleWarpper.AssetBundle;
            if (assetBundle != null)
            {
                assets = assetBundle.LoadAssetWithSubAssets(GetAssetLoadName(quarkObject), type);
                if (assets != null)
                    OnResourceObjectLoad(quarkObject);
            }
            return assets;
        }
        public override Object[] LoadAllAssets(string assetBundleName)
        {
            if (string.IsNullOrEmpty(assetBundleName))
                return null;
            var hasBundleWarpper = bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper);
            if (!hasBundleWarpper)
                return null;
            LoadAssetBundleWithDependencies(assetBundleName);
            Object[] assets = null;
            var assetBundle = bundleWarpper.AssetBundle;
            if (assetBundle == null)
                return null;
            assets = assetBundle.LoadAllAssets();
            if (assets != null)
                OnResourceBundleAllAssetLoad(assetBundleName);
            return assets;
        }
        public override QuarkOperationHandle<T> LoadAssetAsync<T>(string assetName)
        {
            QuarkOperationHandle<T> handle;
            var task = new QuarkSingleAssetTask<T>(this, assetName, typeof(T), SingleAsset<T>, out handle);
            return handle;
        }
        public override QuarkOperationHandle<Object> LoadAssetAsync(string assetName, Type type)
        {
            QuarkOperationHandle<Object> handle;
            var task = new QuarkSingleAssetTask<Object>(this, assetName, type, FirstAsset, out handle);
            return handle;
        }
        public override QuarkOperationHandle<GameObject> LoadPrefabAsync(string assetName, bool instantiate)
        {
            if (!instantiate)
                return LoadAssetAsync<GameObject>(assetName);
            QuarkOperationHandle<GameObject> handle;
            var task = new QuarkSingleAssetTask<GameObject>(this, assetName, typeof(GameObject), InstantiateFirstAsset, out handle);
            return handle;
        }
        public override QuarkOperationHandle<T[]> LoadMainAndSubAssetsAsync<T>(string assetName)
        {
            QuarkOperationHandle<T[]> handle;
            var task = new QuarkSubAssetsTask<T[]>(this, assetName, typeof(T), CastArray<T>, true, out handle);
            return handle;
        }
        public override QuarkOperationHandle<Object[]> LoadMainAndSubAssetsAsync(string assetName, Type type)
        {
            QuarkOperationHandle<Object[]> handle;
            var task = new QuarkSubAssetsTask<Object[]>(this, assetName, type, Identity, true, out handle);
            return handle;
        }
        public override QuarkOperationHandle<Object[]> LoadAllAssetAsync(string assetBundleName)
        {
            QuarkOperationHandle<Object[]> handle;
            var task = new QuarkAllAssetsTask<Object[]>(this, assetBundleName, Identity, true, out handle);
            return handle;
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
            QuarkSceneLoadTask task = new QuarkSceneLoadTask(this, this, sceneObject, sceneName, additive,
                so => SceneManager.LoadSceneAsync(sceneName, mode),
                progressProvider, progress, condition, out handle);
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
                if (bundleWarpper.AssetBundle != null)
                {
                    bundleWarpper.AssetBundle?.Unload(unloadAllLoadedObjects);
                    bundleWarpper.AssetBundle = null;
                }
            }
        }
        public override void UnloadAssetBundle(string assetBundleName, bool unloadAllLoadedObjects = true)
        {
            if (bundleWarpperDict.TryGetValue(assetBundleName, out var bundleWarpper))
            {
                UnloadAssetBundleWithDependencies(bundleWarpper, bundleWarpper.ReferenceCount, unloadAllLoadedObjects);
            }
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
        public override void ResetLoader()
        {
            foreach (var bundleWarpper in bundleWarpperDict.Values)
            {
                if (bundleWarpper.AssetBundle != null)
                {
                    bundleWarpper.AssetBundle?.Unload(true);
                    bundleWarpper.AssetBundle = null;
                }
            }
            loadedSceneDict.Clear();
            loadSceneList.Clear();
            bundleWarpperDict.Clear();
            objectWarpperDict.Clear();
            objectLnkDict.Clear();
            nameBundleKeyDict.Clear();
        }
        /// <summary>
        /// 递归减少包体引用计数
        /// </summary>
        protected override void UnloadAssetBundleWithDependencies(QuarkBundleWarpper bundleWarpper, int count = 1, bool unloadAllLoadedObjects = true)
        {
            if (bundleWarpper == null || count <= 0)
                return;
            var weights = new Dictionary<string, int>(StringComparer.Ordinal);
            AddBundleLeaseWeights(weights, bundleWarpper.QuarkAssetBundle.BundleName, count);
            ReleaseBundleReferences(weights, unloadAllLoadedObjects);
        }
        #region 批量加载基础设施

        internal bool TryResolveAsset(string assetName, Type type, out QuarkObject quarkObject)
        {
            quarkObject = null;
            if (string.IsNullOrEmpty(assetName))
                return false;
            if (type == null)
                return GetQuarkObject(assetName, out quarkObject);
            return GetQuarkObject(assetName, type, out quarkObject);
        }

        internal string GetAssetLoadName(QuarkObject quarkObject)
        {
            if (quarkObject == null)
                return null;
            // v2 构建把 Address 写进 AssetBundleBuild.addressableNames，包内资产名就是 Address；
            // v1 清单没有 Address，退回构建时使用的资源路径/名称。
            if (!string.IsNullOrEmpty(quarkObject.Address))
                return quarkObject.Address;
            if (!string.IsNullOrEmpty(quarkObject.ObjectPath))
                return quarkObject.ObjectPath;
            return quarkObject.ObjectName;
        }

        internal bool TryGetLoadedBundle(string bundleName, out AssetBundle assetBundle)
        {
            assetBundle = null;
            if (string.IsNullOrEmpty(bundleName) || !bundleWarpperDict.TryGetValue(bundleName, out var wrapper))
                return false;
            assetBundle = wrapper.AssetBundle;
            return assetBundle != null;
        }

        internal bool TryGetBundleWarpper(string bundleName, out QuarkBundleWarpper bundleWarpper)
        {
            bundleWarpper = null;
            if (string.IsNullOrEmpty(bundleName))
                return false;
            return bundleWarpperDict.TryGetValue(bundleName, out bundleWarpper);
        }

        internal void AddObjectReferences(QuarkObject[] quarkObjects)
        {
            if (quarkObjects == null)
                return;
            for (int i = 0; i < quarkObjects.Length; i++)
                OnResourceObjectLoad(quarkObjects[i]);
        }

        internal void RemoveObjectReferences(QuarkObject[] quarkObjects)
        {
            if (quarkObjects == null)
                return;
            for (int i = 0; i < quarkObjects.Length; i++)
            {
                var quarkObject = quarkObjects[i];
                if (quarkObject == null)
                    continue;
                if (objectWarpperDict.TryGetValue(quarkObject.ObjectPath, out var wrapper) && wrapper.ReferenceCount > 0)
                    wrapper.ReferenceCount--;
            }
        }

        internal string[] GetBundleClosure(string rootBundleName)
        {
            if (string.IsNullOrEmpty(rootBundleName))
                return new string[0];
            if (bundleClosureCache.TryGetValue(rootBundleName, out var cached))
                return cached;
            var result = new List<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            CollectBundleClosure(rootBundleName, result, visited);
            cached = result.ToArray();
            bundleClosureCache[rootBundleName] = cached;
            return cached;
        }

        void CollectBundleClosure(string bundleName, List<string> result, HashSet<string> visited)
        {
            if (string.IsNullOrEmpty(bundleName) || !bundleWarpperDict.TryGetValue(bundleName, out var wrapper))
                return;
            if (!visited.Add(bundleName))
                return;
            result.Add(bundleName);
            var dependencies = wrapper.QuarkAssetBundle.DependentBundleKeyList;
            for (int i = 0; i < dependencies.Count; i++)
            {
                var dependencyName = ResolveDependencyBundleName(dependencies[i]);
                if (!string.IsNullOrEmpty(dependencyName))
                    CollectBundleClosure(dependencyName, result, visited);
            }
        }

        string ResolveDependencyBundleName(QuarkBundleDependentInfo dependency)
        {
            if (dependency == null)
                return null;
            string bundleName;
            if (!string.IsNullOrEmpty(dependency.BundleKey) && nameBundleKeyDict.TryGetValue(dependency.BundleKey, out bundleName))
                return bundleName;
            if (!string.IsNullOrEmpty(dependency.BundleName) && bundleWarpperDict.ContainsKey(dependency.BundleName))
                return dependency.BundleName;
            if (!string.IsNullOrEmpty(dependency.BundleKey) && bundleWarpperDict.ContainsKey(dependency.BundleKey))
                return dependency.BundleKey;
            return null;
        }

        /// <summary>
        /// 把某个根包的一次“租约”展开成对根包及全部传递依赖的引用增量。
        /// 同一个根包被多个地址/多个根包引用时，权重会累加，释放时按相同权重扣减。
        /// </summary>
        internal void AddBundleLeaseWeights(Dictionary<string, int> weights, string rootBundleName)
        {
            AddBundleLeaseWeights(weights, rootBundleName, 1);
        }

        internal void AddBundleLeaseWeights(Dictionary<string, int> weights, string rootBundleName, int count)
        {
            if (count <= 0)
                return;
            var closure = GetBundleClosure(rootBundleName);
            for (int i = 0; i < closure.Length; i++)
            {
                int current;
                weights.TryGetValue(closure[i], out current);
                weights[closure[i]] = current + count;
            }
        }

        internal void AddBundleReferences(Dictionary<string, int> weights)
        {
            if (weights == null)
                return;
            foreach (var pair in weights)
            {
                if (bundleWarpperDict.TryGetValue(pair.Key, out var wrapper))
                    wrapper.ReferenceCount += pair.Value;
            }
        }

        internal void ReleaseBundleReferences(Dictionary<string, int> weights, bool unloadAllLoadedObjects = true)
        {
            if (weights == null || weights.Count == 0)
                return;
            // 先统一扣减，再卸载归零的包；避免临时 List 分配，也避免先扣依赖后误卸载。
            foreach (var pair in weights)
            {
                if (!bundleWarpperDict.TryGetValue(pair.Key, out var wrapper))
                    continue;
                wrapper.ReferenceCount -= pair.Value;
            }
            foreach (var pair in weights)
            {
                if (!bundleWarpperDict.TryGetValue(pair.Key, out var wrapper))
                    continue;
                if (wrapper.ReferenceCount > 0 || wrapper.AssetBundle == null)
                    continue;
                var bundle = wrapper.AssetBundle;
                wrapper.AssetBundle = null;
                bundle.Unload(unloadAllLoadedObjects);
            }
        }

        BundleLoadState AcquireBundleLoadState(string bundleName)
        {
            if (!bundleWarpperDict.TryGetValue(bundleName, out var wrapper))
                return null;
            if (wrapper.AssetBundle != null)
                return null;
            BundleLoadState state;
            if (pendingBundleLoads.TryGetValue(bundleName, out state))
            {
                PollBundleLoadState(state);
                if (wrapper.AssetBundle != null)
                    return null;
                return state;
            }
            var abPath = Path.Combine(wrapper.BundlePersistentPath, wrapper.QuarkAssetBundle.BundleKey);
            AssetBundleCreateRequest request = null;
            string startError = null;
            try
            {
                request = AssetBundle.LoadFromFileAsync(abPath, 0, QuarkDataProxy.QuarkEncryptionOffset);
            }
            catch (Exception e)
            {
                startError = "Failed to start loading AssetBundle " + abPath + ": " + e.Message;
            }
            state = new BundleLoadState(bundleName, wrapper, abPath, request);
            if (request == null)
            {
                state.IsFinished = true;
                state.Failed = true;
                state.Error = startError ?? ("Failed to start loading AssetBundle: " + abPath);
                return state;
            }
            pendingBundleLoads[bundleName] = state;
            return state;
        }

        void PollBundleLoadState(BundleLoadState state)
        {
            if (state == null || state.IsFinished)
                return;
            var request = state.Request;
            if (request == null)
            {
                state.IsFinished = true;
                state.Failed = true;
                state.Error = "AssetBundle request is null: " + state.BundlePath;
                return;
            }
            if (!request.isDone)
                return;
            state.IsFinished = true;
            AssetBundle bundle = null;
            string readError = null;
            try
            {
                bundle = request.assetBundle;
            }
            catch (Exception e)
            {
                readError = "Failed to read AssetBundle result " + state.BundlePath + ": " + e.Message;
            }
            if (bundle != null)
            {
                if (state.Wrapper.AssetBundle == null)
                {
                    state.Wrapper.AssetBundle = bundle;
                }
                else if (!ReferenceEquals(state.Wrapper.AssetBundle, bundle))
                {
                    // 同步 LoadFromFile 已先一步满足该 Bundle；丢弃异步请求额外加载出的重复实例。
                    try
                    {
                        bundle.Unload(false);
                    }
                    catch (Exception e)
                    {
                        Debug.LogException(e);
                    }
                }
            }
            else if (state.Wrapper.AssetBundle == null)
            {
                state.Failed = true;
                state.Error = readError ?? ("Failed to load AssetBundle: " + state.BundlePath);
            }
            BundleLoadState current;
            if (pendingBundleLoads.TryGetValue(state.BundleName, out current) && ReferenceEquals(current, state))
                pendingBundleLoads.Remove(state.BundleName);
        }

        internal bool TryBeginBundleLoads(string[] roots, List<BundleLoadState> pending, out string error)
        {
            error = null;
            if (roots == null)
                return true;
            var seenStates = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < roots.Length; i++)
            {
                if (!TryBeginBundleRootLoads(roots[i], seenStates, pending, out error))
                    return false;
            }
            return true;
        }

        internal bool TryBeginBundleLoads(string root, List<BundleLoadState> pending, out string error)
        {
            return TryBeginBundleRootLoads(root, null, pending, out error);
        }

        bool TryBeginBundleRootLoads(string root, HashSet<string> seenStates, List<BundleLoadState> pending, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(root) || !bundleWarpperDict.ContainsKey(root))
            {
                error = "AssetBundle does not exist in manifest: " + root;
                return false;
            }
            var closure = GetBundleClosure(root);
            for (int j = 0; j < closure.Length; j++)
            {
                var bundleName = closure[j];
                if (!bundleWarpperDict.TryGetValue(bundleName, out var wrapper))
                    continue;
                if (wrapper.AssetBundle != null)
                    continue;
                var state = AcquireBundleLoadState(bundleName);
                if (state == null)
                {
                    if (wrapper.AssetBundle == null)
                    {
                        error = "Failed to start loading AssetBundle: " + bundleName;
                        return false;
                    }
                    continue;
                }
                if (state.IsFinished)
                {
                    error = string.IsNullOrEmpty(state.Error) ? ("Failed to load AssetBundle: " + bundleName) : state.Error;
                    return false;
                }
                if (seenStates == null || seenStates.Add(state.BundleName))
                    pending.Add(state);
            }
            return true;
        }

        internal bool PollBundleLoads(List<BundleLoadState> pending, out bool allDone, out string error)
        {
            allDone = true;
            error = null;
            if (pending == null)
                return true;
            for (int i = 0; i < pending.Count; i++)
            {
                var state = pending[i];
                if (state == null)
                    continue;
                PollBundleLoadState(state);
                if (!state.IsFinished)
                {
                    allDone = false;
                    continue;
                }
                if (state.Failed)
                {
                    error = string.IsNullOrEmpty(state.Error) ? "Failed to load AssetBundle." : state.Error;
                    return false;
                }
            }
            return true;
        }

        internal bool EnsureBundleClosuresLoadedSync(string[] roots, out string error)
        {
            error = null;
            if (roots == null)
                return true;
            for (int i = 0; i < roots.Length; i++)
            {
                if (!EnsureBundleClosureLoadedSync(roots[i], out error))
                    return false;
            }
            return true;
        }

        internal bool EnsureBundleClosureLoadedSync(string root, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(root) || !bundleWarpperDict.ContainsKey(root))
            {
                error = "AssetBundle does not exist in manifest: " + root;
                return false;
            }
            var closure = GetBundleClosure(root);
            for (int j = 0; j < closure.Length; j++)
            {
                if (!EnsureBundleLoadedSync(closure[j], out error))
                    return false;
            }
            return true;
        }

        bool EnsureBundleLoadedSync(string bundleName, out string error)
        {
            error = null;
            if (!bundleWarpperDict.TryGetValue(bundleName, out var wrapper))
            {
                error = "AssetBundle does not exist in manifest: " + bundleName;
                return false;
            }
            if (wrapper.AssetBundle != null)
                return true;
            BundleLoadState pendingState;
            if (pendingBundleLoads.TryGetValue(bundleName, out pendingState))
            {
                PollBundleLoadState(pendingState);
                if (wrapper.AssetBundle != null)
                    return true;
                if (!pendingState.IsFinished)
                {
                    // Unity 2019.4 没有同步等待 API，且同一文件已有在途 LoadFromFileAsync 时
                    // 再次 LoadFromFile 会被 Unity 拒绝；只能让调用方等待句柄完成后再同步加载。
                    error = "AssetBundle is still loading asynchronously: " + bundleName + ". Wait for the preload/load operation to complete before calling the synchronous API.";
                    return false;
                }
                error = string.IsNullOrEmpty(pendingState.Error) ? ("Failed to load AssetBundle: " + bundleName) : pendingState.Error;
                return false;
            }
            var abPath = Path.Combine(wrapper.BundlePersistentPath, wrapper.QuarkAssetBundle.BundleKey);
            AssetBundle bundle = null;
            try
            {
                bundle = AssetBundle.LoadFromFile(abPath, 0, QuarkDataProxy.QuarkEncryptionOffset);
            }
            catch (Exception e)
            {
                error = "Failed to load AssetBundle " + abPath + ": " + e.Message;
            }
            if (bundle == null)
            {
                if (string.IsNullOrEmpty(error))
                    error = "Failed to load AssetBundle: " + abPath;
                return false;
            }
            wrapper.AssetBundle = bundle;
            return true;
        }

        #endregion

        void InitManifest(QuarkManifest manifest)
        {
            bundleClosureCache.Clear();
            foreach (var bundlePair in manifest.BundleInfoDict)
            {
                var bundleAsset = bundlePair.Value;
                if (bundleAsset == null || bundleAsset.QuarkAssetBundle == null)
                    continue;
                var bundle = bundleAsset;
                var objects = bundle.QuarkAssetBundle.ObjectList;
                foreach (var obj in objects)
                {
                    var quarkObject = obj;
                    QuarkObjectWapper wapper = new QuarkObjectWapper();
                    wapper.QuarkObject = quarkObject;
                    if (!objectLnkDict.TryGetValue(quarkObject.ObjectName, out var lnkList))
                    {
                        lnkList = new LinkedList<QuarkObject>();
                        objectLnkDict.Add(quarkObject.ObjectName, lnkList);
                    }
                    lnkList.AddLast(obj);
                    objectWarpperDict[obj.ObjectPath] = wapper;//AssetPath与QuarkObject映射地址。理论上地址不可能重复。
                    if (!string.IsNullOrEmpty(quarkObject.Address))
                        objectWarpperDict[quarkObject.Address] = wapper;//v2 的 Address 也作为寻址键
                }
                var bundleName = bundle.QuarkAssetBundle.BundleName;
                if (!bundleWarpperDict.ContainsKey(bundleName))
                {
                    // 统一运行时允许“随包 Local + 远端 Remote 热更”混用：
                    // 仅当显式配置了 StreamingPath 时才按 Remote 标记分流；旧调用保持单一 PersistentPath 行为。
                    var bundleRoot = QuarkDataProxy.PersistentPath;
                    if (!string.IsNullOrEmpty(QuarkDataProxy.StreamingPath) && !bundleAsset.Remote)
                        bundleRoot = QuarkDataProxy.StreamingPath;
                    var bundleWarpper = new QuarkBundleWarpper(bundle.QuarkAssetBundle, bundleRoot);
                    bundleWarpperDict.Add(bundleName, bundleWarpper);
                }
                if (!nameBundleKeyDict.ContainsKey(bundle.QuarkAssetBundle.BundleKey))
                {
                    nameBundleKeyDict.Add(bundle.QuarkAssetBundle.BundleKey, bundleName);
                }
            }
            //QuarkDataProxy.QuarkManifest = manifest;
            QuarkDataProxy.BuildVersion = manifest.BuildVersion;
            QuarkDataProxy.InternalBuildVersion = manifest.InternalBuildVersion;
        }
        void InitMergedManifest(QuarkMergedManifest mergedManifest)
        {
            bundleClosureCache.Clear();
            var bundles = mergedManifest.MergedBundles;
            foreach (var bundle in bundles)
            {
                var objects = bundle.QuarkBundleAsset.QuarkAssetBundle.ObjectList;
                foreach (var obj in objects)
                {
                    var quarkObject = obj;
                    QuarkObjectWapper wapper = new QuarkObjectWapper();
                    wapper.QuarkObject = quarkObject;
                    if (!objectLnkDict.TryGetValue(quarkObject.ObjectName, out var lnkList))
                    {
                        lnkList = new LinkedList<QuarkObject>();
                        objectLnkDict.Add(quarkObject.ObjectName, lnkList);
                    }
                    lnkList.AddLast(obj);
                    objectWarpperDict[obj.ObjectPath] = wapper;//AssetPath与QuarkObject映射地址。理论上地址不可能重复。
                    if (!string.IsNullOrEmpty(quarkObject.Address))
                        objectWarpperDict[quarkObject.Address] = wapper;//v2 的 Address 也作为寻址键
                }
                var bundleName = bundle.QuarkBundleAsset.QuarkAssetBundle.BundleName;
                if (!bundleWarpperDict.ContainsKey(bundleName))
                {
                    QuarkBundleWarpper bundleWarpper = null;
                    if (bundle.IsIncremental)
                    {
                        bundleWarpper = new QuarkBundleWarpper(bundle.QuarkBundleAsset.QuarkAssetBundle, QuarkDataProxy.DiffPersistentPath);
                    }
                    else
                    {
                        bundleWarpper = new QuarkBundleWarpper(bundle.QuarkBundleAsset.QuarkAssetBundle, QuarkDataProxy.PersistentPath);
                    }
                    bundleWarpperDict.Add(bundleName, bundleWarpper);
                }
                if (!nameBundleKeyDict.ContainsKey(bundle.QuarkBundleAsset.QuarkAssetBundle.BundleKey))
                {
                    nameBundleKeyDict.Add(bundle.QuarkBundleAsset.QuarkAssetBundle.BundleKey, bundleName);
                }
            }
            QuarkDataProxy.BuildVersion = mergedManifest.BuildVersion;
            QuarkDataProxy.InternalBuildVersion = mergedManifest.InternalBuildVersion;
        }
        void LoadAssetBundleWithDependencies(string assetBundleName)
        {
            if (string.IsNullOrEmpty(assetBundleName) || !bundleWarpperDict.ContainsKey(assetBundleName))
                return;
            // 先占引用，再同步加载；这样等待在途异步请求期间不会被其它释放流程卸载。
            var weights = new Dictionary<string, int>(StringComparer.Ordinal);
            AddBundleLeaseWeights(weights, assetBundleName);
            AddBundleReferences(weights);
            string error;
            if (!EnsureBundleClosureLoadedSync(assetBundleName, out error))
                ReleaseBundleReferences(weights);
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
        /// 当资源包中的所有对象被加载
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
