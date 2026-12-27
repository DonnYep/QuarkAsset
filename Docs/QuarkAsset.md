# QuarkAsset 设计与实现

> 统一版本（2.1）：V1 的运行时加载能力与 V2 的分组构建 / 清单 / 热更新已合并为一份实现。
> 目标：轻量、无外部依赖、可放进 Unity 工程直接使用。运行环境 Unity 2019.4+（C# 7.3）。

## 1. 模块布局

```text
Assets/QuarkAsset/
├─ Runtime/
│  ├─ Loading/    QuarkResources、QuarkLauncher、QuarkOperationHandle、加载器、Dataset、批量调度
│  └─ Update/     QuarkUpdateManager、QuarkUpdatePlan、QuarkManifestIO、QuarkDownloader、QuarkLocalStorage
├─ Editor/
│  ├─ Data/       QuarkAssetSettings（唯一配置）、QuarkAssetGroup、QuarkAssetEntry
│  ├─ Build/      QuarkAssetBuilder、QuarkAssetBuildResult
│  ├─ UI/         QuarkAssetWindow 及其四个页签
│  ├─ PlayMode/   QuarkAssetPlayMode（编辑器调试入口）
│  ├─ Version/    清单 Compare / Merge / Parse 工具
│  └─ CI/         QuarkAssetCI
├─ Common/        清单模型（QuarkManifest / QuarkBundle / QuarkObject）、工具、LitJson、异步基础
└─ Examples/      统一启动示例
```

旧的 `Runtime/V1`、`Runtime/V2`、`Editor/V1`、`Editor/V2` 目录已删除；公共类型和命名空间中去掉了 `V2` 后缀，统一位于 `Quark` / `Quark.Editor`。

## 2. 配置与清单

- 配置唯一来源：`Assets/QuarkAssetData/QuarkAssetSettings.asset`，保存版本、平台、压缩、输出路径、远端地址、下载参数等；需要提交版本库。
- 分组：`Assets/QuarkAssetData/Groups/<GroupName>.asset`。`QuarkAssetGroup.BundleMode` 决定打包方式，`ContentSource` 决定 Local（随包 StreamingAssets）或 Remote，`BundleNaming` 决定包名（GroupName / AppendHash / OnlyHash）。
- 条目 `QuarkAssetEntry` 以资源 GUID 为身份，Address 可变且全清单唯一。

清单仍是 `QuarkManifest`：

- `BuildVersion` / `InternalBuildVersion` / `BuildHash` / `SchemaVersion` / `BuildTarget`
- `BundleInfoDict`：每个 `QuarkBundleAsset` 包含 Hash、BundleSize、Remote、GroupName、`QuarkAssetBundle`
- `QuarkBundle`：BundleName、BundleKey、依赖的 `QuarkBundleDependentInfo`、`ObjectList`
- `QuarkObject`：ObjectName、ObjectExtension、ObjectPath、ObjectType、BundleName、Address

清单文件：`QuarkManifest.json`（AES 可选）与 `QuarkManifest.hash`（清单明文的 MD5）。`QuarkManifestIO` 统一负责序列化、解析、哈希、校验和本地原子写入。

## 3. 构建

`QuarkAssetBuilder.Build(settings)`：

1. 校验配置与分组（Address 唯一、无跨组资源、AES 密钥长度等）。
2. 把分组展开为 `QuarkAssetBundleUnit`，计算 AssetBundleBuild 集合：`assetNames` 为资源路径，`addressableNames` 为 Address。
3. 一次 `BuildPipeline.BuildAssetBundles`（压缩对整次构建生效），随后读取 `AssetBundleManifest` 获取依赖闭包、文件大小与 MD5。
4. 按 ContentSource 把 Local 产物写入 StreamingAssets 输出目录、Remote 产物写入 Remote 输出目录；清理不再需要的旧包体。
5. 生成 `QuarkManifest.json` / `QuarkManifest.hash` 到本地和远端清单目录。

