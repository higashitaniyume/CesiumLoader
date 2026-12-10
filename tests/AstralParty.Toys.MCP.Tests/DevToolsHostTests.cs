using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AstralParty.Toys.MCP.Shared;
using Xunit;

namespace AstralParty.Toys.MCP.Tests
{
    public sealed class DevToolsHostTests : IDisposable
    {
        private readonly string _root;
        private readonly AgentBridgeClient _client;
        private readonly McpToolTestHarness _host;

        public DevToolsHostTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "astral-dev-mcp-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            AgentBridgeLayout.EnsureDirectories(_root);
            _client = new AgentBridgeClient(_root);
            _host = new McpToolTestHarness(_client, 3000);
        }

        public void Dispose()
        {
            _host.Dispose();
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        }

        private static JsonElement ParseArgs(string json)
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.Clone();
        }

        [Fact]
        public void ListTools_ContainsAllFiveReadOnlyDevTools()
        {
            var tools = _host.ListTools().ToDictionary(t => t.Name, StringComparer.Ordinal);
            foreach (string name in new[]
            {
                "aptmcp_dev_mods",
                "aptmcp_dev_diagnostics",
                "aptmcp_dev_inspect_ui",
                "aptmcp_dev_logs",
                "aptmcp_dev_shell"
            })
            {
                Assert.True(tools.ContainsKey(name), "缺少工具: " + name);
                Assert.True(tools[name].ReadOnly, name + " 应标记 ReadOnly=true");
                Assert.False(tools[name].Destructive, name + " 不应标记 Destructive");
            }
        }

        [Fact]
        public void DevLogs_ReadsLatestSessionAndFiltersModErrors()
        {
            string fakeGame = Path.Combine(_root, "Game");
            string logsDir = Path.Combine(fakeGame, "AstralParty_ModLoader", "logs");
            Directory.CreateDirectory(logsDir);

            File.WriteAllText(Path.Combine(logsDir, "cesium-loader-20261206-010000.log"),
                "[INF] DemoMod loaded\n[ERR] DemoMod failed to init\n[ERR] OtherMod warning\n");
            File.WriteAllText(Path.Combine(logsDir, "mod-errors-20261206-010000.log"),
                "[DemoMod] MissingMethodException\n");

            string argsJson = JsonSerializer.Serialize(new
            {
                gameDir = fakeGame,
                mod = "DemoMod",
                errorsOnly = true,
                limit = 20
            });
            var res = _host.CallTool("aptmcp_dev_logs", ParseArgs(argsJson));
            Assert.False(res.IsError);
            Assert.Contains("DemoMod failed to init", res.Text);
            Assert.Contains("MissingMethodException", res.Text);
            Assert.DoesNotContain("OtherMod warning", res.Text);
        }

        [Theory]
        [InlineData("exit")]
        [InlineData("dump test")]
        [InlineData("clear")]
        [InlineData("detach")]
        [InlineData("update open")]
        public void DevShell_BlocksUnsafeCommands(string unsafeCommand)
        {
            string argsJson = JsonSerializer.Serialize(new { command = unsafeCommand });
            var res = _host.CallTool("aptmcp_dev_shell", ParseArgs(argsJson));
            Assert.True(res.IsError);
        }

        [Fact]
        public async Task DevShell_RoundTripsWithNamedPipeServer()
        {
            if (!OperatingSystem.IsWindows()) return;

            int fakePid = 910000 + (Environment.ProcessId % 40000);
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
                string payload = JsonSerializer.Serialize(new { ok = true, pid = fakePid, command = req, text = "status-ok" });
                byte[] outBytes = Encoding.UTF8.GetBytes(payload);
                await server.WriteAsync(outBytes, 0, outBytes.Length);
                await server.FlushAsync();
            });

            string argsJson = JsonSerializer.Serialize(new { command = "status", pid = fakePid });
            var res = _host.CallTool("aptmcp_dev_shell", ParseArgs(argsJson));
            await serverTask.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.False(res.IsError, res.Text);
            Assert.Contains("status-ok", res.Text);
        }
    }
}
