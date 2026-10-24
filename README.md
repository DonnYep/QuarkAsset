[![License: MIT](https://img.shields.io/badge/License-MIT-brightgreen.svg)](LICENSE)
[![Issues:Welcome](https://img.shields.io/badge/Issues-welcome-blue.svg)](https://github.com/DonnYep/QuarkAsset/wiki)

# QuarkAsset v2 使用手册

[English](README_EN.md) | 简体中文

> 面向 **v2** 的操作说明。v1 的说明见 [README_V1.md](README_V1.md)；设计与实现细节见 [Docs/QuarkAssetV2.md](Docs/QuarkAssetV2.md)。
>
> 运行环境：Unity 2019.4+（C# 7.3）。v2 与 v1 共存，互不破坏。

---

## 目录

- [0. 安装](#0-安装)
- [1. v2 是什么](#1-v2-是什么)
- [2. 五分钟上手](#2-五分钟上手)
- [3. 界面与操作](#3-界面与操作)
  - [3.1 Asset Groups](#31-asset-groups)
  - [3.2 Build](#32-build)
  - [3.3 Play Mode](#33-play-mode)
  - [3.4 Remote & Update](#34-remote--update)
- [4. 构建产物与版本管理](#4-构建产物与版本管理)
- [5. 运行时接入](#5-运行时接入)
- [6. 打包机 / Jenkins](#6-打包机--jenkins)
- [7. 菜单与快捷入口](#7-菜单与快捷入口)
- [8. 常见问题](#8-常见问题)

---

## 0. 安装

- **UPM（推荐）**：把 `QuarkAsset` 目录放到工程的 `Packages/` 下（如 `Packages/com.quarkasset`），或用 Git URL + `?path=/Assets/QuarkAsset` 引用本仓库。
- **传统方式**：把 `Assets/QuarkAsset` 复制进工程的 `Assets/`。
- 配置数据统一写到 **`Assets/QuarkAssetData/`**（包外，可写、可提交），v1 的 GlobalConfig / BuildConfig 也在其中；UPM 模式下不要手改包内文件。
- 从早期 v2 升级时，`Assets/QuarkAsset/QuarkAssetData` 下的数据会在首次打开窗口时自动迁移到 `Assets/QuarkAssetData`。

---

## 1. v2 是什么

v2 把资源配置从「拖文件夹 + 按后缀扫描」改成「手动分组 + 显式条目」，并重写了打包与热更新链路：

- **手动分组**：组决定怎么打包（整组一个包 / 每个资源一个包 / 按标签分包），资源靠拖入赋值，不再看后缀。
- **Address 寻址**：每个条目有唯一 `Address`，运行时可 `LoadAsset<T>("address")`；也兼容 v1 的「资源名 / 资源名.后缀 / 资源路径」。
- **版本化打包**：版本号、平台、压缩、远端路径都保存在可提交的配置资产里。
- **热更新**：清单哈希 + 包体 MD5 + 大小三重校验，并发下载、断点续传、失败重试、过期清理。
- **编辑器调试**：Play Mode 三种模式（不打包 / 本地产物 / 先更新再加载）。
- **CI**：一条命令构建，带参数、退出码与成功标记，仓库内提供 Jenkins 脚本模板。

加载仍然走 v1 的 `QuarkResources`，所以业务代码的加载 API 不需要改。

---

## 2. 五分钟上手

### 第 1 步：打开窗口

`Window > QuarkAsset > V2 > QuarkAsset`

### 第 2 步：创建配置

点窗口右上角的 **新建** 图标（或 `Window > QuarkAsset > V2 > Create Or Select Settings`），会生成并选中：

```
Assets/QuarkAssetData/QuarkAssetSettings.asset
```

> 这个资产是 v2 的唯一配置源，**需要提交到版本库**。

### 第 3 步：建组并放资源

1. `Asset Groups` 页签 → 工具栏 `+ Create Group`；
2. 从 Project 窗口把资源**拖到右侧对象列表**（整个右栏都可放，拖拽时整块高亮）；
3. 资源也可以直接从 Project 拖入；一个资源只能属于一个分组，已在其它组里的会被跳过并提示。

> 一个资源只能属于一个分组。已在其它组里的资源会被跳过并提示。

### 第 4 步：构建

`Build` 页签 → 设置版本号、平台、远端地址 → 点 `Build`。

默认产物：

```
Assets/StreamingAssets/QuarkAsset/        ← 随包组 + 清单
ServerData/<BuildTarget>/                 ← 远端组 + 清单
```

### 第 5 步：编辑器里跑起来

`Play Mode` 页签 → 选 `Asset Database（最快，不打包）` → `Enter Play Mode`。

业务代码照旧：

```csharp
var tex = QuarkResources.LoadAsset<Texture2D>("demo/texture");
```

---

## 3. 界面与操作

窗口共四个页签：`Asset Groups` / `Build` / `Play Mode` / `Remote & Update`。

### 3.1 Asset Groups

左侧是分组，右侧是选中分组里的资源；**多选分组时右侧显示这些分组的并集**，最前面的 `Group` 列标出每条资源属于哪个分组。左右比例可拖动，窗口布局会记住。

![Asset Groups](Docs/Images/QuarkAssetV2_AssetGroups.png)

#### 分组标识色

每个分组创建时会分配一个**标识色**（存在分组资产里，仅编辑器识别用，不参与构建）：

- 左侧分组行的**颜色块可直接点击改色**（文本区域用于重命名，两者互不影响）；
- 色板固定 12 色，新分组优先取未被占用的颜色，旧分组按 GUID 稳定补色；
- 右键分组 → `Randomize Color` 可换色。
- 右侧 `Group` 列和右表头显示同色圆点。

> 窗口顶部的保存图标负责保存全部修改（Settings / 分组 / 条目）；分组工具栏只保留 `+ Create Group`。

#### 分组操作

| 操作 | 方式 |
| --- | --- |
| 新建分组 | 工具栏 `+ Create Group`，或左侧空白处右键 `Create Group` |
| 重命名 | 选中后**慢速双击**（间隔 0.25~1.2 秒）、按 `F2`（macOS 为 `Cmd+Enter`），或右键 `Rename` |
| 删除 | 右键 `Delete Group`（有确认框，会连带删除组资产文件） |
| 复制设置 | 右键 `Duplicate`（只复制组设置，不复制资源） |
| 多选 | `Ctrl` / `Shift`（macOS `Cmd` / `Shift`）多选后右键，可批量改打包方式、来源、静态标记 |
| 分组批量操作 | 右键分组 → `Simplify Addresses` 简化整组地址；`Delete Group` / `Delete N Groups` 删除分组 |
| 多选时看资源 | 选中多个分组后，右侧列表显示并集，`Group` 列标出资源所属分组；拖入时加到最后一个选中的分组 |
| 快速改设置 | 分组行内的 `Mode` / `Source` 按钮点开即可改，`Static` / `In Build` 是勾选框；右侧对象区只显示分组信息与资源列表 |

分组决定打包方式：

| 设置 | 取值 | 说明 |
| --- | --- | --- |
| Pack Mode | `Pack Together` | 整组打成一个包（场景与普通资源自动分成两个包） |
| | `Pack Separately` | 每个资源一个包，适合高频变更资源 |
| | `Pack By Label` | 按标签集合分桶，每桶一个包 |
| Source | `Local` / `Remote` | 随包发布 / 远端下载；切到 `Remote` 前需要先在 Build 页签配置远端加载地址与产物目录，否则会被拦截并提示 |
| Static | 开 / 关 | 静态资源不参与热更覆盖（对应 Addressables 的 Prevent Updates） |
| Bundle Naming | 组名 / 组名+哈希 / 仅哈希 | 内容变化时文件名是否变化（CDN 缓存击穿） |

#### 资源操作

| 操作 | 方式 |
| --- | --- |
| 添加 | 从 Project 拖入右侧的对象列表；拖文件夹会展开成资源列表 |
| 重命名 Address | 条目上**慢速双击**、按 `F2`（macOS `Cmd+Enter`），或右键 `Rename Address` |
| 简化 Address | 右键单条或多条 → `Simplify Address` / `Simplify Addresses`，用资源名并自动去重 |
| 删除 | 右键 `Delete`（多选 `Delete Selected (N)`）/ 对象列表表头的 `Remove All`；`Remove All` 支持 `Ctrl+Z`（macOS `Cmd+Z`）撤销 |
| 多选 | `Ctrl` / `Shift`（macOS `Cmd` / `Shift`），右键可批量 `Simplify Addresses`、`Copy N Addresses`、`Move To Group`、`Delete Selected (N)` |
| 标签 | 右键 `Labels > Add/Remove ...`，或 `New Label...` |
| 定位资源 | 双击条目 / 右键 `Ping Asset` |
| 复制 | 右键 `Copy Address` / `Copy Asset Path` / `Copy GUID` |

> 资源以 **GUID** 为身份，Address 是独立寻址键。移动/重命名资源或所在文件夹后，条目会按 GUID 自动找到新路径，
> 不需要重新拖入；Address 保持原值（与 Addressables 一致），需要“路径式 Address”时用右键 `Simplify Addresses`。

> **Address 是全清单唯一键**，可随便改；资源路径只是它的默认值。
> 运行时 `LoadAsset` 会先按 Address 查，查不到再按 v1 的资源名/路径规则查。

#### 拖拽为什么能整栏放

拖放事件在 `TreeView` 之前被截获并独占，因此列头、行、空白区域都能接收拖入；高亮整块右栏就是在提示可放置范围。

### 3.2 Build

| 区域 | 内容 |
| --- | --- |
| Config | 配置资产路径（可 `Ping`），修改会即时写盘，随工程提交 git |
| Version | `Build Version`（玩家可见，如 1.0.3）、`Internal Build`（自增）、`Auto Increment` |
| Build | 平台、压缩（整次构建统一）、`Clean Build`、中间目录、是否复制到 StreamingAssets、StreamingAssets 子目录 |
| Remote | 是否生成远端清单、远端产物目录、远端加载地址、清单 AES 加密与密钥 |
| Validation | 缺资源、Address 重复、资源跨组、密钥长度非法等会直接列出 |
| Actions | `Build`、打开产物目录、`Copy CI Command`、`Open Build Report` |
| Last Build | 每个包体的最终文件名、大小、MD5 |

![Build](Docs/Images/QuarkAssetV2_Build.png)

路径支持占位符：`[BuildTarget]`、`[BuildVersion]`。

构建报告：`Library/QuarkAsset/BuildReports/QuarkBuildReport.json`（不提交）。

### 3.3 Play Mode

选择调试方式后点 `Enter Play Mode`，进入播放时会自动在场景里创建 `[QuarkV2PlayModeHost]`：

| 模式 | 行为 | 前置条件 |
| --- | --- | --- |
| `Asset Database` | 不打包，按分组生成 dataset，走 v1 的 AssetDatabase 加载；改资源重进播放即可 | 分组里有有效资源 |
| `Local Bundles` | 加载 `StreamingAssets/<子目录>` 里的 v2 构建产物 | 先在 Build 页签构建过 |
| `Remote Update` | 先拉远端清单、校验/下载到 `persistentDataPath/QuarkAsset`，再从持久化目录加载 | 远端地址可访问 |

补充：

- `Auto Bootstrap` 默认开启；关闭后可点 `Create Host In Current Scene` 手动挂宿主，或自己把 `Quark v2 Play Mode Host (Editor Only)` 组件挂到场景。
- `Remote URL Override` 只影响调试，不写进配置；`Use Local Remote Output` 会把地址填成 `file:///.../ServerData/<target>`，**不用起 http 服务**。
- Asset Database 模式会生成 `Assets/QuarkAssetData/PlayMode/QuarkAssetPlayModeDataset.asset`（可再生，已在 `.gitignore` 中）；分组变了点 `Regenerate Dataset`。
- 宿主只在编辑器编译（`#if UNITY_EDITOR`），不会进播放器包。
- 清单加密时密钥自动从 Settings 带入。

### 3.4 Remote & Update

- 下载参数：重试次数、超时、并发数、是否校验本地 MD5、是否清理过期包体；
- 运行期地址预览（`QuarkManifest.json` / `QuarkManifest.hash` 的完整 URL）；
- `Copy Runtime Settings Code`：生成运行时初始化代码；
- `Check Remote Now`：同步拉远端清单，与本地发布目录比对并校验文件 MD5（发布前自检）；
- 打开 StreamingAssets / persistentDataPath 目录。

---

## 4. 构建产物与版本管理

```
Assets/QuarkAssetData/
    QuarkAssetSettings.asset          ← v2 构建配置（提交 git）
    Groups/<GroupName>.asset          ← v2 分组（提交 git）
    PlayMode/…                        ← 已 gitignore（编辑器调试用，可再生）
    GlobalConfig/…                    ← v1 全局配置（提交 git）
    BuildConfig/Configs/…             ← v1 构建预设（提交 git）

Assets/StreamingAssets/<子目录>/      ← 产物（随包组 + 清单），按需提交或忽略
ServerData/<BuildTarget>/             ← 产物（远端组 + 清单），上传 CDN
QuarkAssetBuild/<BuildTarget>/        ← 中间产物，已 gitignore
Library/QuarkAsset/BuildReports/      ← 构建报告，不提交
```

清单是 v1 `QuarkManifest` 的超集，因此 v1 的 loader 可以直接消费 v2 产物。

> 以上配置全部位于包目录之外：QuarkAsset 以 UPM 包安装时 `Packages/...` 只读，编辑器新增/迁移的数据一律写到 `Assets/QuarkAssetData`。

---

## 5. 运行时接入

### 5.1 启动时检查并更新

```csharp
using Quark.V2;

var settings = QuarkV2UpdateSettings.CreateDefault();
settings.RemoteUrl = "https://cdn.example.com/quark/Android";
settings.AesKey = "";                     // 清单加密时必填
settings.MaxConcurrentDownloads = 3;
settings.RetryCount = 3;
settings.TimeoutSeconds = 30;
settings.VerifyLocalBundles = true;       // 本地 MD5 校验
settings.DeleteObsoleteBundles = true;

var updater = new QuarkV2UpdateManager(settings);
updater.OnCheckCompleted += plan =>
{
    if (plan == null) return;             // 检查失败，原因在 OnError
    Debug.Log(plan.GetSummary());         // 版本 / 待下载数量与体积
    if (plan.HasDownload) updater.StartUpdate();
    else StartGame();
};
updater.OnUpdateProgress += p => { /* p.CompletedCount / p.Progress */ };
updater.OnUpdateCompleted += r => { if (r.Success) StartGame(); };
updater.OnError += Debug.LogError;
updater.CheckForUpdates();
```

### 5.2 初始化加载器

```csharp
// 更新后的资源在 persistentDataPath/QuarkAsset
var root = Path.Combine(Application.persistentDataPath, QuarkConstant.SYSTEM_NAME);
QuarkResources.LaunchAssetBundleMode(root,
    () => StartGame(),
    err => Debug.LogError(err),
    aesKey, 0);

// 随包资源（未走热更）则指向 StreamingAssets 子目录
// QuarkResources.LaunchAssetBundleMode(Path.Combine(Application.streamingAssetsPath, "QuarkAsset"), ...);
```

### 5.3 加载资源

```csharp
// Address（v2 推荐）
var tex = QuarkResources.LoadAsset<Texture2D>("ui/icons/logo");

// 也兼容 v1 的三种写法
var audio = QuarkResources.LoadAsset<AudioClip>("MyAudio");
var text  = QuarkResources.LoadAsset<TextAsset>("MyText.json");
var prefab = QuarkResources.LoadAsset<GameObject>("Assets/Prefabs/MyPrefab.prefab");

QuarkResources.LoadAssetAsync<GameObject>("ui/pages/main", go => { /* ... */ });
QuarkResources.UnloadAsset("ui/icons/logo");
```

> Address 区分大小写，且不能包含 `[` `]`（引擎保留给子资源语法）。

---

## 6. 打包机 / Jenkins

### 6.1 命令

```powershell
Unity.exe -batchmode -nographics -quit -projectPath <project> `
  -executeMethod Quark.Editor.V2.QuarkAssetCI.Build `
  -logFile build.log `
  -quarkTarget Android -quarkVersion 1.0.5 `
  -quarkReportPath BuildReports/QuarkBuildReport.json
```

可用参数：

| 参数 | 说明 |
| --- | --- |
| `-quarkSettings <path>` | 配置资产路径（默认 `Assets/QuarkAssetData/QuarkAssetSettings.asset`） |
| `-quarkTarget <BuildTarget>` | 覆盖平台 |
| `-quarkVersion <x.y.z>` | 覆盖玩家可见版本 |
| `-quarkInternalVersion <n>` | 覆盖内部构建号 |
| `-quarkRemoteUrl <url>` | 覆盖远端加载地址 |
| `-quarkRemoteBuildPath <path>` | 覆盖远端产物目录 |
| `-quarkStreamingRelative <path>` | 覆盖 StreamingAssets 子目录 |
| `-quarkCompression <None\|LZMA\|LZ4\|LZ4HC>` | 覆盖压缩 |
| `-quarkClean <true\|false>` | 覆盖“构建前清空输出” |
| `-quarkReportPath <file>` | 复制构建报告到指定位置 |

命令行覆盖**不会写回**配置资产；要固定版本请改资产并提交。

### 6.2 退出码与日志标记

| 退出码 | 含义 | 日志标记 |
| --- | --- | --- |
| 0 | 成功 | `QUARK_BUILD_SUCCESS` |
| 1 | 配置缺失 / 参数非法 | `QUARK_BUILD_FAILED code=1` |
| 2 | 当前 Unity 未安装目标平台模块 | `code=2` |
| 3 | 构建校验或构建失败 | `code=3` |
| 4 | 未捕获异常 | `code=4` |

### 6.3 仓库内脚本

| 文件 | 用途 |
| --- | --- |
| [Tools/QuarkAssetBuild.ps1](Tools/QuarkAssetBuild.ps1) | Windows 一键打包（检查退出码 + 成功标记） |
| [Tools/QuarkAssetBuild.bat](Tools/QuarkAssetBuild.bat) | 参数透传包装 |
| [Tools/quark-build.sh](Tools/quark-build.sh) | Linux / macOS 代理机 |
| [Tools/Jenkinsfile](Tools/Jenkinsfile) | Jenkins 参数化流水线示例（归档产物与报告） |

本地示例：

```powershell
$env:UNITY_PATH = "D:\Unity\UnityApps\2019.4.16\Editor\Unity.exe"
./Tools/QuarkAssetBuild.ps1 -Target StandaloneWindows64 -Version 1.0.5
```

Jenkins 侧：checkout → 调 `Tools/QuarkAssetBuild.ps1`（传 `-Target/-Version/-RemoteUrl/-ReportPath`）→ 归档 `ServerData/`、`Assets/StreamingAssets/QuarkAsset/`、`BuildReports/`、`quark-build.log`。

---

## 7. 菜单与快捷入口

```
Window/QuarkAsset/V2
├─ QuarkAsset                     ← 主窗口
├─ Create Or Select Settings
└─ Build
   ├─ Build AssetBundles
   ├─ Open Local Output
   └─ Open Remote Output

Assets/QuarkAsset V2
└─ Add Selection To Group          ← Project 窗口右键
```

v1 的全部编辑器入口在 `Window/QuarkAsset/V1/...`，详见 [README_V1.md](README_V1.md)。

---

## 8. 常见问题

**拖不进右侧列表？**
先在左侧选中一个分组；一个都没选时会自动新建 `New Group`。拖拽时整块右栏会高亮，松开后 Console 会打印 `拖入 N 个资源到分组 X`。

**构建后窗口里的分组变空了？**
构建过程会让分组资产重新导入，窗口会自动重导入配置并恢复；若仍是空的，关闭窗口重开即可。

**Play Mode 选 Local Bundles 提示找不到 QuarkManifest.json？**
先在 Build 页签构建一次。该模式读的是 `StreamingAssets/<子目录>`。

**Remote Update 一直失败？**
确认 `Remote URL` 可访问（浏览器能打开 `<url>/QuarkManifest.json`）；本地调试可点 `Use Local Remote Output` 用 `file://`。清单加密时密钥必须与构建一致。

**更新成功后加载不到资源？**
确认 `LaunchAssetBundleMode` 指向的根目录与更新目录一致：默认是 `persistentDataPath/QuarkAsset`。

**Address 改了，代码里用哪个？**
用新的 Address。Address 在全清单唯一，且支持随意改名，不受资源路径变化影响。

**为什么构建产物里没有 `.manifest` 文件？**
v2 用 `QuarkManifest.json` 作为唯一清单，Unity 生成的 `.manifest` 会被清理。

**在 Project 里直接删除分组资产后，左侧还会残留吗？**
不会。删除回调会把配置里失效的分组引用清掉并刷新分组树；如果是误删，Ctrl+Z 撤销后分组资产会被自动接回配置。

**重命名/移动资源所在的文件夹后，条目会失效吗？**
不会。条目保存的是 GUID，路径只是按 GUID 解析出来的缓存；资源移动/改名会触发 `AssetPostprocessor` 让缓存失效并重新解析，
构建和校验都会用新路径。Address 不会自动改（与 Addressables 一致），需要路径式 Address 时用右键 `Simplify Addresses`。

**同一个资源能放两个组吗？**
不能。AssetBundle 构建不允许同一资源进两个包，v2 在拖入和构建前都会拦截。

**压缩方式能按组设置吗？**
不能。Unity 2019 的 `BuildAssetBundles` 压缩是整次构建级别的选项，按组拆多次构建会破坏跨组依赖。

---

更多设计细节、产物结构、校验流程与维护注意事项见 [Docs/QuarkAssetV2.md](Docs/QuarkAssetV2.md)。
