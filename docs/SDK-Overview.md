# CesiumLoader SDK 概览

> Astral Party (Steam appid 2622000, Unity 2022.3.62f3 / 3.3.0+ IL2CPP + HybridCLR，兼容国服与国际服) 的 Mod SDK。
> 加载器把 mod DLL 注入 HybridCLR 解释器，SDK 提供与游戏类型强类型绑定的 API。

## 命名空间结构

SDK 类型全部位于 `CesiumLoader.SDK` 根命名空间之下的子命名空间中，按职责组织：

| 命名空间 | 主要类型 |
|---|---|
| `CesiumLoader.SDK.Mods` | `ModBase`、`ModHost`、`ModContext`、`IMod`、`StartupGate` |
| `CesiumLoader.SDK.Manifests` | `ModManifestAttribute`、`ModPermission`、`SdkManifest`、`SdkVersion` |
| `CesiumLoader.SDK.Configuration` | `ModConfig`、`SdkConfig`、`CesiumJson` |
| `CesiumLoader.SDK.Logging` | `SdkLog`、`ModLogger` |
| `CesiumLoader.SDK.Gameplay` | `GameEvents`、`ShopSettlement`、`ShopOffer`、`RelicOffer`、`GameCommands`、`BattlePhase`、`GameActions`、`Players`、`Names`、`ConfigReads`、`PredictActionPreDispatch` |
| `CesiumLoader.SDK.Networking` | `RpcCallbackHub`（下行 S2C 协作订阅/拦截）、`RpcGate`（上行 C2S 拦截），见 [SDK-RpcGate](SDK-RpcGate.md) |
| `CesiumLoader.SDK.Speed` | `SpeedHack` |
| `CesiumLoader.SDK.Windowing` | `WindowFocus` |
| `CesiumLoader.SDK.Cameras` | `CameraService`、`CameraState`、`FreeCameraMath` |
| `CesiumLoader.SDK.Scenes` | `SceneService` |
| `CesiumLoader.SDK.Inputs` | `InputService`、input backends |
| `CesiumLoader.SDK.Scheduling` | `CoroutineService`、`UpdateService` |
| `CesiumLoader.SDK.UserInterface` | `UiService`、`WidgetService`、`WidgetScope`、`FairyGuiHelper`、UI data types |
| `CesiumLoader.SDK.Events` | UI, scene, camera and update events |
| `CesiumLoader.SDK.Diagnostics` | diagnostic snapshots and collectors |
| `CesiumLoader.SDK.Engine` | Unity object, transform, time and frame-rate helpers |
| `CesiumLoader.SDK.Runtime` | main-thread and runtime assembly services |
| `CesiumLoader.SDK.Audio` | `AudioService`、`AudioEvents`、`AudioReplacementRule`、`WavUtility` |
| `CesiumLoader.SDK.IO` | `Path`、`Paths`（各级路径发现、模组与数据子路径拼接、安全文件操作） |
| `CesiumLoader.SDK.Internals` | loader-only implementation details |

> 根命名空间额外提供 `SdkPath` 门面类，方便在已有 `using System.IO;` 的代码中直接调用路径 API 而无类名冲突。其余 SDK 类型请按模块导入对应子命名空间。

## 架构

```
游戏进程
├── version.dll (薄代理, Doorstop 式: 转发系统 version.dll 的导出 + 加载下面的核心)
├── CesiumLoader.dll (加载器核心, 由代理在后台线程加载)
│   ├── 等 GameAssembly → il2cpp 运行时 → HybridCLR 热更 (AstralParty.Runtime)
│   ├── 变速引擎 speedhack: MinHook inline hook 4 个系统时间函数
│   ├── 窗口置前通道: 监听 mod 请求并调用 SetForegroundWindow
│   └── 原生加载 sdk\*.dll → mods\{ModId}\{ModId}.dll → 调用 {文件名}.ModEntry.Main()
└── CesiumLoader.SDK.dll (netstandard2.0, 供 mod 编译期引用)
    ├── ModBase      mod 生命周期基座
    ├── StartupGate  启动门 (游戏就绪即初始化, delayMs 只是上限)
    ├── GameEvents   32 个游戏事件 (RPC 回调按需 hook, 含商店成交/筹码刷新/血量击杀与带 sn 的 RawAction)
    ├── Players      玩家数据访问
    ├── Names        名字解析 (卡牌/筹码/技能/角色)
    ├── GameActions  向服务器发送操作 (投骰/移动/用牌/选人等)
    ├── SpeedHack    游戏变速 (本地 UDP / 文件通道, 加载器执行时间缩放)
    ├── WindowFocus  把游戏窗口切到前台 (本地 UDP 通道, 加载器执行激活)
    ├── ModConfig    mod 热重载配置 (mods\{ModId}\config.json) + CesiumJson
    ├── SdkLog       日志
    ├── ModManifest  mod 元数据声明
    └── SdkManifest  sidecar 导出 (供外部工具读取)
```

