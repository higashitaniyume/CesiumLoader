# CesiumLoader 模组开发指南（AI Agent / 开发者参考）

> **强制规则**：以后开发、修改、移植、审查或打包任何模组（无论是内置模组还是工坊/第三方模组），都必须先载入并使用 `cesium-mod-dev` Skill（`npx skills add aspatoys/CesiumLoader` / [skills/cesium-mod-dev/SKILL.md](skills/cesium-mod-dev/SKILL.md)），严格遵守其 HybridCLR 红线、`apcsm` 工作流与发布自检清单。

本文面向使用 CesiumLoader 为《吉星派对 / Astral Party》开发第三方模组的开发者与 AI 编程助手（Agent）。阅读本文即可快速了解项目脚手架、HybridCLR 运行时红线、SDK 能力入口、离线模拟测试与实机非交互调试方法。

---

## 1. 运行环境与模组基本结构

- **目标运行时**：Unity IL2CPP + HybridCLR 热更解释器（Windows x64 / Android 通用托管模组）。模组工程必须面向 **`netstandard2.0`**。
- **入口约定**：
  - 公开静态方法 **`{ModId}.ModEntry.Main()`**（`ModId` 必须与 `.dll` 文件名及模组文件夹名一致）。
  - 在 `Main()` 中调用 `SdkManifest.ExportSidecar()` 并通过 `ModBase.Run(OnInit, tag: "...")` 或继承 `ModBase` 启动；`StartupGate` 会在游戏进入主界面或可玩场景就绪后立刻放行初始化，无需固定等待 30 秒。
- **磁盘布局**：
  - 启用模组位于 `<游戏目录>/AstralParty_ModLoader/mods/<ModId>/`，包含 `<ModId>.dll`、`<ModId>.pdb`、`<ModId>.json`（sidecar 元数据）、可选的 `config.json`、`data/`、`sounds/`。
  - 停用模组位于 `disabled_mods/<ModId>/`（启停状态以所在目录为准，不以 sidecar 中的 `enabled` 字段为准）。
- **元数据与平台声明**：在 `AssemblyInfo.cs` 中以程序集特性声明权威元数据：
  ```csharp
  using CesiumLoader.SDK.Manifests;

  [assembly: ModManifest("MyMod", "1.0.0", "YourName", "模组简介",
      Permissions = ModPermission.ReadGameState,
      SdkVersion = "5.3.2",
      Platforms = ModPlatform.Windows | ModPlatform.Android)]
  ```
  - 若模组仅支持桌面端（如依赖 Windows 窗口焦点或桌面热键），将 `Platforms` 设为 `ModPlatform.Windows`。

---

## 2. 标准 CLI 工作流（`apcsm`）

使用官方 CLI 工具 `apcsm` 完成脚手架、依赖同步、静态预检、部署、打包与实机观测：

```powershell
# 安装或更新全局 CLI（需要 .NET 10 SDK）
dotnet tool install -g apcsm
dotnet tool update -g apcsm
```

| 命令 | 用途 |
| --- | --- |
| `apcsm new <ModId> --author <名> --desc <简介>` | 生成完整模组项目（自动附带 `CesiumLoader.SDK.dll`/`.xml`、`CesiumLoader.Analyzers.dll`、`[ModConfigDefaults]` 示例与 CI 模板） |
| `apcsm refs [dir] [--tag <tag>] [--source <本地目录>]` | 拉取或刷新 SDK、分析器及 `refs/game/*.dll` 并校验 SHA-256（默认自动镜像回退） |
| `apcsm check [dir] [--json]` | 静态与配置一致性预检（HybridCLR 禁用 API、sidecar 版本、`config.json` `_comments` 与 `*Key` 命名）；Agent 优先带 `--json` |
| `apcsm sync [dir] [--verify]` | 从编译后的 `.dll` 自动同步 `<ModId>.json` sidecar，并离线调用 `[ModConfigDefaults]` / `*ConfigDocs.Apply` 同步 `config.json` 说明 |
| `apcsm build [dir] [-c Release] [--deploy]` | 构建模组并自动执行 `sync`；加 `--deploy` 一键部署到本机游戏目录（默认保留玩家已有的 `config.json`） |
| `apcsm package [dir] [-o dist] [--stable-alias]` | 按 sidecar 真实版本号打分发 zip（自动打入 `.dll`/`.pdb`/sidecar/`config.json`/`data/`/`sounds/` 并执行与 AstralParty.Toys 一致的预检） |
| `apcsm logs [--errors] [--mod <ModId>] [--json]` | 读取最近一次游戏启动会话的引导、行为与错误日志尾部 |
| `apcsm shell <命令> [--pid <pid>] [--json]` | 通过本机 Named Pipe 非交互式查询运行中的加载器状态或热改配置 |

