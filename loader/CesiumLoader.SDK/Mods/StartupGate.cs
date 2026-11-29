using System;
using System.Collections.Generic;
using System.Threading;
using CesiumLoader.SDK.Logging;
using Cysharp.Threading.Tasks;

namespace CesiumLoader.SDK.Mods
{
    /// <summary>启动门判定结果。</summary>
    public enum StartupOutcome
    {
        /// <summary>还没到: 游戏未就绪, 且等待时间未达上限。</summary>
        Pending = 0,

        /// <summary>游戏已就绪: 可以立即初始化, 不必等满上限。</summary>
        GameReady = 1,

        /// <summary>等到上限仍未就绪: 按固定延迟兜底初始化。</summary>
        Timeout = 2,

        /// <summary>不需要等待: 上限 &lt;= 0(调用方显式要求不等待)。</summary>
        Disabled = 3
    }

    /// <summary>
    /// 在主线程探测可玩场景和 UI 面板。连续就绪后放行, 超时则按各 mod 的上限兜底。
    /// 启用时按真实时间计时。只有确认就绪才锁存, 后启动的 mod 可直接通过。
    /// <c>CESIUM_MOD_BOOT_GATE=0</c> 或 <see cref="Enabled"/> 为 false 时使用固定游戏时间延迟。
    /// </summary>
    public static class StartupGate
    {
        /// <summary>轮询间隔(毫秒, 不受 Unity 变速影响)。</summary>
        public const int DefaultPollIntervalMs = 100;

        /// <summary>场景和面板连续就绪所需的时间(毫秒)。</summary>
        public const int DefaultSettleMs = 200;

        /// <summary>初始化间隔(毫秒): 错开 OnInitialize, 避免同帧尖峰。</summary>
        public const int DefaultStaggerIntervalMs = 35;

        /// <summary>启动门开关对应的环境变量名。</summary>
        public const string EnabledEnvName = "CESIUM_MOD_BOOT_GATE";

        private static int _enabled = 1;
        private static int _enabledResolved;
        private static int _readyAtMs = -1;
        private static int _pollIntervalMs = DefaultPollIntervalMs;
        private static int _settleMs = DefaultSettleMs;
        private static int _staggerIntervalMs = DefaultStaggerIntervalMs;

        // 探测和错峰状态只由 PlayerLoop 上的续体访问。
        private static long _firstWaitStartedAtMs = -1;
        private static long _nextProbeAtMs = long.MinValue;
        private static long _readySinceMs = -1;
        private static long _nextInitializationAtMs;
        private static readonly HashSet<int> _loggedTimeouts = new HashSet<int>();
        private static GameBootStatus _lastProbe;

        /// <summary>
        /// 启动门是否启用(默认启用)。设为 false 恢复固定游戏时间延迟。
        /// 首次读取时会按环境变量 <c>CESIUM_MOD_BOOT_GATE</c> 解析一次。
        /// </summary>
        public static bool Enabled
        {
            get
            {
                if (_enabledResolved == 0)
                {
                    _enabled = ResolveEnabledFromEnv() ? 1 : 0;
                    _enabledResolved = 1;
                }
                return _enabled != 0;
            }
            set
            {
                _enabled = value ? 1 : 0;
                _enabledResolved = 1;
            }
        }

        /// <summary>轮询间隔(毫秒)。过小会增加读取游戏单例的次数。</summary>
        public static int PollIntervalMs
        {
            get { int v = _pollIntervalMs; return v > 0 ? v : DefaultPollIntervalMs; }
            set { _pollIntervalMs = value; }
        }

        /// <summary>需要连续探测为就绪的时长(毫秒)。0 = 首次就绪即放行。</summary>
        public static int SettleMs
        {
            get { int v = _settleMs; return v >= 0 ? v : 0; }
            set { _settleMs = value; }
        }

