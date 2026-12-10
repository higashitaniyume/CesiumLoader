using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Pipelines;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AstralParty.Toys.MCP.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Xunit;

namespace AstralParty.Toys.MCP.Tests
{
    /// <summary>
    /// 基于官方 ModelContextProtocol C# SDK 的端到端协议测试（内存流传输：McpClient ↔ McpServer）。
    /// </summary>
    public class McpServerProtocolTests : IDisposable
    {
        private readonly string _root;
        private readonly AgentBridgeClient _bridgeClient;

        public McpServerProtocolTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "astral-mcp-proto-" + Guid.NewGuid().ToString("N")[..8]);
            AgentBridgeLayout.EnsureDirectories(_root);
            _bridgeClient = new AgentBridgeClient(_root);
        }

        public void Dispose()
        {
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        }

        [Fact]
        public async Task Initialize_ReturnsServerInfoAndInstructions()
        {
            using var harness = new McpToolTestHarness(_bridgeClient);

            Assert.NotNull(harness.Client.ServerInfo);
            Assert.Equal(BridgeToolService.ServerName, harness.Client.ServerInfo.Name);
            Assert.Equal(BridgeToolService.ServerVersion, harness.Client.ServerInfo.Version);
            Assert.Contains("aptmcp_status", harness.Client.ServerInstructions);
            Assert.Contains("aptmcp_emergency_stop", harness.Client.ServerInstructions);
            Assert.False(string.IsNullOrEmpty(harness.Client.NegotiatedProtocolVersion));

            var tools = await harness.Client.ListToolsAsync();
            Assert.NotEmpty(tools);
        }

        [Fact]
        public async Task ListTools_ExposesAll48ToolsWithAnnotationsAndSchema()
        {
            using var harness = new McpToolTestHarness(_bridgeClient);

            var tools = await harness.Client.ListToolsAsync();
            Assert.Equal(48, tools.Count);

            var status = Assert.Single(tools, t => t.Name == "aptmcp_status");
            Assert.Equal("桥接状态", status.Title);
            Assert.True(status.ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.False(status.ProtocolTool.Annotations?.DestructiveHint);
            Assert.Equal("object", status.JsonSchema.GetProperty("type").GetString());

            var move = Assert.Single(tools, t => t.Name == "aptmcp_move");
            Assert.Equal("移动到目标地块", move.Title);
            Assert.False(move.ProtocolTool.Annotations?.ReadOnlyHint);
            Assert.True(move.ProtocolTool.Annotations?.DestructiveHint);
            Assert.True(move.JsonSchema.GetProperty("properties").TryGetProperty("landId", out _));
        }

        [Fact]
        public async Task CallTool_PreservesChineseTextAndReturnsIsErrorOnBusinessFailure()
        {
            using var harness = new McpToolTestHarness(_bridgeClient);

            var controlRes = await harness.Client.CallToolAsync(
                "aptmcp_control",
                new Dictionary<string, object> { ["enableActions"] = false, ["reason"] = "吉星派对中文测试" });

            Assert.NotEqual(true, controlRes.IsError);
            var text = Assert.IsType<TextContentBlock>(Assert.Single(controlRes.Content)).Text;
            Assert.Contains("吉星派对中文测试", text);

            var missingArg = await harness.Client.CallToolAsync("aptmcp_ask_battle");
            Assert.True(missingArg.IsError);
            var errText = Assert.IsType<TextContentBlock>(Assert.Single(missingArg.Content)).Text;
            Assert.Contains("accept", errText);
        }

        [Fact]
        public async Task CallTool_UnknownToolThrowsMcpProtocolException()
        {
            using var harness = new McpToolTestHarness(_bridgeClient);

            var ex = await Assert.ThrowsAsync<McpProtocolException>(
                () => harness.Client.CallToolAsync("aptmcp_nonexistent_tool").AsTask());
            Assert.Contains("aptmcp_nonexistent_tool", ex.Message);
        }

        [Fact]
        public async Task CallTool_WhenToolThrows_ServerReturnsIsErrorWithoutCrashing()
        {
            var c2s = new Pipe();
            var s2c = new Pipe();
            var builder = Host.CreateEmptyApplicationBuilder(null);
            builder.Logging.SetMinimumLevel(LogLevel.None);
            builder.Services
                .AddMcpServer()
                .WithStreamServerTransport(c2s.Reader.AsStream(), s2c.Writer.AsStream())
                .WithTools<FaultySampleTools>();

            using var host = builder.Build();
            await host.StartAsync();
            try
            {
                await using var client = await McpClient.CreateAsync(
                    new StreamClientTransport(c2s.Writer.AsStream(), s2c.Reader.AsStream()));

                var failed = await client.CallToolAsync("sample_throw");
                Assert.True(failed.IsError);

                // 服务器仍保持存活，后续请求正常响应
                var ok = await client.CallToolAsync("sample_echo", new Dictionary<string, object> { ["text"] = "吉星派对" });
                Assert.NotEqual(true, ok.IsError);
                var text = Assert.IsType<TextContentBlock>(Assert.Single(ok.Content)).Text;
                Assert.Equal("echo:吉星派对", text);
            }
            finally
            {
                c2s.Writer.Complete();
                s2c.Writer.Complete();
                await host.StopAsync(TimeSpan.FromSeconds(3));
            }
        }

        [McpServerToolType]
        private sealed class FaultySampleTools
        {
            [McpServerTool(Name = "sample_throw")]
            [Description("模拟抛出未处理异常")]
            public string Throw() => throw new InvalidOperationException("炸了");

            [McpServerTool(Name = "sample_echo")]
            [Description("回显文本")]
            public string Echo(string text) => "echo:" + text;
        }
    }
}