---

## 3. HybridCLR 运行时红线（编码必守）

模组 `.csproj` 应始终挂载编译期分析器，让 IDE 与 `dotnet build` 直接拦截绝大多数运行时踩坑：

```xml
<ItemGroup>
  <Analyzer Include="refs\CesiumLoader.Analyzers.dll" Condition="Exists('refs\CesiumLoader.Analyzers.dll')" />
</ItemGroup>
```

### 3.1 禁止使用被 AOT 裁剪或运行期受限的 BCL 与 IO（`CESIUM001` / `CESIUM002` / `CESIUM007`）

HybridCLR 热更程序集只能调用游戏本体也保留的 AOT 成员。调用被裁剪成员会在**方法 JIT 时直接抛出 `TypeLoadException` / `MissingMethodException: MethodNotFind`，同方法内的 `try/catch` 无法捕获**，会直接中断模组入口或打断游戏调用链。

`CesiumLoader.Analyzers` 的 `CESIUM001` 已内置 3.3.0 / Unity 2022.3.62f3 的**全量 `netstandard 2.0` 双服裁剪并集（国服 ∪ 国际服：1,016 个整类裁剪 + 5,190 个成员/重载裁剪，自动保障 `CN ∩ INT` 双区服交集安全）**；`CESIUM007` 提示运行期受限或跨区服不兼容的 API（国服 `BnNewtonsoft.Json` vs 国际服 `FlowNewtonsoft.Json`、无托管 TLS、无 IL JIT、Android 裁剪差异等）。全量可用/不可用成员、双服差异与内置第三方库参考见 [docs/API-Compatibility-Overview.md](docs/API-Compatibility-Overview.md)、[docs/api-reference/cn-vs-int-diff.md](docs/api-reference/cn-vs-int-diff.md) 与 [docs/api-reference/README.md](docs/api-reference/README.md)。

| 禁止或受限写法 | 安全替代写法 |
| --- | --- |
| `HttpClient`、`WebClient`、`HttpWebRequest`、`ClientWebSocket`、`SslStream` | `UnityEngine.Networking.UnityWebRequest`（游戏已裁剪 `System.Net.Http` 与 `UnityEngine.TLSModule`） |
| `ZipArchive`、`ZipFile`、`ICSharpCode.SharpZipLib.Zip.*` | `System.IO.Compression.GZipStream` / `DeflateStream`（`SharpZipLib` 仅留 `Crc32`） |
| `FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`（`CESIUM002`） | 单参数 `File.ReadAllText(path)`、`File.WriteAllText(path, text)`、`File.AppendAllText(path, text)`、`File.ReadAllBytes(path)`、`Directory.GetFiles` |
| `Assembly.Location`、`AppDomain.CurrentDomain.BaseDirectory`、`AppContext.BaseDirectory` | `CesiumLoader.SDK.IO.Path`（或根命名空间门面 `SdkPath`）、`ModContext.Directory` |
| `Assembly.ManifestModule`、`EscapedCodeBase`、`CodeBase`、`GlobalAssemblyCache`、`GetExportedTypes()`、`DefinedTypes`、`ReflectionTypeLoadException.Types` | 避免访问；类型反射使用 `RuntimeAssemblyService.FindType` |
| 两参 `Assembly.GetType(name, throwOnError)` / `Type.GetType(name, throwOnError)` | 单参数 `GetType(name)` 或 `RuntimeAssemblyService.FindType(name)` |
| `EventInfo.AddEventHandler` / `RemoveEventHandler` | `GetMethod("add_.../remove_...").Invoke(...)` |
| `DateTimeOffset.ToUnixTime*` / `FromUnixTime*` / `Add*` | `DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond` 自行换算 |
| `System.Threading.Mutex`、`ConcurrentBag<T>`、`ConcurrentQueue<T>.TryPeek`、`System.Timers.Timer` | `lock`、`ConcurrentDictionary<K,V>`、`Queue<T>` + `lock`、`DateTime.UtcNow` |
| `System.Reflection.Emit.*`、`Expression<T>.Compile()`、`Decimal.Parse(string)` / 部分 `Decimal` 强转 | 静态委托/缓存反射；数值优先使用 `double`/`long` |
| `BnNewtonsoft.Json`（仅国服）/ `FlowNewtonsoft.Json`（仅国际服）、`Process` / `NetworkInterface` / `Version >= <=` / `Environment.OSVersion.Version`（国际服已裁剪） | 跨服 JSON 统一用 `CesiumJson`；打开外链用 `Application.OpenURL`；版本比较用 `Version.CompareTo` / `SdkVersion.Compare` |
| 任意托管 → 原生 `[DllImport]` / P/Invoke | 通过 SDK 服务（`SpeedHack`、`WindowFocus`、`AudioService`）或本地回环 UDP / 文件通道通信 |

