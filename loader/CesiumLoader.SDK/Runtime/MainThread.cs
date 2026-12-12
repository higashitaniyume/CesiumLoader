using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Scheduling;

namespace CesiumLoader.SDK.Runtime
{
    /// <summary>
    /// 主线程调度器(SDK 基础设施)。
    ///
    /// 为什么需要它: mod 入口由原生加载器的 <b>boot 线程</b>通过 il2cpp_runtime_invoke
    /// 调用, 不是 Unity 主线程; 而 UnityEngine.Object / Camera / Transform 等 API
    /// 只能在主线程访问。所有跨线程访问 Unity 的调用都应经由此处。
    ///
    /// 实现: 用 UniTask 的 PlayerLoop 注册每帧回调(UniTask.Post)作为泵, 在 Update /
    /// PostLateUpdate 时机排空队列。UniTask 的 PlayerLoop 在本游戏已确认可用
    /// (SDK 既有 ModBase.Run 就是靠 UniTask.Delay 从 boot 线程切回主线程的)。
    ///
    /// 分层: 纯队列逻辑在 <see cref="MainThreadDispatcher"/>, 可离线测试;
    /// 本类只负责"谁来 Drain"。
    /// </summary>
    public static class MainThread
    {
        private static readonly MainThreadDispatcher _dispatcher = new MainThreadDispatcher(() => IsMainThread);

        private static readonly Action _frameCallback = OnFrame;
        private static readonly Action _lateFrameCallback = OnLateFrame;

        private static int _mainThreadId;
        private static int _lastDrainThreadId;
        private static int _frameCount;
        private static int _running;
        private static int _started;
        private static int _warnedNoTick;
        private static int _warnedNotMainThread;
        private static Timer _watchdog;

        /// <summary>默认等待超时(毫秒)。1500ms 可避开 Windows 5s Not Responding 判定边缘。</summary>
        public static int SendTimeoutMs = 1500;

        // ---------- 状态 ----------

        /// <summary>主线程泵是否在运行。</summary>
        public static bool IsPumpRunning { get { return _running != 0; } }

        /// <summary>是否已经确认主线程 id。</summary>
        public static bool HasMainThread { get { return _mainThreadId != 0; } }

        /// <summary>主线程托管 id(未确认时为 0)。</summary>
        public static int MainThreadId { get { return _mainThreadId; } }

        internal static void SetMainThreadIdForTesting(int id)
        {
            _mainThreadId = id;
        }

        /// <summary>显式确认当前线程为主线程（仅在当前确为 Unity 主线程或已由 UniTask 判定时生效）。</summary>
        public static void ConfirmMainThread()
        {
            try
            {
                if (Cysharp.Threading.Tasks.PlayerLoopHelper.IsMainThread)
                {
                    int id = Thread.CurrentThread.ManagedThreadId;
                    int old = _mainThreadId;
                    if (old != id)
                    {
                        _mainThreadId = id;
                        SdkLog.Info("MAINTHREAD", "主线程 id 已确认 (PlayerLoopHelper): " + id);
                    }
                }
            }
            catch { }
        }

        /// <summary>当前线程是否 Unity 主线程。结合登记 ID、UniTask PlayerLoop 与帧泵状态做自愈判定。</summary>
        public static bool IsMainThread
        {
            get
            {
                int id = _mainThreadId;
                int currentId = Thread.CurrentThread.ManagedThreadId;
                if (id != 0 && currentId == id) return true;

                // 检查 UniTask 的 PlayerLoopHelper 是否已确定主线程
                try
                {
                    int uniTaskId = Cysharp.Threading.Tasks.PlayerLoopHelper.MainThreadId;
                    if (uniTaskId > 0 && currentId == uniTaskId)
                    {
                        if (id != uniTaskId)
                        {
                            if (id != 0)
                                SdkLog.Warn("MAINTHREAD", $"主线程 ID 自愈更正: 原记录={id}, PlayerLoopHelper={uniTaskId}");
                            else
                                SdkLog.Info("MAINTHREAD", "主线程 id 已确认 (PlayerLoopHelper): " + uniTaskId);
                            _mainThreadId = uniTaskId;
                        }
                        return true;
                    }
                }
                catch { }

                // 若当前线程是正在执行帧泵 Drain 的线程，则必定是真主线程
                int drainId = _lastDrainThreadId;
                if (drainId != 0 && currentId == drainId)
                {
                    if (id != drainId)
                    {
                        SdkLog.Warn("MAINTHREAD", $"主线程 ID 自愈更正 (Drain 线程): 原记录={id}, 当前={drainId}");
                        _mainThreadId = drainId;
                    }
                    return true;
                }

                return false;
            }
        }

