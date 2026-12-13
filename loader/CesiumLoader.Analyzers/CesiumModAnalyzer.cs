using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace CesiumLoader.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class CesiumModAnalyzer : DiagnosticAnalyzer
    {
        private const string CategoryHybridClr = "HybridCLR";
        private const string CategoryRpc = "CesiumLoader.RPC";
        private const string CategoryUnity = "CesiumLoader.UnityInterop";
        private const string CategoryConfig = "CesiumLoader.Config";

        public static readonly DiagnosticDescriptor StrippedBclRule = new DiagnosticDescriptor(
            id: DiagnosticIds.StrippedBclApi,
            title: "HybridCLR AOT-stripped BCL member",
            messageFormat: "'{0}' 在 HybridCLR 热更环境中会被 AOT 裁剪（JIT 期抛 MissingMethodException 且同方法 try/catch 无法捕获）或返回空值；{1}",
            category: CategoryHybridClr,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor StrippedIoRule = new DiagnosticDescriptor(
            id: DiagnosticIds.StrippedIoType,
            title: "Unsupported HybridCLR System.IO type",
            messageFormat: "'{0}' 在 HybridCLR 热更环境中 BCL 支持不完整（实机易抛 MethodNotFind）；请改用单参数 File.ReadAllText / File.WriteAllText / File.AppendAllText / File.ReadAllBytes 或 CesiumLoader.SDK.IO.Path (SdkPath)",
            category: CategoryHybridClr,
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor ManagedRpcRule = new DiagnosticDescriptor(
            id: DiagnosticIds.ManagedRpcOverwrite,
            title: "Do not overwrite SDK-managed RPC callback directly",
            messageFormat: "'{0}' 已由 CesiumLoader.SDK.Gameplay.GameEvents 自动接管并每秒重挂；直接覆写会形成递归包装链导致栈溢出，请改用 GameEvents 对应事件",
            category: CategoryRpc,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor UnityECallInTryRule = new DiagnosticDescriptor(
            id: DiagnosticIds.UnityECallInTryBlock,
            title: "Unity ECall inside same-method try block",
            messageFormat: "在 try 块内直接调用 Unity ECall '{0}' 无法捕获 JIT 期 SecurityException；请改用 SDK 安全封装，或将 ECall 拆入单独的 [MethodImpl(MethodImplOptions.NoInlining)] 方法",
            category: CategoryUnity,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor HotkeyNamingRule = new DiagnosticDescriptor(
            id: DiagnosticIds.HotkeyConfigNaming,
            title: "Hotkey config key should end with 'Key'",
            messageFormat: "快捷键配置项 '{0}' 未以 'Key' 结尾；AstralParty.Toys 配置界面仅将 'Key' 后缀字段识别为按键捕获控件",
            category: CategoryConfig,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public static readonly DiagnosticDescriptor DirectRpcCallbackRule = new DiagnosticDescriptor(
            id: DiagnosticIds.DirectRpcCallbackOverwrite,
            title: "Prefer RpcCallbackHub over direct S2C RPC callback assignment",
            messageFormat: "直接覆写下行 RPC 回调槽位 '{0}' 易与其它模组互相抢占或形成循环递归导致栈溢出；请改用 CesiumLoader.SDK.Networking.RpcCallbackHub.Subscribe / Intercept",
            category: CategoryRpc,
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(
                StrippedBclRule,
                StrippedIoRule,
                ManagedRpcRule,
                UnityECallInTryRule,
                HotkeyNamingRule,
                DirectRpcCallbackRule);

        private static readonly HashSet<string> StrippedIoTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "System.IO.FileStream",
            "System.IO.StreamReader",
            "System.IO.StreamWriter",
            "System.IO.FileInfo",
            "System.IO.DirectoryInfo"
        };

        private static readonly HashSet<string> StrippedFileStreamMethods = new HashSet<string>(StringComparer.Ordinal)
        {
            "Open",
            "OpenRead",
            "OpenWrite",
            "Create",
            "OpenText",
            "CreateText",
            "AppendText"
        };

        private static readonly HashSet<string> SdkManagedRpcMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "OnPredictActionS2CServerCallBackAsync",
            "OnBattleUseCardS2CServerCallBackAsync",
            "OnUseEffectCardS2CServerCallBackAsync",
            "OnUseQuickCardS2CServerCallBackAsync",
            "OnSelectRelicS2CServerCallBackAsync",
            "OnRoomHeroCardChangeS2CServerCallBackAsync",
            "OnThrowDiceResultS2CServerCallBackAsync",
            "OnSelectRewardCardS2CServerCallBackAsync",
            "OnSyncRelicsS2CServerCallBackAsync",
            "OnUpdateHeroAttrS2CServerCallBackAsync",
            "OnBattleS2CServerCallBackAsync",
            "OnBattleThrowDiceS2CServerCallBackAsync",
            "OnMoveS2CServerCallBackAsync",
            "OnPVEShopBuyS2CServerCallBackAsync",
            "OnShopBuyS2CServerCallBackAsync",
            "OnKillMessageS2CServerCallBackAsync",
            "OnMatchSuccessS2CServerCallBackAsync",
            "OnStartGameS2CServerCallBackAsync",
            "OnAffirmHeroS2CServerCallBackAsync",
            "OnGameFinishS2CServerCallBackAsync"
        };

        private static readonly HashSet<string> UnityECallTypesAllMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine.Time",
            "UnityEngine.Cursor",
            "UnityEngine.Screen",
            "UnityEngine.Camera",
            "UnityEngine.Transform",
            "UnityEngine.GameObject",
            "UnityEngine.Resources",
            "UnityEngine.Application",
            "UnityEngine.Debug",
            "UnityEngine.SceneManagement.SceneManager",
            "UnityEngine.SceneManagement.Scene"
        };

        private static readonly HashSet<string> UnityObjectECallMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "name",
            "GetInstanceID",
            "Destroy",
            "DestroyImmediate",
            "DontDestroyOnLoad"
        };

        private static readonly HashSet<string> UnityQuaternionECallMembers = new HashSet<string>(StringComparer.Ordinal)
        {
            "Euler",
            "LookRotation",
            "eulerAngles"
        };

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterCompilationStartAction(compilationStart =>
            {
                string asmName = compilationStart.Compilation.AssemblyName;
                if (IsExemptAssembly(asmName)) return;

                bool isSdkAssembly = string.Equals(asmName, "CesiumLoader.SDK", StringComparison.OrdinalIgnoreCase);

                compilationStart.RegisterSymbolAction(ctx => AnalyzeMethodSymbol(ctx), SymbolKind.Method);
                compilationStart.RegisterOperationAction(ctx => AnalyzeInvocation(ctx), OperationKind.Invocation);
                compilationStart.RegisterOperationAction(ctx => AnalyzeMemberReference(ctx),
                    OperationKind.PropertyReference, OperationKind.FieldReference, OperationKind.MethodReference);
                compilationStart.RegisterOperationAction(ctx => AnalyzeObjectCreation(ctx), OperationKind.ObjectCreation);

                if (!isSdkAssembly)
                {
                    compilationStart.RegisterOperationAction(ctx => AnalyzeAssignment(ctx),
                        OperationKind.SimpleAssignment, OperationKind.CompoundAssignment);
                }
            });
        }

        private static bool IsExemptAssembly(string assemblyName)
        {
            if (string.IsNullOrEmpty(assemblyName)) return false;
            if (assemblyName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase)) return true;
            if (assemblyName.EndsWith("SmokeTest", StringComparison.OrdinalIgnoreCase)) return true;
            return string.Equals(assemblyName, "apcsm", StringComparison.OrdinalIgnoreCase);
        }

        private static void AnalyzeMethodSymbol(SymbolAnalysisContext context)
        {
            var method = (IMethodSymbol)context.Symbol;
            if (method == null || !method.IsExtern) return;

            var attrs = method.GetAttributes();
            for (int i = 0; i < attrs.Length; i++)
            {
                var attrClass = attrs[i].AttributeClass;
                if (attrClass != null && string.Equals(GetFullTypeName(attrClass), "System.Runtime.InteropServices.DllImportAttribute", StringComparison.Ordinal))
                {
                    Location loc = method.Locations.Length > 0 ? method.Locations[0] : Location.None;
                    context.ReportDiagnostic(Diagnostic.Create(
                        StrippedBclRule,
                        loc,
                        "[DllImport] " + method.Name,
                        "HybridCLR 热更程序集缺乏 Managed2Native thunk，无法任意 P/Invoke；请通过原生加载器通道或 SDK 封装"));
                    return;
                }
            }
        }

        private static void AnalyzeObjectCreation(OperationAnalysisContext context)
        {
            var creation = (IObjectCreationOperation)context.Operation;
            if (creation.Type == null) return;

            string fullType = GetFullTypeName(creation.Type);
            if (StrippedIoTypes.Contains(fullType))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    StrippedIoRule,
                    creation.Syntax.GetLocation(),
                    fullType));
                return;
            }

            if (UnityECallTypesAllMembers.Contains(fullType)
                && !IsInsideUnityCallClass(context.ContainingSymbol)
                && IsInsideSameMethodTryStatement(creation.Syntax))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    UnityECallInTryRule,
                    creation.Syntax.GetLocation(),
                    "new " + fullType + "(...)"));
            }
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            var invocation = (IInvocationOperation)context.Operation;
            IMethodSymbol method = invocation.TargetMethod;
            if (method == null || method.ContainingType == null) return;

            string fullType = GetFullTypeName(method.ContainingType);
            string memberName = method.Name;

            // 1. CESIUM001: Stripped BCL methods
            string bclSuggestion = CheckStrippedBclMethod(fullType, memberName, method.Parameters.Length);
            if (bclSuggestion != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    StrippedBclRule,
                    invocation.Syntax.GetLocation(),
                    fullType + "." + memberName,
                    bclSuggestion));
                return;
            }

            // 2. CESIUM002: Stripped IO types & System.IO.File stream-returning factory methods
            if (StrippedIoTypes.Contains(fullType)
                || (string.Equals(fullType, "System.IO.File", StringComparison.Ordinal) && StrippedFileStreamMethods.Contains(memberName)))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    StrippedIoRule,
                    invocation.Syntax.GetLocation(),
                    fullType + "." + memberName));
                return;
            }

            // 3. CESIUM004: Unity ECall inside try/catch/finally block
            if (IsUnityECall(fullType, memberName) && !IsInsideUnityCallClass(context.ContainingSymbol) && IsInsideSameMethodTryStatement(invocation.Syntax))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    UnityECallInTryRule,
                    invocation.Syntax.GetLocation(),
                    fullType + "." + memberName));
            }

            // 4. CESIUM005: ModConfig hotkey naming
            if (string.Equals(fullType, "CesiumLoader.SDK.Configuration.ModConfig", StringComparison.Ordinal)
                && (string.Equals(memberName, "SetDefault", StringComparison.Ordinal)
                    || string.Equals(memberName, "Describe", StringComparison.Ordinal)))
            {
                CheckHotkeyConfigNaming(context, invocation);
            }
        }

        private static void AnalyzeMemberReference(OperationAnalysisContext context)
        {
            var memberRef = (IMemberReferenceOperation)context.Operation;
            ISymbol member = memberRef.Member;
            if (member == null || member.ContainingType == null) return;

            string fullType = GetFullTypeName(member.ContainingType);
            string memberName = member.Name;

            // 1. CESIUM001: Stripped BCL properties/fields
            string bclSuggestion = CheckStrippedBclMember(fullType, memberName);
            if (bclSuggestion != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    StrippedBclRule,
                    memberRef.Syntax.GetLocation(),
                    fullType + "." + memberName,
                    bclSuggestion));
                return;
            }

            // 2. CESIUM002: Stripped IO types
            if (StrippedIoTypes.Contains(fullType))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    StrippedIoRule,
                    memberRef.Syntax.GetLocation(),
                    fullType + "." + memberName));
                return;
            }

            // 3. CESIUM004: Unity ECall property inside try/catch/finally block
            if (IsUnityECall(fullType, memberName) && !IsInsideUnityCallClass(context.ContainingSymbol) && IsInsideSameMethodTryStatement(memberRef.Syntax))
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    UnityECallInTryRule,
                    memberRef.Syntax.GetLocation(),
                    fullType + "." + memberName));
            }
        }

        private static void AnalyzeAssignment(OperationAnalysisContext context)
        {
            var assignment = (IAssignmentOperation)context.Operation;
            if (assignment.Target is IMemberReferenceOperation targetMember && targetMember.Member != null)
            {
                string memberName = targetMember.Member.Name;
                var ns = targetMember.Member.ContainingType?.ContainingNamespace;
                if (ns != null && !ns.IsGlobalNamespace)
                {
                    string nsText = ns.ToDisplayString();
                    if (!nsText.StartsWith("Core.Net", StringComparison.Ordinal)) return;
                }

                if (SdkManagedRpcMembers.Contains(memberName))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        ManagedRpcRule,
                        assignment.Syntax.GetLocation(),
                        memberName));
                    return;
                }

                if (memberName.StartsWith("On", StringComparison.Ordinal)
                    && memberName.EndsWith("ServerCallBackAsync", StringComparison.Ordinal))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DirectRpcCallbackRule,
                        assignment.Syntax.GetLocation(),
                        memberName));
                }
            }
        }

        private static void CheckHotkeyConfigNaming(OperationAnalysisContext context, IInvocationOperation invocation)
        {
            if (invocation.Arguments.Length < 2) return;

            IOperation keyArg = invocation.Arguments[0].Value;
            if (!keyArg.ConstantValue.HasValue || !(keyArg.ConstantValue.Value is string keyName) || string.IsNullOrEmpty(keyName))
                return;

            if (keyName.EndsWith("Key", StringComparison.Ordinal))
                return;

            bool looksLikeHotkey = false;
            IOperation secondArg = invocation.Arguments[1].Value;
            ITypeSymbol valType = secondArg?.Type;
            if (valType != null && string.Equals(GetFullTypeName(valType), "UnityEngine.KeyCode", StringComparison.Ordinal))
            {
                looksLikeHotkey = true;
            }
            else if (keyName.EndsWith("Hotkey", StringComparison.OrdinalIgnoreCase)
                || keyName.EndsWith("Shortcut", StringComparison.OrdinalIgnoreCase)
                || keyName.EndsWith("Keybind", StringComparison.OrdinalIgnoreCase))
            {
                // 排除 bool/数值开关（例如 enableHotkey = true），仅对 string 默认值或 Describe 调用触发提示。
                if (valType == null || valType.SpecialType == SpecialType.System_String
                    || string.Equals(invocation.TargetMethod.Name, "Describe", StringComparison.Ordinal))
                {
                    looksLikeHotkey = true;
                }
            }

            if (looksLikeHotkey)
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    HotkeyNamingRule,
                    keyArg.Syntax.GetLocation(),
                    keyName));
            }
        }

        private static string CheckStrippedBclMethod(string fullType, string methodName, int paramCount)
        {
            if (string.Equals(fullType, "System.Reflection.Assembly", StringComparison.Ordinal))
            {
                if (string.Equals(methodName, "GetExportedTypes", StringComparison.Ordinal))
                    return "请改用 CesiumLoader.SDK.Runtime.RuntimeAssemblyService.FindType / GetTypes（避免直接调用 GetExportedTypes 或读取 ReflectionTypeLoadException.Types）";
                if (string.Equals(methodName, "ReflectionOnlyLoad", StringComparison.Ordinal)
                    || string.Equals(methodName, "ReflectionOnlyLoadFrom", StringComparison.Ordinal))
                    return "反射专用加载 API 在热更环境不存在";
                if (string.Equals(methodName, "GetType", StringComparison.Ordinal) && paramCount >= 2)
                    return "请改用单参数 GetType(string) 或 CesiumLoader.SDK.Runtime.RuntimeAssemblyService.FindType";
            }

            if (string.Equals(fullType, "System.Type", StringComparison.Ordinal))
            {
                if (string.Equals(methodName, "GetType", StringComparison.Ordinal) && paramCount >= 2)
                    return "请改用单参数 Type.GetType(string) 或 CesiumLoader.SDK.Runtime.RuntimeAssemblyService.FindType";
            }

            if (string.Equals(fullType, "System.DateTimeOffset", StringComparison.Ordinal))
            {
                if (string.Equals(methodName, "ToUnixTimeMilliseconds", StringComparison.Ordinal)
                    || string.Equals(methodName, "ToUnixTimeSeconds", StringComparison.Ordinal))
                    return "请改用 DateTime.UtcNow.Ticks 自行换算";
            }

            if (string.Equals(fullType, "System.Threading.ManualResetEventSlim", StringComparison.Ordinal)
                && string.Equals(methodName, "Wait", StringComparison.Ordinal))
            {
                return "请改用 Interlocked + Thread.Sleep 轮询或 UniTask";
            }

            if (string.Equals(fullType, "System.Threading.Volatile", StringComparison.Ordinal)
                && (string.Equals(methodName, "Read", StringComparison.Ordinal) || string.Equals(methodName, "Write", StringComparison.Ordinal)))
            {
                return "请改用 volatile 字段或 Interlocked";
            }

            if (string.Equals(fullType, "System.Threading.Monitor", StringComparison.Ordinal)
                && string.Equals(methodName, "TryEnter", StringComparison.Ordinal))
            {
                return "请改用标准 lock 语句";
            }

            if (string.Equals(fullType, "System.Reflection.EventInfo", StringComparison.Ordinal)
                && (string.Equals(methodName, "AddEventHandler", StringComparison.Ordinal)
                    || string.Equals(methodName, "RemoveEventHandler", StringComparison.Ordinal)))
            {
                return "请改用 GetMethod(\"add_.../remove_...\").Invoke";
            }

            return null;
        }

        private static string CheckStrippedBclMember(string fullType, string memberName)
        {
            if (string.Equals(fullType, "System.Reflection.Assembly", StringComparison.Ordinal))
            {
                switch (memberName)
                {
                    case "ManifestModule":
                    case "EscapedCodeBase":
                    case "CodeBase":
                    case "GlobalAssemblyCache":
                    case "DefinedTypes":
                        return "避免在热更侧访问该反射成员";
                    case "Location":
                        return "请改用 CesiumLoader.SDK.IO.Path (SdkPath) 或 CESIUM_* 环境变量定位路径";
                }
            }

            if (string.Equals(fullType, "System.Reflection.ReflectionTypeLoadException", StringComparison.Ordinal)
                && string.Equals(memberName, "Types", StringComparison.Ordinal))
            {
                return "ReflectionTypeLoadException.Types 在 HybridCLR 中被裁剪；请直接捕获异常并跳过该程序集";
            }

            if ((string.Equals(fullType, "System.AppDomain", StringComparison.Ordinal)
                 || string.Equals(fullType, "System.AppContext", StringComparison.Ordinal))
                && string.Equals(memberName, "BaseDirectory", StringComparison.Ordinal))
            {
                return "请改用 CesiumLoader.SDK.IO.Path (SdkPath) 或 CESIUM_* 环境变量定位目录";
            }

            return null;
        }

        private static bool IsUnityECall(string fullType, string memberName)
        {
            if (UnityECallTypesAllMembers.Contains(fullType))
                return true;

            if (string.Equals(fullType, "UnityEngine.Object", StringComparison.Ordinal))
                return UnityObjectECallMembers.Contains(memberName);

            if (string.Equals(fullType, "UnityEngine.Quaternion", StringComparison.Ordinal))
                return UnityQuaternionECallMembers.Contains(memberName);

            return false;
        }

        private static bool IsInsideUnityCallClass(ISymbol containingSymbol)
        {
            var type = containingSymbol as INamedTypeSymbol ?? containingSymbol?.ContainingType;
            while (type != null)
            {
                if (string.Equals(GetFullTypeName(type), "CesiumLoader.SDK.Internals.UnityCall", StringComparison.Ordinal))
                    return true;
                type = type.ContainingType;
            }
            return false;
        }

        private static bool IsInsideSameMethodTryStatement(SyntaxNode node)
        {
            SyntaxNode current = node;
            while (current != null)
            {
                if (current is BaseMethodDeclarationSyntax
                    || current is LocalFunctionStatementSyntax
                    || current is AnonymousFunctionExpressionSyntax
                    || current is AccessorDeclarationSyntax)
                {
                    return false;
                }

                if (current is TryStatementSyntax)
                {
                    return true;
                }

                current = current.Parent;
            }
            return false;
        }

        private static string GetFullTypeName(ITypeSymbol type)
        {
            if (type == null) return string.Empty;
            if (type.ContainingType != null)
                return GetFullTypeName(type.ContainingType) + "+" + type.Name;
            var ns = type.ContainingNamespace;
            if (ns == null || ns.IsGlobalNamespace)
                return type.Name;
            return ns.ToDisplayString() + "." + type.Name;
        }
    }
}
