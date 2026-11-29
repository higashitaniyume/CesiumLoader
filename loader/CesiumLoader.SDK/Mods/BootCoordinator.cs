using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Updates;
using CesiumLoader.SDK.UserInterface;
using Cysharp.Threading.Tasks;

namespace CesiumLoader.SDK.Mods
{
    /// <summary>加载器启动编排阶段。</summary>
    public enum BootPhase
    {
        /// <summary>尚未开始(没有任何模组接入启动编排)。</summary>
        None = 0,

        /// <summary>等待游戏从启动/登录切入可玩场景。</summary>
        WaitingForGame = 1,

        /// <summary>游戏已进入可玩场景, 等待界面稳定期结束。</summary>
        Settling = 2,

        /// <summary>正在执行各模组的初始化入口(OnInitialize / init)。</summary>
        InitializingMods = 3,

        /// <summary>模组入口已执行完毕, 正在等待重型异步/分帧资源预热任务完成。</summary>
        PreparingAssets = 4,

        /// <summary>全部模组与预热任务已就绪(或超时兜底放行)。</summary>
        Completed = 5
    }

    /// <summary>异步/分帧预热任务状态。</summary>
    public enum BootTaskState
    {
        Pending = 0,
        Running = 1,
        Completed = 2,
        Failed = 3,
        TimedOut = 4
    }

    /// <summary>启动时间轴条目状态。</summary>
    public enum BootTimelineStatus
    {
        Pending = 0,
        Active = 1,
        Succeeded = 2,
        Warning = 3,
        Highlight = 4
    }

    /// <summary>加载画面左侧歌词滚动时间轴中的单条里程碑快照。</summary>
    public sealed class BootTimelineEntry
    {
        public string Id { get; internal set; }
        public string Title { get; internal set; }
        public string SubText { get; internal set; }
        public BootTimelineStatus Status { get; internal set; }
        public long DurationMs { get; internal set; }
        public int Sequence { get; internal set; }
    }

    /// <summary>
    /// 由模组持有的预热任务句柄, 用于向 <see cref="BootCoordinator"/> 汇报分帧/异步资源准备进度。
    /// 全部操作线程安全且幂等; 未在宿主环境激活时也安全退化为无害句柄。
    /// </summary>
    public sealed class BootTaskHandle
    {
        private readonly string _taskId;
        private readonly bool _tracked;

        internal BootTaskHandle(string taskId, string title, string modId, bool tracked)
        {
            _taskId = taskId ?? string.Empty;
            Title = string.IsNullOrEmpty(title) ? _taskId : title;
            ModId = modId ?? string.Empty;
            _tracked = tracked;
        }

        /// <summary>任务唯一标识。</summary>
        public string TaskId { get { return _taskId; } }

        /// <summary>展示给用户的任务标题。</summary>
        public string Title { get; private set; }

        /// <summary>归属模组 ID(可为空)。</summary>
        public string ModId { get; private set; }

        /// <summary>当前进度(0.0 - 1.0)。</summary>
        public float Progress
        {
            get { return _tracked ? BootCoordinator.GetTaskProgress(_taskId) : 1f; }
        }

        /// <summary>当前任务状态。</summary>
        public BootTaskState State
        {
            get { return _tracked ? BootCoordinator.GetTaskState(_taskId) : BootTaskState.Completed; }
        }

        /// <summary>当前任务是否仍未结束。</summary>
        public bool IsPending
        {
            get
            {
                BootTaskState s = State;
                return s == BootTaskState.Pending || s == BootTaskState.Running;
            }
        }

        /// <summary>上报当前任务进度(0.0 - 1.0)与可选的详情文本(例如 "128/198")。</summary>
        public void ReportProgress(float progress01, string detail = null)
        {
            if (!_tracked) return;
            BootCoordinator.UpdateTaskProgress(_taskId, progress01, detail);
        }

        /// <summary>标记任务已完成。</summary>
        public void Complete()
        {
            if (!_tracked) return;
            BootCoordinator.CompleteTask(_taskId);
        }

        /// <summary>标记任务失败(记录原因并释放启动屏障, 不阻止进入游戏)。</summary>
        public void Fail(string reason = null)
        {
            if (!_tracked) return;
            BootCoordinator.FailTask(_taskId, reason);
        }
    }

    /// <summary>某一时刻启动进度的只读快照, 供加载界面与诊断查询读取。</summary>
    public sealed class BootProgressSnapshot
    {
        public BootPhase Phase { get; internal set; }
        public bool IsActive { get; internal set; }
        public bool ShouldShowOverlay { get; internal set; }
        public bool WaitForClick { get; internal set; }
        public bool GameTransitionStarted { get; internal set; }
        public float Progress { get; internal set; }
        public string CurrentLabel { get; internal set; }
        public string DetailText { get; internal set; }
        public int TotalMods { get; internal set; }
        public int CompletedMods { get; internal set; }
        public int FailedMods { get; internal set; }
        public int TotalTasks { get; internal set; }
        public int CompletedTasks { get; internal set; }
        public int TimedOutCount { get; internal set; }
        public long ElapsedMs { get; internal set; }
        public string PlayerNick { get; internal set; }
        public IReadOnlyList<string> Warnings { get; internal set; }
        public IReadOnlyList<BootTimelineEntry> Timeline { get; internal set; }
    }