        /// <summary>已泵出的帧数(Update 时机)。</summary>
        public static int FrameCount { get { return _frameCount; } }

        /// <summary>排队未执行的回调数。</summary>
        public static int PendingCount { get { return _dispatcher.PendingCount; } }

        /// <summary>累计入队数。</summary>
        public static long PostedCount { get { return _dispatcher.PostedCount; } }

        /// <summary>累计执行数。</summary>
        public static long ExecutedCount { get { return _dispatcher.ExecutedCount; } }

        /// <summary>累计失败数。</summary>
        public static long FailedCount { get { return _dispatcher.FailedCount; } }

        // ---------- 生命周期 ----------

        /// <summary>启动主线程泵(幂等)。SDK 首次需要主线程时会自动调用。</summary>
        public static void Initialize()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0) return;

            _dispatcher.OnError = e => SdkLog.Error("MAINTHREAD", "主线程回调异常: " + e);

            // 先启动泵 —— 这是功能主干, 必须不能被后面的可选步骤拖累。
            // _started 是一次性标志, 一旦这里抛出去就再也不会重试, 整个进程的主线程
            // 调度都会永久失效(2026-09-20 游戏内实测过这个后果)。
            try
            {
                _running = 1;
                ScheduleFrame();
                SdkLog.Info("MAINTHREAD", "主线程泵已启动 (UniTask PlayerLoop)");
            }
            catch (Exception e)
            {
                _running = 0;
                SdkLog.Warn("MAINTHREAD", "主线程泵启动失败, 将退化为按需 Post: " + e.Message);
            }

            // 可选: 在第一帧之前就拿到主线程 id, 让 IsMainThread 提前可用。
            // 放在泵之后: 即使它失败(或抛出的异常穿透了内部 catch), 泵也已经起来了。
            TryCaptureMainThreadIdFromUniTask();

