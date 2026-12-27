# QuarkAsset 使用手册

轻量、无外部依赖的 Unity 资源管理与热更新插件。放进工程即可使用，适用于 Unity 2019.4+（C# 7.3）。

## 功能总览

- **Address 资源寻址**：每个条目有一个稳定的 `Address`，加载支持 Address、资源名和资源路径。
- **资源加载**：同步、异步、一次性批量加载、按 Address/Bundle 预加载；带引用计数和 AssetDatabase / AssetBundle 两种模式。
- **下载与更新**：远端清单哈希 + 包体 MD5 + 大小三重校验，并发下载、失败重试、断点续传、过期清理。
- **打包**：分组决定分包方式，支持整组一包、每资源一包、按标签分包，区分随包 Local 与远端 Remote。
- **版本验证**：清单内容哈希、更新差异计划、本地文件校验，以及清单 Compare / Merge / Parse 工具窗口。
- **统一启动**：一个 `QuarkLauncher` 组件即可完成「检查更新 → 下载 → 校验 → 安装 → 启动加载」。

## 架构与目录结构

QuarkAsset 分为三层核心模块，另有独立的示例目录：

- **Common**：清单模型、比较 / 合并、JSON、MD5 / 文件完整性、公共工具与异步基础。被 Runtime 与 Editor 共用。
- **Runtime**：运行时启动、资源加载与热更新。只从 Common 获取模型，不读取编辑器配置资产。
- **Editor**：配置资产、分组、构建器、窗口、Play Mode 调试、版本工具与 CI。
- **Examples**：`QuarkLauncher` / 热更新调用示例。

逻辑依赖方向为 **`Editor → Runtime → Common`**：Editor 生成构建产物（AssetBundle、清单、Play Mode 用的 Dataset），Runtime 读取这些产物；运行时不依赖编辑器窗口或构建流程。

```text
[Editor]
  Data（QuarkAssetSettings / Groups / Entries）
    └─ Build → AssetBundle + QuarkManifest + QuarkDataset
  UI · PlayMode · Version · CI
        │ 生成构建产物 / 调试数据
        ▼
[Runtime]
  QuarkLauncher / QuarkResources
    ├─ 启动：LaunchAsync / Launch → QuarkDataProxy + Loader
    ├─ 加载：QuarkLoadModeProvider → Loader → 任务 / 调度器 → QuarkOperationHandle<T>
    └─ 更新：QuarkUpdateManager → QuarkUpdatePlan → QuarkDownloader → Install
        │ 使用
        ▼
[Common]
  QuarkManifest / QuarkBundle / QuarkObject · Compare / Merge
  LitJson · MD5 / 文件完整性 · 公共工具与异步基础
```

### 目录与职责

```text
Assets/QuarkAsset/
├─ Common/
│  ├─ Runtime/     清单模型、比较/合并、JSON、MD5/完整性、公共工具、异步基础
│  └─ Editor/      编辑器常量、工具、EditorCoroutine
├─ Runtime/
│  ├─ Loading/     QuarkResources、QuarkLauncher、QuarkLoadModeProvider、QuarkOperationHandle、
│  │               QuarkBatchLoadScheduler/Tasks、Dataset、State、Loader/、Requester/
│  └─ Update/      QuarkUpdateManager、QuarkUpdatePlan(Builder)、QuarkDownloader、
│                  QuarkManifestIO、QuarkLocalStorage、QuarkUpdateSettings
├─ Editor/
│  ├─ Data/        QuarkAssetSettings / QuarkAssetGroup / QuarkAssetEntry
│  ├─ Build/       QuarkAssetBuilder / QuarkAssetBuildResult
│  ├─ UI/          QuarkAssetWindow 与四个页签
│  ├─ PlayMode/    QuarkAssetPlayMode
│  ├─ Version/     清单 Compare / Merge / Parse
│  └─ CI/          QuarkAssetCI
└─ Examples/       统一热更新示例
```

**配置数据在包外**，固定写入 **`Assets/QuarkAssetData/`**（可写、可提交）：

```text
Assets/QuarkAssetData/
├─ QuarkAssetSettings.asset     唯一配置源：版本、平台、压缩、输出路径、远端地址、下载参数
└─ Groups/<GroupName>.asset     分组与条目；条目以 GUID 引用工程资源，Address 写入清单
```

### 关键数据流

