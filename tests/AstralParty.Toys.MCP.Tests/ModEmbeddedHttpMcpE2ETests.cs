using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Mod.Mcp;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace AstralParty.Toys.MCP.Tests
{
    /// <summary>
    /// 真实回环 TCP 端到端互操作测试：
    /// 使用微软官方 <see cref="McpClient"/> + <see cref="HttpClientTransport"/>（Streamable HTTP）
    /// 直接连接游戏内 <see cref="LocalHttpServer"/> + <see cref="McpProtocolHandler"/>，
    /// 验证零外部进程直连架构与官方 MCP SDK 完全兼容。
    /// </summary>
    public sealed class ModEmbeddedHttpMcpE2ETests
    {
        private sealed class MockModRuntime : IMcpToolRuntime
        {
            public bool EnableActions;
            public string PendingKind = AgentPendingKind.None;
            public long PendingSn;
            public bool PendingActionable;

            public Dictionary<string, object> BuildHealthInfo(long nowMs) => new()
            {
                ["ok"] = true,
                ["transport"] = "streamable-http"
            };

            public McpToolOutput BuildStatusText(long nowMs) =>
                McpToolOutput.Ok($"✅ 游戏内 MCP 直连服务运行中 (enableActions={EnableActions})");

            public McpToolOutput CaptureStateJson(long nowMs) =>
                McpToolOutput.Ok("{\"Scene\":\"Lobby\",\"InRoom\":false}");

            public PendingSnapshotSignature CapturePendingSignature(long nowMs) =>
                new PendingSnapshotSignature(PendingKind, PendingSn, PendingActionable);

            public McpToolOutput BuildPendingText(long nowMs) =>
                McpToolOutput.Ok(McpProtocolHandler.FormatPendingDetail(new AgentPending
                {
                    Kind = PendingKind,
                    Sn = PendingSn,
                    Actionable = PendingActionable,
                    Source = "e2e",
                    SinceMs = nowMs
                }, nowMs));

            public McpToolOutput FormatEvents(int limit) => McpToolOutput.Ok("事件 最后 1 条:\n{\"Type\":\"Move\"}");
            public McpToolOutput FormatActions(int limit) => McpToolOutput.Ok("原始动作 最后 1 条:\n{\"Id\":5027}");

            public McpToolOutput UpdateControl(bool? enableActions, bool? pauseActions, bool? dryRun, string reason, long nowMs)
            {
                if (enableActions.HasValue) EnableActions = enableActions.Value;
                return McpToolOutput.Ok($"✅ 开关已更新: enableActions={EnableActions}, reason={reason}");
            }

            public McpToolOutput ReadLoaderLogs(string gameDir, string modFilter, bool errorsOnly, int limit) =>
                McpToolOutput.Ok("=== cesium-loader-latest.log (1 行) ===\n[INF] ready");

            public BridgeResult ExecuteCommand(BridgeCommand command)
            {
                if (!AgentBridgeLayout.IsReadOnlyTool(command.Tool) && !EnableActions)
                    return BridgeResult.Failure(command.Id, command.Tool, AgentBridgeLayout.Code.Rejected, "只读模式拒绝执行");
                return BridgeResult.Success(command.Id, command.Tool, "ok:" + command.Tool, 1);
            }
        }

        [Fact]
        public async Task OfficialMcpSdkClient_ConnectsOverStreamableHttp_ListsAndCallsTools()
        {
            var runtime = new MockModRuntime();
            var handler = new McpProtocolHandler(runtime, "2.0.0-e2e");
            var server = new LocalHttpServer(handler.Handle);
            Assert.True(server.Start(0, out string err), err);

            using var cts = new CancellationTokenSource();
            var pump = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    server.Tick(AgentBridgeLayout.NowMs());
                    await Task.Delay(5);
                }
            });

            try
            {
                var transport = new HttpClientTransport(new HttpClientTransportOptions
                {
                    Endpoint = new Uri(server.McpUrl),
                    TransportMode = HttpTransportMode.StreamableHttp
                });

                await using var client = await McpClient.CreateAsync(transport);

                Assert.NotNull(client.ServerInfo);
                Assert.Equal(McpToolCatalog.ServerName, client.ServerInfo.Name);
                Assert.Equal("2.0.0-e2e", client.ServerInfo.Version);
                Assert.Contains("aptmcp_status", client.ServerInstructions);

                var tools = await client.ListToolsAsync();
                Assert.Equal(47, tools.Count);

                var statusTool = Assert.Single(tools, t => t.Name == "aptmcp_status");
                Assert.True(statusTool.ProtocolTool.Annotations?.ReadOnlyHint);
                Assert.False(statusTool.ProtocolTool.Annotations?.DestructiveHint);

                var statusRes = await client.CallToolAsync("aptmcp_status");
                Assert.NotEqual(true, statusRes.IsError);
                Assert.Contains("直连服务运行中", Assert.IsType<TextContentBlock>(Assert.Single(statusRes.Content)).Text);

                // 测试中文参数往返与即时控制开关生效
                var ctrlRes = await client.CallToolAsync("aptmcp_control", new Dictionary<string, object>
                {
                    ["enableActions"] = true,
                    ["reason"] = "官方 SDK Streamable HTTP 互操作验证"
                });
                Assert.NotEqual(true, ctrlRes.IsError);
                Assert.True(runtime.EnableActions);
                Assert.Contains("官方 SDK Streamable HTTP 互操作验证",
                    Assert.IsType<TextContentBlock>(Assert.Single(ctrlRes.Content)).Text);

                // 调用对局操作
                var diceRes = await client.CallToolAsync("aptmcp_throw_dice", new Dictionary<string, object>
                {
                    ["noOper"] = true
                });
                Assert.NotEqual(true, diceRes.IsError);
                Assert.Contains("ok:throw_dice",
                    Assert.IsType<TextContentBlock>(Assert.Single(diceRes.Content)).Text);

                // 测试事件驱动长轮询 aptmcp_pending(waitMs) 通过官方 Streamable HTTP 客户端唤醒
                var pendingTask = client.CallToolAsync("aptmcp_pending", new Dictionary<string, object>
                {
                    ["waitMs"] = 5000
                }).AsTask();
                await Task.Delay(80);
                runtime.PendingKind = AgentPendingKind.ThrowDice;
                runtime.PendingSn = 4242;
                runtime.PendingActionable = true;
                var pendingRes = await pendingTask;
                Assert.NotEqual(true, pendingRes.IsError);
                var pendingText = Assert.IsType<TextContentBlock>(Assert.Single(pendingRes.Content)).Text;
                Assert.Contains("throwDice", pendingText);
                Assert.Contains("4242", pendingText);

                // 未知工具按规范抛出 McpProtocolException
                var ex = await Assert.ThrowsAsync<McpProtocolException>(
                    () => client.CallToolAsync("aptmcp_unknown_xyz").AsTask());
                Assert.Contains("aptmcp_unknown_xyz", ex.Message);
            }
            finally
            {
                cts.Cancel();
                try { await pump; } catch { }
                server.Stop();
            }
        }
    }
}
