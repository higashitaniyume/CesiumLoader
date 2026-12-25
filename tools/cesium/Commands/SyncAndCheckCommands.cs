using System.CommandLine;
using System.Text.Json;
using System.Text.RegularExpressions;
using Apcsm.Services;

namespace Apcsm.Commands
{
    internal static class SyncAndCheckCommands
    {
        public static Command CreateSync()
        {
            var cmd = new Command("sync", "从已编译模组同步 sidecar (<ModId>.json) 与 config.json 多语言说明");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var cfgOpt = new Option<string>("--config", "-c") { Description = "构建配置(默认 Release)" };
            var verifyOpt = new Option<bool>("--verify") { Description = "仅校验是否与构建产物一致，不写入文件(不一致返回非 0)" };
            var skipConfigOpt = new Option<bool>("--no-config") { Description = "跳过 config.json 说明同步" };

            cmd.Add(dirArg);
            cmd.Add(cfgOpt);
            cmd.Add(verifyOpt);
            cmd.Add(skipConfigOpt);

            cmd.SetAction(parseResult => ExecuteSync(
                parseResult.GetValue(dirArg) ?? ".",
                parseResult.GetValue(cfgOpt) ?? "Release",
                parseResult.GetValue(verifyOpt),
                parseResult.GetValue(skipConfigOpt)));

            return cmd;
        }

        public static int ExecuteSync(string dir, string config, bool verifyOnly, bool skipConfig = false)
        {
            var proj = ModProjectLocator.Resolve(dir);
            if (proj == null)
            {
                Console.Error.WriteLine($"未找到模组 .csproj: {dir}");
                return 1;
            }

            string dll = proj.GetOutputDll(config);
            if (!File.Exists(dll))
            {
                Console.Error.WriteLine($"未找到构建产物: {dll}（请先运行 build）");
                return 1;
            }

            var fromDll = SidecarService.ReadManifestFromDll(dll);
            if (fromDll == null)
            {
                Console.Error.WriteLine($"程序集 {Path.GetFileName(dll)} 未声明 [ModManifest] 特性");
                return 1;
            }

            ModSidecar existing = File.Exists(proj.SidecarPath)
                ? SidecarService.ParseJson(File.ReadAllText(proj.SidecarPath))
                : null;

            // 保留已有的 enabled 与 dependencies 字段（PE 特性解析不覆盖复杂数组）
            if (existing != null)
            {
                fromDll.Enabled = existing.Enabled;
                if (existing.Dependencies != null && existing.Dependencies.Count > 0 && fromDll.Dependencies.Count == 0)
                    fromDll.Dependencies = existing.Dependencies;
            }

            bool sidecarDiff = existing == null || !SidecarService.IsSameCoreMetadata(existing, fromDll);
            if (sidecarDiff)
            {
                if (verifyOnly)
                {
                    Console.Error.WriteLine($"[不一致] {Path.GetFileName(proj.SidecarPath)} 与程序集 [ModManifest] 不同步（运行 `apcsm sync` 更新）");
                    if (existing != null)
                        Console.Error.WriteLine($"  sidecar: v{existing.Version} / sdk={existing.SdkVersion}  vs  DLL: v{fromDll.Version} / sdk={fromDll.SdkVersion}");
                    return 2;
                }

                File.WriteAllText(proj.SidecarPath, SidecarService.SerializeJson(fromDll));
                Console.WriteLine($"已同步 sidecar: {proj.SidecarPath} (v{fromDll.Version})");
            }
            else
            {
                Console.WriteLine($"sidecar 已同步: {Path.GetFileName(proj.SidecarPath)} (v{fromDll.Version})");
            }

            if (!skipConfig)
            {
                var cfgRes = ConfigSyncService.SyncConfig(proj, dll, verifyOnly);
                if (!string.IsNullOrEmpty(cfgRes.Error))
                {
                    Console.WriteLine($"  ⚠ config 说明同步已跳过: {cfgRes.Error}");
                }
                else if (cfgRes.FoundProvider)
                {
                    if (verifyOnly && cfgRes.Changed)
                    {
                        Console.Error.WriteLine($"[不一致] config.json 与 {cfgRes.ProviderName} 说明不同步（运行 `apcsm sync` 更新）");
                        return 2;
                    }
                    Console.WriteLine(cfgRes.Changed
                        ? $"已同步 config.json ({cfgRes.ProviderName})"
                        : $"config.json 已同步 ({cfgRes.ProviderName})");
                }
            }

            return 0;
        }

