# SDK 生命周期与日志

命名空间：`CesiumLoader.SDK.Mods`（生命周期）；`CesiumLoader.SDK.Logging`（日志）

## ModBase — mod 生命周期基座

`ModBase` 同时提供**面向对象子类模式（推荐）**与**轻量回调模式（兼容旧模组）**：

```csharp
public abstract class ModBase : IMod
{
    // 推荐：面向对象生命周期
    public static T Run<T>(T mod, int delayMs = 30000, string tag = null) where T : ModBase;

    // 兼容：回调式入口（tick 为 null 时纯事件驱动，不空转）
    public static void Run(Action init, Action tick = null, int delayMs = 30000, string tag = "MOD");

    public ModContext Context { get; }          // 上下文（Directory / RegisterCleanup 等）
    public ModLifecycleState State { get; }     // 当前生命周期状态
    public ModLogger Log { get; }               // 自动带模组标签的日志器
    public ModConfig Config { get; }            // 自动落盘至 mods\{ModId}\config.json

    public virtual string Name { get; }
    public virtual string Version { get; }
    public virtual string Author { get; }
    public virtual string Description { get; }

    public virtual void OnLoad() { }                                    // 启动门前（勿访问游戏单例）
    public virtual void OnInitialize() { }                              // 游戏就绪后主线程执行
    public virtual void OnSceneLoaded(Scene scene, LoadSceneMode mode) { }
    public virtual void OnSceneUnloaded(Scene scene) { }
    public virtual void OnUpdate() { }                                  // 仅覆写时注册，不覆写零开销
    public virtual void OnLateUpdate() { }                              // 仅覆写时注册
    public virtual void OnGUI() { }                                     // UI 渲染后端可用时调用
    public virtual void OnConfigChanged() { }                           // 配置热重载后主线程触发
    public virtual void OnUnload() { }                                  // 退出卸载（SDK 已先执行自动清理）
}
```

| 参数 | 说明 |
|---|---|
| `mod` | `ModBase` 子类实例；SDK 自动注册 `ModContext`、主线程生命周期与配置热重载，卸载时自动清理订阅、协程与 UI |
| `init` | 回调模式初始化委托（订阅事件/读配置），可为 `null`。在启动门通过后于主线程执行一次 |
| `tick` | 回调模式可选每秒轮询，默认 `null`（纯事件驱动，无轮询开销） |
| `delayMs` | **启动上限**，默认 **30000ms**。游戏就绪即初始化，最坏才等满这么久（兜底：启动早期访问 `NetManager`/`UIManager` 等单例触发 0x80000003） |
| `tag` | 日志来源标签，写入日志的 `[tag]` 前缀；对象模式省略时默认使用 `mod.Name` |

### 行为细节

- `Run` 内部是 `UniTaskVoid` 异步循环（`Forget()` 即发即弃），不阻塞加载线程。
- `init` 抛异常 → 记录 `init 异常`，**继续**进入 tick 循环。
- `tick` 每次抛异常 → 记录 `tick 异常: {Message}`，**循环不中断**。
- 循环外层 catch → 记录 `运行循环异常`。

### 启动门（为什么不再固定等 30 秒）

mod 由加载器在 HybridCLR 热更就绪时调用 `Main()`，此时游戏自己还在启动。旧实现固定等 30 秒再初始化，等于用挂钟赌"游戏已经启动完"。

现在是**等待上限 + 就绪判定**：

| 情况 | 行为 |
|---|---|
| 判定到游戏就绪 | 场景和 UI 面板连续就绪达到 `SettleMs`（默认 200ms）后，错峰初始化 |
| 到 `delayMs` 仍未就绪 | 当前 mod 进入兜底初始化。日志记录真实耗时和最后一次探测结果 |
| `delayMs <= 0` | 不等待 |

- 就绪条件是已经进入可玩场景（`Home`/`Battle`/`SinglePlayer`/`SelectMusic`/`Music`），同时有 UI 面板打开。探测只读游戏已有的单例和属性，避免触发懒构造。
- 共享探测默认每 100ms 检查一次，各 mod 分别计算自己的等待上限。一次超时只放行到达上限的 mod。确认就绪后，后启动的 mod 可直接通过。
- 已在等待的 mod 默认以 35ms 间隔错峰初始化，以减轻同一帧的负载。错峰时间另计。
- 启用启动门时，等待上限、探测间隔和稳定期按真实时间计算，Unity 变速不会缩短超时。可在运行时调整 `StartupGate.PollIntervalMs`、`StartupGate.SettleMs` 和 `StartupGate.StaggerIntervalMs`。
- 设置 `CESIUM_MOD_BOOT_GATE=0`（也接受 `false` 或 `off`），或将 `StartupGate.Enabled` 设为 `false`，会恢复按游戏时间计算的固定 `delayMs` 延迟。

