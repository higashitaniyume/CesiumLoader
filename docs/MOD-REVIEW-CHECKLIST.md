# CesiumLoader 模组开发与审核准则

本文是《吉星派对 / Astral Party》CesiumLoader 第三方模组的通用开发规范与审核标准，涵盖 UI/HUD、视效/材质、音频/媒体、数据统计、交互增强、联机工具等各类模组，适用于：

- **模组开发者与 AI 编程助手**：编写、重构与自检模组时的工程准绳；
- **模组审核者与 AI 审核助手**：审核源码仓库或分发压缩包（`.zip`）时的统一核查清单。

> 静态红线由 `CesiumLoader.Analyzers` 与 `apcsm check` 自动拦截；安全性、生命周期完整性、资源管理、性能与领域逻辑按本文逐项核查。

---

## 一、审核分级定义

| 等级 | 含义 | 处理结论 |
| --- | --- | --- |
| **P0 阻断项** | 安全/隐私违规、必然崩溃/卡死/无限重试死循环、破坏游戏对象池或核心状态、原生/常驻资源持续泄漏、二进制 ABI 不兼容 | **不予通过**，必须修复后重提 |
| **P1 重要问题** | 启动/切场竞态、跨局状态污染、配置热重载无效、数据语义错位、明显的主线程性能或 GC 抖动、交互冲突 | **强烈建议修复**，高概率引发异常或严重影响体验 |
| **P2 规范建议** | 元数据/版本号不一致、计时或术语不规范、调试死代码未清理、可维护性与可观测性欠佳 | **建议整改**，不影响基本运行但应保持整洁 |

---

## 二、安全与合规（P0）

1. **网络行为透明与隐私保护**
   - 禁止未向用户明确说明的网络外联、遥测上报、远程拉取或动态执行未审计代码。
   - 禁止读取、记录、展示或外传玩家凭据、登录 Token、`account.auth`/`account.key`、房间观战码（`watchCode`）等任何敏感数据。
2. **系统边界与执行安全**
   - 禁止任意 `[DllImport]` / 原生 P/Invoke（热更程序集缺少 Managed2Native thunk）。
   - 禁止越权读写模组目录及用户明确授权路径之外的本地文件，禁止修改系统设置、注册表或游戏核心可执行文件。
3. **联机公平性与协议边界**
   - 联机 PVP / PVE 由服务器权威结算，禁止篡改网络协议、伪造非法上行请求或破坏游戏公平性。
   - 禁止直接覆写 `GameEvents` 已接管的 `*ServerCallBackAsync` 回调槽位（`CESIUM003`，会导致递归包装链与栈溢出）。
4. **最小权限原则**
   - `[assembly: ModManifest(..., Permissions = ...)]` 与 `<ModId>.json` 中的权限声明须与实际行为一致，仅申请必要权限。

---

## 三、运行时与二进制兼容性（P0）

1. **框架与版本 ABI 一致**
   - 模组必须面向 `netstandard2.0` 编译。
   - 模组引用的游戏热更程序集（`AstralParty.Runtime`）、引擎模块（`UnityEngine.*`、`UniTask`、`Google.Protobuf.Runtime`）与 `CesiumLoader.SDK` 的类型及成员签名须与目标游戏版本兼容。
2. **禁止使用被 HybridCLR AOT 裁剪的 API（`CESIUM001` / `CESIUM002`）**
   - 禁止被裁剪的 IO 与反射/BCL 成员：`FileStream`、`StreamReader`、`StreamWriter`、`FileInfo`、`DirectoryInfo`、`File.Open*/Create*/AppendText`、`Assembly.Location`/`ManifestModule`/`CodeBase`/`EscapedCodeBase`/`GetExportedTypes()`、`AppDomain.CurrentDomain.BaseDirectory`、`AppContext.BaseDirectory`、多参 `Type.GetType` / `Assembly.GetType`、`DateTimeOffset.ToUnixTime*`、`ManualResetEventSlim.Wait`、`Volatile.Read/Write`、`Monitor.TryEnter`、`EventInfo.AddEventHandler/RemoveEventHandler` 等。
   - 安全替代：使用 `File.ReadAllText`/`WriteAllText`/`AppendAllText`/`ReadAllBytes`、`CesiumLoader.SDK.IO.Path`（`SdkPath`）、`ModContext.Directory`、`RuntimeAssemblyService.FindType`、`DateTime.UtcNow.Ticks`。
