using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Core.Net;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using Tools;

namespace CesiumLoader.SDK.Networking
{
    /// <summary>
    /// 下行 RPC 回调槽位运行期守护器：周期性巡检 <c>NetManager.inst.RPC</c> 上全部
    /// <c>*S2CRPC.On*ServerCallBackAsync</c> 委托链，提前发现多模组互相包装导致的
    /// <b>闭环递归</b>或<b>套娃深度失控</b>，并在协议包到达引发
    /// <c>0xC00000FD (EXCEPTION_STACK_OVERFLOW)</c> 之前自动熔断回退到游戏原版回调。
    ///
    /// <para>
    /// 由 <see cref="ModHost"/> 在真机环境自动启动，无需模组手动调用；
    /// 也可通过 <see cref="ConflictDetected"/> 订阅告警事件，或调用 <see cref="ScanOnce"/> 主动触发一次巡检。
    /// </para>
    /// </summary>
    public static class RpcCallbackGuard
    {
        internal const string Tag = "RPCGUARD";

        /// <summary>默认巡检周期（毫秒）。</summary>
        public const int ScanIntervalMs = 1500;

        /// <summary>
        /// 判定为「嵌套过深」的委托链深度阈值（默认 16；正常多模组叠层通常为 2–6 层，
        /// HybridCLR 解释器约在 100 层左右即会耗尽 1 MB 主线程栈）。
        /// </summary>
        public static int MaxSafeDepth { get; set; } = 16;

        /// <summary>
        /// 检测到闭环或深度失控时是否自动将槽位还原为原版游戏回调（默认 true）。
        /// </summary>
        public static bool AutoBreakCycles { get; set; } = true;

        /// <summary>
        /// 检出 RPC 回调槽位冲突时触发（同一冲突签名仅在首次检出时触发，避免刷屏）。
        /// </summary>
        public static event Action<RpcConflictEventArgs> ConflictDetected;

        private static readonly RpcCallbackGuardCore Core = new RpcCallbackGuardCore();
        private static int _watchStarted;

        /// <summary>最近检出的冲突记录快照（诊断用，最多保留 32 条）。</summary>
        public static IReadOnlyList<RpcConflictEventArgs> RecentConflicts => Core.RecentConflicts;

        /// <summary>
        /// 启动后台巡检循环（幂等）。由 <see cref="ModHost"/> 在游戏运行时自动调用。
        /// </summary>
        public static void StartAutoWatch()
        {
            if (Interlocked.CompareExchange(ref _watchStarted, 1, 0) != 0) return;
            try
            {
                SdkLog.Info(Tag, "下行 RPC 回调守护已启动（巡检周期 " + ScanIntervalMs +
                    "ms，深度阈值 " + MaxSafeDepth + "，自动熔断=" + (AutoBreakCycles ? "开" : "关") + "）");
                WatchLoopAsync().Forget();
            }
            catch
            {
                Interlocked.Exchange(ref _watchStarted, 0);
            }
        }

        /// <summary>
        /// 立即对当前 <c>NetManager.inst.RPC</c> 执行一次巡检，返回本次检出的冲突数。
        /// 单例未就绪或脱离游戏环境时安全返回 0。
        /// </summary>
        public static int ScanOnce()
        {
            object rpcManager;
            Assembly gameAssembly;
            try
            {
                rpcManager = TryGetRpcManager(out gameAssembly);
            }
            catch
            {
                return 0;
            }

            if (rpcManager == null) return 0;

            return Core.ScanManager(
                rpcManager,
                gameAssembly,
                MaxSafeDepth,
                AutoBreakCycles,
                HandleConflict);
        }

        private static async UniTaskVoid WatchLoopAsync()
        {
            try
            {
                while (!ModHost.IsQuitting)
                {
                    try { ScanOnce(); }
                    catch { }
                    try { await UniTask.Delay(ScanIntervalMs, ignoreTimeScale: true); }
                    catch { return; }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _watchStarted, 0);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object TryGetRpcManager(out Assembly gameAssembly)
        {
            gameAssembly = typeof(RPCMsgManager).Assembly;
            if (!MonoSingletonProvider<NetManager>.hasInstance) return null;
            NetManager net = MonoSingletonProvider<NetManager>.inst;
            return net != null ? net.RPC : null;
        }

        private static void HandleConflict(RpcConflictEventArgs args, bool isFirstOccurrence)
        {
            if (!isFirstOccurrence) return;

            string mods = args.ConflictingAssemblies != null && args.ConflictingAssemblies.Count > 0
                ? string.Join(" ↔ ", args.ConflictingAssemblies)
                : "(未知模组)";

            string reason = args.Kind == RpcConflictKind.Cycle
                ? "检测到回调委托闭环（触发时将导致栈溢出闪退）"
                : "检测到回调委托嵌套深度异常（深度=" + args.Depth + "，疑似多模组轮询抢占槽位）";

            SdkLog.Warn(Tag,
                "[" + args.SlotName + "." + args.CallbackFieldName + "] " + reason +
                " | 涉及模组: " + mods + " | " + args.RepairSummary);

            if (args.CycleParticipants != null && args.CycleParticipants.Count > 0)
            {
                SdkLog.Warn(Tag, "  成环节点: " + string.Join(" -> ", args.CycleParticipants));
            }

            var handler = ConflictDetected;
            if (handler != null)
            {
                ModCallbackGuard.Run(Tag + "/ConflictDetected", () => handler(args));
            }
        }
    }
}