| 流程 | 路径 |
| --- | --- |
| **构建** | `QuarkAssetSettings` + `Groups` → `QuarkAssetBuilder` → `BuildPipeline.BuildAssetBundles` → Local（StreamingAssets）/ Remote 包体 + `QuarkManifest.json` / `.hash`；Play Mode 的 Dataset 由同一份分组配置生成 |
| **启动** | `QuarkResources.LaunchAsync`（本地 / 远端更新后启动）→ `QuarkDataProxy` + 对应 Loader；`QuarkLauncher` 是 Inspector 适配层 |
| **加载** | `QuarkResources.LoadXxxAsync` → `QuarkOperationHandle<T>`；`QuarkLoadModeProvider` 按当前模式分派到 AssetBundle / AssetDatabase Loader，任务由 `QuarkBatchLoadScheduler` 轮询推进并共享在途 Bundle |
| **更新** | `QuarkUpdateManager` → 比较本地 / 远端清单生成 `QuarkUpdatePlan` → `QuarkDownloader` 下载并校验 → `QuarkManifestIO` 安装本地清单 → 按 persistent / streaming 混合根启动 |

### 关键设计约束

- **单一运行时入口**：`QuarkResources` 是公共门面；`QuarkLoadModeProvider` 负责模式分派，两个 Loader 使用一致的 Address、Bundle 依赖和引用计数语义。
- **句柄拥有引用**：资源、场景、批量与预加载的异步入口都返回 `QuarkOperationHandle<T>`；成功句柄在 `Release()` 时归还引用，场景需先卸载再释放场景句柄。
- **共享 Bundle 加载**：同一 Bundle 的异步加载由 `QuarkBatchLoadScheduler` / `BundleLoadState` 合并，批量任务、单资源任务与场景任务共用；整个调度器只挂一个 Update 驱动。
- **双根路径**：Remote 包固定从已安装根（persistent）读取，Local 包固定从随包根（streaming）读取；两个根默认与构建工具的输出目录一致。
- **编辑器与运行时解耦**：构建配置只存在于 `Assets/QuarkAssetData/`；运行时消费清单或 Dataset，不读取 Settings / Group 资产。

## 安装

- **UPM（推荐）**：把 `QuarkAsset` 目录放到工程的 `Packages/com.quarkasset`，或用 Git URL + `?path=/Assets/QuarkAsset`。
- **直接使用**：把 `Assets/QuarkAsset` 复制到工程的 `Assets/` 下。
- 无额外包依赖；配置资产需要随工程提交。

## 五分钟上手

1. 打开 `Window > QuarkAsset > QuarkAsset`（或 `Window > QuarkAsset > Create Or Select Settings`）。
2. 点窗口右上角的 **新建** 图标，生成 `Assets/QuarkAssetData/QuarkAssetSettings.asset`。
3. 在 **Asset Groups** 页签新建分组，把资源拖到右侧列表；设置 Address。
4. 在 **Build** 页签配置版本、平台、压缩、输出路径后点 **Build**。
5. 在 **Play Mode** 页签选择调试方式（Asset Database / Local Bundles / Remote Update）并进入播放。
6. 实际运行时，在启动脚本里调用 **`QuarkResources.LaunchAsync()`**（或传入远端地址进行热更新）；也可以挂 **`QuarkLauncher`** 组件在 Inspector 中配置。

## 编辑器

主窗口 `Window > QuarkAsset > QuarkAsset` 有四个页签：

| 页签 | 用途 |
| --- | --- |
| Asset Groups | 分组与条目管理；`QuarkAssetGroup.BundleMode`：PackTogether / PackSeparately / PackTogetherByLabel；ContentSource：Local / Remote |
| Build | 版本号、内部构建号、平台、压缩、中间目录、StreamingAssets 输出、远端目录与 URL、构建 |
| Play Mode | Asset Database / Local Bundles / Remote Update 调试入口，自动挂载 `QuarkPlayModeHost` |
| Remote & Update | 下载参数、远端地址预览、`Check Remote Now` 自检、复制运行时配置代码 |

其他菜单：

- `Window/QuarkAsset/Build/Build AssetBundles`、`Open Local Output`、`Open Remote Output`
- `Window/QuarkAsset/Version Tools`：清单 Compare / Merge / Parse
- `Assets/QuarkAsset/Add Selection To Group`

Play Mode 的宿主类型是 `QuarkPlayModeHost`（只在 Editor 下编译，`#if UNITY_EDITOR`）。关闭 `Auto Bootstrap` 后可以手动把组件挂到场景。

## 运行时启动

### 直接调用（推荐）

