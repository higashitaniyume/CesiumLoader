using System.Diagnostics;
using System.Xml.Linq;

namespace Apcsm.Services
{
    internal sealed class ModProjectInfo
    {
        public string ProjectRoot { get; init; }
        public string CsprojPath { get; init; }
        public string CsprojDir { get; init; }
        public string ModId { get; init; }
        public string SidecarPath { get; init; }
        public string ConfigPath { get; init; }
        public string RefsDir { get; init; }

        public string GetOutputDll(string config = "Release")
        {
            return Path.Combine(CsprojDir, "bin", config, "netstandard2.0", ModId + ".dll");
        }

        public string GetOutputPdb(string config = "Release")
        {
            return Path.ChangeExtension(GetOutputDll(config), ".pdb");
        }
    }

    internal static class ModProjectLocator
    {
        public static ModProjectInfo Resolve(string dirOrCsproj)
        {
            string input = string.IsNullOrWhiteSpace(dirOrCsproj) ? "." : dirOrCsproj;
            string full = Path.GetFullPath(input);

            string csproj = null;
            string rootDir = null;

            if (File.Exists(full) && full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            {
                csproj = full;
                rootDir = InferProjectRoot(Path.GetDirectoryName(full));
            }
            else if (Directory.Exists(full))
            {
                rootDir = full;
                csproj = FindCsprojInDir(full);
                if (csproj == null)
                {
                    foreach (string sub in new[] { "source", "src" })
                    {
                        string candidateDir = Path.Combine(full, sub);
                        if (Directory.Exists(candidateDir))
                        {
                            csproj = FindCsprojInDir(candidateDir);
                            if (csproj != null) break;
                        }
                    }
                }
            }

            if (csproj == null) return null;

            string csprojDir = Path.GetDirectoryName(csproj);
            string modId = ReadAssemblyName(csproj) ?? Path.GetFileNameWithoutExtension(csproj);

            string sidecarInRoot = Path.Combine(rootDir, modId + ".json");
            string sidecarInCsproj = Path.Combine(csprojDir, modId + ".json");
            string sidecarPath = File.Exists(sidecarInRoot) ? sidecarInRoot
                : File.Exists(sidecarInCsproj) ? sidecarInCsproj
                : sidecarInRoot;

            string configInRoot = Path.Combine(rootDir, "config.json");
            string configInCsproj = Path.Combine(csprojDir, "config.json");
            string configPath = File.Exists(configInRoot) ? configInRoot
                : File.Exists(configInCsproj) ? configInCsproj
                : configInRoot;

            string refsInRoot = Path.Combine(rootDir, "refs");
            string refsInCsproj = Path.Combine(csprojDir, "refs");
            string refsDir = Directory.Exists(refsInRoot) ? refsInRoot
                : Directory.Exists(refsInCsproj) ? refsInCsproj
                : refsInRoot;

            return new ModProjectInfo
            {
                ProjectRoot = rootDir,
                CsprojPath = csproj,
                CsprojDir = csprojDir,
                ModId = modId,
                SidecarPath = sidecarPath,
                ConfigPath = configPath,
                RefsDir = refsDir
            };
        }

        private static string InferProjectRoot(string csprojDir)
        {
            if (string.IsNullOrEmpty(csprojDir)) return ".";
            string folder = Path.GetFileName(csprojDir);
            if (string.Equals(folder, "source", StringComparison.OrdinalIgnoreCase)
                || string.Equals(folder, "src", StringComparison.OrdinalIgnoreCase))
            {
                string parent = Path.GetDirectoryName(csprojDir);
                if (!string.IsNullOrEmpty(parent)) return parent;
            }
            return csprojDir;
        }

        private static string FindCsprojInDir(string dir)
        {
            var files = Directory.GetFiles(dir, "*.csproj")
                .Where(f => !Path.GetFileNameWithoutExtension(f).EndsWith(".Tests", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return files.FirstOrDefault();
        }

        private static string ReadAssemblyName(string csprojPath)
        {
            try
            {
                var doc = XDocument.Load(csprojPath);
                var elem = doc.Descendants("AssemblyName").FirstOrDefault();
                string val = elem?.Value?.Trim();
                if (!string.IsNullOrEmpty(val) && !val.Contains("$(")) return val;
            }
            catch { }
            return null;
        }

        public static string FindCompanionAsset(string fileName, params string[] repoSubPaths)
        {
            var starts = new List<string>();
            string procPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(procPath))
            {
                string d = Path.GetDirectoryName(procPath);
                if (!string.IsNullOrEmpty(d)) starts.Add(d);
            }
            if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
                starts.Add(AppContext.BaseDirectory);

            foreach (string start in starts.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(start) || !Directory.Exists(start)) continue;

                string direct = Path.Combine(start, fileName);
                if (File.Exists(direct)) return direct;

                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    foreach (string rel in repoSubPaths)
                    {
                        string cand = Path.Combine(dir.FullName, rel);
                        if (File.Exists(cand)) return cand;
                    }
                    dir = dir.Parent;
                }
            }
            return null;
        }

        public static string FindSdkDll() => FindCompanionAsset(
            "CesiumLoader.SDK.dll",
            @"loader\CesiumLoader.SDK\bin\Release\netstandard2.0\CesiumLoader.SDK.dll",
            @"loader\CesiumLoader.SDK\bin\Debug\netstandard2.0\CesiumLoader.SDK.dll",
            @"sdk-staging\CesiumLoader.SDK.dll",
            @"dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll");

        public static string FindAnalyzerDll() => FindCompanionAsset(
            "CesiumLoader.Analyzers.dll",
            @"loader\CesiumLoader.Analyzers\bin\Release\netstandard2.0\CesiumLoader.Analyzers.dll",
            @"loader\CesiumLoader.Analyzers\bin\Debug\netstandard2.0\CesiumLoader.Analyzers.dll",
            @"sdk-staging\CesiumLoader.Analyzers.dll");

        public static int RunProcess(string exe, string args, string workingDir = null)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false
            };
            if (!string.IsNullOrEmpty(workingDir)) psi.WorkingDirectory = workingDir;
            using var p = Process.Start(psi);
            p.WaitForExit();
            return p.ExitCode;
        }

        public static bool IsValidModId(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            if (!char.IsLetter(name[0]) && name[0] != '_') return false;
            return name.All(c => char.IsLetterOrDigit(c) || c == '_');
        }
    }
}
