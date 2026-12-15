using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Mod.Mcp;
using AstralParty.Toys.MCP.Shared;
using Xunit;

namespace AstralParty.Toys.MCP.Mod.Tests
{
    public sealed class McpHttpServerTests
    {
        private sealed class FakeRuntime : IMcpToolRuntime
        {
            public bool EnableActions;
            public bool PauseActions;
            public bool DryRun;
            public string PendingKind = AgentPendingKind.None;
            public long PendingSn;
            public bool PendingActionable;
            public readonly List<BridgeCommand> Executed = new List<BridgeCommand>();
            public readonly BridgeJournal Journal = new BridgeJournal(16, trackFileQueue: false);

            public Dictionary<string, object> BuildHealthInfo(long nowMs) => new Dictionary<string, object>
            {
                ["ok"] = true,
                ["transport"] = "streamable-http",
                ["enableActions"] = EnableActions,
                ["pauseActions"] = PauseActions,
                ["pendingKind"] = PendingKind,
                ["tools"] = McpToolCatalog.Count
            };

            public McpToolOutput BuildStatusText(long nowMs) =>
                McpToolOutput.Ok($"✅ 运行中 enableActions={EnableActions} pause={PauseActions} pending={PendingKind}");

            public McpToolOutput CaptureStateJson(long nowMs) =>
                McpToolOutput.Ok("{\"Scene\":\"Battle\",\"InRoom\":true,\"Pending\":{\"Kind\":\"" + PendingKind + "\"}}");

            public PendingSnapshotSignature CapturePendingSignature(long nowMs) =>
                new PendingSnapshotSignature(PendingKind, PendingSn, PendingActionable);

            public McpToolOutput BuildPendingText(long nowMs)
            {
                var p = new AgentPending
                {
                    Kind = PendingKind,
                    Sn = PendingSn,
                    Actionable = PendingActionable,
                    Source = "test",
                    SinceMs = nowMs - 100
                };
                return McpToolOutput.Ok(McpProtocolHandler.FormatPendingDetail(p, nowMs));
            }

            public McpToolOutput FormatEvents(int limit)
            {
                var lines = Journal.RecentEventLines(limit);
                return McpToolOutput.Ok(lines.Count == 0 ? "empty" : string.Join("\n", lines));
            }

            public McpToolOutput FormatActions(int limit)
            {
                var lines = Journal.RecentActionLines(limit);
                return McpToolOutput.Ok(lines.Count == 0 ? "empty" : string.Join("\n", lines));
            }

            public McpToolOutput UpdateControl(bool? enableActions, bool? pauseActions, bool? dryRun, string reason, long nowMs)
            {
                if (enableActions.HasValue) EnableActions = enableActions.Value;
                if (pauseActions.HasValue) PauseActions = pauseActions.Value;
                if (dryRun.HasValue) DryRun = dryRun.Value;
                return McpToolOutput.Ok($"✅ 已更新 enable={EnableActions} pause={PauseActions} dry={DryRun} reason={reason}");
            }

            public McpToolOutput ReadLoaderLogs(string gameDir, string modFilter, bool errorsOnly, int limit) =>
                McpToolOutput.Ok($"logs filter={modFilter} errorsOnly={errorsOnly} limit={limit}");

            public BridgeResult ExecuteCommand(BridgeCommand command)
            {
                Executed.Add(command);
                if (!AgentBridgeLayout.IsReadOnlyTool(command.Tool) && !EnableActions)
                    return BridgeResult.Failure(command.Id, command.Tool, AgentBridgeLayout.Code.Rejected, "只读模式拒绝执行");
                if (!AgentBridgeLayout.IsReadOnlyTool(command.Tool) && PauseActions)
                    return BridgeResult.Failure(command.Id, command.Tool, AgentBridgeLayout.Code.Paused, "急停生效中");
                return BridgeResult.Success(command.Id, command.Tool, "执行成功:" + command.Tool, 2);
            }
        }