包名规则：`GroupName` 使用 `<前缀>.bundle`；`AppendHash` 追加 12 位内容哈希；`OnlyHash` 使用哈希名。场景与普通资源分到不同包，标签分包时按 `PackTogetherByLabel` 聚合。

构建结果 `QuarkAssetBuildResult` 包含清单、包体信息、耗时、错误与警告。命令行入口是 `Quark.Editor.QuarkAssetCI.Build`（`QuarkAssetCI` 也提供菜单与 CI 参数解析），退出码约定见 README。

## 4. 运行时加载

### 4.1 启动入口和根路径

`QuarkResources` 是统一入口，内部由 `QuarkLoadModeProvider` 按当前模式分派到：

- `QuarkAssetBundleLoader`（AssetBundle）
- `QuarkAssetDatabaseLoader`（Editor 调试）

启动接口（旧 `LaunchAssetBundleMode*` / `LaunchAssetBundleModeFromPath` / `LaunchAssetDatabaseMode` 及 `Set*` 重载已删除）：

- `QuarkResources.LaunchAsync(string remoteUrl = null, string aesKey = null, ulong encryptionOffset = 0, bool fallbackToStreaming = true, Action onSuccess = null, Action<string> onFailure = null)`：最常用入口。返回 `QuarkOperationHandle<bool>`，支持 `yield return` / `await` / `.Task` / `Completed`。
  - `remoteUrl` 为空：本地启动。默认先读 `persistentDataPath/QuarkAsset/QuarkManifest.json`；不存在或不可用时用 `streamingAssetsPath/QuarkAsset/QuarkManifest.json`。
  - `remoteUrl` 非空：先用 `QuarkUpdateManager` 检查、下载并安装清单，再启动已安装版本；失败时默认回退到随包清单（日志记录警告，句柄仍为成功）。只使用更新器默认下载参数。
  - 重复启动先清空两种 Loader 的 Bundle / 寻址信息；同一时间只允许一次异步启动。
- `QuarkResources.LaunchAsync(QuarkLaunchOptions options, Action onSuccess = null, Action<string> onFailure = null)`：完整参数入口。`Source` 可选 `Auto` / `StreamingAssets` / `PersistentDataPath`；可覆盖 `StreamingRoot` / `PersistentRoot`、AES 密钥、加密偏移、`RemoteUrl` 与 `FallbackToStreaming`。所有字段有默认值，默认根目录与构建工具输出一致（`QuarkAsset`）。
- `QuarkResources.Launch(QuarkManifest manifest, QuarkLaunchOptions options = null)`：清单已经加载好时同步启动。只使用根目录、密钥与偏移；`RemoteUrl` 必须为空，`Source` 不生效。Local（`Remote=false`）包体从随包根读取，Remote（`Remote=true`）包体从已安装根读取。
- `QuarkResources.LaunchEditorAsync(QuarkDataset dataset, ...)`：`#if UNITY_EDITOR`；不打包，直接用 Play Mode 页签生成的 Dataset 加载工程资源。初始化同步完成，句柄立即完成。启动后 `QuarkDataProxy.QuarkAssetDataset` 会被设置，`GetBuildVersion()` 可正确返回 `AssetDataset`。

`QuarkDataProxy` 保存 PersistentPath、StreamingPath、AES 密钥与偏移。启动时始终同时设置两个根，并按清单的 `Remote` 标记分流；`DiffPersistentPath` 与合并清单运行时启动已随旧接口一起删除（编辑器版本工具与 `QuarkUtility.Manifest` 的合并 / 比较工具保留）。AES 密钥设置为空时现在会真正清空密钥字节与 `DefaultManifestAesKey`，不会沿用上次启动的密钥。

### 4.2 寻址与 loadName

`GetQuarkObject` 先查 `objectWarpperDict`（Address 与 ObjectPath 都是键），再走旧的资源名 / 名称+扩展名匹配（`objectLnkDict`）。因此 Address、资源名、名称.后缀、资源路径四种写法都可用。

v2 构建把 Address 写入 `addressableNames`，所以包内资产名就是 Address。`GetAssetLoadName` 的优先顺序：`Address` → `ObjectPath` → `ObjectName`，以兼容没有 Address 的旧清单。

