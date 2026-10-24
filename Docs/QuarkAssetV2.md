# QuarkAsset v2 设计与使用说明

> 适用版本：QuarkAsset v2（Unity 2019.4，C# 7.3）
> 面向使用者的操作手册见 [README.md](../README.md)；v1 说明见 [README_V1.md](../README_V1.md)。本文偏设计与实现细节。
> 目标：把 v1 的「按文件夹 + 后缀名扫描」改成「手动分组 + 显式条目」，并重新实现与 Unity Addressables / YooAsset 同思路的热更新校验与下载链路。

---

## 1. 代码结构

```
Assets/QuarkAsset/
├─ Common/                         ← v2 新增：base 模块（v1/v2 共用）
│  ├─ Runtime/  (QuarkCommon)
│  │  ├─ QuarkUtility*.cs          ← 字符串/IO/MD5/AES/JSON/协程等纯工具
│  │  ├─ Constants/QuarkConstant.cs
│  │  ├─ Manifest/                 ← 清单数据模型（QuarkManifest/QuarkBundle/QuarkObject...）
│  │  │  ├─ Comparer/ FIM/ Merge/  ← 清单比较、文件完整性、合并
│  │  ├─ OperationSystem/          ← 异步操作系统（v1/v2 都可用）
│  │  ├─ Download/QuarkDownloadNode.cs
│  │  └─ LitJson/                  ← 内置 JSON 库
│  └─ Editor/   (QuarkCommon.Editor)
│     ├─ QuarkEditorUtility.cs     ← 图标/JSON 缓存/多列头/资源大小等编辑器工具
│     ├─ QuarkEditorConstant.cs
│     └─ Coroutines/               ← EditorCoroutine
├─ Runtime/
│  ├─ V1/                          ← 旧运行时（loader/dataset/manifest 校验/下载），保留可用
│  └─ V2/                          ← v2 热更新（清单 IO、校验、下载、更新管理器）
├─ Editor/
│  ├─ V1/                          ← 旧编辑器（QuarkAsset 窗口、Version 窗口、构建配置）
│  └─ V2/                          ← v2 编辑器（分组数据、构建器、窗口 UI）
└─ Examples/HotUpdateExample.cs    ← v2 热更新示例
```

程序集依赖：

```
QuarkCommon  ←  QuarkRuntime  ←  QuarkEditor
     ↑               ↑              ↑
     └──── QuarkCommon.Editor ──────┘
```

`Common` 只依赖 UnityEngine；`QuarkRuntime` 依赖 `QuarkCommon`；`QuarkEditor` 依赖三者。

---

## 2. 与 v1 的差异（设计层面）

| 维度 | v1 | v2 |
| --- | --- | --- |
| 左侧分组 | 拖文件夹进来，**按后缀名扫描**目录内资源 | 手动创建 `AssetGroup`，**不再看后缀** |
| 右侧对象 | 只读预览该文件夹里的资源 | **拖入赋值**，可重命名/多选/删除 |
| 条目身份 | 路径 + 后缀 | `GUID` 是身份，`Address` 是可变寻址键 |
| 打包入口 | 依赖 `AssetImporter.assetBundleName` + 全量 BuildAssetBundles | 显式 `AssetBundleBuild[]`，不改工程里任何 importer 状态 |
| 包体哈希 | 源资源内容 MD5（不是产物哈希） | **构建后文件 MD5**（可直接校验下载结果） |
| 清单版本 | 随机 GUID `BuildHash`，不参与判断 | 版本号 + 内部构建号 + **内容哈希**（键+哈希+大小） |
| 校验 | 只对远端做 `HEAD` 取 `Content-Length` | 清单哈希 + 包体 MD5 + 大小三重合验，含临时文件/原子替换 |
| 下载 | 串行、无重试、无断点、下载后不校验 | 并发、重试、断点续传、下载后校验、失败清理 |
| 远端配置 | URL 只在编辑器全局配置里，不进产物 | 构建/加载地址进入 Settings，清单与产物按 Local/Remote 分目录 |