        /// <summary>错峰初始化间隔(毫秒)。0 = 不错峰。</summary>
        public static int StaggerIntervalMs
        {
            get { int v = _staggerIntervalMs; return v >= 0 ? v : 0; }
            set { _staggerIntervalMs = value; }
        }

        /// <summary>本次进程内是否已确认游戏就绪。</summary>
        public static bool IsGameReady { get { return ReadyAtMs >= 0; } }

        /// <summary>从启动门首次等待到确认就绪的毫秒数。未确认为 -1。</summary>
        public static int ReadyAtMs
        {
            // 使用原版启动门已调用的 Int32 CompareExchange。游戏的 AOT 缺少 Volatile.Read。
            get { return Interlocked.CompareExchange(ref _readyAtMs, -1, -1); }
        }

        /// <summary>根据就绪状态和等待上限决定是否放行。</summary>
        public static StartupOutcome Decide(bool gameReady, int elapsedMs, int capMs)
        {
            if (capMs <= 0) return StartupOutcome.Disabled;
            if (gameReady) return StartupOutcome.GameReady;
            if (elapsedMs >= capMs) return StartupOutcome.Timeout;
            return StartupOutcome.Pending;
        }

        /// <summary>
        /// 等待游戏就绪或达到本 mod 的等待上限, 再按需错峰初始化。
        /// 返回达到就绪或上限时已等待的毫秒数。
        /// </summary>
        /// <param name="capMs">启用时为真实时间上限(毫秒)。&lt;= 0 表示不等待。</param>
        /// <param name="label">日志标签。</param>
        public static async UniTask<int> WaitAndSettleAsync(int capMs, string label)
        {
            if (capMs <= 0) return 0;

            if (!Enabled)
            {
                await DelaySafe(capMs, false);
                BootCoordinator.NotifyModsInitializing();
                SdkLog.Debug(label, "启动门已关闭, 固定等待 " + capMs + "ms");
                return capMs;
            }

            return await WaitForReadinessAsync(capMs, ReadRealtimeMs, ReadRuntimeStatus, DelayRealtime);
        }

        private static GameBootStatus ReadRuntimeStatus()
        {
            if (GameBootProbe.IsTransitioningToPlayableScene())
                BootCoordinator.NotifyGameTransitioning();
            return GameBootProbe.ReadStatus();
        }

        internal static async UniTask<int> WaitForReadinessAsync(
            int capMs, Func<long> clock, Func<GameBootStatus> readStatus, Func<int, UniTask<bool>> delay)
        {
            if (IsGameReady)
            {
                BootCoordinator.NotifyModsInitializing();
                return 0;
            }

            long start = clock();
            int elapsed = 0;
            while (await delay(Math.Min(PollIntervalMs, capMs - elapsed)))
            {
                // Delay 的续体回到 Unity 主线程。所有等待者共享一次就绪采样, 各自计时。
                if (_firstWaitStartedAtMs < 0 || start < _firstWaitStartedAtMs)
                    _firstWaitStartedAtMs = start;
                long now = clock();
                elapsed = ElapsedMs(now, start);
                bool ready = CheckReadiness(now, readStatus);
                StartupOutcome outcome = Decide(ready, elapsed, capMs);
                if (outcome == StartupOutcome.Pending) continue;

                if (outcome == StartupOutcome.Timeout)
                {
                    if (_loggedTimeouts.Add(capMs))
                    {
                        string status = _lastProbe == GameBootStatus.Ready ? "Ready（稳定期未满）" : _lastProbe.ToString();
                        SdkLog.Warn("STARTUP", $"就绪探测超时: 已等 {elapsed}ms(真实时间, 上限 {capMs}ms), "
                            + $"最后一次探测={status}, 当前 mod 按超时兜底初始化");
                    }

                    // 仍在登录页时仅单个短超时 mod 提前初始化, 不应强行盖住登录界面
                    if (_lastProbe == GameBootStatus.Ready || _lastProbe == GameBootStatus.NoPanel)
                    {
                        BootCoordinator.NotifyModsInitializing();
                    }
                }

                int staggerMs = ReserveInitializationSlot(now);
                if (staggerMs > 0) await delay(staggerMs);
                return elapsed;
            }

            return elapsed;
        }

