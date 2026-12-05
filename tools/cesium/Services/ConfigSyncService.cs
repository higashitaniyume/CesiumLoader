using System.Reflection;
using System.Runtime.Loader;
using CesiumLoader.SDK.Configuration;

namespace Apcsm.Services
{
    internal sealed class ConfigSyncResult
    {
        public bool FoundProvider { get; init; }
        public bool Changed { get; init; }
        public string ProviderName { get; init; }
        public string Error { get; init; }
    }

    internal static class ConfigSyncService
    {
        /// <summary>
        /// 在可回收 AssemblyLoadContext 中加载已编译模组，定位 [ModConfigDefaults] 或 *ConfigDocs.Apply(ModConfig)，
        /// 将默认值与多语言 _comments 合并到 config.json（verifyOnly=true 时仅比较不落盘）。
        /// </summary>
        public static ConfigSyncResult SyncConfig(ModProjectInfo proj, string dllPath, bool verifyOnly)
        {
            if (proj == null || string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
                return new ConfigSyncResult();

            string tempDir = Path.Combine(Path.GetTempPath(), "apcsm-cfgsync-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            var alc = new ModProbeLoadContext(dllPath, proj.RefsDir);
            try
            {
                Assembly asm = alc.LoadFromAssemblyPath(Path.GetFullPath(dllPath));
                MethodInfo provider = FindConfigProvider(asm);
                if (provider == null)
                    return new ConfigSyncResult { FoundProvider = false };

                string existingText = File.Exists(proj.ConfigPath) ? File.ReadAllText(proj.ConfigPath) : null;
                string tempConfigPath = Path.Combine(tempDir, "config.json");
                if (existingText != null)
                    File.WriteAllText(tempConfigPath, existingText);

                ModConfig.ClearCache();
                var cfg = ModConfig.ForModId(proj.ModId, tempDir);
                provider.Invoke(null, new object[] { cfg });

                string exported = cfg.ExportJson();
                bool changed = !string.Equals(
                    NormalizeLineEndings(existingText ?? ""),
                    NormalizeLineEndings(exported),
                    StringComparison.Ordinal);

                if (!verifyOnly && (changed || !File.Exists(proj.ConfigPath)))
                {
                    string parent = Path.GetDirectoryName(proj.ConfigPath);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    File.WriteAllText(proj.ConfigPath, exported);
                }

                return new ConfigSyncResult
                {
                    FoundProvider = true,
                    Changed = changed,
                    ProviderName = provider.DeclaringType?.Name + "." + provider.Name
                };
            }
            catch (Exception ex)
            {
                return new ConfigSyncResult
                {
                    FoundProvider = false,
                    Error = ex.InnerException?.Message ?? ex.Message
                };
            }
            finally
            {
                ModConfig.ClearCache();
                try { alc.Unload(); } catch { }
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static MethodInfo FindConfigProvider(Assembly asm)
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException rtle) { types = rtle.Types.Where(t => t != null).ToArray(); }

            MethodInfo fallbackApply = null;
            foreach (Type t in types)
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (MethodInfo m in t.GetMethods(flags))
                {
                    var ps = m.GetParameters();
                    if (ps.Length != 1) continue;
                    if (!string.Equals(ps[0].ParameterType.FullName, typeof(ModConfig).FullName, StringComparison.Ordinal))
                        continue;

                    if (m.GetCustomAttributes(false).Any(a =>
                        string.Equals(a.GetType().FullName, typeof(ModConfigDefaultsAttribute).FullName, StringComparison.Ordinal)))
                    {
                        return m;
                    }

                    if (fallbackApply == null
                        && t.Name.EndsWith("ConfigDocs", StringComparison.Ordinal)
                        && string.Equals(m.Name, "Apply", StringComparison.Ordinal))
                    {
                        fallbackApply = m;
                    }
                }
            }
            return fallbackApply;
        }

        private static string NormalizeLineEndings(string s)
        {
            return (s ?? "").Replace("\r\n", "\n").Trim();
        }

        private sealed class ModProbeLoadContext : AssemblyLoadContext
        {
            private readonly List<string> _searchDirs = new();

            public ModProbeLoadContext(string dllPath, string refsDir) : base(isCollectible: true)
            {
                string dllDir = Path.GetDirectoryName(Path.GetFullPath(dllPath));
                if (!string.IsNullOrEmpty(dllDir)) _searchDirs.Add(dllDir);
                if (!string.IsNullOrEmpty(refsDir))
                {
                    _searchDirs.Add(refsDir);
                    _searchDirs.Add(Path.Combine(refsDir, "game"));
                }
            }

            protected override Assembly Load(AssemblyName assemblyName)
            {
                // 共享主进程的 CesiumLoader.SDK 程序集，保证 ModConfig 类型标识一致
                if (string.Equals(assemblyName.Name, "CesiumLoader.SDK", StringComparison.OrdinalIgnoreCase))
                    return typeof(ModConfig).Assembly;

                foreach (string dir in _searchDirs)
                {
                    if (!Directory.Exists(dir)) continue;
                    string candidate = Path.Combine(dir, assemblyName.Name + ".dll");
                    if (File.Exists(candidate))
                        return LoadFromAssemblyPath(candidate);
                }
                return null;
            }
        }
    }
}
