using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CesiumLoader.Analyzers;
using CesiumLoader.SDK.Configuration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class AnalyzerTests
    {
        private static async Task<ImmutableArray<Diagnostic>> AnalyzeAsync(string source, string assemblyName = "TestSampleMod")
        {
            var tree = CSharpSyntaxTree.ParseText(source);
            var refs = new List<MetadataReference>();
            string trusted = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
            if (!string.IsNullOrEmpty(trusted))
            {
                foreach (string path in trusted.Split(Path.PathSeparator))
                {
                    if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        refs.Add(MetadataReference.CreateFromFile(path));
                }
            }
            else
            {
                refs.Add(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
                refs.Add(MetadataReference.CreateFromFile(typeof(File).Assembly.Location));
                refs.Add(MetadataReference.CreateFromFile(typeof(Assembly).Assembly.Location));
            }

            refs.Add(MetadataReference.CreateFromFile(typeof(ModConfig).Assembly.Location));
            refs.Add(MetadataReference.CreateFromFile(typeof(UnityEngine.KeyCode).Assembly.Location));

            var compilation = CSharpCompilation.Create(
                assemblyName,
                new[] { tree },
                refs,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new CesiumModAnalyzer());
            var withAnalyzers = compilation.WithAnalyzers(analyzers);
            var diagnostics = await withAnalyzers.GetAnalyzerDiagnosticsAsync();
            return diagnostics;
        }

        [Fact]
        public async Task Reports_CESIUM001_OnStrippedBclMembers()
        {
            const string code = @"
using System;
using System.Reflection;

public class BadMod
{
    public void Run()
    {
        var asm = typeof(BadMod).Assembly;
        var mod = asm.ManifestModule;
        var loc = asm.Location;
        var bd = AppDomain.CurrentDomain.BaseDirectory;
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var t = Type.GetType(""Foo"", false);
    }
}";
            var diags = await AnalyzeAsync(code);
            var ids = diags.Where(d => d.Id == DiagnosticIds.StrippedBclApi).ToList();
            Assert.Equal(5, ids.Count);
            Assert.All(ids, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        }

        [Fact]
        public async Task Reports_CESIUM002_OnStrippedIoTypes()
        {
            const string code = @"
using System.IO;

public class BadIoMod
{
    public long Run(string path)
    {
        using (var sr = new StreamReader(path))
        {
            sr.ReadToEnd();
        }
        return new FileInfo(path).Length;
    }
}";
            var diags = await AnalyzeAsync(code);
            var ids = diags.Where(d => d.Id == DiagnosticIds.StrippedIoType).ToList();
            Assert.NotEmpty(ids);
            Assert.All(ids, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        }

        [Fact]
        public async Task Reports_CESIUM003_OnSdkManagedRpcAssignment()
        {
            const string code = @"
using System;

public class FakeRpc
{
    public Action OnPredictActionS2CServerCallBackAsync { get; set; }
}

public class BadRpcMod
{
    public void Hook(FakeRpc rpc)
    {
        rpc.OnPredictActionS2CServerCallBackAsync = () => { };
    }
}";
            var diags = await AnalyzeAsync(code);
            var diag = Assert.Single(diags, d => d.Id == DiagnosticIds.ManagedRpcOverwrite);
            Assert.Equal(DiagnosticSeverity.Warning, diag.Severity);
            Assert.DoesNotContain(diags, d => d.Id == DiagnosticIds.DirectRpcCallbackOverwrite);
        }

        [Fact]
        public async Task Reports_CESIUM006_OnUnmanagedDirectRpcCallbackAssignment()
        {
            const string code = @"
using System;

namespace Core.Net
{
    public class RoundStartS2CRPC
    {
        public Action OnRoundStartS2CServerCallBackAsync;
    }
}

namespace ThirdParty.Net
{
    public class CustomHolder
    {
        public Action OnRoundStartS2CServerCallBackAsync;
    }
}

public class BadDirectRpcMod
{
    public void Hook(Core.Net.RoundStartS2CRPC rpc, ThirdParty.Net.CustomHolder other)
    {
        rpc.OnRoundStartS2CServerCallBackAsync = () => { };
        other.OnRoundStartS2CServerCallBackAsync = () => { };
    }
}";
            var diags = await AnalyzeAsync(code);
            var diag = Assert.Single(diags, d => d.Id == DiagnosticIds.DirectRpcCallbackOverwrite);
            Assert.Equal(DiagnosticSeverity.Warning, diag.Severity);
            Assert.DoesNotContain(diags, d => d.Id == DiagnosticIds.ManagedRpcOverwrite);
        }

        [Fact]
        public async Task Reports_CESIUM004_OnUnityECallInsideTryBlock()
        {
            const string code = @"
using UnityEngine;

public class BadUnityMod
{
    public float Bad()
    {
        try { return Time.deltaTime; }
        catch { return 0f; }
    }

    public float SafeOutsideTry()
    {
        return Time.deltaTime;
    }
}";
            var diags = await AnalyzeAsync(code);
            var diag = Assert.Single(diags, d => d.Id == DiagnosticIds.UnityECallInTryBlock);
            Assert.Equal(DiagnosticSeverity.Warning, diag.Severity);
        }

        [Fact]
        public async Task Reports_CESIUM005_OnHotkeyConfigWithoutKeySuffix()
        {
            const string code = @"
using CesiumLoader.SDK.Configuration;
using UnityEngine;

public class ConfigMod
{
    public void Init(ModConfig cfg)
    {
        cfg.SetDefault(""toggleHotkey"", ""F1"");
        cfg.SetDefault(""focusBind"", KeyCode.X);
        cfg.SetDefault(""toggleKey"", KeyCode.F1);
    }
}";
            var diags = await AnalyzeAsync(code);
            var ids = diags.Where(d => d.Id == DiagnosticIds.HotkeyConfigNaming).ToList();
            Assert.Equal(2, ids.Count);
            Assert.All(ids, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        }

        [Fact]
        public async Task CleanSafeMod_HasZeroDiagnostics()
        {
            const string code = @"
using System;
using System.IO;
using CesiumLoader.SDK.Configuration;

public class CleanMod
{
    [ModConfigDefaults]
    public static void Defaults(ModConfig cfg)
    {
        cfg.SetDefault(""enabled"", true);
        cfg.SetDefault(""focusKey"", ""X"");
    }

    public string Run(string path)
    {
        long now = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        return File.Exists(path) ? File.ReadAllText(path) + now : string.Empty;
    }
}";
            var diags = await AnalyzeAsync(code);
            Assert.Empty(diags);
        }

        [Fact]
        public async Task Exempts_TestAssemblies()
        {
            const string code = @"
using System.IO;

public class SomeTestHelper
{
    public long Size(string p) => new FileInfo(p).Length;
}";
            var diags = await AnalyzeAsync(code, assemblyName: "MyMod.Tests");
            Assert.Empty(diags);
        }

        [Fact]
        public void ModConfig_ExportJson_PlacesCommentsLast()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "cesium-cfg-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                ModConfig.ClearCache();
                var cfg = ModConfig.ForModId("ExportTestMod", tempDir);
                cfg.SetDefault("enabled", true, ConfigDoc.Of("开启", "開啟", "Enable", "有効"));
                cfg.SetDefault("focusKey", "X", ConfigDoc.All("Focus hotkey"));

                string json = cfg.ExportJson();
                int enabledIdx = json.IndexOf("\"enabled\"", StringComparison.Ordinal);
                int commentsIdx = json.IndexOf("\"_comments\"", StringComparison.Ordinal);
                Assert.True(enabledIdx >= 0 && commentsIdx > enabledIdx);
                Assert.Contains("\"zh-Hans\"", json);
                Assert.Contains("\"ja\"", json);
            }
            finally
            {
                ModConfig.ClearCache();
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
    }
}