3. **Unity 原生互操作隔离（`CESIUM004`）**
   - 优先使用 SDK 提供的安全封装服务（`CameraService`、`SceneService`、`InputService`、`EngineTime`、`UiService`、`WidgetService`、`FairyGuiHelper`、`AudioService` 等）。
   - 若直调 Unity ECall 且需要容错降级，须拆分到独立的 `[MethodImpl(MethodImplOptions.NoInlining)]` 方法，再由外层 `try/catch` 调用。
4. **网络协议栈与后台线程退出安全**
   - HTTP / HTTPS 请求必须使用 `UnityEngine.Networking.UnityWebRequest`（热更侧无可用托管 TLS 栈与 `ClientWebSocket`）。
   - 自建后台线程必须覆写 `ModBase.OnUnload()` 置停止标志并关闭句柄/套接字，且循环须定期经过可中断等待点（如 `Thread.Sleep`），防止退出游戏时阻塞 `il2cpp_shutdown()`。
5. **目标平台声明准确**
   - 依赖桌面端专属能力（如 Windows 窗口焦点、桌面热键等）的模组应将 `Platforms` 明确标注为 `ModPlatform.Windows`。

---

## 四、游戏状态与生命周期完整性（P0 / P1）

1. **尊重启动门与管理器初始化顺序（P1）**
   - `ModBase.Run(...)` 的 `delayMs` 是启动上限（默认 `30000`ms，游戏就绪即提前放行），禁止传入极短超时强行在引擎/管理器未就绪时初始化。
   - 访问延迟初始化的游戏单例（如 `SimpleSingletonProvider<T>`）前应先检查就绪状态（如 `.hasInstance`），禁止在游戏启动早期或场景卸载期无意间触发 `new T()` 提前或重新构造悬空管理器。
2. **不破坏游戏原有对象与池化契约（P0）**
   - 凡复用、借用或挂载到游戏内部对象池、UI 节点、音频通道、渲染组件或资源管理器上的逻辑，必须严格遵守游戏原有的借还与释放约定（例如通过 `EffectManager` 借出的对象须调用 `ReleaseEffect()` 而非绕过清理直接硬 `Stop`，否则可能残留计时器并触发对象池校验异常）。
   - 不得修改共享资源/池内实例的持久状态后将其放回公共池污染游戏原版流程，不得在无关位置或无关时机触发带音效/视效的副作用。
3. **跨局与场景切换必须可靠重置（P1）**
   - 状态建立、重置与清理应以明确的生命周期信号驱动（`ModBase.OnSceneLoaded` / `OnSceneUnloaded`、`GameEvents` 对局开始/结束事件等），禁止仅靠脆弱的启发式特征（如节点名列表变化）推断切局，避免同阵容连打、断线重连、观战或模式切换时状态滞留。
4. **异常隔离与可降级（P0 / P1）**
   - 任何模组回调、Hook 与异步任务都应做好异常防护，绝不可让未捕获异常中断游戏主流程、网络包分发链、动画协程或 UI 响应。
   - 外部条件不满足或资源缺失时应优雅降级，不得刷屏报错或卡死交互。

---

## 五、资源与内存管理（P0）