> **泛型与补充元数据边界**：游戏为 17 个核心 AOT 程序集（`mscorlib`、`System`、`System.Core`、`UnityEngine.CoreModule`、`UniTask`、`Google.Protobuf.Runtime`、`DOTween`、`Cinemachine`、`EasySave3.Runtime`、`Unity.Addressables`、`Unity.ResourceManager`、`Unity.RenderPipelines.Core.Runtime`、`spine-*` 等，国服与国际服一致）加载了 HybridCLR 补充元数据，支持任意热更自定义 `struct` 泛型；其余未加载补充元数据的 AOT 程序集（如 `UnityEngine.UI`、`System.Xml`）仅支持引用类型共享泛型与已预编译 AOT 特化。

### 3.2 Unity ECall 隔离铁律（`CESIUM004`）

Unity 的引擎原生调用（`Time.*`、`Camera.*`、`Transform.*`、`Screen.*`、`Cursor.*`、`GameObject.*`、`Resources.*`、`Application.*`、`SceneManager.*`、`Object.Destroy` 等）是 `[MethodImpl(InternalCall)]`。在无 Unity 进程或早期生命周期中，失败同样发生在方法 JIT 阶段，同方法 `try/catch` 无效：

- 优先调用 SDK 已隔离好的服务（`CameraService`、`SceneService`、`InputService`、`EngineTime`、`UiService`、`WidgetService`、`FairyGuiHelper`）。
- 若必须直调 Unity ECall 且需要容错降级，将其放入单独的 `[MethodImpl(MethodImplOptions.NoInlining)]` 私有方法（不含 `try/catch`），再由外层方法 `try/catch` 调用（详见 [docs/SDK-UnityInterop.md](docs/SDK-UnityInterop.md)）。

### 3.3 变速环境下的真实计时、网络与后台线程限制

- **真实时间计时**：加载器变速引擎会缩放 `Stopwatch`、`Environment.TickCount` 与 `Time.time`。凡是需要按现实时间计算的冷却、UI 停留时长、轮询超时，一律使用 **`DateTime.UtcNow`**。
- **HTTP / HTTPS 网络请求**：热更侧没有可用的托管 TLS 栈与 `ClientWebSocket`；发起 HTTPS 请求必须使用 Unity 原生 `UnityEngine.Networking.UnityWebRequest`（`System.Net.Sockets` 仅用于本机回环 UDP）。
- **托管后台线程与退出清理**：IL2CPP 退出时 `il2cpp_shutdown()` 会无限等待所有已 attach 的托管线程结束（包括 `IsBackground = true`），且其线程终止通知（用户态 APC）仅在 `Thread.Sleep` / `WaitHandle` / `Monitor.Wait` 等可中断等待点触发。自建线程的模组必须：
  - 覆写 `ModBase.OnUnload()` 关闭套接字/句柄并置停止标志（SDK 会在 `Application.quitting` 时自动触发所有模组的 `OnUnload()`）；
  - 避免在循环中做无检查点的同步阻塞原生 I/O（如 `Socket.ReceiveFrom` / `UdpClient.Receive` 超时后直接重试），应改用非阻塞轮询或每轮经过 `Thread.Sleep`。