---

## 3. 编辑器数据模型

### 3.1 Settings（`QuarkAssetSettingsV2`，ScriptableObject 单例）

默认路径：`Assets/QuarkAssetData/QuarkAssetSettings.asset`

> QuarkAsset 以 UPM 包形式安装时，包目录（`Packages/...`）不可写，所以配置/分组/播放数据都放在包外的 `Assets/QuarkAssetData` 下，可随工程提交。
> 早期 v2 版本写在 `Assets/QuarkAsset/QuarkAssetData` 的数据，会在首次获取配置时自动 `MoveAsset` 迁到新位置；迁移失败（例如旧目录只读）则继续使用旧位置。

| 分组 | 字段 |
| --- | --- |
| 版本 | `BuildVersion`（如 `1.0.3`）、`InternalBuildVersion`、`AutoIncrementInternalVersion` |
| 构建 | `TargetPlatform`、`Compression`、`CleanBuild`、`StagingBuildPath`、`CopyToStreamingAssets`、`StreamingAssetsRelativePath`、`ClearStreamingAssetsDestination`、`BuildRemoteCatalog`、`RemoteBuildPath` |
| 远端 | `RemoteLoadUrl`、`EncryptManifest`、`ManifestAesKey` |
| 下载 | `DownloadRetryCount`、`DownloadTimeoutSeconds`、`MaxConcurrentDownloads`、`VerifyLocalBundles`、`DeleteObsoleteBundles` |
| 标签 | `Labels`（标签表） |
| 构建记录 | `LastBuildVersion` / `LastInternalBuildVersion` / `LastBuildTime` / `LastBuildOutputPath` / `LastBuildRemotePath` / `LastBuildTotalSize` |

路径支持占位符：`[BuildTarget]`、`[BuildVersion]`。

### 3.2 Group（`QuarkAssetGroupV2`，ScriptableObject，一组一个文件）

默认路径：`Assets/QuarkAssetData/Groups/<GroupName>.asset`

| 字段 | 含义 |
| --- | --- |
| `GroupName` | 组名（也是默认包名前缀） |
| `GroupColor` | 分组标识色（仅编辑器识别；不参与构建） |
| `BundleMode` | `PackTogether` / `PackSeparately` / `PackTogetherByLabel` |
| `BundleNaming` | `GroupName` / `AppendHash`（默认）/ `OnlyHash` |
| `ContentSource` | `Local`（随包 StreamingAssets）/ `Remote`（CDN 下载）；远端未配置时切到 Remote 会被拦截并提示 |
| `IncludeInBuild` | 是否参与构建 |
| `StaticContent` | 静态资源（不支持热更覆盖，对应 Addressables 的 Prevent Updates） |
| `BundleNamePrefix` | 可选，覆盖默认包名前缀 |
| `Entries` | `List<QuarkAssetEntryV2>` |

分组标识色由窗口自动分配（新分组取未占用色，旧分组按 GUID 稳定补色），也可右键 `Randomize Color` 更换。
左侧分组行的颜色块可以直接点击修改；文本区域仍用于慢速双击重命名，二者互不影响。右侧 `Group` 列和表头显示同色圆点。

### 3.3 Entry（`QuarkAssetEntryV2`，纯序列化 POCO，内嵌在 Group 里）

| 字段 | 含义 |
| --- | --- |
| `Guid` | 资源 GUID（身份，**全局只能属于一个组**） |
| `Address` | 寻址键（全清单唯一；默认等于资源路径） |
| `Labels` | 标签（`PackTogetherByLabel` 用它分桶） |

条目的身份是 **GUID**，`AssetPath` 只是按 GUID 解析出来的缓存：资源被移动或所在文件夹被重命名时 GUID 不变，
`AssetPostprocessor` 会让缓存失效并重新解析，因此条目不会失效、构建也不会漏资源。Address 保持用户设置值（与 Addressables 一致）。

