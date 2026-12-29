using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;

namespace CesiumLoader.SDK.Networking
{
    /// <summary>
    /// 下行 RPC 拦截上下文（传递给 <see cref="RpcCallbackInterceptor{TModel}"/>）。
    /// </summary>
    public sealed class RpcCallbackContext<TModel>
    {
        private Action _notifyObservers;
        private int _observersNotified;

        /// <summary>服务端下发的协议载荷。</summary>
        public TModel Model { get; }

        /// <summary>错误码（0 表示成功）。</summary>
        public int ErrorId { get; }

        /// <summary>是否为服务端主动推送（true 为推送，false 为请求回包）。</summary>
        public bool IsDispatch { get; }

        /// <summary>是否已标记跳过游戏原回调（保留观察者与拦截器链继续执行）。</summary>
        public bool OriginalSuppressed { get; private set; }

        /// <summary>当前消息的只读观察者是否已经被触发过。</summary>
        public bool ObserversNotified => Interlocked.CompareExchange(ref _observersNotified, 0, 0) != 0;

        internal RpcCallbackContext(TModel model, int errorId, bool isDispatch)
            : this(model, errorId, isDispatch, null)
        {
        }

        internal RpcCallbackContext(TModel model, int errorId, bool isDispatch, Action notifyObservers)
        {
            Model = model;
            ErrorId = errorId;
            IsDispatch = isDispatch;
            _notifyObservers = notifyObservers;
        }

        /// <summary>
        /// 标记跳过最底层的游戏原回调，但允许后续拦截器与全部只读观察者（含 <c>GameEvents</c>）继续收到本次下行消息。
        /// 适用于“以跳过动画/替代演出方式接管原回调，但不吞掉其他模组观测事件”的场景。
        /// </summary>
        public void SuppressOriginal()
        {
            OriginalSuppressed = true;
        }

        /// <summary>
        /// 幂等触发当前槽位全部只读观察者（最多执行一次）。
        /// 若拦截器决定提前短路返回（不调用 <c>next()</c>），但仍希望 <c>GameEvents</c> 等只读观察者收到本次消息，可先调用本方法。
        /// </summary>
        public void NotifyObservers()
        {
            if (Interlocked.Exchange(ref _observersNotified, 1) != 0) return;
            Action notify = Interlocked.Exchange(ref _notifyObservers, null);
            notify?.Invoke();
        }
    }

    /// <summary>
    /// 下行 RPC 拦截委托：调用 <c>await next()</c> 继续执行后续拦截器与游戏原回调；
    /// 不调用 <c>next()</c> 直接返回即可短路吞掉本次回调。
    /// </summary>
    public delegate UniTask RpcCallbackInterceptor<TModel>(RpcCallbackContext<TModel> context, Func<UniTask> next);

    /// <summary>
    /// <see cref="RpcCallbackHub"/> 的纯托管内核（不引用 <c>AstralParty.Runtime</c> 类型，便于离线单元测试）。
    /// </summary>
    internal sealed class RpcCallbackHubCore
    {
        internal const string Tag = "RPCHUB";

        private static readonly ISlotBucket[] EmptyBuckets = new ISlotBucket[0];

        private readonly object _gate = new object();
        private readonly Dictionary<Type, ISlotBucket> _buckets = new Dictionary<Type, ISlotBucket>();
        private volatile ISlotBucket[] _bucketSnapshot = EmptyBuckets;
        private long _nextOrder;

        internal int ActiveSlotCount
        {
            get
            {
                lock (_gate)
                {
                    int count = 0;
                    foreach (var kv in _buckets)
                    {
                        if (kv.Value.HasEntries) count++;
                    }
                    return count;
                }
            }
        }

        internal static FieldInfo FindCallbackField(Type rpcType, Type modelType)
        {
            if (rpcType == null || modelType == null) return null;

            FieldInfo found = null;
            FieldInfo[] fields = rpcType.GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f == null || !typeof(Delegate).IsAssignableFrom(f.FieldType)) continue;
                MethodInfo invoke = f.FieldType.GetMethod("Invoke");
                if (invoke == null) continue;
                if (invoke.ReturnType != typeof(UniTask)) continue;