        private static bool CheckReadiness(long now, Func<GameBootStatus> readStatus)
        {
            if (IsGameReady)
            {
                BootCoordinator.NotifyModsInitializing();
                return true;
            }
            if (now < _nextProbeAtMs) return false;

            int pollInterval = PollIntervalMs;
            // 漏过整个采样间隔时, 重新确认连续就绪时间。
            if (now >= _nextProbeAtMs + pollInterval) _readySinceMs = -1;
            _nextProbeAtMs = now + pollInterval;
            try { _lastProbe = readStatus(); }
            catch { _lastProbe = GameBootStatus.ProbeError; }

            if (_lastProbe == GameBootStatus.NoPanel)
            {
                BootCoordinator.NotifyGameTransitioning();
            }

            if (_lastProbe != GameBootStatus.Ready)
            {
                _readySinceMs = -1;
                return false;
            }

            BootCoordinator.NotifySettling();
            if (_readySinceMs < 0) _readySinceMs = now;
            if (now - _readySinceMs < SettleMs) return false;

            int elapsed = ElapsedMs(now, _firstWaitStartedAtMs);
            MarkReady(elapsed);
            BootCoordinator.NotifyModsInitializing();
            SdkLog.Info("STARTUP", $"游戏已就绪: 启动门等待 {elapsed}ms(真实时间), 各 mod 错峰开始初始化");
            return true;
        }

        private static int ElapsedMs(long now, long start)
            => (int)Math.Min(int.MaxValue, Math.Max(0, now - start));

        private static int ReserveInitializationSlot(long now)
        {
            int interval = StaggerIntervalMs;
            if (interval <= 0) return 0;

            long slot = Math.Max(now, _nextInitializationAtMs);
            _nextInitializationAtMs = slot + interval;
            return (int)Math.Min(int.MaxValue, slot - now);
        }

        private static UniTask<bool> DelayRealtime(int ms) => DelaySafe(ms, true);

        private static async UniTask<bool> DelaySafe(int ms, bool ignoreTimeScale)
        {
            try { await UniTask.Delay(ms, ignoreTimeScale: ignoreTimeScale); return true; }
            catch (Exception e)
            {
                SdkLog.Warn("STARTUP", "等待异常(提前结束): " + e.Message);
                return false;
            }
        }

        internal static void MarkReady(int waitedMs)
        {
            Interlocked.CompareExchange(ref _readyAtMs, waitedMs, -1);
        }

        /// <summary>仅供离线测试: 清空锁存、采样状态与开关缓存。</summary>
        internal static void ResetForTesting()
        {
            _readyAtMs = -1;
            _firstWaitStartedAtMs = -1;
            _enabledResolved = 0;
            _enabled = 1;
            _pollIntervalMs = DefaultPollIntervalMs;
            _settleMs = DefaultSettleMs;
            _staggerIntervalMs = DefaultStaggerIntervalMs;
            _nextProbeAtMs = long.MinValue;
            _readySinceMs = -1;
            _nextInitializationAtMs = 0;
            _loggedTimeouts.Clear();
            _lastProbe = GameBootStatus.NotProbed;
        }

        private static bool ResolveEnabledFromEnv()
        {
            try
            {
                string raw = Environment.GetEnvironmentVariable(EnabledEnvName);
                if (string.IsNullOrEmpty(raw)) return true;
                switch (raw.Trim().ToLowerInvariant())
                {
                    case "0":
                    case "false":
                    case "off":
                    case "no":
                    case "disable":
                    case "disabled":
                        return false;
                    default:
                        return true;
                }
            }
            catch { return true; }
        }

        // 沿用 ModHost 的真实时间来源。HybridCLR 无法调用 SDK 新声明的 Win32 P/Invoke。
        private static long ReadRealtimeMs() => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
    }
}