`QuarkResources.LaunchAsync` 是统一启动入口，目录默认与构建工具一致，明文清单、无远端时也可以直接启动：

```csharp
using System.Collections;
using Quark;
using UnityEngine;

IEnumerator Start()
{
    // 零配置：有已安装版本（persistentDataPath/QuarkAsset）用已安装版本，
    // 否则用随包版本（streamingAssetsPath/QuarkAsset）。
    var launch = QuarkResources.LaunchAsync();
    yield return launch;
    if (!launch.IsSucceeded)
    {
        Debug.LogError("[QuarkAsset] 启动失败：" + launch.Error);
        yield break;
    }

    var texture = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");
}
```

需要热更新时只多传一个远端根地址：

```csharp
// 先检查 → 下载校验 → 安装清单 → 启动；更新失败默认回退到随包版本。
var launch = QuarkResources.LaunchAsync("https://cdn.example.com/quark/Android");
yield return launch;
if (!launch.IsSucceeded)
    Debug.LogError("[QuarkAsset] 启动失败：" + launch.Error);
```

常用调用一览：

| 需求 | 调用 |
| --- | --- |
| 本地零配置启动 | `QuarkResources.LaunchAsync()` |
| 远端热更新后启动 | `QuarkResources.LaunchAsync(remoteUrl)` |
| 清单加密 | `QuarkResources.LaunchAsync(remoteUrl, aesKey)`，本地则用 `LaunchAsync(aesKey: "...")` |
| Bundle 偏移加密 | `QuarkResources.LaunchAsync(remoteUrl, aesKey, encryptionOffset)` |
| 关闭更新失败回退 | `QuarkResources.LaunchAsync(remoteUrl, fallbackToStreaming: false)` |
| 自定义目录、强制读取随包 / 已安装清单 | `QuarkResources.LaunchAsync(new QuarkLaunchOptions { ... })` |
| 清单已经加载好 | `QuarkResources.Launch(manifest)` |
| 编辑器不打包直接加载 | `QuarkResources.LaunchEditorAsync(dataset)`（仅 `UNITY_EDITOR`） |

`QuarkLaunchOptions` 的全部字段都有默认值，只有与默认约定不同时才需要设置：

| 字段 | 默认值 | 说明 |
| --- | --- | --- |
| `Source` | `Auto` | 本地启动读取哪份清单：`Auto` 优先已安装、不可用时回退随包；`StreamingAssets` 只读随包；`PersistentDataPath` 只读已安装 |
| `RemoteUrl` | 空 | 非空时先更新再启动，等价于 `LaunchAsync(remoteUrl, ...)` |
| `AesKey` | 空 | 清单 AES 密钥；未加密留空 |
| `EncryptionOffset` | 0 | AssetBundle 偏移加密值；未启用为 0 |
| `StreamingRoot` | `streamingAssetsPath/QuarkAsset` | 随包清单与 Local 包体的根目录（完整路径） |
| `PersistentRoot` | `persistentDataPath/QuarkAsset` | 已安装清单与 Remote 包体的根目录（完整路径） |
| `FallbackToStreaming` | `true` | 更新失败时是否回退到随包版本 |

行为说明：

- **双根分流**：Local（`Remote=false`）包体始终从随包根读取；Remote（`Remote=true`）包体始终从已安装根读取。
- **更新流程**：`LaunchAsync(remoteUrl)` 内部复用 `QuarkUpdateManager` 的检查、校验、下载与安装流程；只使用更新器的默认下载参数。需要自定义重试、超时、并发等高级参数时，继续直接使用 `QuarkUpdateManager`，安装完成后调用 `QuarkResources.Launch(manifest, ...)`。
- **回退**：更新失败且 `FallbackToStreaming=true` 时记录警告并启动随包版本，句柄结果为成功；回退也失败时句柄失败，错误信息包含更新失败与回退失败两段原因。
- **进度与结果**：句柄是 `QuarkOperationHandle<bool>`，支持 `yield return`、`await`、`.Task`、`Completed`，`Progress` 给出阶段进度，失败原因看 `Error`。也可以直接传回调：

```csharp
QuarkResources.LaunchAsync(
    remoteUrl: "https://cdn.example.com/quark/Android",
    onSuccess: () => Debug.Log("ready"),
    onFailure: error => Debug.LogError(error));
```

- **重复启动**：同一时间只允许一次异步启动；启动中再次调用会得到失败的句柄。启动完成后再调用会先释放旧模式的 Bundle 与寻址信息，之前拿到的加载句柄随资源一起失效。

### 可选：`QuarkLauncher` 组件

