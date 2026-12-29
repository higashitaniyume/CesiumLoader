using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CesiumLoader.SDK.Networking;
using Cysharp.Threading.Tasks;
using Xunit;

namespace GameLogic
{
    internal sealed class FakeGameRoundLogic
    {
        internal int Calls;
        internal int LastRound;

        internal UniTask OnRoundStart(CesiumLoader.SDK.Tests.FakeRoundModel model, int errId, bool isDispatch)
        {
            Calls++;
            LastRound = model != null ? model.Round : -1;
            return UniTask.CompletedTask;
        }
    }
}

namespace CesiumLoader.SDK.Tests
{
    public sealed class FakeRoundModel
    {
        public int Round;
    }

    public sealed class FakeOtherModel
    {
        public int Value;
    }

    public sealed class FakeRoundStartS2CRPC
    {
        public delegate UniTask OnRoundStartS2CServerDelegate(FakeRoundModel model, int errId, bool isDispatch);
        public OnRoundStartS2CServerDelegate OnRoundStartS2CServerCallBackAsync;
    }

    public sealed class FakeOtherS2CRPC
    {
        public delegate UniTask OnOtherS2CServerDelegate(FakeOtherModel model, int errId, bool isDispatch);
        public OnOtherS2CServerDelegate OnOtherS2CServerCallBackAsync;
    }

    public sealed class FakeS2CRpcManager
    {
        public FakeRoundStartS2CRPC RoundStartS2C = new FakeRoundStartS2CRPC();
        public FakeOtherS2CRPC OtherS2C = new FakeOtherS2CRPC();
        public string IgnoredField = "ok";
    }

    public sealed class RpcCallbackCoordinationTests
    {
        /// <summary>
        /// 模拟 WatchProbe 2.9.1 的反模式：单实例方法委托 + 可变 _inner 字段 + 控制器上同时存着 _our 与其他 RPC 委托。
        /// </summary>
        private sealed class WatchProbeStyleController
        {
            internal FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate _ourRoundStart;
            internal FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate _innerRoundStart;
            internal FakeOtherS2CRPC.OnOtherS2CServerDelegate _ourOther;

            internal WatchProbeStyleController()
            {
                _ourRoundStart = OnRoundStartAsync;
                _ourOther = OnOtherAsync;
            }

            internal void TryInstall(FakeRoundStartS2CRPC rpc)
            {
                if (!object.Equals(rpc.OnRoundStartS2CServerCallBackAsync, _ourRoundStart))
                {
                    var cur = rpc.OnRoundStartS2CServerCallBackAsync;
                    if (cur != null) _innerRoundStart = cur;
                    rpc.OnRoundStartS2CServerCallBackAsync = _ourRoundStart;
                }
            }

            private async UniTask OnRoundStartAsync(FakeRoundModel model, int errId, bool isDispatch)
            {
                if (_innerRoundStart != null && !ReferenceEquals(_innerRoundStart, _ourRoundStart))
                {
                    await _innerRoundStart(model, errId, isDispatch);
                }
            }

            private UniTask OnOtherAsync(FakeOtherModel model, int errId, bool isDispatch)
            {
                return UniTask.CompletedTask;
            }
        }

        // ---------- RpcDelegateChain ----------

        [Fact]
        public void DelegateChain_Contains_FindsDirectClosureNestedAndMulticast()
        {
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate orig = game.OnRoundStart;
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate layer1 = (m, e, d) => orig(m, e, d);
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate layer2 = (m, e, d) => layer1(m, e, d);
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate unrelated = (m, e, d) => UniTask.CompletedTask;
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate multi =
                (FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate)Delegate.Combine(unrelated, layer1);

            Assert.True(RpcDelegateChain.Contains(layer1, layer1));
            Assert.True(RpcDelegateChain.Contains(layer2, layer1));
            Assert.True(RpcDelegateChain.Contains(layer2, orig));
            Assert.True(RpcDelegateChain.Contains(multi, layer1));
            Assert.True(RpcDelegateChain.Contains(multi, orig));
            Assert.False(RpcDelegateChain.Contains(unrelated, layer1));
            Assert.False(RpcDelegateChain.Contains(null, layer1));
        }