派生信息（不落盘）：`AssetPath`、`AssetName`、`AssetExtension`、`AssetType`、`IsScene`、`GetFileSize()`。

---

## 4. 编辑器使用

打开：`Window > QuarkAsset > V2 > QuarkAsset`

四个页签：`Asset Groups`（分组与资源）/ `Build`（构建配置与执行）/ `Play Mode`（编辑器内调试）/ `Remote & Update`（下载参数与远端自检）。

| 菜单 | 内容 |
| --- | --- |
| `Window/QuarkAsset/V1` | Asset Manager / Version Control / Profile Previewer / Configuration（Global Settings、Build Profiles、Apply Active Profile、Reset Global Configuration）/ Build（Quick Build、Open Build Configuration、Create New Build Profile、Clean Build Output、BuildAssetBundleByDefaultProfile）/ Tools（Create Assets、Generate Profile Class、Generate Runtime Config、Generate Runtime Initialization Code）/ Command（ForceRemoveAllAssetBundleNames）/ Help |
| `Window/QuarkAsset/V2` | QuarkAsset（主窗口）/ Create Or Select Settings / Build（Build AssetBundles、Open Local Output、Open Remote Output） |
| `Assets/QuarkAsset V2` | Add Selection To Group（Project 窗口右键） |
| `Assets/Create/Quark` | Environment Profile（v1 资产创建入口，保留在 Create 菜单） |

![v2 Asset Groups](Images/QuarkAssetV2_AssetGroups.png)

### 4.1 Asset Groups 页签

> 分组页只负责分组与资源管理，**不提供构建按钮**；构建统一在 `Build` 页签或命令行执行。

- 左侧：分组列表（组名 / 资源数 / 大小 / 打包模式 / Local·Remote / 静态标记）。
- 右侧：选中分组内的资源（Address / 类型 / 大小 / 标签 / 资源路径）；多选分组时显示并集，并多一列 `Group` 标出所属分组。左右两栏用绝对布局切分，右侧列表占满列头以下的全部剩余空间；拖拽资源时整块区域会高亮。

操作：

| 操作 | 方式 |
| --- | --- |
| 新建分组 | 工具栏 `+ Create Group`，或在左侧空白处右键 `Create Group` |
| 重命名分组 | 选中后**慢速双击**（间隔 0.25s~1.2s）、按 `F2`（macOS `Cmd+Enter`），或右键 `Rename` |
| 删除分组 | 右键 `Delete Group`（会连带删除组资产文件，有确认框） |
| 多选分组 | `Ctrl/Shift` 多选后右键，可批量改打包模式 / 来源 / 静态标记 |
| 给分组加资源 | 从 Project 窗口把资源**拖到右侧整个对象列表区域**（列头以下、窗口底部的全部空间都会接收，拖拽经过时整块高亮） |
| 拖入文件夹 | 会在拖入的瞬间展开成具体资源列表（**只在这一刻展开**，之后不做任何后缀过滤） |
| 重命名 Address | 条目上**慢速双击**、按 `F2`（macOS `Cmd+Enter`），或右键 `Rename Address` |
| 多选条目 | `Ctrl/Shift`（macOS `Cmd/Shift`），右键可批量 `Simplify Addresses` / `Copy N Addresses` / `Move To Group` / `Delete` |
| 分组右键 | `Simplify Addresses` 简化整组地址；`Delete Group` 删除选中分组 |
| 多选分组 | 左侧 `Ctrl/Shift` 多选后，右侧显示所有选中分组的资源并集；`Group` 列标出归属，拖入时加到最后一个选中的分组 |
| 行内编辑 | `Mode` / `Source` 点击弹出菜单直接修改，`Static` / `In Build` 勾选框直接切换；`Remote` 未配置时切换会被拦截并提示 |
| 简化地址 | 右键单条/多条 → `Simplify Address`，自动去重 |
| 删除条目 | 右键 `Delete` / 对象列表表头 `Remove All`（支持 `Ctrl+Z`，macOS `Cmd+Z` 撤销） |
| 条目右键 | 重命名、Ping、复制 Address/Path/GUID、标签增删、`Move To Group`、删除 |
| 调整左右比例 | 拖动中间分割条（比例会记在 `Library/QuarkAsset/QuarkAsset_V2_GroupTabData.json`） |
| 新建标签 | 条目右键 `Labels > New Label...`（弹窗输入） |

