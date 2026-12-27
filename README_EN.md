# QuarkAsset Manual

A lightweight, dependency-free Unity asset management and hot-update plugin. Works with Unity 2019.4+ (C# 7.3).

## Features

- **Address lookup**: stable addresses, with legacy lookups by asset name / name.extension / asset path.
- **Loading**: sync, async, batch loading and bundle preloading; reference counting; AssetDatabase and AssetBundle modes.
- **Download / update**: manifest hash + bundle MD5 + size verification, concurrent downloads, retries, resume and obsolete cleanup.
- **Packing**: per-group build modes (whole group / per asset / by label), Local (streaming) and Remote content, hash/name bundle naming.
- **Version validation**: manifest content hash, update diff plan, local file verification and a manifest Compare / Merge / Parse tool window.
- **Unified boot**: one `QuarkLauncher` component handles check → download → verify → install → launch.

## Architecture and layout

QuarkAsset has three core layers plus a separate examples folder:

- **Common**: manifest models, Compare / Merge, JSON, MD5 / file integrity, shared utilities and async primitives. Used by both Runtime and Editor.
- **Runtime**: boot, asset loading and hot updates. It consumes Common models and never reads editor configuration assets.
- **Editor**: settings assets, groups, builder, windows, Play Mode debugging, version tools and CI.
- **Examples**: `QuarkLauncher` / hot-update usage examples.

The logical dependency direction is **`Editor → Runtime → Common`**: Editor produces build artifacts (AssetBundles, manifests and the editor-only Dataset), while Runtime consumes them and does not depend on editor windows or build workflows.

```text
[Editor]
  Data (QuarkAssetSettings / Groups / Entries)
    └─ Build → AssetBundles + QuarkManifest + QuarkDataset
  UI · PlayMode · Version · CI
        │ build artifacts / debug data
        ▼
[Runtime]
  QuarkLauncher / QuarkResources
    ├─ Boot: LaunchAsync / Launch → QuarkDataProxy + Loader
    ├─ Load: QuarkLoadModeProvider → Loader → tasks/scheduler → QuarkOperationHandle<T>
    └─ Update: QuarkUpdateManager → QuarkUpdatePlan → QuarkDownloader → Install
        │ uses
        ▼
[Common]
  QuarkManifest / QuarkBundle / QuarkObject · Compare / Merge
  LitJson · MD5 / file integrity · shared utilities and async primitives
```

### Modules and responsibilities

```text
Assets/QuarkAsset/
├─ Common/
│  ├─ Runtime/     manifest models, Compare/Merge, JSON, MD5/integrity, shared utilities, async primitives
│  └─ Editor/      editor constants, utilities, EditorCoroutine
├─ Runtime/
│  ├─ Loading/     QuarkResources, QuarkLauncher, QuarkLoadModeProvider, QuarkOperationHandle,
│  │               QuarkBatchLoadScheduler/Tasks, Dataset, State, Loader/, Requester/
│  └─ Update/      QuarkUpdateManager, QuarkUpdatePlan(Builder), QuarkDownloader,
│                  QuarkManifestIO, QuarkLocalStorage, QuarkUpdateSettings
├─ Editor/
│  ├─ Data/        QuarkAssetSettings / QuarkAssetGroup / QuarkAssetEntry
│  ├─ Build/       QuarkAssetBuilder / QuarkAssetBuildResult
│  ├─ UI/          QuarkAssetWindow and its four tabs
│  ├─ PlayMode/    QuarkAssetPlayMode
│  ├─ Version/     manifest Compare / Merge / Parse
│  └─ CI/          QuarkAssetCI
└─ Examples/       hot-update example
```

**Configuration is stored outside the package**, under **`Assets/QuarkAssetData/`** (writable and commit-friendly):

```text
Assets/QuarkAssetData/
├─ QuarkAssetSettings.asset     Single source: version, target, compression, output paths, remote URL, download options
└─ Groups/<GroupName>.asset     Groups and entries; entries reference assets by GUID and addresses are written into the manifest
```

### Key data flows

| Flow | Path |
| --- | --- |
| **Build** | `QuarkAssetSettings` + `Groups` → `QuarkAssetBuilder` → `BuildPipeline.BuildAssetBundles` → Local (StreamingAssets) / Remote bundles + `QuarkManifest.json` / `.hash`; the Play Mode Dataset is generated from the same group configuration |
| **Boot** | `QuarkResources.LaunchAsync` (local or after a remote update) → `QuarkDataProxy` + the selected Loader; `QuarkLauncher` is an optional Inspector adapter |
| **Load** | `QuarkResources.LoadXxxAsync` → `QuarkOperationHandle<T>`; `QuarkLoadModeProvider` dispatches to the AssetBundle or AssetDatabase Loader by current mode; `QuarkBatchLoadScheduler` polls tasks and shares in-flight bundle loads |
| **Update** | `QuarkUpdateManager` → compare local / remote manifests into `QuarkUpdatePlan` → `QuarkDownloader` downloads and verifies → `QuarkManifestIO` installs the local manifest → boot with persistent / streaming mixed roots |

### Key design rules

- **Single runtime facade**: `QuarkResources` is the public entry point; `QuarkLoadModeProvider` selects the mode, and both loaders follow the same Address, bundle dependency and reference-count semantics.
- **Handles own references**: resource, scene, batch and preload async APIs all return `QuarkOperationHandle<T>`; successful handles release their references through `Release()`, and scene handles must be released after the scene is unloaded.
- **Shared bundle loading**: in-flight loads for the same bundle are merged by `QuarkBatchLoadScheduler` / `BundleLoadState` across batch, single-asset and scene tasks; the scheduler is advanced by a single Update driver.
- **Two roots**: Remote bundles always load from the installed root (persistent); Local bundles always load from the built-in root (streaming). Both default to the paths written by the build tools.
- **Editor / runtime decoupling**: build configuration exists only under `Assets/QuarkAssetData/`; Runtime consumes manifests or Datasets, not Settings / Group assets.

## Install

- UPM: put this folder at `Packages/com.quarkasset` (Git URL with `?path=/Assets/QuarkAsset` also works).
- Or copy `Assets/QuarkAsset` into your project's `Assets/` folder.
- Commit the generated `Assets/QuarkAssetData/` assets.

## Quick start

1. Open `Window > QuarkAsset > QuarkAsset` and create `Assets/QuarkAssetData/QuarkAssetSettings.asset`.
2. In **Asset Groups**, create a group, drag assets in and set their Address.
3. In **Build**, set version, target, compression and output paths, then build.
4. For editor debugging, use **Play Mode** (Asset Database / Local Bundles / Remote Update).
5. For runtime, call **`QuarkResources.LaunchAsync()`** from a bootstrap script (pass a remote URL to update first); alternatively add the **QuarkLauncher** component and configure it in the Inspector.

## Runtime

### Direct launch (recommended)

`QuarkResources.LaunchAsync` is the single launch entry point. Defaults match the build output, so a plain-text local build needs no configuration:

```csharp
using System.Collections;
using Quark;
using UnityEngine;

IEnumerator Start()
{
    // Zero config: prefer the installed version (persistentDataPath/QuarkAsset),
    // otherwise fall back to the built-in version (streamingAssetsPath/QuarkAsset).
    var launch = QuarkResources.LaunchAsync();
    yield return launch;
    if (!launch.IsSucceeded)
    {
        Debug.LogError("[QuarkAsset] launch failed: " + launch.Error);
        yield break;
    }

    var texture = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");
}
```

For remote updates, just pass the remote root:

```csharp
// Check → download & verify → install the manifest → launch.
// Update failures fall back to the built-in version by default.
var launch = QuarkResources.LaunchAsync("https://cdn.example.com/quark/Android");
yield return launch;
if (!launch.IsSucceeded)
    Debug.LogError("[QuarkAsset] launch failed: " + launch.Error);
```

Common calls:

| Need | Call |
| --- | --- |
| Zero-config local launch | `QuarkResources.LaunchAsync()` |
| Remote update, then launch | `QuarkResources.LaunchAsync(remoteUrl)` |
| Encrypted manifest | `QuarkResources.LaunchAsync(remoteUrl, aesKey)`, or `LaunchAsync(aesKey: "...")` locally |
| Offset-encrypted bundles | `QuarkResources.LaunchAsync(remoteUrl, aesKey, encryptionOffset)` |
| Disable fallback on update failure | `QuarkResources.LaunchAsync(remoteUrl, fallbackToStreaming: false)` |
| Custom roots or force built-in / installed | `QuarkResources.LaunchAsync(new QuarkLaunchOptions { ... })` |
| Manifest already loaded | `QuarkResources.Launch(manifest)` |
| Editor-only AssetDatabase launch | `QuarkResources.LaunchEditorAsync(dataset)` (`UNITY_EDITOR` only) |

`QuarkLaunchOptions` defaults:

| Field | Default | Meaning |
| --- | --- | --- |
| `Source` | `Auto` | Local manifest source: `Auto` prefers the installed manifest and falls back to built-in; `StreamingAssets` forces built-in; `PersistentDataPath` forces installed |
| `RemoteUrl` | empty | Non-empty runs the remote update before launching (same as `LaunchAsync(remoteUrl, ...)`) |
| `AesKey` | empty | Manifest AES key; empty for plain-text manifests |
| `EncryptionOffset` | 0 | AssetBundle offset encryption; 0 when unused |
| `StreamingRoot` | `streamingAssetsPath/QuarkAsset` | Full path of the built-in manifest and Local bundles |
| `PersistentRoot` | `persistentDataPath/QuarkAsset` | Full path of the installed manifest and Remote bundles |
| `FallbackToStreaming` | `true` | Fall back to the built-in version when an update fails |

Behavior:

- **Two roots**: Local (`Remote=false`) bundles always come from the streaming root; Remote (`Remote=true`) bundles always come from the persistent root.
- **Updates**: `LaunchAsync(remoteUrl)` reuses `QuarkUpdateManager`'s check, verify, download and install flow with its default download settings. For custom retries, timeouts, concurrency and similar advanced options, use `QuarkUpdateManager` directly and finish with `QuarkResources.Launch(manifest, ...)`.
- **Fallback**: if the update fails and `FallbackToStreaming=true`, a warning is logged and the built-in version is launched, so the handle succeeds. If that fallback also fails, the handle fails with both reasons in `Error`.
- **Result**: the returned `QuarkOperationHandle<bool>` supports `yield return`, `await`, `.Task` and `Completed`; `Progress` exposes phase progress and `Error` explains failures. Optional callbacks are available too:

```csharp
QuarkResources.LaunchAsync(
    remoteUrl: "https://cdn.example.com/quark/Android",
    onSuccess: () => Debug.Log("ready"),
    onFailure: error => Debug.LogError(error));
```

- **Relaunching**: only one async launch may run at a time; another call while launching returns a failed handle. Calling again after completion first releases the previous mode's bundles and lookup tables, so existing load handles become invalid.

### Optional: `QuarkLauncher` component

If you prefer Inspector configuration, add `QuarkLauncher` to a GameObject; it delegates to the same `QuarkResources` launch entry points. Fields:

- `launchMode`: `StreamingAssets`, `PersistentDataPath`, `RemoteUpdate`, or editor-only `AssetDatabase`.
- `autoStart`, `streamingRelativePath`, `persistentRelativePath`, `manifestAesKey`, `encryptionOffset`.
- `remoteUrl`, `fallbackToStreamingOnUpdateFailure` and download/verification options.

`RemoteUpdate` runs `QuarkUpdateManager` first, installs the local catalog, then calls `QuarkResources.Launch(manifest, options)`. Remote bundles are read from the persistent root; Local bundles still come from StreamingAssets. Events: `OnCheckProgress`, `OnUpdateProgress`, `OnReady`, `OnError`. State: `IsReady`, `IsBusy`, `Error`, `LastUpdateError`, `Updater`.

### Loading

```csharp
var texture = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");
QuarkResources.UnloadAsset("ui/icons/logo");
```

Async loading returns `QuarkOperationHandle<T>`, not a `Coroutine`. Await it, subscribe to `Completed`, or use its `Task`:

```csharp
var handle = QuarkResources.LoadAssetAsync<GameObject>("ui/pages/main");
var prefab = await handle;                   // null on failure; inspect handle.Error
if (handle.IsSucceeded)
    Debug.Log(prefab.name);
handle.Release();                            // successful handles must release their references

// The callback overload still exists; subscribing to an already completed handle fires immediately.
var callbackHandle = QuarkResources.LoadAssetAsync<TextAsset>("DataA", asset => { });

// yield return handle is also supported (the handle implements CustomYieldInstruction),
// but the loading API itself returns a handle, never a Coroutine.
```

Handle members: `Status`, `IsDone`, `IsSucceeded`, `IsValid`, `IsReleased`, `Progress`, `Error`, `Result`, `Completed`, `Task`, `Release()` and `Dispose()`. `await handle` does not throw on failure: it returns the default result, so check `IsSucceeded` / `Status` and `Error`. `Release()` returns true only on the first call for a successful handle; failed handles hold no references and return false.

`LoadAssetAsync`, the non-generic `LoadAssetAsync(address, Type)`, `LoadPrefabAsync`, `LoadMainAndSubAssetsAsync`, `LoadAllAssetAsync`, all `LoadSceneAsync` overloads, `UnloadSceneAsync` and `UnloadAllSceneAsync` return this same handle family. Synchronous `LoadAssets*` variants return already-completed handles.

Batch loading:

```csharp
var load = QuarkResources.LoadAssetsAsync<GameObject>(addresses);
await load;                         // or yield return load;
if (load.IsSucceeded)
{
    for (int i = 0; i < load.Result.Length; i++)
        Instantiate(load.Result[i]);
}
load.Release();
```

Preload only:

```csharp
var preload = QuarkResources.PreloadAsync(new[] { "prefabs/enemy", "ui/icons/logo" });
if (await preload)
{
    var prefab = QuarkResources.LoadAsset<GameObject>("prefabs/enemy");
    Instantiate(prefab);
    QuarkResources.UnloadAsset("prefabs/enemy");
}
preload.Release();
```

Scene loading and unloading:

```csharp
var sceneHandle = QuarkResources.LoadSceneAsync("HandleScene", additive: true);
var scene = await sceneHandle;
var unloadHandle = QuarkResources.UnloadSceneAsync("HandleScene");
await unloadHandle;
unloadHandle.Release();
sceneHandle.Release();                       // unload the scene before releasing the scene handle
```

A successful scene handle holds references to the scene bundle and scene object. Wait for the unload handle before releasing it.

Batch APIs: `LoadAssetsAsync<T>`, `LoadAssets<T>`, `LoadAssetsAsync(addresses, type)`, `LoadAssets(addresses, type)`, `PreloadAsync`, `Preload`, `PreloadAssetBundlesAsync`, `PreloadAssetBundles`. They also return `QuarkOperationHandle<T>`; synchronous variants return completed handles.

Each bundle is loaded once per operation and shared between waiters; dependency closures are deduplicated; asset requests use one operation and a single hidden driver, not one Unity coroutine per asset. Duplicate addresses load the asset once but keep one result slot and one reference per slot. `Release()` is idempotent; do not both `Release()` and per-result `UnloadAsset` on the same results. A synchronous `LoadAsset` for a bundle whose async load is still in flight returns null; wait for the handle first. `Instantiate` remains main-thread work.

## Loading principles and performance

> Documents the current loading pipeline, the performance work already applied, and reproducible baselines. Implementation lives in `Runtime/Loading`, `Runtime/Update`, `Editor/Build` and `Common`.

### Loading principles

1. **Entry and mode dispatch**: `QuarkResources.Load*` → `QuarkLoadModeProvider`, which selects `QuarkAssetBundleLoader` or `QuarkAssetDatabaseLoader` for the current `QuarkLoadMode`.
2. **Single asset**: `QuarkSingleAssetTask<T>` resolves the Address → `QuarkBundleLoadLease` takes reference weights for the root bundle and its full dependency closure → `TryBeginBundleLoads` waits for or reuses a shared `BundleLoadState` → one `AssetBundle.LoadAssetAsync` → on success, the object reference and bundle lease are owned by `QuarkOperationHandle<T>`.
3. **Batch and preload**: `QuarkAssetBatchTask<T>` resolves addresses to unique objects. Duplicate addresses load the asset once but keep one result slot and one reference per slot, while root bundle weights are aggregated by use count. Once all bundles are ready, each unique object issues one `AssetBundleRequest`, and results are written back in input order. Preload only loads bundles, not assets.
4. **Scheduling and release**: single-asset, sub-asset, all-assets, preload, scene and unload tasks are queued in `QuarkBatchLoadScheduler` and polled by a single hidden driver `Update`. A successful handle's `Release()` returns both object references and bundle weights; `AssetBundle.Unload` runs only after weights reach zero.
5. **Sharing and caching**: in-flight loads for the same bundle are merged in `pendingBundleLoads` / `BundleLoadState`; dependency closures are cached in `bundleClosureCache`; multiple slots referencing the same root bundle traverse that closure only once.
6. **Other modes**: scene load / unload tasks drive `SceneManager`; AssetDatabase mode reads synchronously and completes the same handle API immediately.

Loading APIs never return a `Coroutine`, and the scheduler does not create one coroutine per asset; `await` / `Completed` are driven by handle completion. The startup manifest download still uses an internal coroutine and is not part of the asset loading API.

### Performance-related implementation

- **Loading**: a dedicated lightweight task for single assets avoids the full batch path's dictionaries, lists and mapping arrays; batch containers are pre-sized to the input count; `string[]` / `List<string>` inputs are copied once at exact length; the scheduler compacts completed tasks in one pass; bundle release no longer allocates temporary lists or scaled weight tables; the single-root lease no longer creates a `params` array.
- **Download**: `MaxConcurrentDownloads` controls concurrency, with timeout, retry, Range resume and streaming writes through `DownloadHandlerFile`; active bytes are maintained as an O(1) incremental total instead of O(n) summation; target directories are created once with de-duplication; global progress events are throttled to roughly 20 Hz, with a forced final report when a task completes.
- **Packaging**: bundle copy and MD5 share a single sequential read (on a hot-cache 64 MiB baseline this is about parity with copy-then-hash; the main benefit is one fewer full read); `SerializeWithHash` produces the manifest content and hash from one serialization, and catalog output, local install and the build report reuse that hash; stale-entry cleanup is a single O(n) compaction pass; entries already validated before the build are not checked with `File.Exists` again.
- **Verification**: MD5 uses a 64KB sequential buffer stream with a thread-local buffer and direct hexadecimal output; `VerifyFile` opens the file once for both the size check and MD5; multi-file directory MD5 no longer materializes a `MemoryStream` / `ToArray`; with `VerifyLocalBundles` enabled, newly shipped local bundles are not verified while building the plan and are checked once later by `VerifyUnchangedBundles`.

### Performance baseline

> Environment: Unity 2019.4.16 Editor, Windows, batchmode, with files in the OS cache. CPU / IO rows are averages of 3 runs; handle allocation and download progress events are separate Play Mode samples. Measurements come from temporary smoke benchmark scripts that are not committed.

| Item | Before | After | Notes |
| --- | --- | --- | --- |
| MD5 of a 64 MiB file | 553 ms | 379 ms | ~1.46×; ~116 → 169 MiB/s |
| `VerifyFile` (size + MD5) | 507 ms | 379 ms | ~1.34×; single open + 64KB buffer |
| Build-time manifest handling, 1500 bundles | 144 ms | 52 ms | JSON serializations reduced from 3 to 1 |
| Allocation per single-asset handle creation | ≈960 B | ≈448 B | Handle + task, average of 64 creations |
| Local HTTP download progress events (6 × 512 KiB) | 1025 | 11 | Global throttling; final byte count correct, event count varies with frame rate |

Additional verification: a local HTTP download of 6 bundles totaling 3 MiB succeeded and passed size + MD5 verification for every bundle; the manifest, hash file and build report for 11 built bundles agree, and every bundle passes its manifest hash check.

**Performance boundaries**: these are isolated CPU / IO baselines, not CDN throughput. Download throughput depends on bandwidth, concurrency and disk; tune `MaxConcurrentDownloads`. A full build is still dominated by Unity's `BuildPipeline.BuildAssetBundles`; the table measures builder-side overhead only. AssetBundle decompression and `Object.Instantiate` still run on Unity's main thread, so single-operation gains must not be extrapolated to a proportional end-to-end loading or build speedup.

## Update and verification

`QuarkUpdateManager` checks the remote manifest hash/catalog, compares local bundles, downloads changed Remote bundles, verifies size + MD5, then installs the local manifest with an atomic write. Call `StartUpdate()` after a successful check even when `plan.HasDownload` is false; it still installs the local catalog and applies cleanup. Events: `OnCheckProgress`, `OnCheckCompleted`, `OnUpdateProgress`, `OnUpdateCompleted`, `OnError`.

`Window/QuarkAsset/Version Tools` provides manifest Compare / Merge / Parse.

## Build and CI

`QuarkAssetBuilder.Build(settings)` builds explicit AssetBundleBuild entries. Addresses are written to `addressableNames`; Local groups output under StreamingAssets, Remote groups under the remote output path. Both output local and remote catalogs (`QuarkManifest.json`, `QuarkManifest.hash`).

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <project> `
  -executeMethod Quark.Editor.QuarkAssetCI.Build `
  -logFile build.log -quarkTarget Android -quarkVersion 1.0.5
```

Exit codes: 0 success, 1 config/argument error, 2 missing target module, 3 build failure, 4 uncaught exception. Success marker: `QUARK_BUILD_SUCCESS`.

## Migration notes

- `Runtime/V1`, `Runtime/V2`, `Editor/V1` and `Editor/V2` are merged into `Runtime/Loading`, `Runtime/Update` and `Editor`.
- Public `V2` suffixes are removed: `QuarkV2UpdateManager` → `QuarkUpdateManager`, `QuarkAssetSettingsV2` → `QuarkAssetSettings`, `QuarkAssetBuilderV2` → `QuarkAssetBuilder`, etc.
- Removed superseded systems: V1 GlobalConfig/BuildConfig windows, old V1 updater/downloader/verifier and build profiles. Old folder-scanned entries must be added to groups.
- Synchronous loading APIs such as `QuarkResources.LoadAsset*` and `UnloadAsset` remain. Async loading returns `QuarkOperationHandle<T>` instead of `Coroutine`; callback overloads remain, and callbacks for already-completed handles fire immediately.
- Launching is consolidated into `QuarkResources.LaunchAsync` (local or after a remote update), `QuarkResources.Launch(manifest)` and editor-only `QuarkResources.LaunchEditorAsync(dataset)`. The previous launch overloads (`LaunchAssetBundleMode*`, `LaunchAssetBundleModeFromPath`, `LaunchAssetDatabaseMode`, `SetAssetBundleModeManifest` / `SetAssetDatabaseModeDataset`), merged/diff-manifest runtime startup and `QuarkResources.QuarkManifestRequester` were removed.
- Only `Assets/QuarkAssetData/QuarkAssetSettings.asset` and `Groups/*.asset` are read as configuration.

See [Docs/QuarkAsset.md](Docs/QuarkAsset.md) for architecture and implementation details.
