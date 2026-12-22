using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace CesiumLoader.SDK.Networking
{
    /// <summary>RPC 回调槽位冲突类型。</summary>
    public enum RpcConflictKind
    {
        /// <summary>委托/闭包链存在闭环（例如两个模组互相包装形成 A → B → A），触发回调必将栈溢出。</summary>
        Cycle = 1,

        /// <summary>委托/闭包链嵌套深度达到警戒阈值（典型原因：两个模组轮询抢占同一槽位持续套娃）。</summary>
        ExcessiveDepth = 2,
    }

    /// <summary>
    /// <see cref="RpcCallbackGuard"/> 检出槽位冲突时的诊断事件载荷。
    /// </summary>
    public sealed class RpcConflictEventArgs : EventArgs
    {
        /// <summary>发生冲突的 RPC 槽位名（例如 <c>RoundStartS2C</c>）。</summary>
        public string SlotName { get; internal set; }

        /// <summary>回调字段名（例如 <c>OnRoundStartS2CServerCallBackAsync</c>）。</summary>
        public string CallbackFieldName { get; internal set; }

        /// <summary>冲突类型（闭环或嵌套过深）。</summary>
        public RpcConflictKind Kind { get; internal set; }

        /// <summary>检测到的委托链最大深度。</summary>
        public int Depth { get; internal set; }

        /// <summary>涉及冲突的模组程序集名。</summary>
        public IReadOnlyList<string> ConflictingAssemblies { get; internal set; }

        /// <summary>参与成环的节点描述（非闭环时为空）。</summary>
        public IReadOnlyList<string> CycleParticipants { get; internal set; }

        /// <summary>是否已自动将该槽位回退到游戏原版回调以防止栈溢出闪退。</summary>
        public bool Repaired { get; internal set; }

        /// <summary>本次修复/处置说明。</summary>
        public string RepairSummary { get; internal set; }

        /// <summary>检测时间（UTC）。</summary>
        public DateTime DetectedAtUtc { get; internal set; }
    }

    /// <summary>
    /// <see cref="RpcCallbackGuard"/> 的纯托管巡检与熔断内核（不引用任何游戏类型，便于离线单元测试）。
    /// </summary>
    internal sealed class RpcCallbackGuardCore
    {
        private const string CallbackFieldSuffix = "ServerCallBackAsync";
        private const int MaxRecentConflicts = 32;

        internal sealed class SlotDescriptor
        {
            internal readonly string SlotName;
            internal readonly FieldInfo RpcField;
            internal readonly FieldInfo CallbackField;

            internal SlotDescriptor(string slotName, FieldInfo rpcField, FieldInfo callbackField)
            {
                SlotName = slotName;
                RpcField = rpcField;
                CallbackField = callbackField;
            }
        }

        private sealed class SlotRuntimeState
        {
            internal object LastRpcObject;
            internal Delegate LastKnownGameHandler;
            internal int RepairCount;
        }

        private static readonly object DescriptorCacheLock = new object();
        private static readonly Dictionary<Type, SlotDescriptor[]> DescriptorCache = new Dictionary<Type, SlotDescriptor[]>();

        private readonly object _gate = new object();
        private object _lastManager;
        private SlotRuntimeState[] _slotStates;
        private RpcDelegateChain.FastInspectState _fastInspectScratch = new RpcDelegateChain.FastInspectState();
        private readonly HashSet<string> _reportedSignatures = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<RpcConflictEventArgs> _recentConflicts = new List<RpcConflictEventArgs>();

        internal IReadOnlyList<RpcConflictEventArgs> RecentConflicts
        {
            get
            {
                lock (_gate)
                {
                    return _recentConflicts.ToArray();
                }
            }
        }

        internal static SlotDescriptor[] DiscoverSlots(Type managerType)
        {
            if (managerType == null) return new SlotDescriptor[0];

            lock (DescriptorCacheLock)
            {
                if (DescriptorCache.TryGetValue(managerType, out SlotDescriptor[] cached))
                {
                    return cached;
                }
            }

            var list = new List<SlotDescriptor>(64);
            try
            {
                FieldInfo[] rpcFields = managerType.GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < rpcFields.Length; i++)
                {
                    FieldInfo rf = rpcFields[i];
                    if (rf == null || rf.FieldType == null || rf.FieldType.IsPrimitive || rf.FieldType == typeof(string))
                    {
                        continue;
                    }

                    FieldInfo cbField = FindCallbackField(rf.FieldType);
                    if (cbField != null)
                    {
                        list.Add(new SlotDescriptor(rf.Name, rf, cbField));
                    }
                }
            }
            catch (Exception)
            {
            }

            SlotDescriptor[] result = list.ToArray();
            lock (DescriptorCacheLock)
            {
                DescriptorCache[managerType] = result;
            }
            return result;
        }

        internal static FieldInfo FindCallbackField(Type rpcType)
        {
            if (rpcType == null) return null;
            try
            {
                FieldInfo[] fields = rpcType.GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo f = fields[i];
                    if (f == null) continue;
                    if (typeof(Delegate).IsAssignableFrom(f.FieldType)
                        && f.Name != null
                        && f.Name.EndsWith(CallbackFieldSuffix, StringComparison.Ordinal))
                    {
                        return f;
                    }
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        /// <summary>
        /// 扫描 <paramref name="rpcManager"/> 上所有下行 RPC 回调槽位；
        /// 检出闭环或嵌套深度超限时按配置自动恢复为最近一次已知的游戏原版处理器。
        /// 返回本次扫描检出的冲突条数。
        /// </summary>
        internal int ScanManager(
            object rpcManager,
            Assembly gameAssembly,
            int maxSafeDepth,
            bool autoBreakCycles,
            Action<RpcConflictEventArgs, bool> onConflict)
        {
            if (rpcManager == null) return 0;
            if (maxSafeDepth < 4) maxSafeDepth = 4;

            SlotDescriptor[] slots = DiscoverSlots(rpcManager.GetType());
            if (slots.Length == 0) return 0;

            SlotRuntimeState[] states = EnsureStates(rpcManager, slots.Length);
            RpcDelegateChain.FastInspectState scratch = Interlocked.Exchange(ref _fastInspectScratch, null)
                ?? new RpcDelegateChain.FastInspectState();
            int conflictsFound = 0;

            try
            {
                for (int i = 0; i < slots.Length; i++)
                {
                    SlotDescriptor desc = slots[i];
                    object rpcObj;
                    Delegate current;
                    try
                    {
                        rpcObj = desc.RpcField.GetValue(rpcManager);
                        if (rpcObj == null) continue;
                        current = desc.CallbackField.GetValue(rpcObj) as Delegate;
                    }
                    catch
                    {
                        continue;
                    }

                    SlotRuntimeState st = states[i];
                    if (!ReferenceEquals(st.LastRpcObject, rpcObj))
                    {
                        st.LastRpcObject = rpcObj;
                        st.LastKnownGameHandler = null;
                        st.RepairCount = 0;
                    }

                    if (current == null) continue;

                    // 快路径：槽位直接就是游戏原版回调，记录后跳过反射遍历
                    if (RpcDelegateChain.IsGameDelegate(current, gameAssembly))
                    {
                        st.LastKnownGameHandler = current;
                        continue;
                    }

                    // 轻量零分配巡检：完整遍历委托/闭包图（保留 2 跳可变字段闭环检测），
                    // 仅在检出闭环或超深时才构造详细诊断报告。
                    RpcDelegateChain.InspectFast(
                        current,
                        gameAssembly,
                        maxSafeDepth + 8,
                        scratch,
                        out bool fastHasCycle,
                        out int fastDepth,
                        out Delegate fastInnermostGame);
                    bool fastTooDeep = fastDepth >= maxSafeDepth;

                    if (!fastHasCycle && !fastTooDeep)
                    {
                        if (fastInnermostGame != null)
                        {
                            st.LastKnownGameHandler = fastInnermostGame;
                        }
                        continue;
                    }

                    RpcDelegateChainReport report = RpcDelegateChain.Inspect(current, gameAssembly, maxSafeDepth + 8);
                    bool hasCycle = fastHasCycle || report.HasCycle;
                    int observedDepth = Math.Max(fastDepth, report.Depth);

                    conflictsFound++;

                    Delegate fallback = report.InnermostGameHandler ?? fastInnermostGame ?? st.LastKnownGameHandler;
                    bool repaired = false;
                    string repairSummary;

                    if (autoBreakCycles && fallback != null)
                    {
                        try
                        {
                            desc.CallbackField.SetValue(rpcObj, fallback);
                            st.RepairCount++;
                            repaired = true;
                            repairSummary = "已自动将该槽位回退为原版游戏处理器以防止栈溢出闪退（累计熔断 " + st.RepairCount + " 次）";
                        }
                        catch (Exception e)
                        {
                            repairSummary = "尝试自动熔断失败: " + e.Message;
                        }
                    }
                    else if (!autoBreakCycles)
                    {
                        repairSummary = "自动熔断已关闭，仅告警未改写槽位";
                    }
                    else
                    {
                        repairSummary = "未缓存到原版游戏处理器，无法安全回退槽位";
                    }

                    RpcConflictKind kind = hasCycle ? RpcConflictKind.Cycle : RpcConflictKind.ExcessiveDepth;
                    IReadOnlyList<string> assemblies = hasCycle && report.CycleAssemblies.Count > 0
                        ? report.CycleAssemblies
                        : (report.ModAssemblies.Count > 0 ? report.ModAssemblies : report.Assemblies);

                    var args = new RpcConflictEventArgs
                    {
                        SlotName = desc.SlotName,
                        CallbackFieldName = desc.CallbackField.Name,
                        Kind = kind,
                        Depth = observedDepth,
                        ConflictingAssemblies = assemblies,
                        CycleParticipants = report.CycleParticipants,
                        Repaired = repaired,
                        RepairSummary = repairSummary,
                        DetectedAtUtc = DateTime.UtcNow,
                    };

                    string sig = desc.SlotName + "|" + (int)kind + "|" + string.Join(",", assemblies);
                    bool isFirstOccurrence;
                    lock (_gate)
                    {
                        isFirstOccurrence = _reportedSignatures.Add(sig);
                        if (isFirstOccurrence || _recentConflicts.Count == 0)
                        {
                            if (_recentConflicts.Count >= MaxRecentConflicts)
                            {
                                _recentConflicts.RemoveAt(0);
                            }
                            _recentConflicts.Add(args);
                        }
                    }

                    try { onConflict?.Invoke(args, isFirstOccurrence); }
                    catch { }
                }
            }
            finally
            {
                Interlocked.CompareExchange(ref _fastInspectScratch, scratch, null);
            }

            return conflictsFound;
        }

        private SlotRuntimeState[] EnsureStates(object rpcManager, int slotCount)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_lastManager, rpcManager) || _slotStates == null || _slotStates.Length != slotCount)
                {
                    _lastManager = rpcManager;
                    _slotStates = new SlotRuntimeState[slotCount];
                    for (int i = 0; i < slotCount; i++)
                    {
                        _slotStates[i] = new SlotRuntimeState();
                    }
                    _reportedSignatures.Clear();
                }
                return _slotStates;
            }
        }

        internal void Reset()
        {
            lock (_gate)
            {
                _lastManager = null;
                _slotStates = null;
                _reportedSignatures.Clear();
                _recentConflicts.Clear();
            }
        }
    }
}