> 同一个资源只能属于一个分组：拖入已在其它组的资源会被跳过并提示数量。
> 这是刻意的约束——Unity 的 AssetBundle 构建不允许同一个资源被两个包同时引用。

![v2 Build](Images/QuarkAssetV2_Build.png)

### 4.2 Build 页签

- 页签顶部显示配置资产路径（`Assets/QuarkAssetData/QuarkAssetSettings.asset`）；配置修改会延迟写盘，**随工程提交到 git**。
- 版本号、内部构建号、自增开关。
- 构建目标平台、压缩方式、是否清空输出、中间目录、是否复制到 StreamingAssets、StreamingAssets 子目录。
- 远端清单开关、远端产物目录、远端加载地址、清单加密 + 密钥。
- 校验结果直接显示在页签里（缺资源、address 重复、资源跨组、密钥长度非法等）。
- `Build` 按钮执行构建；下方显示每个包体的最终文件名、大小、MD5。
- `Copy CI Command` 复制与当前配置一致的命令行；`Open Build Report` 打开构建报告目录（`Library/QuarkAsset/BuildReports`）。

![v2 Remote & Update](Images/QuarkAssetV2_RemoteSettings.png)

### 4.3 Remote & Update 页签

- 下载参数（重试 / 超时 / 并发 / 本地 MD5 校验 / 删除过期包体）。
- 运行期地址预览（`RemoteUrl/QuarkManifest.json`、`RemoteUrl/QuarkManifest.hash`）。
- `Copy Runtime Settings Code`：把当前配置生成一段运行时初始化代码粘到剪贴板。
- `Check Remote Now`：**同步**下载远端清单并对比本地发布目录，同时校验发布目录里每个文件的 MD5（发布前自检）。
- 打开 StreamingAssets / persistentDataPath 目录。

---

### 4.4 Play Mode（编辑器内调试）

`Play Mode` 页签选择调试方式后点 `Enter Play Mode`：

| 模式 | 用途 | 前置条件 |
| --- | --- | --- |
| `Asset Database` | 不打包，按 v2 分组直接读工程资源；改完资源重进播放即可 | 分组里有有效资源 |
| `Local Bundles` | 读 `StreamingAssets/<StreamingAssetsRelativePath>` 下的 v2 构建产物 | 先在 Build 页签构建一次 |
| `Remote Update` | 先拉远端清单、校验/下载到 `persistentDataPath/QuarkAsset`，再从持久化目录加载 | 远端地址可访问（可用 `file://` 指向 `ServerData/<target>`） |

- **自动挂载**：`Auto Bootstrap` 默认开启。进入播放时会在场景里创建 `[QuarkV2PlayModeHost]`，按所选模式调用 v1 的 `QuarkResources.LaunchAssetDatabaseMode` / `LaunchAssetBundleMode`，业务代码的加载方式不变。
- **手动入口**：关闭 Auto Bootstrap 后，可把 `QuarkV2PlayModeHost` 组件挂到场景里自行配置，或点 `Create Host In Current Scene`。该宿主带 `#if UNITY_EDITOR`，只在编辑器编译，不会打进播放器包。
- **Asset Database 模式**会用 v2 分组现场生成 `Assets/QuarkAssetData/PlayMode/QuarkAssetPlayModeDataset.asset`（可再生、已加入 .gitignore），交给 v1 的 dataset loader；分组增删后点 `Regenerate Dataset` 或重进播放即可刷新。
- **远端链路调试**：点 `Use Local Remote Output` 会把地址填成 `file:///.../ServerData/<target>`，不用起 http 服务；也可以 `python -m http.server` 指向该目录后填 `http://127.0.0.1:8000`。
- 清单开启 AES 时，Settings 里的密钥必须与构建时一致；`QuarkV2PlayModeHost` 会自动带上该密钥。
- 载入资源仍用 v1 API：`QuarkResources.LoadAsset<T>` / `LoadAssetAsync<T>` / `UnloadAsset` 等。

