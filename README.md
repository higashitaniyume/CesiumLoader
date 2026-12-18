<div align="center">

# CesiumLoader

## 感谢您选择并使用 CesiumLoader！

### 反馈问题与建议：企鹅群 **1132381330** ｜ [Discord](https://discord.gg/SZaYSwGX94) ｜ [Telegram](https://t.me/+w2DlSFq8qdg1NjRl)

**此仓库是游戏 《Astral Party》的模组加载器与开发 SDK**

原生引导 · 托管模组 · 事件 API · 开发工具

[![Release](https://img.shields.io/github/v/release/higashitaniyume/CesiumLoader?style=flat-square&label=release)](https://github.com/higashitaniyume/CesiumLoader/releases)
[![Release CI](https://img.shields.io/github/actions/workflow/status/higashitaniyume/CesiumLoader/release-modloader.yml?style=flat-square&label=Release%20CI)](https://github.com/higashitaniyume/CesiumLoader/actions/workflows/release-modloader.yml)
[![NuGet](https://img.shields.io/nuget/v/apcsm?style=flat-square&logo=nuget&label=apcsm)](https://www.nuget.org/packages/apcsm)
[![Loader License](https://img.shields.io/badge/loader-AGPL--3.0-555?style=flat-square)](LICENSE)
[![SDK License](https://img.shields.io/badge/SDK-MIT-555?style=flat-square)](loader/CesiumLoader.SDK/LICENSE)

![C++](https://img.shields.io/badge/C%2B%2B-00599C?style=flat-square&logo=cplusplus&logoColor=white)
![.NET Standard 2.0](https://img.shields.io/badge/.NET%20Standard-2.0-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![Unity](https://img.shields.io/badge/Unity-222?style=flat-square&logo=unity&logoColor=white)
![HybridCLR](https://img.shields.io/badge/HybridCLR-555?style=flat-square)
![MSVC v145](https://img.shields.io/badge/VS%202026-MSVC%20v145-555?style=flat-square)

[下载加载器](https://github.com/higashitaniyume/CesiumLoader/releases/latest) · [SDK 工具包](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-sdk-tools.zip) · [NuGet CLI](https://www.nuget.org/packages/apcsm) · [SDK 文档](docs/SDK-Overview.md) · [更新日志](CHANGELOG.md) · [安全策略](SECURITY.md) · [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys)

</div>

---

为 Astral Party 的 **Unity IL2CPP + HybridCLR** 运行环境提供模组加载、依赖解析、日志与变速能力。游戏启动时由薄代理 `version.dll` 引导：它只负责转发系统 `version.dll` 的导出，并在后台线程里加载同目录的**加载器核心 `CesiumLoader.dll`**（配置、变速、文件重定向、日志、模组编排都在核心里）。两个 DLL 必须成对安装且保持同目录。进入主界面或可玩场景且就绪后自动完成 SDK 与托管模组初始化（支持启动门快速就绪与兜底等待）。

目标环境：Windows x64，Astral Party（Steam App ID `2622000`，Unity 2022 / 3.3.0+）。版本变更见 [CHANGELOG](CHANGELOG.md) 与 [Release 记录](https://github.com/higashitaniyume/CesiumLoader/releases)。

## 安装

推荐通过配套桌面工具 [AstralParty.Toys](https://github.com/higashitaniyume/AstralParty.Toys) 安装、更新和配置：

```powershell
winget install Hiynet.AstralParty.Toys
```

手动安装：退出游戏，将 [cesium-loader.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-loader.zip) 解压到游戏主程序所在目录。默认卡牌皮肤可另行下载 [cesium-default-skins.zip](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-default-skins.zip)，同样解压到游戏目录。

```text
游戏目录/
├── version.dll                  薄代理：Doorstop 式劫持 + 转发系统 version.dll + 加载核心
├── CesiumLoader.dll             加载器核心：配置 / 变速 / 文件重定向 / 日志 / 模组编排
└── AstralParty_ModLoader/
    ├── doorstop_config.json     加载器配置
    ├── sdk/                    SDK 程序集
    ├── bootstrap/              托管引导程序
    ├── mods/{ModId}/           模组 DLL、元数据与配置
    ├── logs/                   每次启动独立的引导、行为与错误日志
    └── speed/                  变速控制文件通道
```

两个 DLL 必须同目录、成对更新：代理按**自身所在目录**加载核心。缺核心、核心过旧或 ABI 不匹配时游戏照常启动，只是模组不加载 —— 原因写在 `AstralParty_ModLoader/logs/proxy-*.log`。

新增模组解压至 `mods/`，保持 `{ModId}/{ModId}.dll` 布局；新增模组或修改加载器配置后重启游戏。模组自身的 `config.json` 在支持热重载的模组中保存后自动生效，具体见各模组文档。旧版 `winmm.dll` 加载器需先移除，避免重复引导。兼容旧版直接放在 `mods/` 根目录的 DLL。

## 内置模组

| 模组 | 功能 |
| --- | --- |
| AutoThanksMod | 队友治疗、给牌、转星币后自动感谢，结算逐人点赞 |
| ContentPatcherMod | 统一声明式资源补丁引擎：读取内容包目录，覆盖卡面与 UI 贴图、角色皮肤多页动作图集、`.usm` 动态视频、配表与多格式音频（支持登录/大厅提前加载与动态 BGM 状态切歌） |
| CombatOddsMod | 战斗胜率分析、头顶攻防数字与悬停详情，可选显示角色卡与玩家头顶的移速加成，怪物名字/血量旁显示技能 CD，梅加斯技能按钮上方显示轨道轰炸理论伤害（回放可见），标记与摩西精密技巧闪避显示，对局结束与场景切换时自动释放状态缓存 |
| FreeCameraMod | 滚轮沿视线缩放，`←`/`→` 绕观察点旋转地图，默认 `F1` 恢复视角；锁定镜头默认关闭，需手动设置 `autoFollow=false` |
| SpeedHackMod | 游戏内调整倍率，切换正常速度与上次倍率 |
| TurnClockMod | 变速时把自己的操作倒计时、选人界面、结算界面、房间等待与剧情自动播放按真实时间走，动画、战斗与其他玩家回合照常加速 |
| ActivityLogMod | 记录出牌、投骰、回合等行为并转发到控制台 |
| [ForkDirectionMod](mods/ForkDirectionMod/README.md) | PVE 岔路三个相邻地块按顺序显示红 A、黄 B、蓝 C 与地块 ID |
| [PveWaveForecastMod](mods/PveWaveForecastMod/README.md) | 在 PVE 地图上按回合显示任务波次的刷新内容与地块预告 |
| HideHudMod | 长按反引号键（Tab 上方）隐藏战斗 HUD，可改为按一下切换；手牌、怪物信息、头像与其他 HUD 可分别开关 |
| [TurnFocusMod](mods/TurnFocusMod/README.md) | 轮到自己回合、选择筹码、战斗出牌、攻击或防御、匹配成功，或开房后有人发准备消息时把游戏窗口切到前台，可选播放提示音 |
| [QuickChatPlusMod](mods/QuickChatPlusMod/README.md) | 战斗内快捷短语面板补入房间等待、结算与其他模式的既有短语，可按类别与模式开关 |
| [ChatDurationMod](mods/ChatDurationMod/README.md) | 战斗中的快捷消息与表情按真实时间停留（默认 15 秒），不受变速影响 |
| [HomeBottomBarMod](mods/HomeBottomBarMod/README.md) | 主页底栏隐藏公告，设置左移一位，最右侧增加退出按钮 |
| [UnlockFrameRateMod](mods/UnlockFrameRateMod/README.md) | 在游戏帧率列表追加 144/165/240/360/不限帧 选项，选中后由游戏自己应用 |
| [LanguageUnlockMod](mods/LanguageUnlockMod/README.md) | 国服（PC / 安卓国服）和安卓日服可切换简中 / 英文 / 日文 / 繁中，默认保留客户端原生语言 |
| [StarCoinShopMod](mods/StarCoinShopMod/README.md) | 主界面商城星币商店一键顺序购买全部商品，带可配置的冷却间隔与槽位开关 |
| [CharacterTransparencyMod](mods/CharacterTransparencyMod/README.md) | 按 H 使游戏中角色半透明化（默认 36% 不透明度），支持长按与点击切换 |
| [ShopRelicPeekMod](mods/ShopRelicPeekMod/README.md) | 在游戏右上角展示玩家进店卡牌与选筹码候选历史，显示角色名与刚刚/X秒前，按一至四楼红绿蓝黄排列 |
| [MapPeekMod](mods/MapPeekMod/README.md) | 选人阶段左上角显示本局地图名、模式、难度与人数，开赛后自动隐藏 |
| [PinnedRelicsMod](mods/PinnedRelicsMod/README.md) | 持有指定筹码后，在左侧玩家星币下方横排显示游戏原生图标，支持中文名自定义名单、大小与位置 |
| [PvePanelMod](mods/PvePanelMod/README.md) | PVE 对局合并面板：左栏头像/血量/星币/星级/技能冷却/buff，右栏波次与商店筹码，手牌抽屉与战斗胜率读数 |
| [AngelModeUnlockMod](mods/AngelModeUnlockMod/README.md) | 解除审核渠道对「天使模式」开关的封锁，恢复设置页开关并可固定开关状态 |
| [UpdateNoticeMod](mods/UpdateNoticeMod/README.md) | 加载器发现新版本时在游戏内弹面板：显示当前/最新版本、打开发布页、忽略此版本或稍后再看（模组自身不联网） |
| [FontMod](mods/FontMod/README.md) | 把游戏界面字体替换成系统已安装的字体，在 Toys「自定义 → 字体」里挑选，游戏内即时生效 |
| [ToysBadgeMod](mods/ToysBadgeMod/README.md) | 联机对局中通过房间服务识别同样使用 AstralParty.Toys 的玩家，在头像左侧固定显示圆形工具箱图标并支持悬停提示，默认复用 InMatchChatMod 的 ClientId |
| HubBridgeMod | 连接 AstralParty.Toys 组队大厅：房主开房自动捕获房间码与密码、队员一键进房、对局结束自动回传即时战报与回放 ID |
| GameStallDetectorMod | 监测游戏层软卡死（推送队列阻塞、上行 RPC 超时、局内状态停滞与未捕获异常），按进程隔离写入诊断日志（默认 `F9` 手动抓拍） |
| PlayerBehaviorMod | 在局内 Esc 界面提供玩家行为统计面板，内置出牌记录（支持按玩家筛选与卡牌效果预览），兼容正常对局、观战与回放 |

内置模组的 `config.json` 带简中、繁中、英文、日文配置说明，Toys 会按界面语言显示；第三方模组可按 [配置与元数据](docs/SDK-ConfigAndMetadata.md) 用 `ConfigDoc` 提供说明。


## 配置与运行

通过 Toys 编辑加载器与模组配置，或直接修改 `AstralParty_ModLoader/doorstop_config.json`。常用配置：

| 字段 | 用途 |
| --- | --- |
| `enabled` | 加载器总开关 |
| `consoleEnabled` / `consoleTopmost` | 控制台显示与置顶 |
| `debugShell` | CesiumLoader Debug Shell 的命令输入（默认开） |
| `forwardActivityLog` | 将模组行为日志转发到控制台（按 `DBG`/`INF`/`WRN`/`ERR` 级别着色） |
| `speedhackBaseSpeed` | 启动时的基础倍率，`1.0` 为正常速度 |
| `speedControlEnabled` | 允许通过文件通道调整倍率 |
| `windowControlEnabled` | 允许模组通过本地 UDP 把游戏窗口切到前台并播放提示音(WAV，每进程独立端口) |
| `profile` | 多 profile：把账号、存档、回放目录重定向到独立目录 |
| `profileWindowTitle` | 多 profile 时在游戏窗口标题后追加 profile 名（默认开），便于区分多开实例 |
| `logLevel` | SDK 与模组的日志级别：`inherit`（默认，沿用环境变量 `CESIUM_LOG_LEVEL`）、`Debug`、`Info`、`Warn`、`Error` 或 `Fatal` |
| `crashDumpEnabled` / `crashDumpFullMemory` | 访问冲突、栈溢出等致命原生异常时由预创建的独立栈专用线程在 `crash/` 写 `<会话>.dmp`、`.txt`、结构化 `.crash.json` 与原生飞行记录 `flight-<会话>.bin`，可直接用 Visual Studio 打开；后者连完整内存一起导出 |
| `nativeWatchdogEnabled` / `nativeWatchdogTimeoutSec` | 主线程停滞（游戏无响应）超过阈值时自动写 `crash/hang-<会话>.dmp`（采用线程周期增量判定避免帧率上限等待误报）；默认关 |
| `debugWaitForDebugger` / `debugWaitTimeoutSec` | 引导线程等待调试器附加后再继续（默认关），便于在游戏启动阶段下断点 |
| `updateCheckEnabled` | 每次启动游戏都在后台检查一次加载器新版本（默认开，没有时间冷却）。结果写入 `update/state.json`，控制台以绿色打一行 `[update]`，游戏内由 UpdateNoticeMod 提示；设为 `false` 就完全不联网查 |
| `updateCheckMirror` | 更新检查的镜像策略：`auto`（默认，优先经官方 CNB 镜像 `cnb.cool/aspatoys/CesiumLoader` 检查，失败后自动回退至 GitHub 直连与 `https://gh-proxy.com/`）、`cnb`（仅 CNB）、`off`（仅直连）或自定义镜像前缀 |
| `updateCheckTimeoutSec` | 单条请求超时（默认 8 秒，2–60） |

模组加载采用**启动门就绪判定**：进入主界面或可玩场景且稳定 1 秒后立刻完成初始化，告别旧版固定等待 30 秒；若特殊场景未触发判定，到达 30 秒上限后仍会兜底触发。如需恢复固定等待，可设置环境变量 `CESIUM_MOD_BOOT_GATE=0`。

**变速范围为 1–100 倍，建议不超过 3 倍。** 变速影响动画、演出、回合与网络超时；切换倍率时保持虚拟时间连续。默认 `Delete` 切换正常速度与上次倍率，`Alt` + `=` / `Alt` + `-` 调整倍率，热键可在 Toys 中修改。

Steam 绕过默认全部关闭（正常由 Steam 启动时不需要）；涉及多个独立开关，需要「不开 Steam 也能进游戏」时推荐通过 Toys 选择启动方式。

控制台窗口由加载器通过 `AllocConsole` 分配，始终由传统控制台承载：Windows 的默认终端应用设置只作用于控制台程序启动时创建的控制台，不会接管这里后分配的控制台。`consoleTopmost` 作用于这个控制台窗口。

## CesiumLoader Debug Shell

控制台窗口里可以直接输入命令查看环境、改配置、看日志（配置项 `debugShell`，默认开启；设为 `false` 则只显示日志）：

```text
cesium> ls TurnFocus
cesium> set TurnFocusMod.cooldownSeconds 2
cesium> set loader.speedhackBaseSpeed 3
cesium> dump 卡住了
cesium> update check
cesium> exit
```

配置键为 `loader.<字段>` 或 `<ModId>.<键>`，`ls` 列出全部可配置项，`get` / `set` 读写单个键，`help` 查看全部命令。`update` 查看最近一次更新检查的结论（版本、发布页、检查时间），`update check` 立刻重查，`update open` 用默认浏览器打开发布页。`dump` 会立即把当前所有线程栈写一份转储到 `crash\`（写入期间游戏停顿不到 1 秒），用于没有崩溃、也没有卡死时的现场取证。行编辑与常见 shell 一致：方向键移动光标、`Home` / `End`、`Delete`、`Ctrl+W`/`Ctrl+K`/`Ctrl+U` 删词删行，`Tab` 补全命令名与配置键。修改会立即写盘并保留文件原有格式。

启用 `debugShell` 时（即使 `consoleEnabled` 关闭），加载器同时提供仅限本机访问的 Named Pipe 通道 `\\.\pipe\cesium-shell-<pid>`，可通过 `apcsm shell` 或 MCP 工具非交互式查询状态与修改配置。

日志按启动会话分别保存，文件名包含时间与进程 ID；排障时保留对应会话的日志及同次构建的 DLL/PDB。

## 开发模组

模组开发工具支持通过 NuGet 全局安装（推荐），亦可直接使用随 [SDK 工具包](https://github.com/higashitaniyume/CesiumLoader/releases/latest/download/cesium-sdk-tools.zip) 分发的自包含 `cesium.exe`。SDK 工具包内含 SDK 程序集、XML 文档与符号、文档和示例。编译模组需本机安装 .NET SDK。

### 安装 CLI 工具（apcsm）

```powershell
# 通过 NuGet 全局安装或更新
dotnet tool install -g apcsm
dotnet tool update -g apcsm
```

### 脚手架与常用命令

```powershell
# 使用全局工具 apcsm（或自包含 cesium.exe）
apcsm new MyMod --author YourName --desc "My first mod"
apcsm refs MyMod                                  # 拉取/刷新 SDK、分析器与 refs/game/
apcsm build MyMod --deploy                        # 构建、自动同步 sidecar/config 并部署
apcsm check MyMod --json                          # 静态与配置一致性预检
apcsm package MyMod --stable-alias                # 打包分发 zip（含 DLL/PDB/sidecar/config/资源）
apcsm logs --errors                               # 读取最近一次会话的错误日志
apcsm shell status                                # 通过 Named Pipe 查询运行中的加载器状态
apcsm verify <mods_dir>
```

模组使用 `netstandard2.0`，以 `{ModId}.ModEntry.Main()` 为入口。脚手架自动附带 `CesiumLoader.SDK.dll`、XML 注释与 Roslyn 静态分析器 `CesiumLoader.Analyzers.dll`（编译期拦截被 HybridCLR AOT 裁剪的 BCL/IO 调用、直接覆写下行 RPC 回调、同方法 ECall try/catch 与快捷键命名问题，并引导使用 `RpcCallbackHub` 无冲突订阅），并默认生成模组级 `AGENTS.md` 与 GitHub Actions 发布模板。

SDK 提供生命周期、游戏事件、玩家数据、相机、输入、UI、场景、协程、诊断、帧率与游戏操作 API。加载器依据元数据检查 SDK 版本与依赖，并按依赖顺序加载；单个模组失败会记录日志，不中断其他模组。能力声明用于展示提示，不限制 API 调用。

**HybridCLR 热更侧受 AOT 裁剪约束，无法任意使用 P/Invoke 或完整 .NET BCL。** 开发前请阅读 Unity 调用说明（[SDK-UnityInterop](docs/SDK-UnityInterop.md)）。

| 文档 | 内容 |
| --- | --- |
| [SDK 概览](docs/SDK-Overview.md) · [生命周期与日志](docs/SDK-LifecycleAndLogging.md) | 开始开发、初始化与清理 |
| [配置与元数据](docs/SDK-ConfigAndMetadata.md) · [路径服务](docs/SDK-Paths.md) · [能力声明](docs/SDK-CapabilitiesAndMetadata.md) | 配置、路径定位、版本、依赖与能力描述 |
| [事件](docs/SDK-Events.md) · [玩家与名字](docs/SDK-PlayersAndNames.md) | 对局事件与数据查询 |
| [相机](docs/SDK-Camera.md) · [输入与光标](docs/SDK-InputAndCursor.md) · [UI](docs/SDK-UI.md) | 交互与覆盖层 |
| [场景与协程](docs/SDK-SceneAndCoroutines.md) · [变速](docs/SDK-SpeedHack.md) · [帧率](docs/SDK-FrameRate.md) | 场景、调度、时间与画面帧率控制 |
| [窗口焦点](docs/SDK-WindowFocus.md) | 把游戏窗口切到前台并播放提示音的本地 UDP 通道 |
| [操作](docs/SDK-Actions.md) · [诊断](docs/SDK-Diagnostics.md) | 游戏指令与排障 |
| [Unity 调用与 ECall 隔离](docs/SDK-UnityInterop.md) | 运行时兼容要求 |
| [静态分析器与离线回放测试](docs/SDK-TestingAndAnalyzers.md) | `CesiumLoader.Analyzers`、`[ModConfigDefaults]` 与 `GameEventSimulator` |

## 构建与发布

加载器控制台标题包含版本与 Git 短哈希，例如 `CesiumLoader v4.5.0 (a1b2c3d4) Console`；Debug Shell 使用相同版本标识。源码有未提交更改时哈希附带 `-dirty`，无 Git 元数据的源码包构建显示 `unknown`。

需要 Visual Studio 2026（MSVC v145 工具链）、Windows 10/11 SDK 与 .NET SDK 8 或更高版本。在本仓库根目录、VS 2026 开发者终端中执行：

```powershell
dotnet restore CesiumLoader.slnx
MSBuild CesiumLoader.slnx /p:Configuration=Release /p:Platform=x64
dotnet test tests/CesiumLoader.SDK.Tests/CesiumLoader.SDK.Tests.csproj -c Release
dotnet test tests/TurnFocusMod.Tests/TurnFocusMod.Tests.csproj -c Release
pwsh -NoProfile -File tools/package-modloader.ps1
```

| 目录 | 职责 |
| --- | --- |
| `loader/` | C++ 原生加载器、C# Bootstrap 与 SDK |
| `mods/` | 内置模组 |
| `tools/` | CLI、打包与部署脚本 |
| `tests/` | 单元测试与原生控制通道测试 |
| `refs/game/` | 编译期引用的游戏程序集（随仓库提供，见 [说明](refs/game/README.md)） |
| `dist/modloader/` | 打包时生成的分发布局；其中的程序集不入库 |
| `third_party/` | 随仓库提供的第三方依赖 |

仓库自带全部构建输入：SDK、内置模组与测试在编译期需要的游戏程序集放在 `refs/game/`，因此 `git clone` 之后无需本地提取目录、也无需任何预编译产物即可构建。游戏更新后运行 `tools/fetch-game-refs.ps1` 可整组刷新这些程序集。

发布由 `modloader-<版本>` 标签触发。CI 从源码构建原生加载器、Bootstrap、SDK、全部内置模组与 CLI，运行测试，再用 `tools/stage-modloader-dist.ps1` 组装 `dist/modloader/` 分发布局并打包；内置清单统一读取 `tools/builtin-mods.json`。`tools/package-modloader.ps1` 复刻同一套步骤，打 tag 前可先在本地验证。

Release 提供加载器包、SDK 工具包及独立默认皮肤包，加载器与工具包均有版本化名称和固定下载名称。加载器另外提供一个 **Debug 版包**（`cesium-loader-debug.zip` / `cesium-loader-debug-<版本>.zip`）：布局与正式包相同，`version.dll` / `version.pdb` / `CesiumLoader.dll` / `CesiumLoader.pdb` 换成 Debug 构建，并带一份用 Debug 哈希生成的 `cesium-loader.json`（`channel: debug`），因此可以直接用 AstralParty.Toys 的「导入发布包」安装，也可以手动解压覆盖。它依赖 Visual C++ 调试运行时（装 Visual Studio 的机器才有），普通玩家请用正式包。**先发布 CesiumLoader，再发布 Toys**，确保 Toys 内嵌最新加载器。

## 许可

Copyright © 2026 Yume Higashitani。

- 加载器、Bootstrap、内置模组与工具的原创代码采用 [GNU AGPL-3.0](LICENSE)。
- `loader/CesiumLoader.SDK/` 中的 SDK 采用 [MIT License](loader/CesiumLoader.SDK/LICENSE)。第三方模组仅引用 SDK 时，可自行选择开源或闭源及分发协议；复制 AGPL 代码仍需遵守其条款。
- SDK 工具包中的其他组件及随仓库分发的第三方库，各自遵循其许可证。
- 加载器发布包内附 `CesiumLoader-NOTICE.txt`（版权、许可与免责声明）与 `CesiumLoader-LICENSE.txt`（AGPL-3.0 全文），游戏 exe 目录与 `AstralParty_ModLoader` 各一份。

软件按许可证约定提供，不附带担保。如需私密报告安全漏洞，请参阅 [安全策略（SECURITY.md）](SECURITY.md)。