不想写启动脚本时，给任意场景物体添加 `QuarkLauncher`，在 Inspector 中设置；它内部复用上述 `QuarkResources` 启动入口：

| 字段 | 说明 |
| --- | --- |
| `launchMode` | `StreamingAssets`：从随包清单启动；`PersistentDataPath`：从已安装的本地清单启动；`RemoteUpdate`：先更新再启动；`AssetDatabase`：仅编辑器调试 |
| `autoStart` | Awake 时自动启动 |
| `streamingRelativePath` / `persistentRelativePath` | 相对 `Application.streamingAssetsPath` / `Application.persistentDataPath` 的子目录；默认 `QuarkAsset` |
| `manifestAesKey` / `encryptionOffset` | 清单钥匙与 Bundle 偏移加密 |
| `remoteUrl` | `RemoteUpdate` 的远端根地址 |
| `fallbackToStreamingOnUpdateFailure` | 更新失败时回退到随包 StreamingAssets 版本 |
| 下载参数 | retry / timeout / 并发数 / 本地 MD5 校验 / 清理过期包体 / 清理失败临时文件 |

启动流程：`RemoteUpdate` 先由 `QuarkUpdateManager` 检查、校验、下载并安装清单；成功后用安装的清单调用 `QuarkResources.Launch(manifest, options)`。加载时 `Remote=true` 的 Bundle 来自 persistent 根，`Local` 的 Bundle 仍来自 StreamingAssets 根。

事件与状态：

```csharp
launcher.autoStart = false;
launcher.launchMode = QuarkLauncher.LaunchMode.RemoteUpdate;
launcher.remoteUrl = "https://cdn.example.com/quark/Android";
launcher.OnReady += () => { /* 启动完成 */ };
launcher.OnError += error => Debug.LogError(error);
launcher.OnCheckProgress += (phase, progress) => { };
launcher.OnUpdateProgress += progress => { };
launcher.Launch();
```

`launcher.IsReady` / `IsBusy` / `Error` / `LastUpdateError` / `Updater` 可查看状态。更新失败且开启回退时，会记录 `LastUpdateError` 并回退到 StreamingAssets 启动。

## 资源加载

```csharp
// 单资源（Address / 资源名 / 资源名.后缀 / 资源路径）
var tex = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");
var text = QuarkResources.LoadAsset<TextAsset>("DataA");
QuarkResources.UnloadAsset("ui/icons/logo");
```

### 异步加载句柄

异步加载统一返回 `QuarkOperationHandle<T>`，不再返回 `Coroutine`。可用 `await`、`.Task` 或 `Completed` 事件等待；加载本身由框架调度器推进，不需要把调用放进 Unity 协程。

```csharp
var handle = QuarkResources.LoadAssetAsync<Texture2D>("ui/icons/logo");
var texture = await handle;                  // 失败时返回 null，原因见 handle.Error
if (handle.IsSucceeded)
    Debug.Log(texture.name);
handle.Release();                            // 成功句柄必须释放引用

// 也可以订阅完成事件；若订阅时已完成会立即回调
var textHandle = QuarkResources.LoadAssetAsync<TextAsset>("DataA");
textHandle.Completed += op =>
{
    Debug.Log(op.Result != null ? op.Result.text : op.Error);
    op.Release();
};

// Task<T> 便于 WhenAll 等组合；失败时同样以默认结果完成，错误看句柄
var taskHandle = QuarkResources.LoadAssetAsync<TextAsset>("DataB");
var taskText = await taskHandle.Task;
taskHandle.Release();

// 在 Unity 协程中也可 yield return handle（句柄实现了 CustomYieldInstruction）；
// 但加载 API 本身只返回句柄，不返回 Coroutine。
```

句柄公共成员：

| 成员 | 说明 |
| --- | --- |
| `Status` / `IsDone` / `IsSucceeded` | 当前状态、是否结束（成功或失败）、是否成功 |
| `IsValid` / `IsReleased` | 成功句柄调用 `Release()` 后 `IsValid` 为 false |
| `Progress` / `Error` | 阶段进度（0~1）与失败原因 |
| `Result` | 泛型句柄的结果；仅成功时有效 |
| `Completed` | 泛型句柄完成事件（`Action<QuarkOperationHandle<T>>`） |
| `Task` | 泛型句柄的 `Task<T>` 等待入口 |
| `Release()` / `Dispose()` | 归还句柄持有的引用；`Dispose()` 等价于 `Release()` |