1. **动态资源“谁创建、谁追踪、谁释放”**
   - 动态创建的 Unity 原生资源（如 `Material`、`Texture2D`、`Mesh`、`RenderTexture`、`AudioClip`、`AssetBundle`）不会随 `GameObject` 销毁而自动释放；常驻节点（`DontDestroyOnLoad`）、FairyGUI 独立窗口/组件、事件订阅、协程、定时器与网络/文件句柄同样需要完整生命周期管理。
   - 所有模组自建资源在替换、作废、切场景及 `ModBase.OnUnload()`（或 `ModContext.RegisterCleanup(...)`）时必须显式销毁/释放，禁止仅将字段置 `null` 造成永久泄漏。
2. **尊重引擎销毁与资源卸载语义**
   - 注意 `Object.Destroy` 为帧末延迟生效，避免同帧删除组件/对象后立即遍历同一子树产生误判或重复处理。
   - 避免使用静态字段长期强缓存可能随场景卸载或 Addressables 释放而失效的引擎对象（如 `Shader`、`Material`、`Texture`、场景节点），每次跨场景须失效校验并按需重新获取。
3. **重试与自愈逻辑必须收敛**
   - 任何失败重试、资源重抓或异常自愈机制，必须确保判定条件自洽并设置最大重试次数或退避间隔，严禁出现“创建 → 判失效 → 销毁 → 立即重建”的无限死循环。

---

## 六、线程安全、性能与交互体验（P1）

1. **线程模型清晰，不冗余调度**
   - Unity 对象与 UI 操作必须在主线程执行；网络线程/后台线程回调（如 `GameEvents.RawAction`、自定义工作线程）须经 `MainThread.Run` / `MainThread.Post` 切回主线程。
   - `ModBase.OnLoad` / `OnInitialize` / `OnUpdate` / `OnLateUpdate` / `OnSceneLoaded` / `OnSceneUnloaded` / `OnConfigChanged` / `OnUnload` 本身已在主线程运行，禁止在其中每帧重复调用 `MainThread.Post` 制造冗余队列与委托分配。
2. **事件驱动优先，控制主线程开销与 GC**
   - 无每帧需求时不要覆写 `OnUpdate()`（未覆写零注册开销）；确实需要轮询时应合理降频。
   - 避免在高频路径中递归遍历大型层级树、反复调用 `GetComponentsInChildren` 等会分配数组的接口、线性扫描大型配置表或反复执行未缓存的反射查询（`PropertyInfo`/`MethodInfo`/`FieldInfo` 应静态缓存）。
   - 关闭调试模式时，所有仅供调试日志/诊断使用的字符串拼装与树扫描必须跳过，做到零额外开销。
3. **变速环境下的真实时间计时**
   - 加载器变速会缩放 `Time.time`、`Stopwatch` 与 `Environment.TickCount`；`DateTime.Now` 受本地时区与校时影响。
   - 现实时间冷却、防抖、轮询间隔与超时判定一律使用 **`DateTime.UtcNow`**。
4. **UI 与输入友好、避免模组间冲突**
   - 响应自定义快捷键前须检查 `FairyGuiHelper.IsAnyTextInputFocused()`，防止玩家输入文本时误触。
   - 新增 UI 不应遮挡核心游戏按钮或抢占正常点击，并考虑不同分辨率与窗口比例；避免粗暴覆盖全局组件或与其他常用模组产生命名/节点冲突。

---

## 七、游戏领域逻辑与配置行为（P1 / P2）

1. **以权威数据模型为准（P1）**
   - 识别玩家、座位、单位、卡牌与道具时，应使用游戏权威字段与枚举（例如玩家 ID、`Slot`、`CharacterType` / `MonsterType`），避免依赖不稳定的列表下标或本地化文本模糊匹配。
   - 正确处理边界数据：例如手牌事件中其他玩家的负数 `CardId`（未知掩码）不可直接查表；联机玩法逻辑不与 `SinglePlayer.*` 混用。
2. **配置热重载即时生效（P1）**
   - 统一通过 `ModConfig`（落盘 `mods/<ModId>/config.json`）管理配置并覆写 `OnConfigChanged()`。
   - 局内修改配置应尽可能即时生效：关闭开关时应及时隐藏或移除已产生的效果/UI，修改数值或外观参数时应刷新当前状态，而非必须重开游戏。