                ParameterInfo[] ps = invoke.GetParameters();
                if (ps.Length != 3) continue;
                if (ps[0].ParameterType != modelType) continue;
                if (ps[1].ParameterType != typeof(int)) continue;
                if (ps[2].ParameterType != typeof(bool)) continue;

                if (found != null) return null; // 歧义，fail-safe
                found = f;
            }
            return found;
        }

        internal IDisposable RegisterObserver<TRpc, TModel>(
            Type managerType,
            Action<TModel, int, bool> observer,
            string label,
            Func<object> managerProvider)
            where TRpc : class
            where TModel : class
        {
            if (observer == null) return NoopDisposable.Instance;
            SlotBucket<TModel> bucket = GetOrCreateBucket<TRpc, TModel>(managerType, label);
            if (bucket == null) return NoopDisposable.Instance;

            long order = Interlocked.Increment(ref _nextOrder);
            var entry = new ObserverEntry<TModel>(observer, string.IsNullOrEmpty(label) ? Tag : label, order);
            bucket.AddObserver(entry);

            object mgr = SafeGetManager(managerProvider);
            if (mgr != null) bucket.EnsureInstalled(mgr);

            return new EntrySubscription(() =>
            {
                bucket.RemoveObserver(entry);
                object curMgr = SafeGetManager(managerProvider);
                if (curMgr != null && !bucket.HasEntries)
                {
                    bucket.TryRestore(curMgr);
                }
            });
        }

        internal IDisposable RegisterInterceptor<TRpc, TModel>(
            Type managerType,
            RpcCallbackInterceptor<TModel> interceptor,
            int priority,
            string label,
            Func<object> managerProvider)
            where TRpc : class
            where TModel : class
        {
            if (interceptor == null) return NoopDisposable.Instance;
            SlotBucket<TModel> bucket = GetOrCreateBucket<TRpc, TModel>(managerType, label);
            if (bucket == null) return NoopDisposable.Instance;

            long order = Interlocked.Increment(ref _nextOrder);
            var entry = new InterceptorEntry<TModel>(interceptor, priority, string.IsNullOrEmpty(label) ? Tag : label, order);
            bucket.AddInterceptor(entry);

            object mgr = SafeGetManager(managerProvider);
            if (mgr != null) bucket.EnsureInstalled(mgr);

            return new EntrySubscription(() =>
            {
                bucket.RemoveInterceptor(entry);
                object curMgr = SafeGetManager(managerProvider);
                if (curMgr != null && !bucket.HasEntries)
                {
                    bucket.TryRestore(curMgr);
                }
            });
        }

        internal void EnsureAllInstalled(object manager)
        {
            if (manager == null) return;

            ISlotBucket[] snapshot = _bucketSnapshot;
            if (snapshot.Length == 0) return;

            for (int i = 0; i < snapshot.Length; i++)
            {
                ISlotBucket bucket = snapshot[i];
                try
                {
                    if (bucket.HasEntries)
                    {
                        bucket.EnsureInstalled(manager);
                    }
                    else
                    {
                        bucket.TryRestore(manager);
                    }
                }
                catch (Exception e)
                {
                    ModCallbackGuard.ReportOnce(Tag + "/ensure/" + bucket.SlotName, e);
                }
            }
        }

        internal void Reset()
        {
            lock (_gate)
            {
                _buckets.Clear();
                _bucketSnapshot = EmptyBuckets;
            }
        }

        private SlotBucket<TModel> GetOrCreateBucket<TRpc, TModel>(Type managerType, string label)
            where TRpc : class
            where TModel : class
        {
            string tag = string.IsNullOrEmpty(label) ? Tag : label;
            Type rpcType = typeof(TRpc);

            lock (_gate)
            {
                if (_buckets.TryGetValue(rpcType, out ISlotBucket existing))
                {
                    return existing as SlotBucket<TModel>;
                }
            }

            FieldInfo rpcField = RpcGateCore.FindField(managerType, rpcType);
            if (rpcField == null)
            {
                SdkLog.Warn(tag, "未在 " + (managerType != null ? managerType.Name : "RPCMsgManager") +
                    " 上找到声明类型为 " + rpcType.Name + " 的唯一 public 字段；本次订阅不生效");
                return null;
            }

            FieldInfo cbField = FindCallbackField(rpcType, typeof(TModel));
            if (cbField == null)
            {
                SdkLog.Warn(tag, "未在 " + rpcType.Name + " 上找到匹配 (" + typeof(TModel).Name +
                    ", int, bool) -> UniTask 的唯一回调字段；本次订阅不生效");
                return null;
            }

            lock (_gate)
            {
                if (_buckets.TryGetValue(rpcType, out ISlotBucket existing))
                {
                    return existing as SlotBucket<TModel>;
                }

                var created = new SlotBucket<TModel>(rpcField.Name, rpcField, cbField);
                _buckets[rpcType] = created;
                var nextSnapshot = new ISlotBucket[_buckets.Count];
                int idx = 0;
                foreach (var kv in _buckets)
                {
                    nextSnapshot[idx++] = kv.Value;
                }
                _bucketSnapshot = nextSnapshot;
                return created;
            }
        }

        private static object SafeGetManager(Func<object> provider)
        {
            if (provider == null) return null;
            try { return provider(); }
            catch { return null; }
        }

        private interface ISlotBucket
        {
            string SlotName { get; }
            bool HasEntries { get; }
            void EnsureInstalled(object manager);
            void TryRestore(object manager);
        }

        private sealed class ObserverEntry<TModel>
        {
            internal readonly Action<TModel, int, bool> Callback;
            internal readonly string Label;
            internal readonly long Order;

            internal ObserverEntry(Action<TModel, int, bool> callback, string label, long order)
            {
                Callback = callback;
                Label = label;
                Order = order;
            }
        }

        private sealed class InterceptorEntry<TModel>
        {
            internal readonly RpcCallbackInterceptor<TModel> Callback;
            internal readonly int Priority;
            internal readonly string Label;
            internal readonly long Order;

            internal InterceptorEntry(RpcCallbackInterceptor<TModel> callback, int priority, string label, long order)
            {
                Callback = callback;
                Priority = priority;
                Label = label;
                Order = order;
            }
        }

        private sealed class SlotWrapper<TModel>
        {
            // 保留强类型原委托引用，让 RpcDelegateChain.Inspect 能穿透本包装定位游戏原回调。
            internal readonly Delegate Previous;
            private readonly Func<TModel, int, bool, UniTask> _prevInvoker;
            private readonly SlotBucket<TModel> _bucket;

            internal SlotWrapper(SlotBucket<TModel> bucket, Delegate previous)
            {
                _bucket = bucket;
                Previous = previous;
                _prevInvoker = BindInvoker(previous);
            }

            internal UniTask Invoke(TModel model, int errId, bool isDispatch)
            {
                return _bucket.Dispatch(model, errId, isDispatch, _prevInvoker);
            }

            private static Func<TModel, int, bool, UniTask> BindInvoker(Delegate previous)
            {
                if (previous == null) return null;

                Delegate[] list;
                try { list = previous.GetInvocationList(); }
                catch { list = new[] { previous }; }

                if (list == null || list.Length == 0) return null;
                if (list.Length == 1) return BindSingleInvoker(list[0]);

                var invokers = new List<Func<TModel, int, bool, UniTask>>(list.Length);
                for (int i = 0; i < list.Length; i++)
                {
                    Func<TModel, int, bool, UniTask> item = BindSingleInvoker(list[i]);
                    if (item != null) invokers.Add(item);
                }

                if (invokers.Count == 0) return null;
                if (invokers.Count == 1) return invokers[0];

                Func<TModel, int, bool, UniTask>[] arr = invokers.ToArray();
                return (m, e, d) =>
                {
                    UniTask last = UniTask.CompletedTask;
                    for (int i = 0; i < arr.Length; i++)
                    {
                        last = arr[i](m, e, d);
                    }
                    return last;
                };
            }

            /// <summary>
            /// 把单个原回调委托绑定为强类型 <see cref="Func{T1, T2, T3, TResult}"/>。
            /// 绝不能绑定到 <c>previous.GetType().GetMethod("Invoke")</c>：
            /// 在 HybridCLR 下，热更委托类型的 <c>Invoke</c> 是 <see cref="MethodImplAttributes.Runtime"/>
            /// 方法（IL 方法体为空），虽然 <c>Delegate.CreateDelegate</c> 不会在绑定时报错，
            /// 但运行期一调用就会抛出 <c>ExecutionEngineException: Method body is null</c>。
            /// 因此必须直接绑定到真实目标方法（<c>previous.Target</c> + <c>previous.Method</c>）。
            /// </summary>
            private static Func<TModel, int, bool, UniTask> BindSingleInvoker(Delegate single)
            {
                if (single == null) return null;

                // 若遇到“委托套另一个委托的 Invoke”（例如 new CustomDelegate(inner.Invoke)），先剥壳到底层真实方法。
                Delegate current = single;
                for (int hop = 0; hop < 16 && current != null; hop++)
                {
                    MethodInfo curMethod = current.Method;
                    if (!IsRuntimeDelegateInvoke(curMethod)) break;
                    if (current.Target is Delegate inner && !ReferenceEquals(inner, current))
                    {
                        Delegate[] innerList;
                        try { innerList = inner.GetInvocationList(); }
                        catch { innerList = null; }

                        if (innerList != null && innerList.Length > 1)
                        {
                            return BindInvoker(inner);
                        }
                        current = inner;
                        continue;
                    }
                    break;
                }

                MethodInfo method = current.Method;
                object target = current.Target;

                if (method != null && !IsRuntimeDelegateInvoke(method))
                {
                    try
                    {
                        Delegate created = target == null
                            ? Delegate.CreateDelegate(typeof(Func<TModel, int, bool, UniTask>), method, false)
                            : Delegate.CreateDelegate(typeof(Func<TModel, int, bool, UniTask>), target, method, false);
                        if (created is Func<TModel, int, bool, UniTask> bound)
                        {
                            return bound;
                        }
                    }
                    catch
                    {
                    }

                    bool closedStatic = method.IsStatic && target != null;
                    return (m, e, d) =>
                    {
                        object[] args = closedStatic
                            ? new object[] { target, m, e, d }
                            : new object[] { m, e, d };
                        try
                        {
                            object res = method.Invoke(closedStatic ? null : target, args);
                            return res is UniTask ut ? ut : UniTask.CompletedTask;
                        }
                        catch (TargetInvocationException tie) when (tie.InnerException != null)
                        {
                            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
                            return UniTask.CompletedTask;
                        }
                    };
                }

                Delegate captured = current;
                return (m, e, d) =>
                {
                    object res = captured.DynamicInvoke(m, e, d);
                    return res is UniTask ut ? ut : UniTask.CompletedTask;
                };
            }

            private static bool IsRuntimeDelegateInvoke(MethodInfo method)
            {
                if (method == null) return true;
                if ((method.GetMethodImplementationFlags() & MethodImplAttributes.Runtime) != 0)
                {
                    return true;
                }
                return method.DeclaringType != null
                    && typeof(Delegate).IsAssignableFrom(method.DeclaringType)
                    && string.Equals(method.Name, "Invoke", StringComparison.Ordinal);
            }
        }

        private sealed class SlotBucket<TModel> : ISlotBucket
        {
            private static readonly MethodInfo WrapperInvokeMethod =
                typeof(SlotWrapper<TModel>).GetMethod(nameof(SlotWrapper<TModel>.Invoke), BindingFlags.Instance | BindingFlags.NonPublic);

            private readonly object _lock = new object();
            private readonly FieldInfo _rpcField;
            private readonly FieldInfo _cbField;
            private readonly List<ObserverEntry<TModel>> _observers = new List<ObserverEntry<TModel>>();
            private readonly List<InterceptorEntry<TModel>> _interceptors = new List<InterceptorEntry<TModel>>();

            private ObserverEntry<TModel>[] _observerSnapshot = new ObserverEntry<TModel>[0];
            private InterceptorEntry<TModel>[] _interceptorSnapshot = new InterceptorEntry<TModel>[0];

            private object _installedRpcObj;
            private Delegate _installedDelegate;
            private Delegate _previousDelegate;
            private Delegate _lastSeenDelegate;

            public string SlotName { get; }

            public bool HasEntries
            {
                get
                {
                    lock (_lock)
                    {
                        return _observers.Count > 0 || _interceptors.Count > 0;
                    }
                }
            }

            internal SlotBucket(string slotName, FieldInfo rpcField, FieldInfo cbField)
            {
                SlotName = slotName;
                _rpcField = rpcField;
                _cbField = cbField;
            }

            internal void AddObserver(ObserverEntry<TModel> entry)
            {
                lock (_lock)
                {
                    _observers.Add(entry);
                    _observerSnapshot = _observers.ToArray();
                }
            }

            internal void RemoveObserver(ObserverEntry<TModel> entry)
            {
                lock (_lock)
                {
                    if (_observers.Remove(entry))
                    {
                        _observerSnapshot = _observers.ToArray();
                    }
                }
            }

            internal void AddInterceptor(InterceptorEntry<TModel> entry)
            {
                lock (_lock)
                {
                    _interceptors.Add(entry);
                    _interceptors.Sort((a, b) =>
                    {
                        int cmp = a.Priority.CompareTo(b.Priority);
                        return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
                    });
                    _interceptorSnapshot = _interceptors.ToArray();
                }
            }

            internal void RemoveInterceptor(InterceptorEntry<TModel> entry)
            {
                lock (_lock)
                {
                    if (_interceptors.Remove(entry))
                    {
                        _interceptorSnapshot = _interceptors.ToArray();
                    }
                }
            }

            public void EnsureInstalled(object manager)
            {
                if (manager == null) return;
                object rpcObj = _rpcField.GetValue(manager);
                if (rpcObj == null) return;

                lock (_lock)
                {
                    if (_observers.Count == 0 && _interceptors.Count == 0) return;

                    Delegate current = _cbField.GetValue(rpcObj) as Delegate;

                    if (_installedDelegate != null && ReferenceEquals(_installedRpcObj, rpcObj))
                    {
                        if (ReferenceEquals(current, _installedDelegate)
                            || (_lastSeenDelegate != null && ReferenceEquals(current, _lastSeenDelegate)))
                        {
                            return;
                        }

                        if (current != null && RpcDelegateChain.Contains(current, _installedDelegate))
                        {
                            // 其他模组把自己的包装套在了我们外层，本槽位仍在调用链中，绝不抢回。
                            _lastSeenDelegate = current;
                            return;
                        }
                    }

                    // 只有有拦截器时允许在槽位为 null 时抢先安装（例如进对局前拦截 RoundStartS2C）；
                    // 纯只读观察者在槽位未就绪时不占位，避免无谓写空壳。
                    if (current == null && _interceptors.Count == 0) return;

                    var wrapper = new SlotWrapper<TModel>(this, current);
                    Delegate created = Delegate.CreateDelegate(_cbField.FieldType, wrapper, WrapperInvokeMethod, false);
                    if (created == null)
                    {
                        SdkLog.Warn(Tag, "无法为 " + SlotName + " 创建委托包装: " + _cbField.FieldType.Name);
                        return;
                    }

                    _cbField.SetValue(rpcObj, created);
                    _installedRpcObj = rpcObj;
                    _installedDelegate = created;
                    _previousDelegate = current;
                    _lastSeenDelegate = created;
                }
            }

            public void TryRestore(object manager)
            {
                lock (_lock)
                {
                    if (_installedDelegate == null) return;

                    object rpcObj = _installedRpcObj;
                    if (rpcObj == null && manager != null)
                    {
                        try { rpcObj = _rpcField.GetValue(manager); }
                        catch { rpcObj = null; }
                    }

                    if (rpcObj != null)
                    {
                        try
                        {
                            Delegate current = _cbField.GetValue(rpcObj) as Delegate;
                            if (ReferenceEquals(current, _installedDelegate))
                            {
                                _cbField.SetValue(rpcObj, _previousDelegate);
                            }
                        }
                        catch
                        {
                        }
                    }

                    _installedRpcObj = null;
                    _installedDelegate = null;
                    _previousDelegate = null;
                    _lastSeenDelegate = null;
                }
            }

            internal UniTask Dispatch(
                TModel model,
                int errId,
                bool isDispatch,
                Func<TModel, int, bool, UniTask> prevInvoker)
            {
                ObserverEntry<TModel>[] observers = _observerSnapshot;
                InterceptorEntry<TModel>[] interceptors = _interceptorSnapshot;

                if (interceptors.Length == 0)
                {
                    InvokeObservers(observers, model, errId, isDispatch);
                    return prevInvoker != null ? prevInvoker(model, errId, isDispatch) : UniTask.CompletedTask;
                }

                RpcCallbackContext<TModel> ctx = null;
                ctx = new RpcCallbackContext<TModel>(
                    model,
                    errId,
                    isDispatch,
                    () => InvokeObservers(observers, ctx.Model, ctx.ErrorId, ctx.IsDispatch));
                return ExecuteInterceptorAt(0, interceptors, ctx, prevInvoker);
            }

            private static UniTask ExecuteInterceptorAt(
                int index,
                InterceptorEntry<TModel>[] interceptors,
                RpcCallbackContext<TModel> ctx,
                Func<TModel, int, bool, UniTask> prevInvoker)
            {
                if (index >= interceptors.Length)
                {
                    ctx.NotifyObservers();
                    if (ctx.OriginalSuppressed)
                    {
                        return UniTask.CompletedTask;
                    }
                    return prevInvoker != null
                        ? prevInvoker(ctx.Model, ctx.ErrorId, ctx.IsDispatch)
                        : UniTask.CompletedTask;
                }

                return RunSingleInterceptorAsync(index, interceptors, ctx, prevInvoker);
            }

            private static async UniTask RunSingleInterceptorAsync(
                int index,
                InterceptorEntry<TModel>[] interceptors,
                RpcCallbackContext<TModel> ctx,
                Func<TModel, int, bool, UniTask> prevInvoker)
            {
                InterceptorEntry<TModel> entry = interceptors[index];
                bool nextCalled = false;

                Func<UniTask> next = () =>
                {
                    if (nextCalled) return UniTask.CompletedTask;
                    nextCalled = true;
                    return ExecuteInterceptorAt(index + 1, interceptors, ctx, prevInvoker);
                };

                try
                {
                    await entry.Callback(ctx, next);
                }
                catch (Exception e)
                {
                    ModCallbackGuard.ReportOnce(entry.Label + "/intercept", e);
                    if (!nextCalled)
                    {
                        await next();
                    }
                }
            }

            private static void InvokeObservers(
                ObserverEntry<TModel>[] observers,
                TModel model,
                int errId,
                bool isDispatch)
            {
                for (int i = 0; i < observers.Length; i++)
                {
                    ObserverEntry<TModel> obs = observers[i];
                    ModCallbackGuard.Run(obs.Label, () => obs.Callback(model, errId, isDispatch));
                }
            }
        }

        private sealed class EntrySubscription : IDisposable
        {
            private Action _onDispose;

            internal EntrySubscription(Action onDispose)
            {
                _onDispose = onDispose;
            }

            public void Dispose()
            {
                Action action = Interlocked.Exchange(ref _onDispose, null);
                if (action != null)
                {
                    try { action(); }
                    catch { }
                }
            }
        }

        private sealed class NoopDisposable : IDisposable
        {
            internal static readonly NoopDisposable Instance = new NoopDisposable();
            public void Dispose() { }
        }
    }
}