---
## 5. 构建产物

以默认配置（`StandaloneWindows64`）为例：

```
Assets/StreamingAssets/QuarkAsset/            ← Local 组 + 清单（随包）
    QuarkManifest.json
    QuarkManifest.hash
    <bundle>.bundle

ServerData/StandaloneWindows64/               ← Remote 组 + 清单（上传 CDN）
    QuarkManifest.json
    QuarkManifest.hash
    <bundle>.bundle

QuarkAssetBuild/StandaloneWindows64/          ← 中间产物（可清理，已加入 .gitignore）
Library/QuarkAsset/BuildReports/QuarkBuildReport.json
```

- 包体命名：`<组名>_<后缀>_<hash12>.bundle`（`AppendHash`）；`<组名>_<后缀>.bundle`（`GroupName`）；`<hash12>.bundle`（`OnlyHash`）。
- 后缀：`assets` / `scenes`（PackTogether）、`label_<标签>`（ByLabel）、`<资源名>_<guid前4位>`（PackSeparately）。
- 场景与普通资源**一定分到两个包**（Unity/Addressables 的一致做法）。
- 清单是 v1 `QuarkManifest` 的**超集**：新增 `SchemaVersion`、`BuildTarget`、包体 `Remote`/`GroupName`、资源 `Address`。v1 的 loader 可以直接读，并且会**优先按 Address 命中**（`GetQuarkObject` 先查 Address/路径，再落到 v1 的资源名规则）。

清单关键字段：

```jsonc
{
  "BuildVersion": "1.0.1",
  "InternalBuildVersion": 3,
  "BuildTime": "2026-10-24 18:00:00",
  "BuildHash": "<键+包体MD5+大小 的确定性 MD5>",
  "SchemaVersion": 2,
  "BuildTarget": "StandaloneWindows64",
  "BundleInfoDict": {
    "localgroup_assets_ab12cd34ef56.bundle": {
      "BundleName": "...", "Hash": "<文件MD5>", "BundleSize": 1234,
      "CompressType": 2, "Remote": false, "GroupName": "LocalGroup",
      "QuarkAssetBundle": {
        "BundleName": "...", "BundleKey": "...", "BundlePath": "LocalGroup",
        "DependentBundleKeyList": [],
        "ObjectList": [
          { "ObjectName": "DataA", "ObjectExtension": ".txt",
            "ObjectPath": "Assets/Smoke/DataA.txt", "Address": "data/a", ... }
        ]
      }
    }
  }
}
```

---

## 6. 运行时热更新

### 6.1 初始化

```csharp
var settings = QuarkV2UpdateSettings.CreateDefault();
settings.RemoteUrl = "https://cdn.example.com/quark/Android";
settings.AesKey = aesKey;                 // 清单加密时必填
settings.MaxConcurrentDownloads = 3;
settings.RetryCount = 3;
settings.TimeoutSeconds = 30;
settings.VerifyLocalBundles = true;       // 本地 MD5 校验
settings.DeleteObsoleteBundles = true;

var updater = new QuarkV2UpdateManager(settings);
updater.OnCheckProgress += (phase, progress) => { /* "校验本地文件" 0.8 */ };
updater.OnCheckCompleted += plan =>
{
    if (plan == null) return;             // 检查失败（OnError 会给原因）
    Debug.Log(plan.GetSummary());         // 版本 A -> B；待下载 n 个 / 12.3MB；待清理 m 个
    if (plan.HasDownload) updater.StartUpdate();
};
updater.OnUpdateProgress += progress => { /* CompletedCount/TotalCount/DownloadedBytes/Progress */ };
updater.OnUpdateCompleted += result =>
{
    if (result.Success) { /* 清单已安装，可以启动游戏 */ }
};
updater.OnError += error => Debug.LogError(error);

updater.CheckForUpdates();
```