    /// <summary>
    /// 统一的启动屏障与阶段协调器。
    ///
    /// 职责:
    ///   1. 聚合所有模组(新式 <see cref="ModHost"/> 与旧式 <see cref="ModBase.Run(Action, Action, int, string)"/>)
    ///      的初始化状态, 并将每一个模组自动录入启动时间轴;
    ///   2. 允许重型资源模组(如卡面/角色皮肤/字体/音频)在启动阶段登记异步或分帧预热任务
    ///      (<see cref="RegisterTask"/> / <see cref="ModContext.BeginBootTask"/>), 将明细合入对应模组条目;
    ///   3. 为全屏加载界面(<see cref="BootLoadingOverlay"/>)提供线程安全的歌词滚动时间轴与进度快照,
    ///      仅在切入可玩场景之后覆盖画面(绝不遮挡登录页交互);
    ///   4. 对单任务与总屏障提供超时兜底, 确保任何模组异常/挂起都不会把玩家永久锁在加载画面。
    ///
    /// 开关(环境变量优先, 次选 <c>doorstop_config.json</c>):
    ///   - <c>CESIUM_BOOT_OVERLAY=0</c> / <c>bootOverlayEnabled: false</c> → 关闭加载界面;
    ///   - <c>CESIUM_BOOT_OVERLAY_WAIT_CLICK=0</c> / <c>bootOverlayWaitForClick: false</c> → 完载后自动进入游戏(默认 true 等待点击)。
    /// </summary>
    public static class BootCoordinator
    {
        /// <summary>关闭全屏加载界面的环境变量名。</summary>
        public const string OverlayEnabledEnvName = "CESIUM_BOOT_OVERLAY";

        /// <summary>控制加载完成后是否等待点击「进入游戏」按钮的环境变量名。</summary>
        public const string WaitForClickEnvName = "CESIUM_BOOT_OVERLAY_WAIT_CLICK";

        /// <summary>单个异步预热任务的默认超时上限(毫秒)。</summary>
        public const int DefaultTaskTimeoutMs = 15000;

        /// <summary>启动门放行后等待所有模组与资源任务的总超时上限(毫秒)。</summary>
        public const int DefaultBarrierTimeoutMs = 25000;

        private const string UpdateTimelineId = "__update__";
        private const string GameTimelineId = "__game__";
        private const string WelcomeTimelineId = "__welcome__";

        private sealed class ModEntryState
        {
            public string ModId;
            public string DisplayName;
            public bool Initializing;
            public bool InitDone;
            public bool Failed;
            public string FailureReason;
            public long StartedAtMs;
            public long FinishedAtMs;
        }

        private sealed class TaskEntryState
        {
            public string TaskId;
            public string Title;
            public string ModId;
            public string Detail;
            public float Progress;
            public BootTaskState State;
            public long CreatedAtMs;
            public long FinishedAtMs;
            public int TimeoutMs;
        }

        private sealed class TimelineNode
        {
            public string Id;
            public string Title;
            public string SubText;
            public BootTimelineStatus Status;
            public long StartedAtMs;
            public long DurationMs;
            public int Sequence;
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, ModEntryState> _mods =
            new Dictionary<string, ModEntryState>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<ModEntryState> _modList = new List<ModEntryState>();
        private static readonly Dictionary<string, TaskEntryState> _tasks =
            new Dictionary<string, TaskEntryState>(StringComparer.Ordinal);
        private static readonly List<TaskEntryState> _taskList = new List<TaskEntryState>();
        private static readonly Dictionary<string, TimelineNode> _timelineMap =
            new Dictionary<string, TimelineNode>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<TimelineNode> _timelineList = new List<TimelineNode>();
        private static readonly List<string> _warnings = new List<string>();

        private static BootPhase _phase = BootPhase.None;
        private static bool _gateReleased;
        private static bool _gameTransitionStarted;
        private static bool _baseTimelineSeeded;
        private static long _startedAtMs;
        private static long _gateReleasedAtMs;
        private static long _completedAtMs;
        private static string _activeModName;
        private static string _activeTaskTitle;
        private static string _activeTaskDetail;
        private static string _playerNick;
        private static int _barrierTimeoutMs = DefaultBarrierTimeoutMs;

        private static int _enabled = 1;
        private static int _overlayEnabled = 1;
        private static int _waitForClickEnabled = 1;
        private static int _configResolved;
        private static int _overlayHookRequested;
        private static int _taskSeq;
        private static int _timelineSeq;
        private static Func<long> _clockMs = DefaultClockMs;
        private static bool _disableExternalProbeForTesting;

        /// <summary>协调器总开关(默认 true)。</summary>
        public static bool Enabled
        {
            get { return _enabled != 0; }
            set { _enabled = value ? 1 : 0; }
        }

        /// <summary>是否允许显示全屏加载界面(默认 true)。</summary>
        public static bool OverlayEnabled
        {
            get
            {
                EnsureConfigResolved();
                return _overlayEnabled != 0;
            }
            set
            {
                _overlayEnabled = value ? 1 : 0;
                _configResolved = 1;
            }
        }

        /// <summary>加载完成后是否停留并等待用户点击「进入游戏」按钮(默认 true)。</summary>
        public static bool WaitForClickEnabled
        {
            get
            {
                EnsureConfigResolved();
                return _waitForClickEnabled != 0;
            }
            set
            {
                _waitForClickEnabled = value ? 1 : 0;
                _configResolved = 1;
            }
        }

        /// <summary>启动门放行后的总屏障等待上限(毫秒, 最低 1000ms)。</summary>
        public static int BarrierTimeoutMs
        {
            get { return _barrierTimeoutMs; }
            set { _barrierTimeoutMs = value < 1000 ? 1000 : value; }
        }

        /// <summary>当前所处的启动阶段。</summary>
        public static BootPhase Phase
        {
            get { lock (_lock) { return _phase; } }
        }

        /// <summary>全部模组及预热任务是否已就绪(或从未启用协调器)。</summary>
        public static bool IsCompleted
        {
            get { lock (_lock) { return _phase == BootPhase.Completed; } }
        }