### 3.4 启动门、游戏状态、资源与性能红线

完整开发与审核清单见 [docs/MOD-REVIEW-CHECKLIST.md](docs/MOD-REVIEW-CHECKLIST.md)，编码与自检必须遵守以下核心约束：

- **尊重启动门与单例就绪态**：`ModBase.Run` 的 `delayMs` 为启动上限（默认 `30000`ms，游戏就绪即提前放行），不要传入极短超时绕过 `StartupGate`；访问延迟初始化的游戏单例（如 `SimpleSingletonProvider<T>`）前先检查 `.hasInstance`，避免在启动早期或场景卸载期强行新建悬空管理器。
- **遵守游戏对象与池化契约**：复用或借用游戏对象池、UI 节点、音频通道或渲染组件时，必须走原版标准归还/释放接口（例如 `EffectManager` 借出的对象须调 `ReleaseEffect()` 而非绕过清理直接硬 `Stop`），不得污染共享池内对象状态。
- **显式释放所有自建资源**：动态创建的原生资源（`Material`、`Texture2D`、`Mesh`、`RenderTexture`、`AudioClip` 等）、`DontDestroyOnLoad` 常驻对象、独立 UI、协程与句柄，须遵循“谁创建、谁追踪、谁销毁”，在替换、切场及 `ModBase.OnUnload()` 时显式清理；自愈/重试逻辑须设上限。
- **线程、性能与跨局重置**：`ModBase.OnUpdate()` 等生命周期回调已在主线程运行，勿再冗余调用 `MainThread.Post`；优先由 `OnSceneLoaded`/`OnSceneUnloaded` 和 `GameEvents` 驱动状态建立与跨局重置，避免高频全树遍历与无缓存反射。

---

## 4. SDK 核心能力与最佳实践

完整专题文档位于 `docs/` 目录：

| 主题 | 文档 | 核心类型 |
| --- | --- | --- |
| 开发与审核准则 | [docs/MOD-REVIEW-CHECKLIST.md](docs/MOD-REVIEW-CHECKLIST.md) | P0/P1/P2 分级审核清单、正反例与 AI 审核模板 |
| 总览与命名空间 | [docs/SDK-Overview.md](docs/SDK-Overview.md) | `CesiumLoader.SDK.*` |
| 生命周期与日志 | [docs/SDK-LifecycleAndLogging.md](docs/SDK-LifecycleAndLogging.md) | `ModBase`、`ModContext`、`SdkLog`、`StartupGate` |
| 配置与元数据 | [docs/SDK-ConfigAndMetadata.md](docs/SDK-ConfigAndMetadata.md) | `ModConfig`、`ConfigDoc`、`[ModConfigDefaults]`、`[ModManifest]` |
| 路径服务 | [docs/SDK-Paths.md](docs/SDK-Paths.md) | `SdkPath`、`CesiumLoader.SDK.IO.Path` |
| 对局事件 | [docs/SDK-Events.md](docs/SDK-Events.md) | `GameEvents`（32 个强类型事件 + `RawAction`） |
| 玩家、名称与操作 | [docs/SDK-PlayersAndNames.md](docs/SDK-PlayersAndNames.md) · [docs/SDK-Actions.md](docs/SDK-Actions.md) | `Players`、`Names`、`GameActions` |
| 网络 RPC 协作与拦截 | [docs/SDK-RpcGate.md](docs/SDK-RpcGate.md) | `RpcCallbackHub`、`RpcGate` |
| UI 与 FairyGUI | [docs/SDK-UI.md](docs/SDK-UI.md) | `UiService`、`WidgetService`、`FairyGuiHelper` |
| 场景、相机、输入、音频 | [docs/SDK-SceneAndCoroutines.md](docs/SDK-SceneAndCoroutines.md) · [docs/SDK-Camera.md](docs/SDK-Camera.md) · [docs/SDK-InputAndCursor.md](docs/SDK-InputAndCursor.md) · [docs/SDK-Audio.md](docs/SDK-Audio.md) | `SceneService`、`CoroutineService`、`CameraService`、`InputService`、`AudioService` |
| 变速、帧率与窗口置前 | [docs/SDK-SpeedHack.md](docs/SDK-SpeedHack.md) · [docs/SDK-FrameRate.md](docs/SDK-FrameRate.md) · [docs/SDK-WindowFocus.md](docs/SDK-WindowFocus.md) | `SpeedHack`、`UnityFrameRate`、`WindowFocus` |
| 诊断与反射 | [docs/SDK-Diagnostics.md](docs/SDK-Diagnostics.md) | `SdkDiagnostics`、`RuntimeAssemblyService` |
| 分析器与离线回放测试 | [docs/SDK-TestingAndAnalyzers.md](docs/SDK-TestingAndAnalyzers.md) | `CesiumLoader.Analyzers`（`CESIUM001`–`CESIUM007`）、`GameEventSimulator`、`ReplayFrameReader` |
| API 兼容性与全量成员清单 | [docs/API-Compatibility-Overview.md](docs/API-Compatibility-Overview.md) · [docs/api-reference/cn-vs-int-diff.md](docs/api-reference/cn-vs-int-diff.md) · [docs/api-reference/README.md](docs/api-reference/README.md) | `netstandard 2.0` 全量可用/不可用清单、国服 vs 国际服差异、42 个可用第三方库、40 个 Unity 模块 |

