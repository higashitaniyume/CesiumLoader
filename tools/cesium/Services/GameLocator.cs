using System.Text.RegularExpressions;

namespace Apcsm.Services
{
    internal static class GameLocator
    {
        public static string ResolveGameDir(string explicitGameDir, string region = null)
        {
            if (!string.IsNullOrWhiteSpace(explicitGameDir))
                return Path.GetFullPath(explicitGameDir);

            string envDir = Environment.GetEnvironmentVariable("CESIUM_GAME_DIR");
            if (!string.IsNullOrWhiteSpace(envDir) && Directory.Exists(envDir))
                return Path.GetFullPath(envDir);

            var candidates = DiscoverGameDirs();
            if (candidates.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(region))
            {
                bool wantInt = region.Equals("int", StringComparison.OrdinalIgnoreCase)
                    || region.Equals("abroad", StringComparison.OrdinalIgnoreCase);
                string match = candidates.FirstOrDefault(d =>
                    wantInt
                        ? d.Contains("8vJXnINT", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(d, "AstralParty_INT.exe"))
                        : d.Contains("8vJXn6CN", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(d, "AstralParty_CN.exe")));
                if (match != null) return match;
            }

            return candidates[0];
        }

        public static List<string> DiscoverGameDirs()
        {
            var found = new List<string>();
            var steamRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string def in new[]
            {
                @"C:\Program Files (x86)\Steam",
                @"C:\Program Files\Steam",
                @"D:\Steam",
                @"E:\Steam",
                @"D:\SteamLibrary",
                @"E:\SteamLibrary"
            })
            {
                if (Directory.Exists(def)) steamRoots.Add(def);
            }

            // 解析 Steam libraryfolders.vdf
            foreach (string root in steamRoots.ToList())
            {
                string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    string text = File.ReadAllText(vdf);
                    foreach (Match m in Regex.Matches(text, "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace(@"\\", @"\");
                        if (Directory.Exists(p)) steamRoots.Add(p);
                    }
                }
                catch { }
            }

            string[] subDirs =
            {
                @"steamapps\common\Astral Party\8vJXn6CN",
                @"steamapps\common\Astral Party\8vJXnINT",
                @"common\Astral Party\8vJXn6CN",
                @"common\Astral Party\8vJXnINT"
            };

            foreach (string root in steamRoots)
            {
                foreach (string sub in subDirs)
                {
                    string cand = Path.Combine(root, sub);
                    if (Directory.Exists(cand) && !found.Contains(cand, StringComparer.OrdinalIgnoreCase))
                        found.Add(cand);
                }
            }

            return found;
        }

        public static string ResolveLoaderRoot(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir)) return null;
            if (string.Equals(Path.GetFileName(gameDir.TrimEnd('\\', '/')), "AstralParty_ModLoader", StringComparison.OrdinalIgnoreCase))
                return gameDir;
            return Path.Combine(gameDir, "AstralParty_ModLoader");
        }
    }
}
