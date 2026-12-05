using System.CommandLine;
using System.Text.Json;
using Apcsm.Services;
using CesiumLoader.SDK.Manifests;

namespace Apcsm.Commands
{
    internal static class DeployLogsShellCommands
    {
        // ------------------------------ deploy ------------------------------

        public static Command CreateDeploy()
        {
            var cmd = new Command("deploy", "将已构建的模组一键部署到本机游戏 AstralParty_ModLoader/mods/");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var cfgOpt = new Option<string>("--config", "-c") { Description = "构建配置(默认 Release)" };
            var gameDirOpt = new Option<string>("--game-dir") { Description = "游戏目录(默认自动探测或读 CESIUM_GAME_DIR)" };
            var regionOpt = new Option<string>("--region") { Description = "自动探测区服偏好: cn / int" };
            var overwriteCfgOpt = new Option<bool>("--overwrite-config") { Description = "覆盖目标目录中已有的 config.json(默认保留用户配置)" };

            cmd.Add(dirArg);
            cmd.Add(cfgOpt);
            cmd.Add(gameDirOpt);
            cmd.Add(regionOpt);
            cmd.Add(overwriteCfgOpt);

            cmd.SetAction(parseResult => ExecuteDeploy(
                parseResult.GetValue(dirArg) ?? ".",
                parseResult.GetValue(cfgOpt) ?? "Release",
                parseResult.GetValue(gameDirOpt),
                parseResult.GetValue(regionOpt),
                parseResult.GetValue(overwriteCfgOpt)));

            return cmd;
        }

        public static int ExecuteDeploy(string dir, string config, string gameDir, string region, bool overwriteConfig)
        {
            var proj = ModProjectLocator.Resolve(dir);
            if (proj == null)
            {
                Console.Error.WriteLine($"未找到模组项目: {dir}");
                return 1;
            }

            string dll = proj.GetOutputDll(config);
            if (!File.Exists(dll))
            {
                Console.Error.WriteLine($"未找到构建产物: {dll}（请先运行 build）");
                return 1;
            }

            string resolvedGame = GameLocator.ResolveGameDir(gameDir, region);
            if (string.IsNullOrEmpty(resolvedGame))
            {
                Console.Error.WriteLine("未能自动探测游戏安装目录，请指定 --game-dir <路径> 或设置环境变量 CESIUM_GAME_DIR");
                return 1;
            }

            string loaderRoot = GameLocator.ResolveLoaderRoot(resolvedGame);
            string modsRoot = Path.Combine(loaderRoot, "mods");
            string disabledRoot = Path.Combine(loaderRoot, "disabled_mods");

            string targetModDir = Path.Combine(modsRoot, proj.ModId);
            string disabledModDir = Path.Combine(disabledRoot, proj.ModId);
            bool inDisabled = !Directory.Exists(targetModDir) && Directory.Exists(disabledModDir);
            if (inDisabled)
            {
                targetModDir = disabledModDir;
                Console.WriteLine($"⚠ 检测到 {proj.ModId} 当前处于停用状态 (disabled_mods)，将更新停用目录中的文件");
            }

            Directory.CreateDirectory(targetModDir);
            File.Copy(dll, Path.Combine(targetModDir, proj.ModId + ".dll"), true);
            string pdb = proj.GetOutputPdb(config);
            if (File.Exists(pdb))
                File.Copy(pdb, Path.Combine(targetModDir, proj.ModId + ".pdb"), true);
            if (File.Exists(proj.SidecarPath))
                File.Copy(proj.SidecarPath, Path.Combine(targetModDir, proj.ModId + ".json"), true);

            string dstConfig = Path.Combine(targetModDir, "config.json");
            if (File.Exists(proj.ConfigPath) && (overwriteConfig || !File.Exists(dstConfig)))
            {
                File.Copy(proj.ConfigPath, dstConfig, true);
            }

            foreach (string assetDirName in new[] { "data", "sounds" })
            {
                string srcAsset = Path.Combine(proj.ProjectRoot, assetDirName);
                if (!Directory.Exists(srcAsset)) continue;
                string dstAsset = Path.Combine(targetModDir, assetDirName);
                CopyDirectory(srcAsset, dstAsset);
            }

            Console.WriteLine($"已部署 {proj.ModId} -> {targetModDir}");
            return 0;
        }