        // ---------- 模组生命周期上报 ----------

        /// <summary>登记一个将参与本次启动编排的模组。</summary>
        public static void RegisterMod(string modId, string displayName = null)
        {
            if (!Enabled || string.IsNullOrEmpty(modId)) return;

            bool needHookOverlay = false;
            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);

                ModEntryState item;
                if (!_mods.TryGetValue(modId, out item))
                {
                    item = new ModEntryState
                    {
                        ModId = modId,
                        DisplayName = string.IsNullOrEmpty(displayName) ? modId : displayName
                    };
                    _mods[modId] = item;
                    _modList.Add(item);
                }
                else if (!string.IsNullOrEmpty(displayName))
                {
                    item.DisplayName = displayName;
                }

                needHookOverlay = OverlayEnabled && _overlayHookRequested == 0;
                if (needHookOverlay) _overlayHookRequested = 1;
            }

            if (needHookOverlay) TryInstallOverlaySafely();
        }

        /// <summary>标记某模组开始执行初始化, 并将其加入歌词时间轴。</summary>
        public static void MarkModInitializing(string modId)
        {
            if (!Enabled || string.IsNullOrEmpty(modId)) return;

            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);
                if (_phase == BootPhase.Completed) return;

                if (_phase < BootPhase.InitializingMods)
                    _phase = BootPhase.InitializingMods;

                ModEntryState item;
                if (!_mods.TryGetValue(modId, out item))
                {
                    item = new ModEntryState { ModId = modId, DisplayName = modId };
                    _mods[modId] = item;
                    _modList.Add(item);
                }
                item.Initializing = true;
                if (item.StartedAtMs == 0) item.StartedAtMs = now;
                _activeModName = item.DisplayName;

