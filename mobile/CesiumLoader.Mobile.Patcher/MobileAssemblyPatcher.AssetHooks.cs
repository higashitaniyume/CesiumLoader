using Mono.Cecil;
using Mono.Cecil.Cil;

namespace CesiumLoader.Mobile.Patcher;

public static partial class MobileAssemblyPatcher
{
    private const string AssetHooksTypeName = "__CesiumAssetHooks";

    /// <summary>判断目标模块是否已织入 <c>__CesiumAssetHooks</c> 资源网关类型。</summary>
    public static bool HasAssetHooks(ModuleDefinition module) =>
        FindAssetHooksType(module) != null;

    /// <summary>
    /// 判断目标模块内既有的 <c>__CesiumAssetHooks</c> 是否包含旧版入口前缀或未重定向的
    /// <c>CriManaPlayerExtentionForAsset.SetAsset</c> 调用点而需要原地升级。
    /// </summary>
    public static bool NeedsAssetHooksUpgrade(ModuleDefinition module)
    {
        var existingHooks = FindAssetHooksType(module);
        if (existingHooks == null)
            return false;

        var setAsset = FindCriGGraphSetAsset(module);
        if (setAsset != null && TryFindLegacyCriGGraphPrefixLength(setAsset, out _))
            return true;

        return existingHooks.Fields.Any(f => f.Name == "OnVideoSetAsset")
            && CollectVideoSetAssetCallSites(module).Count > 0;
    }

    private static TypeDefinition? FindAssetHooksType(ModuleDefinition module) =>
        module.Types.FirstOrDefault(t => t.Name == AssetHooksTypeName && string.IsNullOrEmpty(t.Namespace));

    private static MethodDefinition? FindCriGGraphSetAsset(ModuleDefinition module) =>
        module.GetType("UI.CriManaMovieControllerForGGraph")?.Methods
            .FirstOrDefault(m => m.Name == "SetAsset" && m.HasBody && !m.IsStatic && m.Parameters.Count == 2);