        public static Command CreateCheck()
        {
            var cmd = new Command("check", "模组静态与配置一致性预检(HybridCLR API、sidecar、config.json 与键位命名)");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var jsonOpt = new Option<bool>("--json") { Description = "输出结构化 JSON 供脚本/Agent 消费" };

            cmd.Add(dirArg);
            cmd.Add(jsonOpt);

            cmd.SetAction(parseResult => ExecuteCheck(
                parseResult.GetValue(dirArg) ?? ".",
                parseResult.GetValue(jsonOpt)));

            return cmd;
        }

        internal sealed class CheckIssue
        {
            public string Severity { get; init; } // "error" | "warning"
            public string Code { get; init; }
            public string File { get; init; }
            public int Line { get; init; }
            public string Message { get; init; }
        }

        private static readonly (string Severity, string Code, string Pattern, string Message)[] ForbiddenSourcePatterns =
        {
            ("error", "CESIUM001", @"\.ManifestModule\b", "Assembly.ManifestModule 在 HybridCLR 中被 AOT 裁剪"),
            ("error", "CESIUM001", @"\.EscapedCodeBase\b", "Assembly.EscapedCodeBase 在 HybridCLR 中被裁剪"),
            ("error", "CESIUM001", @"\.CodeBase\b", "Assembly.CodeBase 在 HybridCLR 中被裁剪或不可用"),
            ("error", "CESIUM001", @"\.GlobalAssemblyCache\b", "Assembly.GlobalAssemblyCache 在 HybridCLR 中被裁剪"),
            ("error", "CESIUM001", @"\.Location\b", "Assembly.Location 在 HybridCLR 中为空，请用 SdkPath / CESIUM_*"),
            ("error", "CESIUM001", @"\.GetExportedTypes\s*\(", "Assembly.GetExportedTypes 在 HybridCLR 中被裁剪，请用 RuntimeAssemblyService"),
            ("error", "CESIUM001", @"\.DefinedTypes\b", "Assembly.DefinedTypes 在 HybridCLR 中被裁剪"),
            ("error", "CESIUM001", @"CurrentDomain\.BaseDirectory\b", "AppDomain.CurrentDomain.BaseDirectory 在 HybridCLR 被裁剪"),
            ("error", "CESIUM001", @"AppContext\.BaseDirectory\b", "AppContext.BaseDirectory 在 HybridCLR 被裁剪"),
            ("error", "CESIUM001", @"\.(To|From)UnixTime(Milliseconds|Seconds)\b", "DateTimeOffset.To/FromUnixTime* 在热更环境被裁剪，请用 DateTime.UtcNow.Ticks"),
            ("error", "CESIUM001", @"\.(Add|Remove)EventHandler\s*\(", "EventInfo.AddEventHandler/RemoveEventHandler 在热更环境被裁剪"),
            ("error", "CESIUM001", @"\bHttpClient\b", "System.Net.Http.HttpClient 已被整包裁剪，请改用 UnityEngine.Networking.UnityWebRequest"),
            ("error", "CESIUM001", @"\bWebClient\b", "System.Net.WebClient 已被裁剪，请改用 UnityEngine.Networking.UnityWebRequest"),
            ("error", "CESIUM001", @"\b(ZipArchive|ZipFile)\b", "System.IO.Compression.ZipArchive/ZipFile 已被裁剪，压缩流请改用 GZipStream/DeflateStream"),
            ("error", "CESIUM001", @"\bSystem\.Reflection\.Emit\b|\bDynamicMethod\b", "System.Reflection.Emit 在 IL2CPP 中已被整体裁剪"),
            ("error", "CESIUM001", @"\bnew\s+Mutex\b|\bMutex\.OpenExisting\b", "System.Threading.Mutex 全部公开成员均已被裁剪，请改用 lock"),
            ("error", "CESIUM001", @"\bConcurrentBag\s*<", "System.Collections.Concurrent.ConcurrentBag<T> 已被裁剪，请改用 ConcurrentDictionary 或 lock + 集合"),
            ("error", "CESIUM001", @"\bSystem\.Timers\.Timer\b", "System.Timers.Timer 已被裁剪，请改用 DateTime.UtcNow + OnUpdate/CoroutineService"),
            ("error", "CESIUM001", @"\bProcess\.Start\b|\bnew\s+ProcessStartInfo\b", "System.Diagnostics.Process / ProcessStartInfo 在国际服已被整体裁剪且移动端不可用，打开链接请改用 Application.OpenURL"),
            ("error", "CESIUM001", @"\bNetworkInterface\.", "System.Net.NetworkInformation.NetworkInterface 在国际服已被整体裁剪"),
            ("error", "CESIUM002", @"\bnew\s+FileStream\b|\bFileStream\b", "System.IO.FileStream 在热更环境不完整，请改用 File.ReadAllText/WriteAllText/AppendAllText"),
            ("error", "CESIUM002", @"\bnew\s+StreamReader\b|\bStreamReader\b", "System.IO.StreamReader 在热更环境易踩裁剪坑，请改用 File.ReadAllText"),
            ("error", "CESIUM002", @"\bnew\s+StreamWriter\b|\bStreamWriter\b", "System.IO.StreamWriter 在热更环境易踩裁剪坑，请改用 File.WriteAllText/AppendAllText"),
            ("error", "CESIUM002", @"\bnew\s+FileInfo\b|\bFileInfo\b", "System.IO.FileInfo 在热更环境不完整（跨平台/移动端易抛 MethodNotFind）"),
            ("error", "CESIUM002", @"\bnew\s+DirectoryInfo\b|\bDirectoryInfo\b", "System.IO.DirectoryInfo 在热更环境易踩裁剪坑，请改用 Directory.GetFiles/GetDirectories"),
            ("warning", "CESIUM007", @"\bClientWebSocket\b", "游戏已裁剪 UnityEngine.TLSModule，ClientWebSocket 缺乏可用托管 TLS；请改用 UnityWebRequest 长轮询"),
            ("warning", "CESIUM007", @"\bSslStream\b", "游戏已裁剪 UnityEngine.TLSModule，SslStream 托管 TLS 握手可能失败；HTTPS 请改用 UnityWebRequest"),
            ("warning", "CESIUM007", @"\b(BnNewtonsoft|FlowNewtonsoft)\.Json\b", "BnNewtonsoft.Json 仅国服存在、FlowNewtonsoft.Json 仅国际服存在；跨区服 JSON 请统一改用 CesiumLoader.SDK.Configuration.CesiumJson")
        };