`await handle` 失败时不抛异常，返回默认值；请用 `IsSucceeded` / `Status` 和 `Error` 判断。成功句柄首次 `Release()` 返回 true，重复调用返回 false；失败句柄不持有引用，`Release()` 返回 false。回调或 `await` 续体中的异常会被记录，不改变句柄状态。

各类异步加载 API 均返回同一句柄家族：

| API | 返回 |
| --- | --- |
| `LoadAssetAsync<T>(address, callback = null)` | `QuarkOperationHandle<T>` |
| `LoadAssetAsync(address, Type, callback = null)` | `QuarkOperationHandle<Object>` |
| `LoadPrefabAsync(address, instantiate = false)` / 带回调重载 | `QuarkOperationHandle<GameObject>` |
| `LoadMainAndSubAssetsAsync<T>(address, callback = null)` / 非泛型重载 | `QuarkOperationHandle<T[]>` / `QuarkOperationHandle<Object[]>` |
| `LoadAllAssetAsync(bundleName, callback = null)` | `QuarkOperationHandle<Object[]>` |
| `LoadSceneAsync(sceneName, additive = false)` 及进度/条件重载 | `QuarkOperationHandle<Scene>` |
| `UnloadSceneAsync(sceneName, ...)` / `UnloadAllSceneAsync(...)` | `QuarkOperationHandle<bool>` |

### 场景加载与卸载

```csharp
using UnityEngine.SceneManagement;

var sceneHandle = QuarkResources.LoadSceneAsync("HandleScene", additive: true);
var scene = await sceneHandle;                 // 失败时 scene 无效，原因见 sceneHandle.Error
if (sceneHandle.IsSucceeded)
    SceneManager.SetActiveScene(scene);

var unloadHandle = QuarkResources.UnloadSceneAsync("HandleScene");
await unloadHandle;
unloadHandle.Release();
sceneHandle.Release();                        // 先卸载场景，再释放场景句柄的 Bundle / 对象引用
```

场景句柄在加载成功后持有场景 Bundle 与场景对象的引用；直接释放场景句柄不会卸载已激活的场景，需先调用 `UnloadSceneAsync` 或 `UnloadAllSceneAsync`。场景加载支持 Additive/Single、进度回调与激活条件。

### 批量加载与预加载

同一帧加载或实例化几十上百个对象时，优先把所有 Address 一次性交给批量 API，让 Bundle 请求与资产请求在同一个调度器中共享和去重，而不是逐个创建独立句柄：

```csharp
var addresses = new string[100];
for (int i = 0; i < addresses.Length; i++)
    addresses[i] = "prefabs/enemy";

var load = QuarkResources.LoadAssetsAsync<GameObject>(addresses);
load.Completed += op => { /* op.Result / op.Error */ };
await load;                      // 也可以 yield return load
if (load.IsSucceeded)
{
    for (int i = 0; i < load.Result.Length; i++)
        Instantiate(load.Result[i]);
}
load.Release();                  // 实例不再使用后统一归还这一批引用
```

只预热 Bundle、之后仍用同步 `LoadAsset`：

```csharp
var preload = QuarkResources.PreloadAsync(new[] { "prefabs/enemy", "ui/icons/logo" });
if (await preload)
{
    var prefab = QuarkResources.LoadAsset<GameObject>("prefabs/enemy");
    Instantiate(prefab);
    QuarkResources.UnloadAsset("prefabs/enemy"); // 每个 LoadAsset 对应一次
}
preload.Release();
```

API：

| API | 说明 |
| --- | --- |
| `LoadAssetsAsync<T>(IEnumerable<string> addresses, Action<T[]> callback = null)` / `LoadAssets<T>(addresses)` | 批量加载一组 Address，结果与入参同序；重复地址共享同一份资产、保留重复槽位 |
| `LoadAssetsAsync(addresses, Type type, Action<Object[]> callback = null)` / `LoadAssets(addresses, type)` | 非泛型版本 |
| `PreloadAsync(IEnumerable<string> addresses, Action<bool> callback = null)` / `Preload(addresses)` | 按 Address 预加载所需 Bundle 及全部传递依赖，不加载资产本体 |
| `PreloadAssetBundlesAsync(IEnumerable<string> bundleNames, Action<bool> callback = null)` / `PreloadAssetBundles(bundleNames)` | 按 Bundle 名预加载 |

批量与预加载 API 也返回 `QuarkOperationHandle<T>`（同步版本返回已完成句柄）；句柄能力同上。