                UpsertModTimelineLocked(item, now);
            }
        }

        /// <summary>标记某模组初始化阶段结束。</summary>
        public static void MarkModInitialized(string modId, Exception error = null)
        {
            if (!Enabled || string.IsNullOrEmpty(modId)) return;

            List<string> logWarnings = null;
            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);
                if (_phase == BootPhase.Completed) return;

                ModEntryState item;
                if (!_mods.TryGetValue(modId, out item))
                {
                    item = new ModEntryState { ModId = modId, DisplayName = modId };
                    _mods[modId] = item;
                    _modList.Add(item);
                }

                item.Initializing = false;
                if (!item.InitDone)
                {
                    item.InitDone = true;
                    if (item.StartedAtMs == 0) item.StartedAtMs = now;
                    item.FinishedAtMs = now;
                    if (error != null)
                    {
                        item.Failed = true;
                        item.FailureReason = error.Message;
                        AddWarningLocked(item.DisplayName + " 初始化异常: " + error.Message);
                    }
                }

                UpsertModTimelineLocked(item, now);
                EvaluatePhaseLocked(now, ref logWarnings);
            }

            FlushLogWarnings(logWarnings);
        }

        // ---------- 游戏与启动门阶段通知 ----------

        /// <summary>通知协调器: 游戏已开始从登录场景切入可玩场景(可开始显示加载遮罩)。</summary>
        public static void NotifyGameTransitioning()
        {
            if (!Enabled) return;

            bool needHookOverlay = false;
            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);
                if (_phase == BootPhase.Completed) return;
                _gameTransitionStarted = true;

                TimelineNode gameNode;
                if (_timelineMap.TryGetValue(GameTimelineId, out gameNode) && gameNode.Status == BootTimelineStatus.Pending)
                {
                    gameNode.Status = BootTimelineStatus.Active;
                    gameNode.SubText = "正在载入游戏大厅...";
                }

                needHookOverlay = OverlayEnabled && _overlayHookRequested == 0;
                if (needHookOverlay) _overlayHookRequested = 1;
            }

            if (needHookOverlay) TryInstallOverlaySafely();
        }

        /// <summary>通知协调器: 游戏已进入可玩场景, 正在经历稳定期。</summary>
        public static void NotifySettling()
        {
            if (!Enabled) return;

            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);
                if (_phase == BootPhase.Completed) return;
                _gameTransitionStarted = true;
                if (_phase < BootPhase.Settling) _phase = BootPhase.Settling;

                TimelineNode gameNode;
                if (_timelineMap.TryGetValue(GameTimelineId, out gameNode) && gameNode.Status != BootTimelineStatus.Succeeded)
                {
                    gameNode.Status = BootTimelineStatus.Active;
                    gameNode.SubText = "场景已切换，正在稳定面板...";
                }
            }
        }

        /// <summary>通知协调器: 启动门已放行, 各模组开始依次初始化。</summary>
        public static void NotifyModsInitializing()
        {
            if (!Enabled) return;

            List<string> logWarnings = null;
            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);
                if (_phase == BootPhase.Completed) return;

                _gameTransitionStarted = true;
                if (!_gateReleased)
                {
                    _gateReleased = true;
                    _gateReleasedAtMs = now;
                }
                if (_phase < BootPhase.InitializingMods)
                    _phase = BootPhase.InitializingMods;

                TimelineNode gameNode;
                if (_timelineMap.TryGetValue(GameTimelineId, out gameNode) && gameNode.Status != BootTimelineStatus.Succeeded)
                {
                    gameNode.Status = BootTimelineStatus.Succeeded;
                    gameNode.DurationMs = Math.Max(0L, now - gameNode.StartedAtMs);
                    gameNode.SubText = "游戏主界面已就绪";
                }

                EvaluatePhaseLocked(now, ref logWarnings);
            }

            FlushLogWarnings(logWarnings);
        }

        /// <summary>更新玩家昵称(由主线程安全探测后写入, 用于展示欢迎语)。</summary>
        internal static void UpdatePlayerNick(string nick)
        {
            if (string.IsNullOrWhiteSpace(nick)) return;
            lock (_lock)
            {
                _playerNick = nick.Trim();
                TimelineNode welcome;
                if (_timelineMap.TryGetValue(WelcomeTimelineId, out welcome))
                {
                    welcome.Title = "欢迎回来，" + _playerNick;
                }
            }
        }

        // ---------- 异步 / 分帧预热任务 ----------

        /// <summary>
        /// 登记一个异步或分帧预热任务(推荐重型资源模组在 <see cref="ModBase.OnInitialize"/>
        /// 或 <see cref="ModBase.OnLoad"/> 中调用, 亦可通过 <see cref="ModContext.BeginBootTask"/> 调用)。
        /// 若启动屏障已经放行完毕, 返回一个立即可用但不重新锁屏的游离句柄。
        /// </summary>
        public static BootTaskHandle RegisterTask(string taskId, string title = null,
            ModContext owner = null, int timeoutMs = DefaultTaskTimeoutMs)
        {
            string modId = owner != null ? owner.ModId : string.Empty;
            string resolvedId = string.IsNullOrEmpty(taskId)
                ? (string.IsNullOrEmpty(modId) ? "task-" : modId + "-") + Interlocked.Increment(ref _taskSeq)
                : taskId;

            if (!Enabled)
            {
                return new BootTaskHandle(resolvedId, title, modId, tracked: false);
            }

            bool tracked = false;
            lock (_lock)
            {
                long now = NowMs();
                EnsureStartedLocked(now);

                // 已经进入游戏并完成启动屏障后才晚到的任务不再重新锁屏, 避免对局中途弹遮罩
                if (_phase != BootPhase.Completed)
                {
                    TaskEntryState existing;
                    if (!_tasks.TryGetValue(resolvedId, out existing))
                    {
                        existing = new TaskEntryState
                        {
                            TaskId = resolvedId,
                            Title = string.IsNullOrEmpty(title) ? resolvedId : title,
                            ModId = modId,
                            State = BootTaskState.Running,
                            Progress = 0f,
                            CreatedAtMs = now,
                            TimeoutMs = timeoutMs > 0 ? timeoutMs : DefaultTaskTimeoutMs
                        };
                        _tasks[resolvedId] = existing;
                        _taskList.Add(existing);
                    }
                    else if (!string.IsNullOrEmpty(title))
                    {
                        existing.Title = title;
                    }
                    tracked = true;

                    SyncTaskToTimelineLocked(existing, now);
                }
            }

            if (tracked && owner != null)
            {
                owner.RegisterCleanup(() => CompleteTask(resolvedId));
            }

            return new BootTaskHandle(resolvedId, title, modId, tracked);
        }

        internal static void UpdateTaskProgress(string taskId, float progress01, string detail)
        {
            if (string.IsNullOrEmpty(taskId)) return;

            lock (_lock)
            {
                TaskEntryState task;
                if (!_tasks.TryGetValue(taskId, out task)) return;
                if (task.State != BootTaskState.Pending && task.State != BootTaskState.Running) return;

                task.State = BootTaskState.Running;
                task.Progress = Clamp01(progress01);
                if (detail != null) task.Detail = detail;
                _activeTaskTitle = task.Title;
                _activeTaskDetail = task.Detail;

                SyncTaskToTimelineLocked(task, NowMs());
            }
        }

        internal static void CompleteTask(string taskId)
        {
            if (string.IsNullOrEmpty(taskId)) return;

            List<string> logWarnings = null;
            lock (_lock)
            {
                TaskEntryState task;
                if (!_tasks.TryGetValue(taskId, out task)) return;
                if (task.State != BootTaskState.Pending && task.State != BootTaskState.Running) return;

                long now = NowMs();
                task.State = BootTaskState.Completed;
                task.Progress = 1f;
                task.FinishedAtMs = now;
                SyncTaskToTimelineLocked(task, now);
                EvaluatePhaseLocked(now, ref logWarnings);
            }

            FlushLogWarnings(logWarnings);
        }

        internal static void FailTask(string taskId, string reason)
        {
            if (string.IsNullOrEmpty(taskId)) return;

            List<string> logWarnings = null;
            lock (_lock)
            {
                TaskEntryState task;
                if (!_tasks.TryGetValue(taskId, out task)) return;
                if (task.State != BootTaskState.Pending && task.State != BootTaskState.Running) return;

                long now = NowMs();
                task.State = BootTaskState.Failed;
                task.Progress = 1f;
                task.FinishedAtMs = now;
                string msg = string.IsNullOrEmpty(reason)
                    ? task.Title + " 预热失败"
                    : task.Title + " 预热失败: " + reason;
                AddWarningLocked(msg);
                if (logWarnings == null) logWarnings = new List<string>();
                logWarnings.Add(msg);
                SyncTaskToTimelineLocked(task, now);
                EvaluatePhaseLocked(now, ref logWarnings);
            }

            FlushLogWarnings(logWarnings);
        }

        internal static float GetTaskProgress(string taskId)
        {
            lock (_lock)
            {
                TaskEntryState task;
                return _tasks.TryGetValue(taskId, out task) ? task.Progress : 1f;
            }
        }

        internal static BootTaskState GetTaskState(string taskId)
        {
            lock (_lock)
            {
                TaskEntryState task;
                return _tasks.TryGetValue(taskId, out task) ? task.State : BootTaskState.Completed;
            }
        }

        // ---------- 推进与快照 ----------

        /// <summary>推进超时判定并返回最新只读进度快照。</summary>
        public static BootProgressSnapshot TickAndGetSnapshot()
        {
            List<string> logWarnings = null;
            BootProgressSnapshot snapshot;
            lock (_lock)
            {
                long now = NowMs();
                if (_phase != BootPhase.None && _phase != BootPhase.Completed)
                {
                    EvaluatePhaseLocked(now, ref logWarnings);
                }
                snapshot = BuildSnapshotLocked(now);
            }

            FlushLogWarnings(logWarnings);
            return snapshot;
        }

        /// <summary>读取当前只读进度快照(不修改状态)。</summary>
        public static BootProgressSnapshot GetSnapshot()
        {
            lock (_lock)
            {
                return BuildSnapshotLocked(NowMs());
            }
        }

        /// <summary>异步等待全部模组与资源任务就绪(或超时放行)。</summary>
        public static async UniTask WaitForReadyAsync(CancellationToken cancellationToken = default)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var snap = TickAndGetSnapshot();
                if (snap.Phase == BootPhase.None || snap.Phase == BootPhase.Completed)
                    return;

                await UniTask.Delay(50, DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, cancellationToken);
            }
        }

        // ---------- 测试辅助 ----------

        internal static void ResetForTesting(Func<long> customClockMs = null)
        {
            lock (_lock)
            {
                _mods.Clear();
                _modList.Clear();
                _tasks.Clear();
                _taskList.Clear();
                _timelineMap.Clear();
                _timelineList.Clear();
                _warnings.Clear();
                _phase = BootPhase.None;
                _gateReleased = false;
                _gameTransitionStarted = false;
                _baseTimelineSeeded = false;
                _startedAtMs = 0;
                _gateReleasedAtMs = 0;
                _completedAtMs = 0;
                _activeModName = null;
                _activeTaskTitle = null;
                _activeTaskDetail = null;
                _playerNick = null;
                _barrierTimeoutMs = DefaultBarrierTimeoutMs;
                _enabled = 1;
                _overlayEnabled = 1;
                _waitForClickEnabled = 1;
                _configResolved = 1;
                _overlayHookRequested = 0;
                _taskSeq = 0;
                _timelineSeq = 0;
                _clockMs = customClockMs ?? DefaultClockMs;
                _disableExternalProbeForTesting = customClockMs != null;
            }
        }

        // ---------- 内部状态机 ----------

        private static void EnsureStartedLocked(long nowMs)
        {
            if (_phase == BootPhase.None)
            {
                _phase = BootPhase.WaitingForGame;
                _startedAtMs = nowMs;
            }

            if (!_baseTimelineSeeded)
            {
                _baseTimelineSeeded = true;
                SeedUpdateTimelineLocked(nowMs);
                UpsertTimelineLocked(
                    GameTimelineId,
                    "准备游戏运行环境",
                    "等待游戏进入可玩场景...",
                    BootTimelineStatus.Pending,
                    nowMs,
                    0);
            }
        }

        private static void SeedUpdateTimelineLocked(long nowMs)
        {
            if (_disableExternalProbeForTesting)
            {
                UpsertTimelineLocked(
                    UpdateTimelineId,
                    "检查加载器更新",
                    "已是最新版本 v" + SdkVersion.Current,
                    BootTimelineStatus.Succeeded,
                    nowMs,
                    0);
                return;
            }

            try
            {
                UpdateCheckState state;
                if (UpdateCheck.TryGetState(out state) && state != null && !state.IsError)
                {
                    if (state.HasUpdate)
                    {
                        string cur = string.IsNullOrEmpty(state.CurrentVersion) ? SdkVersion.Current : state.CurrentVersion;
                        UpsertTimelineLocked(
                            UpdateTimelineId,
                            "发现加载器新版本 v" + state.LatestVersion,
                            "当前 v" + cur + "（稍后可在大厅按 F8 查看）",
                            BootTimelineStatus.Warning,
                            nowMs,
                            0);
                    }
                    else
                    {
                        string cur = string.IsNullOrEmpty(state.CurrentVersion) ? SdkVersion.Current : state.CurrentVersion;
                        UpsertTimelineLocked(
                            UpdateTimelineId,
                            "检查加载器更新",
                            "已是最新版本 v" + cur,
                            BootTimelineStatus.Succeeded,
                            nowMs,
                            0);
                    }
                    return;
                }
            }
            catch { }

            UpsertTimelineLocked(
                UpdateTimelineId,
                "检查加载器环境",
                "CesiumLoader v" + SdkVersion.Current,
                BootTimelineStatus.Succeeded,
                nowMs,
                0);
        }

        private static void UpsertModTimelineLocked(ModEntryState mod, long nowMs)
        {
            string id = "mod:" + mod.ModId;
            bool hasPendingTask = false;
            bool hasWarningTask = false;
            string taskDetail = null;
            long latestTaskEnd = mod.FinishedAtMs;

            for (int i = 0; i < _taskList.Count; i++)
            {
                var t = _taskList[i];
                if (!string.Equals(t.ModId, mod.ModId, StringComparison.OrdinalIgnoreCase)) continue;

                if (t.State == BootTaskState.Pending || t.State == BootTaskState.Running)
                {
                    hasPendingTask = true;
                    taskDetail = !string.IsNullOrEmpty(t.Detail) ? t.Detail : (t.Title + "...");
                }
                else
                {
                    if (t.State == BootTaskState.Failed || t.State == BootTaskState.TimedOut)
                        hasWarningTask = true;
                    if (t.FinishedAtMs > latestTaskEnd) latestTaskEnd = t.FinishedAtMs;
                }
            }

            BootTimelineStatus status;
            string subText;
            long durationMs = 0;

            if (!mod.InitDone || hasPendingTask)
            {
                status = BootTimelineStatus.Active;
                subText = !string.IsNullOrEmpty(taskDetail)
                    ? taskDetail
                    : (mod.InitDone ? "正在预热资源..." : "正在初始化...");
            }
            else if (mod.Failed || hasWarningTask)
            {
                status = BootTimelineStatus.Warning;
                long end = latestTaskEnd > 0 ? latestTaskEnd : nowMs;
                durationMs = mod.StartedAtMs > 0 ? Math.Max(0L, end - mod.StartedAtMs) : 0L;
                subText = !string.IsNullOrEmpty(mod.FailureReason) ? mod.FailureReason : "初始化异常，已跳过";
            }
            else
            {
                status = BootTimelineStatus.Succeeded;
                long end = latestTaskEnd > 0 ? latestTaskEnd : nowMs;
                durationMs = mod.StartedAtMs > 0 ? Math.Max(0L, end - mod.StartedAtMs) : 0L;
                subText = "模组已就绪";
            }

            UpsertTimelineLocked(id, mod.DisplayName, subText, status, mod.StartedAtMs > 0 ? mod.StartedAtMs : nowMs, durationMs);
        }

        private static void SyncTaskToTimelineLocked(TaskEntryState task, long nowMs)
        {
            if (!string.IsNullOrEmpty(task.ModId))
            {
                ModEntryState mod;
                if (_mods.TryGetValue(task.ModId, out mod))
                {
                    UpsertModTimelineLocked(mod, nowMs);
                    return;
                }
            }

            string id = "task:" + task.TaskId;
            BootTimelineStatus status;
            string subText;
            long durationMs = 0;

            if (task.State == BootTaskState.Pending || task.State == BootTaskState.Running)
            {
                status = BootTimelineStatus.Active;
                int pct = (int)Math.Round(Clamp01(task.Progress) * 100f);
                subText = !string.IsNullOrEmpty(task.Detail) ? task.Detail : ("预热中 " + pct + "%");
            }
            else if (task.State == BootTaskState.Failed || task.State == BootTaskState.TimedOut)
            {
                status = BootTimelineStatus.Warning;
                durationMs = Math.Max(0L, nowMs - task.CreatedAtMs);
                subText = task.State == BootTaskState.TimedOut ? "等待超时，已放行" : "预热异常，已跳过";
            }
            else
            {
                status = BootTimelineStatus.Succeeded;
                long end = task.FinishedAtMs > 0 ? task.FinishedAtMs : nowMs;
                durationMs = Math.Max(0L, end - task.CreatedAtMs);
                subText = !string.IsNullOrEmpty(task.Detail) ? task.Detail : "资源已备好";
            }

            UpsertTimelineLocked(id, task.Title, subText, status, task.CreatedAtMs, durationMs);
        }

        private static void UpsertTimelineLocked(string id, string title, string subText,
            BootTimelineStatus status, long startedAtMs, long durationMs)
        {
            TimelineNode node;
            if (!_timelineMap.TryGetValue(id, out node))
            {
                node = new TimelineNode
                {
                    Id = id,
                    Title = title ?? id,
                    SubText = subText ?? string.Empty,
                    Status = status,
                    StartedAtMs = startedAtMs,
                    DurationMs = durationMs,
                    Sequence = ++_timelineSeq
                };
                _timelineMap[id] = node;
                _timelineList.Add(node);
            }
            else
            {
                if (!string.IsNullOrEmpty(title)) node.Title = title;
                if (subText != null) node.SubText = subText;
                node.Status = status;
                if (durationMs > 0 || status == BootTimelineStatus.Succeeded || status == BootTimelineStatus.Warning)
                    node.DurationMs = durationMs;
            }
        }

        private static void EvaluatePhaseLocked(long nowMs, ref List<string> logWarnings)
        {
            if (_phase == BootPhase.None || _phase == BootPhase.Completed) return;

            // 1. 检查异步任务是否单项超时
            for (int i = 0; i < _taskList.Count; i++)
            {
                var t = _taskList[i];
                if (t.State != BootTaskState.Pending && t.State != BootTaskState.Running) continue;
                if (nowMs - t.CreatedAtMs >= t.TimeoutMs)
                {
                    t.State = BootTaskState.TimedOut;
                    t.Progress = 1f;
                    t.FinishedAtMs = nowMs;
                    string msg = t.Title + " 等待超时(" + t.TimeoutMs + "ms), 已跳过";
                    AddWarningLocked(msg);
                    if (logWarnings == null) logWarnings = new List<string>();
                    logWarnings.Add(msg);
                    SyncTaskToTimelineLocked(t, nowMs);
                }
            }

            // 2. 启动门放行后的总屏障超时兜底, 绝不永久卡死在加载页
            if (_gateReleased && nowMs - _gateReleasedAtMs >= _barrierTimeoutMs)
            {
                for (int i = 0; i < _modList.Count; i++)
                {
                    var m = _modList[i];
                    if (!m.InitDone)
                    {
                        m.InitDone = true;
                        m.Initializing = false;
                        m.Failed = true;
                        m.FinishedAtMs = nowMs;
                        m.FailureReason = "初始化超时，已放行";
                        string msg = m.DisplayName + " 初始化超时, 已放行进入游戏";
                        AddWarningLocked(msg);
                        if (logWarnings == null) logWarnings = new List<string>();
                        logWarnings.Add(msg);
                        UpsertModTimelineLocked(m, nowMs);
                    }
                }
                for (int i = 0; i < _taskList.Count; i++)
                {
                    var t = _taskList[i];
                    if (t.State == BootTaskState.Pending || t.State == BootTaskState.Running)
                    {
                        t.State = BootTaskState.TimedOut;
                        t.Progress = 1f;
                        t.FinishedAtMs = nowMs;
                        string msg = t.Title + " 总超时放行";
                        AddWarningLocked(msg);
                        if (logWarnings == null) logWarnings = new List<string>();
                        logWarnings.Add(msg);
                        SyncTaskToTimelineLocked(t, nowMs);
                    }
                }

                MarkCompletedLocked(nowMs);
                return;
            }

            // 3. 统计模组初始化是否全员结束
            bool allModsDone = _modList.Count > 0;
            for (int i = 0; i < _modList.Count; i++)
            {
                if (!_modList[i].InitDone) { allModsDone = false; break; }
            }

            // 若启动门尚未放行且仍有模组在等启动门, 继续保持当前阶段
            if (!_gateReleased && !allModsDone) return;

            if (!allModsDone)
            {
                _phase = BootPhase.InitializingMods;
                return;
            }

            // 4. 统计异步预热任务是否全员结束
            bool anyTaskPending = false;
            for (int i = 0; i < _taskList.Count; i++)
            {
                var s = _taskList[i].State;
                if (s == BootTaskState.Pending || s == BootTaskState.Running)
                {
                    anyTaskPending = true;
                    break;
                }
            }

            if (anyTaskPending)
            {
                _phase = BootPhase.PreparingAssets;
                return;
            }

            MarkCompletedLocked(nowMs);
        }

        private static void MarkCompletedLocked(long nowMs)
        {
            _phase = BootPhase.Completed;
            _completedAtMs = nowMs;

            string who = string.IsNullOrEmpty(_playerNick) ? "玩家" : _playerNick;
            int total = _modList.Count;
            int failed = 0;
            for (int i = 0; i < total; i++) if (_modList[i].Failed) failed++;

            string sub = failed > 0
                ? total + " 个模组已载入（" + failed + " 项异常，详见日志）"
                : total + " 个模组已准备就绪";

            UpsertTimelineLocked(
                WelcomeTimelineId,
                "欢迎回来，" + who,
                sub,
                BootTimelineStatus.Highlight,
                nowMs,
                0);
        }

        private static BootProgressSnapshot BuildSnapshotLocked(long nowMs)
        {
            int totalMods = _modList.Count;
            int doneMods = 0;
            int failedMods = 0;
            for (int i = 0; i < totalMods; i++)
            {
                if (_modList[i].InitDone) doneMods++;
                if (_modList[i].Failed) failedMods++;
            }

            int totalTasks = _taskList.Count;
            int doneTasks = 0;
            int timedOut = 0;
            float taskProgressSum = 0f;
            string currentPendingTask = null;
            string currentPendingDetail = null;

            for (int i = 0; i < totalTasks; i++)
            {
                var t = _taskList[i];
                if (t.State == BootTaskState.TimedOut) timedOut++;
                if (t.State == BootTaskState.Completed || t.State == BootTaskState.Failed || t.State == BootTaskState.TimedOut)
                {
                    doneTasks++;
                    taskProgressSum += 1f;
                }
                else
                {
                    taskProgressSum += t.Progress;
                    if (currentPendingTask == null)
                    {
                        currentPendingTask = t.Title;
                        currentPendingDetail = t.Detail;
                    }
                }
            }

            float progress = ComputeProgressLocked(totalMods, doneMods, totalTasks, taskProgressSum);
            string label = BuildLabelLocked(doneMods, totalMods, doneTasks, totalTasks, currentPendingTask);
            string detail = BuildDetailLocked(doneMods, totalMods, doneTasks, totalTasks, currentPendingDetail);

            long endMs = _phase == BootPhase.Completed && _completedAtMs > 0 ? _completedAtMs : nowMs;
            long elapsed = _startedAtMs > 0 && endMs >= _startedAtMs ? endMs - _startedAtMs : 0L;

            bool isActive = _phase != BootPhase.None && _phase != BootPhase.Completed;
            // 仅在游戏已切入/准备切入可玩场景时才允许覆盖画面, 绝不因登录页超时而挡住登录界面
            bool showOverlay = OverlayEnabled && isActive && _gameTransitionStarted;

            var timeline = new BootTimelineEntry[_timelineList.Count];
            for (int i = 0; i < _timelineList.Count; i++)
            {
                var src = _timelineList[i];
                timeline[i] = new BootTimelineEntry
                {
                    Id = src.Id,
                    Title = src.Title,
                    SubText = src.SubText,
                    Status = src.Status,
                    DurationMs = src.DurationMs,
                    Sequence = src.Sequence
                };
            }

            return new BootProgressSnapshot
            {
                Phase = _phase,
                IsActive = isActive,
                ShouldShowOverlay = showOverlay,
                WaitForClick = WaitForClickEnabled,
                GameTransitionStarted = _gameTransitionStarted,
                Progress = progress,
                CurrentLabel = label,
                DetailText = detail,
                TotalMods = totalMods,
                CompletedMods = doneMods,
                FailedMods = failedMods,
                TotalTasks = totalTasks,
                CompletedTasks = doneTasks,
                TimedOutCount = timedOut,
                ElapsedMs = elapsed,
                PlayerNick = _playerNick,
                Warnings = _warnings.ToArray(),
                Timeline = timeline
            };
        }

        private static float ComputeProgressLocked(int totalMods, int doneMods, int totalTasks, float taskProgressSum)
        {
            switch (_phase)
            {
                case BootPhase.None:
                    return 0f;
                case BootPhase.WaitingForGame:
                    return _gameTransitionStarted ? 0.12f : 0.05f;
                case BootPhase.Settling:
                    return 0.20f;
                case BootPhase.InitializingMods:
                {
                    float modRatio = totalMods > 0 ? (float)doneMods / totalMods : 1f;
                    float span = totalTasks > 0 ? 0.40f : 0.75f;
                    return Clamp01(0.20f + span * modRatio);
                }
                case BootPhase.PreparingAssets:
                {
                    float taskRatio = totalTasks > 0 ? taskProgressSum / totalTasks : 1f;
                    return Clamp01(0.60f + 0.38f * taskRatio);
                }
                case BootPhase.Completed:
                    return 1f;
                default:
                    return 0f;
            }
        }

        private static string BuildLabelLocked(int doneMods, int totalMods, int doneTasks, int totalTasks, string pendingTask)
        {
            switch (_phase)
            {
                case BootPhase.WaitingForGame:
                    return _gameTransitionStarted ? "正在进入游戏大厅..." : "正在等待游戏就绪...";
                case BootPhase.Settling:
                    return "场景已加载，准备初始化模组...";
                case BootPhase.InitializingMods:
                    if (!string.IsNullOrEmpty(_activeModName))
                        return "正在初始化模组：" + _activeModName;
                    return totalMods > 0
                        ? "正在初始化模组 (" + doneMods + "/" + totalMods + ")"
                        : "正在初始化模组...";
                case BootPhase.PreparingAssets:
                    if (!string.IsNullOrEmpty(pendingTask))
                        return "正在预热资源：" + pendingTask;
                    if (!string.IsNullOrEmpty(_activeTaskTitle))
                        return "正在预热资源：" + _activeTaskTitle;
                    return "正在预热模组资源 (" + doneTasks + "/" + totalTasks + ")";
                case BootPhase.Completed:
                    return "全部模组已就绪";
                default:
                    return "";
            }
        }

        private static string BuildDetailLocked(int doneMods, int totalMods, int doneTasks, int totalTasks, string pendingDetail)
        {
            if (_phase == BootPhase.PreparingAssets)
            {
                string baseInfo = "资源任务 " + doneTasks + "/" + totalTasks + " · 模组 " + doneMods + "/" + totalMods;
                string detail = !string.IsNullOrEmpty(pendingDetail) ? pendingDetail : _activeTaskDetail;
                return string.IsNullOrEmpty(detail) ? baseInfo : detail + "  (" + baseInfo + ")";
            }

            if (totalMods > 0)
            {
                return totalTasks > 0
                    ? "模组 " + doneMods + "/" + totalMods + " · 预热任务 " + doneTasks + "/" + totalTasks
                    : "模组进度 " + doneMods + "/" + totalMods;
            }
            return "正在准备 CesiumLoader 运行环境";
        }

        private static void AddWarningLocked(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (_warnings.Count < 16) _warnings.Add(message);
        }

        private static void FlushLogWarnings(List<string> warnings)
        {
            if (warnings == null) return;
            for (int i = 0; i < warnings.Count; i++)
            {
                try { SdkLog.Warn("BOOT", warnings[i]); } catch { }
            }
        }

        private static void TryInstallOverlaySafely()
        {
            try { BootLoadingOverlay.EnsureInstalled(); }
            catch { }
        }

        private static long NowMs()
        {
            try { return _clockMs(); }
            catch { return DefaultClockMs(); }
        }

        private static long DefaultClockMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        private static void EnsureConfigResolved()
        {
            if (_configResolved != 0) return;

            bool overlay = true;
            bool waitClick = true;

            try
            {
                string doorstopPath = CesiumLoader.SDK.IO.Path.GetLoaderPath("doorstop_config.json");
                if (!string.IsNullOrEmpty(doorstopPath) && File.Exists(doorstopPath))
                {
                    string stripped = StripLineComments(File.ReadAllText(doorstopPath));
                    var dict = CesiumJson.Deserialize<Dictionary<string, object>>(stripped);
                    if (dict != null)
                    {
                        overlay = ReadBoolFromDict(dict, "bootOverlayEnabled", overlay);
                        waitClick = ReadBoolFromDict(dict, "bootOverlayWaitForClick", waitClick);
                    }
                }
            }
            catch { }

            overlay = ResolveEnvBool(OverlayEnabledEnvName, overlay);
            waitClick = ResolveEnvBool(WaitForClickEnvName, waitClick);

            _overlayEnabled = overlay ? 1 : 0;
            _waitForClickEnabled = waitClick ? 1 : 0;
            _configResolved = 1;
        }

        private static bool ReadBoolFromDict(Dictionary<string, object> dict, string key, bool fallback)
        {
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null) return fallback;
            if (raw is bool b) return b;
            string s = raw as string;
            if (!string.IsNullOrEmpty(s))
            {
                bool parsed;
                if (TryParseBoolText(s, out parsed)) return parsed;
            }
            return fallback;
        }

        private static bool ResolveEnvBool(string envName, bool fallback)
        {
            try
            {
                string raw = Environment.GetEnvironmentVariable(envName);
                bool parsed;
                return TryParseBoolText(raw, out parsed) ? parsed : fallback;
            }
            catch { return fallback; }
        }

        private static bool TryParseBoolText(string raw, out bool value)
        {
            value = false;
            if (string.IsNullOrEmpty(raw)) return false;
            switch (raw.Trim().ToLowerInvariant())
            {
                case "0":
                case "false":
                case "off":
                case "no":
                case "disable":
                case "disabled":
                    value = false;
                    return true;
                case "1":
                case "true":
                case "on":
                case "yes":
                case "enable":
                case "enabled":
                    value = true;
                    return true;
                default:
                    return false;
            }
        }

        private static string StripLineComments(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var sb = new StringBuilder(text.Length);
            bool inString = false;
            bool escaped = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    sb.Append(c);
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"')
                {
                    inString = true;
                    sb.Append(c);
                    continue;
                }
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n' && text[i] != '\r') i++;
                    if (i < text.Length) sb.Append(text[i]);
                    continue;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