### 4.3 引用计数与依赖

`QuarkBundleWarpper.ReferenceCount` 维护引用数；对象计数在 `QuarkObjectWapper.ReferenceCount`。

- `GetBundleClosure(root)`：按清单 `DependentBundleKeyList` 做 DFS（visited 防环），缓存含 root 的传递闭包，兼容 BundleKey / BundleName 两种字段。
- `AddBundleLeaseWeights(dict, root, count)`：给闭包每个 Bundle 累积 `count` 权重；同一根 Bundle 的多个引用合并权重。
- **先占租约再加载**：任务开始前增加权重，失败按同一权重归还；所有等待中的任务不会被其它释放流程卸载。权重全部归零才 `AssetBundle.Unload(unloadAllLoadedObjects)`。
- 单资源 `LoadAsset` 每次调用占用一份根租约（含依赖），`UnloadAsset` 减一份；批量 `LoadAssetsAsync` 按结果槽位占用（重复 Address 也按槽位计），`Release()` 一次性归还整批；预加载按去重后的根 Bundle 各一份租约。
- `QuarkBundleWarpper.ReferenceCount` 的查询 API 仍是 `QuarkResources.GetBundleInfo`；对象查询是 `GetObjectInfo`。

### 4.4 异步加载句柄与批量调度（`QuarkOperationHandle`）

资源异步加载入口统一返回 `QuarkOperationHandle<T>`（基类 `QuarkOperationHandle`），不返回 `Coroutine`；资源与场景加载任务也不使用 Unity 协程 / `IEnumerator`。设计参考 Addressables 与 YooAsset：

| 参考实现 | QuarkAsset 对应 |
| --- | --- |
| Addressables `AsyncOperationHandle<T>` | `QuarkOperationHandle<T>`（`await` / `Task` / `Completed` / `Result` / `Release`） |
| YooAsset `HandleBase` / `AssetHandle` / `SceneHandle` | 非泛型基类 + 泛型句柄；统一状态、进度、错误、释放与场景结果 |
| Addressables `ResourceManager` 共享在途操作 | `pendingBundleLoads`：每个 Bundle 一个 `BundleLoadState`，共享同一个 `AssetBundleCreateRequest` |
| 依赖图去重 | `GetBundleClosure` + `leaseWeights` |
| `AssetBundleProvider` / `BundledAssetProvider` | `QuarkBundlePreloadTask` / `QuarkAssetBatchTask<TResult>`，以及单资源、子资源、整包、场景任务 |
| Addressables `GroupOperation` | 一个批量任务处理整份 Address 列表，只完成一次，结果与入参同序 |
| Addressables / YooAsset 的 Release | `QuarkOperationHandle<T>.Release()`；成功句柄归还引用，`Dispose()` 等价 |
| 全局驱动 | `QuarkBatchLoadScheduler` + 隐藏的 `QuarkBatchLoadDriver`，共用一个 Update |

句柄接口：

- 基类：`Status`、`IsDone`、`IsSucceeded`、`IsValid`、`IsReleased`、`Progress`、`Error`、`Release()`、`Dispose()`。
- 泛型句柄：`Result`、`Completed`、`Task`、`GetAwaiter()`（`await`）、`GetResult()`。
- `await handle` 与 `await handle.Task` 在失败时返回默认值、不抛异常；调用方用 `Status` / `IsSucceeded` 和 `Error` 判断成败。`Completed` 在句柄已完成时订阅会立即回调。
- 成功句柄持有资源 / Bundle 引用，首次 `Release()` 返回 true，重复调用返回 false；失败句柄不占引用，`Release()` 返回 false。
- 回调或 `await` 续体抛出的异常会被记录，不改变句柄状态。

异步 API：