### 关键实践要点

1. **订阅事件与安全挂钩 RPC（`CESIUM003` / `CESIUM006`）**：
   - 优先订阅 `GameEvents` 强类型事件并调用一次 `GameEvents.StartAutoHook()`（SDK 会按需挂钩并在每场对局后自动重挂，无订阅者零开销）。
   - 未被封装的 1002 动作可通过 `GameEvents.RawAction` 获取（注意该事件在**网络线程**触发，操作 UI/Unity 需通过 `MainThread.Run(...)` 切回主线程）。
   - 需要监听或拦截其他下行 `*S2CRPC` 槽位时，统一使用 `RpcCallbackHub.Subscribe<TRpc, TModel>(...)` / `RpcCallbackHub.Intercept<TRpc, TModel>(...)`（释放返回值即卸载；切局自动重挂、礼让第三方旧模组且共享单层包装）。
   - **不要直接向任意 `*ServerCallBackAsync` 槽位赋值**，否则会与其他模组轮询抢占形成循环递归导致栈溢出（`RpcCallbackGuard` 会在运行期自动巡检冲突并在形成环路时熔断还原）。
2. **单源配置、热重载与 Toys 联动（`CESIUM005`）**：
   - 使用 `ModConfig`（`mods/<ModId>/config.json`），SDK 会自动轮询热重载并触发 `Config.Changed` / `OnConfigChanged()`；配置变更时应即时作用于当前状态（关闭开关时移除已生效 UI/效果，改参数时刷新当前展示）。
   - 用 `[ModConfigDefaults]` 静态方法配合 `ConfigDoc.Of("中文说明")` 声明默认值与配置说明（**必须包含简体中文 `zh-Hans`**，`zh-Hant`/`en`/`ja` 为可选），运行 `apcsm build` / `apcsm sync` 同步导出 `_comments`，使 AstralParty.Toys 配置界面清晰展示说明。
   - **快捷键配置项名称必须以 `Key` 结尾**（如 `toggleKey`、`focusKey`），否则 AstralParty.Toys 不会将其渲染为按键捕获控件。
   - **元数据一致**：`[assembly: ModManifest(...)]`、`<ModId>.json` sidecar 与 `ModBase.Name/Version/Author/Description` 须保持一致。
