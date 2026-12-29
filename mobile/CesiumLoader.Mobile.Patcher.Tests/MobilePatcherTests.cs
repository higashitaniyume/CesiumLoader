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
        Assert.Contains(hooksType.Methods, m => m.Name == "InterceptSetAsset");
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