关键点：
- **编译期绑定**：SDK 直接引用游戏热更程序集类型（`GameLogic`、`party.model`、`party.protocol`、`Core.Net`、`Cysharp.Threading.Tasks`），mod 在编译时引用 SDK + 游戏热更 DLL。
- **XML 文档**：SDK 附带同名 `CesiumLoader.SDK.xml`，与 dll 放在同一目录，IDE 里悬停、补全和跳转都能看到类型与成员注释。
- **HybridCLR 适配**：加载器等 HybridCLR 热更就绪后才加载 mod，避免"热更程序集被替换导致类型过期"。
- **启动门**：游戏启动早期访问 `NetManager`/`UIManager` 等单例会触发崩溃，SDK 因此设了启动上限（默认 30 秒）。实际初始化在**游戏就绪的那一刻**发生——已经进入可玩场景且有面板打开——而不是固定等满 30 秒；上限只在判定不到就绪时兜底。

## 快速上手

### 1. 使用 CLI 创建项目（推荐）

安装 .NET 全局工具 `apcsm`（需 .NET 10 SDK）一键生成工程、SDK 引用与编译期静态分析器：

```powershell
dotnet tool install -g apcsm
apcsm new MyMod --author "YourName" --desc "我的第一个模组" --with-game-refs
```

也可手动创建 `netstandard2.0` C# 类库，引用 `CesiumLoader.SDK.dll`、`CesiumLoader.Analyzers.dll` 与 `refs\game\` 下的游戏热更 DLL：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <Analyzer Include="refs\CesiumLoader.Analyzers.dll" Condition="Exists('refs\CesiumLoader.Analyzers.dll')" />
    <Reference Include="CesiumLoader.SDK">
      <HintPath>refs\CesiumLoader.SDK.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="AstralParty.Runtime">
      <HintPath>refs\game\AstralParty.Runtime.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="UnityEngine.CoreModule">
      <HintPath>refs\game\UnityEngine.CoreModule.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>
</Project>
```

### 2. 入口

推荐使用 `ModBase` 面向对象生命周期，配合 `GameEvents.StartAutoHook()` 自动维护事件挂钩：

```csharp
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;

namespace MyMod
{
    public static class ModEntry
    {
        public static void Main()
        {
            SdkManifest.ExportSidecar();
            ModBase.Run(new MyModController(), tag: "MyMod");
        }
    }

    public sealed class MyModController : ModBase
    {
        public override void OnInitialize()
        {
            GameEvents.CardUsed += OnCardUsed;
            GameEvents.StartAutoHook();
        }

        public override void OnUnload()
        {
            GameEvents.CardUsed -= OnCardUsed;
        }