        private static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(src, file);
                string target = Path.Combine(dst, rel);
                string parent = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(file, target, true);
            }
        }

        // ------------------------------ logs ------------------------------

        public static Command CreateLogs()
        {
            var cmd = new Command("logs", "读取最近一次启动会话的 CesiumLoader 引导/行为/错误日志");
            var gameDirOpt = new Option<string>("--game-dir") { Description = "游戏目录或 AstralParty_ModLoader 目录" };
            var regionOpt = new Option<string>("--region") { Description = "自动探测区服偏好: cn / int" };
            var tailOpt = new Option<int>("--tail", "-n") { Description = "每个日志文件尾部行数(默认 80)" };
            var errorsOpt = new Option<bool>("--errors") { Description = "仅显示错误日志与 [ERR]/[WRN] 行" };
            var modOpt = new Option<string>("--mod") { Description = "按模组名/标签过滤日志行" };
            var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出供脚本/Agent 消费" };

            cmd.Add(gameDirOpt);
            cmd.Add(regionOpt);
            cmd.Add(tailOpt);
            cmd.Add(errorsOpt);
            cmd.Add(modOpt);
            cmd.Add(jsonOpt);

            cmd.SetAction(parseResult => ExecuteLogs(
                parseResult.GetValue(gameDirOpt),
                parseResult.GetValue(regionOpt),
                parseResult.GetValue(tailOpt) is int t && t > 0 ? t : 80,
                parseResult.GetValue(errorsOpt),
                parseResult.GetValue(modOpt),
                parseResult.GetValue(jsonOpt)));

            return cmd;
        }

        public static int ExecuteLogs(string gameDir, string region, int tailLines, bool errorsOnly, string modFilter, bool asJson)
        {
            string resolved = GameLocator.ResolveGameDir(gameDir, region);
            if (string.IsNullOrEmpty(resolved))
            {
                Console.Error.WriteLine("未能定位游戏目录，请通过 --game-dir 指定");
                return 1;
            }

            string logsDir = Directory.Exists(Path.Combine(resolved, "logs"))
                ? Path.Combine(resolved, "logs")
                : Path.Combine(GameLocator.ResolveLoaderRoot(resolved), "logs");

            if (!Directory.Exists(logsDir))
            {
                Console.Error.WriteLine($"日志目录不存在: {logsDir}");
                return 1;
            }

            var latestFiles = new List<(string Kind, string Path)>();
            string[] prefixes = errorsOnly
                ? new[] { "mod-errors-", "cesium-loader-", "activity-mod-" }
                : new[] { "cesium-loader-", "bootstrap-", "activity-mod-", "mod-errors-" };

            foreach (string prefix in prefixes)
            {
                string newest = Directory.GetFiles(logsDir, prefix + "*.log")
                    .OrderByDescending(f => new FileInfo(f).LastWriteTimeUtc)
                    .FirstOrDefault();
                if (newest != null)
                    latestFiles.Add((prefix.TrimEnd('-'), newest));
            }

            var payload = new List<object>();
            foreach (var (kind, path) in latestFiles)
            {
                var lines = ReadTailLines(path, tailLines, errorsOnly && kind != "mod-errors", modFilter);
                payload.Add(new { kind, file = Path.GetFileName(path), fullPath = path, lines });
                if (!asJson)
                {
                    Console.WriteLine($"=== {kind}: {Path.GetFileName(path)} ({lines.Count} 行) ===");
                    foreach (string line in lines) Console.WriteLine(line);
                }
            }

            if (asJson)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { logsDir, sessions = payload }, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }));
            }

            return 0;
        }

        private static List<string> ReadTailLines(string path, int tail, bool onlyErrWarn, string modFilter)
        {
            var all = new List<string>();
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs);
                while (!sr.EndOfStream)
                {
                    string line = sr.ReadLine();
                    if (line == null) break;
                    if (onlyErrWarn && !line.Contains("[ERR]", StringComparison.OrdinalIgnoreCase)
                                    && !line.Contains("[WRN]", StringComparison.OrdinalIgnoreCase)
                                    && !line.Contains("failed", StringComparison.OrdinalIgnoreCase)
                                    && !line.Contains("error", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (!string.IsNullOrWhiteSpace(modFilter)
                        && !line.Contains(modFilter, StringComparison.OrdinalIgnoreCase))
                        continue;
                    all.Add(line);
                }
            }
            catch { }

            if (all.Count <= tail) return all;
            return all.Skip(all.Count - tail).ToList();
        }

        // ------------------------------ shell ------------------------------

        public static Command CreateShell()
        {
            var cmd = new Command("shell", "通过本地 Named Pipe 向运行中的 CesiumLoader Debug Shell 发送命令");
            var argsArg = new Argument<string[]>("command") { Description = "要执行的 shell 命令与参数(如 status / mods --all / get loader.logLevel)", Arity = ArgumentArity.ZeroOrMore };
            var pidOpt = new Option<int?>("--pid") { Description = "指定目标游戏进程 PID(多开时使用)" };
            var listOpt = new Option<bool>("--list") { Description = "列出当前在线的所有 CesiumLoader Shell 实例" };
            var jsonOpt = new Option<bool>("--json") { Description = "原样输出 JSON 响应" };
            var timeoutOpt = new Option<int>("--timeout") { Description = "连接超时毫秒(默认 4000)" };

            cmd.Add(argsArg);
            cmd.Add(pidOpt);
            cmd.Add(listOpt);
            cmd.Add(jsonOpt);
            cmd.Add(timeoutOpt);

            cmd.SetAction(parseResult =>
            {
                string[] parts = parseResult.GetValue(argsArg) ?? Array.Empty<string>();
                int? pid = parseResult.GetValue(pidOpt);
                bool list = parseResult.GetValue(listOpt);
                bool asJson = parseResult.GetValue(jsonOpt);
                int timeout = parseResult.GetValue(timeoutOpt);
                if (timeout <= 0) timeout = 4000;

                return ExecuteShell(parts, pid, list, asJson, timeout);
            });

            return cmd;
        }

        public static int ExecuteShell(string[] commandParts, int? pid, bool listOnly, bool asJson, int timeoutMs)
        {
            var endpoints = ShellPipeClient.Discover();
            if (listOnly)
            {
                if (asJson)
                {
                    Console.WriteLine(JsonSerializer.Serialize(endpoints, new JsonSerializerOptions { WriteIndented = true }));
                }
                else if (endpoints.Count == 0)
                {
                    Console.WriteLine("(未发现运行中的 CesiumLoader Shell 管道)");
                }
                else
                {
                    foreach (var ep in endpoints)
                        Console.WriteLine($"pid={ep.Pid}  pipe=\\\\.\\pipe\\{ep.PipeName}");
                }
                return 0;
            }

            if (commandParts == null || commandParts.Length == 0)
            {
                Console.Error.WriteLine("请提供 shell 命令（例如 `apcsm shell status`），或用 `--list` 列出在线实例");
                return 1;
            }

            string pipeName;
            if (pid.HasValue)
            {
                pipeName = ShellPipeClient.PipePrefix + pid.Value;
            }
            else if (endpoints.Count == 0)
            {
                Console.Error.WriteLine("未发现运行中的 CesiumLoader 实例（请确认游戏已启动且 doorstop_config.json 中 debugShell=true）");
                return 1;
            }
            else
            {
                pipeName = endpoints[0].PipeName;
                if (endpoints.Count > 1 && !asJson)
                    Console.Error.WriteLine($"⚠ 发现 {endpoints.Count} 个在线实例，默认连接 pid={endpoints[0].Pid}（可用 --pid 指定）");
            }

            string cmdLine = string.Join(" ", commandParts.Select(a => a.Contains(' ') ? $"\"{a}\"" : a));
            var resp = ShellPipeClient.Send(pipeName, cmdLine, timeoutMs);

            if (asJson)
            {
                if (!string.IsNullOrEmpty(resp.RawJson))
                    Console.WriteLine(resp.RawJson);
                else
                    Console.WriteLine(JsonSerializer.Serialize(resp, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                if (!resp.Ok && !string.IsNullOrEmpty(resp.Error))
                {
                    Console.Error.WriteLine("错误: " + resp.Error);
                }
                if (!string.IsNullOrEmpty(resp.Text))
                    Console.WriteLine(resp.Text);
            }

            return resp.Ok ? 0 : 1;
        }

        // ------------------------------ list & verify ------------------------------

        public static Command CreateList()
        {
            var cmd = new Command("list", "列出 mods 目录下所有 mod 的元数据(读 sidecar)");
            var dirArg = new Argument<string>("mods_dir") { Description = "mods 目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            cmd.Add(dirArg);
            cmd.SetAction(parseResult => ExecuteList(parseResult.GetValue(dirArg) ?? "."));
            return cmd;
        }

        public static Command CreateVerify()
        {
            var cmd = new Command("verify", "检查依赖完整性与 SDK 版本兼容性(模拟加载器判定)");
            var dirArg = new Argument<string>("mods_dir") { Description = "mods 目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            cmd.Add(dirArg);
            cmd.SetAction(parseResult => ExecuteVerify(parseResult.GetValue(dirArg) ?? "."));
            return cmd;
        }

        private sealed class ModLoc
        {
            public string Id = "";
            public string Sidecar;
        }

        private static List<ModLoc> ScanMods(string modsDir)
        {
            var result = new List<ModLoc>();
            if (!Directory.Exists(modsDir)) return result;

            foreach (string sub in Directory.GetDirectories(modsDir))
            {
                string id = Path.GetFileName(sub);
                if (string.IsNullOrEmpty(id)) continue;
                string dll = Path.Combine(sub, id + ".dll");
                if (!File.Exists(dll)) continue;
                string sc = Path.Combine(sub, id + ".json");
                result.Add(new ModLoc { Id = id, Sidecar = File.Exists(sc) ? sc : null });
            }

            foreach (string file in Directory.GetFiles(modsDir, "*.dll"))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                if (result.Any(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase))) continue;
                string sc = Path.ChangeExtension(file, ".json");
                result.Add(new ModLoc { Id = id, Sidecar = File.Exists(sc) ? sc : null });
            }

            result.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public static int ExecuteList(string modsDir)
        {
            if (!Directory.Exists(modsDir))
            {
                Console.Error.WriteLine($"目录不存在: {modsDir}");
                return 1;
            }
            var mods = ScanMods(modsDir);
            if (mods.Count == 0) { Console.WriteLine("(无 mod)"); return 0; }

            Console.WriteLine($"mods 目录: {modsDir}");
            Console.WriteLine($"{"ID",-24} {"版本",-10} {"SDK",-10} 权限  依赖");
            foreach (var mod in mods)
            {
                if (mod.Sidecar == null)
                {
                    Console.WriteLine($"{mod.Id,-24} (无 sidecar)");
                    continue;
                }
                var meta = SidecarService.ParseJson(File.ReadAllText(mod.Sidecar));
                string deps = meta.Dependencies.Count == 0
                    ? "-"
                    : string.Join(",", meta.Dependencies.Select(d => $"{d.Id}{(d.MinVersion == null ? "" : ">=" + d.MinVersion)}"));
                Console.WriteLine($"{meta.Id,-24} {meta.Version,-10} {(meta.SdkVersion ?? ""),-10} {meta.Permissions,6}  {deps}");
            }
            return 0;
        }

        public static int ExecuteVerify(string modsDir)
        {
            if (!Directory.Exists(modsDir))
            {
                Console.Error.WriteLine($"目录不存在: {modsDir}");
                return 1;
            }

            string sdkVersion = SdkVersion.Current;
            var mods = ScanMods(modsDir);
            var dlls = mods.Select(m => m.Id).ToList();
            var metas = new Dictionary<string, ModSidecar>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in mods)
            {
                if (mod.Sidecar != null)
                    metas[mod.Id] = SidecarService.ParseJson(File.ReadAllText(mod.Sidecar));
            }

            Console.WriteLine($"验证 mods 目录: {modsDir} (SDK 版本 {sdkVersion})");
            Console.WriteLine();
            bool anyError = false;
            foreach (string dll in dlls.OrderBy(x => x))
            {
                if (!metas.TryGetValue(dll, out var meta))
                {
                    Console.WriteLine($"[跳过] {dll}  无 sidecar(旧 mod, 兼容)");
                    continue;
                }
                var issues = new List<string>();
                if (!string.IsNullOrEmpty(meta.SdkVersion) && SidecarService.CompareVersion(meta.SdkVersion, sdkVersion) > 0)
                    issues.Add($"需要 SDK {meta.SdkVersion} > 当前 {sdkVersion}");
                foreach (var (depId, minVer) in meta.Dependencies)
                {
                    if (!dlls.Contains(depId, StringComparer.OrdinalIgnoreCase))
                        issues.Add($"缺失依赖 {depId}");
                    else if (minVer != null && metas.TryGetValue(depId, out var depMeta)
                             && SidecarService.CompareVersion(depMeta.Version, minVer) < 0)
                        issues.Add($"依赖 {depId} 版本过低(需 {minVer}, 有 {depMeta.Version})");
                }

                if (issues.Count > 0)
                {
                    Console.WriteLine($"[拒绝] {dll}  {string.Join("; ", issues)}");
                    anyError = true;
                }
                else
                {
                    string deps = meta.Dependencies.Count == 0 ? "-" : string.Join(",", meta.Dependencies.Select(d => d.Id));
                    Console.WriteLine($"[通过] {dll}  v{meta.Version}  依赖: {deps}");
                }
            }

            Console.WriteLine();
            Console.WriteLine(anyError ? "存在不兼容项(加载器会跳过被拒 mod)" : "全部兼容 ✓");
            return anyError ? 2 : 0;
        }
    }
}