    /// <summary>
    /// 在热更程序集内织入统一资源网关桩点（__CesiumAssetHooks），供移动端无原生 Hook 时拦截
    /// TextureManager.AsyncLoad / AudioManager.SendEvent /
    /// CriManaMovieControllerForGGraph &amp; BattleFullScreenQuad &amp; BattleCustomVideoQuad (CriManaPlayerExtentionForAsset.SetAsset) /
    /// CommonUIManager.RendererCardContent。幂等执行；若目标签名不匹配则跳过对应点位，不破坏引导。
    /// </summary>
    public static int WeaveAssetHooks(ModuleDefinition module)
    {
        var existingHooks = FindAssetHooksType(module);
        if (existingHooks != null)
            return UpgradeAssetHooks(module, existingHooks);

        var corlib = module.AssemblyReferences.FirstOrDefault(r => r.Name == "mscorlib")
            ?? throw new InvalidDataException("找不到 mscorlib 引用。");

        var str = module.TypeSystem.String;
        var obj = module.TypeSystem.Object;
        var i4 = module.TypeSystem.Int32;
        var u4 = module.TypeSystem.UInt32;
        var boolean = module.TypeSystem.Boolean;
        var voidType = module.TypeSystem.Void;

        var func3Obj = MakeGenericFunc(module, corlib, 3, str, obj, obj);
        var func4Tex = MakeGenericFunc(module, corlib, 4, str, obj, obj, boolean);
        var action2Int = MakeGenericAction(module, corlib, 2, i4, i4);
        var func5Audio = MakeGenericFunc(module, corlib, 5, i4, obj, u4, action2Int.Instance, boolean);
        var func4Vid = MakeGenericFunc(module, corlib, 4, obj, obj, i4, boolean);
        var action2Obj = MakeGenericAction(module, corlib, 2, obj, obj);

        var hooksType = new TypeDefinition(
            "",
            AssetHooksTypeName,
            TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.Class,
            obj);

        var fTexLoad = new FieldDefinition("OnTextureLoad", FieldAttributes.Public | FieldAttributes.Static, func4Tex.Instance);
        var fTexLoaded = new FieldDefinition("OnTextureLoaded", FieldAttributes.Public | FieldAttributes.Static, func3Obj.Instance);
        var fAudio = new FieldDefinition("OnAudioSendEvent", FieldAttributes.Public | FieldAttributes.Static, func5Audio.Instance);
        var fVideo = new FieldDefinition("OnVideoSetAsset", FieldAttributes.Public | FieldAttributes.Static, func4Vid.Instance);
        var fCard = new FieldDefinition("OnCardRendered", FieldAttributes.Public | FieldAttributes.Static, action2Obj.Instance);

        hooksType.Fields.Add(fTexLoad);
        hooksType.Fields.Add(fTexLoaded);
        hooksType.Fields.Add(fAudio);
        hooksType.Fields.Add(fVideo);
        hooksType.Fields.Add(fCard);
        module.Types.Add(hooksType);

        int woven = 0;

        // 1. UI.TextureManager.AsyncLoad(string url, Action<NTexture> onSucceeded, Action onFailed)
        var texMgr = module.GetType("UI.TextureManager");
        var asyncLoad = texMgr?.Methods.FirstOrDefault(m => m.Name == "AsyncLoad" && m.HasBody && m.Parameters.Count == 3);
        if (asyncLoad != null && asyncLoad.ReturnType.Name == "UniTask")
        {
            var body = asyncLoad.Body;
            ExpandShortBranches(body);
            var il = body.GetILProcessor();
            var origFirst = body.Instructions[0];
            var retLocal = new VariableDefinition(asyncLoad.ReturnType);
            body.Variables.Add(retLocal);
            body.InitLocals = true;

            var nTexType = (asyncLoad.Parameters[1].ParameterType as GenericInstanceType)?.GenericArguments.FirstOrDefault();
            var afterPrefix = origFirst;
            if (nTexType != null)
            {
                var wrapHelper = CreateTextureWrapHelper(module, corlib, hooksType, obj, str, nTexType, fTexLoaded);
                var wrapFirst = il.Create(OpCodes.Ldsfld, fTexLoaded);
                var wrapCall = new List<Instruction>
                {
                    wrapFirst,
                    il.Create(OpCodes.Brfalse, origFirst),
                    il.Create(OpCodes.Ldarg_2),
                    il.Create(OpCodes.Brfalse, origFirst),
                    il.Create(OpCodes.Ldarg_1),
                    il.Create(OpCodes.Ldarg_2),
                    il.Create(OpCodes.Call, wrapHelper),
                    il.Create(OpCodes.Starg, asyncLoad.Parameters[1]),
                };
                foreach (var ins in wrapCall) il.InsertBefore(origFirst, ins);
                afterPrefix = wrapFirst;
            }

            var prefix = new List<Instruction>
            {
                il.Create(OpCodes.Ldsfld, fTexLoad),
                il.Create(OpCodes.Brfalse, afterPrefix),
                il.Create(OpCodes.Ldsfld, fTexLoad),
                il.Create(OpCodes.Ldarg_1),
                il.Create(OpCodes.Ldarg_2),
                il.Create(OpCodes.Ldarg_3),
                il.Create(OpCodes.Callvirt, func4Tex.Invoke),
                il.Create(OpCodes.Brfalse, afterPrefix),
                il.Create(OpCodes.Ldloca, retLocal),
                il.Create(OpCodes.Initobj, asyncLoad.ReturnType),
                il.Create(OpCodes.Ldloc, retLocal),
                il.Create(OpCodes.Ret),
            };
            foreach (var ins in prefix) il.InsertBefore(afterPrefix, ins);

            woven++;
        }

        // 2. Core.AudioManager.SendEvent(...) (2-arg & 4-arg overloads)
        var audioMgr = module.GetType("Core.AudioManager");
        if (audioMgr != null)
        {
            foreach (var m in audioMgr.Methods.Where(x => x.Name == "SendEvent" && x.HasBody && x.ReturnType == u4))
            {
                if (m.Parameters.Count != 2 && m.Parameters.Count != 4) continue;
                var body = m.Body;
                ExpandShortBranches(body);
                var il = body.GetILProcessor();
                var origFirst = body.Instructions[0];

                var insList = new List<Instruction>
                {
                    il.Create(OpCodes.Ldsfld, fAudio),
                    il.Create(OpCodes.Brfalse, origFirst),
                    il.Create(OpCodes.Ldsfld, fAudio),
                    il.Create(OpCodes.Ldarg_1),
                    il.Create(OpCodes.Ldarg_2),
                };
                if (m.Parameters.Count == 2)
                {
                    insList.Add(il.Create(OpCodes.Ldc_I4_0));
                    insList.Add(il.Create(OpCodes.Ldnull));
                }
                else
                {
                    insList.Add(il.Create(OpCodes.Ldarg_3));
                    if (m.Parameters[2].ParameterType != u4)
                        insList.Add(il.Create(OpCodes.Conv_U4));
                    insList.Add(il.Create(OpCodes.Ldarg, m.Parameters[3]));
                }
                insList.Add(il.Create(OpCodes.Callvirt, func5Audio.Invoke));
                insList.Add(il.Create(OpCodes.Brfalse, origFirst));
                insList.Add(il.Create(OpCodes.Ldc_I4_1));
                insList.Add(il.Create(OpCodes.Ret));

                foreach (var ins in insList) il.InsertBefore(origFirst, ins);
                woven++;
            }
        }

        // 3. UI.CriManaMovieControllerForGGraph / Core.Unit.BattleFullScreenQuad / Core.Unit.BattleCustomVideoQuad 调用
        //    CriManaPlayerExtentionForAsset.SetAsset(Player, CriManaUsmAsset, SetMode)
        //    通过同签名静态代理方法重定向调用点，确保 CurrentVideoKey 赋值与 PlayerManualInitialize()
        //    先执行后再拦截，并零指令偏移且兼容 async 状态机 MoveNext。
        woven += WeaveVideoSetAssetHooks(module, hooksType, fVideo, func4Vid.Invoke);

        // 4. UI.CommonUIManager.RendererCardContent(UICom_Card com_card, CardView cardView, ...)
        var commonUi = module.GetType("UI.CommonUIManager");
        var renderCard = commonUi?.Methods.FirstOrDefault(m =>
            m.Name == "RendererCardContent" && m.HasBody && m.IsStatic && m.Parameters.Count >= 2 && m.ReturnType == voidType);
        if (renderCard != null)
        {
            var body = renderCard.Body;
            ExpandShortBranches(body);
            var il = body.GetILProcessor();
            var retTargets = body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList();
            if (retTargets.Count > 0)
            {
                var epilogueStart = il.Create(OpCodes.Ldsfld, fCard);
                var finalRet = il.Create(OpCodes.Ret);
                var epilogue = new List<Instruction>
                {
                    epilogueStart,
                    il.Create(OpCodes.Brfalse, finalRet),
                    il.Create(OpCodes.Ldsfld, fCard),
                    il.Create(OpCodes.Ldarg_0),
                    il.Create(OpCodes.Ldarg_1),
                    il.Create(OpCodes.Callvirt, action2Obj.Invoke),
                    finalRet,
                };
                foreach (var ins in epilogue) il.Append(ins);

                foreach (var oldRet in retTargets)
                {
                    oldRet.OpCode = OpCodes.Br;
                    oldRet.Operand = epilogueStart;
                }
                woven++;
            }
        }

        return woven;
    }