        private sealed class RunningServer : IDisposable
        {
            public readonly FakeRuntime Runtime = new FakeRuntime();
            public readonly LocalHttpServer Server;
            private readonly CancellationTokenSource _cts = new CancellationTokenSource();
            private readonly Task _pump;

            public RunningServer(int preferredPort = 0, string authToken = null)
            {
                var handler = new McpProtocolHandler(Runtime, "2.0.0-test");
                Server = new LocalHttpServer(handler.Handle, authToken);
                Assert.True(Server.Start(preferredPort, out string err), err);
                _pump = Task.Run(async () =>
                {
                    while (!_cts.IsCancellationRequested)
                    {
                        Server.Tick(AgentBridgeLayout.NowMs());
                        await Task.Delay(5);
                    }
                });
            }

            public void Dispose()
            {
                _cts.Cancel();
                try { _pump.Wait(1000); } catch { }
                Server.Stop();
                _cts.Dispose();
            }
        }

        [Fact]
        public async Task StreamableHttp_FullHandshakeListAndToolCall()
        {
            using var host = new RunningServer();
            using var http = new HttpClient();

            // 1. GET /health
            var healthResp = await http.GetAsync(host.Server.HealthUrl);
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
            using (var healthDoc = JsonDocument.Parse(await healthResp.Content.ReadAsStringAsync()))
            {
                Assert.True(healthDoc.RootElement.GetProperty("ok").GetBoolean());
                Assert.Equal("streamable-http", healthDoc.RootElement.GetProperty("transport").GetString());
                Assert.Equal(50, healthDoc.RootElement.GetProperty("tools").GetInt32());
            }

            // 2. POST /mcp initialize
            var initReq = new StringContent(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\",\"capabilities\":{},\"clientInfo\":{\"name\":\"test\",\"version\":\"1.0\"}}}",
                Encoding.UTF8, "application/json");
            var initResp = await http.PostAsync(host.Server.McpUrl, initReq);
            Assert.Equal(HttpStatusCode.OK, initResp.StatusCode);
            Assert.True(initResp.Headers.TryGetValues("Mcp-Session-Id", out var sids));
            string sessionId = Assert.Single(sids);
            Assert.False(string.IsNullOrEmpty(sessionId));

            string initJson = await initResp.Content.ReadAsStringAsync();
            Assert.Contains("\"id\":1", initJson); // 确认整数 id 未变成 1.0
            using (var doc = JsonDocument.Parse(initJson))
            {
                var r = doc.RootElement.GetProperty("result");
                Assert.Equal("2025-03-26", r.GetProperty("protocolVersion").GetString());
                Assert.Equal(McpToolCatalog.ServerName, r.GetProperty("serverInfo").GetProperty("name").GetString());
            }

            // 3. notifications/initialized -> 202 Accepted
            var notifyMsg = new HttpRequestMessage(HttpMethod.Post, host.Server.McpUrl)
            {
                Content = new StringContent("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}", Encoding.UTF8, "application/json")
            };
            notifyMsg.Headers.Add("Mcp-Session-Id", sessionId);
            var notifyResp = await http.SendAsync(notifyMsg);
            Assert.Equal(HttpStatusCode.Accepted, notifyResp.StatusCode);

            // 4. tools/list -> 50 个工具与完整 schema/annotations
            var listResp = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync()))
            {
                var tools = doc.RootElement.GetProperty("result").GetProperty("tools");
                Assert.Equal(50, tools.GetArrayLength());
            }