### 6.2 检查流程（对应 v1 被修正的部分）

1. 下载 `QuarkManifest.hash`（远端清单指纹）。
2. 下载 `QuarkManifest.json`（可能 AES 加密）。
3. 读取本地清单 + 本地 `.hash`。
4. 逐包体比较 `Hash` 与 `BundleSize`：`Unchanged` / `Added` / `Changed`；本地有远端没有的标记 `Removed`。
5. `VerifyLocalBundles = true` 时，对 `Unchanged` 的本地文件做 **大小 + MD5** 校验，不一致升格为 `Corrupted`（触发重下）。
6. 汇总成 `QuarkV2UpdatePlan`（含 `TotalDownloadSize` / `Warnings`）。

### 6.3 下载与安装

1. 按 `MaxConcurrentDownloads` 并发下载。
2. 写入 `<key>.downloading` 临时文件；若临时文件已存在则带 `Range` 断点续传；服务端忽略 Range（返回 200）时自动整包重下。
3. 每个文件下载完成后校验大小 + MD5，通过后 `Move` 到最终路径（原子替换）。
4. 失败按 `RetryCount` 重试，间隔线性递增；可选删除坏文件。
5. 全部成功后：写本地清单 + `.hash`，按 `DeleteObsoleteBundles` 清理 `Removed` 的包体。

### 6.4 与 v1 loader 的关系

- 清单仍是 `QuarkManifest.json`，路径仍是 `persistentDataPath/QuarkAsset/<BundleKey>`，因此 `QuarkResources.LaunchAssetBundleMode(QuarkConstant.DefaultPersistentPath, ...)` 可直接加载 v2 更新下来的资源。
- 加载时既可以用 v2 的 `Address`（loader 会优先命中），也可以用 v1 的「资源名 / 资源名.后缀 / 资源路径」。
- 若清单加密，`QuarkV2UpdateManager` 会把密钥同步到 `QuarkUtility.DefaultManifestAesKey`，v1 loader 解密时无需重复配置。

---

## 7. 构建配置与 CI（Jenkins）

### 7.1 配置即资产（进 git）

构建相关配置**全部保存在 ScriptableObject 资产里**，不是窗口临时状态：

```
Assets/QuarkAssetData/QuarkAssetSettings.asset   ← v2 版本号/路径/加密/下载参数
Assets/QuarkAssetData/Groups/<GroupName>.asset   ← v2 每个分组一份
Assets/QuarkAssetData/GlobalConfig/…             ← v1 全局配置（含 Profile）
Assets/QuarkAssetData/BuildConfig/Configs/…      ← v1 构建预设
```

- Build 页签的修改会**延迟写盘**到上述资产（`SaveDeferred`），因此提交后 Jenkins 读到的是同一份配置。
- 分组页签不提供构建按钮；构建只在 `Build` 页签或命令行触发。
- 在 Project 窗口直接删除分组资产时，`AssetPostprocessor` 会清理配置里的失效引用并刷新分组树；撤销删除后会自动接回。
- `Library/QuarkAsset/BuildReports/`、`Assets/StreamingAssets/QuarkAsset/`、`ServerData/` 是产物，不是配置。
- 这些数据都位于包目录之外：UPM 安装时包内只读，编辑器的写入（含旧数据迁移）统一落在 `Assets/QuarkAssetData`。

### 7.2 命令行入口

```powershell
& "C:\...\Unity.exe" -batchmode -nographics -quit -projectPath "<project>" `
  -executeMethod Quark.Editor.V2.QuarkAssetCI.Build `
  -logFile build.log `
  -quarkTarget Android -quarkVersion 1.0.5 -quarkReportPath "BuildReports/QuarkBuildReport.json"