    private static MethodDefinition CreateTextureWrapHelper(
        ModuleDefinition module,
        AssemblyNameReference corlib,
        TypeDefinition hooksType,
        TypeReference obj,
        TypeReference str,
        TypeReference nTexType,
        FieldDefinition fTexLoaded)
    {
        var openAction1 = new TypeReference("System", "Action`1", module, corlib);
        openAction1.GenericParameters.Add(new GenericParameter("T", openAction1));
        var actionNTex = MakeGenericType(openAction1, nTexType);

        var actionInvoke = new MethodReference("Invoke", module.TypeSystem.Void, actionNTex) { HasThis = true };
        actionInvoke.Parameters.Add(new ParameterDefinition(openAction1.GenericParameters[0]));

        var actionCtor = new MethodReference(".ctor", module.TypeSystem.Void, actionNTex) { HasThis = true };
        actionCtor.Parameters.Add(new ParameterDefinition(obj));
        actionCtor.Parameters.Add(new ParameterDefinition(module.TypeSystem.IntPtr));

        var func3 = MakeGenericFunc(module, corlib, 3, str, obj, obj);

        var wrapCls = new TypeDefinition(
            "",
            "__TexPostClosure",
            TypeAttributes.NestedPrivate | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit,
            obj);
        var fUrl = new FieldDefinition("_url", FieldAttributes.Public, str);
        var fOrig = new FieldDefinition("_orig", FieldAttributes.Public, actionNTex);
        wrapCls.Fields.Add(fUrl);
        wrapCls.Fields.Add(fOrig);

        var objCtor = new MethodReference(".ctor", module.TypeSystem.Void, obj) { HasThis = true };
        var ctor = new MethodDefinition(
            ".ctor",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
            module.TypeSystem.Void);
        var cil = ctor.Body.GetILProcessor();
        cil.Append(cil.Create(OpCodes.Ldarg_0));
        cil.Append(cil.Create(OpCodes.Call, objCtor));
        cil.Append(cil.Create(OpCodes.Ret));
        wrapCls.Methods.Add(ctor);

        var invokeM = new MethodDefinition("Run", MethodAttributes.Public | MethodAttributes.HideBySig, module.TypeSystem.Void);
        invokeM.Parameters.Add(new ParameterDefinition("tex", ParameterAttributes.None, nTexType));
        var mil = invokeM.Body.GetILProcessor();
        var skipPost = mil.Create(OpCodes.Ldarg_0);
        mil.Append(mil.Create(OpCodes.Ldsfld, fTexLoaded));
        mil.Append(mil.Create(OpCodes.Brfalse_S, skipPost));
        mil.Append(mil.Create(OpCodes.Ldsfld, fTexLoaded));
        mil.Append(mil.Create(OpCodes.Ldarg_0));
        mil.Append(mil.Create(OpCodes.Ldfld, fUrl));
        mil.Append(mil.Create(OpCodes.Ldarg_1));
        mil.Append(mil.Create(OpCodes.Callvirt, func3.Invoke));
        mil.Append(mil.Create(OpCodes.Castclass, nTexType));
        mil.Append(mil.Create(OpCodes.Starg_S, invokeM.Parameters[0]));
        mil.Append(skipPost);
        mil.Append(mil.Create(OpCodes.Ldfld, fOrig));
        mil.Append(mil.Create(OpCodes.Ldarg_1));
        mil.Append(mil.Create(OpCodes.Callvirt, actionInvoke));
        mil.Append(mil.Create(OpCodes.Ret));
        wrapCls.Methods.Add(invokeM);
        hooksType.NestedTypes.Add(wrapCls);

        var helper = new MethodDefinition(
            "WrapTextureCallback",
            MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig,
            actionNTex);
        helper.Parameters.Add(new ParameterDefinition("url", ParameterAttributes.None, str));
        helper.Parameters.Add(new ParameterDefinition("orig", ParameterAttributes.None, actionNTex));
        var hil = helper.Body.GetILProcessor();
        var local = new VariableDefinition(wrapCls);
        helper.Body.Variables.Add(local);
        helper.Body.InitLocals = true;
        hil.Append(hil.Create(OpCodes.Newobj, ctor));
        hil.Append(hil.Create(OpCodes.Stloc_0));
        hil.Append(hil.Create(OpCodes.Ldloc_0));
        hil.Append(hil.Create(OpCodes.Ldarg_0));
        hil.Append(hil.Create(OpCodes.Stfld, fUrl));
        hil.Append(hil.Create(OpCodes.Ldloc_0));
        hil.Append(hil.Create(OpCodes.Ldarg_1));
        hil.Append(hil.Create(OpCodes.Stfld, fOrig));
        hil.Append(hil.Create(OpCodes.Ldloc_0));
        hil.Append(hil.Create(OpCodes.Ldftn, invokeM));
        hil.Append(hil.Create(OpCodes.Newobj, actionCtor));
        hil.Append(hil.Create(OpCodes.Ret));
        hooksType.Methods.Add(helper);
        return helper;
    }

