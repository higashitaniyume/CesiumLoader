# 更新日志 / Changelog

欢迎您使用 **CesiumLoader** 模组加载器，衷心感谢您的信任与支持！如果您在游戏或模组加载过程中遇到任何异常、兼容问题或有改进建议，非常欢迎前往 [GitHub Issues](https://github.com/aspatoys/CesiumLoader/issues) 反馈，也可以加入企鹅三群 **1071939984**（主群）、一群 **1078464597**（[点击加群](https://qm.qq.com/cgi-bin/qm/qr?k=tYrqev4U2Xr2PPAA4EkILA0NKmP3zgeU&jump_from=webapi&authKey=jHiIqsg0jEV53dBtQ9V3qXohKKHwLDGmfWprcrg7gueM9pU9iz+ST/QHR6d1j3wa)）、二群 **1132381330**（[点击加群](https://qm.qq.com/cgi-bin/qm/qr?k=hdNymhlWG6hpneJRaz_KQBWwhDUoDsTN&jump_from=webapi&authKey=Z0K81bVlJ0c0wN4pO2EKOmudeBnc+AC3aR1UiYY3UXObTHdfvrnJIxfE+KxDyfZX)）或 [Discord 频道](https://discord.gg/SZaYSwGX94) 与我们联系交流，我们会认真倾听并尽力协助处理。

## [5.3.2] - 2027-01-02

### 内置模组

- `ModSettingsMod`（`1.0.1`）：
  - **修复在游戏设置或其他弹窗之上点击「模组设置」入口后面板无法立即显示的问题**：将设置窗口层级提升至原生弹窗与常规模组浮层之上（低于系统提示与加载遮罩），并在点击入口时直接关闭原生设置窗（含对局内设置窗）且停止切入动画，取消入口按钮随淡入透明度禁用点击的限制；同时在设置面板打开时通过捕获阶段拦截 `Esc`（以及按键录制时的所有按键）防止穿透到底层窗口，并在场景卸载时自动关闭面板。
  - **放大面板默认字号与控件排版**：整体调大标题、分组头、列表项、字段标签、说明与控件字号（默认缩放约 +25%–30%），同步放大侧栏、行高、开关/下拉/步进器及按钮尺寸并按中西文字符宽度自适应换行，避免长文案裁切；`fontScale` 配置支持范围扩展至 `0.85–1.50`。

## [5.3.1] - 2027-01-02

### 移动端注入器（`CesiumLoader.Mobile.Patcher`）

- **修复移动端 `.usm` 动态视频替换静默失效**：将 `UI.CriManaMovieControllerForGGraph.SetAsset` 的拦截点从方法入口前缀改为重定向内部 `CriManaPlayerExtentionForAsset.SetAsset` 调用至 `__CesiumAssetHooks.InterceptSetAsset`，确保 `CurrentVideoKey` 赋值与延迟初始化 `PlayerManualInitialize()` 先完成后再分发给 `AssetGateway`，解决 iOS / 安卓端首次进入方法时 `this.player` 为空导致自定义技能演出等 `.usm` 视频无法替换的问题。
- **支持旧版已注入程序集原地升级**：`RuntimeAssemblyPatcher` 新增旧版入口前缀与未重定向视频调用点检测（`NeedsAssetHooksUpgrade`），重注入时自动移除旧版 10 指令前缀并复用或创建 `InterceptSetAsset` 代理，同时在回读校验阶段确认升级结果。

## [5.3.0] - 2027-01-01

### SDK

- 新增声明式字段界面元数据 `ConfigFieldMeta`（支持分组 `Section`、显示名 `DisplayName`、范围与步进 `Range`、枚举选项 `Select`、只读与重启提示以及排序），`ModConfig.SetDefault(...)` 新增自动记录默认值与可选 `ConfigFieldMeta` 参数，`ConfigDoc` 新增语言归一化与回退解析（`NormalizeLanguage` / `Resolve`）。
- 新增 `JsonScalarPatcher`（按 JSON 键名原地替换标量值，完整保留 `config.json` 中的 `_comments` 与缩进格式）、`ModConfig.ApplyExternalValues`、`ModHost.ApplyExternalConfig` / `ReloadModConfig` / `OverridesConfigChanged`，支持在游戏运行期安全写入并实时触发目标模组 `OnConfigChanged()`。
- 新增 `ModSettingsBridge`（`CesiumLoader.SDK.UserInterface`），支持其他模组在不引用 `ModSettingsMod` 程序集的前提下唤起游戏内模组设置界面。

### 内置模组

- 新增 `ModSettingsMod`（`1.0.0`，内置模组增至 30 个）：游戏内实时模组配置中心，支持游戏原生「设置」底栏入口与 PC 快捷键（默认 `F7`）、双栏检索与透视停靠预览模式、原版浅色/星趴深色双主题、开关/滑块/步进/直输/浮动下拉/按键录制（含冲突检测）/只读 JSON 查看、500ms 防抖保注释落盘与会话撤销/恢复默认/重读磁盘。
- 为 10 个高频内置模组（`CombatOddsMod`、`PvePanelMod`、`HideHudMod`、`CharacterTransparencyMod`、`AngelModeUnlockMod`、`ShopRelicPeekMod`、`PinnedRelicsMod`、`PlayerBehaviorMod`、`SpeedHackMod`、`UpdateNoticeMod`）补充 `ConfigFieldMeta` 界面元数据，在 `ModSettingsMod` 中以分组、滑块与下拉控件呈现。
- `PlayerBehaviorMod`（`1.3.0`）：新增出牌数与累计步数统计及跨局同步修正；新增可选统一对局 ESC 菜单（配置项 `rewriteEscMenu`，默认关闭，可在局内 ESC 界面即时切换），集成局内好友/资料/聊天浮层、资料直达与自动点赞状态切换，并优化经典侧栏与静音列表布局。
- `AutoThanksMod`（`1.4.4`）：暴露按玩家查询/切换自动点赞状态的运行时桥接接口；当 `PlayerBehaviorMod` 统一对局 ESC 菜单启用时自动隐藏旧版悬浮 ESC 面板。
- `ShopRelicPeekMod`（`1.3.3`）：局内打开 ESC 菜单时自动隐藏商店与筹码悬浮看板并屏蔽清空热键，关闭后完整保留已有追踪状态。

## [5.2.0] - 2027-01-01

### 内置模组

- `CombatOddsMod`（`3.4.0`）：
  - 新增 `PlayerChipsPosition` 配置项（默认 `3`），支持将左侧玩家信息栏的剩余手牌与主动技能冷却微标在 4 个固定行位间切换：`1`=名字上方-上层、`2`=名字上方-贴昵称、`3`=名字下方-贴星币、`4`=名字下方-下层，支持热重载实时换位。
  - 与 `PinnedRelicsMod` 处于同一行位时，手牌与冷却微标优先占据内层（`2`/`3`），筹码图标自动避让至外层（`1`/`4`）；同时按几何特征自动测量昵称条与星币条锚点。
- `PinnedRelicsMod`（`1.5.0`）：
  - 新增 `position` 配置项（默认 `2`），支持将置顶筹码图标行在 4 个固定行位间切换（`1`=名字上方-上层、`2`=名字上方-贴昵称、`3`=名字下方-贴星币、`4`=名字下方-下层），兼容旧配置文件并保留现有自定义名单。
  - 与 `CombatOddsMod` 同号时自动避让至外层（`1`/`4`），在同侧上下并排或外层行位时自动将图标边长上限钳制为 `28` 以避免遮挡相邻行。

## [5.1.1] - 2027-01-01

### 内置模组

- `ContentPatcherMod`（`1.8.1`）：
  - **动态战斗舞台背景（`BattleStage`）**：按 `PKMainCamera.cullingMask` 设置渲染层（Layer 6 `"Environment"`），改为相对相机深度定位并兼容透视相机视口尺寸计算；`HidePlatform` / `HideBlurBg` 改为非泛型 `GetComponentsInChildren(typeof(Renderer), true)` 兼容 IL2CPP；多帧 `Frames` 背景改为后台预读并每帧增量上传最多 4 帧。
  - **斩杀 KO 特效（`KoVfx`）**：为根对象与子节点/拖尾对象同步 `PKMainCamera` 渲染层；增加进入非 `DefenderDead` 状态后的边沿触发守卫并持续缓存击飞前场内站位快照（`|x| < 12`）；触发自定义 KO 视觉元素时临时隐藏 `KillVFXRoot` 下原版黑烟渲染器并在退战/切场/卸载时还原。
  - **战斗上下文追踪**：收到 `BattleS2C(IsEnd = true)` 时不再提前清空活跃战斗上下文，改为在战斗台关闭或切场时清理；攻击方英雄 ID 为 0 时回退检查 `ChainAttacker`。
  - **战斗特效图集动画（`VfxAnim`）与贴图替换（`VfxTexture`）**：将泛型 `List<T>` 重载替换为非泛型/数组 AOT 安全重载；扩展扫描至 `director.gameObject`、`actor.gameObject`（排除 `actorRenderer` 子树）及节流活跃 `Effect` / `GameEffect`；`VfxAnim` 同步挂载 `RenderPipelineManager.beginCameraRendering` 与 `Camera.onPreCull` 防止 URP 下写回原帧。
  - **动态 UI 贴图（`AnimatedTexture`）**：支持显式 `Scale` 或从同 Key 静态 `Texture:<Key>` PNG 的 IHDR 头文件自动继承逻辑显示尺寸，固定写入 `NTexture._originalSize` 与 `_region`（保留 `uvRect` 为 `(0,0,1,1)`），避免半分辨率动态立绘缩水。
  - **战斗动作触发**：`BattleEntered` 改为先追踪到活跃战斗角色后再入队触发，避免首帧尚未激活时丢失机会；`BattlePhase.Ended` 未收到 `BattleChoiceS2C` 时按 `Defender.Dodge` 兜底补发 `DefenderDodge` / `DefenderDefend`。

## [5.1.0] - 2027-01-01

### SDK

- `AudioReplacementRule` 新增可选 `Condition`（`Predicate<SoundPlayEventArgs>`）谓词，用于按运行时状态筛选音效替换或静音规则。
- `AudioService` 新增 `UnregisterReplacement(AudioReplacementRule rule)`，支持按规则实例引用精准注销，不影响同事件 ID 或事件名的其他规则。

### 内置模组

- `ContentPatcherMod`（`1.8.0`）：
  - **单倍线性倍速同步**：`CharacterAnim:` 新增 `SpeedMode`（`LinearTimeScale` / `WallClock` / `ActorRate`）与 `RespectBattleSpeed`，默认采用 `LinearTimeScale` 按 `wallDt * Time.timeScale` 严格 1.0x 线性推进，同时覆盖阶段覆写动作与原生 `Fight-hit` / `Fight-dodge` 等常规动作，避免与游戏自身播放速率叠乘。
  - **阶段覆写无缝活循环衔接**：`CharacterAnim:` 新增 `NextLoopAction`（别名 `HoldAction`），非循环阶段覆写动作播完后零毫秒接力目标循环动作并保留子帧溢出时间，在攻击、受击或离开等待窗口时第 0 帧让位。
  - **战斗入场与斩杀阶段触发**：`TriggerPhase` 新增 `BattleEntered`（支持 `MaxSpeedMultiplier` 限速并在掷骰、选择、出招或受击时自动打断）与 `DefenderDead`。
  - **动态战斗条件**：规则 `When` 新增运行时条件（`BattleActive`、`BattleHero`、`BattleAttackerHero`、`BattleDefenderHero`、`BattleHeroSkin`、`BattleAttackerSkin`、`BattleDefenderSkin`，支持 `!` 取反与逗号多值）。
  - **动态战斗舞台背景**：新增 `BattleStage:<HeroId>[:<SkinId>|*]`（并支持在 `VfxTexture:` 上使用运行时 `When`、序列帧/图集、循环 `.usm` 与 `HidePlatform` / `HideBlurBg`），按参战英雄限定动态背景并支持隐藏原版地板圆盘与模糊底图。
  - **战斗特效多帧图集动画替换**：新增 `VfxAnim:<PrefabName>[/<ChildName>]`，自动剥离 `(Clone)` 后缀，在 URP 渲染前按图集逐帧覆写 `SpriteRenderer.sprite` 并支持对象池复用重置。
  - **双通道条件音频静音/替换**：`Audio:<EventId>` 支持显式 `Mute: true` 与运行时 `When` 条件，同键多规则按逆序匹配，同时覆盖 Wwise 与 FairyGUI 双通道。
  - **动态 UI 贴图**：新增 `AnimatedTexture:<Key>`，支持散帧或图集动画，切帧时保持 `Texture2D.name` 与 URL 一致并在 `_materialManagers.Count > 0` 时安全刷新 `NTexture._nativeTexture`。
  - **棋盘事件声明式角色动作**：新增 `BoardAnimTrigger:<HeroId>[:<SkinId>|*]/<EventName>`，支持 `HandGained`、`CardUsed`、`ShopBought`、`RewardSelected`、`BoardHeal`、`BoardHurt`，仅在非战斗且角色处于 Idle 时按墙钟冷却（默认 `CooldownSec: 1.5`）触发。
  - **斩杀 KO 自定义 2D 特效与延时音效**：新增 `KoVfx:<HeroId>[:<SkinId>|*]`，按只读坐标快照生成独立 `BurstRing`、`CometTrail`、`SkyFlash`、`Sprite` 特效与 `KoSfx` 延时音效节点，不修改敌方 `BattleActor` 的 Transform / Scale。

## [5.0.5] - 2026-12-31

### 仓库与更新源

- 仓库、发行地址、默认更新清单、`apcsm` 与 NuGet 元数据统一迁移至 `aspatoys/CesiumLoader`。
- 加载器更新检查继续识别旧版 `doorstop_config.json` 中保存的默认清单地址并归一化至当前地址，保留 CNB 镜像优先策略。

## [5.0.4] - 2026-12-30

### 内置模组

- `CombatOddsMod`（`3.3.2`）：将 `AlwaysShowTileDistance`（以自己为中心的常显地块步数距离）改为默认关闭（`false`），仍可通过配置项或 PC 热键 `ToggleTileDistanceKey`（默认 `F6`）随时开启并自动保存。

## [5.0.3] - 2026-12-30

### 内置模组

- `CombatOddsMod`（`3.3.1`）：新增 `UseClassicBoardPlayerAttrs` 开关（默认 `false`），可恢复经典头顶简洁「攻 / 防」悬浮标签，并恢复经典模式下的字号、偏移与底块设置。

## [5.0.1] - 2026-12-29

### 内置模组

- `CombatOddsMod`（`3.3.0`）：
  - 剩余手牌数与技能冷却移至星币条正下方，改为分体切角微标（手牌左刃随槽位色，冷却保留分色并增加底部充能进度条）。
  - 棋盘角色头顶（含自己）改为复用原生 `UICom_AttrInfo` 信息条，常显攻防与自身 Buff，点击可看 Buff 详情。
- `PinnedRelicsMod`（`1.4.0`）：默认停靠位置移至玩家昵称条正上方（默认 `iconSize: 28`、`offsetY: -1`），为新副栏让位。

## [5.0.0] - 2026-12-29

### 架构与移动端整合

- 将移动端托管引导 `CesiumLoader.Mobile.Bootstrap`、移动端接口 `CesiumLoader.Mobile.API`（`CesiumAndroid.AndroidApi`）、移动端适配模组（`CesiumOverlayMod`、`SpeedHackMod` `2.5.5-android-panel`、`FreeCameraMod` `2.7.2-android-pinch`、`AndroidFontMod` `1.0.0`、`LanguageUnlockMod` `1.1.0`）以及统一程序集注入库 `CesiumLoader.Mobile.Patcher` 统一迁入本仓库 `mobile/` 目录，作为桌面端与移动端唯一上游发布源。
- 统一 `CesiumLoader.Mobile.Patcher`（`net8.0`，兼容 `NativeAOT` 与裁剪）：合并内联 `<Module>.cctor` 模式（`MobileAssemblyPatcher.Probe` / `Bootstrap` / `BootstrapWithFallback` / `InspectAssetHooks`）与 Android 运行时模式（`RuntimeAssemblyPatcher.Patch`、`ConstantResolver`、旧仅引导程序集原地升级、渠道兼容基准 `BootstrapBridge.Tick` 重定向），共用一套无 `Mono.Cecil.Rocks` 依赖的 `__CesiumAssetHooks` 织入实现（涵盖 `TextureManager.AsyncLoad`、`AudioManager.SendEvent`、`CriManaMovieControllerForGGraph.SetAsset`、`BattleFullScreenQuad` / `BattleCustomVideoQuad` 与 `CommonUIManager.RendererCardContent`）。
- 发布流水线同步产出移动端托管载荷包 `cesium-loader-mobile-managed-<version>.zip`（含 `.sha256` 校验文件及 `version.json` 中的 `packages.loaderManaged` 清单字段）与 `CesiumLoader.Mobile.Patcher` NuGet 包；不再内置旧版 `CardSkinMod` 与 `CharacterSkinMod`（由 `ContentPatcherMod` 统一接管）。
- 移动端加载器数据目录保持 `/sdcard/Android/data/<pkg>/files/CesiumLoader` 不变，保留 `CesiumLoader.Mobile.Bootstrap`、`CesiumLoader.Mobile.API` 程序集名、命名空间与入口签名兼容，并随移动端产物保留上游 MIT 许可声明。

## [4.13.0] - 2026-12-29

### SDK

- `RpcCallbackContext<TModel>` 新增 `SuppressOriginal()` 与幂等 `NotifyObservers()`（及 `OriginalSuppressed` / `ObserversNotified` 属性），支持拦截器在跳过游戏原版回调时仍向只读观察者与内层拦截器正常分发消息；未调用时保持既有短路行为不变。
- `GameEvents` 的 17 个纯观察下行 RPC 槽位（16 个战斗 RPC 与 `GameFinishS2C`）统一迁入 `RpcCallbackHub.Subscribe`，共享单层委托包装，避免与外部拦截器抢占槽位顺序。

## [4.12.0] - 2026-12-29

### 内置模组

- `CombatOddsMod`（`3.2.0`）：
  - 新增以自己为中心的常显地块步数距离功能（默认开启，配置项 `AlwaysShowTileDistance`），直接调用游戏原生 `LandManager.GetMinimumStepsFromSelf()` 计算步数并优先复用原生 `MapDistanceTips_Com_StepNum` 组件（包加载完成前自动回退为描边数字），不影响窗口焦点栈，不可达格显示 `—`，自己脚下格隐藏 `0`。
  - 拖动地图期间数字持续跟随地块显示；使用右侧放大镜测距、选牌点数触发原生距离提示，以及处于战斗窗口或结算界面时自动隐藏避让。
  - 新增 PC 热键配置项 `ToggleTileDistanceKey`（默认 `F6`，设为 `None` 可禁用），输入框聚焦时不误触发，切换后即时生效并保存回 `config.json`（含短时游戏内提示）。

## [4.11.0] - 2026-12-28

### 内置模组

- `ContentPatcherMod`（`1.7.0`）：
  - `CharacterAnim:` 新增可选声明式打击反馈时间轴 `HitCues`（别名 `FrameEvents`，两者可合并按时间排序），支持在任意动作（特别是 `TriggerPhase` 战斗连招动作）中按 `TimeSec` 或 `Frame`（基于 `Fps` 自动换算，并遵循本条规则的 `RespectTimeScale`）节点触发多段反馈：
    - **多段音效**：通过 `Sfx` / `Volume` / `Channel`（默认 `Sfx` 通道支持重叠多段斩击，设为 `Voice` 走独占语音通道）播放内容包内音频，支持 `{{Token}}` 模板变量，兼容 Windows 与 Android；
    - **对手受击反应**：`VictimPlayHit: true` 在指定节点调用对手 `BattleActor.PlayHit()` 播放受击动作（对手已进入阵亡或胜利终态时自动跳过）；
    - **对手增量击退与受击闪色**：`VictimKnockback`（可选 `KnockbackDuration`，默认 `0.22s`）按攻守世界 X 相对位置自动判断方向（攻守换边自动翻转）对对手根节点执行增量式击退与微抖动；`VictimFlash`（可选 `FlashColor` 默认 `#FF6666` 与 `FlashDuration` 默认 `0.14s`）使对手精灵平滑闪色高亮并保留原透明通道；
    - **战斗镜头微震与零漂移还原**：`CameraShake`（可选 `ShakeDuration`，默认 `0.16s`）对 PK 战斗镜头施加增量微震；所有位移与染色均在渲染前施加、下帧开始及退战/换人/切场/卸载时完整归零，兼容 Cinemachine 镜头与动作状态机且无位置漂移或原色残留，大厅/商店等 UI 预览小人自动跳过。

## [4.10.0] - 2026-12-28

### SDK 与运行时

- **视频变速保护注册表**：`AssetGateway` 新增 `SetVideoSpeedProtected(string videoKey, bool protect)`（引用计数）与 `IsVideoProtectedFromSpeedHack(string videoKey)`，供模组声明需免受外部变速加速与高丢帧上限影响的 `.usm` 视频 Key。

### 内置模组

- `ContentPatcherMod`（`1.6.0`）：
  - `CharacterAnim:` 新增 `RespectTimeScale: false`（并兼容 `RespectBattleSpeed: false` / `UseUnscaledTime: true`），关闭后改用真实墙钟（`DateTime.UtcNow`）按 1.0x 固定帧率推进，彻底避免变速模式与战斗倍速叠加导致的双重加速（支持常驻动作与战斗阶段覆写动作）。
  - `Video:VFight_*`（`Foreground: true`）新增多项战斗演出衔接与防重入能力：
    - `WaitForPhaseAnim`（默认 `true`）与 `MaxWaitSec`（默认 `4.0`）：攻方正在播放未完成的 `CompleteBeforeYield` 阶段动作时，先屏蔽原版 3D Quad 并挂起顶层闪图与配套语音，待起手动作播完同帧再同步弹出；
    - `OncePerAttack` 与 `DedupePerAttack`（默认 `true`）：同一轮攻击内已有顶层闪图排队或播放中时静默吞掉后续重复触发，不掐断当前视频也不重叠语音，开启 `OncePerAttack: true` 时跨不同 `VFight_*` Key 每次攻击最多播放一次；
    - `FadeInSec` / `FadeOutSec`（或 `FadeInMs` / `FadeOutMs`，默认 `0.05s` / `0.10s`）与 `FadeInScale` / `FadeOutScale`（默认 `1.06` / `1.04`）：按真实墙钟在首尾执行中心缩放与透明度平滑过渡；
    - `CharacterAnim:` 新增 `TriggerPhase: "ForegroundVideoEnded"`（别名 `VideoEnded` / `AfterForegroundVideo`，可选 `TriggerVideoKey`），在顶层闪图进入淡出尾声瞬间无缝衔接落地/收刀等收尾动作。
  - 自定义 `Video:VSkill_*` 默认启用变速与丢帧保护（`RespectTimeScale` / `RespectBattleSpeed` 缺省为 `false`，支持可选 `MaxFrameDrop`），向 `SpeedHackMod` 自动豁免并由 `SkillVideoLayout` 双重守卫，避免大招被 2x 快进与 `maxFrameDrop=Ten` 丢帧导致音画不同步。
- `SpeedHackMod`（`3.1.1`）：
  - `IndependentAnimationBridge` 自动跳过经 `AssetGateway.IsVideoProtectedFromSpeedHack` 注册的受保护视频 Key，保留其原始播放速率与 `maxFrameDrop` 上限，并在控制器复用切换至受保护视频时即时恢复原速与原丢帧设置。

## [4.9.0] - 2026-12-27

### 内置模组

- `ContentPatcherMod`（`1.5.0`）：
  - `CardVideo:` / `CardVideoFull:` 的 `SelfOnly: true`（及全局开关 `CardVideoSelfOnly`）扩展覆盖本地玩家自己打出的展示卡面，包括选目标确认大卡面、屏幕正中打牌结算大卡面与反制原卡、以及战斗结算面板中的我方战斗卡；他人出牌、商店与图鉴仍保持原版。
  - 新增 `VfxTexture:<原贴图名>` 规则，支持替换 3D 粒子/Mesh/拖尾渲染器（按材质槽位通过 `MaterialPropertyBlock` 无损覆写，支持可选 `TextureProperty`）及战斗场景特效 `SpriteRenderer`（按原世界高度与锚点缓存替换精灵），同时支持透明贴图或 `"Hide": true` 免备图直接隐藏原特效，切场与卸载时自动还原并释放资源。
  - `Video:VFight_*` 新增 `"Foreground": true` 顶层全屏播放模式（支持可选 `SortingOrder` 与 `RespectBattleSpeed`），脱离原版 3D 背景载体改为 FairyGUI 顶层独立完整播放，避免被角色小人/前景特效遮挡或因原版 Timeline 时长较短被截断，完整支持双流透明 `.usm` 与 `Variants` 骰点分流及配套语音。
  - `CharacterAnim:` 战斗阶段触发（`TriggerPhase`）新增可选 `"CompleteBeforeYield": true`，允许非循环动作在 `Fight-move` / `Fight-movestart` / `Fight-attack-*` 期间完整播完一遍再无缝交回原版动作状态机（配合 `HoldAfter: true` 或 `Loop: true` 时覆盖整个待机与冲锋阶段，终态阵亡/胜利或退战时自动让出）。

## [4.8.0] - 2026-12-27

### SDK 与运行时

- **战斗防御选择事件与阶段观测**：`GameEvents` 新增 `BattleChoice`（命令 `5040`，`Action<long, int, bool, bool>`）事件，以及 `DefenderHasChosen`、`DefenderPoint`、`DefenderDodged` 状态属性，与现有攻方掷骰信息共同覆盖战斗攻防全阶段；`BattlePhaseTracker` 与离线模拟器 `GameEventSimulator` 同步支持 `BattleChoiceS2C` 帧观测。

### 内置模组

- `ContentPatcherMod`（`1.4.0`）：
  - `CharacterAnim:` 规则新增战斗阶段触发覆写（`TriggerPhase`：`AttackerRolled`、`DefenderChosen`、`DefenderDefend`、`DefenderDodge`；支持 `BattleRole`、`HoldAfter`、`MinDice`、`MaxDice`），可在攻击方掷骰后或防御方选择防御/闪避后立即播放自定义动作，播完或原版离开对应待机动作时自动交还原版动作状态机。
  - `Video:` 规则的 `FullScreen: true` 扩展支持 `VFight_*` 战斗演出（兼容 2D `UIFightWindow` 与 3D 战斗全屏/自定义视频槽位并保持原始显示层级）。
  - `Video:` 规则的 `Variants` 新增可选战斗骰点条件过滤（`MinDice`、`MaxDice` 与 `DiceSource`：`Attacker` / `Defender`），支持按骰子点数分流匹配不同的战斗 `.usm` 与配套语音，未命中条件时自动回退至通用无条件变体或默认文件。

## [4.7.0] - 2026-12-27

### CLI（`apcsm`）

- **Forge 创意工坊命令行闭环**：新增 `apcsm auth`、`apcsm publish`、`apcsm submissions` 与 `apcsm works` 子命令组，覆盖登录认证、一键构建投稿、审核进度查询与已上架作品管理：
  - `apcsm auth login|status|logout`：支持浏览器设备码确认签发 PAT（`--scope read|publish|full`）以及 CI/脚本 `--with-token` 非交互登录，Windows 下通过 DPAPI 加密保存凭据。
  - `apcsm publish`：支持模组项目一键构建 → 静态预检 → 打包 → 上传并送审，同时支持直接提交 `.zip` / `.dll` / `--url` 与 `--resource` 资源包（内容包/模型包）增量上传及封面/预览图上传。
  - `apcsm submissions list|view|withdraw`：查看投稿审核状态、审核意见或撤回待审投稿。
  - `apcsm works list|info|edit|yank|cover|sync-docs`：管理已上架作品文案、版本更新日志、下架指定版本、更新封面与同步文档。

## [4.6.8] - 2026-12-27

### 内置模组

- `ContentPatcherMod`（`1.3.0`）：
  - 新增 `BornLand:` 规则，支持按 `BornLand:<HeroId>:<SkinItemId>`、`BornLand:<HeroId>` 或 `BornLand:<LandTexName>` 通过 `MaterialPropertyBlock` 无损替换 3D 角色出生格地块贴图（`_BaseMap` / `_EmissionMap`），退局或卸载时自动还原原版材质。
  - `Video:` 规则新增 `Variants` 画面与语音成对变体配置（支持按条目独立设置 `Video`、`Voice`、`Volume` 与 `Weight` 权重），避免多套演出与台词错配，并完全兼容原有 `RandomVideos` / `RandomVoices`。
  - `CardVideo:` / `CardVideoFull:` 动态卡面新增 `SelfOnly` 选项及全局配置开关 `CardVideoSelfOnly`（默认关闭），开启后仅替换自己的手牌（棋盘与战斗手牌），其他玩家打出的牌、商店与图鉴保持原版。
  - 优化 `CharacterAnim:` 棋盘小人首帧捕获：进局初期取消 400ms 发现节流并在 `onBeforeRender` 即时捕获新生成的棋盘角色，消除开局首帧闪现原皮。
  - 完善 [`mods/ContentPatcherMod/README.md`](mods/ContentPatcherMod/README.md)，补充全局配置、单包 `ConfigSchema` 开关、视频 `Variants`、动态卡面 `SelfOnly`、单动作 `Scale` 与 `BornLand:` 文档。

## [4.6.7] - 2026-12-26

### 分析器、CLI 与文档

- **双服裁剪交集检测（`CESIUM001`）**：`CesiumLoader.Analyzers` 与 `apcsm check` 升级为国服 ∪ 国际服双服 `netstandard 2.0` 裁剪并集目录（1,016 个整类裁剪 + 5,190 个成员/重载裁剪），自动拦截仅在国际服或国服被裁剪的成员（如 `Process`、`NetworkInterface`、`Version` 比较运算符等），保障 `CN ∩ INT` 双区服交集兼容。
- **跨服 JSON 命名空间告警（`CESIUM007`）**：检测到直接引用仅国服存在的 `BnNewtonsoft.Json` 或仅国际服存在的 `FlowNewtonsoft.Json` 时给出编译期与预检告警，提示改用跨服通用的 `CesiumJson`。
- **双服 API 差异与 SDK 文档更新**：新增 [`docs/api-reference/cn-vs-int-diff.md`](docs/api-reference/cn-vs-int-diff.md) 对比国服与国际服程序集差异，并同步刷新 SDK 参考文档与 AI 开发 Skill。

### 内置模组

- `CombatOddsMod`（`3.1.0`）：
  - 新增防御选择阶段在「防御」「闪避」按钮正上方显示游戏原生风格的概率、预计受伤与不死骰点提示卡片（支持字号与垂直偏移微调，禁止闪避时自动切换为紧凑胶囊，默认关闭，可在配置项 `ShowDefenseChoiceButtons` 中开启）。
  - 优化左上角 HUD 剩余手牌数、主动技能冷却及棋盘怪物头顶击杀星币胶囊文字样式，改为纯白无描边字体。
  - 调整掉线玩家提示样式：保持角色头像彩色原样，仅保留头像下缘的「离线」标识并将昵称显示为黑白灰度。
- `TurnFocusMod`（`1.7.0`）：
  - 新增地图协助投票与筹码争夺场景的自动置前窗口触发（与既有焦点冷却、非前台才置前及提示音策略统一）。

## [4.6.6] - 2026-12-26

### 分析器、CLI 与 SDK

- **全量 `netstandard 2.0` 裁剪 API 静态拦截（`CESIUM001`）**：`CesiumLoader.Analyzers` 内置国服 3.3.0 / Unity 2022.3.62f3 完整 `netstandard 2.0` AOT 裁剪目录（996 个整类裁剪 + 5,339 个成员/重载裁剪，共 13,930 个不可用成员），编译期精确覆盖方法、构造、属性读写、字段、事件、运算符、`typeof(...)` 与 C# 内置 `decimal` 强转/取模，自动忽略编译期伪自定义特性语法。
- **新增运行期受限 API 告警（`CESIUM007`）**：对元数据存在但在 IL2CPP 或移动端存在运行期限制的 API（`ClientWebSocket` / `SslStream` / `WebRequest.Create` 缺少 `UnityEngine.TLSModule`、`Expression.Compile()` 无 IL JIT、`Process.Start`、`Assembly.LoadFrom`/`LoadFile`、移动端裁剪的 `(int)decimal`）给出编译期警告与替代指引。
- **SDK 兼容修复**：`ReplayFrameReader.ReadFrames` 改用 `FormatException` 替代被 AOT 裁剪的 `InvalidDataException`。
- **`apcsm` 预检与模板同步**：`apcsm check` 同步补齐高频被裁剪/受限 BCL 检查项；`apcsm new` 生成的模组级 `AGENTS.md` 同步更新至 `CESIUM001`–`CESIUM007`、`RpcCallbackHub`、全量 API 兼容性文档与模组市场（`https://forge.hiynet.com`）发布引导。

### 文档与 AI 开发 Skill

- **新增 AI 模组开发 Skill**：新增 [`skills/cesium-mod-dev/SKILL.md`](skills/cesium-mod-dev/SKILL.md) 及独立安装离线速查资料（`references/`），支持通过 `npx skills add higashitaniyume/CesiumLoader` 安装或直接从 README 复制提示词驱动 AI 编程助手开发与打包模组，并引导投稿至 [forge.hiynet.com](https://forge.hiynet.com)。
- **全量 API 兼容性与成员参考文档**：新增 [`docs/API-Compatibility-Overview.md`](docs/API-Compatibility-Overview.md) 与 [`docs/api-reference/`](docs/api-reference/README.md) 独立清单，完整列出 `netstandard 2.0` 全部可用/被裁剪成员、17 个 HybridCLR 补充元数据程序集、42 个可用第三方库与 40 个存活/29 个被裁剪 `UnityEngine` 模块。
- **精简并双语化 README**：精简 `README.md` 并补充英文版 [`README.en.md`](README.en.md)，将内置模组清单、配置与 Debug Shell、源码构建与发布拆分为独立文档（`docs/Builtin-Mods.md`、`docs/Configuration-And-Shell.md`、`docs/Building-And-Release.md`）。

## [4.6.5] - 2026-12-25

### 加载器

- **全量模块启动快照与运行期增量监控**：启动完成变速引擎初始化后，在独立后台线程采集当前进程全部已加载模块（包含系统、游戏、第三方与高危分类、基址、大小、版本号、发行商与完整路径），按会话输出至 `logs/modules-<session>.txt`（兼容 `AstralParty.Toys` 现有日志导出规则与多开档案同步改名），主日志仅记录一行紧凑摘要；运行期每 5 秒以真实时钟执行增量比对并追加 `+LOAD` / `-UNLOAD` 记录，稳态零磁盘读写。
- **高危外部注入与时间 API 篡改告警**：识别 Cheat Engine（`speedhack-*`、`MonoDataCollector*`、`DotNetDataCollector*`、`vehdebug-*`、`luaclient-*`、`ced3d*hook*`、`d3dhook*`、`allochook-*`、`winhook-*` 及 `\Cheat Engine*` 目录组件）与 `openspeedy*.dll` 高危模块，并在 `speedhack_init()` 后采集 7 个系统时间 API（`kernel32`/`kernelbase` 的 `GetTickCount`、`GetTickCount64`，`winmm!timeGetTime`，`kernel32!QueryPerformanceCounter`，`ntdll!RtlQueryPerformanceCounter`）入口 16 字节基线，运行期通过安全只读探测识别外部篡改并反查跳转目标模块与 RVA；检出异常时输出控制台黄色 `[WRN]`、写入主日志与 `modules-<session>.txt`，并记录至 `flight_recorder`。
- **Debug Shell 模块状态查询**：新增 `modules [--all]` 命令查看高危/第三方模块（或全量模块）及时间钩子完整性；`paths`、`status` 与 `hooks` 同步展示模块日志路径及时间钩子状态摘要。

## [4.6.4] - 2026-12-24

### 加载器

- **运行期有效 SDK 版本兜底**：启动时自动读取实际加载的 `CesiumLoader.SDK.dll` 文件版本（不可读时回退至加载器编译版本），并与 `doorstop_config.json` 中的 `sdkVersion` 取较高者作为运行期有效 SDK 版本；当旧配置停留在滞后版本号时输出日志提示并自动抬升，避免兼容的新版内置或工坊模组被误拒。
- **细化模组跳过原因输出**：依赖与版本校验阶段按具体原因分类记录被跳过的模组（SDK 版本不足、缺少依赖、依赖版本过低、上游依赖被跳过、循环依赖），在加载汇总表与诊断快照中直接展示对应原因与模组版本。

## [4.6.3] - 2026-12-23

### SDK 与运行时

- **安卓音频后台异步准备**：重构 `AndroidAudioBackend`，将 `android.media.MediaPlayer` 的创建、`prepare()`、播放切换、挂起恢复与音量同步移至独立后台工作线程（通过 `AndroidJNI.AttachCurrentThread` 绑定 JVM，退出时自动释放播放器并解绑），主线程仅更新内存状态并投递命令，避免切歌或进出战斗切换自定义 BGM 时跨进程 Binder 阻塞主线程；`prepare()` 返回后二次校验操作序号防止过期曲目抢播，并在 `AndroidJNI.AttachCurrentThread` 不可用时自动降级为同步串行模式。
- **输入查询热路径减负**：优化 `InputService` 消除按键、鼠标与轴查询的每帧闭包分配；`UnityInputReflectionBackend` 预编译并缓存强类型输入委托（不支持委托绑定时回退复用单元素参数数组），降低高帧率下的主线程反射与 GC 压力。
- **屏幕刷新率读取**：`UnityFrameRate` 新增 `DisplayRefreshRateHz` 并在 `Describe()` 输出当前显示刷新率（`displayHz`），优先读取 `Screen.mainWindowDisplayInfo.refreshRate` 并在引擎裁剪时通过反射安全降级。

### 内置模组

- `UnlockFrameRateMod`（`1.1.1`）：
  - 为 `GameSettings.GetFramesIndex()` 增加内存缓存（常态 30 秒 TTL，设置窗口打开时缩短至 250ms 并在关闭瞬间立即刷新），同时订阅 `GameSettings.onFrameRateChanged` 事件即时同步，消除常态下每秒一次的主线程同步存档读取。
  - 在应用帧率时记录当前显示刷新率诊断信息，移动端所选目标帧率高于屏幕刷新率或设为不限帧时在日志中输出提示。
- `AngelModeUnlockMod`（`1.0.2`）：
  - 启用 `restoreSwitch` 时强制将设置页开关旁的文案覆盖为「主播模式」（同步更新 `title`、`selectedTitle` 与文本节点，支持通过 `switchTitle` 自定义覆盖），不再受限于是否位于隐藏分组或原文案是否为空。
  - 修复设置窗口关闭后持续每帧操作已缓存隐藏窗口的问题。
- `GameStallDetectorMod`（`1.0.2`）：移动端跳过物理转储快捷键轮询；桌面端先判定快捷键边沿再检查 UI 阻断与输入框焦点，大幅减少常态每帧开销。
- `PlayerBehaviorMod`（`1.1.3`）：按标量字段缓存 `matchKey` 消除每帧字符串拼接；局内 Esc 面板关闭时降低探测频率至 50ms；移动端跳过 Tab 长按统计热路径，桌面端先判长按快捷键再探测面板状态。
- `AutoThanksMod`（`1.4.4`）：局内 Esc / 英雄信息 / 资料页均未打开时降低 UI 轮询频率至 50ms（打开任一窗口或热重载配置时立即响应），并缓存日志回调委托减少每帧分配。
- `ChatDurationMod`（`1.0.1`）：将 `ExpressionDurationOverride.Ensure()` 纳入 50ms 节流周期内执行。

## [4.6.2] - 2026-12-22

### 内置模组

- `PlayerBehaviorMod`（`1.1.2`）：
  - 提升长按快捷键呼出的「本局玩家数据」悬浮统计表层级（`GRoot` `sortingOrder = 40000`），避免被头顶攻防标签、罪证数、原生局内 HUD / 弹窗及其他模组常驻覆盖层与悬停提示遮挡，同时保持位于系统确认弹窗与切场加载遮罩之下。

## [4.6.1] - 2026-12-22

### SDK 与运行时

- **停用安卓失焦自动静音**：移除 `AndroidAudioBackend` 对 `Application.focusChanged` 的 BGM 暂停挂钩，避免安卓端切出小窗、浮窗或分屏时自定义背景音乐意外消失。
- **游戏音量缓存与 BGM 轮询优化**：
  - `GameAudioBridge` 为主音量、BGM、音效与语音增加内存缓存（常态 30 秒 TTL；游戏设置窗口打开时自动缩短至 250ms 并在关闭瞬间立即刷新），避免周期性同步音量触发高频同步磁盘读取造成主线程卡顿；`AudioService.SyncVolumeFromGameSettings()` 会立即失效缓存并刷新当前播放音量。
  - `TryGetPlayingBgmBank()` 改为优先读取 `BGMModule._currentPlayback` 并按 Bank 字典 O(1) 查找；复用 Wwise RTPC 与反射调用参数数组；常态 BGM 监视周期恢复为 250ms（切歌淡入淡出仍为 40ms），原版 BGM 静音压制在设置窗关闭时按 1000ms 间隔执行。
- **RPC 守护与回调中枢减负**：
  - `RpcDelegateChain` 缓存程序集短名并新增复用状态的 `InspectFast` 巡检路径，大幅降低 `RpcCallbackGuard` 每 1.5 秒全槽位巡检的堆分配与反射开销，同时完整保留直接/间接闭环与嵌套深度检测。
  - `RpcCallbackHubCore` 缓存槽位快照数组，减少 `EnsureAllInstalled()` 的锁竞争与重复分配。

### 内置模组

- `ContentPatcherMod`（`1.2.0`）：
  - `Video:` 规则新增 `RandomVideos`、`RandomVoices` 与 `FullScreen` 可选字段，支持独立随机视频与语音播放（经独占 `Voice` 通道）以及 16:9 技能演出全屏自适应铺满。
  - 优化 `TextureApplier` 缓存巡检策略：正常缓存健康时不再每秒全树遍历 `GRoot.inst`，改为初始化、切场（含切场后 2 秒补扫）、低频安全巡检或检出外部补丁绕过时执行，并消除单次同步内的重复舞台遍历。
- `AutoThanksMod`（`1.4.3`）：移除每帧 `OnUpdate()` 中多余的 `RpcCallbackHub.EnsureAllHooked()` 调用，并在未请求抬升资料页时跳过 `AccountInfoWindow` 反射查询。
- `CombatOddsMod`（`3.0.9`）：移除 `SkillCooldownTracker` 0.1 秒轮询中多余的 `RpcCallbackHub.EnsureAllHooked()` 调用。

## [4.6.0] - 2026-12-21

### 加载器

- **多开共享 `AssetBundles` 缓存护盾**：解决多开实例共享同一份 `*_Data\com.unity.addressables\AssetBundles` 缓存时并发读写冲突导致进图加载条卡死 90% 的问题。默认档案与自定义多开档案均默认启用，无需额外磁盘空间；如需临时排查关闭，可通过进程环境变量 `CESIUM_BUNDLE_SHIELD=0` 禁用：
  - **热缓存 `__info` 写入旁路与读共享增强**：对已存在有效缓存条目的冗余 `__info` 覆写直接旁路至空设备（单开模式下超过 24 小时仍自动放行一次时间戳刷新以维持缓存有效期，多开态全程旁路），同时放宽 `__info` 读取共享模式并在新包落盘瞬态窗口内短重试。
  - **`__data` 只读内核防删与瞬态恢复**：收紧 `__data` 只读打开共享位为 `FILE_SHARE_READ`，允许多进程并行只读并阻止读取期间被其他进程删除或覆写；对跨进程替换空窗期出现的瞬时文件缺失增加有界短重试。
  - **跨进程同行检测与完整包禁删护盾**：基于物理规范路径（自动消解目录联接）的内核命名互斥体识别同机多开实例；多开态下阻止删除完整有效的 `AssetBundles` 条目（引导引擎走原生内存加载回退），单开清理缓存与损坏包自愈照常放行。
  - **`Unity\Temp` 同卷按进程隔离**：将 `LocalLow\Unity\Temp` 按进程重定向至 `<游戏>_Data\com.unity.addressables\.cesium-temp\pid_<pid>`（只读游戏目录自动回退至 `LocalLow\Unity\Temp_cesium\pid_<pid>`），使热更落盘保持同卷原子换名；启动时自动清理已退出进程的残留临时目录，正常退出时清理自身目录并记录护盾统计摘要。

## [4.5.4] - 2026-12-19

### SDK 与运行时

- **贴图替换网关容错增强**：`AssetGateway` 对 `ImageConversion.LoadImage` 缺失、`TextureManager` 缓存字段解析失败与单图解码失败改为明确告警；纹理缓存字典支持按类型沿继承链自动回退解析，并新增 `ApplyVisibleLoaderOverrides` 舞台 `GLoader` 直挂能力。
- **启动期运行时兼容性探针**：新增 `RuntimeCompatibilityProbe` 并在首次进入模组初始化阶段自动执行，检测 `AstralParty.Runtime` 中被第三方工具注入的静态补丁类、共存的第三方模组框架程序集及关键贴图接口缺失，检出异常时输出 `[COMPAT]` 告警并汇总进 `RuntimeDump`。
- **修复 `Il2CppInteropService` 程序集缓存 TTL 计时**：改用 `DateTime.UtcNow.Ticks` 并仅在重建缓存时更新时间戳，避免 32 位 `TickCount` 回绕及高频查询导致缓存永不过期。

### 内置模组

- `PlayerBehaviorMod`（`1.1.1`）：
  - 修复同房间连续对局时下一把误继承上一把统计数据的问题：`matchKey` 优先使用服务端 `RoomInfo.info.StartTime`（并兼容观战模式回退）；对局结算后立即清理本地断点缓存文件，无可靠开局时间戳或观战/回放模式下不读写磁盘缓存。
  - 提前对局会话切换时机并从 `RoomInfo` 预登记英雄/怪物实体，避免开局早期事件与断线重连 `SyncRoomS2C` / 重连缓存 RPC 在场景就绪后被误清空；切局时同步重置 Tab 悬浮窗渲染缓存。
- `ContentPatcherMod`（`1.1.2`）：
  - 首次贴图同步输出耗时、成功/失败数量与缓存状态摘要；解码失败的资产自动跳过重复重试，避免轮询空转。
  - `TextureManager` 缓存持续不可用或被外部绕过时自动启用 `GLoader` 舞台直刷兜底；修复 `DebugLogging: true` 在默认 `Info` 日志级别下被过滤不输出的问题。
- `GameStallDetectorMod`（`1.0.1`）：
  - 优化异常堆栈来源归因：优先识别注入到游戏命名空间或全局命名空间的第三方静态补丁帧并归类为 `外来热更补丁(...)`，忽略异步堆栈分隔行，并将 `BattleShowDirector`、`StaticConfigure` 等全局命名空间游戏原版类准确归类为 `游戏本体(...)`。
- `PvePanelMod`（`0.3.2`）：
  - 修复右栏筹码刷新次数（`↻N`）在实机对局中不递增的问题（按同一选筹码流程中的不同 `Sn` 判定刷新），并将热键焦点检测的 `Application.isFocused` 隔离为独立 `NoInlining` 调用。
- `ShopRelicPeekMod`（`1.3.3`）：
  - 修复按下清空快捷键、离局或热重载配置后旧看板文本缓存未及时清除导致的短时闪回问题。
- `ActivityLogMod`（`2.4.0`）：卸载时自动退订全部 `GameEvents` 回调并同步启动日志版本号。
- 统一对齐 `FreeCameraMod`（`2.7.2`）、`TurnClockMod`（`1.4.3`）、`PveWaveForecastMod`（`1.1.1`）、`HubBridgeMod`（`1.0.3`）的模组声明与运行时版本号元数据。

## [4.5.3] - 2026-12-19

### 内置模组

- `ContentPatcherMod`（`1.1.1`）优化角色自定义动作图集加载性能，消除进图首次播放动作时的瞬间卡顿：
  - 新增 `PrewarmCharacterAnims` 配置项（默认 `true`，支持热重载）：在选人/房间界面、观战界面与进图初期按优先级（`Show` / `Idle` / `Walk` / `Walk-back` → `Fight-*` → 其余动作）由独立后台线程预读磁盘字节（上限 `64 MB`），并在主线程按每帧最多上传 `1` 页图集的预算分帧完成纹理上传与精灵切片；房间阶段已预热的纹理在进入对局时保持复用，退出对局返回大厅或登录界面后自动释放。
  - 新增 `CompressCharacterAtlases` 配置项（默认 `false`，支持热重载）：桌面端加载角色动作图集默认跳过主线程 CPU DXT5 显存压缩以加快首帧解码速度并保留锐利描边，低显存环境可手动开启。

## [4.5.2] - 2026-12-19

### 内置模组

- `CombatOddsMod`（`3.0.8`）新增攻方增伤 Buff 与新筹码结算支持，并完善多项战斗计算与同步细节：
  - 新增攻方造成伤害修正计算与面板明细展示：支持樱羽艾玛【拿出勇气（`3080101`）】（非叠层，支持多实例叠加）、筹码【仪礼剑（`5010001`）】（按层数累计）与筹码【甜点旗帜（`5010201`）】（按层数累计），同步作用于正式战斗、战前预估、手牌胜率预览、照【降神】追击（沿用普通战斗语境与主攻方来源口径）与【电磁炮】补刀；Buff 尾注会自动合并同名实例后再截取展示，并补充艾玛技能 `30802` 的日志识别。
  - 新增多项筹码与 Buff 规则支持：
    - 【安全气囊（`50086`）】：持有 ≥ 6 层充能且受到不少于当前生命值的伤害时，将本次伤害归零。
    - 【电磁炮（`50091`）】：主动挑战怪物且持有 ≥ 4 层充能时，独立展示战后补刀伤害（当前面板攻击向上取整的一半，叠加双方伤害修正）；玩家反击（`FightBack`）不显示该行。
    - 【迷幻海鲜汤（`50057`）】与【交错双鲤（`50059`）】：按离散骰面分布精确计算攻防与闪避（【迷幻海鲜汤】为 `1 / 6` 且同时作用于防/闪骰，【交错双鲤】仅攻击骰必为 `6` 并在战前预估中标记无法反击）；叠加摩西 PVP【破绽（`1250101`）】时仅截断攻防骰上限为 `3`，不影响闪避骰。
    - 新增潘大猛 PVP 被动【有好有坏（`1101101`）】（受到伤害 `+1`）、果冻大法师【法术反制（`10781201`）】（战斗外受到伤害 `-3`）及邦妮专属事件【隐匿调查】赋予的【隐匿（`1270202`）】（全队主动挑战怪物时在战前预估中按入战后目标标记层数增加攻击力）。
  - 修复战前预估中普通/鹰眼瞄具重复叠加标记受伤修正的问题（标记固定受伤 `+1`，仅在目标原本无标记时计入增量）。
  - 修正攻击牌回退费用以对齐 `3.3.0-2.0.0` 配表，并补齐【毒牙（`10011`）】（按目标【金鳞】层数最多削减 `2` 防）与【撕咬（`10012`）】（按【觉醒】层数最多 `+4` 攻）的手牌预览与已出牌区间识别。
  - 完善战斗状态同步：充能变化与照的 Buff 变更立即触发面板重算，出牌同步刷新时保留反击状态标记。

## [4.5.1] - 2026-12-18

### 内置模组

- `PlayerBehaviorMod`（`1.1.0`）新增局内长按快捷键「本局玩家数据」悬浮面板、Esc「本局数据」分页并优化昵称显示：
  - 新增 `enableStatsOverlay`（默认 `true`）与 `statsHoldKey`（默认 `Tab`，设 `None` 仅禁用快捷键）配置项，支持热重载：局内长按快捷键即可在顶层无阻塞弹出所有玩家的实时数据表（有效/原始伤害、累计获得星币、转出/收到星币、击倒怪物、被击倒次数），带入场/出场缓动动画，ESC 菜单打开、输入框获焦、窗口失焦或按下 `Alt+Tab` 时自动避让。
  - Esc 面板新增「本局数据」分页与「出牌记录」并列展示；出牌记录与本局数据均接入好友备注 UBB 剥离、动态列宽分配与 `AutoSizeType.Shrink` 自适应缩放，避免长昵称或带备注昵称截断。
  - 完善对局实时、断线重连与回放跳回合数据一致性：自动配对 PVE 商店 ATM 扣款/收款帧与汉娜技能 `30512` 转账，实时对账 `SyncRoomS2C` / 结算快照并写入本局轻量断点缓存，回放模式下支持任意前进/后退跳回合按帧精确重建。
- `AutoThanksMod`（`1.4.2`）：
  - 修复局内 Esc 面板玩家名称显示不完全的问题：剥离好友备注中的 FairyGUI UBB 颜色标签并按可用宽度动态扩展名称列，结合 `AutoSizeType.Shrink` 与两行折行完整展示长昵称；原生资料页跳转仍保留原始昵称参数。

## [4.5.0] - 2026-12-18

### SDK 与音频

- **按文件路径直传音频与多格式支持**：新增 `AudioService.LoadAudioFile` / `SupportsAudioFile`。Windows 原生 MCI 后端直接按路径播放 `.wav` / `.mp3`，Android 原生 `MediaPlayer` 后端直接按路径播放 `.wav` / `.mp3` / `.ogg` / `.m4a` / `.aac` / `.flac`，无需在启动阶段整首解码 PCM。
- **动态 BGM 状态切换与平滑过渡**：`AudioEvents` 新增 `CurrentBgmStateName` 实时状态跟踪；同一 BGM Bank 内 Wwise State 变化（如地图阶段切换或大厅切至商店/房间/抽卡）时，命中同一文件保持连续播放不重头起播，目标文件变化时自动执行淡出 → 静音点换曲 → 淡入，并保留战斗挂起后的多槽位续播机制。
- **独立单轨 BGM 音量联动**：Windows、Android 与 Unity 后端支持独立单轨 BGM 音量控制，实时同步游戏设置面板的主音量与音乐音量而不影响全局 `AudioChannel.Bgm` 通道音量；退出游戏时直接停播自定义 BGM 且不写回原版 Wwise 音量，避免退出瞬间音量突增。
- **Android 音频增强**：`AndroidAudioBackend` 支持 BGM 挂起/续播槽位，并在应用切至后台或锁屏时自动暂停自定义 BGM、回到前台后自动恢复。

### 内置模组

- `ContentPatcherMod`（`1.1.0`）：
  - Windows 与 Android 均支持在启动门前提前注册音频规则，使登录界面（`Audio:BGM_Login`）与大厅（`Audio:BGM_Home`）音乐在首次进入时无缝生效，并复用启动计划保持曲目播放进度。
  - 支持在 `content.json` 音频条目中使用声明式 `"States"` 字段（支持 `{{Token}}` 模板变量）以及同目录 `<FromFile>.states.txt` 旁车文件（支持明文状态名与 Wwise 十六进制短 ID）配置分阶段动态 BGM 切歌。

## [4.4.8] - 2026-12-17

### 内置模组

- `StarCoinShopMod`（`2.1.0`）一键购买体验优化与状态修复：
  - 新增 `suppressRewardPopup` 配置项（默认 `true`，支持热重载）：通过 `RpcCallbackHub` 拦截批量购买期间的 `BagItemChangeS2C` 推送并将 `IsNotShow` 置 `true`，跳过逐件弹出的物品奖励确认窗，背包、星币、红点与货架刷新照常更新。
  - 修复批量购买进行中退出商店后再次进入时，「一键购买」按钮停留在「购买中 (i/n)」且不可点击的问题：独立维护按钮状态并在重新挂载或复用按钮时即时同步文本、字号、灰显与可点击态，同时为购买协程补齐 `try / finally` 状态复位兜底。

### 独立工坊模组

- `McpBridgeMod`（`2.2.1`）修复重连与移动阶段待决策恢复、补全战斗状态文案并完善筹码图标信息。

## [4.4.7] - 2026-12-17

### 加载器

- 更新检查新增 CNB 国内官方镜像源（`cnb.cool/aspatoys/CesiumLoader`）：默认 `updateCheckMirror = "auto"` 策略现优先经 CNB 检查版本清单，失败时自动回退至 GitHub 直连与 `gh-proxy.com`，同时支持显式配置 `"cnb"`。

## [4.4.6] - 2026-12-15

### SDK

- 修复安卓端调用 `SdkManifest.ExportSidecar()` 时将已安装模组的 `<ModId>.json` 元数据覆写为默认 `1.0.0` 版本（导致模组市场重复提示更新）的问题：新增 `SdkInfo.TryManifestOf(Assembly)` 区分真实声明的 `[ModManifest]` 与兜底默认值，读取失败或未声明时不再覆写既有 sidecar 文件。
- `ModHost` / `ModRegistry` 在无法读取程序集级 `[ModManifest]` 时回退使用 `ModBase` 的 `Version` / `Author` / `Description` 注册运行时上下文。

## [4.4.5] - 2026-12-15

### 内置模组

- `CombatOddsMod`（`3.0.6`）进战前胜率模拟、预估面板开关与摩西【破绽】提示：
  - 新增 `ShowPreBattlePreview` 配置项（默认 `true`，支持热重载），可独立控制遇到目标选择是否挑战（`STEP_CHALLENGE`）阶段是否显示战前胜率预估面板，避免在需要查看左侧怪物属性栏时产生遮挡。
  - 完善进战前（`STEP_CHALLENGE`）交战属性模拟：除星币锤、手电筒（仅对怪物）与满血美工刀外，新增模拟普通瞄具（`50052`）/ 鹰眼瞄具（`50044`）进战上标记与标记加攻、运动手环（`50073`）、佐茶蛋糕（`50049`）、肾上腺素-高效（`50024`）禁反击、邦妮对标记怪加攻、希罗（`307`）对【不正确】目标加攻、娜蒂斯【威压】手牌差加攻、摩西【精密攻击】及超天酱【粉丝】减攻，并在面板标注模拟攻击力与进战加成明细。
  - 新增摩西 PVE 技能印记【破绽（`1250201`）】识别与醒目提示：怪物携带【破绽】攻击摩西时按攻骰必为 0 结算（必闪）并在主结论下方提示「怪物带摩西【破绽】：攻骰必为0（必闪）· 摩西将反击」；摩西攻击带【破绽】怪物时按防骰必为 0 结算并提示；同时支持 PVP【破绽（`1250101`）】攻防骰上限 3 的计算（含【闪避反击】手牌预览）。

## [4.4.4] - 2026-12-15

### 内置模组

- `CombatOddsMod`（`3.0.5`）战斗胜率显示与投骰同步修复：
  - 新增确认战斗弹窗（`STEP_CHALLENGE`）开战前胜率预估：自己或队友踩到目标尚未点击「战斗」确认时，即基于双方实时面板攻防、条件筹码加攻（星币锤、满血美工刀及对怪手电筒）、实时血量与 Buff/照追击/怪物击杀星币显示胜率预估，并同步输出至 `BattleOddsFeed`；隐藏窗口看棋盘时自动暂隐，点击「离开」关窗后立刻清空，确认开战后无缝过渡至正式战斗读数。
  - 修复 `BattleS2C` 早于 `FightWindow` 打开到达时覆盖层首帧漏显的问题，窗口可见后自动挂载覆层。
  - 修复攻方比骰点动画期间因 `BattleThrowDiceS2C` 早于 `BattleS2C` 到达而误用未加骰点的旧快照按 0 骰点计算、导致击杀率骤降后再回弹的问题：正数骰点待 `BattleS2C` 同步最终攻击后再切换为已投骰状态，投骰动画期间保持期望分布计算（同时保留摩西【破绽】有效 0 点的即时识别）。

### 独立工坊模组

- `McpBridgeMod`（`2.2.0`）补全卡牌、角色技能、怪物、筹码与 Buff 描述信息，并新增 `aptmcp_lookup` 查询工具。

## [4.4.3] - 2026-12-14

### 原生崩溃转储与看门狗

- 修复致命崩溃（特别是 `0xC00000FD` 栈溢出或持锁异常）导致产出 `0 B` `.dmp` 且缺失 `.txt` 崩溃报告的问题：
  - 启动时预创建拥有独立 1 MB 栈空间的专用转储线程，崩溃现场不再在已耗尽的异常线程栈上执行 `MiniDumpWriteDump`。
  - 崩溃与按需转储均使用无锁 x64 栈回溯（`RtlLookupFunctionEntry` / `RtlVirtualUnwind`）记录前 32 帧 `模块+0xRVA`，优先落盘 `.txt`、结构化 `.crash.json` 与飞行记录后再写入 `.dmp`；若 `.dmp` 写入失败或为空则自动清理并在报告中记录 `dumpStatus` 与 Win32 错误码。
- 新增轻量无堆原生飞行记录（Flight Recorder，`CSFL` v1 环形缓冲），在崩溃与卡死转储时同步导出 `crash\flight-<会话>.bin` 记录近期引导、看门狗与异常时间线。
- 修复原生主线程看门狗在帧率上限等待（`WaitForTargetFPS`）场景下因 1 Hz 采样命中同一 `RIP`/`RSP` 触发误报 hang dump 的问题：引入 `QueryThreadCycleTime` 周期增量判断，仅在主线程真实停止执行时计入停滞。

### 独立工坊模组

- `McpBridgeMod`（`2.1.1`）纳入仓库维护；修复效果牌误输出战斗费用并补充每回合出牌配额字段。

## [4.4.2] - 2026-12-13

### SDK 与资源管线

- `CesiumLoader.SDK.Assets.AssetGateway` 性能优化与扩展：
  - 纹理、音频、视频与卡牌渲染拦截器派发改为无锁写时复制快照，消除高频派发路径上的锁竞争与每帧数组拷贝。
  - `RefreshVisibleLoaders` 新增按指定 Key 集合增量刷新重载，默认不再清空未命中的游戏原版 `ui://` 资源。
  - `CreateNTexture` 新增可选 DXT5 块压缩重载（桌面端 4 像素对齐的非可读贴图自动启用压缩），降低角色动画图集显存占用。
  - 新增 `PauseIdleCustomUsmBridges` 及自定义 `.usm` 动态卡面解码桥的播放器/材质就绪缓存，自动暂停长期不在画面中的动态卡面解码并减少每帧重复状态脏化。

### 内置模组

- `ContentPatcherMod`（`1.0.2`）性能重构与 UI 小人全覆盖：
  - 角色动作图集改为按需懒加载、同图集路径纹理去重、桌面端启用 DXT5 压缩并在切出对局时自动释放已加载纹理与精灵，同时支持多页图集（`meta.pages` 与单帧 `page` 字段）。
  - 修复战斗界面小人动画掉帧、速率偏慢与循环末尾卡顿：`BattleActor` 与地图角色改为直读游戏容器（对局中不再全场景扫描），静态缓存反射成员并按原版 `Sprite` 实例缓存动作与帧序号；直读 `PlayableGraph` 根速率与 `DirectorWrapMode.Loop` 以精准同步房间/回放倍速、顿帧与循环态，并兼容原版动作拼写差异与变体后缀（如 `Fight-idle-defence`、`Elecitricshock`、`Fight-attack-*`、`Idle2`）。
  - 补全进地图前加载与选人界面（`UIRoomHeroPanel`）、观战加载界面（`UIWatchPanel`）、局内弹窗（`CharacterAssetManager`）及大厅/商店/抽卡预览（`ExternalAssetManager.PlayAnimationInUI`）中的小人替换。
  - `VideoApplier` 改为按已追踪卡牌列表同步并定时暂停闲置 `.usm` 解码桥；`TextureApplier` 仅刷新当次变更命中的可见 `GLoader`。
- 新增内置模组 `PlayerBehaviorMod`（`1.0.0`，玩家行为统计）：
  - 在局内 Esc 界面提供玩家行为统计面板，内置出牌记录（支持效果牌、战斗攻防牌、快速跟牌及对手战斗牌自动解析），支持按玩家筛选、正倒序排列与卡牌效果预览，兼容正常对局、观战与回放。
  - 支持在 `mods/PlayerBehaviorMod/config.json` 中热重载配置（`enabled`、`defaultIncludeSelf`、`includeSkills`、`newestFirst`、`maxRecords`）。

## [4.4.1] - 2026-12-13

### 内置模组

- `CombatOddsMod`（`3.0.4`）新增实时观战主动技能 CD 查询与胶囊显示支持：
  - 将实时观战与本地回放及离线教学模式（`MapType` 2/10）解耦，实时观战处于对局进行态时照常通过 `GetHeroInfoC2S` 查询并在左上角头像侧边显示技能 CD 胶囊（手牌数胶囊自动紧排右侧）；本地回放与教学局仍不外发查询且保持隐藏。
  - 通过 `RpcCallbackHub` 订阅 `WatchRefreshRoomStateS2C`（兼容进房时的 `Room.Predicts` 技能释放动作与 `RoomInfo.Players` 玩家列表回退）与 `RoundStartS2C`（按轮次去重），配合 500ms 有限次观战补查与 `UpdateHeroAttrS2C` 冷却变化刷新，使进观战初值、局内释放、被动减 CD 与回合推进均即时同步。
  - 跟踪 `RoomInfo` 实例与 `RoomStateType.RUNNING` 切换以可靠清理离局、结算及同房间再战时的跨局状态；关闭 `ShowSkillCooldown` 开关时同步停止外发冷却查询，热重载开启后立即补查。

## [4.4.0] - 2026-12-13

### 下行 RPC 回调协调与防抢占保护

- 新增 `CesiumLoader.SDK.Networking.RpcCallbackHub`：为任意下行 `Core.Net.*S2CRPC` 槽位提供多模组共享的无冲突只读订阅（`Subscribe<TRpc, TModel>`）与优先级拦截管线（`Intercept<TRpc, TModel>`）。同一槽位仅占单层包装，切局重置自动重挂，遇第三方旧模组套在外层时通过委托链识别自动礼让，并直接绑定真实目标方法以兼容 HybridCLR 热更委托。
- 新增 `CesiumLoader.SDK.Networking.RpcCallbackGuard` 与 `RpcDelegateChain`：随 `ModHost` 自动启动下行 RPC 回调巡检，识别多模组互相包装导致的委托闭环或异常套娃深度，记录冲突程序集与成环节点并在触发栈溢出前自动回退到原版游戏处理器；`GameEvents` 内部挂钩同步升级为委托链感知礼让与安全重挂。
- `CesiumLoader.Analyzers` 新增 `CESIUM006` 编译期规则，拦截直接向任意下行 `*S2CRPC.On*ServerCallBackAsync` 槽位赋值的写法并引导迁移至 `RpcCallbackHub`。

### 内置模组与仓库精简

- `CombatOddsMod`（`3.0.3`）、`AutoThanksMod`（`1.4.1`）与 `TurnFocusMod`（`1.6.1`）的下行 RPC 回调全部迁移至 `RpcCallbackHub.Subscribe`，与其他模组共存不再发生回调槽位冲突。
- `FontMod`（`1.1.1`）将异常清理路径中的 `UnityEngine.Object.Destroy` 抽离为独立的 `NoInlining` 辅助方法以符合 HybridCLR ECall 隔离规范。
- 移除独立 MCP 桥接组件（`mcp/` 及对应发布产物）、已被 `ContentPatcherMod` 取代的旧皮肤模组与废弃开发探针工程。

## [4.3.1] - 2026-12-13

### MCP 本地 Streamable HTTP 直连服务

- `McpBridgeMod`（`2.0.0`）升级为游戏进程内直出本机 **Streamable HTTP** MCP 服务端（默认端点 `http://127.0.0.1:24810/mcp` 与健康检查 `/health`），主流 MCP 客户端无需额外启动外部 stdio 进程即可直接连接使用；同时保留可选的 `AstralParty.Toys.MCP.exe` 与 `enableLegacyFileBridge` 开关以兼容旧版 stdio 客户端。
- 基于非阻塞 `Socket` TCP 在游戏主线程每帧驱动（零后台线程），按需采集局面快照并内置内存环形缓冲（默认关闭周期性文件刷写）；`aptmcp_pending(waitMs)` 支持事件驱动长轮询，新增游戏内只读日志工具 `aptmcp_dev_logs`。
- 仅监听 `127.0.0.1` 回环地址，内置 `Host` 与 `Origin` 安全校验及可选 `authToken` Bearer 鉴权；多开端口占用时自动顺延探测，并在 `%LocalAppData%\AstralParty_ModLoader\agent\endpoints\<pid>.json` 写入轻量端点发现文件。

### 内置模组

- `LanguageUnlockMod`（`1.1.0`）适配安卓国服与安卓日服多语言切换（含中文文本表补齐、横幅对齐与多端语言运行期兼容）。
- `CombatOddsMod`（`3.0.2`）对齐掉线状态 HUD 指示器在实机对局、回放与观战模式下的原生断线状态口径（回放/观战不再排除己方槽位），并支持回退读取 `UICom_PlayerInfo.isOnline`。
- `AutoThanksMod`（`1.4.0`）新增 `skipOfflinePlayers` 配置项（默认 `true`），自动跳过对局结算前仍处于掉线状态的玩家点赞，重连后自动恢复，并在 Esc 与英雄面板中同步展示掉线状态。

## [4.3.0] - 2026-12-12

### 原生加载器与架构精简

- 移除桌面端实验性托管引导（`CesiumLoader.Bootstrap` 及 `useManagedBootstrap` 分支），桌面端统一由原生编排路径加载 SDK 与模组；旧 `doorstop_config.json` 中残留的相关字段会自动忽略，保持向下兼容。
- 全面加固 Unicode / 中文路径处理：移除原生路径转换中的系统 ANSI 代码页（`CP_ACP`）依赖，解决非简体中文系统下启用 TapTap 绕过或中文游戏目录（如 `吉星派对_Data`）触发异常退出的问题；MCI 音频播放新增 8.3 短路径回退。
- 补全引导线程与后台线程异常防线及 `std::set_terminate` 崩溃落盘，单个可选阶段异常不再中断游戏启动。
- 修复多项原生并发、ABI 与生命周期问题：
  - 保留模组依赖拓扑加载顺序，确保存在前置依赖的模组严格按拓扑序加载；补齐引导线程 `il2cpp_thread_detach` 与加载期真实时钟超时计时。
  - `version.dll` 代理修正 `GetFileVersionInfoByHandle` 4 参 Win32 签名并改用 `InitOnceExecuteOnce` + `GetSystemDirectoryW` 线程安全加载系统 DLL。
  - 变速引擎改用无锁 Seqlock 保证多时间源快照一致性并改为精确队列启用 MinHook；文件系统重定向、音频与视频钩子补齐 `GetLastError` 与重入深度 RAII 保护，跨卷多开 profile 自动跳过无效硬链接播种。
  - 修正 TapTap 与 Steam 绕过中 `il2cpp_runtime_invoke` 值类型未装箱参数传递与 ABI 校验，默认关闭高风险 `bypass_lobby_hasvalue`。
- 加固本地 IPC 与更新检查安全：
  - Debug Shell Named Pipe 限制为当前登录用户 SID 访问控制列表（DACL）并启用 `OVERLAPPED` 超时与请求大小上限；配置改写区分缺失与瞬时占用，防止覆盖现有 `doorstop_config.json`，修复带尾随注释的 JSONC 补丁写入。
  - 音频与置前 UDP 通道强制校验回环来源与本地盘符绝对路径，拒绝 UNC/设备路径与控制字符，窗口操作改用异步 API 防跨线程阻塞。
  - 更新检查改用 System32 安全加载 `winhttp.dll`、禁止 HTTPS→HTTP 降级重定向，支持 TLS 1.3→1.2 自动回退并防并发检查线程耗尽。

### 托管 SDK 与编译期分析器

- 修复 `ModHost` 场景生命周期回调签名匹配问题，使覆写 `OnSceneLoaded(Scene, LoadSceneMode)` 与 `OnSceneUnloaded(Scene)` 的模组正常接收事件，并确保启动门等待期间退出也会触发 `OnUnload()`。
- 修复 `NativeAudioBackend` / `AndroidAudioBackend` / `UnityAudioBackend` 双重检查锁竞态、`MainThreadDispatcher` 真实时钟超时与单帧递归 `Post` 预算上限、`CoroutineService` 半初始化发布、`RpcGate` 轮询竞态、`ModConfig.TryGet<T>` 类型失配误判、`GameEvents` 跨局 Sn 缓存清理、`BootMascotPool` 跨线程 ECall 调用以及 `AssetGateway` 动态卡面自定义 `Material` 释放。
- 升级 `CesiumLoader.Analyzers`（`CESIUM001`–`CESIUM005`）：新增禁止 `[DllImport]`、`ReflectionTypeLoadException.Types`、`ManualResetEventSlim.Wait`、`Volatile.Read/Write`、`Monitor.TryEnter`、`EventInfo.Add/RemoveEventHandler` 与流式 `System.IO.File` 工厂方法，扩展 `CESIUM003` 复合赋值与 `CESIUM004` 对象创建/`catch`/`finally` 检查，并将其正式接入 `CesiumLoader.SDK` 作为编译期闸门。

### 内置模组

- `CombatOddsMod`（`3.0.1`）新增局内队友掉线状态 HUD 指示器，在玩家侧边栏实时标注断线/托管队友状态并支持配置开关。

## [4.2.8] - 2026-12-11

### 内置模组

- `CombatOddsMod`（`3.0.0`）重构局内左上角玩家侧边 HUD 与怪物信息显示：
  - 玩家头像右上侧（昵称条上方）以游戏原生九宫格灰底/黑描边胶囊与原生时钟/卡牌图标横向并排显示主动技能冷却与剩余手牌数，按就绪（绿）、下回合就绪（琥珀金）、冷却中（珊瑚红）分色，并附带切换脉冲动效；避让看牌模组展开区域，避免遮挡。
  - 新增棋盘怪物击杀星币奖励胶囊（`ShowMonsterKillGold`，默认开启），复用游戏原生 `Com_Icon_Gold` 图标并紧排在怪物名字行/怪物 CD 右侧，同步在战斗面板显示击倒奖励明细；实时计入小偷（`1001`）携带的夺取星币与大盗（`1070`）【意外之财】/【盗亦有道】的偷取与额外 `+6` 星币奖励。
- `StarCoinShopMod`（`2.0.0`）适配新版兑换商店界面（`StoreExchangePanel`）：
  - 改用游戏原生圆角确认按钮（`Common|Button_ConfirmRounded`），标题居中显示，并增加弹出入场、悬停缩放、点击反馈与购买完成脉冲动画，同时兼容旧版推荐商城布局。
- `UpdateNoticeMod`（`2.0.0`）统一更新详情弹窗与右上角提示条（Toast）视觉风格：
  - 详情弹窗改用与提示条一致的白色圆角浅色卡片、双层柔和阴影、状态圆环图标、中部浅灰信息区、主次分明按钮与底部状态强调条。

## [4.2.7] - 2026-12-11

### 内置模组

- `AutoThanksMod`（`1.3.0`）新增局内单人跳过自动点赞控制：在局内 Esc 菜单左侧面板与玩家详情弹窗中显示本局其他真人玩家的账号头像、角色角标与昵称，支持按玩家一键切换「自动赞 / 本局不赞」（跨局自动重置，被跳过玩家在结算页仍保留手动点赞按钮）。
- `AutoThanksMod` 新增 `skipMutedPlayers`（默认开启，与原版局内屏蔽表情列表联动跳过自动点赞）、`excludedPlayerIds`（跨局永久跳过 UID 列表）及 `allowOpenProfileInEscMenu`（默认开启，在局内 Esc 菜单提供「资料」按钮直接打开游戏原生玩家资料页）配置项。

### 原生加载器、SDK 与音频资源补丁

- 修复原生 `AkSoundEngine.PostEvent` 钩子重载解析，同时匹配参数 0 与参数 1（`UnityEngine.GameObject`）并新增字符串事件名（Wwise FNV-1 哈希）重载；拦截音频播放时返回高位非冲突 Playing ID（`0x7FFFFFFF`）。
- 修复 `AssetGateway` 从 `BankDict` 读取 `PlayEventId` / `StopEventId` 的 BGM 事件豁免映射，并在 `ContentPatcherMod` 音频补丁中补充 Wwise 哈希回退与 BGM 保护。

## [4.2.6] - 2026-12-11

### MCP 桥接工具（可选发布包 `cesium-agent-mcp`）

- 随 Release 正式产出独立可选包 `cesium-agent-mcp-4.2.6.zip`（包含 `win-x64` 自包含单文件 `AstralParty.Toys.MCP.exe`、游戏内桥接模组 `mods/AstralParty.Toys.MCP.Mod/` 与快速上手 `README.md`）及 `AstralParty.Toys.MCP.*.nupkg`（标准 `PackageType=McpServer` 工具包）。
- MCP 服务端全面迁移至官方 `ModelContextProtocol` C# SDK（2.1.0）与 .NET Generic Host，48 个 `aptmcp_*` 工具按领域拆分为强类型 `[McpServerTool]` 声明，支持客户端取消信号与最新 MCP 协议协商，并保留 `--agent-dir` / `--timeout` / `--print-config` 命令行参数。

### SDK 与内置模组

- `GameEvents` 新增 `GameFinishReceived` 事件（`EventCount` 更新为 `33`），广播完整的 `GameFinishS2C` 结算协议对象；修复 SDK XML 文档引用。
- `HubBridgeMod`（`1.0.3`）改由 `GameEvents.GameFinishReceived` 接收对局结算，不再直接覆写 `OnGameFinishS2CServerCallBackAsync` 槽位。
- 加固 `FreeCameraMod`、`CombatOddsMod`、`CharacterTransparencyMod`、`PvePanelMod`、`FontMod`、`ToysBadgeMod` 与 `ContentPatcherMod` 中 Unity ECall 调用隔离，统一通过 SDK `UnityTime` 或 `[MethodImpl(NoInlining)]` 辅助方法调用。

### 工具链

- 进程外工具链（`apcsm` CLI、`AstralParty.Toys.MCP` 及辅助工具）与 `apcsm new` 工作流模板升级至 `.NET 10`；游戏内热更加载器组件、SDK、分析器与模组维持 `netstandard2.0`。

## [4.2.5] - 2026-12-10

### 原生加载器

- 修复慢盘或冷启动场景下加载器启动崩溃（`0xC0000005`）：在 `il2cpp_init` 完成前不再提前轮询调用 `il2cpp_domain_get()`，改为结合 `il2cpp_init` / `il2cpp_init_utf16` 钩子、`il2cpp_set_config` 后置哨兵与无副作用只读探针（`il2cpp_get_corlib` / `il2cpp_is_vm_thread`）确认 IL2CPP 运行时就绪后再获取 root domain，超时计时改用真实墙钟以避开基础变速倍率影响。

## [4.2.4] - 2026-12-10

### SDK

- `ModHost` 自动挂钩 `UnityEngine.Application.quitting` 退出事件：游戏正常退出时，在主线程按逆序自动执行全部已注册模组的 `ModContext.Cleanup()` 与 `ModBase.OnUnload()`（单模组异常独立隔离、幂等防重入），并停止主线程泵与后台配置轮询线程，避免带有网络或后台线程的模组在 `il2cpp_shutdown()` 阶段阻塞游戏退出。

### 原生加载器

- 新增 `il2cpp_shutdown` 退出超时守护：挂钩 `GameAssembly.dll!il2cpp_shutdown`，按真实墙钟计时（不受变速倍率影响），正常退出记录耗时，若因托管线程阻塞原生 I/O 导致超过 5 秒仍未返回则写入告警日志并强制结束进程，避免窗口关闭后进程残留、Steam 持续显示「正在运行」（附加调试器时自动跳过强杀）。

## [4.2.3] - 2026-12-09

### 原生加载器

- 加固进程退出流程：
  - `DllMain(DLL_PROCESS_DETACH)` 在进程终止阶段跳过 MinHook 摘钩与堆销毁，避免 Loader Lock 期间死锁导致关闭游戏窗口后进程残留、Steam 持续显示「正在运行」。
  - 控制台关闭事件（`CTRL_CLOSE_EVENT`）与 Debug Shell `exit` 命令统一经由向主窗口投递 `WM_CLOSE` 并辅以 3 秒真实时间超时 `TerminateProcess` 兜底；经 Named Pipe IPC 调用 `exit` 时先完成 JSON 响应回写再触发退出。
- 补全加载器全生命周期日志记录：记录 `DLL_PROCESS_ATTACH`（含 PID/TID）、`CesiumLoaderStart` 引导启动、控制台宿主状态、Debug Shell 与 IPC 停止、退出请求与超时兜底，以及 `DLL_PROCESS_DETACH` 阶段的无锁直写落盘。
- 原生卡死看门狗改为强制开启：始终启用卡死看门狗并忽略旧配置中的 `nativeWatchdogEnabled: false`，Debug Shell 不再允许将其关闭。

### 游戏适配

- 同步 2026-12-09 游戏 `3.3.0-2.0.0` 热更的 `AstralParty.Runtime.dll` 编译引用与 MVID，随发布重编 SDK 与全部内置模组。

## [4.2.2] - 2026-12-09

### 模组

- `SpeedHackMod 3.1.0`：
  - 跳过大厅主背景、底层全局背景、名片背景与动态卡面等常驻循环 UI 视频，保持其原速播放，修复开启变速后因多路 SofdecPrime 软解视频挤占单条解码线程导致约 3 秒后大幅掉帧的问题；战斗技能演出、抽卡动画等一次性视频仍正常随倍速加速。
  - 新增超高分辨率一次性视频的单线程软解像素速率上限，并在控制器复用切换回常驻视频时自动还原倍速与 `maxFrameDrop`。
  - 精简视频同步与跳过日志，按视频键与组件峰值去重输出。

### SDK

- `ModHost` / `ModConfig` 配置热重载轮询迁至独立后台线程（`CesiumConfigPoller`），主线程仅在配置文件实际发生外部变更时应用并派发 `Changed` / `OnConfigChanged`，消除主线程每秒同步读取全部模组配置引起的周期性帧间隔尖刺。
- 扩展 `GameActions` 与新增 `GameOperationProbe`，完善 `3.3.0-2.0.0` 局内操作探测与窗口交互支持。

### 工具与 MCP 桥接

- 同步更新 `AstralParty.Toys.MCP` 与 `AstralParty.Toys.MCP.Mod` 工具命名（`aptmcp_*`）与 `3.3.0-2.0.0` 窗口支持。

## [4.2.1] - 2026-12-08

### 模组

- `CombatOddsMod 2.9.2`：
  - 适配新增闪避点数防御牌【闪避反击】（`10014`，闪避骰点 `+2`），战斗预测计入 `BattleRole.DodgePoint` 及手牌已出闪避加成并在覆盖层展示闪避点数加成提示。
  - 手牌概率预览在防守选牌阶段支持 `EffectType.Dodge` 卡牌，显示打出该牌后选择闪避的存活概率；同时修复混合打出普通防牌与闪避点数牌时防牌区间窄化中断的问题。
- `LanguageUnlockMod 1.0.3`：基于国际服 `3.3.0-2.0.0` 客户端重新生成英 / 日 / 繁三语正文数据包与界面文案 XML（覆盖新增卡牌、活动与剧情文本）。
- `ExtremeDifficultyMod`：改为反射读取 `StaticGlobalData.ROOM_PVELOCK_LEVEL`，兼容 `3.3.0-2.0.0` 热更版本。

## [4.2.0] - 2026-12-08

### 游戏适配与资源

- 适配游戏 `3.3.0-2.0.0` 热更版本：同步最新游戏热更引用程序集并全量重编 SDK 与全部 28 个内置模组。
- 更新默认卡面皮肤包（`cesium-default-skins.zip`）：新增 7 张卡面与事件图（`UT_HandCard_10014`、`21032`、`21033`、`21034`、`UT_Event_30208`、`30209`、`UT_MapEvent_32124`），总计 205 张。

### 加载器与分发

- 精简正式版发布包（`cesium-loader.zip`）：不再内置 `.pdb` 符号文件；完整原生与托管 `.pdb` 符号随调试版发布包（`cesium-loader-debug.zip`）提供，SDK 符号另随 `cesium-sdk-tools.zip` 提供。

### SDK

- `AssetGateway` 贴图加载新增 PNG 尺寸预检：在解码前对照当前图形设备的最大纹理边长，自动拦截超限自制贴图并输出清晰提示。

### 模组

- `ToysBadgeMod 1.0.3`、`HubBridgeMod 1.0.2`：适配 `3.3.0-2.0.0` 移除 `StaticGlobalData.GAME_ZONE_TYPE` 后的区服判定，兼容新旧游戏版本。
- `CombatOddsMod 2.9.1`：同步 `3.3.0-2.0.0` 卡牌点数下限调整（`10003`/`10004` 为 `2~6`、`10005`/`10006` 为 `3~10`、`10007` 为 `4~20`），并支持新 Buff `6020102`【餐点护盾】（下次受到伤害 `-3`）。

## [4.1.20] - 2026-12-07

### 模组

- 新增内置模组 `GameStallDetectorMod 1.0.0`（游戏卡死监测）：
  - 只读监测 `Core.Net.RPCMsgManager` 推送队列阻塞（默认阈值 `5` 秒）、上行 C2S 请求超时悬空、轮到己方回合无操作入口与局内对局/战斗停滞，全程按真实时间计时，不受变速倍率影响。
  - 捕获 Unity 错误/异常与 UniTask 未观察异常，并默认经由后台异步批量线程将游戏原生 `Debug.Log` / `Warning` 输出镜像至按进程/多开档案隔离的独立日志文件（`stall-detector-*.log`），避免多开实例覆盖 `Player.log`；触发告警时自动附带顶层界面、最近对局事件（默认 `100` 条，可配置）与关联异常归因，并支持按 `F9` 手动导出诊断快照。
- `UpdateNoticeMod 1.1.0`（加载器更新提示）：
  - 发现新版本时改为在游戏左上角弹出非遮挡提示条（含底部进度条，默认 `5` 秒自动淡出收回），点击提示条或按 `F8` 打开完整详情面板；同一版本每次启动仅提示一次。

### 工具

- `check-hotupdate-apis.ps1` 增补热更侧 AOT 裁剪检查项：`EventInfo.AddEventHandler` / `EventInfo.RemoveEventHandler` 与 `Monitor.TryEnter`。

## [4.1.19] - 2026-12-06

### SDK

- 新增 `AndroidAudioBackend`：当移动端裁剪 `UnityEngine.AudioSource` / `AudioClip` 时，`AudioService` 自动回退至安卓原生 `android.media.MediaPlayer` 播放本地音频，支持 6 槽位短音效并发池、循环背景音乐（BGM）、语音（Voice）与独立音量控制。

## [4.1.18] - 2026-12-06

### 加载器

- 新增 Debug Shell 本地命名管道 IPC（`\\.\pipe\cesium-shell-<pid>`，仅限本机访问）：在 `doorstop_config.json` 中启用 `debugShell` 后自动监听（无需同时开启 `consoleEnabled` 控制台窗口），支持 CLI 与外部开发工具以无窗、非交互方式执行 `status`、`mods`、`mod <id>`、`logs`、`config`、`exit` 等指令。

### SDK & 分析器

- 新增 Roslyn 编译期静态分析器 `CesiumLoader.Analyzers`（随 SDK 工具包与 `apcsm new` / `apcsm refs` 分发），在编译阶段检查热更裁剪 BCL API（`CESIUM001`）、文件流类型限制（`CESIUM002`）、覆盖 SDK 托管网络回调告警（`CESIUM003`）、同方法 `try` 块内直接调用 Unity ECall 告警（`CESIUM004`）与热键配置键命名检查（`CESIUM005`）。
- `ModConfig` 新增 `[ModConfigDefaults]` 特性与 `ExportJson()` 方法，支持从配置默认值与注释元数据直接生成带 `_comments` 的 `config.json`。
- 新增 `FairyGuiHelper`（输入框焦点检测、按名称/路径查找组件、安全创建 UI 包对象、运行时 UI 节点树与悬停节点快照）及 `CesiumLoader.SDK.Testing`（`ReplayFrameReader` 与 `GameEventSimulator`，支持离线读取 `.replay` 帧或单条 S2C 消息驱动 `GameEvents`），并补齐 `GameCommands` 常用协议命令号常量。
- SDK 工具包随附 `AGENTS.md` 模组开发指南。

### CLI (apcsm) & MCP

- `apcsm` 扩展全流程模组开发命令：新增 `refs`（拉取或刷新 SDK、分析器与游戏热更程序集）、`sync`（同步清单、能力声明与默认 `config.json`）、`check`（对齐 Toys 导入规则的目录与 `.zip` 预检）、`deploy`（构建并部署至本机游戏模组目录）、`logs`（查看最新加载器与模组日志）及 `shell`（连接运行中游戏的 Debug Shell 管道执行指令）；增强 `new`、`build` 与 `package`（自动写入项目版本号、附带打包 `config.json` / `data/` / `sounds/`、支持 `--stable-alias`）。
- `AstralParty.Mcp` 与 `AstralParty.AgentMod` 新增只读开发诊断工具：`astral_dev_mods`、`astral_dev_diagnostics`、`astral_dev_inspect_ui`、`astral_dev_logs` 与 `astral_dev_shell`。

## [4.1.17] - 2026-12-06

### 模组

- `CombatOddsMod 2.9.0`（战斗胜率助手）：
  - 支持森秋幻境新 Buff 与补充受伤/上限/免疫效果：计入【圣剑守护】（受到伤害 `-2`）、【多刺】（攻方下次攻击无视防守方防御力，仅保留防御判定骰）、【磨刀石】/【自适应核心】（受到伤害 `-1`）、【人人平等】（下次受到伤害 `-10`）、【坚固】（单次最多受到 `1` 点伤害）以及【无敌】/【格挡】/【遮蔽气息】（伤害归零）。
  - 新增角色 **照** PVE【降神】追击伤害计算与显示：队友带有【降神】时，按照实时面板攻击、有效【狐光】层数与目标面板防御计算主攻未击杀时的追击伤害（自动排除已被主攻消耗的一次性受击 Buff，预览未打出的 `≥2` 费攻击牌时同步计入新增【狐光】），并同步体现在战斗胜率面板、手牌击杀率预览与 `PvePanelMod` 战斗读数中；PVE 游玩或观战照本人时，在右下角技能按钮上方显示实时追击攻击、狐光层数与当前【降神】目标（可通过 `ShowZhaoPursuit`、`ZhaoPursuitFontSize`、`ZhaoPursuitOffsetX`、`ZhaoPursuitOffsetY` 开关与微调）。

## [4.1.16] - 2026-12-05

### SDK

- 优化 `AssetGateway` 自定义 `.usm` 动态卡面播放架构：改用文件模式常驻共享解码桥，保留普通卡面金色外框与全图卡面外框，消除卡牌在手牌移动、放大、出牌或复用时的黑屏与闪回原卡面现象。

### 模组

- `ContentPatcherMod 1.0.1`：新增动态卡面解码桥预热、每帧材质同步与复用卡槽自动清理。

## [4.1.15] - 2026-12-05

### 加载器 & SDK

- 新增底层资源路由网关 `AssetGateway` 与原生资源拦截挂钩，统一支持 2D 贴图/局部拼贴、角色动作图集、音频/BGM、数据表文本与 `.usm` 动态视频的非侵入式替换与优先级合并。

### 模组

- 新增内置模组 `ContentPatcherMod 1.0.0`（Content Patcher 资源补丁引擎）：读取内容包目录，统一替代原有的卡面皮肤、角色皮肤与音效/BGM 替换流程，支持多包共存、条件生效与配置热重载。
- 从随包内置模组清单中移除旧版 `CardSkinMod`、`AudioSkinMod` 与 `CharacterSkinMod`；已有旧皮肤与音效方案可通过 AstralParty.Toys 一键迁移为 Content Patcher 内容包。

## [4.1.14] - 2026-12-02

### 加载器

- 新增环境变量 `CESIUM_STEAM_BYPASS` 与 `CESIUM_TAPTAP_BYPASS`（支持 `1`/`true` 或 `0`/`false`，优先级高于配置文件）：可在同一游戏目录多开时按进程分别控制 Steam 与 TapTap 启动门绕过开关（同步作用于对应子开关），无需修改共享的 `doorstop_config.json`。

## [4.1.13] - 2026-12-01

### 加载器 & SDK

- 自定义背景音乐支持断点暂停与续播：局内地图 BGM 被战斗等临时音乐打断时自动暂停保留播放进度，打断音乐结束后从断点接着播放（地图与战斗曲目同时替换时通过多槽位原生音频栈分别保持进度；正常换图或退回大厅则释放并从头播放）。

## [4.1.12] - 2026-12-01

### 加载器

- 修复原生音频通道播放自定义 WAV 背景音乐时循环与音量控制失效导致静音的问题（优先使用支持循环与音量调节的 MCI 驱动打开音频，并补充播放失败日志）。

### SDK

- 音效挂钩（`AudioEvents`）增加防互挂与重入保护：与直接接管 `Stage.inst.playSoundCallback` 的第三方模组同时启用时，自动避免互相包裹并回退至游戏原版音效回调，防止触发递归栈溢出。

## [4.1.11] - 2026-12-01

### 加载器

- 禁用全屏启动加载界面：模组照常加载并直接进入游戏，不再覆盖游戏画面（`boot-overlay.json` 中的 `enabled` 与环境变量 `CESIUM_BOOT_OVERLAY` 暂不生效）。

### 模组

- `CharacterSkinMod`：恢复随发布包正常构建与分发。

## [4.1.10] - 2026-11-30

### 加载器

- 新增**加载界面配置** `AstralParty_ModLoader/boot-overlay.json`（首次启动自动生成，带中文注释）：可调背景不透明度、背景 / 进度条 / 横幅 / 强调色、时间轴行数与行距、横幅高度、按钮文案与确认快捷键、完成后自动进入的停留时长、角色显示高度与播放速度等。背景不透明度只影响背景色块，文字与时间轴不受影响，调到 `0` 即完全透出游戏画面。默认**加载完成自动进入游戏**（不再等待点击），背景不透明度默认 `95%`。
- 加载界面参数**保存即生效**：不透明度、配色、开关、自动进入、角色显示与高度每帧读取配置文件，改完切回游戏即可看到（布局类如横幅高度仍需重启）。
- 兼容旧配置：`doorstop_config.json` 里的 `bootOverlayEnabled` / `bootOverlayWaitForClick` 继续生效，环境变量 `CESIUM_BOOT_OVERLAY` / `CESIUM_BOOT_OVERLAY_WAIT_CLICK` 优先级最高。
- 加载界面进度条上的角色走路动画改为**从所有角色皮肤里随机抽一个**：候选池取游戏皮肤配表的角色资源名（`CharacterLabel`）并校验 Addressables 里真实存在的走路动画，抽签结果记在 `boot-mascot.json` 并避开最近若干次；加载失败会依次换候选，全部失败回退官方默认角色。抽签模式支持 `random` / `fixed` / `off`。catalog 缓存缺失时改用游戏自身的地址解析器兜底。
- 加载界面与小人的日志只在失败或回退时输出一条警告，正常加载不再刷日志。

### 模组

- `HubBridgeMod` 升级到 `1.0.1`：对局结束后上报的战报只包含真实玩家，不再把 PVE 怪物算进去；昵称自动清除彩色、渐变等富文本标签。
- 恢复内置模组 `CharacterSkinMod 0.2.7`（角色皮肤）：按角色方案替换立绘、头像、角色卡、战斗逐帧动画与角色文案，未覆盖的资源保留官方版本。方案与皮肤包分别放在 `AstralParty_ModLoader/character-skin-schemes/<ID>/` 与 `AstralParty_ModLoader/character-skins/<ID>/`，在 Toys「自定义 → 角色皮肤」里制作。

## [4.1.9] - 2026-11-29

### 加载器

- 更新检查改为**每次启动游戏都检查一次**，取消原先「距上次检查不足 `updateCheckIntervalHours` 小时就复用缓存」的时间冷却（默认 6 小时）；`updateCheckIntervalHours` 配置项已删除，旧配置里残留该键会被安全忽略。
- `updateCheckEnabled` 保留为总开关：设为 `false` 时完全不联网检查，游戏内提示面板显示「已关闭」。
- 调试 shell 的 `update` 命令会显示当前的检查策略，`update check` 仍可立即重查。

## [4.1.8] - 2026-11-28

### 修复

- 修复国际服（`AstralParty_INT`）在启用 `steamBypassEnabled`（例如多开或未通过 Steam 启动）时进入大厅后闪退的问题：在 `SteamClient.IsValid` 为 `false` 时，为 `Steamworks.SteamApps.get_GameLanguage()` 与 `Steamworks.SteamClient.get_SteamId()` 提供安全兜底返回值（`"english"` 与 `0`），避免未初始化的 Steamworks 调用抛出空引用异常并破坏 `FlowSDK.dll` 调用栈；当 Steam 正常初始化时仍透传原始实现。

## [4.1.7] - 2026-11-28

### SDK

- 新增实验性上行 RPC 拦截能力 `CesiumLoader.SDK.Networking.RpcGate`：通过替换 `RPCMsgManager` 中对应生成式 C2S RPC 字段，支持按请求内容决定在本地拦截或原样放行，并在拦截时返回延迟完成的 `RPCAsyncResult` 以避免调用方等待链挂起。
- `RpcGate` 自动处理字段查找、`NetManager` 重建容器后的自动重挂、失败与异常回退放行以及 `Dispose` 还原；使用说明与边界见 `docs/SDK-RpcGate.md`。
- 新增权限声明 `ModPermission.InterceptOutgoingRpc`（仅用于能力标识与工具展示，不作运行期门控）。

## [4.1.6] - 2026-11-26

### 模组

- `ToysBadgeMod` 升级到 `1.0.2`：
  - 自动剥离游戏昵称中的 FairyGUI UBB 与富文本标签（如彩色/渐变昵称），同时保留普通方括号昵称，修复彩色昵称玩家头像旁无法显示图标的问题。
  - 检测到多 `profile`（`CESIUM_PROFILE` / `doorstop_config.json`）或未与 `InMatchChatMod` 共享 `ClientId` 时，按当前账号 ID 确定性派生独立 `ClientId`，支持同目录多开互相识别。
  - 兼容其他加载器以 `APE-` 前缀上报的房间成员标识：为对应玩家显示圆形黑底徽章图标，鼠标悬停时提示「该玩家正在使用吉星ModLab」。

## [4.1.5] - 2026-11-26

### 模组

- 新增内置模组 `HubBridgeMod 1.0.0`（组队大厅桥接）：与 AstralParty.Toys「组队大厅」通过本机回环连接通信，实时同步当前登录区服、UID、所在场景与游戏房间信息。
- 支持接收来自工具箱的自动建房（默认 PVE 模式并支持切换 PVP，自动匹配当前可用难度配置）与一键加入指定房号/密码指令，并在对局结束时实时回传结算摘要，支持多开按 UID 与区服分别路由。

## [4.1.4] - 2026-11-25

### 加载器

- 原生层（`version.dll` 与 `CesiumLoader.dll`）改为静态链接 C/C++ 运行库，不再依赖 VC++ Redistributable。没有安装或无法更新该运行库的 Windows 10/11 机器也能正常加载模组，无需手动安装运行库。

## [4.1.3] - 2026-11-25

### 加载器

- 核心加载失败时，`AstralParty_ModLoader\logs\proxy-*.log` 会记录完整诊断信息：错误码及其含义、核心文件的大小 / 属性 / 修改时间 / PE 架构 / 版本、代理与主程序的路径。此前只写一行简短原因，难以区分「文件缺失」与「文件存在但初始化失败」。
- 诊断覆盖核心初始化失败、文件损坏或截断、代理与核心 ABI 不匹配、缺少契约导出等情形，便于判断该重装加载器、处理安全软件误报，还是补齐依赖环境。

## [4.1.2] - 2026-11-25

### 模组

- 新增内置模组 `ToysBadgeMod 1.0.0`（工具箱玩家标识）：联机对局中通过房间服务识别同一局内同样使用 Astral Party Toys（吉星派对工具箱）的玩家，在左侧玩家列表对应头像旁固定显示圆形工具箱图标，悬停显示提示。同时启用 `InMatchChatMod` 时默认复用其 `ClientId`，不会重复占用成员名额。
- `ToysBadgeMod` 的服务地址、刷新间隔、图标大小与位置、是否显示自己、是否复用聊天 `ClientId` 等都可在 `mods\ToysBadgeMod\config.json` 调整（Toys 模组配置页可直接编辑，保存后热重载）；服务地址留空则完全不发起网络请求。

## [4.1.1] - 2026-11-24

### 修复

- **没有 Win32 原生后端的平台不再卡死**：`InputService` 构造 Win32 输入后端失败时退回 Unity 反射后端，并记下「本机没有原生后端」；音频与触摸随后也走 Unity 后端。此前在这种环境（例如 iOS，或者移动端判定拿不到的情况）里静态构造会失败并被缓存，每个用到热键的模组每帧抛一次异常，游戏卡在大厅。
- 音频的原生后端构造失败时同样退回 Unity 后端，`AudioService` 不再因此抛异常。

## [4.1.0] - 2026-11-23

### 加载器

- **原生层拆成两个文件**：`version.dll`（薄代理：转发系统 `version.dll` 的导出，并加载同目录的加载器核心）与 `CesiumLoader.dll`（加载器主体：配置、变速、文件重定向、多 profile、日志、调试 shell、更新检查、崩溃转储、IL2CPP 与托管模组编排）。两者**必须成对安装并保持同目录**，装到游戏 exe 所在目录即可。
- 只有代理没有核心、核心被杀软截断，或代理与核心版本不同步时，游戏照常启动，只是不加载任何模组；原因写在 `<加载器目录>\logs\proxy-*.log`。
- 旧版原生附加导出（`ap_speed_set` / `ap_speed_get` / `ap_speed_active` / `ap_console_write*`）保持可用，由代理转发到核心。
- 安装、升级与卸载请使用配套的 AstralParty.Toys：新版会识别并维护这两个文件；旧版 Toys 仍可安装与更新本包，但卸载时不会清理 `CesiumLoader.dll`，也不会提示核心缺失。
- 本版本为预发布：不会被「最新版本」渠道获取，加载器的更新检查与 Toys 的自动检查都不会提示它。

### 工具与调试

- `tools/deploy.ps1` 支持国际服客户端（`AstralParty_INT.exe`），并会校验 `version.dll` 与 `CesiumLoader.dll` 是否成对部署。

## [4.0.1] - 2026-11-23

### 模组

- `SpeedHackMod 3.0.0`：变速固定使用 Unity 时间缩放，不再提供原生系统时钟加速方式；有原生控制通道时先确认原生时钟回到 1 倍，检测到外部改变原生倍率时暂停加速并请求恢复 1 倍。
- 固定步长优化、FairyGUI 动画同步与独立动画同步固定启用；`accelerationMode`、`optimizeFixedUpdates`、`accelerateUiAnimations`、`accelerateIndependentAnimations` 不再作为配置项，旧配置中的字段与说明会在启动和热重载时清理。
- 视频同步覆盖 GGraph 与两类战斗 Quad：静音视频最高 3 倍，含音轨的视频与由游戏调度的全屏 Timeline 保持游戏设定的速率。
- 升级后原本使用原生方式的安装将改用 Unity 方式；变速按配置中的 `speed` 在启动时恢复。回退到 `2.5.6` 时，在旧版配置中把 `accelerationMode` 设为 `unity` 可保持相同行为。

## [4.0.0] - 2026-11-23

### 配置

- **模组配置只有一个位置：模组目录里的 `config.json`**（`mods/<ModId>/config.json`；停用模组在 `disabled_mods/<ModId>/config.json`）。加载器不再读取 `<加载器目录>/configs/<ModId>.json`。
- 启动时把旧的 `<加载器目录>/configs` 整目录改名 `configs.bak`：内容保留便于找回，但不再被任何模组读取；改在那里也不会生效。
- SDK 的 `ModConfig` 与 `Path.GetModConfigPath` 只解析模组目录；`Path.GetConfigPath`、`Path.ConfigsDirectory`、`SdkConfig` 保留同名 API（已编译的第三方模组不会因升级而加载失败），实现改指模组目录并标记为过时。
- 旧平铺布局（`mods/<ModId>.dll`）的配置落在 `mods/<ModId>/config.json`，多个平铺模组不会再共用 `mods/config.json`。

### 工具与调试

- Debug Shell 的 `config get/set` 与键补全只认模组目录里的 `config.json`；`paths` 列表里该项标为 `configs(legacy)`。
- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion`、`apcsm` 内置 SDK 版本与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `4.0.0`。

## [3.8.11] - 2026-11-23

### 音频

- 修复 `AudioSkinMod` 配置的背景音乐替换不生效：此前只拦截了 FairyGUI 的音效回调，而游戏 BGM 由 `AudioManager.PlayBGM` → `BGMModule` → `AkSoundEngine.PostEvent` 直接播放，不经过该回调，音效方案里的 BGM 规则永远不会命中。
- SDK 现在跟随游戏自身的 BGM 播放状态识别换曲、恢复与停止，命中替换规则时用自定义音乐循环覆盖并静音原版 Wwise BGM；切到未配置替换的曲目、BGM 停止或规则被清除时自动恢复原版音乐，不再出现自定义音乐与原版音乐重叠。
- 新增 `AudioEvents.BeforeBgmPlay` 事件，以及 `AudioEvents.IsBgmEvent` / `IsBgmStopEvent` / `CurrentBgmEventConfigId` / `CurrentBgmEventName` 等读数；`AudioReplacementRule.Loop` 控制 BGM 覆盖是否循环。
- 新增 `AudioService.MuteGameBgm()`（只静音原版 BGM，不播放自定义音乐）与 `AudioService.RefreshBgmMute()`；覆盖期间会周期性复位 BGM 音量，玩家在设置里调整背景音乐音量后不会再听到原版音乐，`ClearBgmOverride()` 按当前设置值恢复。
- BGM 事件的重定向（`AudioReplacementRule.Redirect`）不受支持：自定义音频不是 Wwise 事件，遇到这类规则保持原版播放并在日志中说明。

### 模组

- `AudioSkinMod 1.1.0`：背景音乐替换按「循环覆盖 + 跟随换曲/停止收尾」处理，新增 `bgmLoop` 配置（默认开启）；对 BGM 停止事件与恢复事件这类不播放音乐的事件会在日志中提示不会生效；`logEvents` 打开时同时打印识别到的 BGM 事件。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion` 与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `3.8.11`。

## [3.8.10] - 2026-11-21

### 模组

- `FontMod`（系统字体）升级到 `1.1.0`：现在同时替换 FairyGUI 的 `_TMP` 预烘焙 SDF 字体与旧版动态字体，大厅、角色列表、卡组、结算、公告、对话框等界面不再停留在游戏默认字体。
- 游戏文案所需字形以动态 SDF 图集生成；主字体缺少的字会从 `fallbackFonts` 补到**同一张**图集里，单图集限制下也能完整显示中文，不再出现缺字方块。
- 旧版动态字体统一桥接到 SDF 时清除残留的 `faceDilate` / 描边参数，修复角色技能说明等界面在 SDF 下描边过粗、糊成色块的问题。
- 支持直接指定本地 `.ttf` / `.otf` / `.ttc` 文件（`fontPath` / `titleFontPath`，`fontStyle` 可精确选择字重与 TTC 索引），无需安装到系统。
- 字体清单补全 `%LOCALAPPDATA%\Microsoft\Windows\Fonts` 下的用户目录字体，此前在 Toys 字体页看不到这批字体。
- 新增 `replaceTmpFonts` 与 `bridgeDynamicToSdf` 开关，可回退到旧版纯动态字体替换模式；原有 5 个配置键保持兼容。

### 性能

- 修复字体替换生效后仍有周期性开销的问题：FairyGUI 显示树遍历改为每次字体重建只执行一次，场景 `TMP_Text` 补扫降为低频；此前两者每 0.5 秒重跑一遍全量扫描。
- 无法识别的字体名（如用户目录字体）不再每 0.5 秒重新枚举一次系统字体列表。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion` 与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `3.8.10`。

## [3.8.9] - 2026-11-20

### 加载器

- 修复游戏安装在非 ASCII（如中文）目录时模组无法加载的问题。模组目录扫描、`{ModId}.json` 元数据读取与模组 DLL 读取统一改用宽字符路径，不再依赖系统 ANSI 代码页；此前安装路径含中文时会出现 `dll read failed` 或元数据解析失败，表现为模组一个也加载不出来。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion` 与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `3.8.9`。

## [3.8.8] - 2026-11-19

### 模组

- `FontMod`（系统字体）修复了「选了字体却仍显示系统默认字体」的问题。字体列表现在以游戏自身识别的字体为准，选择后立即生效；无法识别的字体名会被跳过并保留游戏默认字体，不再出现选了没变化的情况。
- 加载器自绘的面板（如 F8 更新提示、PVE 面板）现在跟随所选字体。

### SDK

- `WidgetService.SetDefaultFont(object)` 允许模组把已校验的字体提供给自绘面板使用。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion` 与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `3.8.8`。

## [3.8.7] - 2026-11-17

### 模组

- 新增内置模组 `FontMod 1.0.0`（系统字体）：把游戏旧版界面字体替换成系统已安装的字体，支持按字重独立命名的变体（如 `Microsoft YaHei UI Light`）与多语言回退；在 Toys「自定义 → 字体」里选择，配置热重载即时生效。
- 替换前按游戏文案字符集检查缺字，缺字过多时保持默认字体并记录缺字，避免方块；`config.json` 的 `checkCoverage` 可关闭检查，`fallbackFonts` 可补充回退字体。
- `tools/builtin-mods.json` 与 Toys 内置分发清单加入 `FontMod`。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion`、原生加载器 `loaderVersion` 与分发模板 `doorstop_config.json` 的 `sdkVersion` 同步到 `3.8.7`。

## [3.8.6] - 2026-11-16

### 模组

- `FreeCameraMod` 2.7.1 → 2.7.2：移除「点击怪物头像时还原缩放/旋转」开关（`restoreOnMonsterFocus`）。该行为已停用，镜头切换交回游戏自己处理；老配置里的该键在加载时自动清除。

## [3.8.5] - 2026-11-16

### 更新检查（加载器 + 游戏内提示）

- 加载器启动后在后台线程拉取 Release 的静态 `version.json`（不请求 GitHub API，无配额与鉴权），直连失败自动回退 `gh-proxy` 镜像；结果写入 `update/state.json`，控制台以绿色输出一行 `[update]`。
- 新增配置：`updateCheckEnabled`、`updateCheckUrl`、`updateCheckMirror`、`updateCheckIntervalHours`、`updateCheckTimeoutSec`。默认 6 小时内不重复联网（复用上次结果）、单条请求 8 秒超时；取值范围越界按默认值处理。
- Debug Shell 新增 `update` 命令：`update` 查看结论与发布页、`update check` 忽略冷却强制重查、`update open` 用默认浏览器打开发布页；`status` 增加「更新」一行。
- 新增内置模组 `UpdateNoticeMod 1.0.0`（加载器更新提示）：发现新版本时在游戏内弹面板，显示当前/最新版本与发布页，提供「打开发布页」「忽略此版本」「稍后再看」，热键 `F8`。模组自身不联网，只读状态文件，并通过本地 UDP 请求加载器执行打开浏览器/重新检查。

### SDK

- 新增 `CesiumLoader.SDK.Updates.UpdateCheck` / `UpdateCheckState`：读取检查结果、请求重新检查、打开发布页（见 [SDK-UpdateCheck](docs/SDK-UpdateCheck.md)）。
- `WidgetService` 新增 `Button` / `SetOnClick` / `IsButtonAvailable`，可在 mod 面板里放置可点击按钮，缺 uGUI 类型时安全退回键盘交互。
- `WidgetService.Place` 现在会把 `pivot` 对齐到锚点所在的角/边。此前只设锚点、pivot 仍是中心，`position` 变成「矩形中心离锚点多远」，顶部元素会向上溢出、相邻两行叠在一起。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion` 与加载器版本同步到 `3.8.5`。
- `tools/builtin-mods.json` 与 Toys 内置分发清单加入 `UpdateNoticeMod`。

## [3.8.3] - 2026-11-15

### 内置 PVE 面板更新（PvePanelMod 0.3.1）

- 右栏情报栏视觉与交互优化：彩色表示被选走或拿走，进行中已购买的卡牌增加绿色细边框，结束后未选中的筹码与卡牌转为黑白灰度；移除深色遮罩与打勾图标。
- 界面布局与层级避让：右栏位置调整至右上角表情按钮左侧，UI 层级置于表情与聊天窗口之下，避免遮挡原生交互与聊天窗口。
- 战斗面板与显示兼容：
  - 玩家昵称截断前先剥离 UBB 富文本标签，避免炫彩 ID 格式损坏。
  - 战斗面板布局避开战斗手牌点数显示区域。
  - 兼容隐藏队友昵称等单位过滤场景，按单位类型排除怪物单位。
- 模组版本更新为 `0.3.1`。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion` 与加载器版本同步到 `3.8.3`。

## [3.8.2] - 2026-11-15

### 内置多语言支持更新（LanguageUnlockMod 1.0.2）

- 从最新国际服客户端提取并更新全部英 / 日 / 繁语言资源（62 张 STR 表共 23,256 条文本，以及 FairyGUI 界面文案包）。
- 模组版本更新为 `1.0.2`。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion` 与加载器版本同步到 `3.8.2`。

## [3.8.1] - 2026-11-15

### 平台声明：模组可以标注只支持 Windows 或 Android

- `ModManifestAttribute` 新增 `Platforms`，与 `Permissions` 一样按位声明：`Platforms = ModPlatform.Windows | ModPlatform.Android`；缺省（`ModPlatform.None`）= 两个平台都支持，旧模组与第三方模组不写这个字段也能照常加载。
- sidecar 落盘为字符串数组 `"platforms":["windows","android"]`（只写已知取值、去重、Windows 在前）；`ModPlatforms` 提供 `ToNames` / `Parse` / `Normalize` / `Supports` 转换。
- 平台只用于界面标注，加载器与安卓引导都**不**按平台拦截。
- 内置模组按实际能力声明：依赖 Win32 窗口 / 进程 / 桌面端文件的 11 个模组声明 `Windows`，其余声明两个平台（含触摸手势的 `FreeCameraMod`、可配置热键的 `SpeedHackMod` / `TurnClockMod`）。
- `cesium init` 模板同时生成枚举声明与 sidecar 的 `platforms` 数组。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion` 与加载器版本同步到 `3.8.1`。

## [3.8.0] - 2026-11-14

### 变速与回合时钟：没有原生加载器时也能用

- 变速的 Unity 模式不再等待原生时钟回执：检测不到原生引擎时（由托管引导加载、没有 `version.dll` 的运行环境），把原生时钟按 1x 处理并直接驱动 `Time.timeScale`。以前这种情况会被当成"引擎暂不可用"，倍率一直不生效。
- 同一环境下，`speed` 在游戏运行中改配置即生效——手机或模组管理器里改完配置不必重启游戏即可调速。
- 回合时钟的补偿倍数改为「原生倍率 × 实测帧倍率」：没有原生引擎时由帧时钟提供倍率，操作、选人、结算、房间等待与剧情自动播放仍按真实时间走。
- 有原生引擎的桌面上行为不变（`SpeedHackMod 2.5.5` / `TurnClockMod 1.4.3`）。

### PVE 面板 0.3.0

- 新增 `GridMap`（默认开）：点开官方小地图时换成 wiki 式方格图，按格子坐标对齐排列、使用游戏自己的格子图标、显示格子编号与 P1～P4 出生点，玩家 / 怪物 / Boss 头像画在所在格子上；按住地图时镜头移到手指下面那一格。关掉即恢复官方原样。
- 波次按游戏进度计算；血量一行放不下时整行等比缩小。

### SDK

- 新增 Android 平台适配层：平台探测、触摸手势、通知，以及按平台选择输入后端（安卓不构造 Win32 后端）。
- `MainThread.Run` / `Run<T>` 进入时确保主线程泵已启动，避免"只订阅、不更新"。
- 模组配置统一解析到 `configs/<ModId>.json`；旧安装里的 `mods/<ModId>/config.json` 仍可读取。

### 构建与打包

- SDK 的 `Version` / `FileVersion`、`SdkVersion.Current` / `LoaderVersion` 与加载器版本同步到 `3.8.0`。

## [3.7.6] - 2026-11-14

### 调试支持

- 新增 `debugWaitForDebugger` / `debugWaitTimeoutSec`：引导线程在开跑前等待调试器附加，检测到后主动断下，可在继续执行前下断点（默认关闭；Steam 启动的游戏无法由调试器直接启动）。
- 新增 `logLevel`：加载 SDK 与模组之前注入 `CESIUM_LOG_LEVEL`，可在 `doorstop_config.json` 或调试 Shell 里直接切到 `Debug`，不必改用户环境变量并重启 Steam。
- 新增 `crashDumpEnabled` / `crashDumpFullMemory`：访问冲突、栈溢出、堆损坏等致命原生异常时在加载器目录的 `crash\` 下写 `<会话>.dmp` 与同名说明文件。说明文件里是异常摘要与崩溃时的加载器环境（版本、路径、命令行、`GameAssembly.dll` 指纹、完整配置、模组加载结果）；dump 可直接用 Visual Studio 打开查看线程栈，有调试器附加时不落盘。
- 加载器与转发到控制台的模组日志同时镜像到调试器输出通道（Visual Studio 输出窗口、DebugView）。
- 新增 `nativeWatchdogEnabled` / `nativeWatchdogTimeoutSec`：主线程指令指针连续停滞超过阈值（且游戏窗口在前台）时，自动写 `crash\hang-<会话>.dmp` 与说明文件；卡死不产生异常，这是"游戏无响应"时唯一能取到现场的原生路径。每秒采样一次、稳态开销可忽略，默认关闭。
- 调试 Shell 新增 `dump [备注]`：立即把当前所有线程栈写一份转储到 `crash\manual-<会话>.dmp`（写入期间游戏停顿不到 1 秒），不需要崩溃，也不依赖看门狗是否开启。
- 调试 Shell 可读写上述配置项。

### 行为变更

- **Steam 绕过默认全部关闭**（`steamBypassEnabled` / `steamBypassRestartCheck` / `steamBypassMatchmaking` / `steamBypassLobbyHasValue` / `steamBypassLobbyQuery` 均为 `false`）。正常由 Steam 启动时不需要任何绕过；需要"不开 Steam 也能进游戏/建房"时再逐项打开，行为与联网语义随之改变。
- `crashDumpEnabled=false` 只是关掉致命异常的自动落盘，转储设施仍会初始化，`dump` 命令与看门狗照常可用。
- 转储目录从 `logs\crash\` 改为加载器目录下的 `crash\`（`<loader>\crash\`），避免大文件与日志混在一起；`tools\verify-crash-dump.ps1` 会自动识别新目录，旧安装的 `logs\crash\` 仍可回退读取。

### 构建与打包

- 发布产物新增 Debug 版加载器包（`cesium-loader-debug.zip` / `cesium-loader-debug-<版本>.zip`）：与正式包同布局，`version.dll` / `version.pdb` 换成 Debug 构建，并带一份用 Debug 哈希重写的 `cesium-loader.json`（`channel: debug`），因此 AstralParty.Toys 的「导入发布包」可以直接安装；`tools/package-modloader.ps1` 与发布工作流都会产出，本地可用同一脚本验证。包里的 `README.txt` 说明调试 CRT 依赖、附加调试器与转储位置（Toys 导入时不会解压 README）。

## [3.7.5] - 2026-11-13

### 新增内置模组

- **天使模式解锁（AngelModeUnlockMod 1.0.1）**：部分审核渠道把「设置 → 功能」里的天使模式开关藏了起来（编进隐藏分组、停在审核页、文案被替换），只清 `RemoteConfig` 标记看不见效果。本模组在运行时把这一行恢复出来，显示为「天使模式」并可直接点击切换；同时清除并保持 `IsAuditMode` / `IsAngelMode`，审核模式下被一并隐藏的平台信息、联动内容也按非审核行为显示。可选用 `angelMode` 固定开关状态；在开关本来就正常的客户端上是空操作。

### PVE 面板 0.2.0

- 血量改成「当前 / 上限」，一行放不下时数字一起缩小；战斗面板在左栏收起时照常显示。
- 打开自己的商店、转账（ATM）、进入自己的战斗时自动收起左栏，关掉后展开（`AutoCollapse`，别人进店、别人打架不收；原本就收起的不会被展开，窗口里手动展开过就不再收）。
- 与「关键筹码置顶」联动：读取它画在官方左栏的筹码行（`PinnedRelicsMod.Row`），按横坐标顺序在角色栏里重画一份，名单与顺序跟它的配置走；未安装时不留位置，没有编译期依赖。

### 构建与打包

- 解决方案切换为 `CesiumLoader.slnx`，README、`Directory.Build.props`、`tools/deploy.ps1` 与发布工作流同步更新。

## [3.7.4] - 2026-11-13

### 新增内置模组

- **PVE 面板（PvePanelMod 0.1.0）**：把「商店与筹码看板」「PVE 波次预告」「手牌查看」和「战斗胜率助手」的战斗读数合并成一套 PVE 界面。
  - 左侧信息栏：头像（跟随官方皮肤）、楼层色底板、血量、星币、手牌数、星级、技能冷却、buff 图标；击倒头像变灰、离线加电脑标记。
  - 右侧情报栏：下一波怪物与轮次奖励倒计时、最多 3 波波次表、一至四楼最近一次的商店与筹码。
  - 战斗面板：该防御 / 该闪避、两种选择的存活概率、击杀概率与预计伤害，接管「战斗胜率助手」的读数框，面板收起后自动恢复。
  - 手牌抽屉与悬停说明；`F3` / `F4` / `F5` 快捷键、整体缩放 0.8–1.5、左栏收起状态记忆。
  - 只读，不发送对局操作。默认不启用（在模组列表里打开），`config.json` 的 `Enabled` 改动立即生效；手牌服务默认开启，会把本局观战码发给 `HandServiceUrl` 配置的第三方观战服务。
- **关键筹码置顶（PinnedRelicsMod 1.2.2）**：持有名单内筹码时，在玩家信息栏星币下方横排显示游戏原生图标与品质底圈；`pinnedRelicNames` 可配置中文名与顺序，另有图标尺寸、间距与偏移选项。修复单个图标加载失败会连累其余图标、以及战斗 HUD 尚未生成时找不到面板的问题。

### 界面与选项

- `CombatOddsMod`：对外提供结构化战斗读数 `BattleOddsFeed`，其他 mod 可自行排版显示，并可用 `ClaimDisplay()` 接管战斗窗口读数框（3 秒无声明后自动恢复）；新增 `LabelBackground`（棋盘头顶小标签加深色底）与 `AtkBonusIcons`（HUD 攻击力旁按加攻筹码显示图标 +N）；修复关闭 `LabelBackground` 后旧底块不消失。
- `TurnClockMod`：每回合只保留一个补偿窗口，避免多个窗口叠加。

### 构建与打包

- 热更侧对可能被裁剪的 BCL 成员的调用全部隔离成独立方法，避免在调用点抛出；新增 `tools/check-hotupdate-apis.ps1`，`stage-modloader-dist.ps1` 打包前强制扫描。
- `tools/package-modloader.ps1` 补齐模组的 `data/` 目录：进入发布包并写入 SHA256 清单。

## [3.7.3] - 2026-11-12

### 修复：3.7.2 的模组全部起不来

- 3.7.2 加的"游戏程序集版本闸门"在**热更环境里读不到程序集身份**（HybridCLR 裁剪了 `Assembly.ManifestModule`），一读就是 JIT 期抛 `MissingMethodException`，异常从模组入口逃出去，结果 25 个模组里 23 个直接起不来（`entry failed: run_entry: MissingMethodException: MethodNotFind System.Reflection.Assembly::get_ManifestModule`）。
- 3.7.3 **移除了这个运行期闸门**：热更环境里不做程序集比对，模组照常启动。
- 换来的是三层兜底：① **回调护栏**——模组自己的 RPC 回调抛异常只记一次日志，绝不逃进游戏的回调链（不会把整局卡死）；② **打包期校验**——换了游戏程序集却忘了同步标记，直接拒绝出包；③ 每次游戏热更都要**重编译全部模组**。
- 3.7.2 里另外那些有效的东西（回调护栏、SDK 事件回调的首次异常日志、20:30 热更的适配）都保留。

## [3.7.2] - 2026-11-12

### 适配 20:30 的第二次热更

- 游戏在 20:30 又推了一次热更（换了热更程序集、新增角色美术与骰子、配置表微调，约 69 MB）。
- 本包的**游戏程序集闸门标记同步更新**到这个版本；3.7.1 的标记是按上一版热更程序集记的，装到新游戏上会被判成"程序集不匹配"而把所有模组都跳过。
- 顺带说明：这次热更里，游戏把卡牌图鉴窗口销毁时的空引用补上了（此前会导致进图黑屏），本包的回调护栏仍然保留作为兜底。

## [3.7.1] - 2026-11-12

### 修复：模组异常会让整局游戏卡住

- **模组自己包的 RPC 回调现在都会兜住异常**：异常只在日志里记一次，不再逃进游戏的回调链。之前只要游戏更新删掉了模组用到的协议成员（例如移速 Buff 的明细），模组的回调就会在游戏的掷骰/回合链上抛异常，**整局游戏会卡住**（画面还能拖动，但怪物不动、回合不走，另一边的血条也对不上）。
- SDK 自带的事件回调也从"静默忽略"改成"记一次日志"，出问题时能看到具体是哪条事件。

### 新增：游戏程序集版本闸门

- 加载器会核对**运行中的游戏热更程序集**与**本包编译时用的那一份**是不是同一个（用程序集版本标识比对，主版本号相同但热更程序集换了也算不匹配）。
- 不匹配时**所有模组都不会启动**，日志里写明原因。这样"游戏更新了、模组包没更新"不会再变成"进游戏就卡死"，而是变成"模组不加载，游戏照常玩"。
- 打包时会校验这个标记，写错就直接拒绝出包。

## [3.7.0] - 2026-11-12

### 20261112游戏更新

- 适配 2026-11-12 游戏热更：更新编译期引用的游戏程序集，内置模组在新版游戏上正常工作。
- `CombatOddsMod` 2.8.6：移除移动速度预测（游戏未提供逐条移速数据），其余读数与显示保持不变。
- `CardSkinMod` 1.2.2：修复卡牌图鉴页面的卡面替换路径。
- 默认卡面包补齐新增卡牌（`UT_HandCard_21030`、`UT_HandCard_21031`），共 198 张。

## [3.6.0] - 2026-11-10

### Unity 加速与回合时钟

- SpeedHackMod 新增 `accelerationMode=unity`，通过 Unity 时间缩放加速，原有 `native` 模式继续保留；缺少该配置项时仍使用 `native`。
- Unity 模式同步 FairyGUI 界面、独立计时动画、镜头切换与可适配的静音 UI 视频；静音视频最高 3 倍，带音轨或音轨信息未知的视频不强行改速。
- 新增固定更新步长优化，可通过 `optimizeFixedUpdates` 关闭；切换模式、恢复 1 倍或卸载时释放本模组仍持有的动画与时间设置，不主动解除游戏暂停。
- TurnClockMod 适配 Unity 与原生组合倍率，按计时器使用的时间来源补偿自己的操作倒计时、选人、结算、房间等待与剧情自动播放。

### 变速与控制台

- 变速控制改用每进程独立的本机 UDP 端口，设置请求与实际倍率回执均不再使用共享通信文件；多开时互不串号。
- SDK 新增 `SpeedHack.TryGetSpeed`，区分已确认倍率与未知状态；SpeedHackMod 和 TurnClockMod 使用 UDP 状态确认，兼容倍率切换、请求重试及回执过期。
- 控制台标题显示加载器版本与构建时的 Git 短哈希，进入或退出 Debug Shell 时保留版本标识；包含未提交源码更改的构建附带 `-dirty` 标记。
- 升级时需同时更新原生加载器、SDK、SpeedHackMod 与 TurnClockMod；旧文件通道不再作为备用通道，现有倍率与热键配置保留。

## [3.5.2] - 2026-11-09

### 多开

- **修复多开共图冷启时地图加载偶发停在 90%**：多个实例共用同一份地图资源、冷启第一次进图时同一缓存文件会被同时打开，打开失败会让加载直接停在 90% 且需重启进程才好。加载器现在对这类瞬时占用自动重试，加载过程可继续进行；失败与恢复状态会写入加载器日志（`bundle CreateFileW`），便于排查。设置与用法不变。

### 内置模组

- **`CombatOddsMod` 2.8.4**：梅加斯理论伤害读数与玩家头顶攻防标签新增位置/字号微调（`MegasDamageOffsetX/Y`、`MegasDamageFontSize`、`PlayerAttrOffsetX/Y`、`PlayerAttrFontSize`），在 Toys 配置中调整后热重载生效；默认与旧版位置、字号一致。

## [3.5.1] - 2026-11-08

### 变速引擎：修复高频时钟调用下的无响应

- **修复变速时钟的全局自旋锁（关键）**：虚拟时钟状态原本用 56 字节的 `TimeState` 整体做原子拷贝，MSVC 里超过 16 字节的 atomic 拷贝要走全进程共用的自旋锁（`_Atomic_lock_acquire`）。游戏高频调用 `QueryPerformanceCounter` / `GetTickCount`，几十个线程会排在同一把锁上自旋，主线程饥饿后任务管理器显示未响应，画面冻结但声音还在。现把状态拆成逐字段的 ≤8 字节无锁原子，hook 入口不再取锁；切速顺序（基准先行、速度最后发布）保证撕裂读误差只有微秒级，变速手感与连续性不变。
- **建议**：从 3.5.0 以前版本升级的用户，若曾在战斗中遇到“画面冻住、声音还在”的无响应，升级到 3.5.1 后正常对局不应再复现；倍率与时钟行为不变。

## [3.5.0] - 2026-11-08

### SDK：玩家与对局上下文

本版新增均为只加不改：不改现有方法签名、不改现有事件语义与触发条件，旧 mod 无需重新编译即可继续运行。

- **名册**：`PlayerStat` 新增 `Slot`（座位号，0 起，异常时按名册顺序兜底）与 `Character`（角色名，缺失为空串）。
- **模式分数**：新增 `Players.Score(playerId)`，读取当前 `SpecialScore`，查不到返回 0。
- **对局上下文**：新增 `Players.TryGetMatch(out MatchInfo)`，一次拿到是否在有效对局、房间 id/开始时间（两者同时不变视为同一局）、地图模式与是否 PVE/已入战斗；大厅与战斗未就绪时返回 `false`。
- **名字开关**：`Names.Card/Relic/Skill` 新增 `(id, withId)` 重载，`withId=false` 只返回名字；原单参签名与输出保持不变。
- **配置读取**：新增 `ConfigReads.SkillParam(skillId, index)`（越界/缺失返回 `-1`）与 `ConfigReads.RelicQuality(relicId)`（0=无/1=蓝/2=紫/3=橙）。
- **商店单价**：`ShopOffer` 新增 `UnitPrices`，与卡牌逐张对齐（未知为 `-1`，PVP 恒 `-1`）。

### SDK：结算、追击与累计步数

- **完整血量**：新增 `GameEvents.HeroHpChangedFull`（`HeroHpChangeInfo`，含归属与原始值），与旧 `HeroHpChanged` 并行广播；`RealHp == 0` 表示未提供。
- **结算数据**：新增 `GameEvents.MatchSettled`（每人 `PlayerFinalStats`，服务器最终值），只做对账不覆盖本地累计。
- **追击快照**：新增 `GameEvents.FightResolved`（`FightSnapshot`），按 `BattleId` 去重推送攻防/追击归属。
- **累计步数**：新增 `GameEvents.MovementTotalChanged` 与 `GameEvents.MovementTotal`（按到达确认计数，查不到返回 `-1`）。

### 内置模组

- **新增 `MapPeekMod`（选人地图预览）**：选人/选皮肤/准备阶段在左上角显示本局地图名、地图 ID、模式、难度与人数，开赛后自动隐藏；纯只读。
- **`ShopRelicPeekMod` 1.3.0**：商店/筹码看板每条信息追加相对时间（`刚刚 / Xs前`，可分别开关）；玩家名后显示所选角色名（可关）；修复离店不自动关闭：PVP 空包关店、PVE 回执 `IsClose`、商人快照直达离店倒计时、新回合强制离店与在店保底过期（`max(60, 3×时长)`）共同兜底，`Sn` 去重避免重复广播复活已离店条目。

## [3.4.0] - 2026-11-08

### SDK：对局观测事件

`GameEvents` 新增商店成交、筹码刷新、血量差值与击杀等事件，并改为按需挂钩：只有存在订阅者的 RPC 才被包装，订阅者清空后还原原回调。

- **商店成交**：新增 `GameEvents.ShopSettled`，参数 `ShopSettlement`，覆盖 PVE 5216 与 PVP 5030。提供本次实际购买的槽位、成交消息自带的卡牌、已买标记、离店状态、PVE 转账目标与下行序号；`ResolveBoughtCardIds()` 把槽位下标换算成卡牌配置 id。
- **商店报价**：新增 `GameEvents.ShopOffered`，参数 `ShopOffer`，在 `ShopCandidates` 的卡 id 列表之外保留原价、折扣价、免费、已买与转账字段；`TotalGold` 返回应付款（有折扣时取折扣价）。
- **筹码候选与结果**：新增 `GameEvents.RelicOffered`（`RelicOffer`，含 `Sn`、`IsReroll`、`Lv`、`SupLv`）与 `GameEvents.RelicResult`（`(playerId, relicId, isReroll)`）。`RelicSelected` 保持“只报真正选定”的原有语义。
- **筹码刷新次数**：新增 `GameEvents.RelicRerollChanged` 与 `GameEvents.RelicRerollRemaining(playerId)`；查不到时返回 `-1`。
- **血量与击杀**：新增 `GameEvents.HeroHpChanged`（差值为正可负）与 `GameEvents.PlayerKilled`（`victimId, attackerId`）。
- **下行序号**：新增 `GameEvents.DownSn(int command)` 与 `GameEvents.DownSn(RPCMsgManager, int)`，配合 `GameCommands` 常量在结果事件里同步读取对应消息的下行序号，用于和候选 action 的 `Sn` 对账。
- **挂钩行为**：`StartAutoHook()` 仍可一次启动内部维护；所有事件改为逐订阅者 `try/catch`，单个 mod 抛异常不影响游戏与其它订阅者。已有事件签名与语义保持不变。

### SDK：uGUI 控件封装（WidgetService）

- 新增 `WidgetService`（`Canvas` / `Panel` / `Text` / `Slider` / `Badge` / `Anchor` / `Stretch` / `Place` / `Destroy` / `DestroyAll` / `EnsureEventSystem`）：SDK 编译期只引用 `UnityEngine.CoreModule`，运行时按名解析 uGUI 类型，缺失时返回 `null` 并在 `UnavailableReason` 给出原因；所有创建/销毁/改属性自动切主线程。`WidgetHandle` 暴露 CoreModule 的 `Rect`（`RectTransform`）与底层 `Component`，常用操作走 `SetText` / `SetValue` / `SetColor` / `SetActive` / `SetRaycastTarget` / `SetSize` / `SetAnchoredPosition`；`WidgetScope` 记录根节点，`Dispose()` 逆序销毁，配合 `ctx.RegisterCleanup` 保证卸载清理。用法见 `docs/SDK-UI.md` 第 9 节。
- 新增源码示例 `WidgetProbeMod`：在屏幕右上角用 `WidgetService` 画一个常驻 HUD 面板，订阅本版全部新事件（商店报价/成交、筹码候选/结果、刷新余量、血量差值、击杀）并把原始字段与名字渲染到面板上；`F9` 显隐、`F8` 清空。该示例不随加载器内置包分发。

## [3.3.2] - 2026-11-06

### 窗口置前：改用每进程独立 UDP

- 回合置前 / 窗口置前不再走共享文件通道（`request.txt` / `state.txt`），改为原生 `windowctl` 监听 `127.0.0.1` 随机端口，端口经 `CESIUM_FOCUS_PORT` 发布，SDK 以 UDP 发送；多开同机多个实例互不串扰。

### 回合时钟

- 选人后加载地图期间计时器待机，不会误触发超时判定。

### 内置模组

- 移除 `CharacterSkinMod` 的内置分发（源码保留），内置 mod 数由 21 降为 20。

## [3.3.1] - 2026-11-05

### TapTap 启动绕过

新增 TapTap PC 独立客户端检测绕过支持，可直接启动游戏主程序而无需拉起 TapTap 客户端：

- **`tapTapBypassEnabled`**（默认 `false`）：主开关。拦截 `TapClientStandalone` 与 `TapCoreStandalone` 的 `IsLaunchedFromTapTapPC` 检查并返回已就绪的成功结果。
- **`tapTapBypassRestartCheck`**（默认 `false`）：为 `taptap_api.dll` 中的 `TapSDK_RestartAppIfNecessary` 挂载桩函数，恒返回 0，防止进程拉起外部客户端并退出。
- **`tapTapBypassLogin`**（默认 `false`）：为 TapSDK 相关鉴权 API（`TapSDK_Init`、`TapUser_AsyncAuthorize`、`TapSDK_GetClientID`、`TapUser_GetOpenID`）提供安全返回的桩函数。

## [3.3.0] - 2026-11-05

### 多 profile

- **窗口标题带上 profile 名**：同时开多个实例时，游戏窗口标题会追加当前 profile 名（如 `吉星派对 · P2`），在任务栏和 Alt+Tab 里一眼区分。默认开启，可用 `profileWindowTitle` 关闭；只在配置了 `profile` 时生效，绝对路径形式的 profile 只显示目录名。
- 游戏重置窗口标题后加载器会自动补回后缀，不会重复叠加；写入标题不改变窗口大小、位置或焦点。
- AstralParty.Toys 的「游戏多开」页新增同名开关，安装或更新加载器时会把缺失的 `profileWindowTitle` 补进已有配置，注释与用户已有值保留。

## [3.2.0] - 2026-11-04

### SDK：匹配与选人 API

- 新增事件 `GameEvents.MatchSuccess`、`HeroSelectionStarted`、`HeroSelected`，覆盖匹配成功、进入选人界面与角色确认结果。
- 新增 `GameEvents.EnsureRoomHooked()`：匹配/选人消息在战斗之外到达，由 SDK 单独挂钩，`StartAutoHook()` 已包含。
- 新增操作 `GameActions.CanSelectHero`、`GameActions.SelectHero(int heroId)`、`GameActions.ConfirmHero(bool auto = false)`。
- `TurnFocusMod` 改用 SDK 的统一匹配成功事件，不再自行包装对应 RPC。
- 新增源码示例 `HeroAutoSelectMod`：进入选人阶段后自动选择指定角色并确认，默认角色 102。该示例不随加载器内置包分发。

### 战斗胜率助手（CombatOddsMod）

- **手牌概率预览**：出牌阶段在手牌上显示每张可用战斗牌的概率。攻击牌显示打出后的击杀率，防御牌显示打出后的存活率，两者都以防守方选择防御为条件，出牌结果同步后自动重算。
- **固定点数牌**：支持暗影突袭、蓄力、全力攻击与龙之咆哮等固定点数牌；全力攻击的最终攻击倍率最多生效一次，龙之咆哮会降低目标基础防御。
- **显示调整**：新增 `HandOddsFontSize`、`HandOddsOffsetX`、`HandOddsOffsetY`，分别调整手牌概率的字号与横纵位置。

## [3.1.4] - 2026-11-04

### 战斗胜率助手（CombatOddsMod）

- **出牌实际点数动态重算**：在战斗投牌结算前，出牌结果同步后若能匹配实际牌点（普通攻防牌），预测面板会自动使用已确认的牌点收窄攻防范围，重算预计伤害与击倒率。
- **状态提示**：计入实际出牌点数后，面板显示「已计入实际牌点」；未结算或无法匹配的牌点继续沿用原有的预测范围与判定骰。

## [3.1.3] - 2026-11-04

### 启动与主线程调度

启动阶段的等待与调度做了收敛，体感上主要体现在进入游戏与切换界面时：

- **共享就绪探测**：所有模组共享一次「游戏已可玩」的探测，不再每个模组各跑一份轮询；日志里只会出现一条 `游戏已就绪: 启动门等待 …`。
- **各自上限继续生效**：每个模组仍按自己的等待上限初始化，不会被等待时间最长的模组拖住。
- **兜底不卡死**：探测若提前结束（异常、主线程泵尚未就绪），等待中的模组会直接在自己的上限处继续初始化，不会停在启动门。
- **主线程识别自愈**：主线程 ID 只从 UniTask PlayerLoop 或帧泵线程确认；记录不正确时会自动更正，避免误把后台线程当主线程后出现调度延迟。
- **主线程调度自等待保护**：若等待排空的线程本身就是主线程，超过 100 ms 立即放弃并报告，不再等到超时让画面停住。

### 原生音频通道改为硬编码关闭

- 原生音频服务（UDP 端口 + `<audio>` 文件通道 + MCI 播放）改由加载器代码常量控制，当前固定关闭；`doorstop_config.json` 的 `audioControlEnabled` 仍会被读取与保留，但不再决定是否启动。
- 影响：**自定义音效 / BGM 替换不可用**（例如 AudioSkinMod 的音效方案）。游戏本体的音乐与音效不受影响。
- 加载器通过 `CESIUM_AUDIO_ENABLED` 告知 SDK 真实状态，并清理上一次运行遗留的 `port.txt` / `state.txt`，避免音效请求发往旧端口后静默丢失。
- 调试 Shell 中执行 `set audioControlEnabled true` 会提示该通道已在代码中关闭。

### 音频子系统开销

- 原生音频控制通道改为事件驱动（目录变更通知 + 兜底周期重读），空闲时不再持续打开请求文件；通知句柄创建失败的目录自动退回轮询读取。重复播放同一音效时复用已加载的 MCI 槽位。
- SDK 侧：未注册任何替换规则且没有事件订阅者时，声音事件直接放行；`configId → 事件名/事件 ID` 的结果做缓存；替换规则查询改为无锁读取；Unity 音频接口绑定日志只输出方法数量，不再拼接全部方法签名。

### 内置模组

- **角色半透明（CharacterTransparencyMod）**：按住热键时不再每帧遍历角色层级，只维持已修改过的渲染器透明度，降低持续按住时的开销。
- **星币商店助手（StarCoinShopMod）**：缓存 UI 管理器查询，并在面板关闭时释放，减少每帧重复查找。

## [3.1.2] - 2026-11-03

### 新增内置模组：商店与筹码看板（ShopRelicPeekMod）

在游戏画面右上角独立显示商店货架与筹码选择动态：

- **商店货架实时看板**：
  - 当任意玩家进入商店时，实时展示当前货架上的 4 张卡牌（附带星币费用）。
  - 当货架卡牌被购买时，实时标红提示 `(已售)`。
- **筹码选择与刷新追踪**：
  - 当任意玩家进入筹码选择时，实时展示当前轮次的 3 枚候选筹码。
  - 支持追踪多轮刷新历史，保留刷新前的候选记录；选定筹码后高亮展示最终结果并在保留指定时长后自动隐藏。
- **双看板独立排版与动态避让**：
  - 商店信息与筹码信息采用双层独立看板排版，互不遮挡；当两侧高度重叠时自动执行垂直动态避让。
- **一键清空热键**：
  - 默认按 `T` 键可立即清空并隐藏当前所有看板信息，在处于聊天框输入或文本输入聚焦时不响应热键。
- **坐席颜色区分**：
  - 玩家名称与序号按官方一至四楼经典配色（红、绿、蓝、黄）着色，辨识直观。
- **完整多语言配置**：
  - 随包配置带完整多语言注释（简中、繁中、英文、日文），Toys 玩具页可直接捕获修改快捷键与各项显示开关。

## [3.1.1] - 2026-11-03

### 新增内置模组：角色半透明助手（CharacterTransparencyMod）

- 按快捷键 `H`（默认）使游戏中的角色半透明化（默认 36% 不透明度），方便在角色堆叠或处于关键地块时清晰查看下方地块图标、事件与怪物信息。
- **触发模式开关**：提供 `holdMode` 开关，支持「长按切换」（按住半透明、松开恢复）与「点击切换」（按一次开启、再按一次恢复），默认为长按模式。
- **自定义不透明度**：支持在配置中自定义目标不透明度（`opacity`，范围 0.0 ~ 1.0 或 0 ~ 100%）。
- **技能兼容与透明度还原**：松开或切回时精准还原角色原本的透明度，与角色隐身技能（如邦妮、修女）互不冲突。
- **输入保护**：处于聊天输入框或文本聚焦状态时不响应热键。
- 随包配置带完整多语言注释（简中、繁中、英文、日文），Toys 配置界面可直接捕获修改快捷键与参数。

### SDK 路径服务（CesiumLoader.SDK.IO.Path / SdkPath）

- **统一路径发现**：提供 `GameDirectory`、`LoaderDirectory`、`ModsDirectory`、`ConfigsDirectory`、`LogsDirectory`、`SkinsDirectory`、`AudioDirectory`、`SpeedDirectory`、`WindowDirectory` 等属性，由加载器与环境变量直接协商，告别易失效的反射与相对路径猜测。
- **便捷定位与子路径拼接**：提供 `GetGamePath(...)`、`GetLoaderPath(...)`、`GetModDirectory(...)`、`GetModPath(...)`、`GetModDataPath(...)`、`GetModConfigPath(...)`、`GetSkinPath(...)`、`GetAudioPath(...)` 等 API，支持一键拼接模组目录、数据目录与资源文件。
- **免冲突门面**：
  - `CesiumLoader.SDK.IO.Path`：包含全套路径属性、查找方法与常用 `System.IO.Path` 转发（如 `Combine`、`GetFileName` 等），模组无需额外引用 `System.IO`。
  - `CesiumLoader.SDK.SdkPath` 与 `CesiumLoader.SDK.IO.Paths`：提供根命名空间和复数别名，在同时使用 `System.IO` 时彻底避免类名歧义。
- **目录安全保障**：内置 `EnsureDirectoryExists(...)` 与 `SanitizeFileName(...)`。

## [3.1.0] - 2026-11-03

### 新增内置模组：星币商店助手（StarCoinShopMod）

- 在主界面商城「星币商店」标题旁添加「一键购买」按钮，按槽位顺序自动购买并领取商品。
- 自带冷却间隔保护（默认 0.5 秒），防止快速点击触发请求并发丢单。
- 模组配置中提供 8 个槽位的独立开关（`buySlot1` 至 `buySlot8`），默认启用 1、2、7、8 号槽位，可根据需求在配置界面灵活开启或关闭。
- 完整支持多语言配置项说明与注释。

### 战斗胜率助手（CombatOddsMod）怪物防守建议修正

- 修正怪物作为防守方时的策略提示：当防守者为怪物时，不再提示「建议防守」或「建议躲避」，保持提示逻辑与战斗实际参与者一致。

### 音频子系统与运行时音效替换

- SDK 接入独立音频子系统，提供更可靠的音频播放、音效截获与运行时资源替换能力。
- 随包内置 AudioSkinMod，支持对游戏内置音效进行无感替换。

## [3.0.0] - 2026-11-02

### 模组启动门（就绪即启动）

将原先模组启动时的固定 30 秒等待调整为启动门就绪判定，大幅加快模组初始化速度：

- 游戏进入可玩场景（主界面、战斗、单人等）且主界面或 UI 面板打开后即判定为就绪，稳定 1 秒后立刻初始化全部模组，不再需要盲等 30 秒。
- 模组原有的 `delayMs`（默认 30 秒）现在作为等待上限兜底；若因特殊原因未触发就绪判定，到达上限后仍会正常触发初始化。
- 探测过程全程采用只读检查，不会触发单例提早构造。
- 环境变量选项：若需要恢复旧版的固定等待行为，可设置 `CESIUM_MOD_BOOT_GATE=0`。

### 战斗胜率（CombatOddsMod）性能优化与生命周期管理

- 优化战斗胜率与攻防加成面板的计算路径，减少每帧与每回合的堆内存分配。
- 规范模组生命周期监听清理，在战斗结束与场景切换时集中释放事件与状态缓存。

### 命令行工具（apcsm）支持通过 NuGet 安装

CesiumLoader 脚手架与打包工具已发布至 NuGet（包名 `apcsm`），可作为 .NET 全局工具直接安装与升级：

```shell
dotnet tool install -g apcsm
dotnet tool update -g apcsm
```

支持快速创建新模组项目（`apcsm new`）、编译（`apcsm build`）与打包分发（`apcsm package`）。

## [2.9.2] - 2026-11-01

### 新内置模组：PVE 波次预告

在 PVE 合作挑战中把「任务波次」的刷新回合、波次标题和怪物名单画到地图上。

- 覆盖全部 PVE 地图与难度：82007 / 82008 / 82010 / 82012 / 82013 / 82014 / 82015 / 82016 / 82017。
- 按回合显示波次标题与刷新内容，例如「第 3 回合：孩子王嘎呜登场，刷新 1 个采集小熊，1 个闹钟猫头鹰」。
- 有精确地块时，按地块显示分配到的那只怪，并按类别区分：
  - `首领·孩子王嘎呜`
  - `精英·采集小熊`
  - `普通·闹钟猫头鹰 ×3`
- 配置没有给出精确地块时，只标出该地图的怪物地块并注明「位置随机」，不会把整波名单贴到每个地块。
- 左上角显示本局完整波次列表，当前进度高亮。
- 默认关闭；进入 PVE 后按 `O` 打开或关闭。聊天输入框获得焦点时不会误触。
- 地图标记比岔路地块标记更高，并可在配置里用 `labelLift` 继续调整。

配置项：`enabled`（默认 `false`）、`toggleKey`（默认 `O`）、`fontSize`、`heightOffset`、`labelLift`、`showSchedulePanel`、`showOnlyNextWave`、`showRandomLandHints`、`maxWaves`。

内置模组同步到 17 个。

## [2.9.1] - 2026-10-31

### 回合时钟：选人、结算、房间等待与剧情自动播放

变速会把引擎里的倒计时一起加速，回合时钟现在把这些界面上的倒计时也按真实时间走：

- **选人界面**（选英雄、选皮肤）：到点不再提前自动确认；
- **结算界面**：自动翻页按真实时间走，战报可以看完；
- **房间等待**：等待超时不再提前退出房间，房主也不会提前把房主转给别人；
- **剧情自动播放**：翻页按真实时间走，想让它跟着变速跑可以在配置里关掉。

每处都有独立开关（`heroSelect` / `settlement` / `roomWait` / `storyAuto`，默认开启），旧配置在首次启动时自动补齐这四个开关。动画、战斗表演、其他玩家回合与 PVE 怪物回合仍按你设置的倍率加速。

### 战斗胜率：移动速度加成

- 新增可选显示（默认关闭）：自己角色卡「查看筹码」按钮正上方，以及棋盘上每名玩家头顶的攻防标签里带上移速加成，例如 `移速+2`、`攻 6  防 4  速 +2`。
- 预测会累加已知的移速来源：筹码常驻、技能与道具 Buff（含 `下次移动速度±N` 这类一次性效果）、服务器推送的临时加减速，以及按层数或条件计算的条目。服务器每次移动顺带下发的各 Buff 实际贡献会覆盖本地数值。
- 客户端读不到来源的常驻加成（建筑效果、隐藏被动等）会自动校准：连续两次投骰的「实际 − 预测」一致时，把差额并入之后的预测。
- 观战与回放显示当前查看玩家的数值；PVP 没有「查看筹码」按钮，角色卡读数放在防御数字右侧。
- 配置项：`ShowMoveBonus`（默认 `false`）、`MoveBonusFontSize`、`MoveBonusOffsetX` / `MoveBonusOffsetY`、`LogMoveBonusDetail`。

## [2.9.0] - 2026-10-31

### 调试 Shell

控制台里的 `cesium>` 提示符现在按常见 shell 的方式编辑：

- `←` / `→` 移动光标，`Ctrl+←` / `Ctrl+→` 按词移动；`Home` / `End`（或 `Ctrl+A` / `Ctrl+E`）跳到行首 / 行尾。
- `Backspace` / `Delete` 删光标前 / 光标处的字符；`Ctrl+Backspace` / `Ctrl+Delete` 按词删除。
- `Ctrl+W` 删前一个词，`Ctrl+K` 删到行尾，`Ctrl+U` 删到行首，`Ctrl+Y` 粘回刚删掉的内容。
- `↑` / `↓` 翻历史命令；翻历史前没提交的内容会保留，翻回最新时恢复。
- 命令较长、输入折行时，光标仍然停在正确的字符位置。

### Tab 补全

- 第一个词补全命令名：`statu` + `Tab` → `status`。
- `help` 后面补全命令名。
- `get` / `set` / `ls` 后面补全配置键：`get loader.consoleT` + `Tab` → `get loader.consoleTopmost`。
- 只有一个候选时直接补齐并补一个空格；有多个候选时先补公共前缀，再按 `Tab` 在下方列出全部候选。
- 引号里的内容不补全。

### 控制台日志

- 模组日志转发到控制台时按级别着色：`DBG` 暗灰、`INF` 默认灰白、`WRN` 黄色、`ERR` / `FTL` 红色；时间戳与级别保持暗灰。
- 日志文件内容不变，仍是纯文本。

### 发布包

- 加载器包新增 `CesiumLoader-NOTICE.txt`（版权、许可与免责声明）和 `CesiumLoader-LICENSE.txt`（AGPL-3.0 全文）。
- 两个文件会同时出现在游戏 exe 目录（`version.dll` 同级）和 `AstralParty_ModLoader` 目录；安装或使用即表示同意该许可。

## [2.8.11] - 2026-10-30

- 修复「多语言支持」在游戏设置里的入口：
  - 国服客户端的画面页按区域控制器隐藏了语言行，之前只能在模组 `config.json` 里改语言，设置界面看不到入口。
  - 现在打开「设置 → 屏幕」会显示完整的语言行（标题 + 下拉框），可选简体中文 / 英文 / 日文 / 繁中，确认后重新登录生效。
- 多语言数据与切换逻辑不变：国服未翻译的内容保持简中，首页横幅沿用国服素材。

## [2.8.10] - 2026-10-30

- 新增内置模组「多语言支持」（LanguageUnlockMod）：
  - 国服客户端在「设置 → 屏幕 → 语言」里启用 **英文 / 日文 / 繁中**；国际服原生支持这 4 种语言，模组检测到后不介入。
  - 切换后界面文案与卡牌、技能、道具、剧情等正文同步切换；选择写入模组 `config.json`，下次启动自动应用。
  - 国服尚未翻译的内容保持简中，不会出现空白；字体使用游戏自带资源，切换前会预检，取不到时回退简中字体。
  - 首页横幅沿用国服素材，避免外语横幅图缺失导致的空白。
- 新增内置模组「帧率解锁」（UnlockFrameRateMod）：
  - 在游戏「设置 → 屏幕 → 帧率」下拉框里追加 **144 / 165 / 240 / 360 / 不限帧** 五个选项，选中后由游戏自己应用并保存。
  - 原生 30/60/90/120 选项不变；游戏重建配置表后会自动补回追加项。
  - 「不限帧」需要关闭游戏内垂直同步（勾选垂直同步时游戏会置灰帧率下拉框）。
  - 关闭模组即恢复原版列表。
- SDK 新增 `CesiumLoader.SDK.Engine.UnityFrameRate`：`Target`、`VSync`、`SetTarget`、`SetUnlimited`、`SetVSync`、`Describe`，用于在运行时读写目标帧率与垂直同步。

## [2.8.9] - 2026-10-30

- 战斗胜率助手（CombatOddsMod）：
  - 攻方投出 0 点时不再被当作“尚未投骰”。摩西【破绽】等把怪物战斗骰点压到 0 时，战斗面板按有效 0 点计算，正确给出闪避必定成功。
  - 攻方尚未投骰时仍按最坏情况（`MaxAtk` 加判定骰）估算，不会把未投出的 0 当成已投出的点数。
- SDK 新增战斗子阶段：
  - `GameEvents.CurrentBattlePhase`、`GameEvents.AttackerHasRolled`、`GameEvents.AttackerPoint` 区分“骰子尚未落地”与“投出 0 点”；`AttackerPoint` 未投骰时为 `-1`。
  - 新增 `GameEvents.BattlePhaseChanged` 事件。攻方投出 0 点时战斗数值不变，`BattleUpdate` 会被去重，订阅该事件才能在骰子落地时立即刷新。

## [2.8.8] - 2026-10-30

- 新增内置模组「快捷短语扩展」（QuickChatPlusMod）：
  - 战斗内快捷短语列表补入房间等待、结算与其他模式的既有短语；PVE 列表从 16–19 条扩展到 32 条。
  - 列表超出屏幕时自动限高并支持滚轮或拖动滚动；默认同时显示 16 条，可在 `config.json` 的 `maxVisibleItems` 调整（0–60，`0` 表示按屏幕可用高度尽量多）。
  - 短语文本与发送沿用游戏原版，其他玩家无需安装本模组也能看到；模组只改变本机的列表内容。
  - 战役 PVE、练习 PVE 原本没有快捷短语列表，启用后可以正常打开。
  - 配置项：`enabled`、`includeRoomChats`、`includeResultChats`、`includePvpModes`、`maxVisibleItems`。

## [2.8.6] - 2026-10-28

- 模组配置支持多语言说明：`config.json` 顶层新增保留键 `_comments`，为每个配置项提供简中、繁中、英文、日文说明。
  - Toys 的模组配置弹窗按界面语言显示说明，缺失时依次回退到同语系中文、英文、日文。
  - 第三方模组也可以只写一句字符串，所有语言共用。
  - 说明保存在配置文件末尾，Toys 保存配置时会原样保留；没有说明的旧配置界面保持不变。
- SDK 新增 `ConfigDoc`、`ModConfig.Describe()` 与 `ModConfig.SetDefault(key, value, ConfigDoc)`。模组初始化时补齐说明即可，已有用户值不会被覆盖，旧配置升级后会自动补上说明。
- 全部内置模组补齐配置项说明（简中 / 繁中 / 英文 / 日文），首次进入游戏或打开 Toys 配置页即可看到。

## [2.8.4] - 2026-10-27

- 新增内置模组「隐藏 HUD」：按住反引号键（Tab 上方）隐藏战斗 HUD，松开恢复；也可以改成按一下切换。
  - 默认键 `BackQuote`，长按 0.35 秒触发；`pressMode=Toggle` 改为切换。
  - 手牌、怪物信息、头像与其他 HUD 可分别开关（`hideHandCards`、`hideMonsterDisplay`、`hideAvatars`、`hideOther`），`hideAllHud` 可一键全隐藏。
  - 只改界面可见性，不拦截鼠标键盘，不向服务器发送操作。
- 战斗胜率助手 2.5.0：怪物名字/血量信息条右侧显示主动技能冷却，例如 `CD 2/3`，白字黑描边、字号小于名字。
  - 释放主动技能时取服务器下发的本次冷却，之后每轮 -1；默认只显示 BOSS 与配表里真正带主动技能的怪物，普通/精英的攻击类技能不显示（可用 `ShowMonsterCdForAllMonsters` 打开全部）。
  - 位置可用 `MonsterCdOffsetX` / `MonsterCdOffsetY` 微调。

## [2.8.3] - 2026-10-26

- 新增内置模组「回合时钟」：变速时你自己的操作倒计时仍按真实时间走 —— 2 倍速下 30 秒的回合窗口依旧是 30 秒真实时间，动画、战斗表演、其他玩家回合与 PVE 怪物回合照常加速。
  - 覆盖掷骰、选方向、商店、事件、筹码、战斗出牌/防御等由你操作的窗口。
  - 其他玩家回合的倒计时显示也按真实时间走，可用 `otherPlayers` 关闭。
  - 只在倍率大于 1.0x 时生效；中途改倍率或关掉变速都不会残留状态。
  - 配置：`enabled`、`otherPlayers`、`dryRun`、`logWindow`、`speedRefreshSeconds`，成员名相关键仅在排障时使用。

## [2.8.2] - 2026-10-26

- 战斗胜率助手 2.4.0：左侧玩家栏在主动技能 CD 右侧显示每名玩家的剩余手牌数，图标使用游戏自己的卡牌图标；摸牌、出牌、换牌与净化后自动刷新。0 张时数字显示为暖色。
  - 新增配置 `ShowHandCount`（默认开启）：关闭后不再显示手牌数。
  - 新增配置 `LogHandDetail`（默认关闭）：把每名玩家的手牌数变化写入加载器日志。

## [2.8.1] - 2026-10-25

- 修复随包 `doorstop_config.json` 里的 SDK 版本没有同步到 2.8.0 的问题（仍为 `2.7.2`）：装出来的配置会声明偏低的 SDK 版本，声明要求更高版本的模组可能被误判为不兼容。
- 随包配置模板补上 `debugShell` 项（CesiumLoader Debug Shell，默认开启），新安装可以直接在配置文件里看到这个开关。

## [2.8.0] - 2026-10-25

- 新增 CesiumLoader Debug Shell：在控制台窗口里直接输入命令，查看环境、改配置、看日志，不用改文件或重启游戏。
  - 配置键为 `loader.<字段>` 与 `<ModId>.<键>`，`ls` 列出全部可配置项，`get` / `set` 读写单个键。
  - 命令：`help`、`status`、`env`、`paths`、`mods`、`hooks`、`log`、`proc`、`ls`、`get`、`set`、`reload`、`clear`、`detach`、`exit`。
  - 修改配置立即写盘，保留原有注释与格式，原文件备份为 `.bak`；写盘前重新解析校验。
  - 加载器字段按生效时机区分“立即生效 / 只能开启 / 重启后生效”；模组配置由模组自身热重载。
  - 鼠标滚轮可回看控制台日志；按住左键拖选、右键或 `Enter` 复制，开始输入时视口自动回到底部。
  - 支持 `Ctrl+V` 与 `Shift+Insert` 粘贴；粘贴只填入当前行，不会自动回车执行。
- 新增配置项 `debugShell`（默认开启）：控制台显示 CesiumLoader Debug Shell，可直接查环境、改配置、看日志；设为 `false` 后只显示日志。
- 战斗胜率助手 2.3.9：每次战斗读数的多行框默认不再写日志（`LogBattleOdds`，需要排障时打开）；没有 UI 渲染后端时不再把通知文本镜像进日志。
- `set` 支持数值范围与类型校验，例如倍率拒绝低于 1 倍、超时限制 1–3600。
- 控制台窗口始终由传统控制台承载：Windows 默认终端设置只作用于控制台程序启动时创建的控制台，不会接管加载器后续分配的控制台。

## [2.7.0] - 2026-10-25

- 启动日志重新排版：控制台按窗口宽度折行，续行缩进对齐正文；中英文与 emoji 按两列宽度计算，调整窗口大小后立即生效。
- 日志里的长路径改为 `<loader>\`、`<game>\`、`%LOCALAPPDATA%\` 简写，绝对根目录只在开头打印一次。
- mod 清单与加载结果合并成一张表（序号 / 名称 / 版本 / 结果 / 耗时），去掉重复的 `[i/n]` 编号；`Assembly.Load` 的重载扫描整个过程只报一次结论。
- 变速与窗口置前两个文件通道各合并为一行；倍率统一显示为 `2.0x`；空行不再写入日志文件。
- 新增环境行：游戏版本、Unity 引擎版本（`UnityPlayer.dll`）、进程号与位数。
- `[hijack]` 标签改为 `[loader]`，并区分标题、成功、失败、警告、禁用与路径的配色。
- 原生层日志文本全部改为英文，包含 Steam 绕过各阶段的诊断输出；控制台或管道不可写时改用其他输出方式，重定向到文件时不再丢内容。

SDK 程序集标识保持 2.5.1.0，已安装的 mod 无需重新编译；2.6.x 的配置与模组布局照常读取。

## [2.6.2] - 2026-10-23

- 「回合置前」新增匹配成功触发：游戏显示匹配成功结果时，把游戏窗口切换到前台。
- 「回合置前」新增开房准备触发：匹配成功开房后、游戏开始前的等待阶段，其他玩家发送“准备”之类的房间快捷消息时，把游戏窗口切换到前台。
- 「回合置前」新增 `focusOnMatchSuccess` 与 `focusOnRoomChat` 配置，可分别关闭这两类提示。

窗口已经在前台时请求被静默忽略；回放和观战不触发。

## [2.6.0] - 2026-10-23

- 新增配置热重载：变速、自由相机、战斗辅助、岔路地块标记、自动感谢、手牌查看、诊断工具在游戏运行中修改 `config.json` 后自动应用，无需重启游戏。
- 配置解析支持 `//` 与 `/* */` 注释，Toys 生成的带注释空配置可直接读取。
- 热重载遇到写到一半或损坏的配置时保留当前设置，不覆盖正在编辑的文件；同一份坏内容只提示一次。
- 新增内置模组「回合置前」：轮到自己回合、选择筹码、战斗询问、战斗出牌、攻击骰或防御选择时把游戏窗口切换到前台，窗口已在前台时不打扰；可在配置中开关并调整冷却。
- 新增窗口置前控制文件通道，可在 `doorstop_config.json` 中用 `windowControlEnabled` 关闭。

角色皮肤、卡面皮肤等需要重新加载资源的模组仍需重启游戏后生效。

## [2.5.2] - 2026-10-17

- 战斗辅助的技能 CD 改为直接取服务器推送的冷却消息：每轮按玩家分别更新，释放技能与冷却修正（天赋、遗物、地图效果）即时生效。
- 技能 CD 的冷却上限取该玩家最近一次释放时实际生效的值，强化、天赋与遗物改变上限时同步更新；最终回合的结束标记不再显示成冷却。
- 角色皮肤的动画位移与位置抖动跟随游戏自身的时序与包内原帧锚点。

## [2.5.1] - 2026-10-16

- 战斗辅助在左侧所有玩家头像的昵称上方显示各自技能 CD，冷却上限跟随角色、模式和天赋。就绪显示绿色，冷却中显示黄色，可通过 `ShowSkillCooldown` 关闭。
- 修复战斗辅助配置页为空的问题，启动时补齐缺少的配置项并保留已有设置。
- 修复 SDK 旧式回调入口的 Mod 上下文注册，配置与日志归属对应模组。
- 新增内置岔路地块标记：PVE 三岔路相邻地块按邻接顺序显示红 A、黄 B、蓝 C 与地块 ID，支持配置关闭。
- 控制台遵循 Windows 默认终端设置；传统控制台支持置顶，Windows Terminal 窗口由终端管理。

## [2.5.0] - 2026-10-15

- 适配《吉星派对》3.3.0 / Unity 2022.3.62f3，使用新版游戏程序集重新编译 SDK 和全部 7 个内置模组。
- 修复游戏文本枚举变化导致的卡牌、筹码、技能及占卜名称查询错位。
- 默认皮肤包刷新为 196 张官方卡面，补齐建筑卡及地图事件的普通/SFW 图片；默认皮肤继续作为独立附件提供。
- 角色皮肤适配 Unity 2022 资源基线。
- 修正 CombatOddsMod 的普通攻击预测：普通命中最低造成 1 点伤害。

加载器、默认皮肤与 SDK 工具包各提供版本化文件名及固定文件名，共 6 个附件。
