using CesiumLoader.Mobile.Patcher;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Xunit;

namespace CesiumLoader.Mobile.Patcher.Tests;

public sealed class MobilePatcherTests
{
    [Fact]
    public void PatchFreshAssemblyInjectsBootHookAndAllAssetHooksIncludingBattleQuads()
    {
        var input = CreateSyntheticRuntimeAssembly(includeHookTargets: true, includeBattleQuads: true);

        var result = RuntimeAssemblyPatcher.Patch(input, "com.feimo.astralparty", reference: false);

        Assert.True(result.HasAssetHooks);
        Assert.True(result.Bytes.Length > input.Length);

        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(result.Bytes));
        var module = verified.MainModule;
        var root = module.Types.Single(t => t.Name == "<Module>");
        var cctor = root.Methods.Single(m => m.Name == ".cctor");
        var hook = root.Methods.Single(m => m.Name == "__CesiumAndroidLoad");

        Assert.Equal(OpCodes.Call, cctor.Body.Instructions[0].OpCode);
        Assert.Equal(hook.FullName, ((MethodReference)cctor.Body.Instructions[0].Operand).FullName);
        Assert.Contains(hook.Body.Instructions, i => i.Operand is string s && s == "/sdcard/Android/data/com.feimo.astralparty/files/CesiumLoader");
        Assert.True(MobileAssemblyPatcher.HasAssetHooks(module));

        var hooksType = module.Types.Single(t => t.Name == "__CesiumAssetHooks");
        var proxy = hooksType.Methods.Single(m => m.Name == "InterceptSetAsset");
        var fullQuadPlay = module.GetType("Core.Unit.BattleFullScreenQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(fullQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        var customQuadPlay = module.GetType("Core.Unit.BattleCustomVideoQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(customQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        AssertCriGraphSetAssetUsesPostInitProxy(module, proxy);

        // Second patch on already fully patched assembly must reject cleanly.
        Assert.Throws<InvalidDataException>(() =>
            RuntimeAssemblyPatcher.Patch(result.Bytes, "com.feimo.astralparty", reference: false));
    }

    [Fact]
    public void PatchUpgradesBootOnlyAssemblyInPlace()
    {
        var input = CreateSyntheticRuntimeAssembly(includeHookTargets: true, preExistingBootOnlyHook: true);

        var result = RuntimeAssemblyPatcher.Patch(input, "com.feimo.astralparty.channel", reference: false);

        Assert.True(result.HasAssetHooks);
        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(result.Bytes));
        var hook = verified.MainModule.Types.Single(t => t.Name == "<Module>").Methods.Single(m => m.Name == "__CesiumAndroidLoad");
        Assert.Contains(hook.Body.Instructions, i => i.Operand is string s && s == "/sdcard/Android/data/com.feimo.astralparty.channel/files/CesiumLoader");
        Assert.True(MobileAssemblyPatcher.HasAssetHooks(verified.MainModule));
    }

    [Fact]
    public void PatchUpgradesLegacyCriGGraphVideoHookInPlace()
    {
        var fresh = RuntimeAssemblyPatcher.Patch(
            CreateSyntheticRuntimeAssembly(includeHookTargets: true, includeBattleQuads: true),
            "com.feimo.astralparty",
            reference: false);

        var legacyBytes = MutatePatchedAssemblyToLegacyCriGGraphHook(fresh.Bytes, removeProxyAndRevertQuads: false);

        using (var preCheck = AssemblyDefinition.ReadAssembly(new MemoryStream(legacyBytes)))
        {
            Assert.True(MobileAssemblyPatcher.HasAssetHooks(preCheck.MainModule));
            Assert.True(MobileAssemblyPatcher.NeedsAssetHooksUpgrade(preCheck.MainModule));
        }

        var upgraded = RuntimeAssemblyPatcher.Patch(legacyBytes, "com.feimo.astralparty.upgrade", reference: false);

        Assert.True(upgraded.HasAssetHooks);
        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(upgraded.Bytes));
        var module = verified.MainModule;
        Assert.False(MobileAssemblyPatcher.NeedsAssetHooksUpgrade(module));

        var hooksType = module.Types.Single(t => t.Name == "__CesiumAssetHooks");
        var proxy = Assert.Single(hooksType.Methods, m => m.Name == "InterceptSetAsset");
        AssertCriGraphSetAssetUsesPostInitProxy(module, proxy);