    private static (GenericInstanceType Instance, MethodReference Invoke) MakeGenericFunc(
        ModuleDefinition module,
        AssemblyNameReference corlib,
        int arity,
        params TypeReference[] args)
    {
        var open = new TypeReference("System", $"Func`{arity}", module, corlib);
        for (int i = 0; i < arity - 1; i++)
            open.GenericParameters.Add(new GenericParameter($"T{i + 1}", open));
        open.GenericParameters.Add(new GenericParameter("TResult", open));

        var inst = MakeGenericType(open, args);
        var invoke = new MethodReference("Invoke", open.GenericParameters[arity - 1], inst) { HasThis = true };
        for (int i = 0; i < arity - 1; i++)
            invoke.Parameters.Add(new ParameterDefinition(open.GenericParameters[i]));
        return (inst, invoke);
    }

    private static (GenericInstanceType Instance, MethodReference Invoke) MakeGenericAction(
        ModuleDefinition module,
        AssemblyNameReference corlib,
        int arity,
        params TypeReference[] args)
    {
        var open = new TypeReference("System", $"Action`{arity}", module, corlib);
        for (int i = 0; i < arity; i++)
            open.GenericParameters.Add(new GenericParameter($"T{i + 1}", open));

        var inst = MakeGenericType(open, args);
        var invoke = new MethodReference("Invoke", module.TypeSystem.Void, inst) { HasThis = true };
        for (int i = 0; i < arity; i++)
            invoke.Parameters.Add(new ParameterDefinition(open.GenericParameters[i]));
        return (inst, invoke);
    }