        private void OnCardUsed(long pid, int cardId, int remain)
        {
            Log.Info($"玩家 {pid} 出牌 {Names.Card(cardId)} 剩 {remain} 张");
        }
    }
}
```

### 3. 构建与部署

运行 `apcsm build --deploy` 自动构建、同步 sidecar / 配置注释并部署到本机游戏目录；手动部署时将 `<ModId>.dll`、`<ModId>.json`（及可选 `config.json`）放入游戏目录 `AstralParty_ModLoader\mods\<ModId>\`，重启游戏生效。

## 文档索引

| 文档 | 内容 |
|---|---|
| [SDK-LifecycleAndLogging.md](SDK-LifecycleAndLogging.md) | `ModBase` 面向对象生命周期 / `ModBase.Run` / `StartupGate` / `SdkLog` 日志分级 |
| [SDK-Events.md](SDK-Events.md) | `GameEvents` 32 个事件 + 商店成交/报价 + 筹码结果与刷新 + 血量击杀 + `downSn` + 战斗子阶段 + `StartAutoHook` |
| [SDK-PredictActionPreDispatch.md](SDK-PredictActionPreDispatch.md) | 1002 `PredictActionS2C` 本地前置派发与拦截边界 |
| [SDK-RpcGate.md](SDK-RpcGate.md) | 下行 S2C 协作中枢 `RpcCallbackHub` 与上行 C2S 拦截 `RpcGate` |
| [SDK-PlayersAndNames.md](SDK-PlayersAndNames.md) | `Players` 玩家数据 / `Names` 名字解析 / `ConfigReads` 配置表读取 |
| [SDK-Actions.md](SDK-Actions.md) | `GameActions` 投骰/移动/用牌/选择（⚠ 声明后可操作，工具/加载器会提示警告） |
| [SDK-UI.md](SDK-UI.md) | `UiService` 通知/窗口/覆盖层、`WidgetService` uGUI 控件与 `FairyGuiHelper` 原生界面辅助 |
| [SDK-InputAndCursor.md](SDK-InputAndCursor.md) | `InputService` 按键/鼠标读取、输入独占仲裁与光标安全操作 |
| [SDK-Camera.md](SDK-Camera.md) | `CameraService` 相机读写/快照还原、`CinemachineService` 与 `FreeCameraMath` |
| [SDK-SceneAndCoroutines.md](SDK-SceneAndCoroutines.md) | `SceneService` 场景查询/事件兜底与 `CoroutineService` 无 GameObject 协程 |
| [SDK-Audio.md](SDK-Audio.md) | `AudioService` 音频通道、BGM 覆盖、原生音效拦截替换与纯托管 WAV 解码 |
| [SDK-SpeedHack.md](SDK-SpeedHack.md) | `SpeedHack` 游戏变速（加载器内置功能，也可 mod 编程控制） |
| [SDK-FrameRate.md](SDK-FrameRate.md) | `UnityFrameRate` 帧率与垂直同步（运行时修改，不写游戏存档） |
| [SDK-WindowFocus.md](SDK-WindowFocus.md) | `WindowFocus` 把游戏窗口切到前台（本地 UDP 通道） |
| [SDK-CapabilitiesAndMetadata.md](SDK-CapabilitiesAndMetadata.md) | 能力声明（仅提示警告）/ sidecar 元数据 / 依赖解析 / 版本协商 |
| [SDK-ConfigAndMetadata.md](SDK-ConfigAndMetadata.md) | `ModConfig` 热重载配置 / `[ModConfigDefaults]` / `[ModManifest]` 元数据 |
| [SDK-Paths.md](SDK-Paths.md) | `SdkPath` / `Path` 路径服务（各级目录发现、子路径定位与安全文件操作） |
| [SDK-Diagnostics.md](SDK-Diagnostics.md) | 诊断快照采集器与 `RuntimeAssemblyService` 安全反射 |
| [SDK-UpdateCheck.md](SDK-UpdateCheck.md) | `UpdateCheck` 加载器更新检查结果（只读状态文件 / 请求重查 / 打开发布页） |
| [SDK-UnityInterop.md](SDK-UnityInterop.md) | Unity ECall 隔离铁律（`UnityCall` 与 `[MethodImpl(NoInlining)]`） |
| [SDK-TestingAndAnalyzers.md](SDK-TestingAndAnalyzers.md) | Roslyn 静态分析器（`CesiumLoader.Analyzers` `CESIUM001`–`CESIUM007`）、`[ModConfigDefaults]` 与 `GameEventSimulator` 离线回放模拟 |
| [API-Compatibility-Overview.md](API-Compatibility-Overview.md) | HybridCLR / AOT API 裁剪总览、17 个补充元数据程序集与替代方案速查 |
| [api-reference/cn-vs-int-diff.md](api-reference/cn-vs-int-diff.md) | **国际服（INT）与国服（CN）API 差异清单**（`BnNewtonsoft.Json` vs `FlowNewtonsoft.Json` 及多/少成员全量对照） |
| [api-reference/README.md](api-reference/README.md) | `netstandard 2.0` 全量可用/不可用成员、42 个可用第三方库与 40 个 Unity 模块独立参考清单 |