- 成功句柄用 `Release()` 归还引用（幂等）；失败句柄无需释放。
- `LoadAssetsAsync` 的 `Release()` 按槽位归还整批（等价于逐结果 `UnloadAsset`）；对同一批结果不要两种方式同时使用。
- 预加载句柄持有 Bundle 租约；等所有相关对象/实例使用完再 `Release()`。
- `LoadAssetsAsync` 内部：一个 Bundle 只发起一次 `LoadFromFileAsync` 并在任务间共享；依赖闭包去重；对唯一资产发起 `LoadAssetAsync`，由单个隐藏调度器推进，不按资产创建协程。
- 预加载或批量异步尚未完成时，对同一 Bundle 调用同步 `LoadAsset` 会返回 null（不阻塞等待）；先等待句柄完成。
- 同步入口走 `LoadFromFile` / `LoadAsset`，同帧完成，速度最快但会阻塞调用线程。
- AssetDatabase 模式下预加载是成功空操作，`LoadAssets*` 同步返回。

批量 API 消除的是框架协程、独立调度和重复加载开销；`Object.Instantiate` 仍在 Unity 主线程执行，几百个大型预制同帧实例化本身仍需自行分帧。

## 加载原理与性能情况

> 标注当前加载链路、已实施的性能优化和可复现的基线。相关实现位于 `Runtime/Loading`、`Runtime/Update`、`Editor/Build` 与 `Common`。

### 加载原理

1. **入口与模式分派**：`QuarkResources.Load*` → `QuarkLoadModeProvider`，按当前 `QuarkLoadMode` 分派到 `QuarkAssetBundleLoader` 或 `QuarkAssetDatabaseLoader`。
2. **单资源**：`QuarkSingleAssetTask<T>` 解析 Address → `QuarkBundleLoadLease` 为根 Bundle 及全部传递依赖占用引用权重 → `TryBeginBundleLoads` 等待或复用共享的 `BundleLoadState` → 发起一次 `AssetBundle.LoadAssetAsync` → 成功后将对象引用和 Bundle 引用交给 `QuarkOperationHandle<T>`。
3. **批量与预加载**：`QuarkAssetBatchTask<T>` 先把 Address 解析为唯一对象；重复 Address 只加载一次资产，但保留结果槽位与独立引用，根 Bundle 权重按使用次数合并。全部 Bundle 就绪后，每个唯一对象只发一次 `AssetBundleRequest`，结果按入参顺序回填。预加载只加载 Bundle，不加载资产。
4. **调度与释放**：单资源、子资源、整包、预加载、场景与卸载任务都由 `QuarkBatchLoadScheduler` 排队，由一个隐藏 Driver 的 `Update` 轮询。成功句柄 `Release()` 同时归还对象引用与 Bundle 权重；权重全部归零才 `AssetBundle.Unload`。
5. **共享与缓存**：同一 Bundle 的在途异步请求由 `pendingBundleLoads` / `BundleLoadState` 合并；依赖闭包由 `bundleClosureCache` 缓存；多个槽位引用同一根 Bundle 时只遍历一次闭包。
6. **其他模式**：场景由 `QuarkSceneLoadTask` / `QuarkSceneUnloadTask` 驱动 `SceneManager`；AssetDatabase 模式同步读取后，用同一组句柄 API 直接完成。

加载 API 不返回 `Coroutine`，调度器也不为每个资产创建协程；`await` / `Completed` 由句柄完成通知驱动。启动阶段的清单下载仍使用内部协程，不属于资源加载接口。

### 性能相关实现

- **资源加载**：单资源走专用轻量任务，不再进入完整批量路径的 Dictionary / List / 映射数组；批量容器按输入数量预分配；`string[]` / `List<string>` 输入一次定长复制；调度器一次压缩移除完成任务；Bundle 释放不再创建临时 List 和缩放权重表；单根 Bundle 租约不再创建 `params` 数组。
- **下载**：`MaxConcurrentDownloads` 控制并发，辅以超时、重试、Range 续传和 `DownloadHandlerFile` 流式落盘；活跃字节由 O(n) 求和改为 O(1) 增量汇总；目标目录在启动时一次去重创建；全局进度事件约 20Hz 限频，任务完成时强制上报最终进度。
- **打包**：产物复制与 MD5 合并为同一次顺序读取（本地热缓存 64 MiB 基线下与先复制后计算基本持平，主要收益是少一次完整读取）；清单通过 `SerializeWithHash` 一次序列化同时得到内容与哈希，目录写入、本地安装与构建报告复用同一个哈希；失效条目清理改为 O(n) 单遍压缩；构建校验阶段已确认存在的条目不再重复 `File.Exists`。
- **校验**：MD5 使用 64KB 顺序缓冲流与线程本地缓冲，直接生成十六进制文本；`VerifyFile` 一次打开完成大小检查与 MD5；多文件目录 MD5 不再读入 `MemoryStream` / `ToArray`；开启 `VerifyLocalBundles` 时，新随包资源不在生成计划阶段重复校验，统一推迟到 `VerifyUnchangedBundles` 执行一次。