    private static GenericInstanceType MakeGenericType(TypeReference open, params TypeReference[] args)
    {
        var inst = new GenericInstanceType(open);
        foreach (var arg in args) inst.GenericArguments.Add(arg);
        return inst;
    }

    private static void ExpandShortBranches(MethodBody body)
    {
        foreach (var ins in body.Instructions)
        {
            if (ins.OpCode == OpCodes.Br_S) ins.OpCode = OpCodes.Br;
            else if (ins.OpCode == OpCodes.Brfalse_S) ins.OpCode = OpCodes.Brfalse;
            else if (ins.OpCode == OpCodes.Brtrue_S) ins.OpCode = OpCodes.Brtrue;
            else if (ins.OpCode == OpCodes.Beq_S) ins.OpCode = OpCodes.Beq;
            else if (ins.OpCode == OpCodes.Bge_S) ins.OpCode = OpCodes.Bge;
            else if (ins.OpCode == OpCodes.Bge_Un_S) ins.OpCode = OpCodes.Bge_Un;
            else if (ins.OpCode == OpCodes.Bgt_S) ins.OpCode = OpCodes.Bgt;
            else if (ins.OpCode == OpCodes.Bgt_Un_S) ins.OpCode = OpCodes.Bgt_Un;
            else if (ins.OpCode == OpCodes.Ble_S) ins.OpCode = OpCodes.Ble;
            else if (ins.OpCode == OpCodes.Ble_Un_S) ins.OpCode = OpCodes.Ble_Un;
            else if (ins.OpCode == OpCodes.Blt_S) ins.OpCode = OpCodes.Blt;
            else if (ins.OpCode == OpCodes.Blt_Un_S) ins.OpCode = OpCodes.Blt_Un;
            else if (ins.OpCode == OpCodes.Bne_Un_S) ins.OpCode = OpCodes.Bne_Un;
            else if (ins.OpCode == OpCodes.Leave_S) ins.OpCode = OpCodes.Leave;
        }
    }

    /// <summary>检查目标程序集内 __CesiumAssetHooks 及织入桩点数量（测试与诊断用）。</summary>
    public static (bool HasHooksType, int HookFields, int WovenMethods) InspectAssetHooks(string assemblyPath, params string[] refDirs)
    {
        using var resolver = CreateResolver(assemblyPath, refDirs);
        using var assembly = Read(assemblyPath, resolver);
        var module = assembly.MainModule;
        var hooksType = module.Types.FirstOrDefault(t => t.Name == AssetHooksTypeName && string.IsNullOrEmpty(t.Namespace));
        if (hooksType == null) return (false, 0, 0);

        int wovenMethods = 0;
        foreach (var t in module.Types)
        {
            if (t == hooksType) continue;
            wovenMethods += CountWovenMethodsRecursive(t);
        }
        return (true, hooksType.Fields.Count, wovenMethods);
    }

    private static int CountWovenMethodsRecursive(TypeDefinition type)
    {
        int count = 0;
        foreach (var m in type.Methods)
        {
            if (!m.HasBody) continue;
            bool touchesHooks = m.Body.Instructions.Any(i =>
                (i.Operand is FieldReference fr && fr.DeclaringType?.Name == AssetHooksTypeName)
                || (i.Operand is MethodReference mr && mr.DeclaringType?.Name == AssetHooksTypeName));
            if (touchesHooks) count++;
        }
        foreach (var nested in type.NestedTypes)
            count += CountWovenMethodsRecursive(nested);
        return count;
    }

