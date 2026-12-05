using System.CommandLine;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Apcsm.Services;

namespace Apcsm.Commands
{
    internal static class RefsCommand
    {
        private const string RepoSlug = "higashitaniyume/CesiumLoader";
        private const string DefaultMirror = "https://gh-proxy.com/";

        private static readonly string[] CoreGameAssemblies =
        {
            "AstralParty.Runtime.dll",
            "Google.Protobuf.Runtime.dll",
            "UniTask.dll",
            "UnityEngine.CoreModule.dll"
        };

        public static Command Create()
        {
            var cmd = new Command("refs", "准备或刷新模组编译引用(SDK + Analyzers + refs/game/*.dll)");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var sourceOpt = new Option<string>("--source", "-s") { Description = "本地 CesiumLoader 仓库、游戏提取目录或游戏安装目录" };
            var tagOpt = new Option<string>("--tag", "-t") { Description = "CesiumLoader 发布标签(默认自动查最新 Release)" };
            var mirrorOpt = new Option<string>("--mirror") { Description = "GitHub 镜像策略: auto(默认) / off / 自定义前缀" };
            var forceOpt = new Option<bool>("--force", "-f") { Description = "强制覆盖已有引用文件" };
            var sdkOnlyOpt = new Option<bool>("--sdk-only") { Description = "仅刷新 SDK 与分析器，不拉取游戏程序集" };

            cmd.Add(dirArg);
            cmd.Add(sourceOpt);
            cmd.Add(tagOpt);
            cmd.Add(mirrorOpt);
            cmd.Add(forceOpt);
            cmd.Add(sdkOnlyOpt);

            cmd.SetAction(parseResult => Execute(
                parseResult.GetValue(dirArg) ?? ".",
                parseResult.GetValue(sourceOpt),
                parseResult.GetValue(tagOpt),
                parseResult.GetValue(mirrorOpt) ?? "auto",
                parseResult.GetValue(forceOpt),
                parseResult.GetValue(sdkOnlyOpt)));

            return cmd;
        }

        public static int Execute(string dir, string source, string tag, string mirror, bool force, bool sdkOnly)
        {
            var proj = ModProjectLocator.Resolve(dir);
            string refsDir = proj != null ? proj.RefsDir : Path.Combine(Path.GetFullPath(dir), "refs");
            string gameDir = Path.Combine(refsDir, "game");
            Directory.CreateDirectory(refsDir);
            if (!sdkOnly) Directory.CreateDirectory(gameDir);

            if (!string.IsNullOrWhiteSpace(source))
                return CopyFromLocalSource(Path.GetFullPath(source), refsDir, gameDir, sdkOnly);

            return DownloadFromGitHub(refsDir, gameDir, tag, mirror, force, sdkOnly);
        }