        [Fact]
        public void DelegateChain_Inspect_HealthyNonClosureControllerHasNoFalsePositiveCycle()
        {
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate gameHandler = game.OnRoundStart;
            var rpc = new FakeRoundStartS2CRPC { OnRoundStartS2CServerCallBackAsync = gameHandler };
            var wp = new WatchProbeStyleController();
            wp.TryInstall(rpc);

            // 控制器 this 上同时存着 _ourRoundStart（指向自身）和 _innerRoundStart（指向 game.OnRoundStart）
            RpcDelegateChainReport report = RpcDelegateChain.Inspect(rpc.OnRoundStartS2CServerCallBackAsync);

            Assert.False(report.HasCycle);
            Assert.Equal(2, report.Depth);
            Assert.NotNull(report.InnermostGameHandler);
            Assert.Equal(gameHandler.Method, report.InnermostGameHandler.Method);
        }

        [Fact]
        public void DelegateChain_Inspect_DetectsTwoHopWatchProbeMonsterPathCycle()
        {
            var game = new GameLogic.FakeGameRoundLogic();
            var rpc = new FakeRoundStartS2CRPC { OnRoundStartS2CServerCallBackAsync = game.OnRoundStart };
            var wp = new WatchProbeStyleController();

            // 1. WatchProbe 安装 _ourRoundStart -> game.OnRoundStart
            wp.TryInstall(rpc);

            // 2. MonsterPathPredictor 包装 _ourRoundStart
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate captured = rpc.OnRoundStartS2CServerCallBackAsync;
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate mppWrap = (m, e, d) => captured(m, e, d);
            rpc.OnRoundStartS2CServerCallBackAsync = mppWrap;

            // 3. WatchProbe 轮询抢回槽位，把 _innerRoundStart 改成 mppWrap -> 2 跳闭环形成！
            wp.TryInstall(rpc);

            RpcDelegateChainReport report = RpcDelegateChain.Inspect(rpc.OnRoundStartS2CServerCallBackAsync);

            Assert.True(report.HasCycle);
            Assert.NotEmpty(report.CycleParticipants);
            Assert.Null(report.InnermostGameHandler); // 原游戏回调已被环截断丢失
        }

        [Fact]
        public void DelegateChain_Inspect_DetectsDirectClosureSelfCycle()
        {
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate self = null;
            self = (m, e, d) => self(m, e, d);

            RpcDelegateChainReport report = RpcDelegateChain.Inspect(self);
            Assert.True(report.HasCycle);
            Assert.False(RpcDelegateChain.Contains(self, (FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate)((m, e, d) => UniTask.CompletedTask)));
        }

        // ---------- RpcCallbackGuardCore ----------

        [Fact]
        public void GuardCore_DetectsTwoHopCycle_AndAutoRestoresCachedGameHandler()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game.OnRoundStart;

            var guard = new RpcCallbackGuardCore();
            var conflicts = new List<(RpcConflictEventArgs args, bool first)>();

            // 第 1 步：WatchProbe 健康挂载，守护器巡检缓存 game.OnRoundStart
            var wp = new WatchProbeStyleController();
            wp.TryInstall(mgr.RoundStartS2C);

            int c1 = guard.ScanManager(mgr, null, maxSafeDepth: 16, autoBreakCycles: true, (a, f) => conflicts.Add((a, f)));
            Assert.Equal(0, c1);
            Assert.Empty(conflicts);

            // 第 2 步：MonsterPathPredictor 外包 + WatchProbe 抢槽位，形成 2 跳闭环
            var captured = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = (m, e, d) => captured(m, e, d);
            wp.TryInstall(mgr.RoundStartS2C);

            // 第 3 步：守护器巡检检出闭环并自动还原为之前缓存的 game.OnRoundStart
            int c2 = guard.ScanManager(mgr, null, maxSafeDepth: 16, autoBreakCycles: true, (a, f) => conflicts.Add((a, f)));
            Assert.Equal(1, c2);
            Assert.Single(conflicts);
            Assert.True(conflicts[0].first);
            Assert.Equal(RpcConflictKind.Cycle, conflicts[0].args.Kind);
            Assert.Equal("RoundStartS2C", conflicts[0].args.SlotName);
            Assert.True(conflicts[0].args.Repaired);
            Assert.Equal(game.OnRoundStart, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);