    private static int UpgradeAssetHooks(ModuleDefinition module, TypeDefinition existingHooks)
    {
        int upgraded = 0;

        var setAsset = FindCriGGraphSetAsset(module);
        if (setAsset != null && TryFindLegacyCriGGraphPrefixLength(setAsset, out int prefixLength))
        {
            for (int i = 0; i < prefixLength; i++)
                setAsset.Body.Instructions.RemoveAt(0);
            upgraded++;
        }

        var fVideo = existingHooks.Fields.FirstOrDefault(f => f.Name == "OnVideoSetAsset");
        if (fVideo != null)
            upgraded += WeaveVideoSetAssetHooks(module, existingHooks, fVideo, func4VidInvoke: null);

        return upgraded;
    }

    private static bool TryFindLegacyCriGGraphPrefixLength(MethodDefinition setAsset, out int prefixLength)
    {
        prefixLength = 0;
        var ins = setAsset.Body.Instructions;
        const int legacyCount = 10;
        if (ins.Count <= legacyCount)
            return false;

        var origFirst = ins[legacyCount];
        bool IsVideoField(object? operand) =>
            operand is FieldReference fr
            && fr.Name == "OnVideoSetAsset"
            && fr.DeclaringType?.Name == AssetHooksTypeName
            && string.IsNullOrEmpty(fr.DeclaringType.Namespace);

        bool IsBrfalseToOrigFirst(Instruction branch) =>
            (branch.OpCode == OpCodes.Brfalse || branch.OpCode == OpCodes.Brfalse_S)
            && branch.Operand == origFirst;

        bool matches =
            ins[0].OpCode == OpCodes.Ldsfld && IsVideoField(ins[0].Operand)
            && IsBrfalseToOrigFirst(ins[1])
            && ins[2].OpCode == OpCodes.Ldsfld && IsVideoField(ins[2].Operand)
            && ins[3].OpCode == OpCodes.Ldarg_0
            && (ins[4].OpCode == OpCodes.Callvirt || ins[4].OpCode == OpCodes.Call)
            && (ins[4].Operand as MethodReference)?.Name == "get_player"
            && ins[5].OpCode == OpCodes.Ldarg_2
            && ins[6].OpCode == OpCodes.Ldc_I4_0
            && ins[7].OpCode == OpCodes.Callvirt
            && (ins[7].Operand as MethodReference)?.Name == "Invoke"
            && IsBrfalseToOrigFirst(ins[8])
            && ins[9].OpCode == OpCodes.Ret;

        if (!matches)
            return false;

        var prefixSet = new HashSet<Instruction>(ins.Take(legacyCount));
        for (int i = legacyCount; i < ins.Count; i++)
        {
            var operand = ins[i].Operand;
            if (operand is Instruction target && prefixSet.Contains(target))
                return false;
            if (operand is Instruction[] targets && targets.Any(prefixSet.Contains))
                return false;
        }

        foreach (var eh in setAsset.Body.ExceptionHandlers)
        {
            if (prefixSet.Contains(eh.TryStart)
                || prefixSet.Contains(eh.TryEnd)
                || prefixSet.Contains(eh.HandlerStart)
                || prefixSet.Contains(eh.HandlerEnd)
                || (eh.FilterStart != null && prefixSet.Contains(eh.FilterStart)))
            {
                return false;
            }
        }

        prefixLength = legacyCount;
        return true;
    }

    private static List<(MethodDefinition Method, Instruction CallIns, MethodReference Target)> CollectVideoSetAssetCallSites(ModuleDefinition module)
    {
        var targetTypes = new[]
        {
            module.GetType("UI.CriManaMovieControllerForGGraph"),
            module.GetType("Core.Unit.BattleFullScreenQuad"),
            module.GetType("Core.Unit.BattleCustomVideoQuad")
        };

        var callSites = new List<(MethodDefinition Method, Instruction CallIns, MethodReference Target)>();
        foreach (var rootType in targetTypes)
        {
            if (rootType == null) continue;
            CollectSetAssetCalls(rootType, callSites);
        }
        return callSites;
    }