        private static int CopyFromLocalSource(string source, string refsDir, string gameDir, bool sdkOnly)
        {
            if (!Directory.Exists(source))
            {
                Console.Error.WriteLine($"本地源目录不存在: {source}");
                return 1;
            }

            Console.WriteLine($"从本地源同步引用: {source}");

            // 1. SDK + XML + PDB
            string[] sdkCandidates =
            {
                Path.Combine(source, @"loader\CesiumLoader.SDK\bin\Release\netstandard2.0\CesiumLoader.SDK.dll"),
                Path.Combine(source, @"loader\CesiumLoader.SDK\bin\Debug\netstandard2.0\CesiumLoader.SDK.dll"),
                Path.Combine(source, @"sdk-staging\CesiumLoader.SDK.dll"),
                Path.Combine(source, @"dist\modloader\AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll"),
                Path.Combine(source, @"AstralParty_ModLoader\sdk\CesiumLoader.SDK.dll"),
                Path.Combine(source, "CesiumLoader.SDK.dll")
            };
            string sdkFrom = sdkCandidates.FirstOrDefault(File.Exists) ?? ModProjectLocator.FindSdkDll();
            if (sdkFrom != null)
            {
                CopyFile(sdkFrom, Path.Combine(refsDir, "CesiumLoader.SDK.dll"));
                string xml = Path.ChangeExtension(sdkFrom, ".xml");
                if (File.Exists(xml)) CopyFile(xml, Path.Combine(refsDir, "CesiumLoader.SDK.xml"));
                string pdb = Path.ChangeExtension(sdkFrom, ".pdb");
                if (File.Exists(pdb)) CopyFile(pdb, Path.Combine(refsDir, "CesiumLoader.SDK.pdb"));
                Console.WriteLine($"  SDK <- {sdkFrom}");
            }
            else
            {
                Console.Error.WriteLine("  ⚠ 未找到 CesiumLoader.SDK.dll");
            }

            // 2. Analyzer
            string[] analyzerCandidates =
            {
                Path.Combine(source, @"loader\CesiumLoader.Analyzers\bin\Release\netstandard2.0\CesiumLoader.Analyzers.dll"),
                Path.Combine(source, @"loader\CesiumLoader.Analyzers\bin\Debug\netstandard2.0\CesiumLoader.Analyzers.dll"),
                Path.Combine(source, @"sdk-staging\CesiumLoader.Analyzers.dll"),
                Path.Combine(source, "CesiumLoader.Analyzers.dll")
            };
            string analyzerFrom = analyzerCandidates.FirstOrDefault(File.Exists) ?? ModProjectLocator.FindAnalyzerDll();
            if (analyzerFrom != null)
            {
                CopyFile(analyzerFrom, Path.Combine(refsDir, "CesiumLoader.Analyzers.dll"));
                Console.WriteLine($"  Analyzer <- {analyzerFrom}");
            }

            // 3. Game assemblies
            if (!sdkOnly)
            {
                string gameSrcDir = new[]
                {
                    Path.Combine(source, "refs", "game"),
                    Path.Combine(source, "game"),
                    source
                }.FirstOrDefault(d => Directory.Exists(d) && File.Exists(Path.Combine(d, "AstralParty.Runtime.dll")));

                if (gameSrcDir == null)
                {
                    Console.Error.WriteLine($"在 {source} 下未找到 AstralParty.Runtime.dll");
                    return 1;
                }

                foreach (string name in CoreGameAssemblies)
                {
                    string src = Path.Combine(gameSrcDir, name);
                    if (!File.Exists(src))
                    {
                        Console.Error.WriteLine($"缺少游戏程序集: {src}");
                        return 1;
                    }
                    CopyFile(src, Path.Combine(gameDir, name));
                    Console.WriteLine($"  game/{name} <- {src}");
                }
            }

            Console.WriteLine("引用同步完成 ✓");
            return 0;
        }

        private static int DownloadFromGitHub(string refsDir, string gameDir, string tag, string mirror, bool force, bool sdkOnly)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("apcsm/4.1");

            if (string.IsNullOrWhiteSpace(tag))
            {
                tag = ResolveLatestTag(http, mirror);
                if (string.IsNullOrWhiteSpace(tag))
                {
                    Console.Error.WriteLine("无法解析最新 CesiumLoader 发布标签，请使用 --tag <modloader-x.y.z> 或 --source <本地仓库>");
                    return 1;
                }
            }

            Console.WriteLine($"从 GitHub ({RepoSlug} @ {tag}) 同步引用...");

            if (!sdkOnly)
            {
                string rawBase = $"https://raw.githubusercontent.com/{RepoSlug}/{tag}";
                string sourcesText = FetchString(http, $"{rawBase}/refs/game/sources.json", mirror);
                var expectedHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(sourcesText))
                {
                    using var doc = JsonDocument.Parse(sourcesText);
                    if (doc.RootElement.TryGetProperty("assemblies", out var asms) && asms.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in asms.EnumerateObject())
                            if (prop.Value.ValueKind == JsonValueKind.String)
                                expectedHashes[prop.Name] = prop.Value.GetString();
                    }
                }