3. **行为一致与术语规范（P2）**
   - 模组实际行为、适用范围与边界限制应与简介描述一致。
   - 面向玩家的文案统一采用游戏标准术语：`Gold` = **星币**、`Relic` = **筹码**、`Lv/SupLv` = **升星**。

---

## 八、配置注释、元数据与打包规范（P1 / P2）

1. **配置注释：必须提供中文说明，不强制多语**
   - 推荐在 `[ModConfigDefaults]` 中使用 `cfg.SetDefault(key, value, ConfigDoc.Of(...))` 声明默认值与说明，由 `apcsm sync` 自动导出到 `config.json` 的 `_comments`。
   - **必须提供简体中文说明（`zh-Hans`）**，如 `ConfigDoc.Of("总开关：开启后生效。")`；繁体中文（`zh-Hant`）、英文（`en`）、日文（`ja`）为**可选**，不作为审核阻断条件。
2. **快捷键配置命名**
   - 键位类配置项键名必须以 `Key` 结尾（`CESIUM005`），确保 AstralParty.Toys 正确渲染按键捕获控件。
3. **元数据多处一致**
   - `AssemblyInfo.cs` 的 `[assembly: ModManifest(...)]`、`<ModId>.json` sidecar、代码覆写的 `ModBase` 元属性（`Name`/`Version`/`Author`/`Description`），以及压缩包顶层目录名和 `.dll` 文件名须保持完全一致。
4. **分发包整洁**
   - 标准包结构为 `<ModId>/<ModId>.dll`、`<ModId>/<ModId>.json`，按需附带 `.pdb`、`config.json`、`data/`、`sounds/`。
   - 发布前清理未使用的调试探针、死代码与临时输出文件，并通过 `apcsm check` 预检。

---

## 九、通用 AI 审核流程与输出模板

使用任意 AI 助手审核模组（源码或分发 `.zip`）时，按以下流程执行：

1. **包结构与元数据核查**：检查目录布局、`<ModId>.json`、权限声明、平台标注，确认无夹带异常文件。
2. **代码与反编译审计**：阅读源码或用 `ilspycmd` 反编译 `.dll`，核对目标框架（`netstandard2.0`）、`[ModManifest]`、外部引用程序集与全部外部成员调用。
3. **ABI 与运行时红线核对**：对照当前游戏热更程序集、AOT BCL 与 `CesiumLoader.SDK`，检查是否存在签名缺失、被 HybridCLR 裁剪的 API 或未隔离的原生调用。
4. **全维度风险审查**：逐项对照本文第二至第八节（安全合规、生命周期与对象池、原生资源与泄漏、线程与性能、领域逻辑与热重载、配置中文注释与打包规范），结合该模组自身类型重点排查特有风险（如 UI 层级/输入拦截、音频槽位/句柄、资源替换/缓存、网络长轮询/并发、视觉特效/材质生命周期等）。
5. **按统一纯文本模板输出审核结论**：

```text
======================================================================
模组审核报告：<ModId>-<Version>.zip（<ModName> v<Version>）
审核结论：通过 / 有条件通过 / 暂不通过
======================================================================

一、总体评价
1. 安全性与合规：通过 / 不通过（简述依据）
2. 版本兼容性（ABI / HybridCLR）：通过 / 不通过（简述依据）
3. 稳定性与质量：通过 / 存在风险（简述核心问题）

二、必须修复的问题（P0 / 高风险）
[必改 1] <问题标题>
- 位置：<类与方法名>
- 现象：<客观事实>
- 风险：<可能导致的游戏异常或后果>
- 建议：<可落地的修复方案>

三、重要改进项（P1）
[建议 1] <问题标题>
- 位置：...
- 现象：...
- 建议：...

四、打包与规范项（P2）
1. ...
```
