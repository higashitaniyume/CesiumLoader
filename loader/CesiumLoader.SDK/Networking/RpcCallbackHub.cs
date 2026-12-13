using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Core.Net;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Mods;
using Tools;

namespace CesiumLoader.SDK.Networking
{
    /// <summary>
    /// 通用下行 RPC 回调协调中枢：为任意 <c>Core.Net.*S2CRPC</c> 槽位提供多模组无冲突的
    /// <b>只读订阅（<see cref="Subscribe{TRpc, TModel}"/>）</b>与<b>有序拦截（<see cref="Intercept{TRpc, TModel}"/>）</b>。
    ///
    /// <para>
    /// <b>为什么不要直接写 <c>rpc.OnXxxS2CServerCallBackAsync = ...</c></b>：
    /// 游戏每个下行 RPC 只有一个 <c>public</c> 委托槽位。若多个模组各自轮询覆写同一槽位，
    /// 极易形成闭环递归（<c>A → B → A</c>）或无限套娃，在收到协议瞬间触发主线程栈溢出
    /// （<c>0xC00000FD / EXCEPTION_STACK_OVERFLOW</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>协作机制</b>：
    /// </para>
    /// <list type="bullet">
    ///   <item>同一 RPC 槽位无论被多少个模组订阅或拦截，本中枢最多只占 1 层包装。</item>
    ///   <item>容器重建或切局重置槽位时自动重挂；若其他未接入中枢的旧模组套在了本包装外层，
    ///         通过 <see cref="RpcDelegateChain.Contains"/> 识别并礼让，绝不抢回槽位。</item>
    ///   <item>订阅/拦截器抛出异常会被隔离并自动放行原版回调，绝不卡死推送队列。</item>
    ///   <item>返回的 <see cref="IDisposable"/> 在 <c>Dispose()</c> 时移除登记；最后一个监听者移除且
    ///         槽位仍在顶部时自动还原原回调。</item>
    /// </list>
    /// </summary>
    public static class RpcCallbackHub
    {
        /// <summary>槽位重挂检查周期（毫秒）。</summary>
        public const int ReapplyIntervalMs = 1000;

        private static readonly RpcCallbackHubCore Core = new RpcCallbackHubCore();
        private static int _loopStarted;

        /// <summary>当前有活跃订阅或拦截器的 RPC 槽位数（诊断用）。</summary>
        public static int ActiveSlotCount => Core.ActiveSlotCount;

        /// <summary>
        /// 以只读方式订阅任意下行 RPC（例如 <c>Subscribe&lt;RoundStartS2CRPC, RoundStartS2C&gt;(...)</c>）。
        /// 不会修改或阻断游戏原回调；卸载时请调用返回值的 <see cref="IDisposable.Dispose"/>。
        /// </summary>
        /// <typeparam name="TRpc">游戏生成 RPC 类（<c>RPCMsgManager</c> 上的字段声明类型）。</typeparam>
        /// <typeparam name="TModel">协议载荷类型（委托第 1 个参数类型）。</typeparam>
        /// <param name="observer">只读观察回调：<c>(model, errId, isDispatch)</c>。</param>
        /// <param name="label">日志/错误隔离标签，建议传模组名。</param>
        public static IDisposable Subscribe<TRpc, TModel>(
            Action<TModel, int, bool> observer,
            string label = null)
            where TRpc : class
            where TModel : class
        {
            IDisposable sub = Core.RegisterObserver<TRpc, TModel>(
                typeof(RPCMsgManager),
                observer,
                label,
                TryGetRpcManager);
            EnsureLoop();
            return sub;
        }

        /// <summary>
        /// 以有序拦截器方式接入任意下行 RPC（支持按条件短路吞掉回调或包裹前后逻辑）。
        /// <paramref name="priority"/> 越小越靠外（越先执行）；调用 <c>await next()</c> 放行给下一层与游戏原回调。
        /// </summary>
        /// <typeparam name="TRpc">游戏生成 RPC 类（<c>RPCMsgManager</c> 上的字段声明类型）。</typeparam>
        /// <typeparam name="TModel">协议载荷类型（委托第 1 个参数类型）。</typeparam>
        /// <param name="interceptor">拦截委托。</param>
        /// <param name="priority">执行优先级，数值越小越先执行（默认 0）。</param>
        /// <param name="label">日志/错误隔离标签，建议传模组名。</param>
        public static IDisposable Intercept<TRpc, TModel>(
            RpcCallbackInterceptor<TModel> interceptor,
            int priority = 0,
            string label = null)
            where TRpc : class
            where TModel : class
        {
            IDisposable sub = Core.RegisterInterceptor<TRpc, TModel>(
                typeof(RPCMsgManager),
                interceptor,
                priority,
                label,
                TryGetRpcManager);
            EnsureLoop();
            return sub;
        }

        /// <summary>
        /// 主动触发一次全槽位挂钩检查（容器重建或新对局重置回调后也会由后台循环自动执行）。
        /// </summary>
        public static void EnsureAllHooked()
        {
            object mgr = TryGetRpcManager();
            if (mgr != null)
            {
                Core.EnsureAllInstalled(mgr);
            }
        }

        private static void EnsureLoop()
        {
            if (Interlocked.CompareExchange(ref _loopStarted, 1, 0) != 0) return;
            try
            {
                ReapplyLoopAsync().Forget();
            }
            catch
            {
                Interlocked.Exchange(ref _loopStarted, 0);
            }
        }

        private static async UniTaskVoid ReapplyLoopAsync()
        {
            try
            {
                while (!ModHost.IsQuitting)
                {
                    try { EnsureAllHooked(); }
                    catch { }
                    try { await UniTask.Delay(ReapplyIntervalMs, ignoreTimeScale: true); }
                    catch { return; }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _loopStarted, 0);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object TryGetRpcManager()
        {
            try
            {
                if (!MonoSingletonProvider<NetManager>.hasInstance) return null;
                NetManager net = MonoSingletonProvider<NetManager>.inst;
                return net != null ? net.RPC : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