- `LoadAssetAsync<T>(address, callback?)` / `LoadAssetAsync(address, Type, callback?)`
- `LoadPrefabAsync(address, instantiate = false)` 及回调重载
- `LoadMainAndSubAssetsAsync<T>(address, callback?)` / 非泛型重载
- `LoadAllAssetAsync(bundleName, callback?)`
- `LoadSceneAsync(sceneName, ...)`：支持 Additive/Single、进度回调与激活条件
- `UnloadSceneAsync(sceneName, ...)` / `UnloadAllSceneAsync(...)`
- `LoadAssetsAsync<T>(addresses, callback?)` / `LoadAssets<T>(addresses)`
- `LoadAssetsAsync(addresses, Type, callback?)` / `LoadAssets(addresses, Type)`
- `PreloadAsync(addresses, callback?)` / `Preload(addresses)`：按 Address 预加载所需根 Bundle 及传递依赖
- `PreloadAssetBundlesAsync(bundleNames, callback?)` / `PreloadAssetBundles(bundleNames)`

批量 / 预加载状态机：

1. 解析全部 Address；任一缺失立即失败，不占租约。按 ObjectPath 建唯一对象索引并记录槽位到唯一对象的映射。
2. 按槽位占租约；启动所有缺失 Bundle（共享异步请求）的加载。
3. 全部 Bundle 就绪后，对唯一对象各发起一次 `AssetBundle.LoadAssetAsync(loadName, assetType)`。
4. 全部请求完成后（失败也等全部请求结束）给每个槽位增加对象引用，返回与入参同序的 `T[]`；失败则归还全部租约，不遗留引用。
5. 同步版本走 `LoadFromFile` / `LoadAsset`，同帧返回已完成句柄；AssetDatabase 模式走同步的 `QuarkAssetDatabaseLoader`。

单资源走专用的 `QuarkSingleAssetTask<T>`（不经过批量任务的字典 / 列表 / 映射数组）；子资源、整包和场景加载同样由调度器轮询：先以 `QuarkBundleLoadLease` 占用单根 Bundle（含传递依赖）的租约，再等待共享的 Bundle 异步请求，最后发起 `AssetBundleRequest` 或 `SceneManager.LoadSceneAsync` 并轮询完成。场景句柄成功后额外持有场景对象引用并登记到 `loadedSceneDict`；需要先调用 `UnloadSceneAsync` / `UnloadAllSceneAsync` 卸载场景，再 `sceneHandle.Release()`。AssetDatabase 模式同步读取后直接把同一个句柄置为完成。

`QuarkOperationHandle<T>` 同时实现 `CustomYieldInstruction` 与 `INotifyCompletion`，因此也支持在 Unity 协程中 `yield return handle`；这只是句柄的兼容等待能力，加载 API 不返回协程。`Progress` 为阶段或场景进度。

**Bundle 加载共享**：`TryBeginBundleLoads` 为缺失 Bundle 调用 `AcquireBundleLoadState`；同一 Bundle 已有在途请求时直接加入。`PollBundleLoadState` 在 `request.isDone` 后把结果写回 `QuarkBundleWarpper.AssetBundle`，失败保留 `Error`。Unity 2019.4 没有同步等待 API：若异步请求还在途，旧同步 `LoadAsset` 对同一 Bundle 会返回 null 并回滚本次租约，等异步句柄完成后再同步加载即可；不会重复触发 `LoadFromFile`。

**兼容性**：同步 `LoadAsset` / `LoadPrefab` / `LoadMainAndSubAssets` / `LoadAllAssets` / `UnloadAsset` 保留。异步加载 API 保留回调与场景进度 / 条件重载，但返回值由 `Coroutine` 改为句柄；不再保证“至少让出一帧”，已完成句柄（尤其是 AssetDatabase 模式）会在调用内同步完成并立即触发回调。旧 `QuarkLoadAwaiter` 已删除，统一使用句柄的 `await`。启动阶段的清单读取由 `QuarkResources.Launch.cs` 内部协程完成（随包清单用 `UnityWebRequest`，已安装清单同步读取），不属于资源加载接口；原 `QuarkManifestRequester` 已删除。

### 4.5 加载性能优化与实测基线