            // 调用修复后的回调：不栈溢出，游戏原回调正常执行
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 7 }, 0, true).Forget();
            Assert.Equal(1, game.Calls);
            Assert.Equal(7, game.LastRound);

            // 第 4 步：旧模组再次成环时，继续自动熔断但不重复刷 isFirstOccurrence 告警
            wp.TryInstall(mgr.RoundStartS2C);
            var captured2 = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = (m, e, d) => captured2(m, e, d);
            wp.TryInstall(mgr.RoundStartS2C);

            int c3 = guard.ScanManager(mgr, null, maxSafeDepth: 16, autoBreakCycles: true, (a, f) => conflicts.Add((a, f)));
            Assert.Equal(1, c3);
            Assert.Equal(2, conflicts.Count);
            Assert.False(conflicts[1].first);
            Assert.True(conflicts[1].args.Repaired);
            Assert.Equal(game.OnRoundStart, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
        }

        [Fact]
        public void GuardCore_DetectsExcessiveWrapDepth_AndRestoresInnermostGameHandler()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate chain = game.OnRoundStart;

            for (int i = 0; i < 18; i++)
            {
                var prev = chain;
                chain = (m, e, d) => prev(m, e, d);
            }
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = chain;

            var guard = new RpcCallbackGuardCore();
            RpcConflictEventArgs captured = null;

            int count = guard.ScanManager(mgr, null, maxSafeDepth: 16, autoBreakCycles: true, (a, f) => captured = a);
            Assert.Equal(1, count);
            Assert.NotNull(captured);
            Assert.Equal(RpcConflictKind.ExcessiveDepth, captured.Kind);
            Assert.True(captured.Depth >= 16);
            Assert.True(captured.Repaired);
            Assert.Equal(game.OnRoundStart, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
        }

        [Fact]
        public void GuardCore_AutoBreakDisabled_ReportsWithoutMutatingSlot()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game.OnRoundStart;

            var guard = new RpcCallbackGuardCore();
            guard.ScanManager(mgr, null, 16, autoBreakCycles: false, null);

            var wp = new WatchProbeStyleController();
            wp.TryInstall(mgr.RoundStartS2C);
            var cap = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = (m, e, d) => cap(m, e, d);
            wp.TryInstall(mgr.RoundStartS2C);

            var cyclicDelegate = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            RpcConflictEventArgs reported = null;
            int found = guard.ScanManager(mgr, null, 16, autoBreakCycles: false, (a, f) => reported = a);

            Assert.Equal(1, found);
            Assert.NotNull(reported);
            Assert.False(reported.Repaired);
            Assert.Same(cyclicDelegate, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
        }

        // ---------- RpcCallbackHubCore ----------

        [Fact]
        public async Task HubCore_MultipleObserversShareSingleSlotAndPreserveGameCallback()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate gameHandler = game.OnRoundStart;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = gameHandler;

            var hub = new RpcCallbackHubCore();
            var seen = new List<string>();

            using var s1 = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager), (m, e, d) => seen.Add("modA:" + m.Round), "ModA", () => mgr);
            var installedAfterFirst = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;

            using var s2 = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager), (m, e, d) => seen.Add("modB:" + m.Round), "ModB", () => mgr);

            // 多个订阅共用同一层包装，不叠加委托深度
            Assert.Same(installedAfterFirst, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
            Assert.Equal(1, hub.ActiveSlotCount);

            // RpcDelegateChain 能穿透 RpcCallbackHub 看到底层的游戏原回调
            RpcDelegateChainReport report = RpcDelegateChain.Inspect(mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
            Assert.False(report.HasCycle);
            Assert.Equal(2, report.Depth);
            Assert.Same(gameHandler, report.InnermostGameHandler);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 3 }, 0, true);
            Assert.Equal(new[] { "modA:3", "modB:3" }, seen);
            Assert.Equal(1, game.Calls);
            Assert.Equal(3, game.LastRound);
        }

        [Fact]
        public async Task HubCore_InterceptorsRespectPriorityShortCircuitAndExceptionIsolation()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game.OnRoundStart;

            var hub = new RpcCallbackHubCore();
            var trace = new List<string>();
            bool dropPacket = false;

            using var outer = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                async (ctx, next) =>
                {
                    trace.Add("outer:before");
                    if (dropPacket)
                    {
                        trace.Add("outer:dropped");
                        return;
                    }
                    await next();
                    trace.Add("outer:after");
                },
                priority: -10,
                label: "Outer",
                managerProvider: () => mgr);

            using var faulty = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                (ctx, next) => throw new InvalidOperationException("boom"),
                priority: 0,
                label: "Faulty",
                managerProvider: () => mgr);

            using var obs = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                (m, e, d) => trace.Add("obs:" + m.Round),
                "Observer",
                () => mgr);

            // 放行场景：outer -> faulty(抛异常但自动放行 next) -> obs -> game -> outer:after
            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 5 }, 0, true);
            Assert.Equal(new[] { "outer:before", "obs:5", "outer:after" }, trace);
            Assert.Equal(1, game.Calls);

            // 短路场景：outer 直接返回不调 next -> obs 与 game 均不触发
            trace.Clear();
            dropPacket = true;
            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 6 }, 0, true);
            Assert.Equal(new[] { "outer:before", "outer:dropped" }, trace);
            Assert.Equal(1, game.Calls);
        }

        [Fact]
        public async Task HubCore_SuppressOriginal_NotifiesObserversAndInnerInterceptorsOnce_SkipsGameHandler()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game.OnRoundStart;

            var hub = new RpcCallbackHubCore();
            var trace = new List<string>();

            using var outer = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                async (ctx, next) =>
                {
                    trace.Add("outer:before");
                    ctx.SuppressOriginal();
                    await next();
                    trace.Add("outer:after");
                },
                priority: -10,
                label: "SkipAnimOuter",
                managerProvider: () => mgr);

            using var inner = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                async (ctx, next) =>
                {
                    trace.Add("inner:suppressed=" + ctx.OriginalSuppressed);
                    await next();
                },
                priority: 0,
                label: "InnerObserver",
                managerProvider: () => mgr);

            using var obs = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                (m, e, d) => trace.Add("obs:" + m.Round),
                "GameEvents",
                () => mgr);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 8 }, 0, true);

            Assert.Equal(new[] { "outer:before", "inner:suppressed=True", "obs:8", "outer:after" }, trace);
            Assert.Equal(0, game.Calls);
        }

        [Fact]
        public async Task HubCore_NotifyObserversThenShortCircuit_NotifiesObserversOnce_SkipsInnerAndGame()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game.OnRoundStart;

            var hub = new RpcCallbackHubCore();
            var trace = new List<string>();

            using var outer = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                async (ctx, next) =>
                {
                    trace.Add("outer:before");
                    ctx.NotifyObservers();
                    ctx.NotifyObservers(); // 幂等：只触发一次
                    Assert.True(ctx.ObserversNotified);
                    trace.Add("outer:handled");
                    await UniTask.CompletedTask;
                },
                priority: -10,
                label: "SkipAnimOuter",
                managerProvider: () => mgr);

            using var inner = hub.RegisterInterceptor<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                async (ctx, next) =>
                {
                    trace.Add("inner:called");
                    await next();
                },
                priority: 0,
                label: "Inner",
                managerProvider: () => mgr);

            using var obs = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager),
                (m, e, d) => trace.Add("obs:" + m.Round),
                "GameEvents",
                () => mgr);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 9 }, 0, true);

            Assert.Equal(new[] { "outer:before", "obs:9", "outer:handled" }, trace);
            Assert.Equal(0, game.Calls);
        }

        [Fact]
        public async Task HubCore_YieldsToOuterLegacyMod_AndRehooksWhenGameResetsSlot()
        {
            var mgr = new FakeS2CRpcManager();
            var game1 = new GameLogic.FakeGameRoundLogic();
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game1.OnRoundStart;

            var hub = new RpcCallbackHubCore();
            int hubHits = 0;
            var sub = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager), (m, e, d) => hubHits++, "HubMod", () => mgr);

            // 1. 第三方旧模组套在 Hub 外层
            var hubDelegate = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            int legacyHits = 0;
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate legacyOuter = (m, e, d) =>
            {
                legacyHits++;
                return hubDelegate(m, e, d);
            };
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = legacyOuter;

            // 2. Hub 再次 EnsureAllInstalled 时识别到自己仍在链内，绝不抢回槽位
            hub.EnsureAllInstalled(mgr);
            Assert.Same(legacyOuter, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 1 }, 0, true);
            Assert.Equal(1, legacyHits);
            Assert.Equal(1, hubHits);
            Assert.Equal(1, game1.Calls);

            // 3. 游戏切局把槽位重置为全新的原版回调 -> Hub 检测到自己不在链内，自动重挂
            var game2 = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate game2Handler = game2.OnRoundStart;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = game2Handler;
            hub.EnsureAllInstalled(mgr);
            Assert.NotSame(game2Handler, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 2 }, 0, true);
            Assert.Equal(2, hubHits);
            Assert.Equal(1, game2.Calls);

            // 4. 退订最后一个监听者 -> 槽位仍在顶部时自动还原为 game2.OnRoundStart
            sub.Dispose();
            Assert.Equal(0, hub.ActiveSlotCount);
            Assert.Same(game2Handler, mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync);
        }

        private static int _staticCallbackCalls;

        private static UniTask StaticRoundStartHandler(FakeRoundModel model, int errId, bool isDispatch)
        {
            _staticCallbackCalls++;
            return UniTask.CompletedTask;
        }

        [Fact]
        public async Task HubCore_BindInvoker_NeverTargetsRuntimeDelegateInvoke_ForHybridClrSafety()
        {
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate raw = game.OnRoundStart;
            // 故意再套一层 Delegate.Invoke 包装，验证会剥壳到底层真实 IL 方法
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync =
                new FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate(raw.Invoke);

            var hub = new RpcCallbackHubCore();
            int obsHits = 0;
            using var sub = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager), (m, e, d) => obsHits++, "Test", () => mgr);

            Delegate installed = mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync;
            Assert.NotNull(installed);
            object wrapper = installed.Target;
            Assert.NotNull(wrapper);

            var invokerField = wrapper.GetType().GetField("_prevInvoker",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(invokerField);
            var invoker = invokerField.GetValue(wrapper) as Delegate;
            Assert.NotNull(invoker);
            Assert.NotNull(invoker.Method);
            Assert.Equal(0, (int)(invoker.Method.GetMethodImplementationFlags() & System.Reflection.MethodImplAttributes.Runtime));
            Assert.False(typeof(Delegate).IsAssignableFrom(invoker.Method.DeclaringType));
            Assert.Equal(nameof(GameLogic.FakeGameRoundLogic.OnRoundStart), invoker.Method.Name);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 11 }, 0, true);
            Assert.Equal(1, obsHits);
            Assert.Equal(1, game.Calls);
        }

        [Fact]
        public async Task HubCore_BindInvoker_HandlesStaticAndMulticastDelegates()
        {
            _staticCallbackCalls = 0;
            var mgr = new FakeS2CRpcManager();
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate multi = StaticRoundStartHandler;
            multi += game.OnRoundStart;
            mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync = multi;

            var hub = new RpcCallbackHubCore();
            int obsHits = 0;
            using var sub = hub.RegisterObserver<FakeRoundStartS2CRPC, FakeRoundModel>(
                typeof(FakeS2CRpcManager), (m, e, d) => obsHits++, "Test", () => mgr);

            await mgr.RoundStartS2C.OnRoundStartS2CServerCallBackAsync(new FakeRoundModel { Round = 12 }, 0, true);
            Assert.Equal(1, obsHits);
            Assert.Equal(1, _staticCallbackCalls);
            Assert.Equal(1, game.Calls);
        }

        [Fact]
        public void DelegateChain_InspectFast_MatchesInspectAcrossHealthyCycleAndDepthCases()
        {
            var scratch = new RpcDelegateChain.FastInspectState();
            var game = new GameLogic.FakeGameRoundLogic();
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate gameHandler = game.OnRoundStart;

            // 1. 健康非闭包控制器：无环、深度=2、定位到游戏原回调
            var rpc = new FakeRoundStartS2CRPC { OnRoundStartS2CServerCallBackAsync = gameHandler };
            var wp = new WatchProbeStyleController();
            wp.TryInstall(rpc);
            RpcDelegateChain.InspectFast(rpc.OnRoundStartS2CServerCallBackAsync, null, 24, scratch,
                out bool hasCycle1, out int depth1, out Delegate inner1);
            Assert.False(hasCycle1);
            Assert.Equal(2, depth1);
            Assert.NotNull(inner1);
            Assert.Equal(gameHandler.Method, inner1.Method);

            // 2. 复现 2 跳可变字段闭环（外层委托引用未变但 _innerRoundStart 被改写成闭环）
            var captured = rpc.OnRoundStartS2CServerCallBackAsync;
            rpc.OnRoundStartS2CServerCallBackAsync = (m, e, d) => captured(m, e, d);
            wp.TryInstall(rpc);
            RpcDelegateChain.InspectFast(rpc.OnRoundStartS2CServerCallBackAsync, null, 24, scratch,
                out bool hasCycle2, out _, out Delegate inner2);
            Assert.True(hasCycle2);
            Assert.Null(inner2);

            // 3. 复用同一个 scratch 检测嵌套过深链（18 层），确认无脏状态残留
            FakeRoundStartS2CRPC.OnRoundStartS2CServerDelegate deepChain = gameHandler;
            for (int i = 0; i < 18; i++)
            {
                var prev = deepChain;
                deepChain = (m, e, d) => prev(m, e, d);
            }
            RpcDelegateChain.InspectFast(deepChain, null, 24, scratch,
                out bool hasCycle3, out int depth3, out Delegate inner3);
            Assert.False(hasCycle3);
            Assert.True(depth3 >= 16);
            Assert.NotNull(inner3);
            Assert.Equal(gameHandler.Method, inner3.Method);

            // 4. 扫描结束后 scratch 不持有任何外部委托引用
            Assert.Empty(scratch.ActiveStack);
            Assert.Null(scratch.InnermostGameHandler);
            Assert.Null(scratch.RootDelegateType);
        }
    }
}
