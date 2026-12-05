using System.CommandLine;
using System.IO.Compression;
using Apcsm.Services;

namespace Apcsm.Commands
{
    internal static class BuildAndPackageCommands
    {
        private const long MaxPackageBytes = 64L * 1024 * 1024;
        private const long MaxEntryBytes = 64L * 1024 * 1024;
        private const long MaxTotalUncompressedBytes = 128L * 1024 * 1024;
        private const int MaxEntries = 8192;

        public static Command CreateBuild()
        {
            var cmd = new Command("build", "构建 mod (dotnet build)，默认自动同步 sidecar/config，支持一键部署");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录或 csproj(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var cfgOpt = new Option<string>("--config", "-c") { Description = "构建配置(默认 Release)", HelpName = "config" };
            var noSyncOpt = new Option<bool>("--no-sync") { Description = "构建后跳过 sidecar 与 config.json 同步" };
            var deployOpt = new Option<bool>("--deploy") { Description = "构建成功后自动部署到本机游戏目录" };
            var gameDirOpt = new Option<string>("--game-dir") { Description = "目标游戏目录(配合 --deploy)" };
            var regionOpt = new Option<string>("--region") { Description = "自动发现游戏时的区服偏好: cn / int" };

            cmd.Add(dirArg);
            cmd.Add(cfgOpt);
            cmd.Add(noSyncOpt);
            cmd.Add(deployOpt);
            cmd.Add(gameDirOpt);
            cmd.Add(regionOpt);

            cmd.SetAction(parseResult =>
            {
                string dir = parseResult.GetValue(dirArg) ?? ".";
                string config = parseResult.GetValue(cfgOpt) ?? "Release";
                bool noSync = parseResult.GetValue(noSyncOpt);
                bool deploy = parseResult.GetValue(deployOpt);
                string gameDir = parseResult.GetValue(gameDirOpt);
                string region = parseResult.GetValue(regionOpt);

                var proj = ModProjectLocator.Resolve(dir);
                if (proj == null)
                {
                    Console.Error.WriteLine($"未找到 csproj: {dir}");
                    return 1;
                }

                Console.WriteLine($"构建 {proj.CsprojPath} ({config})...");
                int code = ModProjectLocator.RunProcess("dotnet", $"build \"{proj.CsprojPath}\" -c {config} --nologo");
                if (code != 0)
                {
                    Console.Error.WriteLine("构建失败");
                    return code;
                }

                string dll = proj.GetOutputDll(config);
                Console.WriteLine($"构建成功: {dll}");

                if (!noSync && File.Exists(dll))
                {
                    SyncAndCheckCommands.ExecuteSync(dir, config, verifyOnly: false, skipConfig: false);
                }

                if (deploy)
                {
                    return DeployLogsShellCommands.ExecuteDeploy(dir, config, gameDir, region, overwriteConfig: false);
                }

                return 0;
            });

            return cmd;
        }

        public static Command CreatePackage(string cmdName)
        {
            var cmd = new Command("package", "打包 mod 为分发 zip(DLL + sidecar + PDB + config.json + data/sounds + 预检)");
            var dirArg = new Argument<string>("dir") { Description = "mod 项目目录(默认当前目录)", Arity = ArgumentArity.ZeroOrOne };
            var outOpt = new Option<string>("--output", "-o") { Description = "输出 zip 路径或目录(默认 <dir>/<ModId>-<version>.zip)", HelpName = "out.zip" };
            var cfgOpt = new Option<string>("--config", "-c") { Description = "构建配置(默认 Release)" };
            var stableAliasOpt = new Option<bool>("--stable-alias") { Description = "同时在同目录输出不带版本号的 <ModId>.zip 固定别名" };

            cmd.Add(dirArg);
            cmd.Add(outOpt);
            cmd.Add(cfgOpt);
            cmd.Add(stableAliasOpt);

            cmd.SetAction(parseResult => ExecutePackage(
                cmdName,
                parseResult.GetValue(dirArg) ?? ".",
                parseResult.GetValue(outOpt),
                parseResult.GetValue(cfgOpt) ?? "Release",
                parseResult.GetValue(stableAliasOpt)));

            return cmd;
        }

        public static int ExecutePackage(string cmdName, string dir, string outZip, string config, bool stableAlias)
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
                Console.Error.WriteLine($"未找到构建产物: {dll} (先运行 {cmdName} build)");
                return 1;
            }