    private static int WeaveVideoSetAssetHooks(
        ModuleDefinition module,
        TypeDefinition hooksType,
        FieldDefinition fVideo,
        MethodReference? func4VidInvoke)
    {
        var callSites = CollectVideoSetAssetCallSites(module);
        if (callSites.Count == 0) return 0;

        var origSetAsset = callSites[0].Target;
        var proxy = FindExistingSetAssetProxy(hooksType, origSetAsset);
        if (proxy == null)
        {
            if (func4VidInvoke == null)
            {
                var corlib = module.AssemblyReferences.FirstOrDefault(r => r.Name == "mscorlib")
                    ?? throw new InvalidDataException("找不到 mscorlib 引用。");
                func4VidInvoke = MakeGenericFunc(
                    module, corlib, 4,
                    module.TypeSystem.Object, module.TypeSystem.Object, module.TypeSystem.Int32, module.TypeSystem.Boolean).Invoke;
            }
            proxy = CreateSetAssetProxyHelper(hooksType, fVideo, func4VidInvoke, origSetAsset);
        }

        var patchedMethods = new HashSet<MethodDefinition>();
        foreach (var site in callSites)
        {
            if (site.Target.Parameters.Count != origSetAsset.Parameters.Count) continue;
            if (site.Target.ReturnType.FullName != origSetAsset.ReturnType.FullName) continue;
            site.CallIns.Operand = proxy;
            patchedMethods.Add(site.Method);
        }
        return patchedMethods.Count;
    }

    private static MethodDefinition? FindExistingSetAssetProxy(TypeDefinition hooksType, MethodReference origSetAsset) =>
        hooksType.Methods.FirstOrDefault(m =>
            m.IsStatic
            && m.Name == "InterceptSetAsset"
            && m.Parameters.Count == origSetAsset.Parameters.Count
            && m.ReturnType.FullName == origSetAsset.ReturnType.FullName
            && m.Parameters.Select(p => p.ParameterType.FullName)
                .SequenceEqual(origSetAsset.Parameters.Select(p => p.ParameterType.FullName)));

    private static void CollectSetAssetCalls(
        TypeDefinition type,
        List<(MethodDefinition Method, Instruction CallIns, MethodReference Target)> output)
    {
        foreach (var m in type.Methods)
        {
            if (!m.HasBody) continue;
            foreach (var ins in m.Body.Instructions)
            {
                if (ins.OpCode != OpCodes.Call) continue;
                if (ins.Operand is MethodReference mr
                    && mr.Name == "SetAsset"
                    && mr.Parameters.Count == 3
                    && mr.DeclaringType?.Name == "CriManaPlayerExtentionForAsset")
                {
                    output.Add((m, ins, mr));
                }
            }
        }
        foreach (var nested in type.NestedTypes)
            CollectSetAssetCalls(nested, output);
    }

    private static MethodDefinition CreateSetAssetProxyHelper(
        TypeDefinition hooksType,
        FieldDefinition fVideo,
        MethodReference func4VidInvoke,
        MethodReference origSetAsset)
    {
        var helper = new MethodDefinition(
            "InterceptSetAsset",
            MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig,
            origSetAsset.ReturnType);
        for (int i = 0; i < origSetAsset.Parameters.Count; i++)
            helper.Parameters.Add(new ParameterDefinition($"p{i}", ParameterAttributes.None, origSetAsset.Parameters[i].ParameterType));

        var il = helper.Body.GetILProcessor();
        var callOrig = il.Create(OpCodes.Ldarg_0);

        il.Append(il.Create(OpCodes.Ldsfld, fVideo));
        il.Append(il.Create(OpCodes.Brfalse, callOrig));
        il.Append(il.Create(OpCodes.Ldsfld, fVideo));
        il.Append(il.Create(OpCodes.Ldarg_0));
        il.Append(il.Create(OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Ldarg_2));
        il.Append(il.Create(OpCodes.Callvirt, func4VidInvoke));
        il.Append(il.Create(OpCodes.Brfalse, callOrig));
        if (origSetAsset.ReturnType.MetadataType != MetadataType.Void)
            il.Append(il.Create(OpCodes.Ldc_I4_1));
        il.Append(il.Create(OpCodes.Ret));

        il.Append(callOrig);
        il.Append(il.Create(OpCodes.Ldarg_1));
        il.Append(il.Create(OpCodes.Ldarg_2));
        il.Append(il.Create(OpCodes.Call, origSetAsset));
        il.Append(il.Create(OpCodes.Ret));

        hooksType.Methods.Add(helper);
        return helper;
    }
}