            // 5. 默认只读时调用对局动作应返回 isError=true + rejected
            var moveBlocked = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_move\",\"arguments\":{\"landId\":12}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await moveBlocked.Content.ReadAsStringAsync()))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.True(res.GetProperty("isError").GetBoolean());
                Assert.Contains("rejected", res.GetProperty("content")[0].GetProperty("text").GetString());
            }

            // 6. 通过 aptmcp_control 即时开启 enableActions=true，再次调用 aptmcp_move 成功
            await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_control\",\"arguments\":{\"enableActions\":true,\"reason\":\"吉星派对测试\"}}}", Encoding.UTF8, "application/json"));
            Assert.True(host.Runtime.EnableActions);

            var moveOk = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_move\",\"arguments\":{\"landId\":12}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await moveOk.Content.ReadAsStringAsync()))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.False(res.GetProperty("isError").GetBoolean());
                Assert.Contains("执行成功:move", res.GetProperty("content")[0].GetProperty("text").GetString());
            }

            // 7. 未知工具返回 JSON-RPC -32602
            var unknownResp = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_no_such_tool\"}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await unknownResp.Content.ReadAsStringAsync()))
            {
                var err = doc.RootElement.GetProperty("error");
                Assert.Equal(-32602, err.GetProperty("code").GetInt32());
                Assert.Contains("aptmcp_no_such_tool", err.GetProperty("message").GetString());
            }

            // 8. GET /mcp -> 405 Method Not Allowed, DELETE /mcp -> 204 No Content
            var getMcp = await http.GetAsync(host.Server.McpUrl);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, getMcp.StatusCode);

            var delMsg = new HttpRequestMessage(HttpMethod.Delete, host.Server.McpUrl);
            delMsg.Headers.Add("Mcp-Session-Id", sessionId);
            var delResp = await http.SendAsync(delMsg);
            Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);
        }

        [Fact]
        public async Task DeferredPendingWait_WakesImmediatelyWhenWindowAppears()
        {
            using var host = new RunningServer();
            using var http = new HttpClient();

            var sw = Stopwatch.StartNew();
            var reqTask = http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_pending\",\"arguments\":{\"waitMs\":5000}}}", Encoding.UTF8, "application/json"));

            // 100ms 后模拟服务器推送选筹码窗口
            await Task.Delay(100);
            host.Runtime.PendingKind = AgentPendingKind.SelectRelic;
            host.Runtime.PendingSn = 9001;
            host.Runtime.PendingActionable = true;

            var resp = await reqTask;
            sw.Stop();

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.True(sw.ElapsedMilliseconds < 2500, "长轮询应在窗口出现后立即唤醒，而非等满 5000ms，实际耗时: " + sw.ElapsedMilliseconds + "ms");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            string text = doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
            Assert.Contains("selectRelic", text);
            Assert.Contains("9001", text);
        }

        [Fact]
        public async Task DeferredPendingWait_ReturnsImmediatelyWhenMessageBoxOrWindowAlreadyOpen()
        {
            using var host = new RunningServer();
            using var http = new HttpClient();

            host.Runtime.PendingKind = AgentPendingKind.MessageBox;
            host.Runtime.PendingSn = 0;
            host.Runtime.PendingActionable = true;

            var sw = Stopwatch.StartNew();
            var resp = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_pending\",\"arguments\":{\"waitMs\":5000}}}", Encoding.UTF8, "application/json"));
            sw.Stop();

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.True(sw.ElapsedMilliseconds < 1500, "已有阻塞弹窗时应立刻返回而非等满 5000ms，实际耗时: " + sw.ElapsedMilliseconds + "ms");
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            string text = doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString();
            Assert.Contains("messageBox", text);
        }

        [Fact]
        public async Task NewTools_ReleaseSkill_DismissDialog_AndPassValidation()
        {
            using var host = new RunningServer();
            using var http = new HttpClient();

            // 默认只读下 aptmcp_dismiss_dialog 应被拒绝
            var dismissBlocked = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":20,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_dismiss_dialog\",\"arguments\":{\"action\":\"ok\"}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await dismissBlocked.Content.ReadAsStringAsync()))
            {
                Assert.True(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
            }

            host.Runtime.EnableActions = true;

            // aptmcp_dismiss_dialog 默认 action 放行
            var dismissOk = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":21,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_dismiss_dialog\",\"arguments\":{}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await dismissOk.Content.ReadAsStringAsync()))
            {
                Assert.False(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
                Assert.Contains("dismiss_dialog", doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
            }

            // aptmcp_release_skill 省略 skillId 放行
            var skillOk = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":22,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_release_skill\",\"arguments\":{}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await skillOk.Content.ReadAsStringAsync()))
            {
                Assert.False(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
                Assert.Contains("release_skill", doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
            }

            // aptmcp_use_effect_card pass=true 放行
            var passEffect = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":23,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_use_effect_card\",\"arguments\":{\"pass\":true}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await passEffect.Content.ReadAsStringAsync()))
            {
                Assert.False(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
            }

            // aptmcp_use_quick_card pass=true 不要求 cardId 与 targetId
            var passQuick = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":24,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_use_quick_card\",\"arguments\":{\"pass\":true}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await passQuick.Content.ReadAsStringAsync()))
            {
                Assert.False(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());
            }
        }

        [Fact]
        public void FormatPendingDetail_DistinguishesMyTurnAndMessageBox()
        {
            var myTurnNone = new AgentPending { Kind = AgentPendingKind.None, IsMyTurn = true };
            string myTurnText = McpProtocolHandler.FormatPendingDetail(myTurnNone, 1000);
            Assert.Contains("当前仍是你的回合", myTurnText);
            Assert.DoesNotContain("可能在等别的玩家", myTurnText);

            var box = new AgentPending
            {
                Kind = AgentPendingKind.MessageBox,
                Actionable = true,
                Source = "ui",
                SinceMs = 900,
                Dialog = new AgentDialogState
                {
                    Title = "提示",
                    Content = "错误命令号——11018\n动作不存在于预计表里",
                    Mode = "ok",
                    OkText = "确定"
                }
            };
            string boxText = McpProtocolHandler.FormatPendingDetail(box, 1000);
            Assert.Contains("messageBox", boxText);
            Assert.Contains("11018", boxText);
            Assert.Contains("确定", boxText);
        }

        [Fact]
        public async Task Security_RejectsForeignHostAndOrigin_AndEnforcesBearerToken()
        {
            using var host = new RunningServer(0, authToken: "secret-token-xyz");

            // 1. 缺 Token -> 401
            using (var http = new HttpClient())
            {
                var unauth = await http.GetAsync(host.Server.HealthUrl);
                Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

                // 带正确 Token -> 200
                var authedReq = new HttpRequestMessage(HttpMethod.Get, host.Server.HealthUrl);
                authedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret-token-xyz");
                var authed = await http.SendAsync(authedReq);
                Assert.Equal(HttpStatusCode.OK, authed.StatusCode);

                // 跨站 Origin -> 403
                var evilOriginReq = new HttpRequestMessage(HttpMethod.Get, host.Server.HealthUrl);
                evilOriginReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "secret-token-xyz");
                evilOriginReq.Headers.Add("Origin", "https://evil.example.com");
                var evilOriginResp = await http.SendAsync(evilOriginReq);
                Assert.Equal(HttpStatusCode.Forbidden, evilOriginResp.StatusCode);
            }

            // 2. 非本机 Host 头（防 DNS Rebinding）-> 403
            string rawResp = await SendRawTcpAsync(host.Server.BoundPort,
                "GET /health HTTP/1.1\r\nHost: attacker.example.com\r\nAuthorization: Bearer secret-token-xyz\r\nConnection: close\r\n\r\n");
            Assert.StartsWith("HTTP/1.1 403 ", rawResp);
        }

        [Fact]
        public async Task Http11_SupportsChunkedBodyAndKeepAlive()
        {
            using var host = new RunningServer();

            string body = "{\"jsonrpc\":\"2.0\",\"id\":\"k1\",\"method\":\"ping\"}";
            string part1 = body.Substring(0, 15);
            string part2 = body.Substring(15);

            string req1 =
                "POST /mcp HTTP/1.1\r\n" +
                "Host: 127.0.0.1:" + host.Server.BoundPort + "\r\n" +
                "Content-Type: application/json\r\n" +
                "Transfer-Encoding: chunked\r\n" +
                "Connection: keep-alive\r\n\r\n" +
                part1.Length.ToString("x") + "\r\n" + part1 + "\r\n" +
                part2.Length.ToString("x") + "\r\n" + part2 + "\r\n" +
                "0\r\n\r\n";

            string req2 =
                "GET /health HTTP/1.1\r\n" +
                "Host: 127.0.0.1:" + host.Server.BoundPort + "\r\n" +
                "Connection: close\r\n\r\n";

            // 同一条 TCP 连接上连续发两条请求（第一条 chunked + keep-alive，第二条 GET /health）
            string raw = await SendRawTcpAsync(host.Server.BoundPort, req1 + req2);
            Assert.Contains("\"id\":\"k1\"", raw);
            Assert.Contains("\"transport\":\"streamable-http\"", raw);
        }

        [Fact]
        public void PortProbing_FallsBackToNextPortWhenOccupied()
        {
            using var first = new RunningServer(0);
            int takenPort = first.Server.BoundPort;

            using var second = new RunningServer(takenPort);
            Assert.True(second.Server.IsRunning);
            Assert.NotEqual(takenPort, second.Server.BoundPort);
            Assert.True(second.Server.BoundPort > takenPort || second.Server.BoundPort > 0);
        }

        [Fact]
        public void BridgeJournal_InMemoryRingBuffer_CapsHistoryWithoutDiskWrites()
        {
            var journal = new BridgeJournal(10, trackFileQueue: false);
            for (int i = 0; i < 600; i++)
            {
                journal.AddEvent("Move", i, new Dictionary<string, object> { ["Steps"] = i });
            }

            Assert.Equal(600, journal.EventsLogged);
            var latest5 = journal.RecentEventLines(5);
            Assert.Equal(5, latest5.Count);
            Assert.Contains("\"Steps\":599", latest5[4]);
            Assert.Contains("\"Steps\":595", latest5[0]);

            var all = journal.RecentEventLines(500);
            Assert.Equal(500, all.Count);
        }

        [Fact]
        public async Task LookupTool_只读模式下放行且校验必填参数()
        {
            using var host = new RunningServer();
            using var http = new HttpClient();

            // 缺少 id/ids 时直接返回参数错误
            var badResp = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_lookup\",\"arguments\":{\"kind\":\"card\"}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await badResp.Content.ReadAsStringAsync()))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.True(res.GetProperty("isError").GetBoolean());
                Assert.Contains("id", res.GetProperty("content")[0].GetProperty("text").GetString());
            }

            // 完整参数在默认只读模式下也放行
            var okResp = await http.PostAsync(host.Server.McpUrl,
                new StringContent("{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"tools/call\",\"params\":{\"name\":\"aptmcp_lookup\",\"arguments\":{\"kind\":\"monster\",\"id\":1071}}}", Encoding.UTF8, "application/json"));
            using (var doc = JsonDocument.Parse(await okResp.Content.ReadAsStringAsync()))
            {
                var res = doc.RootElement.GetProperty("result");
                Assert.False(res.GetProperty("isError").GetBoolean());
                Assert.Contains("lookup", res.GetProperty("content")[0].GetProperty("text").GetString());
            }
        }

        private static async Task<string> SendRawTcpAsync(int port, string payload)
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(IPAddress.Loopback, port);
            using var stream = tcp.GetStream();
            byte[] sendBytes = Encoding.UTF8.GetBytes(payload);
            await stream.WriteAsync(sendBytes, 0, sendBytes.Length);
            await stream.FlushAsync();

            var sb = new StringBuilder();
            byte[] buf = new byte[4096];
            using var cts = new CancellationTokenSource(3000);
            while (true)
            {
                int n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token);
                if (n <= 0) break;
                sb.Append(Encoding.UTF8.GetString(buf, 0, n));
            }
            return sb.ToString();
        }
    }
}