```

| 参数 | 说明 |
| --- | --- |
| `-quarkSettings <path>` | 配置资产路径，默认 `Assets/QuarkAssetData/QuarkAssetSettings.asset` |
| `-quarkTarget <BuildTarget>` | 覆盖平台（StandaloneWindows64 / Android / iOS / WebGL …） |
| `-quarkVersion <x.y.z>` | 覆盖玩家可见版本号 |
| `-quarkInternalVersion <n>` | 覆盖内部构建号 |
| `-quarkRemoteUrl <url>` | 覆盖远端加载地址（支持 `[BuildTarget]`/`[BuildVersion]`） |
| `-quarkRemoteBuildPath <path>` | 覆盖远端产物目录 |
| `-quarkStreamingRelative <path>` | 覆盖 StreamingAssets 子目录 |
| `-quarkCompression <None\|LZMA\|LZ4\|LZ4HC>` | 覆盖压缩方式 |
| `-quarkClean <true\|false>` | 覆盖“构建前清空输出” |
| `-quarkReportPath <file>` | 把 `QuarkBuildReport.json` 复制到指定位置（便于归档） |

**命令行覆盖不会写回仓库**：CI 入口以 `persistSettings=false` 调用构建，构建后还会 `ClearDirty`，
所以 Jenkins 用 `-quarkVersion` 打出的包不会把版本号/最近构建信息弄脏配置资产。需要固定版本就改资产并提交。

退出码与日志标记：

| 退出码 | 含义 | 日志 |
| --- | --- | --- |
| 0 | 成功 | `QUARK_BUILD_SUCCESS` |
| 1 | 配置缺失或参数非法 | `QUARK_BUILD_FAILED code=1` |
| 2 | 当前 Unity 未安装目标平台模块 | `... code=2` |
| 3 | 构建校验/构建失败 | `... code=3` |
| 4 | 未捕获异常 | `... code=4` |

### 7.3 仓库内脚本

| 文件 | 用途 |
| --- | --- |
| `Tools/QuarkAssetBuild.ps1` | Windows 一键打包；`UNITY_PATH` 可用环境变量或 `-UnityPath` |
| `Tools/QuarkAssetBuild.bat` | 对上面的 PowerShell 脚本的参数透传包装 |
| `Tools/quark-build.sh` | Linux / macOS 代理机版本（环境变量：`UNITY_PATH`/`TARGET`/`VERSION`…） |
| `Tools/Jenkinsfile` | Jenkins 流水线示例（参数化 + 归档 `ServerData/`、`StreamingAssets/QuarkAsset/`、报告与日志） |

本地示例：

```powershell
$env:UNITY_PATH = "D:\Unity\UnityApps\2019.4.16\Editor\Unity.exe"
./Tools/QuarkAssetBuild.ps1 -Target StandaloneWindows64 -Version 1.0.5
```

Jenkins 侧只需：checkout → 调用 `Tools/QuarkAssetBuild.ps1`（传 `-Target/-Version/-RemoteUrl/-ReportPath`）→ 归档产物。
脚本会检查退出码**并且**检查日志里的 `QUARK_BUILD_SUCCESS`，避免“Unity 返回 0 但构建其实没跑”。

---

## 8. 工程维护注意（踩过的坑）

1. **构建后不要持有构建前的 ScriptableObject 引用。**
   `BuildPipeline.BuildAssetBundles` 会让刚写过盘的分组资产重新导入，内存里的 `settings.Groups` 引用会变成“假空”。
   因此 `QuarkAssetBuilderV2` 在建包前把 `GroupName / ContentSource / BundleNaming / Compression` 等**拷贝成纯数据**存进 `QuarkAssetBundleUnitV2`，构建后不再读分组对象；
   窗口在构建结束后调用 `ReloadSettingsIfNeeded()`：发现空引用就 `ImportAsset(..., ForceUpdate)` 后重载配置，并重新绑定页签。
2. **`QuarkAssetSettingsV2.SaveSettings()` 不调用 `AssetDatabase.Refresh()`。**
   只 `SetDirty + SaveAssets`。刷新会导致上面同样的假空问题，进而让构建完成后 UI 立刻变空。
3. **构建产物目录只清理“确定属于自己的目录”。**
   `PrepareOutputDirectory()` 会拒绝清空工程根、`Assets`、`Assets/StreamingAssets`；`StreamingAssetsRelativePath` 为空时直接报错（v1 曾因此清空整个 StreamingAssets）。
4. **包体压缩是整次构建级别的选项。**
   不要给分组加独立压缩设置：`BuildAssetBundles` 的压缩是全局 flags，按组拆多次构建会破坏跨组依赖。
5. **同一个资源只能属于一个分组。**
   构建前校验会拦；拖入时也会跳过并提示。
6. **右侧拖放必须在 `TreeView.OnGUI` 之前接管事件。**
   `TreeView` 在行/空白区域会自己处理 `DragPerform`；若把拖放处理放在它之后，会出现“只有某些位置能拖入”的现象。
   现在的顺序是：先 `HandleDragAndDrop(rightRect)` 并 `Event.Use()`，再画树，最后画拖拽高亮。
7. **v2 窗口内不要混用 `GUILayout` / `EditorGUILayout`。**
   窗口与四个页签全部使用绝对布局（`GUI.*` / `EditorGUI.*`）；混入布局组会出现
   `Getting control 1's position in a group with only 1 controls`（Layout 与 Repaint 的控件数不一致）。
   Build/Remote 的滚动用 `GUI.BeginScrollView`，分组列表由 `TreeView` 自行滚动。