### 典型用法

#### 方式一：继承 `ModBase`（推荐）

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
            GameEvents.StartAutoHook(); // 内部自动维持战斗与房间 RPC 挂钩
        }

        public override void OnConfigChanged()
        {
            // 配置热重载后刷新状态
        }

        public override void OnUnload()
        {
            GameEvents.CardUsed -= OnCardUsed;
        }

        private void OnCardUsed(long pid, int cardId, int remain)
        {
            Log.Info($"玩家 {pid} 出牌 {Names.Card(cardId)}");
        }
    }
}
```

#### 方式二：轻量回调模式（纯事件驱动）

```csharp
public static class ModEntry
{
    public static void Main()
    {
        ModBase.Run(OnInit, tick: null, tag: "MyMod");
    }

    static void OnInit()
    {
        GameEvents.CardUsed += (pid, cardId, remain) => { /* ... */ };
        GameEvents.StartAutoHook();
    }
}
```

> `GameEvents.EnsureHooked()` 里，战斗相关的回调只在“已经进入战斗”时才挂钩，匹配/选人相关回调则由 `EnsureRoomHooked()` 单独挂钩；所有单例读取都先过 `hasInstance`，不会在游戏启动早期强行构造单例。所以它不需要前置等待，`StartAutoHook()` 从第一帧就可以开始轮询。

### 退出卸载（`OnUnload` 与后台线程）

- `ModHost` 会在游戏退出触发 `Application.quitting` 时，于主线程按**逆序**自动执行每个已注册模组的 `ModContext.Cleanup()` 与 `OnUnload()`，随后停止主线程泵与配置轮询线程。
- 单个模组的 `OnUnload()` 抛异常会被隔离并写入错误日志，不影响其余模组完成卸载。
- 若模组自建了 `System.Threading.Thread`：务必在 `OnUnload()` 中关闭套接字/置停止标志，并确保循环中经过 `Thread.Sleep` / `WaitHandle` 等 IL2CPP 可中断等待点，避免阻塞 `il2cpp_shutdown()`。

## SdkLog — 日志

```csharp
public enum SdkLogLevel { Debug = 0, Info = 1, Warn = 2, Error = 3 }

public static class SdkLog
{
    public static void Init();
    public static void Write(string line);                       // 默认 Info, tag="SDK"
    public static void Write(string tag, string line);           // 默认 Info
    public static void Debug(string tag, string line);
    public static void Info(string tag, string line);
    public static void Warn(string tag, string line);
    public static void Error(string tag, string line);
}
```

### 输出位置与格式

- 写入加载器**本次启动**的 activity 日志：环境变量 `CESIUM_ACTIVITY_LOG_FILE`（完整路径，形如
  `<logs>\activity-mod-<yyyyMMdd>-<HHmmss>-<pid>.log`）→ 未设置时回退 `CESIUM_LOG_DIR\activity-mod.log`
  → 两个都没有时回退 `%LocalAppData%\AstralParty_ModLoader\logs\activity-mod.log`。
- 所有 mod 共用**同一个文件**（加载器只转发这一个文件到控制台窗口）。
- **每次启动一套日志文件**：引导日志 / activity 日志 / 错误日志三个文件共用同一个会话标识
  `<yyyyMMdd>-<HHmmss>-<pid>`，所以上一次启动的 mod 日志不会和这一次交错在一起；
  排查时先按名字（或修改时间）挑出对应那次启动的文件。
- 每行格式：`[HH:mm:ss.fff] [级别] [tag] 内容`，例如：

```
[22:28:56.443] [INF] [ActivityLog] [用牌] 企鹅鹅大魔王 (我) 使用了 攻击(中)(10001) (剩3张)
```

级别标签：`DBG` / `INF` / `WRN` / `ERR`。转发到控制台时按级别着色：`DBG` 暗灰、`INF` 默认灰白、
`WRN` 黄色、`ERR`/`FTL` 红色，时间戳与级别保持暗灰；日志文件里始终是纯文本。

### 级别过滤

- 环境变量 `CESIUM_LOG_LEVEL`（`Debug`/`Info`/`Warn`/`Error`，不区分大小写）控制最小显示级别，默认 `Info`（Debug 被过滤）。
- `Init()` 幂等，可多次调用；`Write`/`Info`/`Warn`/`Error`/`Debug` 内部自动初始化。
- 所有写日志操作带 try/catch，日志失败不影响 mod 运行。