                foreach (string name in CoreGameAssemblies)
                {
                    string target = Path.Combine(gameDir, name);
                    expectedHashes.TryGetValue(name, out string expected);
                    if (!force && File.Exists(target) && !string.IsNullOrEmpty(expected)
                        && string.Equals(Sha256Hex(target), expected, StringComparison.OrdinalIgnoreCase))
                    {
                        Console.WriteLine($"  refs/game/{name} 已就绪 (SHA256 匹配)");
                        continue;
                    }

                    byte[] bytes = FetchBytes(http, $"{rawBase}/refs/game/{name}", mirror);
                    if (bytes == null)
                    {
                        Console.Error.WriteLine($"下载失败: refs/game/{name}");
                        return 1;
                    }
                    File.WriteAllBytes(target, bytes);
                    if (!string.IsNullOrEmpty(expected))
                    {
                        string actual = Sha256Hex(target);
                        if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            Console.Error.WriteLine($"{name} SHA256 校验失败: 期望 {expected}, 实际 {actual}");
                            return 1;
                        }
                    }
                    Console.WriteLine($"  refs/game/{name} 已下载 ✓");
                }
            }

            // SDK & Analyzer: 优先随工具自带，缺失或 --force 时从 release 资产下载
            string sdkDest = Path.Combine(refsDir, "CesiumLoader.SDK.dll");
            string analyzerDest = Path.Combine(refsDir, "CesiumLoader.Analyzers.dll");
            if (force || !File.Exists(sdkDest) || !File.Exists(analyzerDest))
            {
                string bundledSdk = ModProjectLocator.FindSdkDll();
                string bundledAnalyzer = ModProjectLocator.FindAnalyzerDll();
                if (!force && bundledSdk != null)
                {
                    CopyFile(bundledSdk, sdkDest);
                    string xml = Path.ChangeExtension(bundledSdk, ".xml");
                    if (File.Exists(xml)) CopyFile(xml, Path.Combine(refsDir, "CesiumLoader.SDK.xml"));
                }
                if (!force && bundledAnalyzer != null)
                {
                    CopyFile(bundledAnalyzer, analyzerDest);
                }

                if (force || !File.Exists(sdkDest))
                {
                    string zipUrl = $"https://github.com/{RepoSlug}/releases/download/{tag}/cesium-sdk-tools.zip";
                    byte[] zipBytes = FetchBytes(http, zipUrl, mirror);
                    if (zipBytes == null)
                    {
                        Console.Error.WriteLine($"下载 SDK 工具包失败: {zipUrl}");
                        return 1;
                    }

                    using var ms = new MemoryStream(zipBytes);
                    using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
                    foreach (string asset in new[] { "CesiumLoader.SDK.dll", "CesiumLoader.SDK.xml", "CesiumLoader.SDK.pdb", "CesiumLoader.Analyzers.dll" })
                    {
                        var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals(asset, StringComparison.OrdinalIgnoreCase));
                        if (entry != null)
                        {
                            entry.ExtractToFile(Path.Combine(refsDir, asset), overwrite: true);
                            Console.WriteLine($"  refs/{asset} 已解压 ✓");
                        }
                    }
                }
            }

            Console.WriteLine("引用同步完成 ✓");
            return 0;
        }

        private static string ResolveLatestTag(HttpClient http, string mirror)
        {
            string url = $"https://github.com/{RepoSlug}/releases/latest/download/version.json";
            string text = FetchString(http, url, mirror);
            if (!string.IsNullOrEmpty(text))
            {
                try
                {
                    using var doc = JsonDocument.Parse(text);
                    if (doc.RootElement.TryGetProperty("releaseTag", out var tagElem) && tagElem.ValueKind == JsonValueKind.String)
                        return tagElem.GetString();
                }
                catch { }
            }
            return null;
        }

        private static IEnumerable<string> BuildUrls(string directUrl, string mirror)
        {
            if (string.Equals(mirror, "off", StringComparison.OrdinalIgnoreCase))
            {
                yield return directUrl;
                yield break;
            }
            if (string.Equals(mirror, "auto", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(mirror))
            {
                yield return directUrl;
                yield return DefaultMirror + directUrl;
                yield break;
            }
            string prefix = mirror.EndsWith('/') ? mirror : mirror + "/";
            yield return prefix + directUrl;
            yield return directUrl;
        }

        private static string FetchString(HttpClient http, string url, string mirror)
        {
            foreach (string u in BuildUrls(url, mirror))
            {
                try
                {
                    using var resp = http.GetAsync(u).GetAwaiter().GetResult();
                    if (resp.IsSuccessStatusCode)
                        return resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                }
                catch { }
            }
            return null;
        }

        private static byte[] FetchBytes(HttpClient http, string url, string mirror)
        {
            foreach (string u in BuildUrls(url, mirror))
            {
                try
                {
                    using var resp = http.GetAsync(u).GetAwaiter().GetResult();
                    if (resp.IsSuccessStatusCode)
                        return resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                }
                catch { }
            }
            return null;
        }

        private static string Sha256Hex(string filePath)
        {
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(filePath);
            return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
        }

        private static void CopyFile(string src, string dst)
        {
            string dir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.Copy(src, dst, true);
        }
    }
}