            if (!File.Exists(proj.SidecarPath))
            {
                Console.Error.WriteLine($"缺少 sidecar: {proj.SidecarPath} (先运行 {cmdName} sync)");
                return 1;
            }

            ModSidecar meta = SidecarService.ParseJson(File.ReadAllText(proj.SidecarPath));
            if (!string.Equals(meta.Id, proj.ModId, StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"打包预检失败: sidecar id '{meta.Id}' 与程序集名 '{proj.ModId}' 不一致");
                return 2;
            }

            string version = string.IsNullOrWhiteSpace(meta.Version) ? "1.0.0" : meta.Version.Trim();
            string defaultZipName = $"{proj.ModId}-{version}.zip";

            if (outZip != null)
            {
                if (Directory.Exists(outZip)
                    || outZip.EndsWith(Path.DirectorySeparatorChar)
                    || outZip.EndsWith(Path.AltDirectorySeparatorChar)
                    || !outZip.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    outZip = Path.Combine(outZip, defaultZipName);
                }
            }
            else
            {
                outZip = Path.Combine(proj.ProjectRoot, defaultZipName);
            }

            string fullOutZip = Path.GetFullPath(outZip);
            string outParent = Path.GetDirectoryName(fullOutZip);
            if (!string.IsNullOrEmpty(outParent)) Directory.CreateDirectory(outParent);

            // 收集打包条目
            var entries = new List<(string SourcePath, string EntryName)>();
            entries.Add((dll, $"{proj.ModId}/{proj.ModId}.dll"));
            entries.Add((proj.SidecarPath, $"{proj.ModId}/{proj.ModId}.json"));

            string pdb = proj.GetOutputPdb(config);
            if (File.Exists(pdb))
                entries.Add((pdb, $"{proj.ModId}/{proj.ModId}.pdb"));

            if (File.Exists(proj.ConfigPath))
                entries.Add((proj.ConfigPath, $"{proj.ModId}/config.json"));

            foreach (string assetDirName in new[] { "data", "sounds" })
            {
                string assetRoot = Path.Combine(proj.ProjectRoot, assetDirName);
                if (!Directory.Exists(assetRoot)) continue;
                foreach (string file in Directory.GetFiles(assetRoot, "*", SearchOption.AllDirectories))
                {
                    string rel = Path.GetRelativePath(proj.ProjectRoot, file).Replace('\\', '/');
                    if (rel.Contains("..")) continue;
                    entries.Add((file, $"{proj.ModId}/{rel}"));
                }
            }

            // Toys ModImport 对齐预检
            if (entries.Count > MaxEntries)
            {
                Console.Error.WriteLine($"打包预检失败: 条目数 {entries.Count} 超过上限 {MaxEntries}");
                return 2;
            }
            long totalBytes = 0;
            foreach (var (src, entryName) in entries)
            {
                long len = new FileInfo(src).Length;
                if (len > MaxEntryBytes)
                {
                    Console.Error.WriteLine($"打包预检失败: 条目 {entryName} 大小 {len} 超过 64 MB");
                    return 2;
                }
                totalBytes += len;
            }
            if (totalBytes > MaxTotalUncompressedBytes)
            {
                Console.Error.WriteLine($"打包预检失败: 解压总量 {totalBytes} 超过 128 MB");
                return 2;
            }

            if (File.Exists(fullOutZip)) File.Delete(fullOutZip);
            using (var zip = ZipFile.Open(fullOutZip, ZipArchiveMode.Create))
            {
                foreach (var (src, entryName) in entries)
                    zip.CreateEntryFromFile(src, entryName, CompressionLevel.Optimal);
            }

            long zipSize = new FileInfo(fullOutZip).Length;
            if (zipSize > MaxPackageBytes)
            {
                Console.Error.WriteLine($"打包预检失败: 压缩包大小 {zipSize} 超过 64 MB");
                return 2;
            }

            Console.WriteLine($"已打包: {fullOutZip} ({entries.Count} 个文件, {zipSize / 1024.0:F1} KB)");
            if (stableAlias)
            {
                string aliasPath = Path.Combine(outParent ?? ".", proj.ModId + ".zip");
                if (!string.Equals(Path.GetFullPath(aliasPath), fullOutZip, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(fullOutZip, aliasPath, true);
                    Console.WriteLine($"  固定别名: {aliasPath}");
                }
            }
            if (!File.Exists(pdb))
                Console.WriteLine($"  提示: 未找到 {Path.GetFileName(pdb)}，包内不含调试符号");

            return 0;
        }
    }
}