        public static int ExecuteCheck(string dir, bool asJson)
        {
            var proj = ModProjectLocator.Resolve(dir);
            if (proj == null)
            {
                Console.Error.WriteLine($"未找到模组 .csproj: {dir}");
                return 1;
            }

            var issues = new List<CheckIssue>();

            // 1. 扫描模组 .cs 文件（排除 tests/ bin/ obj/）
            var csFiles = Directory.GetFiles(proj.CsprojDir, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)
                         && !f.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase)
                         && !f.Contains(@"\tests\", StringComparison.OrdinalIgnoreCase))
                .ToList();

            string asmManifestVersion = null;
            foreach (string file in csFiles)
            {
                string rel = Path.GetRelativePath(proj.ProjectRoot, file);
                string[] lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                {
                    string trimmed = lines[i].Trim();
                    if (trimmed.StartsWith("//") || trimmed.StartsWith("*") || trimmed.StartsWith("/*"))
                        continue;

                    foreach (var (severity, code, pattern, msg) in ForbiddenSourcePatterns)
                    {
                        if (Regex.IsMatch(trimmed, pattern))
                        {
                            issues.Add(new CheckIssue
                            {
                                Severity = severity,
                                Code = code,
                                File = rel,
                                Line = i + 1,
                                Message = msg
                            });
                        }
                    }

                    if (asmManifestVersion == null && trimmed.Contains("ModManifest("))
                    {
                        var m = Regex.Match(trimmed, @"ModManifest\s*\(\s*""[^""]*""\s*,\s*""([^""]+)""");
                        if (m.Success) asmManifestVersion = m.Groups[1].Value;
                    }
                }
            }

            // 2. Sidecar 校验
            if (!File.Exists(proj.SidecarPath))
            {
                issues.Add(new CheckIssue
                {
                    Severity = "error",
                    Code = "SIDECAR001",
                    File = Path.GetFileName(proj.SidecarPath),
                    Line = 0,
                    Message = $"缺少 sidecar 文件 {Path.GetFileName(proj.SidecarPath)}"
                });
            }
            else
            {
                try
                {
                    var sc = SidecarService.ParseJson(File.ReadAllText(proj.SidecarPath));
                    if (!string.Equals(sc.Id, proj.ModId, StringComparison.Ordinal))
                    {
                        issues.Add(new CheckIssue
                        {
                            Severity = "error",
                            Code = "SIDECAR002",
                            File = Path.GetRelativePath(proj.ProjectRoot, proj.SidecarPath),
                            Line = 0,
                            Message = $"sidecar id '{sc.Id}' 与程序集名 '{proj.ModId}' 不一致"
                        });
                    }
                    if (!string.IsNullOrEmpty(asmManifestVersion) && !string.Equals(sc.Version, asmManifestVersion, StringComparison.Ordinal))
                    {
                        issues.Add(new CheckIssue
                        {
                            Severity = "error",
                            Code = "SIDECAR003",
                            File = Path.GetRelativePath(proj.ProjectRoot, proj.SidecarPath),
                            Line = 0,
                            Message = $"sidecar 版本 '{sc.Version}' 与 [ModManifest] 版本 '{asmManifestVersion}' 不一致（可运行 apcsm sync 修复）"
                        });
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new CheckIssue
                    {
                        Severity = "error",
                        Code = "SIDECAR004",
                        File = Path.GetRelativePath(proj.ProjectRoot, proj.SidecarPath),
                        Line = 0,
                        Message = "sidecar JSON 解析失败: " + ex.Message
                    });
                }
            }

            // 3. config.json 校验（JSON 语法、_comments 覆盖率、*Key 键位命名）
            if (File.Exists(proj.ConfigPath))
            {
                string relCfg = Path.GetRelativePath(proj.ProjectRoot, proj.ConfigPath);
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(proj.ConfigPath), new JsonDocumentOptions
                    {
                        CommentHandling = JsonCommentHandling.Skip,
                        AllowTrailingCommas = true
                    });
                    if (doc.RootElement.ValueKind != JsonValueKind.Object)
                    {
                        issues.Add(new CheckIssue { Severity = "error", Code = "CONFIG001", File = relCfg, Message = "config.json 顶层必须是 JSON 对象" });
                    }
                    else
                    {
                        JsonElement commentsElem = default;
                        bool hasComments = doc.RootElement.TryGetProperty("_comments", out commentsElem)
                            && commentsElem.ValueKind == JsonValueKind.Object;

                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            if (prop.Name == "_comments") continue;
                            if (!hasComments || !commentsElem.TryGetProperty(prop.Name, out _))
                            {
                                issues.Add(new CheckIssue
                                {
                                    Severity = "warning",
                                    Code = "CONFIG002",
                                    File = relCfg,
                                    Message = $"配置项 '{prop.Name}' 缺少 _comments 说明"
                                });
                            }

                            if (!prop.Name.EndsWith("Key", StringComparison.Ordinal)
                                && (prop.Name.EndsWith("Hotkey", StringComparison.OrdinalIgnoreCase)
                                    || prop.Name.EndsWith("Shortcut", StringComparison.OrdinalIgnoreCase)
                                    || prop.Name.EndsWith("Keybind", StringComparison.OrdinalIgnoreCase)))
                            {
                                issues.Add(new CheckIssue
                                {
                                    Severity = "warning",
                                    Code = "CESIUM005",
                                    File = relCfg,
                                    Message = $"快捷键配置项 '{prop.Name}' 未以 'Key' 结尾，Toys 不会渲染按键捕获控件"
                                });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    issues.Add(new CheckIssue { Severity = "error", Code = "CONFIG001", File = relCfg, Message = "config.json 解析失败: " + ex.Message });
                }
            }

            int errors = issues.Count(i => i.Severity == "error");
            int warnings = issues.Count(i => i.Severity == "warning");

            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ok = errors == 0,
                    modId = proj.ModId,
                    errors,
                    warnings,
                    issues
                }, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
            }
            else
            {
                Console.WriteLine($"检查模组: {proj.ModId} ({proj.ProjectRoot})");
                foreach (var issue in issues)
                {
                    string loc = issue.Line > 0 ? $"{issue.File}:{issue.Line}" : issue.File;
                    Console.WriteLine($"  [{issue.Severity.ToUpperInvariant()} {issue.Code}] {loc} - {issue.Message}");
                }
                Console.WriteLine(errors == 0
                    ? $"预检通过 ✓ ({warnings} 警告)"
                    : $"预检失败: {errors} 错误, {warnings} 警告");
            }

            return errors == 0 ? 0 : 2;
        }
    }
}