### 性能基线

> 测量环境：Unity 2019.4.16 Editor，Windows，batchmode，本机文件已进入系统缓存。CPU / IO 项为 3 次运行平均值；句柄分配与下载进度事件为单独的 Play Mode 用例采样。数据来自临时 smoke 基准脚本，不进入仓库。

| 项目 | 优化前 | 优化后 | 说明 |
| --- | --- | --- | --- |
| 64 MiB 文件 MD5 | 553 ms | 379 ms | 约 1.46×；约 116 → 169 MiB/s |
| `VerifyFile`（大小 + MD5） | 507 ms | 379 ms | 约 1.34×；单次打开 + 64KB 缓冲 |
| 1500 个 Bundle 构建期清单处理 | 144 ms | 52 ms | 清单 JSON 从 3 次序列化降为 1 次 |
| 单资源句柄创建分配 | ≈960 B/次 | ≈448 B/次 | 句柄 + 任务创建，64 次平均 |
| 本地 HTTP 下载进度事件（6 × 512 KiB） | 1025 次 | 11 次 | 全局限频；最终字节数正确，事件数随帧率变化 |

补充验证：6 个包共 3 MiB 的本地 HTTP 下载全部成功，并逐个通过大小 + MD5 校验；11 个构建产物的清单、哈希文件和构建报告一致，全部 Bundle 通过清单哈希校验。

**性能边界**：以上是单项 CPU / IO 基线，不代表 CDN 网络吞吐；下载吞吐取决于带宽、并发数和磁盘，可用 `MaxConcurrentDownloads` 调整。整次构建仍主要耗时在 Unity `BuildPipeline.BuildAssetBundles`，上表只衡量构建器自身开销。AssetBundle 解压与 `Object.Instantiate` 仍在 Unity 主线程执行，不能将单项收益外推为同等比例的整体加载或构建加速。

## 资源更新与版本验证

`QuarkUpdateManager`（`Runtime/Update/QuarkUpdateManager.cs`）可直接用于启动流程：

```csharp
using Quark;

var settings = QuarkUpdateSettings.CreateDefault();
settings.RemoteUrl = "https://cdn.example.com/quark/Android";
settings.PersistentRoot = persistentRoot;
settings.StreamingBundleRoot = streamingRoot;
settings.AesKey = aesKey;
settings.RetryCount = 3;
settings.MaxConcurrentDownloads = 3;
settings.VerifyLocalBundles = true;
settings.DeleteObsoleteBundles = true;

var updater = new QuarkUpdateManager(settings);
updater.OnCheckProgress += (phase, p) => { };
updater.OnCheckCompleted += plan =>
{
    if (plan == null) return;                  // 失败原因在 OnError
    updater.StartUpdate();                     // 没有下载项也应调用：会安装/保存本地清单
};
updater.OnUpdateProgress += p => { };
updater.OnUpdateCompleted += result =>
{
    if (result.Success)
        QuarkResources.Launch(result.Manifest, new QuarkLaunchOptions
        {
            StreamingRoot = streamingRoot,
            PersistentRoot = persistentRoot,
            AesKey = aesKey
        });
};
updater.OnError += error => Debug.LogError(error);
updater.CheckForUpdates();
```

验证细节：

- 远端清单：下载 `QuarkManifest.hash` 与 `QuarkManifest.json`，核对清单内容哈希后再解析。
- 本地清单：缺省/损坏时按首次安装处理，不阻塞远端检查。
- 包体：按「清单中的大小 + MD5」校验；本地未变更包体会经 `VerifyLocalBundles` 做内容校验，损坏会被标记重新获取。
- 更新计划：`QuarkUpdatePlan` 给出 Added / Changed / Unchanged / Corrupted / Removed 列表及下载体积。
- 安装：成功后写本地清单与 hash；`DeleteObsoleteBundles` 清理不再存在的旧包体。
- 随包 Local 的包体不会下载，校验时从 `StreamingBundleRoot` 读取；远端 Remote 的包体下载到 `PersistentRoot`。