3. **UI 与防打字误触**：
   - 独立 HUD 覆盖层可使用 `WidgetService` + `WidgetScope`，配合 `ctx.RegisterCleanup(scope.Dispose)` 自动清理。
   - 游戏原生界面基于 **FairyGUI**（类型在 `AstralParty.Runtime.dll` 的 `FairyGUI` 命名空间内）。使用 `FairyGuiHelper`：
     - 响应自定义快捷键前先判断 `if (FairyGuiHelper.IsAnyTextInputFocused()) return;`，防止玩家在聊天/输入框打字时误触发快捷键；
     - 用 `FairyGuiHelper.FindByPath(...)`、`TryCreateFirstAvailable(...)` 查找或借用原生组件；
     - 用 `FairyGuiHelper.InspectTree(...)` 与 `InspectHovered()` 查看当前打开的窗口层级、组件名与资源包条目。

---

## 5. 离线测试与实机调试闭环

### 5.1 免开游戏的离线单元测试
- SDK 全部公开服务均支持脱离 Unity 降级，可将模组纯逻辑直接放进 `net10.0` xUnit 测试工程验证。
- 对局状态与事件处理测试可直接使用 `CesiumLoader.SDK.Testing`：
  - 在测试工程中引用 `CesiumLoader.SDK.dll` 及 `refs/game/` 下的 `AstralParty.Runtime.dll`、`Google.Protobuf.Runtime.dll`、`UnityEngine.CoreModule.dll`、`UniTask.dll`（均设 `<Private>true</Private>`）；
  - 通过 `GameEventSimulator.Reset()` 清空去重状态，调用 `GameEventSimulator.Feed(...)`、`FeedAction(...)` 或 `FeedReplay(...)` / `FeedReplayFile(...)` 将合成协议消息或真实 `.replay` 回放帧流喂给 `GameEvents`，在毫秒级单测内验证完整对局事件处理；
  - 构造 `party.model.Action.Data` 时使用三参 `ByteString.CopyFrom(bytes, 0, bytes.Length)` 以避免 `netstandard2.0` 重载冲突。

### 5.2 实机非交互观测（适用于 AI Agent 自查）
- **日志排查**：部署后运行 `apcsm logs --errors --mod <ModId> --json`，直接获取最新启动会话的引导日志、行为日志与 `mod-errors` 异常栈。
- **非交互 Debug Shell**：只要 `doorstop_config.json` 中 `debugShell=true`（即使关闭控制台黑框），即可执行：
  - `apcsm shell status --json`（查版本、运行状态与会话）
  - `apcsm shell mods --all --json`（查所有模组加载状态与失败原因）
  - `apcsm shell "set <ModId>.<key> <value>"`（运行期热改配置）

---

## 6. 游戏领域关键事实

- **程序集位置**：核心游戏逻辑、Protobuf 协议（`party.protocol` / `party.model`）、网络 RPC（`Core.Net`）与 `FairyGUI` 均位于 `AstralParty.Runtime.dll`。
- **服务器权威**：联机 PVP 与合作 PVE 均由远程服务器权威结算，模组只能做本地展示、信息聚合、资源替换或通过客户端合法路径发请求；`SinglePlayer.*` 为另一套独立本地玩法，切勿与联机对局逻辑混用。
- **界面术语**：面向玩家的 UI 与配置文案统一使用 **`Gold` = 星币**、**`Relic` = 筹码**、**`Lv/SupLv` = 升星**（避免写成“金币”“遗物”）。
- **手牌掩码**：`GameEvents.HandChanged` 中其他玩家的 `CardId` 可能为负数（服务端未知手牌掩码），不可直接拿负值去查卡牌配置表。
- **座位与单位区分**：玩家座位号须取 `BattlePlayerData.player.Slot`，勿用 `PlayerDatas` 遍历下标替代（PVE 怪物或未加载角色会导致偏移）；遍历时先区分英雄与怪物（`CharacterType` / `MonsterType`）。
- **游戏热更适配**：游戏热更后协议字段或枚举可能变动；执行 `apcsm refs --force` 刷新 `refs/game/` 并重新 `apcsm build`，确保模组与最新热更程序集二进制一致。