---

## 9. 已知限制与后续计划

| 项 | 现状 | 说明 |
| --- | --- | --- |
| 压缩级别 | 整次构建统一 | Unity 2019 的 `BuildAssetBundles` 压缩是全局选项；按组设置会破坏跨组依赖，故不做 | 
| 内容增量（Content Update） | 未实现基线快照 | 目前以「远端清单 vs 本地清单」的哈希差集做增量下载；Addressables 的 “Update a Previous Build” 基线方案未做 |
| 组 Schema | 字段内置在 Group 里 | 没有做 Addressables 那种「schema 也是独立 SO」的扩展点，避免重命名/删除组时搬一堆资产 |
| 标签 | 可编辑、可用于分桶 | 运行期尚未提供按标签加载的 API |
| 场景 | 单独成包 | 场景加载仍走 v1 loader |
| 加密 | 清单 AES | 未做包体 XOR/偏移加密（v1 的偏移加密只是补零，且 offset 不进清单，已弃用） |
| 断点续传 | 支持 Range + 校验兜底 | 服务端必须支持 `Range`，否则自动整包重下（不会产生坏文件） |

---

## 10. 冒烟测试

仓库外（临时工程）用 Unity 批处理验证过：

- 版本比较、清单明文/AES 往返、清单哈希稳定性；
- 本地文件大小 + MD5 校验（缺失/截断/哈希不符都能识别）；
- 完整构建：Local 组（PackTogether）+ Remote 组（PackSeparately），产物数量、目录归属、清单字段、包体 MD5 与大小；
- 更新计划差异：首次安装 / 无变化 / 内容变化 / 远端下架；
- 清单读写与本地文件校验协程；
- 页签/树/数据层构造（不起 GUI）；
- 构建后“分组引用假空”的自愈：强制重导入配置资产后分组恢复、校验通过；
- 交互式渲染：在临时工程里真实打开窗口并切换页签截图，全程无 GUI 异常（见 `Docs/Images/QuarkAssetV2_*.png`）；
- Play Mode 入口：真实进入播放模式，自动挂载 `QuarkV2PlayModeHost`、AssetDatabase 模式初始化成功，并用 `QuarkResources.LoadAsset<TextAsset>("DataA")` 读到了资源内容；
- CI：批处理成功（退出码 0 / `QUARK_BUILD_SUCCESS`），非法参数（退出码 1），命令行覆盖不写回配置资产。

测试脚本不进入仓库（位于本机 `E:\玄学\_cache\quarkasset\`）。