- **资源加载**：单资源专用 `QuarkSingleAssetTask<T>`；批量容器按输入数量预分配；`string[]` / `List<string>` 一次定长复制；调度器单遍压缩已完成任务；Bundle 释放不再分配临时 List 与缩放权重表；单根租约不再创建 `params` 数组；内存中重复寻址的 `Dictionary` 查询被移除。
- **下载**：活跃字节使用 O(1) 增量汇总；目标目录启动时去重创建；全局进度事件约 20Hz 限频并在任务完成时强制上报；并发上限、超时重试、Range 续传与流式落盘保持不变。
- **打包**：产物复制与 MD5 合并为一次顺序读取（本地热缓存基准下与两段式基本持平，收益主要是少一次完整读取）；清单一次序列化同时产出内容与哈希，目录写入 / 本地安装 / 构建报告复用该哈希；失效条目清理为 O(n) 单遍压缩；已校验的条目不再重复 `File.Exists`。
- **校验**：MD5 文件流改为 64KB 顺序缓冲 + 线程本地缓冲 + 十六进制直出；`VerifyFile` 单次打开完成大小与 MD5；目录 MD5 不再把全部文件拼入 `MemoryStream`；开启 `VerifyLocalBundles` 时新随包资源延迟到 `VerifyUnchangedBundles` 一次校验，避免双算。

Unity 2019.4.16 Editor、Windows、batchmode、系统缓存已热；CPU / IO 为 3 次运行平均：

| 项目 | 优化前 | 优化后 | 说明 |
| --- | --- | --- | --- |
| 64 MiB 文件 MD5 | 553 ms | 379 ms | 约 1.46×，约 116 → 169 MiB/s |
| `VerifyFile`（大小 + MD5） | 507 ms | 379 ms | 约 1.34× |
| 1500 个 Bundle 构建期清单处理 | 144 ms | 52 ms | 清单 JSON 序列化 3 次 → 1 次 |
| 单资源句柄创建分配 | ≈960 B/次 | ≈448 B/次 | 64 次创建的近似平均 |
| 本地 HTTP 下载进度事件（6 × 512 KiB） | 1025 次 | 11 次 | 限频后；最终字节正确，事件数随帧率变化 |

这些是单项 CPU / IO 基线，不等于 CDN 吞吐或整次构建耗时；整包构建仍主要受 Unity `BuildPipeline`、AssetBundle 解压与主线程 `Instantiate` 制约。完整说明见 README 的“加载原理与性能情况”。

## 5. 统一启动器 `QuarkLauncher`

`Runtime/Loading/QuarkLauncher.cs`。一个可选的 `MonoBehaviour` 适配层，内部复用 `QuarkResources` 启动入口：

- `StreamingAssets`：`LaunchAsync(options{Source=StreamingAssets})`
- `PersistentDataPath`：`LaunchAsync(options{Source=PersistentDataPath})`，只读 persistent 清单，Local 包仍从 streaming 根读取
- `RemoteUpdate`：创建 `QuarkUpdateManager`，检查 →（必要时）更新 → 安装本地清单 → `Launch(manifest, options)`；可配置完整下载参数
- `AssetDatabase`：Editor 下 `LaunchEditorAsync(dataset)`

失败处理：更新检查/下载失败时，`fallbackToStreamingOnUpdateFailure` 为 true 则记录 `LastUpdateError` 并用 streaming 清单启动；否则进入 `OnError` 最终失败。`OnReady` 在加载清单成功时触发；`IsReady` / `IsBusy` / `Error` 可用于状态判断。

注意：即使更新计划 `HasDownload=false`，`StartUpdate()` 也必须调用。`StartUpdate()` 会走 `Install(0, 0)` 保存本地清单并执行过期清理；否则首次安装且全部为 Local 资源时，persistent 目录可能没有可供下次启动的清单。

## 6. 下载、更新与版本验证

`QuarkUpdateManager` 负责：