版本工具窗口：`Window/QuarkAsset/Version Tools`，提供两个清单的 Compare、Merge、Parse。

## 构建与 CI

构建使用 `QuarkAssetBuilder.Build(settings)`。产物由分组 ContentSource 决定：

- Local → `StreamingAssets/<StreamingAssetsRelativePath>`（以及中间目录）
- Remote → `RemoteBuildPath` 对应目录（默认 `ServerData/<BuildTarget>`）

清单会输出到本地与远端目录，包含 `QuarkManifest.json` 与 `QuarkManifest.hash`。包体为显式 `AssetBundleBuild`，Address 写入 `addressableNames`，运行期按 Address 加载。包体命名支持 `GroupName` / `AppendHash` / `OnlyHash`。

命令行入口：

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <project> `
  -executeMethod Quark.Editor.QuarkAssetCI.Build `
  -logFile build.log `
  -quarkTarget Android -quarkVersion 1.0.5 `
  -quarkReportPath BuildReports/QuarkBuildReport.json
```

常用参数：`-quarkSettings`、`-quarkTarget`、`-quarkVersion`、`-quarkInternalVersion`、`-quarkRemoteUrl`、`-quarkRemoteBuildPath`、`-quarkStreamingRelative`、`-quarkCompression`、`-quarkClean`、`-quarkReportPath`。命令行覆盖不写回配置资产。

退出码约定：0 成功；1 配置/参数错误；2 缺目标平台模块；3 构建失败；4 未捕获异常。日志成功标记为 `QUARK_BUILD_SUCCESS`。仓库内提供 `Tools/QuarkAssetBuild.ps1`、`Tools/quark-build.sh`、`Tools/Jenkinsfile`。

## 迁移说明

- 原 `Runtime/V1`、`Runtime/V2`、`Editor/V1`、`Editor/V2` 已合并：加载统一在 `Runtime/Loading`，更新统一在 `Runtime/Update`，编辑器统一在 `Editor`。
- 公共类型去掉了 `V2` 后缀，例如 `QuarkV2UpdateManager` → `QuarkUpdateManager`、`QuarkV2UpdateSettings` → `QuarkUpdateSettings`、`QuarkAssetSettingsV2` → `QuarkAssetSettings`、`QuarkAssetBuilderV2` → `QuarkAssetBuilder`、`QuarkAssetCI` 的命名空间为 `Quark.Editor.QuarkAssetCI`。
- 移除了被统一实现取代的旧系统：V1 GlobalConfig / BuildConfig 及相应窗口、旧 V1 updater / downloader / manifest verifier、旧构建预设窗口。旧 V1 的文件夹扫描条目需要重新用分组（QuarkAssetGroup）组织。
- 旧的同步资源加载 API（`QuarkResources.LoadAsset*` / `UnloadAsset` 等）保留；异步加载统一返回 `QuarkOperationHandle<T>`，回调重载仍在，但不再返回 `Coroutine`，已完成句柄的回调会立即触发。
- 启动接口统一为 `QuarkResources.LaunchAsync`（本地 / 更新后启动）、`QuarkResources.Launch(manifest)`（已加载清单）与 `QuarkResources.LaunchEditorAsync(dataset)`（仅编辑器）。旧启动重载（`LaunchAssetBundleMode` 各版本、`LaunchAssetBundleModeFromPath`、`LaunchAssetDatabaseMode`、`SetAssetBundleModeManifest` / `SetAssetDatabaseModeDataset`）和合并清单 / 差异清单的运行时启动已删除；`QuarkResources.QuarkManifestRequester` 也已删除。
- 配置只保留 `Assets/QuarkAssetData/QuarkAssetSettings.asset` 与 `Groups/*.asset`；旧的 V1 配置资产和构建 Profile 不再读取。

## 已知限制

- 标签目前用于分包，运行期尚无按标签批量加载 API。
- 远端清单更新暂无 Addressables 的 Content Update 基线流程（当前按哈希差异下载）。
- 场景加载与卸载已返回句柄并接入统一调度器，但暂未提供一次提交多个场景的批量场景 API。
- 卸载与重置：不要在异步加载任务进行中调用 `UnloadAllAssetBundle` / `ResetLoader`。
- 异步句柄不实现取消；`QuarkOperationHandle.Progress` 是阶段/场景粗粒度进度，不是字节级进度。

更详细的设计与实现说明见 [Docs/QuarkAsset.md](Docs/QuarkAsset.md)。
