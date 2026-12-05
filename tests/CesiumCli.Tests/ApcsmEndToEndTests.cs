using System.Diagnostics;
using System.IO.Compression;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Xunit;

namespace CesiumCli.Tests
{
    public sealed class ApcsmEndToEndTests
    {
        private static string FindApcsmDll()
        {
            string baseDir = AppContext.BaseDirectory;
            string direct = Path.Combine(baseDir, "apcsm.dll");
            if (File.Exists(direct)) return direct;
            throw new FileNotFoundException("找不到 apcsm.dll", direct);
        }

        private static (int ExitCode, string Stdout, string Stderr) RunApcsm(string args, string workingDir = null)
        {
            var psi = new ProcessStartInfo("dotnet", $"\"{FindApcsmDll()}\" {args}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            if (!string.IsNullOrEmpty(workingDir)) psi.WorkingDirectory = workingDir;

            using var p = Process.Start(psi);
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();
            return (p.ExitCode, stdout, stderr);
        }

        [Fact]
        public void FullLifecycle_NewBuildSyncCheckPackageDeployLogs_Works()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "apcsm-e2e-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                // 1. new
                var rNew = RunApcsm($"new DemoMod --output \"{tempRoot}\" --author Tester --desc \"Demo description\"");
                Assert.Equal(0, rNew.ExitCode);

                string modDir = Path.Combine(tempRoot, "DemoMod");
                Assert.True(File.Exists(Path.Combine(modDir, "DemoMod.csproj")));
                Assert.True(File.Exists(Path.Combine(modDir, "AGENTS.md")));
                Assert.True(File.Exists(Path.Combine(modDir, ".github", "workflows", "release.yml")));
                Assert.True(File.Exists(Path.Combine(modDir, "refs", "CesiumLoader.SDK.dll")));
                Assert.True(File.Exists(Path.Combine(modDir, "refs", "CesiumLoader.Analyzers.dll")));

                // 修改版本到 1.2.3 检验 sync 与 package 不再硬编码 1.0.0
                string asmPath = Path.Combine(modDir, "AssemblyInfo.cs");
                File.WriteAllText(asmPath, File.ReadAllText(asmPath).Replace("\"1.0.0\"", "\"1.2.3\""));

                // 新增附带资源目录，验证 package 会打进去
                string dataDir = Path.Combine(modDir, "data");
                Directory.CreateDirectory(dataDir);
                File.WriteAllText(Path.Combine(dataDir, "sample.txt"), "hello-data");

                // 2. build (自动 sync sidecar 与 config.json)
                var rBuild = RunApcsm($"build \"{modDir}\" -c Release");
                Assert.True(rBuild.ExitCode == 0, $"build failed:\n{rBuild.Stdout}\n{rBuild.Stderr}");

                string sidecarText = File.ReadAllText(Path.Combine(modDir, "DemoMod.json"));
                Assert.Contains("\"version\": \"1.2.3\"", sidecarText);

                // 3. sync --verify 应该 0 退出码
                var rVerifySync = RunApcsm($"sync \"{modDir}\" --verify");
                Assert.True(rVerifySync.ExitCode == 0, $"sync --verify failed:\n{rVerifySync.Stdout}\n{rVerifySync.Stderr}");

                // 4. check --json 应该通过
                var rCheck = RunApcsm($"check \"{modDir}\" --json");
                Assert.True(rCheck.ExitCode == 0, $"check failed:\n{rCheck.Stdout}\n{rCheck.Stderr}");
                using (var doc = JsonDocument.Parse(rCheck.Stdout))
                {
                    Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
                }

                // 5. package --stable-alias 应产出 DemoMod-1.2.3.zip 与 DemoMod.zip，且含 config.json 和 data/sample.txt
                string outDir = Path.Combine(tempRoot, "out");
                var rPkg = RunApcsm($"package \"{modDir}\" -o \"{outDir}\" --stable-alias");
                Assert.True(rPkg.ExitCode == 0, $"package failed:\n{rPkg.Stdout}\n{rPkg.Stderr}");

                string versionedZip = Path.Combine(outDir, "DemoMod-1.2.3.zip");
                string stableZip = Path.Combine(outDir, "DemoMod.zip");
                Assert.True(File.Exists(versionedZip));
                Assert.True(File.Exists(stableZip));

                using (var archive = ZipFile.OpenRead(versionedZip))
                {
                    var names = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    Assert.Contains("DemoMod/DemoMod.dll", names);
                    Assert.Contains("DemoMod/DemoMod.json", names);
                    Assert.Contains("DemoMod/config.json", names);
                    Assert.Contains("DemoMod/data/sample.txt", names);
                }

                // 6. deploy 到模拟游戏目录，验证保留玩家已有 config.json
                string fakeGame = Path.Combine(tempRoot, "FakeGame");
                string existingModDir = Path.Combine(fakeGame, "AstralParty_ModLoader", "mods", "DemoMod");
                Directory.CreateDirectory(existingModDir);
                File.WriteAllText(Path.Combine(existingModDir, "config.json"), "{\"enabled\":false,\"custom\":42}");

                var rDeploy = RunApcsm($"deploy \"{modDir}\" --game-dir \"{fakeGame}\"");
                Assert.True(rDeploy.ExitCode == 0, $"deploy failed:\n{rDeploy.Stdout}\n{rDeploy.Stderr}");
                Assert.True(File.Exists(Path.Combine(existingModDir, "DemoMod.dll")));
                Assert.True(File.Exists(Path.Combine(existingModDir, "data", "sample.txt")));
                Assert.Contains("\"custom\":42", File.ReadAllText(Path.Combine(existingModDir, "config.json")));

                // 7. verify mods 目录
                var rVerify = RunApcsm($"verify \"{Path.Combine(fakeGame, "AstralParty_ModLoader", "mods")}\"");
                Assert.Equal(0, rVerify.ExitCode);

                // 8. logs --errors --json
                string logsDir = Path.Combine(fakeGame, "AstralParty_ModLoader", "logs");
                Directory.CreateDirectory(logsDir);
                File.WriteAllText(Path.Combine(logsDir, "cesium-loader-20261206-010000.log"), "[INF] ok\n[ERR] DemoMod boom\n");
                File.WriteAllText(Path.Combine(logsDir, "mod-errors-20261206-010000.log"), "[DemoMod] test err\n");

                var rLogs = RunApcsm($"logs --game-dir \"{fakeGame}\" --errors --mod DemoMod --json");
                Assert.Equal(0, rLogs.ExitCode);
                Assert.Contains("DemoMod boom", rLogs.Stdout);
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        [Fact]
        public async Task ShellCommand_RoundTripsWithNamedPipeServer()
        {
            if (!OperatingSystem.IsWindows()) return;

            int fakePid = 900000 + (Environment.ProcessId % 50000);
            string pipeName = "cesium-shell-" + fakePid;

            using var server = new NamedPipeServerStream(
                pipeName,
                PipeDirection.InOut,
                1,
                PipeTransmissionMode.Message,
                PipeOptions.Asynchronous);

            var serverTask = Task.Run(async () =>
            {
                await server.WaitForConnectionAsync();
                byte[] buf = new byte[1024];
                int n = await server.ReadAsync(buf, 0, buf.Length);
                string req = Encoding.UTF8.GetString(buf, 0, n);
                string resp = JsonSerializer.Serialize(new
                {
                    ok = true,
                    pid = fakePid,
                    profile = "P1",
                    command = req,
                    lines = new[] { "CesiumLoader test ok" },
                    text = "CesiumLoader test ok"
                });
                byte[] respBytes = Encoding.UTF8.GetBytes(resp);
                await server.WriteAsync(respBytes, 0, respBytes.Length);
                await server.FlushAsync();
            });

            var res = RunApcsm($"shell --pid {fakePid} status --json");
            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(res.ExitCode == 0, $"shell failed:\n{res.Stdout}\n{res.Stderr}");
            Assert.Contains("CesiumLoader test ok", res.Stdout);
            Assert.Contains("\"command\":\"status\"", res.Stdout.Replace(" ", ""));
        }
    }
}
