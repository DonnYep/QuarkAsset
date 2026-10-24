[![License: MIT](https://img.shields.io/badge/License-MIT-brightgreen.svg)](LICENSE)
[![Issues:Welcome](https://img.shields.io/badge/Issues-welcome-blue.svg)](https://github.com/DonnYep/QuarkAsset/wiki)

# QuarkAsset v2 User Guide

[简体中文](README.md) | English

> This guide covers **v2** only. For v1 see [README_V1.md](README_V1.md); design and implementation details are in [Docs/QuarkAssetV2.md](Docs/QuarkAssetV2.md).
>
> Requires Unity 2019.4+ (C# 7.3). v1 and v2 coexist without breaking each other.

---

## Contents

- [0. Installation](#0-installation)
- [1. What is v2](#1-what-is-v2)
- [2. Five-minute setup](#2-five-minute-setup)
- [3. UI and operations](#3-ui-and-operations)
  - [3.1 Asset Groups](#31-asset-groups)
  - [3.2 Build](#32-build)
  - [3.3 Play Mode](#33-play-mode)
  - [3.4 Remote & Update](#34-remote--update)
- [4. Build output and version control](#4-build-output-and-version-control)
- [5. Runtime integration](#5-runtime-integration)
- [6. Build machine / Jenkins](#6-build-machine--jenkins)
- [7. Menus](#7-menus)
- [8. FAQ](#8-faq)

---

## 0. Installation

- **UPM (recommended)**: place the `QuarkAsset` folder under `Packages/` (e.g. `Packages/com.quarkasset`), or use a Git URL with `?path=/Assets/QuarkAsset`.
- **Classic**: copy `Assets/QuarkAsset` into your project's `Assets/`.
- All editable data lives in **`Assets/QuarkAssetData/`** (outside the package, writable and committable). v1 GlobalConfig / BuildConfig also live there. Do not edit files inside the package when installed via UPM.
- Upgrading from an early v2 build: data under `Assets/QuarkAsset/QuarkAssetData` is migrated automatically the first time the window opens.

---

## 1. What is v2

v2 replaces “drag folders + scan by extension” with “manual groups + explicit entries”, and rewrites the build and hot-update pipeline:

- **Manual groups**: a group decides how assets are packed (one bundle per group / one bundle per asset / buckets by label). Assets are assigned by drag-and-drop; extensions no longer matter.
- **Address lookup**: every entry has a unique `Address`, so runtime code can call `LoadAsset<T>("address")`. v1 lookup by asset name / name.extension / asset path still works.
- **Versioned builds**: build version, internal build number, platform, compression and remote paths are stored in a committable settings asset.
- **Hot update**: manifest hash + bundle MD5 + size verification, concurrent downloads, resume, retries and obsolete-bundle cleanup.
- **Editor debugging**: three Play Mode modes (no build / local bundles / update then load).
- **CI**: one command with arguments, exit codes and a success marker; Jenkins scripts are included.

Loading still goes through v1's `QuarkResources`, so existing gameplay code keeps working.

---

## 2. Five-minute setup

### Step 1: open the window

`Window > QuarkAsset > V2 > QuarkAsset`

### Step 2: create settings

Click the **New** icon at the top-right (or `Window > QuarkAsset > V2 > Create Or Select Settings`). This creates and selects:

```
Assets/QuarkAssetData/QuarkAssetSettings.asset
```

> This asset is the single source of truth for v2 and **should be committed**.

### Step 3: create a group and add assets

1. In the `Asset Groups` tab, click `+ Create Group`;
2. Drag assets from the Project window into the **object list on the right** (the whole right panel accepts drops; it highlights while dragging);
3. An asset can belong to only one group; assets already in another group are skipped with a message.

### Step 4: build

In the `Build` tab, set version / platform / remote URL, then click `Build`.

Default output:

```
Assets/StreamingAssets/QuarkAsset/        ← local groups + catalog
ServerData/<BuildTarget>/                 ← remote groups + catalog
```

### Step 5: run it in the editor

In the `Play Mode` tab, choose `Asset Database (fastest, no build)` and click `Enter Play Mode`.

Gameplay code stays the same:

```csharp
var tex = QuarkResources.LoadAsset<Texture2D>("demo/texture");
```

---

## 3. UI and operations

The window has four tabs: `Asset Groups` / `Build` / `Play Mode` / `Remote & Update`.

### 3.1 Asset Groups

The left side lists groups; the right side lists assets of the selected group(s). **When multiple groups are selected, the right list shows the union** and the leading `Group` column identifies the owner of each entry. The splitter is draggable and remembered.

![Asset Groups](Docs/Images/QuarkAssetV2_AssetGroups.png)

#### Group color tags

Every group gets an **identity color** when created (stored in the group asset; editor-only, not part of builds):

- Click the color swatch on the left group row to change it (the text area is reserved for renaming, so the two do not conflict);
- The palette has 12 colors; new groups take an unused color, old groups get a stable color derived from their GUID;
- Right-click a group → `Randomize Color` to change it;
- The right-side `Group` column and header show a matching colored dot.

> The save icon at the top of the window saves all changes (settings / groups / entries); the group toolbar only keeps `+ Create Group`.

#### Group operations

| Operation | How |
| --- | --- |
| Create | Toolbar `+ Create Group`, or right-click empty space → `Create Group` |
| Rename | **Slow double-click** (0.25–1.2 s), press `F2` (`Cmd+Enter` on macOS), or right-click → `Rename` |
| Delete | Right-click → `Delete Group` (asks for confirmation; deletes the group asset too) |
| Duplicate settings | Right-click → `Duplicate` (settings only, entries are not copied) |
| Multi-select | `Ctrl` / `Shift` (`Cmd` / `Shift` on macOS); right-click for batch changes |
| Batch group actions | Right-click → `Simplify Addresses` for the whole group; `Delete Group` / `Delete N Groups` |
| View assets of multiple groups | Select several groups; the right list shows the union and the `Group` column shows ownership; drops go to the last selected group |
| Quick edit | `Mode` / `Source` buttons in each group row open a menu; `Static` / `In Build` are checkboxes. The right object area only shows group info and the asset list |

Group settings:

| Setting | Values | Meaning |
| --- | --- | --- |
| Pack Mode | `Pack Together` | One bundle for the whole group (scenes and regular assets are split into two bundles) |
| | `Pack Separately` | One bundle per asset, good for frequently changing assets |
| | `Pack By Label` | One bundle per label bucket |
| Source | `Local` / `Remote` | Ship with the build / download from a CDN. Switching to `Remote` requires remote load URL and build path to be configured in the Build tab, otherwise the change is blocked with a warning |
| Static | on / off | Static assets are not overwritten by hot updates (similar to Addressables' Prevent Updates) |
| Bundle Naming | group name / group name + hash / hash only | Whether file names change when content changes (CDN cache busting) |

#### Asset operations

| Operation | How |
| --- | --- |
| Add | Drag assets into the right list; dragged folders are expanded into their assets |
| Rename Address | **Slow double-click** the entry, press `F2` (`Cmd+Enter` on macOS), or right-click → `Rename Address` |
| Simplify Address | Right-click one or more entries → `Simplify Address` / `Simplify Addresses`; uses the asset name and de-duplicates |
| Delete | Right-click `Delete` (multi: `Delete Selected (N)`) or the `Remove All` button in the object list header; `Remove All` supports `Ctrl+Z` (`Cmd+Z` on macOS) |
| Multi-select | `Ctrl` / `Shift` (`Cmd` / `Shift` on macOS); right-click for `Simplify Addresses`, `Copy N Addresses`, `Move To Group`, `Delete Selected (N)` |
| Labels | Right-click → `Labels > Add/Remove ...`, or `New Label...` |
| Locate asset | Double-click an entry / right-click → `Ping Asset` |
| Copy | Right-click → `Copy Address` / `Copy Asset Path` / `Copy GUID` |

> Assets are identified by **GUID**; Address is an independent lookup key. Moving or renaming an asset/folder keeps the entry valid because the path is re-resolved from the GUID; no need to drag it again. Address keeps its value (same as Addressables); use right-click `Simplify Addresses` when you want a path-like address.

> **Address is unique across the catalog.** The asset path is only its default value. Runtime `LoadAsset` looks up Address first, then falls back to v1's name/path rules.

#### Why the whole right panel accepts drops

The drop event is intercepted before `TreeView` and consumed, so column headers, rows and empty space all accept drops. The full-panel highlight indicates the drop target.

### 3.2 Build

| Area | Content |
| --- | --- |
| Config | Settings asset path (can be pinged); changes are written immediately and committed with the project |
| Version | `Build Version` (player-facing, e.g. 1.0.3), `Internal Build` (auto increment), `Auto Increment` |
| Build | Platform, compression (applies to the whole build), `Clean Build`, staging folder, whether to copy into StreamingAssets, StreamingAssets subfolder |
| Remote | Whether to emit a remote catalog, remote output folder, remote load URL, manifest AES encryption and key |
| Validation | Missing assets, duplicate Addresses, assets in multiple groups, invalid key length, etc. |
| Actions | `Build`, open output folders, `Copy CI Command`, `Open Build Report` |
| Last Build | Final bundle name, size and MD5 for each bundle |

![Build](Docs/Images/QuarkAssetV2_Build.png)

Paths support placeholders: `[BuildTarget]`, `[BuildVersion]`.

Build report: `Library/QuarkAsset/BuildReports/QuarkBuildReport.json` (not committed).

### 3.3 Play Mode

Choose a mode and click `Enter Play Mode`. A `[QuarkV2PlayModeHost]` object is created automatically in the scene:

| Mode | Behavior | Requirement |
| --- | --- | --- |
| `Asset Database` | No build; generates a dataset from groups and uses v1's AssetDatabase loader | The selected groups contain valid assets |
| `Local Bundles` | Loads v2 build output from `StreamingAssets/<subfolder>` | Build at least once from the Build tab |
| `Remote Update` | Fetches the remote catalog, verifies/downloads to `persistentDataPath/QuarkAsset`, then loads from there | Remote URL is reachable |

Notes:

- `Auto Bootstrap` is on by default. When disabled, click `Create Host In Current Scene`, or add the `Quark v2 Play Mode Host (Editor Only)` component manually.
- `Remote URL Override` only affects debugging and is not written into settings. `Use Local Remote Output` fills a `file:///.../ServerData/<target>` URL, so **no HTTP server is required**.
- Asset Database mode generates `Assets/QuarkAssetData/PlayMode/QuarkAssetPlayModeDataset.asset` (regenerable, gitignored). Click `Regenerate Dataset` after group changes.
- The host is compiled only in the editor (`#if UNITY_EDITOR`) and is never included in player builds.
- The manifest AES key is taken from Settings automatically.

### 3.4 Remote & Update

- Download settings: retries, timeout, concurrency, local MD5 verification, obsolete-bundle cleanup;
- Runtime URL preview for `QuarkManifest.json` / `QuarkManifest.hash`;
- `Copy Runtime Settings Code`: generates runtime initialization code;
- `Check Remote Now`: fetches the remote catalog and compares it with the local publish folder, verifying file MD5 (pre-publish self-check);
- Open StreamingAssets / persistentDataPath folders.

---

## 4. Build output and version control

```
Assets/QuarkAssetData/
    QuarkAssetSettings.asset          ← v2 build settings (commit)
    Groups/<GroupName>.asset          ← v2 groups (commit)
    PlayMode/…                        ← gitignored (editor debugging, regenerable)
    GlobalConfig/…                    ← v1 global config (commit)
    BuildConfig/Configs/…             ← v1 build profiles (commit)

Assets/StreamingAssets/<subfolder>/   ← output (local groups + catalog), commit or ignore as needed
ServerData/<BuildTarget>/             ← output (remote groups + catalog), upload to CDN
QuarkAssetBuild/<BuildTarget>/        ← staging output, gitignored
Library/QuarkAsset/BuildReports/      ← build reports, not committed
```

The catalog is a superset of v1's `QuarkManifest`, so the v1 loader can consume v2 output directly.

> All of the above lives outside the package: when QuarkAsset is installed via UPM, `Packages/...` is read-only, so all editor-written/migrated data goes to `Assets/QuarkAssetData`.

---

## 5. Runtime integration

### 5.1 Check and update at startup

```csharp
using Quark.V2;

var settings = QuarkV2UpdateSettings.CreateDefault();
settings.RemoteUrl = "https://cdn.example.com/quark/Android";
settings.AesKey = "";                     // required when the manifest is encrypted
settings.MaxConcurrentDownloads = 3;
settings.RetryCount = 3;
settings.TimeoutSeconds = 30;
settings.VerifyLocalBundles = true;       // verify local MD5
settings.DeleteObsoleteBundles = true;

var updater = new QuarkV2UpdateManager(settings);
updater.OnCheckCompleted += plan =>
{
    if (plan == null) return;             // check failed; see OnError
    Debug.Log(plan.GetSummary());         // version / pending count and size
    if (plan.HasDownload) updater.StartUpdate();
    else StartGame();
};
updater.OnUpdateProgress += p => { /* p.CompletedCount / p.Progress */ };
updater.OnUpdateCompleted += r => { if (r.Success) StartGame(); };
updater.OnError += Debug.LogError;
updater.CheckForUpdates();
```

### 5.2 Initialize the loader

```csharp
// Updated content lives in persistentDataPath/QuarkAsset
var root = Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME);
QuarkResources.LaunchAssetBundleMode(root,
    () => StartGame(),
    err => Debug.LogError(err),
    aesKey, 0);

// For content shipped with the build (no hot update), point to the StreamingAssets subfolder
// QuarkResources.LaunchAssetBundleMode(Path.Combine(Application.streamingAssetsPath, "QuarkAsset"), ...);
```

### 5.3 Load assets

```csharp
// Address (recommended for v2)
var tex = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");

// v1's three lookup styles also work
var audio = QuarkResources.LoadAsset<AudioClip>("MyAudio");
var text  = QuarkResources.LoadAsset<TextAsset>("MyText.json");
var prefab = QuarkResources.LoadAsset<GameObject>("Assets/Prefabs/MyPrefab.prefab");

QuarkResources.LoadAssetAsync<GameObject>("ui/pages/main", go => { /* ... */ });
QuarkResources.UnloadAsset("ui/icons/logo");
```

> Address is case-sensitive and cannot contain `[` or `]` (reserved by the engine for sub-asset syntax).

---

## 6. Build machine / Jenkins

### 6.1 Command

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <project> `
  -executeMethod Quark.Editor.V2.QuarkAssetCI.Build `
  -logFile build.log `
  -quarkTarget Android -quarkVersion 1.0.5 `
  -quarkReportPath BuildReports/QuarkBuildReport.json
```

Available arguments:

| Argument | Meaning |
| --- | --- |
| `-quarkSettings <path>` | Settings asset path (default `Assets/QuarkAssetData/QuarkAssetSettings.asset`) |
| `-quarkTarget <BuildTarget>` | Override platform |
| `-quarkVersion <x.y.z>` | Override player-facing version |
| `-quarkInternalVersion <n>` | Override internal build number |
| `-quarkRemoteUrl <url>` | Override remote load URL |
| `-quarkRemoteBuildPath <path>` | Override remote output folder |
| `-quarkStreamingRelative <path>` | Override StreamingAssets subfolder |
| `-quarkCompression <None\|LZMA\|LZ4\|LZ4HC>` | Override compression |
| `-quarkClean <true\|false>` | Override “clean output before build” |
| `-quarkReportPath <file>` | Copy the build report to a custom location |

Command-line overrides **are not written back** to the settings asset. To pin a version, edit and commit the asset.

### 6.2 Exit codes and log markers

| Exit code | Meaning | Log marker |
| --- | --- | --- |
| 0 | Success | `QUARK_BUILD_SUCCESS` |
| 1 | Missing settings / invalid arguments | `QUARK_BUILD_FAILED code=1` |
| 2 | Target platform module not installed | `code=2` |
| 3 | Validation or build failure | `code=3` |
| 4 | Unhandled exception | `code=4` |

### 6.3 Scripts in this repository

| File | Purpose |
| --- | --- |
| [Tools/QuarkAssetBuild.ps1](Tools/QuarkAssetBuild.ps1) | One-click Windows build (checks exit code + success marker) |
| [Tools/QuarkAssetBuild.bat](Tools/QuarkAssetBuild.bat) | Argument pass-through wrapper |
| [Tools/quark-build.sh](Tools/quark-build.sh) | Linux / macOS agent version |
| [Tools/Jenkinsfile](Tools/Jenkinsfile) | Parameterized Jenkins pipeline example (archives output and reports) |

Local example:

```powershell
$env:UNITY_PATH = "D:\Unity\UnityApps\2019.4.16\Editor\Unity.exe"
./Tools/QuarkAssetBuild.ps1 -Target StandaloneWindows64 -Version 1.0.5
```

On Jenkins: checkout → call `Tools/QuarkAssetBuild.ps1` (pass `-Target/-Version/-RemoteUrl/-ReportPath`) → archive `ServerData/`, `Assets/StreamingAssets/QuarkAsset/`, `BuildReports/` and `quark-build.log`.

---

## 7. Menus

```
Window/QuarkAsset/V2
├─ QuarkAsset                     ← main window
├─ Create Or Select Settings
└─ Build
   ├─ Build AssetBundles
   ├─ Open Local Output
   └─ Open Remote Output

Assets/QuarkAsset V2
└─ Add Selection To Group          ← Project window context menu
```

All v1 editor entries are under `Window/QuarkAsset/V1/...`; see [README_V1.md](README_V1.md).

---

## 8. FAQ

**Can't drop into the right list?**
Select a group first; if none is selected a `New Group` is created automatically. The whole right panel highlights while dragging, and the Console logs `拖入 N 个资源到分组 X`.

**Groups appear empty after a build?**
The build reimports group assets. The window reimports and reloads settings automatically; if it is still empty, close and reopen the window.

**Play Mode says it cannot find `QuarkManifest.json` in Local Bundles mode?**
Build once from the Build tab first; this mode reads `StreamingAssets/<subfolder>`.

**Remote Update keeps failing?**
Make sure the remote URL is reachable (a browser can open `<url>/QuarkManifest.json`). For local debugging, click `Use Local Remote Output` to use `file://`. When the manifest is encrypted, the key must match the build.

**Updated successfully but assets fail to load?**
Make sure `LaunchAssetBundleMode` points to the same root as the update output: `persistentDataPath/QuarkAsset` by default.

**I renamed an Address; which one should code use?**
Use the new Address. Address is unique in the catalog and can be changed freely without being affected by asset path changes.

**Why is there no `.manifest` file in the build output?**
v2 uses `QuarkManifest.json` as the only catalog; Unity-generated `.manifest` files are removed.

**I deleted a group asset in the Project window; does it leave a stale entry?**
No. The deletion callback prunes invalid group references and refreshes the group tree. If it was an accident, `Ctrl+Z` restores the group asset and it is re-attached automatically.

**I renamed/moved the folder containing an asset; does the entry break?**
No. Entries store GUIDs; the path is a cache resolved from the GUID. Asset moves trigger an `AssetPostprocessor` that refreshes the path, so builds and validation use the new path. Address does not change automatically (same as Addressables); use right-click `Simplify Addresses` for a path-like address.

**Can the same asset be in two groups?**
No. AssetBundle builds cannot put one asset into two bundles; v2 blocks it during drag-and-drop and before building.

**Can compression be set per group?**
No. In Unity 2019 `BuildAssetBundles` compression is a build-wide option; splitting builds per group would break cross-group dependencies.

---

For design details, output layout, verification flow and maintenance notes, see [Docs/QuarkAssetV2.md](Docs/QuarkAssetV2.md).