1. 读取本地清单；本地缺失或损坏时按首次安装处理。
2. 下载 `QuarkManifest.hash` 和 `QuarkManifest.json`，核对清单哈希并解析。
3. `QuarkUpdatePlanBuilder.Build(remote, local, settings, remoteHash, localHash, deferLocalVerification = false)` 产生 `QuarkUpdatePlan`：每个 Bundle 的状态为 Added / Changed / Unchanged / Corrupted / Removed；若 `VerifyLocalBundles` 开启，再对 Unchanged 的本地包做 MD5 + 大小校验，损坏会升级为 Corrupted。管理器在开启本地校验时传 `deferLocalVerification=true`，把新随包资源留给 `VerifyUnchangedBundles` 统一校验，避免生成计划阶段重复计算 MD5。
4. `StartUpdate()`：缺失随包（Local）资源直接报错；Remote 待下载项交给 `QuarkDownloader`（并发、重试、断点临时文件、校验后原子替换）。下载完成或没有下载项时 `Install`：按需删除 Removed 包体，原子写入本地清单与 hash，更新状态。
5. 事件：`OnCheckProgress`、`OnCheckCompleted`、`OnUpdateProgress`、`OnUpdateCompleted`、`OnError`；可用 `Cancel()` 取消。

`QuarkUpdateSettings` 的重要字段：`RemoteUrl`、`PersistentRoot`、`StreamingBundleRoot`、`AesKey`、`RetryCount`、`TimeoutSeconds`、`MaxConcurrentDownloads`、`VerifyLocalBundles`、`DeleteObsoleteBundles`、`DeleteBrokenFiles`、`RetryIntervalSeconds`。

`QuarkLocalStorage.TryGetExistingPath` 先查 persistent 再查 streaming；`VerifyFile` 同时比对大小与 MD5，解决了只信 HTTP Content-Length 的问题。`QuarkManifestIO` 负责清单 AES、哈希、`TryLoadLocal` / `SaveLocal` 及原子写入。

清单 Compare / Merge / Parse 工具位于 `Editor/Version`，菜单 `Window/QuarkAsset/Version Tools`；它复用 `QuarkUtility.Manifest` 的公共比较与合并实现。

## 7. 编辑器与 Play Mode

`QuarkAssetWindow` 四个页签：Asset Groups、Build、Play Mode、Remote & Update。菜单统一在 `Window/QuarkAsset/...` 下。

Play Mode：`QuarkAssetPlayMode` 用 `EditorPrefs` 记录模式与远端覆盖地址；进入播放时自动在场景创建 `QuarkPlayModeHost`（可关闭 Auto Bootstrap，或手动挂到场景）。Host 在 Editor 下编译（`#if UNITY_EDITOR`），支持：

- AssetDatabase：使用从分组生成的 `QuarkDataset`
- LocalBundles：加载 StreamingAssets 子目录的清单
- RemoteUpdate：`QuarkUpdateManager` 更新后，用安装后的本地清单 + `streamingRelativePath` 的混合根启动

## 8. 迁移说明

- 删除 V1 旧系统：GlobalConfig / BuildConfig / 旧构建 Profile / 旧 AssetBundleTab 等编辑器窗口；旧 V1 updater / downloader / manifest verifier / task / event args / OperationSystem 旧操作类型。
- 删除 V2 后缀：类型与文件统一改名，例如 `QuarkV2UpdateManager` → `QuarkUpdateManager`、`QuarkV2UpdateSettings` → `QuarkUpdateSettings`、`QuarkAssetSettingsV2` → `QuarkAssetSettings`、`QuarkAssetWindowV2` → `QuarkAssetWindow`；命名空间 `Quark.V2` → `Quark`，`Quark.Editor.V2` → `Quark.Editor`。
- 保留并清理：`QuarkResources` 的加载 API、`QuarkOperationHandle` 句柄与批量 API、Dataset、状态查询、清单 Compare / Merge 公共工具。
- 启动接口统一为 `LaunchAsync` / `Launch(manifest)` / `LaunchEditorAsync`（仅编辑器）；删除 `LaunchAssetBundleMode*`、`LaunchAssetBundleModeFromPath`、`LaunchAssetDatabaseMode`、`SetAssetBundleModeManifest`、`SetAssetDatabaseModeDataset`、`QuarkManifestRequester` 以及 Loader 的合并清单启动分支（`DiffPersistentPath` 一并移除）。`QuarkResources.QuarkLoadMode` 改为只读，由启动入口维护。
- 旧 V1 配置资产（GlobalConfig / BuildProfile）不再读取；旧文件夹扫描的条目需要迁移为 `QuarkAssetGroup` 中的显式条目。V2 的 Settings 资产与 Groups 资产因为脚本 GUID 保留，可继续加载。
- 旧 V2 API 名称不再保留别名；升级时按类型表替换。

