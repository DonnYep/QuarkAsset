using System;
using System.Collections.Generic;
using Quark.Asset;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Quark.Loader
{
    internal static class QuarkBatchLoadUtil
    {
        internal static QuarkOperationHandle<T> Failed<T>(string error)
        {
            var operation = new QuarkOperationHandle<T>();
            operation.Fail(error);
            return operation;
        }

        internal static bool TryMaterialize(IEnumerable<string> values, out string[] array, out string error)
        {
            array = null;
            error = null;
            if (values == null)
            {
                error = "Input collection is null.";
                return false;
            }
            try
            {
                // 常见输入是 string[] / List<string>：一次定长复制，避免 List 扩容 + ToArray 的双份分配。
                var collection = values as ICollection<string>;
                if (collection != null)
                {
                    array = new string[collection.Count];
                    collection.CopyTo(array, 0);
                    return true;
                }
                var list = new List<string>();
                foreach (var value in values)
                    list.Add(value);
                array = list.ToArray();
                return true;
            }
            catch (Exception e)
            {
                error = "Failed to enumerate input collection: " + e.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// 单根 Bundle（及其传递依赖）的一份租约与共享加载步骤。
    /// <para>用于单资源、子资源、整包和场景等非批量任务，语义与 <see cref="QuarkAssetBatchTask{TResult}"/> 中的 Bundle 阶段一致。</para>
    /// </summary>
    internal sealed class QuarkBundleLoadLease
    {
        readonly QuarkAssetBundleLoader loader;
        readonly string root;
        readonly Dictionary<string, int> weights = new Dictionary<string, int>(4, StringComparer.Ordinal);
        List<BundleLoadState> pending;
        bool leaseHeld;

        internal QuarkBundleLoadLease(QuarkAssetBundleLoader loader, string root)
        {
            this.loader = loader;
            this.root = root;
            if (!string.IsNullOrEmpty(root))
                loader.AddBundleLeaseWeights(weights, root);
            if (weights.Count > 0)
            {
                loader.AddBundleReferences(weights);
                leaseHeld = true;
            }
        }

        internal bool EnsureSync(out string error)
        {
            return loader.EnsureBundleClosureLoadedSync(root, out error);
        }

        internal bool BeginAsync(out string error)
        {
            pending = new List<BundleLoadState>(4);
            return loader.TryBeginBundleLoads(root, pending, out error);
        }

        internal bool Poll(out bool allDone, out string error)
        {
            return loader.PollBundleLoads(pending, out allDone, out error);
        }

        internal int TotalCount
        {
            get { return pending == null ? 0 : pending.Count; }
        }

        internal int DoneCount
        {
            get
            {
                if (pending == null)
                    return 0;
                int count = 0;
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i] != null && pending[i].IsFinished)
                        count++;
                }
                return count;
            }
        }

        internal bool Release()
        {
            if (!leaseHeld)
                return false;
            leaseHeld = false;
            loader.ReleaseBundleReferences(weights);
            return true;
        }
    }

    /// <summary>
    /// 加载单个资源；直接复用单根 Bundle 租约和一次 AssetBundleRequest，
    /// 避免单资源加载走完整批量任务（多份 Dictionary / List / 映射数组）。
    /// </summary>
    internal sealed class QuarkSingleAssetTask<TResult> : IQuarkBatchTask
    {
        readonly QuarkAssetBundleLoader loader;
        readonly QuarkOperationHandle<TResult> operation;
        readonly Func<Object, TResult> mapResult;
        readonly Type assetType;
        readonly QuarkObject quarkObject;
        readonly QuarkBundleLoadLease lease;
        AssetBundleRequest request;
        Object loadedAsset;
        bool bundlesReady;
        bool objectRefHeld;
        bool completed;

        internal QuarkSingleAssetTask(QuarkAssetBundleLoader loader, string assetName, Type assetType, Func<Object, TResult> mapResult, out QuarkOperationHandle<TResult> operation)
        {
            this.loader = loader;
            this.assetType = assetType;
            this.mapResult = mapResult;
            operation = new QuarkOperationHandle<TResult>();
            this.operation = operation;
            if (assetType == null)
            {
                Fail("Asset type is null.");
                return;
            }
            QuarkObject resolved;
            if (!loader.TryResolveAsset(assetName, assetType, out resolved))
            {
                Fail("Asset not found: " + assetName);
                return;
            }
            quarkObject = resolved;
            lease = new QuarkBundleLoadLease(loader, quarkObject.BundleName);
            string error;
            if (!lease.BeginAsync(out error))
            {
                Fail(error ?? "Failed to begin AssetBundle loads.");
                return;
            }
            if (lease.TotalCount == 0)
            {
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (!bundlesReady)
            {
                bool allDone;
                string error;
                if (!lease.Poll(out allDone, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (lease.TotalCount > 0)
                    operation.SetProgress(0.5f * lease.DoneCount / lease.TotalCount);
                if (!allDone)
                    return;
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            if (request == null)
                return;
            if (!request.isDone)
            {
                operation.SetProgress(0.5f + 0.499f * request.progress);
                return;
            }
            Object asset = null;
            try
            {
                asset = request.asset;
            }
            catch (Exception e)
            {
                Fail("Failed to read asset " + quarkObject.ObjectPath + ": " + e.Message);
                return;
            }
            if (asset == null)
            {
                Fail("Failed to load asset: " + quarkObject.ObjectPath);
                return;
            }
            loadedAsset = asset;
            Finish();
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool BeginRequest()
        {
            AssetBundle bundle;
            if (!loader.TryGetLoadedBundle(quarkObject.BundleName, out bundle))
            {
                Fail("AssetBundle is not loaded: " + quarkObject.BundleName);
                return false;
            }
            AssetBundleRequest newRequest;
            try
            {
                newRequest = bundle.LoadAssetAsync(loader.GetAssetLoadName(quarkObject), assetType);
            }
            catch (Exception e)
            {
                Fail("Failed to start loading asset " + quarkObject.ObjectPath + ": " + e.Message);
                return false;
            }
            if (newRequest == null)
            {
                Fail("Failed to start loading asset: " + quarkObject.ObjectPath);
                return false;
            }
            request = newRequest;
            return true;
        }

        void Finish()
        {
            if (completed)
                return;
            TResult mapped;
            try
            {
                mapped = mapResult(loadedAsset);
            }
            catch (Exception e)
            {
                Fail("Failed to materialize asset " + quarkObject.ObjectPath + ": " + e.Message);
                return;
            }
            completed = true;
            loader.AddObjectReferenceOnly(quarkObject);
            objectRefHeld = true;
            operation.SetRelease(ReleaseResources);
            operation.Complete(mapped);
        }

        bool ReleaseResources()
        {
            if (objectRefHeld)
            {
                objectRefHeld = false;
                loader.RemoveObjectReferenceOnly(quarkObject);
            }
            if (lease != null)
                lease.Release();
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            if (objectRefHeld)
            {
                objectRefHeld = false;
                loader.RemoveObjectReferenceOnly(quarkObject);
            }
            if (lease != null)
                lease.Release();
            operation.Fail(error ?? "Failed to load asset.");
        }
    }

    /// <summary>
     /// 按 Bundle 预加载：加载每个根包及其全部传递依赖，成功后由句柄持有一份租约。
    /// </summary>
    internal sealed class QuarkBundlePreloadTask : IQuarkBatchTask
    {
        readonly QuarkAssetBundleLoader loader;
        readonly QuarkOperationHandle<bool> operation;
        readonly string[] roots;
        readonly Dictionary<string, int> leaseWeights;
        List<BundleLoadState> pending;
        bool leaseHeld;
        bool completed;

        internal QuarkBundlePreloadTask(QuarkAssetBundleLoader loader, string[] roots, bool async, out QuarkOperationHandle<bool> operation)
        {
            this.loader = loader;
            this.roots = roots;
            operation = new QuarkOperationHandle<bool>();
            this.operation = operation;
            leaseWeights = new Dictionary<string, int>(StringComparer.Ordinal);
            if (roots == null)
            {
                Fail("Bundle list is null.");
                return;
            }

            var distinctRoots = new List<string>(roots.Length);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < roots.Length; i++)
            {
                var root = roots[i];
                if (string.IsNullOrEmpty(root))
                {
                    Fail("Bundle name is null or empty at index " + i + ".");
                    return;
                }
                if (seen.Add(root))
                    distinctRoots.Add(root);
            }
            for (int i = 0; i < distinctRoots.Count; i++)
                loader.AddBundleLeaseWeights(leaseWeights, distinctRoots[i]);
            if (leaseWeights.Count > 0)
            {
                loader.AddBundleReferences(leaseWeights);
                leaseHeld = true;
            }
            this.roots = distinctRoots.ToArray();
            string error = null;

            if (!async)
            {
                if (!loader.EnsureBundleClosuresLoadedSync(this.roots, out error))
                {
                    Fail(error ?? "Failed to preload AssetBundles.");
                    return;
                }
                CompleteSuccess();
                return;
            }

            pending = new List<BundleLoadState>();
            if (!loader.TryBeginBundleLoads(this.roots, pending, out error))
            {
                Fail(error ?? "Failed to begin AssetBundle preload.");
                return;
            }
            if (pending.Count == 0)
            {
                CompleteSuccess();
                return;
            }
            operation.SetProgress(0f);
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            bool allDone;
            string error;
            if (!loader.PollBundleLoads(pending, out allDone, out error))
            {
                Fail(error ?? "Failed to load AssetBundles.");
                return;
            }
            int done = 0;
            if (pending != null)
            {
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i] != null && pending[i].IsFinished)
                        done++;
                }
            }
            if (pending != null && pending.Count > 0)
                operation.SetProgress((float)done / pending.Count);
            if (!allDone)
                return;
            CompleteSuccess();
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        void CompleteSuccess()
        {
            if (completed)
                return;
            completed = true;
            operation.SetRelease(ReleaseLease);
            operation.Complete(true);
        }

        bool ReleaseLease()
        {
            if (leaseHeld)
            {
                leaseHeld = false;
                loader.ReleaseBundleReferences(leaseWeights);
            }
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            if (leaseHeld)
            {
                leaseHeld = false;
                loader.ReleaseBundleReferences(leaseWeights);
            }
            operation.Fail(error ?? "Failed to preload AssetBundles.");
        }
    }

    /// <summary>
    /// 一次操作内批量加载多个 Address 对应的资产。
    /// <para>所需 Bundle 只加载一次并共享依赖；等待完成后一次性发起资产异步请求，不再为每个资产创建 Unity 协程。</para>
    /// </summary>
    internal sealed class QuarkAssetBatchTask<TResult> : IQuarkBatchTask
    {
        readonly QuarkAssetBundleLoader loader;
        readonly QuarkOperationHandle<TResult> operation;
        readonly Func<Object[], TResult> mapResult;
        readonly Type assetType;
        QuarkObject[] slotObjects;
        QuarkObject[] uniqueObjects;
        int[] slotToUnique;
        Dictionary<string, int> leaseWeights;
        string[] roots;
        List<BundleLoadState> pendingBundles;
        AssetBundleRequest[] requests;
        Object[] uniqueAssets;
        bool[] requestDone;
        int finishedRequests;
        string requestError;
        bool leaseHeld;
        bool objectRefsHeld;
        bool completed;

        internal QuarkAssetBatchTask(QuarkAssetBundleLoader loader, string[] addresses, Type assetType, Func<Object[], TResult> mapResult, bool async, out QuarkOperationHandle<TResult> operation)
        {
            this.loader = loader;
            this.assetType = assetType;
            this.mapResult = mapResult;
            operation = new QuarkOperationHandle<TResult>();
            this.operation = operation;
            if (addresses == null)
            {
                Fail("Asset address list is null.");
                return;
            }
            if (assetType == null)
            {
                Fail("Asset type is null.");
                return;
            }

            slotObjects = new QuarkObject[addresses.Length];
            slotToUnique = new int[addresses.Length];
            var uniqueIndex = new Dictionary<string, int>(addresses.Length, StringComparer.Ordinal);
            var uniqueList = new List<QuarkObject>(addresses.Length);
            var rootList = new List<string>(Math.Min(addresses.Length, 64));
            var rootUseCounts = new Dictionary<string, int>(addresses.Length, StringComparer.Ordinal);
            leaseWeights = new Dictionary<string, int>(addresses.Length, StringComparer.Ordinal);

            for (int i = 0; i < addresses.Length; i++)
            {
                var address = addresses[i];
                if (string.IsNullOrEmpty(address))
                {
                    Fail("Asset address is null or empty at index " + i + ".");
                    return;
                }
                QuarkObject quarkObject;
                if (!loader.TryResolveAsset(address, assetType, out quarkObject))
                {
                    Fail("Asset not found: " + address);
                    return;
                }
                slotObjects[i] = quarkObject;
                var key = string.IsNullOrEmpty(quarkObject.ObjectPath) ? quarkObject.ObjectName : quarkObject.ObjectPath;
                int uniqueIndexValue;
                if (!uniqueIndex.TryGetValue(key, out uniqueIndexValue))
                {
                    uniqueIndexValue = uniqueList.Count;
                    uniqueIndex[key] = uniqueIndexValue;
                    uniqueList.Add(quarkObject);
                }
                slotToUnique[i] = uniqueIndexValue;
                int rootUseCount;
                if (rootUseCounts.TryGetValue(quarkObject.BundleName, out rootUseCount))
                    rootUseCounts[quarkObject.BundleName] = rootUseCount + 1;
                else
                {
                    rootUseCounts.Add(quarkObject.BundleName, 1);
                    rootList.Add(quarkObject.BundleName);
                }
            }

            uniqueObjects = uniqueList.ToArray();
            roots = rootList.ToArray();
            if (uniqueObjects.Length == 0)
            {
                operation.Complete(mapResult(new Object[0]));
                return;
            }
            // 与逐次 LoadAsset 一致：每个结果槽位各自持有一份资源引用（含依赖包引用）。
            // 同一根 Bundle 的多个槽位合并权重，避免重复遍历同一份依赖闭包。
            foreach (var pair in rootUseCounts)
                loader.AddBundleLeaseWeights(leaseWeights, pair.Key, pair.Value);

            if (leaseWeights.Count > 0)
            {
                loader.AddBundleReferences(leaseWeights);
                leaseHeld = true;
            }
            string error = null;

            if (!async)
            {
                if (!loader.EnsureBundleClosuresLoadedSync(roots, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (!LoadAssetsSynchronously())
                    return;
                FinishBatch();
                return;
            }

            pendingBundles = new List<BundleLoadState>();
            if (!loader.TryBeginBundleLoads(roots, pendingBundles, out error))
            {
                Fail(error ?? "Failed to begin AssetBundle loads.");
                return;
            }
            if (pendingBundles.Count == 0)
            {
                pendingBundles = null;
                if (!BeginAssetRequests())
                    return;
            }
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (pendingBundles != null)
            {
                bool allDone;
                string error;
                if (!loader.PollBundleLoads(pendingBundles, out allDone, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                int done = 0;
                for (int i = 0; i < pendingBundles.Count; i++)
                {
                    if (pendingBundles[i] != null && pendingBundles[i].IsFinished)
                        done++;
                }
                if (pendingBundles.Count > 0)
                    operation.SetProgress(0.5f * done / pendingBundles.Count);
                if (!allDone)
                    return;
                pendingBundles = null;
                if (!BeginAssetRequests())
                    return;
            }

            if (requests == null)
                return;
            for (int i = 0; i < requests.Length; i++)
            {
                if (requestDone[i])
                    continue;
                var request = requests[i];
                if (request == null)
                {
                    Fail("Asset request is null: " + uniqueObjects[i].ObjectPath);
                    return;
                }
                if (!request.isDone)
                    continue;
                Object asset = null;
                string failure = null;
                try
                {
                    asset = request.asset;
                }
                catch (Exception e)
                {
                    failure = "Failed to read asset " + uniqueObjects[i].ObjectPath + ": " + e.Message;
                }
                if (failure == null && asset == null)
                    failure = "Failed to load asset: " + uniqueObjects[i].ObjectPath;
                if (failure != null)
                {
                    if (requestError == null)
                        requestError = failure;
                }
                else
                {
                    uniqueAssets[i] = asset;
                }
                requestDone[i] = true;
                requests[i] = null;
                finishedRequests++;
                operation.SetProgress(0.5f + 0.499f * finishedRequests / uniqueObjects.Length);
            }
            if (finishedRequests == uniqueObjects.Length)
            {
                if (requestError != null)
                    Fail(requestError);
                else
                    FinishBatch();
            }
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool LoadAssetsSynchronously()
        {
            uniqueAssets = new Object[uniqueObjects.Length];
            for (int i = 0; i < uniqueObjects.Length; i++)
            {
                var quarkObject = uniqueObjects[i];
                AssetBundle bundle;
                if (!loader.TryGetLoadedBundle(quarkObject.BundleName, out bundle))
                {
                    Fail("AssetBundle is not loaded: " + quarkObject.BundleName);
                    return false;
                }
                Object asset;
                try
                {
                    asset = bundle.LoadAsset(loader.GetAssetLoadName(quarkObject), assetType);
                }
                catch (Exception e)
                {
                    Fail("Failed to load asset " + quarkObject.ObjectPath + ": " + e.Message);
                    return false;
                }
                if (asset == null)
                {
                    Fail("Failed to load asset: " + quarkObject.ObjectPath);
                    return false;
                }
                uniqueAssets[i] = asset;
            }
            return true;
        }

        bool BeginAssetRequests()
        {
            requests = new AssetBundleRequest[uniqueObjects.Length];
            requestDone = new bool[uniqueObjects.Length];
            uniqueAssets = new Object[uniqueObjects.Length];
            finishedRequests = 0;
            for (int i = 0; i < uniqueObjects.Length; i++)
            {
                var quarkObject = uniqueObjects[i];
                AssetBundle bundle;
                if (!loader.TryGetLoadedBundle(quarkObject.BundleName, out bundle))
                {
                    Fail("AssetBundle is not loaded: " + quarkObject.BundleName);
                    return false;
                }
                AssetBundleRequest request;
                try
                {
                    request = bundle.LoadAssetAsync(loader.GetAssetLoadName(quarkObject), assetType);
                }
                catch (Exception e)
                {
                    Fail("Failed to start loading asset " + quarkObject.ObjectPath + ": " + e.Message);
                    return false;
                }
                if (request == null)
                {
                    Fail("Failed to start loading asset: " + quarkObject.ObjectPath);
                    return false;
                }
                requests[i] = request;
            }
            operation.SetProgress(0.5f);
            return true;
        }

        void FinishBatch()
        {
            if (completed)
                return;
            completed = true;
            loader.AddObjectReferences(slotObjects);
            objectRefsHeld = true;
            var resultObjects = new Object[slotObjects.Length];
            for (int i = 0; i < slotObjects.Length; i++)
                resultObjects[i] = uniqueAssets[slotToUnique[i]];
            operation.SetRelease(ReleaseResources);
            operation.Complete(mapResult(resultObjects));
        }

        bool ReleaseResources()
        {
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferences(slotObjects);
            }
            if (leaseHeld)
            {
                leaseHeld = false;
                loader.ReleaseBundleReferences(leaseWeights);
            }
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            pendingBundles = null;
            requests = null;
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferences(slotObjects);
            }
            if (leaseHeld)
            {
                leaseHeld = false;
                loader.ReleaseBundleReferences(leaseWeights);
            }
            operation.Fail(error ?? "Failed to load assets.");
        }
    }

    /// <summary>
    /// 加载单个资源的主资源 + 全部子资源（AssetBundle.LoadAssetWithSubAssetsAsync）。
    /// </summary>
    internal sealed class QuarkSubAssetsTask<TResult> : IQuarkBatchTask
    {
        readonly QuarkAssetBundleLoader loader;
        readonly QuarkOperationHandle<TResult> operation;
        readonly Func<Object[], TResult> mapResult;
        readonly Type assetType;
        readonly QuarkObject quarkObject;
        readonly QuarkBundleLoadLease lease;
        AssetBundleRequest request;
        Object[] loadedAssets;
        bool bundlesReady;
        bool objectRefsHeld;
        bool completed;

        internal QuarkSubAssetsTask(QuarkAssetBundleLoader loader, string assetName, Type assetType, Func<Object[], TResult> mapResult, bool async, out QuarkOperationHandle<TResult> operation)
        {
            this.loader = loader;
            this.assetType = assetType;
            this.mapResult = mapResult;
            operation = new QuarkOperationHandle<TResult>();
            this.operation = operation;
            if (assetType == null)
            {
                Fail("Asset type is null.");
                return;
            }
            QuarkObject resolved;
            if (!loader.TryResolveAsset(assetName, assetType, out resolved))
            {
                Fail("Asset not found: " + assetName);
                return;
            }
            quarkObject = resolved;
            lease = new QuarkBundleLoadLease(loader, quarkObject.BundleName);
            string error = null;
            if (!async)
            {
                if (!lease.EnsureSync(out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (!LoadSynchronously())
                    return;
                Finish();
                return;
            }
            if (!lease.BeginAsync(out error))
            {
                Fail(error ?? "Failed to begin AssetBundle loads.");
                return;
            }
            if (lease.TotalCount == 0)
            {
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (!bundlesReady)
            {
                bool allDone;
                string error;
                if (!lease.Poll(out allDone, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (lease.TotalCount > 0)
                    operation.SetProgress(0.5f * lease.DoneCount / lease.TotalCount);
                if (!allDone)
                    return;
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            if (request == null)
                return;
            if (!request.isDone)
            {
                operation.SetProgress(0.5f + 0.499f * request.progress);
                return;
            }
            Object[] assets = null;
            try
            {
                assets = request.allAssets;
            }
            catch (Exception e)
            {
                Fail("Failed to read sub assets " + quarkObject.ObjectPath + ": " + e.Message);
                return;
            }
            if (assets == null)
            {
                Fail("Failed to load asset with sub assets: " + quarkObject.ObjectPath);
                return;
            }
            loadedAssets = assets;
            Finish();
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool LoadSynchronously()
        {
            AssetBundle bundle;
            if (!loader.TryGetLoadedBundle(quarkObject.BundleName, out bundle))
            {
                Fail("AssetBundle is not loaded: " + quarkObject.BundleName);
                return false;
            }
            Object[] assets;
            try
            {
                assets = bundle.LoadAssetWithSubAssets(loader.GetAssetLoadName(quarkObject), assetType);
            }
            catch (Exception e)
            {
                Fail("Failed to load asset with sub assets " + quarkObject.ObjectPath + ": " + e.Message);
                return false;
            }
            if (assets == null)
            {
                Fail("Failed to load asset with sub assets: " + quarkObject.ObjectPath);
                return false;
            }
            loadedAssets = assets;
            return true;
        }

        bool BeginRequest()
        {
            AssetBundle bundle;
            if (!loader.TryGetLoadedBundle(quarkObject.BundleName, out bundle))
            {
                Fail("AssetBundle is not loaded: " + quarkObject.BundleName);
                return false;
            }
            AssetBundleRequest newRequest;
            try
            {
                newRequest = bundle.LoadAssetWithSubAssetsAsync(loader.GetAssetLoadName(quarkObject), assetType);
            }
            catch (Exception e)
            {
                Fail("Failed to start loading asset with sub assets " + quarkObject.ObjectPath + ": " + e.Message);
                return false;
            }
            if (newRequest == null)
            {
                Fail("Failed to start loading asset with sub assets: " + quarkObject.ObjectPath);
                return false;
            }
            request = newRequest;
            return true;
        }

        void Finish()
        {
            if (completed)
                return;
            completed = true;
            loader.AddObjectReferenceOnly(quarkObject);
            objectRefsHeld = true;
            operation.SetRelease(ReleaseResources);
            operation.Complete(mapResult(loadedAssets));
        }

        bool ReleaseResources()
        {
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferenceOnly(quarkObject);
            }
            if (lease != null)
                lease.Release();
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferenceOnly(quarkObject);
            }
            if (lease != null)
                lease.Release();
            operation.Fail(error ?? "Failed to load asset with sub assets.");
        }
    }

    /// <summary>
    /// 加载一个 Bundle 内的全部资源（AssetBundle.LoadAllAssetsAsync）。
    /// </summary>
    internal sealed class QuarkAllAssetsTask<TResult> : IQuarkBatchTask
    {
        readonly QuarkAssetBundleLoader loader;
        readonly QuarkOperationHandle<TResult> operation;
        readonly Func<Object[], TResult> mapResult;
        readonly QuarkBundleWarpper bundleWarpper;
        readonly QuarkBundleLoadLease lease;
        readonly QuarkObject[] bundleObjects;
        AssetBundleRequest request;
        Object[] loadedAssets;
        bool bundlesReady;
        bool objectRefsHeld;
        bool completed;

        internal QuarkAllAssetsTask(QuarkAssetBundleLoader loader, string bundleName, Func<Object[], TResult> mapResult, bool async, out QuarkOperationHandle<TResult> operation)
        {
            this.loader = loader;
            this.mapResult = mapResult;
            operation = new QuarkOperationHandle<TResult>();
            this.operation = operation;
            if (string.IsNullOrEmpty(bundleName))
            {
                Fail("AssetBundle name is null or empty.");
                return;
            }
            if (!loader.TryGetBundleWarpper(bundleName, out bundleWarpper))
            {
                Fail("AssetBundle does not exist in manifest: " + bundleName);
                return;
            }
            bundleObjects = bundleWarpper.QuarkAssetBundle.ObjectList.ToArray();
            lease = new QuarkBundleLoadLease(loader, bundleName);
            string error = null;
            if (!async)
            {
                if (!lease.EnsureSync(out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (!LoadSynchronously())
                    return;
                Finish();
                return;
            }
            if (!lease.BeginAsync(out error))
            {
                Fail(error ?? "Failed to begin AssetBundle loads.");
                return;
            }
            if (lease.TotalCount == 0)
            {
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (!bundlesReady)
            {
                bool allDone;
                string error;
                if (!lease.Poll(out allDone, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles.");
                    return;
                }
                if (lease.TotalCount > 0)
                    operation.SetProgress(0.5f * lease.DoneCount / lease.TotalCount);
                if (!allDone)
                    return;
                bundlesReady = true;
                if (!BeginRequest())
                    return;
            }
            if (request == null)
                return;
            if (!request.isDone)
            {
                operation.SetProgress(0.5f + 0.499f * request.progress);
                return;
            }
            Object[] assets = null;
            try
            {
                assets = request.allAssets;
            }
            catch (Exception e)
            {
                Fail("Failed to read all assets from bundle " + bundleWarpper.QuarkAssetBundle.BundleName + ": " + e.Message);
                return;
            }
            if (assets == null)
            {
                Fail("Failed to load all assets from bundle: " + bundleWarpper.QuarkAssetBundle.BundleName);
                return;
            }
            loadedAssets = assets;
            Finish();
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool LoadSynchronously()
        {
            AssetBundle bundle;
            if (!loader.TryGetLoadedBundle(bundleWarpper.QuarkAssetBundle.BundleName, out bundle))
            {
                Fail("AssetBundle is not loaded: " + bundleWarpper.QuarkAssetBundle.BundleName);
                return false;
            }
            Object[] assets;
            try
            {
                assets = bundle.LoadAllAssets();
            }
            catch (Exception e)
            {
                Fail("Failed to load all assets from bundle " + bundleWarpper.QuarkAssetBundle.BundleName + ": " + e.Message);
                return false;
            }
            if (assets == null)
            {
                Fail("Failed to load all assets from bundle: " + bundleWarpper.QuarkAssetBundle.BundleName);
                return false;
            }
            loadedAssets = assets;
            return true;
        }

        bool BeginRequest()
        {
            AssetBundle bundle;
            if (!loader.TryGetLoadedBundle(bundleWarpper.QuarkAssetBundle.BundleName, out bundle))
            {
                Fail("AssetBundle is not loaded: " + bundleWarpper.QuarkAssetBundle.BundleName);
                return false;
            }
            AssetBundleRequest newRequest;
            try
            {
                newRequest = bundle.LoadAllAssetsAsync();
            }
            catch (Exception e)
            {
                Fail("Failed to start loading all assets from bundle " + bundleWarpper.QuarkAssetBundle.BundleName + ": " + e.Message);
                return false;
            }
            if (newRequest == null)
            {
                Fail("Failed to start loading all assets from bundle: " + bundleWarpper.QuarkAssetBundle.BundleName);
                return false;
            }
            request = newRequest;
            return true;
        }

        void Finish()
        {
            if (completed)
                return;
            completed = true;
            loader.AddObjectReferences(bundleObjects);
            objectRefsHeld = true;
            operation.SetRelease(ReleaseResources);
            operation.Complete(mapResult(loadedAssets));
        }

        bool ReleaseResources()
        {
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferences(bundleObjects);
            }
            if (lease != null)
                lease.Release();
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            if (objectRefsHeld)
            {
                objectRefsHeld = false;
                loader.RemoveObjectReferences(bundleObjects);
            }
            if (lease != null)
                lease.Release();
            operation.Fail(error ?? "Failed to load all assets from bundle.");
        }
    }

    /// <summary>
    /// 场景加载任务：先等待所需 Bundle（共享加载），再驱动 Unity AsyncOperation；
    /// 整个流程由调度器轮询，不使用 Unity 协程。
    /// </summary>
    internal sealed class QuarkSceneLoadTask : IQuarkBatchTask
    {
        readonly QuarkAssetLoader loader;
        readonly QuarkOperationHandle<Scene> operation;
        readonly QuarkObject sceneObject;
        readonly string sceneName;
        readonly Func<QuarkObject, AsyncOperation> startScene;
        readonly Func<float> progressProvider;
        readonly Action<float> progressCallback;
        readonly Func<bool> condition;
        readonly QuarkBundleLoadLease lease;
        AsyncOperation sceneOperation;
        bool bundlesReady;
        bool activationRequested;
        bool objectRefHeld;
        bool completed;

        internal QuarkSceneLoadTask(QuarkAssetLoader loader, QuarkAssetBundleLoader bundleLoader, QuarkObject sceneObject,
            string sceneName, bool additive, Func<QuarkObject, AsyncOperation> startScene,
            Func<float> progressProvider, Action<float> progressCallback, Func<bool> condition,
            out QuarkOperationHandle<Scene> operation)
        {
            this.loader = loader;
            this.sceneObject = sceneObject;
            this.sceneName = sceneName;
            this.startScene = startScene;
            this.progressProvider = progressProvider;
            this.progressCallback = progressCallback;
            this.condition = condition;
            operation = new QuarkOperationHandle<Scene>();
            this.operation = operation;

            Scene loadedScene;
            if (loader.TryGetLoadedScene(sceneName, out loadedScene))
            {
                SceneManager.SetActiveScene(loadedScene);
                operation.SetRelease(ReleaseNone);
                operation.Complete(loadedScene);
                completed = true;
                return;
            }

            bundlesReady = bundleLoader == null;
            if (bundleLoader != null)
            {
                lease = new QuarkBundleLoadLease(bundleLoader, sceneObject.BundleName);
                string error;
                if (!lease.BeginAsync(out error))
                {
                    Fail(error ?? "Failed to begin AssetBundle loads for scene.");
                    return;
                }
                if (lease.TotalCount == 0)
                    bundlesReady = true;
            }
            if (bundlesReady)
            {
                if (!StartSceneOperation())
                    return;
            }
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (!bundlesReady)
            {
                bool allDone;
                string error;
                if (!lease.Poll(out allDone, out error))
                {
                    Fail(error ?? "Failed to load AssetBundles for scene.");
                    return;
                }
                if (lease.TotalCount > 0)
                    operation.SetProgress(0.4f * lease.DoneCount / lease.TotalCount);
                if (!allDone)
                    return;
                bundlesReady = true;
                if (!StartSceneOperation())
                    return;
            }
            if (sceneOperation == null)
                return;
            if (!sceneOperation.isDone)
            {
                if (!activationRequested)
                {
                    bool ready = false;
                    if (progressProvider != null)
                    {
                        var provided = progressProvider();
                        var sum = provided + sceneOperation.progress;
                        if (sum >= 1.9f)
                            ready = true;
                        else
                            ReportProgress(sum / 2f);
                    }
                    else
                    {
                        ReportProgress(sceneOperation.progress);
                        ready = sceneOperation.progress >= 0.9f;
                    }
                    if (!ready)
                        return;
                    if (condition != null && !condition())
                        return;
                    ReportProgress(1f);
                    sceneOperation.allowSceneActivation = true;
                    activationRequested = true;
                }
                return;
            }
            ReportProgress(1f);
            Scene scene = ResolveLoadedScene();
            loader.AddObjectReferenceOnly(sceneObject);
            objectRefHeld = true;
            loader.RegisterLoadedScene(sceneName, scene);
            operation.SetRelease(ReleaseResources);
            operation.Complete(scene);
            completed = true;
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool StartSceneOperation()
        {
            AsyncOperation newOperation;
            try
            {
                newOperation = startScene(sceneObject);
            }
            catch (Exception e)
            {
                Fail("Failed to start loading scene " + sceneName + ": " + e.Message);
                return false;
            }
            if (newOperation == null)
            {
                Fail("SceneManager.LoadSceneAsync returned null: " + sceneName);
                return false;
            }
            newOperation.allowSceneActivation = false;
            sceneOperation = newOperation;
            return true;
        }

        void ReportProgress(float value)
        {
            var clamped = Mathf.Clamp01(value);
            operation.SetProgress(0.4f + 0.599f * clamped);
            if (progressCallback != null)
                progressCallback(clamped);
        }

        Scene ResolveLoadedScene()
        {
            Scene scene = SceneManager.GetSceneByName(sceneName);
            if (scene.IsValid() && scene.isLoaded)
                return scene;
            scene = SceneManager.GetSceneByName(sceneObject.ObjectName);
            if (scene.IsValid() && scene.isLoaded)
                return scene;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var candidate = SceneManager.GetSceneAt(i);
                if (candidate.IsValid() && candidate.isLoaded
                    && !string.IsNullOrEmpty(candidate.path)
                    && string.Equals(candidate.path, sceneObject.ObjectPath, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
            return SceneManager.GetActiveScene();
        }

        bool ReleaseNone()
        {
            return true;
        }

        bool ReleaseResources()
        {
            if (objectRefHeld)
            {
                objectRefHeld = false;
                loader.RemoveObjectReferenceOnly(sceneObject);
            }
            if (lease != null)
                lease.Release();
            return true;
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            if (objectRefHeld)
            {
                objectRefHeld = false;
                loader.RemoveObjectReferenceOnly(sceneObject);
            }
            if (lease != null)
                lease.Release();
            operation.Fail(error ?? "Failed to load scene.");
        }
    }

    /// <summary>卸载单个已加载场景的句柄任务。</summary>
    internal sealed class QuarkSceneUnloadTask : IQuarkBatchTask
    {
        readonly QuarkAssetLoader loader;
        readonly string sceneName;
        readonly Action<float> progressCallback;
        readonly QuarkOperationHandle<bool> operation;
        AsyncOperation sceneOperation;
        bool completed;

        internal QuarkSceneUnloadTask(QuarkAssetLoader loader, string sceneName, Action<float> progressCallback, out QuarkOperationHandle<bool> operation)
        {
            this.loader = loader;
            this.sceneName = sceneName;
            this.progressCallback = progressCallback;
            operation = new QuarkOperationHandle<bool>();
            this.operation = operation;
            if (string.IsNullOrEmpty(sceneName))
            {
                Fail("Scene name is invalid.");
                return;
            }
            Scene scene;
            if (!loader.TryGetLoadedScene(sceneName, out scene) || !scene.IsValid())
            {
                Fail("Scene is not loaded: " + sceneName);
                return;
            }
            AsyncOperation newOperation;
            try
            {
                newOperation = SceneManager.UnloadSceneAsync(scene);
            }
            catch (Exception e)
            {
                Fail("Failed to unload scene " + sceneName + ": " + e.Message);
                return;
            }
            if (newOperation == null)
            {
                loader.UnregisterLoadedScene(sceneName);
                if (progressCallback != null)
                    progressCallback(1f);
                operation.Complete(true);
                completed = true;
                return;
            }
            sceneOperation = newOperation;
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (!sceneOperation.isDone)
            {
                var progress = Mathf.Clamp01(sceneOperation.progress);
                operation.SetProgress(progress);
                if (progressCallback != null)
                    progressCallback(progress);
                return;
            }
            if (progressCallback != null)
                progressCallback(1f);
            loader.UnregisterLoadedScene(sceneName);
            operation.Complete(true);
            completed = true;
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            operation.Fail(error ?? "Failed to unload scene.");
        }
    }

    /// <summary>按顺序卸载所有已加载场景的句柄任务。</summary>
    internal sealed class QuarkUnloadAllSceneTask : IQuarkBatchTask
    {
        readonly QuarkAssetLoader loader;
        readonly Action<float> progressCallback;
        readonly QuarkOperationHandle<bool> operation;
        string[] sceneNames;
        int sceneIndex;
        AsyncOperation sceneOperation;
        bool completed;

        internal QuarkUnloadAllSceneTask(QuarkAssetLoader loader, Action<float> progressCallback, out QuarkOperationHandle<bool> operation)
        {
            this.loader = loader;
            this.progressCallback = progressCallback;
            operation = new QuarkOperationHandle<bool>();
            this.operation = operation;
            sceneNames = loader.GetLoadedSceneNames();
            if (sceneNames.Length == 0)
            {
                operation.Complete(true);
                completed = true;
                return;
            }
            if (!StartNext())
                return;
            QuarkBatchLoadScheduler.Enqueue(this);
        }

        public bool IsDone
        {
            get { return operation.IsDone; }
        }

        public void Tick()
        {
            if (completed)
                return;
            if (sceneOperation == null)
            {
                if (!StartNext())
                    return;
            }
            if (!sceneOperation.isDone)
            {
                var progress = ((float)sceneIndex + Mathf.Clamp01(sceneOperation.progress)) / sceneNames.Length;
                operation.SetProgress(progress);
                if (progressCallback != null)
                    progressCallback(progress);
                return;
            }
            loader.UnregisterLoadedScene(sceneNames[sceneIndex]);
            sceneIndex++;
            sceneOperation = null;
            if (sceneIndex >= sceneNames.Length)
            {
                CompleteSuccess();
                return;
            }
            if (!StartNext())
                return;
            if (completed)
                return;
        }

        public void Abort(string error)
        {
            Fail(error);
        }

        bool StartNext()
        {
            while (sceneIndex < sceneNames.Length)
            {
                Scene scene;
                if (!loader.TryGetLoadedScene(sceneNames[sceneIndex], out scene) || !scene.IsValid())
                {
                    sceneIndex++;
                    continue;
                }
                AsyncOperation newOperation;
                try
                {
                    newOperation = SceneManager.UnloadSceneAsync(scene);
                }
                catch (Exception e)
                {
                    Fail("Failed to unload scene " + sceneNames[sceneIndex] + ": " + e.Message);
                    return false;
                }
                if (newOperation == null)
                {
                    loader.UnregisterLoadedScene(sceneNames[sceneIndex]);
                    sceneIndex++;
                    continue;
                }
                sceneOperation = newOperation;
                return true;
            }
            CompleteSuccess();
            return false;
        }

        void CompleteSuccess()
        {
            if (completed)
                return;
            completed = true;
            if (progressCallback != null)
                progressCallback(1f);
            if (!operation.IsDone)
            {
                operation.SetProgress(1f);
                operation.Complete(true);
            }
        }

        void Fail(string error)
        {
            if (completed)
                return;
            completed = true;
            operation.Fail(error ?? "Failed to unload scenes.");
        }
    }
}