            StartWatchdog();
        }

        /// <summary>停止主线程泵并释放看门狗定时器(队列保留)。用于退出/测试。</summary>
        public static void Shutdown()
        {
            _running = 0;
            DisposeWatchdog();
        }

        private static void DisposeWatchdog()
        {
            var timer = Interlocked.Exchange(ref _watchdog, null);
            if (timer != null)
            {
                try { timer.Dispose(); } catch { }
            }
        }

        /// <summary>确保泵已启动。</summary>
        private static void EnsureStarted()
        {
            if (_started == 0) Initialize();
        }

        // ---------- 调度 API ----------

        /// <summary>投递到主线程(不等待)。可从任意线程调用。</summary>
        public static void Post(Action action)
        {
            if (action == null) return;
            EnsureStarted();
            _dispatcher.Post(action);
        }

        /// <summary>
        /// 投递并等待执行。<b>不要在主线程上等待由主线程完成的工作</b>(会超时而不是死锁)。
        /// </summary>
        public static bool Send(Action action, int timeoutMs = -1)
        {
            if (action == null) return false;
            EnsureStarted();
            return _dispatcher.PostAndWait(action, timeoutMs < 0 ? SendTimeoutMs : timeoutMs);
        }

        /// <summary>
        /// 在(或切到)主线程执行。已在主线程时内联执行, 否则投递并等待。
        /// 超时不会抛异常, 只记录错误 —— SDK 不应拖垮游戏。
        /// </summary>
        public static void Run(Action action)
        {
            if (action == null) return;
            // 必须在主线程快速路径之前启动泵: 启动期 mod 入口本就跑在主线程上,
            // 若只从 Post/Send 懒启动, 内联分支会直接返回, 泵永远启动不起来,
            // UpdateService 的每帧回调一帧都不会执行(安卓数据版实测: 泵运行=False 帧数=0)。
            EnsureStarted();
            if (IsMainThread) { _dispatcher.PostAndWait(action, 0); return; }
            Exception inner = null;
            bool ok = Send(() =>
            {
                try { action(); }
                catch (Exception e) { inner = e; }
            });
            if (inner != null) SdkLog.Error("MAINTHREAD", "Run 异常: " + inner);
            else if (!ok) SdkLog.Error("MAINTHREAD", "Run 超时: 主线程未在 " + SendTimeoutMs + "ms 内执行回调");
        }

        /// <summary>在主线程执行并返回结果。超时/异常时返回 default(T)。</summary>
        public static T Run<T>(Func<T> func)
        {
            if (func == null) return default(T);
            EnsureStarted();
            if (IsMainThread) { try { return func(); } catch (Exception e) { SdkLog.Error("MAINTHREAD", "Run<T> 异常: " + e); return default(T); } }

            T result = default(T);
            Exception inner = null;
            bool ok = Send(() =>
            {
                try { result = func(); }
                catch (Exception e) { inner = e; }
            });
            if (inner != null) SdkLog.Error("MAINTHREAD", "Run<T> 异常: " + inner);
            else if (!ok) SdkLog.Error("MAINTHREAD", "Run<T> 超时: 主线程未在 " + SendTimeoutMs + "ms 内执行回调");
            return result;
        }

        /// <summary>在主线程执行并返回结果, 失败时返回 fallback。</summary>
        public static T Run<T>(Func<T> func, T fallback)
        {
            if (func == null) return fallback;
            EnsureStarted();
            if (IsMainThread) { try { return func(); } catch { return fallback; } }
            T result = fallback;
            bool ok = Send(() => { result = func(); });
            return ok ? result : fallback;
        }

        /// <summary>异步投递到主线程; 返回的 Task 在该回调执行后完成。</summary>
        public static Task RunAsync(Action action)
        {
            var tcs = new TaskCompletionSource<object>();
            if (action == null) { tcs.TrySetResult(null); return tcs.Task; }

            EnsureStarted();
            _dispatcher.Post(() =>
            {
                try { action(); tcs.TrySetResult(null); }
                catch (Exception e) { tcs.TrySetException(e); }
            });
            return tcs.Task;
        }

        /// <summary>
        /// 断言当前在主线程。仅记录警告(不抛异常, 不拖垮游戏), 返回是否满足。
        /// </summary>
        public static bool AssertMainThread(string context = null)
        {
            if (IsMainThread) return true;

            if (Interlocked.Exchange(ref _warnedNotMainThread, 1) == 0)
                SdkLog.Warn("MAINTHREAD", "检测到非主线程调用 Unity API" +
                    (string.IsNullOrEmpty(context) ? "" : " (" + context + ")") +
                    "; 栈: " + SafeStackTrace());
            return false;
        }

        /// <summary>排空队列(由泵调用; 也可手动触发, 例如测试)。</summary>
        public static int DrainNow()
        {
            return _dispatcher.Drain();
        }

        // ---------- 泵 ----------

        private static void ScheduleFrame()
        {
            UniTask.Post(_frameCallback, PlayerLoopTiming.Update);
            UniTask.Post(_lateFrameCallback, PlayerLoopTiming.PostLateUpdate);
        }

        private static void OnFrame()
        {
            try
            {
                int currentId = Thread.CurrentThread.ManagedThreadId;
                _lastDrainThreadId = currentId;

                int recordedId = _mainThreadId;
                if (recordedId == 0)
                {
                    if (Interlocked.CompareExchange(ref _mainThreadId, currentId, 0) == 0)
                        SdkLog.Info("MAINTHREAD", "主线程 id 已确认 (PlayerLoop): " + currentId);
                }
                else if (recordedId != currentId)
                {
                    SdkLog.Warn("MAINTHREAD", $"检测到主线程 ID 偏离: 原记录={recordedId}, 当前 PlayerLoop 线程={currentId}, 已自动更正为当前线程");
                    _mainThreadId = currentId;
                }

                if (Interlocked.Increment(ref _frameCount) == 1)
                {
                    DisposeWatchdog();
                }

                _dispatcher.Drain();
            }
            catch (Exception e)
            {
                SdkLog.Error("MAINTHREAD", "主线程帧处理异常: " + e.Message);
            }

            try { UpdateService.RaiseUpdate(); }
            catch (Exception e) { SdkLog.Error("MAINTHREAD", "Update 分发异常: " + e.Message); }

            if (_running != 0)
            {
                try { UniTask.Post(_frameCallback, PlayerLoopTiming.Update); }
                catch (Exception e) { _running = 0; SdkLog.Warn("MAINTHREAD", "主线程泵停止: " + e.Message); }
            }
        }

        private static void OnLateFrame()
        {
            try { UpdateService.RaiseLateUpdate(); }
            catch (Exception e) { SdkLog.Error("MAINTHREAD", "LateUpdate 分发异常: " + e.Message); }

            if (_running != 0)
            {
                try { UniTask.Post(_lateFrameCallback, PlayerLoopTiming.PostLateUpdate); }
                catch (Exception e) { _running = 0; SdkLog.Warn("MAINTHREAD", "主线程泵(Late)停止: " + e.Message); }
            }
        }

        // ---------- 辅助 ----------

        /// <summary>
        /// 尝试从 UniTask.PlayerLoopHelper 直接读取主线程 id, 让 IsMainThread 在第一帧之前就可用。
        /// 失败不影响功能(第一帧会自行确认)。
        /// </summary>
        private static void TryCaptureMainThreadIdFromUniTask()
        {
            try
            {
                // 直接读编译期引用的 UniTask 公开静态属性。
                //
                // 绝不要改成 Assembly.GetType(name, false): HybridCLR 的 AOT 裁剪会移除该 API,
                // 游戏内一调用就抛
                //     MissingMethodException: MethodNotFind System.Reflection.Assembly::GetType
                // 而且这类裁剪异常会穿透 try/catch, 把调用方 Initialize() 的后续步骤(pump 启动)
                // 一起带走 —— 离线的 net8.0 单测有完整 BCL, 永远发现不了这个问题。
                // (2026-09-20 游戏内实测: 4 个 mod 全部因此失效。)
                int id = Cysharp.Threading.Tasks.PlayerLoopHelper.MainThreadId;
                if (id > 0)
                {
                    Interlocked.CompareExchange(ref _mainThreadId, id, 0);
                    SdkLog.Debug("MAINTHREAD", "从 UniTask.PlayerLoopHelper 读到主线程 id: " + id);
                }
            }
            catch { }
        }

        private static void StartWatchdog()
        {
            try
            {
                _watchdog = new Timer(_ =>
                {
                    if (_frameCount == 0 &&
                        _running != 0 &&
                        Interlocked.Exchange(ref _warnedNoTick, 1) == 0)
                    {
                        SdkLog.Warn("MAINTHREAD",
                            "主线程泵 5 秒内未收到任何帧: UniTask PlayerLoop 可能未初始化; " +
                            "Unity API 调用会排队等待, 不会崩溃");
                    }
                }, null, 5000, 5000);
            }
            catch { }
        }

        private static string SafeStackTrace()
        {
            // 风险调用必须放在**单独的方法**里: 若该 API 在热更环境被裁剪, 失败发生在
            // "调用它"的那一刻(那个方法根本 JIT 不出来), 只有外层的 try/catch 接得住 ——
            // 写在同一个方法里的 try/catch 是无效的(3.7.2 的教训)。
            try { return BuildStackTrace(); }
            catch { return "(不可用)"; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string BuildStackTrace()
        {
            return new System.Diagnostics.StackTrace(1, false).ToString();
        }
    }
}
