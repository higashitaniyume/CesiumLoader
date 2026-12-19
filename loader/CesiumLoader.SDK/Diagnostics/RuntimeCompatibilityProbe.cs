using System;
using System.Collections.Generic;
using System.Threading;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Diagnostics
{
    /// <summary>运行时环境兼容性探测报告。</summary>
    public sealed class RuntimeCompatibilityReport
    {
        /// <summary>探测时刻(UTC)。</summary>
        public string CapturedUtc;

        /// <summary>在 AstralParty.Runtime 中发现的疑似第三方静态 IL 补丁类型名。</summary>
        public List<string> ForeignRuntimePatchTypes = new List<string>();

        /// <summary>在当前 AppDomain 中发现的共存第三方加载器/补丁框架程序集名。</summary>
        public List<string> ForeignFrameworkAssemblies = new List<string>();

        /// <summary>关键运行时资源接口完整性告警。</summary>
        public List<string> RuntimeIntegrityWarnings = new List<string>();

        /// <summary>是否检测到任何已知兼容性风险。</summary>
        public bool HasIssues
        {
            get
            {
                return ForeignRuntimePatchTypes.Count > 0
                    || ForeignFrameworkAssemblies.Count > 0
                    || RuntimeIntegrityWarnings.Count > 0;
            }
        }

        /// <summary>汇总为可供日志与 RuntimeDump 展示的告警行。</summary>
        public List<string> BuildWarningLines()
        {
            var lines = new List<string>();
            if (ForeignRuntimePatchTypes.Count > 0)
            {
                lines.Add("检测到游戏热更程序集 AstralParty.Runtime 内存在第三方静态补丁类型 ("
                    + ForeignRuntimePatchTypes.Count + " 个): "
                    + FormatPreview(ForeignRuntimePatchTypes, 8)
                    + "。混用其他加载器或离线补丁可能导致贴图/卡面替换失效、钩子被覆盖或异常归因偏移，请先还原游戏热更缓存并避免多加载器共存。");
            }
            if (ForeignFrameworkAssemblies.Count > 0)
            {
                lines.Add("检测到进程内共存第三方模组框架/补丁程序集 ("
                    + ForeignFrameworkAssemblies.Count + " 个): "
                    + FormatPreview(ForeignFrameworkAssemblies, 8)
                    + "。多套加载器同时运行可能导致钩子互相覆盖或未定义行为。");
            }
            for (int i = 0; i < RuntimeIntegrityWarnings.Count; i++)
            {
                lines.Add(RuntimeIntegrityWarnings[i]);
            }
            return lines;
        }

        private static string FormatPreview(List<string> items, int maxItems)
        {
            if (items == null || items.Count == 0) return string.Empty;
            int count = Math.Min(items.Count, maxItems);
            var parts = new string[count];
            for (int i = 0; i < count; i++) parts[i] = items[i];
            string joined = string.Join(", ", parts);
            if (items.Count > maxItems) joined += " ...";
            return joined;
        }
    }

    /// <summary>
    /// 启动期运行时兼容性探针：在不阻塞模组启动的前提下，主动识别
    /// (1) 被第三方离线补丁静态注入到 <c>AstralParty.Runtime</c> 的补丁类型、
    /// (2) 进程内共存的第三方模组框架/Detour 程序集、
    /// (3) 核心贴图编解码接口与缓存字段是否完整。
    /// 正常纯净环境下静默通过；检出异常时输出明确的 <c>[WRN] [COMPAT]</c> 诊断线索。
    /// </summary>
    public static class RuntimeCompatibilityProbe
    {
        private const string Tag = "COMPAT";

        private static readonly string[] ForeignFrameworkPrefixes =
        {
            "BepInEx",
            "MelonLoader",
            "0Harmony",
            "HarmonyLib",
            "MonoMod.RuntimeDetour",
            "MonoMod.Utils",
            "AstralPartyMod",
            "XingShu"
        };

        private static int _runOnceDone;
        private static RuntimeCompatibilityReport _latestReport;

        /// <summary>最近一次探测报告（未运行前为 null）。</summary>
        public static RuntimeCompatibilityReport LatestReport
        {
            get { return _latestReport; }
        }

        /// <summary>
        /// 执行一次运行时兼容性探测（幂等）。
        /// 仅在 <c>AstralParty.Runtime</c> 已加载后才执行并锁存，避免在启动早期或无游戏环境的离线测试中误判。
        /// </summary>
        public static RuntimeCompatibilityReport RunOnce()
        {
            if (_latestReport != null) return _latestReport;
            if (!RuntimeAssemblyService.IsAssemblyLoaded("AstralParty.Runtime")) return null;
            if (Interlocked.CompareExchange(ref _runOnceDone, 1, 0) != 0) return _latestReport;

            try
            {
                var assemblies = RuntimeAssemblyService.GetAssemblyNames();
                var runtimeTypes = RuntimeAssemblyService.GetTypeNames("AstralParty.Runtime");
                bool decoderOk = AssetGateway.IsTextureDecoderAvailable;
                bool cacheFieldOk = AssetGateway.IsTextureCacheFieldResolved;

                var report = Analyze(assemblies, runtimeTypes, decoderOk, cacheFieldOk);
                _latestReport = report;

                if (report.HasIssues)
                {
                    var lines = report.BuildWarningLines();
                    for (int i = 0; i < lines.Count; i++)
                        SdkLog.Warn(Tag, lines[i]);
                }
                else
                {
                    SdkLog.Debug(Tag, "运行时兼容性检查通过 (AstralParty.Runtime 类型=" + runtimeTypes.Count + ")");
                }

                return report;
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, "运行时兼容性探测跳过: " + ex.Message);
                return null;
            }
        }

        /// <summary>纯逻辑分析入口（供离线单元测试覆盖全部判定分支）。</summary>
        internal static RuntimeCompatibilityReport Analyze(
            IEnumerable<string> loadedAssemblyNames,
            IEnumerable<string> runtimeTypeFullNames,
            bool textureDecoderAvailable,
            bool textureCacheFieldResolved)
        {
            var report = new RuntimeCompatibilityReport
            {
                CapturedUtc = DateTime.UtcNow.ToString("o")
            };

            if (runtimeTypeFullNames != null)
            {
                var seenTypes = new HashSet<string>(StringComparer.Ordinal);
                foreach (var fullName in runtimeTypeFullNames)
                {
                    if (IsForeignRuntimePatchType(fullName) && seenTypes.Add(fullName))
                        report.ForeignRuntimePatchTypes.Add(fullName);
                }
                report.ForeignRuntimePatchTypes.Sort(StringComparer.Ordinal);
            }

            if (loadedAssemblyNames != null)
            {
                var seenAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var asmName in loadedAssemblyNames)
                {
                    if (IsForeignFrameworkAssembly(asmName) && seenAssemblies.Add(asmName))
                        report.ForeignFrameworkAssemblies.Add(asmName);
                }
                report.ForeignFrameworkAssemblies.Sort(StringComparer.OrdinalIgnoreCase);
            }

            if (!textureDecoderAvailable)
            {
                report.RuntimeIntegrityWarnings.Add(
                    "关键贴图解码接口缺失: 未找到 UnityEngine.ImageConversion.LoadImage，ContentPatcher 2D 贴图/卡面替换将无法生效。");
            }

            if (!textureCacheFieldResolved)
            {
                report.RuntimeIntegrityWarnings.Add(
                    "TextureManager 纹理缓存字段缺失: 热更程序集可能被外部补丁改动，ContentPatcher 将降级使用 GLoader 舞台直刷模式。");
            }

            return report;
        }

        /// <summary>判断 AstralParty.Runtime 中的类型完整名是否属于疑似第三方静态补丁类型。</summary>
        internal static bool IsForeignRuntimePatchType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return false;
            // 跳过编译器生成的闭包/异步状态机与嵌套子类，仅报告顶层类型名避免刷屏
            if (fullName.IndexOf('+') >= 0 || fullName.IndexOf('<') >= 0) return false;

            // 白名单：CesiumLoader 自身移动端 IL 织入桩与自有命名空间
            if (fullName.StartsWith("__Cesium", StringComparison.Ordinal)
                || fullName.StartsWith("CesiumLoader.", StringComparison.Ordinal)
                || fullName.StartsWith("ContentPatcher", StringComparison.Ordinal))
            {
                return false;
            }

            if (string.Equals(fullName, "GameLogic.Api", StringComparison.Ordinal))
                return true;

            return fullName.EndsWith("Patch", StringComparison.Ordinal);
        }

        /// <summary>判断已加载程序集名是否属于已知第三方模组框架或运行时 Detour 库。</summary>
        internal static bool IsForeignFrameworkAssembly(string assemblyName)
        {
            if (string.IsNullOrEmpty(assemblyName)) return false;
            if (assemblyName.StartsWith("CesiumLoader", StringComparison.OrdinalIgnoreCase))
                return false;

            for (int i = 0; i < ForeignFrameworkPrefixes.Length; i++)
            {
                string prefix = ForeignFrameworkPrefixes[i];
                if (string.Equals(assemblyName, prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (assemblyName.Length > prefix.Length
                    && assemblyName[prefix.Length] == '.'
                    && assemblyName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>仅供离线测试重置单次锁存状态。</summary>
        internal static void ResetForTesting()
        {
            Interlocked.Exchange(ref _runOnceDone, 0);
            _latestReport = null;
        }
    }
}
