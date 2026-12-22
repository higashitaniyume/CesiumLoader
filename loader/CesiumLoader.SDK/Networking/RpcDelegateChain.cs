using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CesiumLoader.SDK.Networking
{
    /// <summary>
    /// 单个 RPC 回调委托链的检查报告（由 <see cref="RpcDelegateChain.Inspect"/> 生成）。
    /// </summary>
    public sealed class RpcDelegateChainReport
    {
        /// <summary>是否检测到闭环（如 A → B → A 的直接或间接递归包装）。</summary>
        public bool HasCycle { get; internal set; }

        /// <summary>沿委托/闭包链测得的最大嵌套深度（原版单回调为 1）。</summary>
        public int Depth { get; internal set; }

        /// <summary>链上按外到内顺序出现的全部程序集名（去重，排除系统程序集）。</summary>
        public IReadOnlyList<string> Assemblies { get; internal set; }

        /// <summary>链上参与包装的模组程序集名（去重，排除游戏本体与系统程序集）。</summary>
        public IReadOnlyList<string> ModAssemblies { get; internal set; }

        /// <summary>检测到闭环时，参与成环的节点描述（如 <c>WatchProbe:WatchProbeController.OnRoundStartS2C</c>）。</summary>
        public IReadOnlyList<string> CycleParticipants { get; internal set; }

        /// <summary>检测到闭环时，参与成环的模组程序集名（去重）。</summary>
        public IReadOnlyList<string> CycleAssemblies { get; internal set; }

        /// <summary>链上找到的最内层游戏本体回调（若原回调被环截断丢失则为 null）。</summary>
        public Delegate InnermostGameHandler { get; internal set; }
    }

    /// <summary>
    /// RPC 回调委托链与闭包链分析工具（纯托管逻辑，不引用任何游戏类型，可在离线测试与 HybridCLR 中安全运行）。
    ///
    /// <para>
    /// 游戏里所有 <c>*S2CRPC.On*ServerCallBackAsync</c> 都是单个 <c>public</c> 委托字段。
    /// 当多个模组用匿名闭包层层包裹同一个槽位时，常规的 <c>ReferenceEquals</c> 或
    /// <c>GetInvocationList()</c> 只能看到最外层闭包，无法判断内层是否已包含自己或已成环。
    /// 本工具通过缓存类型的委托字段反射元数据，低开销地遍历多播列表与同类型委托捕获字段，提供：
    /// </para>
    /// <list type="bullet">
    ///   <item><see cref="Contains"/>：判断目标委托是否已位于某条包装链内（防止重复套娃与抢占）。</item>
    ///   <item><see cref="Inspect"/>：检测闭环与异常嵌套深度，并定位冲突模组与最内层游戏原回调。</item>
    /// </list>
    /// </summary>
    public static class RpcDelegateChain
    {
        private const int DefaultMaxDepth = 16;
        private const int MaxVisitedNodes = 256;

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<Type, FieldInfo[]> DelegateFieldsCache = new Dictionary<Type, FieldInfo[]>();
        private static readonly Dictionary<Type, bool> ClosureTypeCache = new Dictionary<Type, bool>();
        private static readonly Dictionary<Assembly, string> AssemblyShortNameCache = new Dictionary<Assembly, string>();
        private static readonly FieldInfo[] EmptyFields = new FieldInfo[0];
        private static readonly string[] EmptyStrings = new string[0];

        /// <summary>
        /// 判断 <paramref name="root"/>（含其多播列表及闭包捕获字段）中是否已包含 <paramref name="sought"/>。
        /// 遇到闭环时自动终止，不会栈溢出。
        /// </summary>
        public static bool Contains(Delegate root, Delegate sought, int maxDepth = DefaultMaxDepth)
        {
            if (root == null || sought == null) return false;
            if (ReferenceEquals(root, sought) || DelegatesEqual(root, sought)) return true;
            if (maxDepth < 1) maxDepth = 1;

            Type expectedType = sought.GetType();
            var visited = new List<object>(16);
            int budget = MaxVisitedNodes;
            return ContainsCore(root, sought, expectedType, 0, maxDepth, visited, ref budget);
        }

        /// <summary>
        /// 判断一个委托是否属于游戏本体（<c>AstralParty.Runtime</c> 或 <c>GameLogic</c>/<c>Core.</c>/<c>UI.</c> 命名空间）。
        /// </summary>
        public static bool IsGameDelegate(Delegate del, Assembly gameAssembly = null)
        {
            if (del == null) return false;
            MethodInfo method = del.Method;
            Type decl = method != null ? method.DeclaringType : null;
            if (decl == null) return false;

            if (gameAssembly != null)
            {
                return ReferenceEquals(decl.Assembly, gameAssembly);
            }

            string asmName = GetAssemblyShortName(decl.Assembly);
            if (string.Equals(asmName, "AstralParty.Runtime", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string ns = decl.Namespace ?? "";
            return ns == "GameLogic"
                || ns.StartsWith("GameLogic.", StringComparison.Ordinal)
                || ns.StartsWith("Core.", StringComparison.Ordinal)
                || ns == "Core"
                || ns.StartsWith("UI.", StringComparison.Ordinal)
                || ns == "UI";
        }

        /// <summary>
        /// 遍历委托及其闭包捕获链，检测闭环、最大深度、参与程序集以及最内层游戏回调。
        /// </summary>
        public static RpcDelegateChainReport Inspect(Delegate root, Assembly gameAssembly = null, int maxDepth = 32)
        {
            if (root == null)
            {
                return new RpcDelegateChainReport
                {
                    HasCycle = false,
                    Depth = 0,
                    Assemblies = EmptyStrings,
                    ModAssemblies = EmptyStrings,
                    CycleParticipants = EmptyStrings,
                    CycleAssemblies = EmptyStrings,
                    InnermostGameHandler = null,
                };
            }

            if (maxDepth < 2) maxDepth = 2;

            var state = new InspectState(root.GetType(), gameAssembly, maxDepth);
            InspectCore(root, 1, state);

            return new RpcDelegateChainReport
            {
                HasCycle = state.HasCycle,
                Depth = state.MaxObservedDepth,
                Assemblies = state.Assemblies.Count > 0 ? state.Assemblies : (IReadOnlyList<string>)EmptyStrings,
                ModAssemblies = state.ModAssemblies.Count > 0 ? state.ModAssemblies : (IReadOnlyList<string>)EmptyStrings,
                CycleParticipants = state.CycleParticipants.Count > 0 ? state.CycleParticipants : (IReadOnlyList<string>)EmptyStrings,
                CycleAssemblies = state.CycleAssemblies.Count > 0 ? state.CycleAssemblies : (IReadOnlyList<string>)EmptyStrings,
                InnermostGameHandler = state.InnermostGameHandler,
            };
        }

        /// <summary>
        /// 供 <see cref="RpcCallbackGuardCore"/> 周期性巡检复用的轻量遍历上下文，
        /// 在健康槽位（无环且未超深）上避免每次巡检分配报告与 5 个集合，同时保持与 <see cref="Inspect"/> 完全一致的闭环检测语义。
        /// </summary>
        internal sealed class FastInspectState
        {
            internal readonly List<Delegate> ActiveStack = new List<Delegate>(16);
            internal Type RootDelegateType;
            internal Assembly GameAssembly;
            internal int MaxDepth;
            internal bool HasCycle;
            internal int MaxObservedDepth;
            internal int InnermostGameDepth;
            internal Delegate InnermostGameHandler;
            internal int NodeBudget;

            internal void Reset(Type rootDelegateType, Assembly gameAssembly, int maxDepth)
            {
                ActiveStack.Clear();
                RootDelegateType = rootDelegateType;
                GameAssembly = gameAssembly;
                MaxDepth = maxDepth;
                HasCycle = false;
                MaxObservedDepth = 0;
                InnermostGameDepth = 0;
                InnermostGameHandler = null;
                NodeBudget = MaxVisitedNodes;
            }

            internal void ClearReferences()
            {
                ActiveStack.Clear();
                RootDelegateType = null;
                GameAssembly = null;
                InnermostGameHandler = null;
            }
        }

        /// <summary>
        /// 轻量巡检入口：执行与 <see cref="Inspect"/> 完全一致的委托/闭包图遍历与闭环/深度判定，
        /// 但跳过程序集名列表与节点描述字符串构造，且复用 <paramref name="scratch"/> 消除常态巡检堆分配。
        /// </summary>
        internal static void InspectFast(
            Delegate root,
            Assembly gameAssembly,
            int maxDepth,
            FastInspectState scratch,
            out bool hasCycle,
            out int observedDepth,
            out Delegate innermostGameHandler)
        {
            if (root == null)
            {
                hasCycle = false;
                observedDepth = 0;
                innermostGameHandler = null;
                return;
            }

            if (maxDepth < 2) maxDepth = 2;
            FastInspectState state = scratch ?? new FastInspectState();
            state.Reset(root.GetType(), gameAssembly, maxDepth);
            try
            {
                InspectFastCore(root, 1, state);
                hasCycle = state.HasCycle;
                observedDepth = state.MaxObservedDepth;
                innermostGameHandler = state.InnermostGameHandler;
            }
            finally
            {
                state.ClearReferences();
            }
        }

        private static void InspectFastCore(Delegate current, int depth, FastInspectState state)
        {
            if (current == null || state.NodeBudget <= 0 || state.HasCycle) return;

            if (IndexOfDelegate(state.ActiveStack, current) >= 0)
            {
                state.HasCycle = true;
                return;
            }

            if (depth > state.MaxObservedDepth)
            {
                state.MaxObservedDepth = depth;
            }

            if (depth > state.MaxDepth) return;

            state.NodeBudget--;
            state.ActiveStack.Add(current);
            try
            {
                Delegate[] list;
                try { list = current.GetInvocationList(); }
                catch { list = new[] { current }; }

                if (list == null || list.Length == 0) return;

                for (int i = 0; i < list.Length && state.NodeBudget > 0 && !state.HasCycle; i++)
                {
                    Delegate item = list[i];
                    if (item == null) continue;

                    if (!ReferenceEquals(item, current) && IndexOfDelegate(state.ActiveStack, item) >= 0)
                    {
                        state.HasCycle = true;
                        return;
                    }

                    if (IsGameDelegate(item, state.GameAssembly))
                    {
                        if (depth >= state.InnermostGameDepth)
                        {
                            state.InnermostGameDepth = depth;
                            state.InnermostGameHandler = item;
                        }
                        continue;
                    }

                    object target = item.Target;
                    if (target == null) continue;

                    Type targetType = target.GetType();
                    bool isClosure = IsCompilerGeneratedClosure(targetType);
                    FieldInfo[] fields = GetDelegateCandidateFields(targetType);

                    for (int j = 0; j < fields.Length && state.NodeBudget > 0 && !state.HasCycle; j++)
                    {
                        object value;
                        try { value = fields[j].GetValue(target); }
                        catch { continue; }

                        if (!(value is Delegate nested)) continue;
                        if (nested.GetType() != state.RootDelegateType) continue;

                        if (!isClosure && (ReferenceEquals(nested, item) || DelegatesEqual(nested, item)))
                        {
                            continue;
                        }

                        InspectFastCore(nested, depth + 1, state);
                    }
                }
            }
            finally
            {
                state.ActiveStack.RemoveAt(state.ActiveStack.Count - 1);
            }
        }

        private sealed class InspectState
        {
            internal readonly Type RootDelegateType;
            internal readonly Assembly GameAssembly;
            internal readonly int MaxDepth;
            internal readonly List<Delegate> ActiveStack = new List<Delegate>(16);
            internal readonly List<string> Assemblies = new List<string>(8);
            internal readonly List<string> ModAssemblies = new List<string>(8);
            internal readonly List<string> CycleParticipants = new List<string>(8);
            internal readonly List<string> CycleAssemblies = new List<string>(4);
            internal bool HasCycle;
            internal int MaxObservedDepth;
            internal int InnermostGameDepth;
            internal Delegate InnermostGameHandler;
            internal int NodeBudget = MaxVisitedNodes;

            internal InspectState(Type rootDelegateType, Assembly gameAssembly, int maxDepth)
            {
                RootDelegateType = rootDelegateType;
                GameAssembly = gameAssembly;
                MaxDepth = maxDepth;
            }
        }

        private static bool ContainsCore(
            Delegate current,
            Delegate sought,
            Type expectedType,
            int depth,
            int maxDepth,
            List<object> visited,
            ref int budget)
        {
            if (current == null || budget <= 0) return false;
            if (ReferenceEquals(current, sought) || DelegatesEqual(current, sought)) return true;
            if (depth >= maxDepth || RefContains(visited, current)) return false;

            visited.Add(current);
            budget--;

            try
            {
                Delegate[] list = current.GetInvocationList();
                if (list == null) return false;

                for (int i = 0; i < list.Length && budget > 0; i++)
                {
                    Delegate item = list[i];
                    if (item == null) continue;
                    if (ReferenceEquals(item, sought) || DelegatesEqual(item, sought)) return true;

                    object target = item.Target;
                    if (target == null || RefContains(visited, target)) continue;
                    visited.Add(target);

                    FieldInfo[] fields = GetDelegateCandidateFields(target.GetType());
                    for (int j = 0; j < fields.Length && budget > 0; j++)
                    {
                        object value = fields[j].GetValue(target);
                        if (value is Delegate nested
                            && nested.GetType() == expectedType
                            && ContainsCore(nested, sought, expectedType, depth + 1, maxDepth, visited, ref budget))
                        {
                            return true;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            return false;
        }

        private static void InspectCore(Delegate current, int depth, InspectState state)
        {
            if (current == null || state.NodeBudget <= 0) return;

            int cycleIdx = IndexOfDelegate(state.ActiveStack, current);
            if (cycleIdx >= 0)
            {
                RecordCycle(state, cycleIdx);
                return;
            }

            if (depth > state.MaxObservedDepth)
            {
                state.MaxObservedDepth = depth;
            }

            if (depth > state.MaxDepth) return;

            state.NodeBudget--;
            state.ActiveStack.Add(current);
            try
            {
                Delegate[] list;
                try { list = current.GetInvocationList(); }
                catch { list = new[] { current }; }

                if (list == null || list.Length == 0) return;

                for (int i = 0; i < list.Length && state.NodeBudget > 0; i++)
                {
                    Delegate item = list[i];
                    if (item == null) continue;

                    if (!ReferenceEquals(item, current))
                    {
                        int itemCycleIdx = IndexOfDelegate(state.ActiveStack, item);
                        if (itemCycleIdx >= 0)
                        {
                            RecordCycle(state, itemCycleIdx);
                            continue;
                        }
                    }

                    RecordAssembly(item, state);

                    if (IsGameDelegate(item, state.GameAssembly))
                    {
                        if (depth >= state.InnermostGameDepth)
                        {
                            state.InnermostGameDepth = depth;
                            state.InnermostGameHandler = item;
                        }
                        continue;
                    }

                    object target = item.Target;
                    if (target == null) continue;

                    Type targetType = target.GetType();
                    bool isClosure = IsCompilerGeneratedClosure(targetType);
                    FieldInfo[] fields = GetDelegateCandidateFields(targetType);

                    for (int j = 0; j < fields.Length && state.NodeBudget > 0; j++)
                    {
                        object value;
                        try { value = fields[j].GetValue(target); }
                        catch { continue; }

                        if (!(value is Delegate nested)) continue;

                        // 只沿与当前 RPC 槽位同类型的委托链向下走，避免把控制器上的其他 RPC 委托或 UI 回调混进来。
                        if (nested.GetType() != state.RootDelegateType) continue;

                        // 非闭包实例类（例如 ModBase 子类）通常会把自身方法委托存在 _our* 字段里用于判等比较，
                        // 跳过对自身的 1 跳引用以免误报；而 2 跳及以上（A -> B -> A）或闭包自引用仍会准确检出。
                        if (!isClosure && (ReferenceEquals(nested, item) || DelegatesEqual(nested, item)))
                        {
                            continue;
                        }

                        InspectCore(nested, depth + 1, state);
                    }
                }
            }
            finally
            {
                state.ActiveStack.RemoveAt(state.ActiveStack.Count - 1);
            }
        }

        private static void RecordCycle(InspectState state, int startIdx)
        {
            state.HasCycle = true;
            for (int i = startIdx; i < state.ActiveStack.Count; i++)
            {
                Delegate d = state.ActiveStack[i];
                AddUnique(state.CycleParticipants, DescribeDelegate(d));

                string asmName = GetDelegateAssemblyName(d);
                if (!string.IsNullOrEmpty(asmName) && !IsSystemAssembly(asmName))
                {
                    AddUnique(state.CycleAssemblies, asmName);
                }
            }
        }

        private static void RecordAssembly(Delegate item, InspectState state)
        {
            string asmName = GetDelegateAssemblyName(item);
            if (string.IsNullOrEmpty(asmName) || IsSystemAssembly(asmName)) return;

            AddUnique(state.Assemblies, asmName);
            if (!IsGameDelegate(item, state.GameAssembly)
                && !string.Equals(asmName, "CesiumLoader.SDK", StringComparison.OrdinalIgnoreCase))
            {
                AddUnique(state.ModAssemblies, asmName);
            }
        }

        internal static bool IsCompilerGeneratedClosure(Type type)
        {
            if (type == null) return false;
            lock (CacheLock)
            {
                if (ClosureTypeCache.TryGetValue(type, out bool cached)) return cached;
            }

            bool result = false;
            try
            {
                string name = type.Name ?? "";
                if (name.IndexOf("DisplayClass", StringComparison.Ordinal) >= 0)
                {
                    result = true;
                }
                else if (type.IsDefined(typeof(CompilerGeneratedAttribute), false))
                {
                    result = true;
                }
            }
            catch
            {
            }

            lock (CacheLock)
            {
                ClosureTypeCache[type] = result;
            }
            return result;
        }

        internal static FieldInfo[] GetDelegateCandidateFields(Type type)
        {
            if (type == null) return EmptyFields;

            lock (CacheLock)
            {
                if (DelegateFieldsCache.TryGetValue(type, out FieldInfo[] cached))
                {
                    return cached;
                }
            }

            List<FieldInfo> list = null;
            try
            {
                for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
                {
                    FieldInfo[] fields = t.GetFields(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < fields.Length; i++)
                    {
                        FieldInfo f = fields[i];
                        if (f == null) continue;
                        Type ft = f.FieldType;
                        if (typeof(Delegate).IsAssignableFrom(ft) || ft == typeof(object))
                        {
                            if (list == null) list = new List<FieldInfo>(4);
                            list.Add(f);
                        }
                    }
                }
            }
            catch (Exception)
            {
            }

            FieldInfo[] result = list != null ? list.ToArray() : EmptyFields;
            lock (CacheLock)
            {
                DelegateFieldsCache[type] = result;
            }
            return result;
        }

        internal static string DescribeDelegate(Delegate del)
        {
            if (del == null) return "(null)";
            MethodInfo m = del.Method;
            if (m == null) return "(unknown)";
            Type dt = m.DeclaringType;
            string asm = dt != null ? GetAssemblyShortName(dt.Assembly) : "";
            string typeName = dt != null ? dt.Name : "";
            if (string.IsNullOrEmpty(asm)) return typeName + "." + m.Name;
            return asm + ":" + typeName + "." + m.Name;
        }

        internal static string GetDelegateAssemblyName(Delegate del)
        {
            if (del == null || del.Method == null || del.Method.DeclaringType == null) return "";
            return GetAssemblyShortName(del.Method.DeclaringType.Assembly);
        }

        private static string GetAssemblyShortName(Assembly asm)
        {
            if (asm == null) return "";
            lock (CacheLock)
            {
                if (AssemblyShortNameCache.TryGetValue(asm, out string cached))
                {
                    return cached;
                }
            }

            string shortName = "";
            try
            {
                string full = asm.FullName;
                if (!string.IsNullOrEmpty(full))
                {
                    int comma = full.IndexOf(',');
                    shortName = comma > 0 ? full.Substring(0, comma).Trim() : full.Trim();
                }
            }
            catch
            {
                shortName = "";
            }

            lock (CacheLock)
            {
                AssemblyShortNameCache[asm] = shortName;
            }
            return shortName;
        }

        private static bool IsSystemAssembly(string asmName)
        {
            return string.Equals(asmName, "mscorlib", StringComparison.OrdinalIgnoreCase)
                || string.Equals(asmName, "netstandard", StringComparison.OrdinalIgnoreCase)
                || asmName.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                || string.Equals(asmName, "System", StringComparison.OrdinalIgnoreCase);
        }

        private static bool DelegatesEqual(Delegate a, Delegate b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            try { return a.Equals(b); }
            catch { return false; }
        }

        private static int IndexOfDelegate(List<Delegate> stack, Delegate target)
        {
            for (int i = 0; i < stack.Count; i++)
            {
                if (DelegatesEqual(stack[i], target)) return i;
            }
            return -1;
        }

        private static bool RefContains(List<object> list, object target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (ReferenceEquals(list[i], target)) return true;
            }
            return false;
        }

        private static void AddUnique(List<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.Ordinal)) return;
            }
            list.Add(value);
        }
    }
}