        var fullQuadPlay = module.GetType("Core.Unit.BattleFullScreenQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(fullQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        var customQuadPlay = module.GetType("Core.Unit.BattleCustomVideoQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(customQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        var hook = module.Types.Single(t => t.Name == "<Module>").Methods.Single(m => m.Name == "__CesiumAndroidLoad");
        Assert.Contains(hook.Body.Instructions, i => i.Operand is string s && s == "/sdcard/Android/data/com.feimo.astralparty.upgrade/files/CesiumLoader");

        Assert.Throws<InvalidDataException>(() =>
            RuntimeAssemblyPatcher.Patch(upgraded.Bytes, "com.feimo.astralparty.upgrade", reference: false));
    }

    [Fact]
    public void PatchUpgradesLegacyAssetHooksWithoutExistingProxyInPlace()
    {
        var fresh = RuntimeAssemblyPatcher.Patch(
            CreateSyntheticRuntimeAssembly(includeHookTargets: true, includeBattleQuads: true),
            "com.feimo.astralparty",
            reference: false);

        var legacyBytes = MutatePatchedAssemblyToLegacyCriGGraphHook(fresh.Bytes, removeProxyAndRevertQuads: true);

        using (var preCheck = AssemblyDefinition.ReadAssembly(new MemoryStream(legacyBytes)))
        {
            Assert.True(MobileAssemblyPatcher.HasAssetHooks(preCheck.MainModule));
            Assert.True(MobileAssemblyPatcher.NeedsAssetHooksUpgrade(preCheck.MainModule));
        }

        var upgraded = RuntimeAssemblyPatcher.Patch(legacyBytes, "com.feimo.astralparty", reference: false);

        Assert.True(upgraded.HasAssetHooks);
        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(upgraded.Bytes));
        var module = verified.MainModule;
        Assert.False(MobileAssemblyPatcher.NeedsAssetHooksUpgrade(module));

        var hooksType = module.Types.Single(t => t.Name == "__CesiumAssetHooks");
        var proxy = Assert.Single(hooksType.Methods, m => m.Name == "InterceptSetAsset");
        AssertCriGraphSetAssetUsesPostInitProxy(module, proxy);

        var fullQuadPlay = module.GetType("Core.Unit.BattleFullScreenQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(fullQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        var customQuadPlay = module.GetType("Core.Unit.BattleCustomVideoQuad").Methods.Single(m => m.Name == "Play");
        Assert.Contains(customQuadPlay.Body.Instructions, i => i.OpCode == OpCodes.Call && (i.Operand as MethodReference)?.FullName == proxy.FullName);

        Assert.Throws<InvalidDataException>(() =>
            RuntimeAssemblyPatcher.Patch(upgraded.Bytes, "com.feimo.astralparty", reference: false));
    }

    private static byte[] MutatePatchedAssemblyToLegacyCriGGraphHook(byte[] patchedBytes, bool removeProxyAndRevertQuads)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(new MemoryStream(patchedBytes));
        var module = assembly.MainModule;
        var hooksType = module.Types.Single(t => t.Name == "__CesiumAssetHooks");
        var fVideo = hooksType.Fields.Single(f => f.Name == "OnVideoSetAsset");
        var proxy = hooksType.Methods.Single(m => m.Name == "InterceptSetAsset");
        var origSetAsset = module.GetType("CriWare.Assets.CriManaPlayerExtentionForAsset").Methods.Single(m => m.Name == "SetAsset");
        var func4VidInvoke = ((GenericInstanceType)fVideo.FieldType).ElementType;
        var invokeRef = new MethodReference("Invoke", ((GenericInstanceType)fVideo.FieldType).GenericArguments[3], fVideo.FieldType) { HasThis = true };
        for (int i = 0; i < 3; i++)
            invokeRef.Parameters.Add(new ParameterDefinition(func4VidInvoke.GenericParameters[i]));

        var ggraph = module.GetType("UI.CriManaMovieControllerForGGraph");
        var getPlayer = ggraph.Methods.Single(m => m.Name == "get_player");
        var setAsset = ggraph.Methods.Single(m => m.Name == "SetAsset" && m.Parameters.Count == 2);

        foreach (var ins in setAsset.Body.Instructions)
        {
            if (ins.OpCode == OpCodes.Call && (ins.Operand as MethodReference)?.FullName == proxy.FullName)
                ins.Operand = origSetAsset;
        }

        var il = setAsset.Body.GetILProcessor();
        var origFirst = setAsset.Body.Instructions[0];
        var legacyPrefix = new[]
        {
            il.Create(OpCodes.Ldsfld, fVideo),
            il.Create(OpCodes.Brfalse, origFirst),
            il.Create(OpCodes.Ldsfld, fVideo),
            il.Create(OpCodes.Ldarg_0),
            il.Create(OpCodes.Callvirt, getPlayer),
            il.Create(OpCodes.Ldarg_2),
            il.Create(OpCodes.Ldc_I4_0),
            il.Create(OpCodes.Callvirt, invokeRef),
            il.Create(OpCodes.Brfalse, origFirst),
            il.Create(OpCodes.Ret),
        };
        foreach (var ins in legacyPrefix)
            il.InsertBefore(origFirst, ins);

        if (removeProxyAndRevertQuads)
        {
            foreach (var quadName in new[] { "BattleFullScreenQuad", "BattleCustomVideoQuad" })
            {
                var play = module.GetType($"Core.Unit.{quadName}").Methods.Single(m => m.Name == "Play");
                foreach (var ins in play.Body.Instructions)
                {
                    if (ins.OpCode == OpCodes.Call && (ins.Operand as MethodReference)?.FullName == proxy.FullName)
                        ins.Operand = origSetAsset;
                }
            }
            hooksType.Methods.Remove(proxy);
        }

        using var ms = new MemoryStream();
        assembly.Write(ms);
        return ms.ToArray();
    }