## 9. 冒烟验证记录（本机临时工程，Unity 2019.4.16）

- 所有程序集（Common / Runtime / Common.Editor / Editor）编译通过（0 errors）。
- 本轮句柄化后重新构建 fixture：64 个同包文本 + 8 个分包文本 + 1 个预制体 + 1 个场景，构建成功并生成 11 个 Bundle、1 个场景条目。
- AssetBundle Play Mode（句柄）：46 项断言通过——`LoadAssetAsync` 返回泛型句柄；`await`、`.Task`、回调与非泛型重载；预制体加载 / 实例化；主资源 + 子资源；整包；批量与预加载；失败及错误类型回滚；场景 Additive 加载、卸载与句柄释放；引用计数归零。
- AssetDatabase 模式（句柄）：16 项断言通过——同步完成句柄、`Release()` 幂等、对象引用归零、子资源 / 整包 / 批量与失败句柄。
- 哈希 / 清单 / 构建产物：26 项断言通过——已知 MD5 向量、文件与目录流式哈希、复制同时哈希、清单加密 / 明文序列化、`SaveLocal` / `TryLoadLocal`、更新计划延迟校验语义、构建清单与报告哈希一致，11 个 Bundle 全部通过清单大小 + MD5 校验。
- 下载器 Play Mode：6 个包共 3 MiB 通过本地 HTTP 下载，并发 3、进度单调且最终字节数一致，所有落盘文件通过大小 + MD5 校验；进度事件经全局限频后为 11 次（优化前同一用例 1025 次）。
- 性能基线（Unity 2019.4.16 Editor，3 次平均，热缓存）：64 MiB MD5 553 → 379 ms；`VerifyFile` 507 → 379 ms；1500 Bundle 构建期清单处理 144 → 52 ms；单资源句柄创建分配约 960 → 448 B/次。
- 合并阶段此前验证过统一启动器、RemoteUpdate 更新安装与回退等完整路径；本轮未重跑这些启动器 / 更新端到端场景，但单独验证了下载器与更新计划相关语义。
- 启动接口重构后（Unity 2019.4.16 Editor Play Mode）：新启动测试全部通过——随包本地启动、并发启动保护与回调、已加载清单同步启动、非法 AES 密钥、加密清单与随后的空密钥重启、缺失的已安装清单报错、远端更新后从双根加载（Remote 包只存在于已安装根）、`Source=Auto` 优先已安装清单、更新失败回退随包与关闭回退报错；更新后的 AssetDatabase 测试与原有 PlayMode 加载回归测试继续通过；四个程序集及不带 `UNITY_EDITOR` 的 Runtime 编译均为 0 error。

测试脚本不进入仓库（位于本机 `E:\AIAgentWork\DeepSeek\ops\_dshcache\20-projects\quarkasset\smoke\Assets\Smoke\Editor\`）。

## 10. 已知限制与后续方向

- 标签目前仅用于构建分包，运行期尚无按标签加载的 API。
- 没有内容更新（Content Update）基线流程；当前以「远端清单 vs 本地清单」的哈希差集做增量下载。
- 场景加载与卸载已返回句柄并接入统一调度器，但暂未提供一次提交多个场景的批量场景 API。
- 异步句柄不支持取消；`QuarkOperationHandle.Progress` 为阶段 / 场景粗粒度进度，不是字节级进度。
- 不要在异步加载任务进行中调用 `UnloadAllAssetBundle` / `ResetLoader`。
- 实例化开销仍在 Unity 主线程；大量预制需自行分帧。
