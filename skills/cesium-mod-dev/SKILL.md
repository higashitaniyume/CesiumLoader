---
name: cesium-mod-dev
description: Develop, debug, test, package, and prepare Astral Party (吉星派对) mods for CesiumLoader (Unity 2022.3 IL2CPP + HybridCLR, netstandard2.0) using the apcsm CLI, CesiumLoader.SDK, and CesiumLoader.Analyzers, and prepare releases for the CesiumLoader Mod Market (https://forge.hiynet.com). Use whenever the user asks to create, edit, port, fix, review, or package an Astral Party / CesiumLoader mod.
---

# CesiumLoader Mod Development Skill（吉星派对模组开发）

面向《吉星派对 / Astral Party》（Unity 2022.3.62f3 IL2CPP + HybridCLR）的第三方模组开发工作流。模组以 `netstandard2.0` 编译，通过 `CesiumLoader.SDK` 与游戏绑定，并在编译期由 `CesiumLoader.Analyzers`（`CESIUM001`–`CESIUM007`）拦截 HybridCLR 运行时踩坑。

- **模组市场与发布平台**：[https://forge.hiynet.com](https://forge.hiynet.com)
- **审核与合规准则**：[https://forge.hiynet.com/guidelines](https://forge.hiynet.com/guidelines)
- **官方仓库（GitHub / CNB 镜像）**：
  - GitHub：`https://github.com/higashitaniyume/CesiumLoader`
  - CNB 镜像：`https://cnb.cool/aspatoys/CesiumLoader`

---

## 1. 标准开发工作流（`apcsm` CLI）

优先使用官方 CLI 工具 `apcsm` 完成脚手架、依赖拉取、预检、构建、部署与打包（需本机安装 .NET 10 SDK）：

```powershell
# 1. 安装或更新 CLI（若尚未安装）
dotnet tool install -g apcsm
dotnet tool update -g apcsm

# 2. 创建新模组（自动生成 csproj、Analyzer、ModEntry、AssemblyInfo、sidecar、config、AGENTS.md 与 CI）
apcsm new <ModId> --author "<作者名>" --desc "<模组简介>" --with-game-refs
cd <ModId>

# 3. 若已有项目缺少或需刷新游戏热更引用（refs/game/ 与 refs/CesiumLoader.*）
apcsm refs

# 4. 静态预检 + 编译 + 自动同步 <ModId>.json 与 config.json 多语言注释
apcsm build -c Release
apcsm check --json

# 5. 部署到本机游戏目录实机验证（保留玩家已有 config.json）
apcsm build -c Release --deploy

# 6. 非交互观测实机日志与运行状态
apcsm logs --errors --mod <ModId> --json
apcsm shell status --json
apcsm shell mods --all --json

# 7. 打分发 zip（供上传模组市场）
apcsm package -c Release -o dist --stable-alias
```

> 模组 ID（`<ModId>`）必须是合法 C# 标识符（字母或下划线开头，仅含字母/数字/下划线），且 `.dll` 名、文件夹名、命名空间入口 `{ModId}.ModEntry.Main()` 与 `<ModId>.json` 中的 `id` 必须完全一致。

---

## 2. 必须遵守的架构与 HybridCLR 红线

详细速查见 [references/hybridclr-api-cheatsheet.md](references/hybridclr-api-cheatsheet.md)。编码时确保 `dotnet build` 与 `apcsm check` 均为 **0 错误**：

1. **目标框架与元数据一致**：
   - `.csproj` 必须面向 `netstandard2.0` 并挂载 `refs\CesiumLoader.Analyzers.dll`。
   - 权威元数据写在 `AssemblyInfo.cs` 的 `[assembly: ModManifest(...)]`；仅在纯桌面特性（如 Windows 窗口焦点、无触屏入口的纯键鼠热键）时设 `Platforms = ModPlatform.Windows`，否则声明 `ModPlatform.Windows | ModPlatform.Android`。
   - 权限声明（`Permissions = ModPermission....`）必须如实匹配实际能力，严禁隐瞒敏感权限（`GameActions`、`SpeedHack`、`ModifyGameState`、`Network`、`InterceptOutgoingRpc`）。
2. **禁止被 AOT 裁剪或受限的 BCL / IO API（`CESIUM001` / `CESIUM002` / `CESIUM007`）**：
   - HybridCLR 调用被 AOT 裁剪的成员会在 **JIT / 解释器转换阶段**抛出 `TypeLoadException` / `MissingMethodException: MethodNotFind`，**同方法内的 `try/catch` 无法捕获**。
   - **禁止**：`HttpClient`、`WebClient`、`UdpClient`、`ZipArchive`、`ZipFile`、`System.Reflection.Emit.*`、`System.Threading.Mutex`、`ConcurrentBag<T>`、`System.Timers.Timer`、`FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`、`Assembly.ManifestModule`/`Location`/`CodeBase`/`GetExportedTypes`/`DefinedTypes`、两参 `Assembly.GetType(string, bool)`、`ReflectionTypeLoadException.Types`、`AppDomain.BaseDirectory`、`AppContext.BaseDirectory`、`DateTimeOffset.To/FromUnixTime*`、`EventInfo.Add/RemoveEventHandler`、任意 `[DllImport]` P/Invoke；**国际服额外裁剪** `Process`/`ProcessStartInfo`、`NetworkInterface`、`Version >= / <=`、`Environment.OSVersion.Version`（均已纳入 `CESIUM001` 双服交集拦截）。
   - **避免运行期受限或单区服专属 API（`CESIUM007`）**：`BnNewtonsoft.Json`（仅国服存在）与 `FlowNewtonsoft.Json`（仅国际服存在，互不兼容）、`ClientWebSocket`、`SslStream`、`WebRequest.Create`（游戏已裁剪 `UnityEngine.TLSModule`）、`Expression<T>.Compile()`（无 IL JIT）、`Assembly.LoadFrom`/`LoadFile`、`(int)decimal`（Android 裁剪）。
   - **安全替代**：HTTPS 一律用 `UnityEngine.Networking.UnityWebRequest`；跨区服 JSON 一律用 `CesiumLoader.SDK.Configuration.CesiumJson`；文件读写一律用单参数 `File.ReadAllText`/`WriteAllText`/`AppendAllText`/`ReadAllBytes`/`WriteAllBytes`；路径用 `CesiumLoader.SDK.IO.Path`（`SdkPath`）或 `ModContext.Directory`；版本比较用 `Version.CompareTo` / `SdkVersion.Compare`；打开外链用 `UnityEngine.Application.OpenURL`；压缩流用 `GZipStream`/`DeflateStream`（注：`ICSharpCode.SharpZipLib` 仅留 `Crc32`）；本机回环通信用原生 `System.Net.Sockets.Socket`。
3. **HybridCLR 补充元数据泛型边界**：
   - 仅 17 个核心 AOT 程序集（`mscorlib`、`System`、`System.Core`、`UnityEngine.CoreModule`、`UniTask`、`Google.Protobuf.Runtime`、`DOTween`、`Cinemachine`、`EasySave3.Runtime`、`Unity.Addressables`、`Unity.ResourceManager`、`Unity.RenderPipelines.Core.Runtime`、`spine-*` 等，国服与国际服一致）加载了补充元数据，支持任意热更自定义 `struct` 泛型实参；其余未加载补充元数据的 AOT 程序集（如 `UnityEngine.UI`、`System.Xml`）仅支持引用类型共享泛型与已有 AOT 预编译特化。
4. **Unity ECall 隔离（`CESIUM004`）**：
   - 优先使用 SDK 封装（`CameraService`、`SceneService`、`InputService`、`UnityFrameRate`、`UiService`、`WidgetService`、`FairyGuiHelper`、`AudioService`）。
   - 必须直调 Unity `[MethodImpl(InternalCall)]` 且需容错时，拆入独立的 `[MethodImpl(MethodImplOptions.NoInlining)]` 私有方法（内部不含 `try/catch`），由外层 `try/catch` 调用。
5. **RPC 回调协作（`CESIUM003` / `CESIUM006`）**：
   - 禁止直接覆写 `GameEvents` 已接管的 20 个 `*ServerCallBackAsync` 槽位，改用 `GameEvents` 强类型事件并调用 `GameEvents.StartAutoHook()`。
   - 监听其他下行 `*S2CRPC` 槽位时使用 `RpcCallbackHub.Subscribe<TRpc, TModel>` / `Intercept<TRpc, TModel>`，切勿直接覆盖回调属性。
6. **配置、热重载、真实计时与资源清理（`CESIUM005`）**：
   - 使用 `[ModConfigDefaults]` + `ConfigDoc.Of("简体中文说明", ...)`（**必须提供简体中文 `zh-Hans`**），快捷键配置键名**必须以 `Key` 结尾**；覆写 `OnConfigChanged()` 让改配置即时生效（关闭开关时撤销效果/UI）。
   - 现实时间冷却/轮询一律使用 `DateTime.UtcNow`（变速会缩放 `Time.time`/`Stopwatch`/`Environment.TickCount`）。
   - 快捷键触发前检查 `if (FairyGuiHelper.IsAnyTextInputFocused()) return;` 防止打字误触。
   - 谁创建、谁追踪、谁销毁：动态创建的 `Material`/`Texture2D`/`Mesh`/`DontDestroyOnLoad`/FairyGUI 面板/事件订阅/后台线程，必须在切场与 `ModBase.OnUnload()`（或 `Context.RegisterCleanup`）中显式释放；后台线程循环须经 `Thread.Sleep` 可中断等待点，防止退出时卡死 `il2cpp_shutdown()`。
7. **游戏领域约定**：
   - 术语统一：`Gold` = **星币**、`Relic` = **筹码**、`Lv/SupLv` = **升星**。
   - `GameEvents.HandChanged` 中他人的 `CardId` 可能为负数（未知手牌掩码），不可直接查表。
   - 座位号以 `BattlePlayerData.player.Slot` 为准，勿用列表下标；区分英雄与怪物（`CharacterType` / `MonsterType`）；不将联机对局与 `SinglePlayer.*` 混用。
   - 严禁反作弊/公平性违规、窃密/未声明联网、减速器等损害他人体验的功能。

---

## 3. SDK 与参考文档导航

- **本 Skill 随附离线速查**：
  - SDK 常用入口与代码模板：[references/sdk-quick-ref.md](references/sdk-quick-ref.md)
  - HybridCLR 裁剪与替代速查：[references/hybridclr-api-cheatsheet.md](references/hybridclr-api-cheatsheet.md)
  - 模组市场发布前自检清单：[references/forge-publish-checklist.md](references/forge-publish-checklist.md)
- **在线全量参考（按需查询具体重载或第三方库成员）**：
  - API 兼容性总览：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/API-Compatibility-Overview.md`
    （CNB 镜像：`https://cnb.cool/aspatoys/CesiumLoader/-/blob/master/docs/API-Compatibility-Overview.md`）
  - 国际服（INT）与国服（CN）API 裁剪差异清单：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/cn-vs-int-diff.md`
  - `netstandard 2.0` 全量可用成员（国服 1,417 类 / 12,893 成员；双服交集 1,397 类 / 12,741 成员）：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/netstandard20-usable.md`
  - `netstandard 2.0` 全量被裁剪成员：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/netstandard20-stripped.md`
  - 游戏内置 42 个可用第三方库全量 API：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/third-party-libraries-usable.md`
  - 40 个存活与 29 个被裁剪 `UnityEngine` 模块全量 API：`https://github.com/higashitaniyume/CesiumLoader/blob/master/docs/api-reference/unity-modules-usable-and-stripped.md`
  - 审核准则原文：`https://forge.hiynet.com/guidelines`

---

## 4. 离线验证、打包与发布到模组市场

1. **离线单元测试**：核心逻辑尽量拆为纯 C# 类，在 `net10.0` xUnit 测试工程中直接验证；涉及对局事件时引入 `CesiumLoader.SDK.Testing` 的 `GameEventSimulator` + `ReplayFrameReader`（测试工程引用 `AstralParty.Runtime.dll`、`Google.Protobuf.Runtime.dll`、`UnityEngine.CoreModule.dll`、`UniTask.dll` 且 `<Private>true</Private>`）。
2. **构建与预检**：
   ```powershell
   apcsm build -c Release
   apcsm check --json
   apcsm package -c Release -o dist --stable-alias
   ```
   核对 [references/forge-publish-checklist.md](references/forge-publish-checklist.md) 全部 P0/P1 项通过。
3. **收尾提醒用户上传模组市场**：
   完成开发、校验与打包后，务必在最终回复中向用户提示：
   - 成品压缩包路径（`dist/<ModId>-<Version>.zip`）；
   - 前往 **CesiumLoader 模组市场（`https://forge.hiynet.com`）** 注册/登录并投稿发布功能模组；
   - 投稿前确认已阅读审核准则（`https://forge.hiynet.com/guidelines`），如模组联网需在简介明示联网域名与用途并提供关闭开关。