    [Fact]
    public void PatchReferenceRetargetsBootstrapBridge()
    {
        var input = CreateSyntheticReferenceAssembly();

        var result = RuntimeAssemblyPatcher.Patch(input, "com.feimo.jxpd.vendor", reference: true);

        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(result.Bytes));
        var bridge = verified.MainModule.GetType("CesiumLoader.Mobile.BootstrapBridge");
        var tick = bridge.Methods.Single(m => m.Name == "Tick");
        Assert.Contains(tick.Body.Instructions, i => i.Operand is string s && s == "/sdcard/Android/data/com.feimo.jxpd.vendor/files/CesiumLoader");
    }

    [Fact]
    public void MobileAssemblyPatcherInlineBootstrapKeepsNoExtraModuleMethods()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cesium-patcher-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var inputPath = Path.Combine(dir, "AstralParty.Runtime.dll");
            var outputPath = Path.Combine(dir, "AstralParty.Runtime.patched.dll");
            File.WriteAllBytes(inputPath, CreateSyntheticRuntimeAssembly(includeHookTargets: true, includeUnityRef: true, includeBattleQuads: true));

            var result = MobileAssemblyPatcher.BootstrapWithFallback(
                inputPath,
                outputPath,
                loaderDir: "CesiumLoader",
                bootDll: "CesiumLoader.Mobile.Bootstrap.dll",
                bootType: "CesiumLoader.Mobile.Bootstrap.Boot",
                bootMethod: "LoadForGame",
                bootArg: "root",
                fallbackRoot: "/sdcard/Android/data/com.feimo.astralparty/files/CesiumLoader");

            Assert.True(result.Ok, result.Message);
            var (hasHooks, hookFields, wovenMethods) = MobileAssemblyPatcher.InspectAssetHooks(outputPath);
            Assert.True(hasHooks);
            Assert.Equal(5, hookFields);
            Assert.True(wovenMethods >= 4, $"Expected at least 4 woven methods, got {wovenMethods}");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void InvalidPackageNameThrowsArgumentException()
    {
        var input = CreateSyntheticRuntimeAssembly(includeHookTargets: false);

        Assert.Throws<ArgumentException>(() => RuntimeAssemblyPatcher.Patch(input, "com.hiynet.aspatoys", reference: false));
        Assert.Throws<ArgumentException>(() => RuntimeAssemblyPatcher.Patch(input, "bad/package", reference: false));
    }

    [Fact]
    public void CorruptInputThrowsUnsupportedRuntimeException()
    {
        var garbage = "not a PE assembly"u8.ToArray();
        Assert.Throws<UnsupportedRuntimeException>(() =>
            RuntimeAssemblyPatcher.Patch(garbage, "com.feimo.astralparty", reference: false));
    }

    [Fact]
    public void PatchRealWorkspaceRuntimeIfAvailable()
    {
        var realDll = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "refs", "game", "AstralParty.Runtime.dll"));
        if (!File.Exists(realDll))
            return;

        var raw = File.ReadAllBytes(realDll);
        var result = RuntimeAssemblyPatcher.Patch(raw, "com.feimo.astralparty", reference: false);

        Assert.True(result.HasAssetHooks);
        Assert.True(result.Bytes.Length > 0);
        using var verified = AssemblyDefinition.ReadAssembly(new MemoryStream(result.Bytes));
        Assert.True(MobileAssemblyPatcher.HasAssetHooks(verified.MainModule));
        var root = verified.MainModule.Types.Single(t => t.Name == "<Module>");
        Assert.Contains(root.Methods, m => m.Name == "__CesiumAndroidLoad");

        var hooksType = verified.MainModule.Types.Single(t => t.Name == "__CesiumAssetHooks");
        var proxy = hooksType.Methods.Single(m => m.Name == "InterceptSetAsset");
        AssertCriGraphSetAssetUsesPostInitProxy(verified.MainModule, proxy);
    }

    private static void AssertCriGraphSetAssetUsesPostInitProxy(ModuleDefinition module, MethodDefinition proxy)
    {
        var ggraph = module.GetType("UI.CriManaMovieControllerForGGraph");
        var setAsset = ggraph.Methods.Single(m => m.Name == "SetAsset" && m.Parameters.Count == 2);
        var instructions = setAsset.Body.Instructions;

        int stfldKeyIdx = -1;
        int initIdx = -1;
        int proxyCallIdx = -1;
        for (int i = 0; i < instructions.Count; i++)
        {
            var ins = instructions[i];
            if (ins.OpCode == OpCodes.Stfld && (ins.Operand as FieldReference)?.Name == "CurrentVideoKey")
                stfldKeyIdx = i;
            else if (ins.OpCode == OpCodes.Call && (ins.Operand as MethodReference)?.Name == "PlayerManualInitialize")
                initIdx = i;
            else if (ins.OpCode == OpCodes.Call && (ins.Operand as MethodReference)?.FullName == proxy.FullName)
                proxyCallIdx = i;
        }

        Assert.True(stfldKeyIdx >= 0, "Expected CurrentVideoKey assignment in CriManaMovieControllerForGGraph.SetAsset.");
        Assert.True(initIdx > stfldKeyIdx, "Expected PlayerManualInitialize after CurrentVideoKey assignment.");
        Assert.True(proxyCallIdx > initIdx, $"Expected InterceptSetAsset call after PlayerManualInitialize ({proxyCallIdx} <= {initIdx}).");

        Assert.DoesNotContain(instructions, i =>
            (i.Operand as FieldReference)?.DeclaringType?.Name == "__CesiumAssetHooks" &&
            (i.Operand as FieldReference)?.Name == "OnVideoSetAsset");
        Assert.DoesNotContain(instructions, i =>
            i.OpCode == OpCodes.Call &&
            (i.Operand as MethodReference)?.DeclaringType?.Name == "CriManaPlayerExtentionForAsset" &&
            (i.Operand as MethodReference)?.Name == "SetAsset");
    }

    private static byte[] CreateSyntheticRuntimeAssembly(
        bool includeHookTargets,
        bool preExistingBootOnlyHook = false,
        bool includeUnityRef = false,
        bool includeBattleQuads = false)
    {
        using var assembly = AssemblyDefinition.CreateAssembly(
            new AssemblyNameDefinition("AstralParty.Runtime", new Version(1, 0, 0, 0)),
            "AstralParty.Runtime.dll",
            ModuleKind.Dll);
        var module = assembly.MainModule;
        var corlib = EnsureMscorlibReference(module);
        if (includeUnityRef)
        {
            module.AssemblyReferences.Add(new AssemblyNameReference("UnityEngine.CoreModule", new Version(0, 0, 0, 0)));
        }

        var voidType = module.TypeSystem.Void;
        var objType = module.TypeSystem.Object;
        var strType = module.TypeSystem.String;
        var i4Type = module.TypeSystem.Int32;
        var u4Type = module.TypeSystem.UInt32;

        if (preExistingBootOnlyHook)
        {
            var root = module.Types.Single(t => t.Name == "<Module>");
            var oldHook = new MethodDefinition("__CesiumAndroidLoad", MethodAttributes.Private | MethodAttributes.Static, voidType);
            oldHook.Body.GetILProcessor().Emit(OpCodes.Ret);
            root.Methods.Add(oldHook);

            var cctor = new MethodDefinition(
                ".cctor",
                MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName,
                voidType);
            var cil = cctor.Body.GetILProcessor();
            cil.Emit(OpCodes.Call, oldHook);
            cil.Emit(OpCodes.Ret);
            root.Methods.Add(cctor);
        }

        if (includeHookTargets)
        {
            var valueTypeRef = new TypeReference("System", "ValueType", module, corlib);
            var uniTask = new TypeDefinition("Cysharp.Threading.Tasks", "UniTask", TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, valueTypeRef);
            module.Types.Add(uniTask);

            var nTexture = new TypeDefinition("FairyGUI", "NTexture", TypeAttributes.Public, objType);
            module.Types.Add(nTexture);

            var openAction1 = new TypeReference("System", "Action`1", module, corlib);
            openAction1.GenericParameters.Add(new GenericParameter("T", openAction1));
            var actionNTex = new GenericInstanceType(openAction1);
            actionNTex.GenericArguments.Add(nTexture);
            var action0 = new TypeReference("System", "Action", module, corlib);

            var texMgr = new TypeDefinition("UI", "TextureManager", TypeAttributes.Public, objType);
            var asyncLoad = new MethodDefinition("AsyncLoad", MethodAttributes.Public, uniTask);
            asyncLoad.Parameters.Add(new ParameterDefinition("url", ParameterAttributes.None, strType));
            asyncLoad.Parameters.Add(new ParameterDefinition("onSucceeded", ParameterAttributes.None, actionNTex));
            asyncLoad.Parameters.Add(new ParameterDefinition("onFailed", ParameterAttributes.None, action0));
            var retLocal = new VariableDefinition(uniTask);
            asyncLoad.Body.Variables.Add(retLocal);
            asyncLoad.Body.InitLocals = true;
            var til = asyncLoad.Body.GetILProcessor();
            til.Emit(OpCodes.Ldloca, retLocal);
            til.Emit(OpCodes.Initobj, uniTask);
            til.Emit(OpCodes.Ldloc, retLocal);
            til.Emit(OpCodes.Ret);
            texMgr.Methods.Add(asyncLoad);
            module.Types.Add(texMgr);

            var audioMgr = new TypeDefinition("Core", "AudioManager", TypeAttributes.Public, objType);
            var send2 = new MethodDefinition("SendEvent", MethodAttributes.Public, u4Type);
            send2.Parameters.Add(new ParameterDefinition("id", ParameterAttributes.None, i4Type));
            send2.Parameters.Add(new ParameterDefinition("go", ParameterAttributes.None, objType));
            var s2il = send2.Body.GetILProcessor();
            s2il.Emit(OpCodes.Ldc_I4_0);
            s2il.Emit(OpCodes.Ret);
            audioMgr.Methods.Add(send2);
            module.Types.Add(audioMgr);

            var commonUi = new TypeDefinition("UI", "CommonUIManager", TypeAttributes.Public, objType);
            var renderCard = new MethodDefinition("RendererCardContent", MethodAttributes.Public | MethodAttributes.Static, voidType);
            renderCard.Parameters.Add(new ParameterDefinition("com_card", ParameterAttributes.None, objType));
            renderCard.Parameters.Add(new ParameterDefinition("cardView", ParameterAttributes.None, objType));
            renderCard.Body.GetILProcessor().Emit(OpCodes.Ret);
            commonUi.Methods.Add(renderCard);
            module.Types.Add(commonUi);
        }

        if (includeBattleQuads)
        {
            var ext = new TypeDefinition("CriWare.Assets", "CriManaPlayerExtentionForAsset", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, objType);
            var extSetAsset = new MethodDefinition("SetAsset", MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Boolean);
            extSetAsset.Parameters.Add(new ParameterDefinition("player", ParameterAttributes.None, objType));
            extSetAsset.Parameters.Add(new ParameterDefinition("asset", ParameterAttributes.None, objType));
            extSetAsset.Parameters.Add(new ParameterDefinition("mode", ParameterAttributes.None, i4Type));
            var eil = extSetAsset.Body.GetILProcessor();
            eil.Emit(OpCodes.Ldc_I4_0);
            eil.Emit(OpCodes.Ret);
            ext.Methods.Add(extSetAsset);
            module.Types.Add(ext);

            foreach (var quadName in new[] { "BattleFullScreenQuad", "BattleCustomVideoQuad" })
            {
                var quad = new TypeDefinition("Core.Unit", quadName, TypeAttributes.Public, objType);
                var play = new MethodDefinition("Play", MethodAttributes.Public | MethodAttributes.Static, module.TypeSystem.Boolean);
                var pil = play.Body.GetILProcessor();
                pil.Emit(OpCodes.Ldnull);
                pil.Emit(OpCodes.Ldnull);
                pil.Emit(OpCodes.Ldc_I4_0);
                pil.Emit(OpCodes.Call, extSetAsset);
                pil.Emit(OpCodes.Ret);
                quad.Methods.Add(play);
                module.Types.Add(quad);
            }

            var ggraph = new TypeDefinition("UI", "CriManaMovieControllerForGGraph", TypeAttributes.Public, objType);
            var currentKeyField = new FieldDefinition("CurrentVideoKey", FieldAttributes.Public, strType);
            ggraph.Fields.Add(currentKeyField);

            var getPlayer = new MethodDefinition("get_player", MethodAttributes.Public, objType);
            var gpil = getPlayer.Body.GetILProcessor();
            gpil.Emit(OpCodes.Ldnull);
            gpil.Emit(OpCodes.Ret);
            ggraph.Methods.Add(getPlayer);

            var manualInit = new MethodDefinition("PlayerManualInitialize", MethodAttributes.Public, voidType);
            manualInit.Body.GetILProcessor().Emit(OpCodes.Ret);
            ggraph.Methods.Add(manualInit);

            var graphSetAsset = new MethodDefinition("SetAsset", MethodAttributes.Public, voidType);
            graphSetAsset.Parameters.Add(new ParameterDefinition("key", ParameterAttributes.None, strType));
            graphSetAsset.Parameters.Add(new ParameterDefinition("asset", ParameterAttributes.None, objType));
            var gsil = graphSetAsset.Body.GetILProcessor();
            var skipInit = gsil.Create(OpCodes.Ldarg_0);
            gsil.Emit(OpCodes.Ldarg_0);
            gsil.Emit(OpCodes.Ldarg_1);
            gsil.Emit(OpCodes.Stfld, currentKeyField);
            gsil.Emit(OpCodes.Ldarg_0);
            gsil.Emit(OpCodes.Call, getPlayer);
            gsil.Emit(OpCodes.Brtrue_S, skipInit);
            gsil.Emit(OpCodes.Ldarg_0);
            gsil.Emit(OpCodes.Call, manualInit);
            gsil.Append(skipInit);
            gsil.Emit(OpCodes.Call, getPlayer);
            gsil.Emit(OpCodes.Ldarg_2);
            gsil.Emit(OpCodes.Ldc_I4_0);
            gsil.Emit(OpCodes.Call, extSetAsset);
            gsil.Emit(OpCodes.Pop);
            gsil.Emit(OpCodes.Ret);
            ggraph.Methods.Add(graphSetAsset);
            module.Types.Add(ggraph);
        }

        using var ms = new MemoryStream();
        assembly.Write(ms);
        return ms.ToArray();
    }

    private static byte[] CreateSyntheticReferenceAssembly()
    {
        using var assembly = AssemblyDefinition.CreateAssembly(
            new AssemblyNameDefinition("AstralParty.Runtime", new Version(1, 0, 0, 0)),
            "AstralParty.Runtime.dll",
            ModuleKind.Dll);
        var module = assembly.MainModule;
        EnsureMscorlibReference(module);
        var objType = module.TypeSystem.Object;
        var voidType = module.TypeSystem.Void;

        var bridge = new TypeDefinition("CesiumLoader.Mobile", "BootstrapBridge", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed, objType);
        var started = new FieldDefinition("started", FieldAttributes.Private | FieldAttributes.Static, module.TypeSystem.Boolean);
        var tick = new MethodDefinition("Tick", MethodAttributes.Public | MethodAttributes.Static, voidType);
        tick.Body.GetILProcessor().Emit(OpCodes.Ret);
        bridge.Fields.Add(started);
        bridge.Methods.Add(tick);
        module.Types.Add(bridge);

        var login = new TypeDefinition("Core.Scene", "LoginSceneController", TypeAttributes.Public, objType);
        var awake = new MethodDefinition("Awake", MethodAttributes.Private, voidType);
        var il = awake.Body.GetILProcessor();
        il.Emit(OpCodes.Call, tick);
        il.Emit(OpCodes.Ret);
        login.Methods.Add(awake);
        module.Types.Add(login);

        using var ms = new MemoryStream();
        assembly.Write(ms);
        return ms.ToArray();
    }

    private static AssemblyNameReference EnsureMscorlibReference(ModuleDefinition module)
    {
        var existing = module.AssemblyReferences.FirstOrDefault(r => r.Name == "mscorlib");
        if (existing != null) return existing;
        var mscorlib = new AssemblyNameReference("mscorlib", new Version(4, 0, 0, 0));
        module.AssemblyReferences.Add(mscorlib);
        return mscorlib;
    }
}
