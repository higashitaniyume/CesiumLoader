using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using AstralParty.Toys.MCP.Shared;
using Xunit;

namespace AstralParty.Toys.MCP.Tests
{
    /// <summary>
    /// MCP server 与"游戏内桥接文件通道"的对接。用假的桥接目录(写 state.json/bridge.json、
    /// 扮演游戏侧消费 commands 并回 results), 因此不需要开游戏就能验整条链路。
    /// </summary>
    public class BridgeIntegrationTests : IDisposable
    {
        private readonly string _root;
        private readonly AgentBridgeClient _client;
        private readonly McpToolTestHarness _host;

        public BridgeIntegrationTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "astral-mcp-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            AgentBridgeLayout.EnsureDirectories(_root);
            _client = new AgentBridgeClient(_root);
            _host = new McpToolTestHarness(_client, 3000);
        }

        public void Dispose()
        {
            _host.Dispose();
            try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch { }
        }

        // ============================== 夹具 ==============================

        private void WriteHeartbeat(bool alive = true, long ageMs = 120)
        {
            long now = AgentBridgeLayout.NowMs();
            var fields = new Dictionary<string, object>
            {
                { AgentBridgeLayout.BridgeField.Schema, 1 },
                { AgentBridgeLayout.BridgeField.ModVersion, "1.0.0" },
                { AgentBridgeLayout.BridgeField.SdkVersion, "2.3.0" },
                { AgentBridgeLayout.BridgeField.ProcessId, 4242 },
                { AgentBridgeLayout.BridgeField.StartedAtMs, now - 60000 },
                { AgentBridgeLayout.BridgeField.LastTickMs, alive ? now - ageMs : now - 60000 },
                { AgentBridgeLayout.BridgeField.TickCount, 999 },
                { AgentBridgeLayout.BridgeField.StateSeq, 42 },
                { AgentBridgeLayout.BridgeField.AgentDir, _root },
                { AgentBridgeLayout.BridgeField.Scene, "RoomScene" },
                { AgentBridgeLayout.BridgeField.InRoom, true },
                { AgentBridgeLayout.BridgeField.InBattle, false },
                { AgentBridgeLayout.BridgeField.CommandsExecuted, 3 },
                { AgentBridgeLayout.BridgeField.CommandsRejected, 1 }
            };
            AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.BridgePath(_root), JsonSerializer.Serialize(fields));
        }

        private void WriteState(string pendingKind, long sn, bool actionable = true, long remainingMs = 4500)
        {
            long now = AgentBridgeLayout.NowMs();
            string json =
                "{\"Schema\":1,\"StateSeq\":7,\"Scene\":\"RoomScene\",\"InRoom\":true,\"InBattle\":false," +
                "\"IsMyTurn\":false,\"CurrentSn\":0,\"NotMove\":false," +
                "\"Self\":{\"PlayerId\":1001,\"Nick\":\"测试\",\"Gold\":12,\"HandCount\":2}," +
                "\"Pending\":{\"Kind\":\"" + pendingKind + "\",\"Actionable\":" + (actionable ? "true" : "false") +
                ",\"Sn\":" + sn + ",\"Source\":\"event\",\"SinceMs\":" + (now - 800) +
                ",\"DeadlineMs\":" + (now + remainingMs) + ",\"RemainingMs\":" + remainingMs + "," +
                "\"Candidates\":[{\"Id\":50001,\"Name\":\"幸运硬币\",\"Kind\":\"relic\"}," +
                "{\"Id\":50042,\"Name\":\"暴击手套\",\"Kind\":\"relic\",\"Price\":3}," +
                "{\"Id\":50093,\"Name\":\"时空沙漏\",\"Kind\":\"relic\",\"SoldOut\":true}]," +
                "\"Options\":[\"aptmcp_select_relic {\\\"index\\\":0..N-1}\"],\"Notes\":[\"备注一条\"]}}";
            AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.StatePath(_root), json);
        }

        private static JsonElement Args(string json)
        {
            return JsonDocument.Parse(json).RootElement.Clone();
        }

        private string TextOf(TestToolCallResult r) { return r.Text; }

        // ============================== 只读工具 ==============================

        [Fact]
        public void 没有心跳时_status报未连接并给出排查步骤()
        {
            var r = _host.CallTool("aptmcp_status", Args("{}"));

            Assert.True(r.IsError);
            Assert.Contains("桥接未连接", r.Text);
            Assert.Contains(_root, r.Text);
        }

        [Fact]
        public void 心跳过期时_status判定桥接已停()
        {
            WriteHeartbeat(alive: false);
            var r = _host.CallTool("aptmcp_status", Args("{}"));

            Assert.True(r.IsError);
            Assert.Contains("没有心跳", r.Text);
        }

        [Fact]
        public void 活着时_status汇总开关与待响应()
        {
            WriteHeartbeat();
            WriteState("selectRelic", 5211);
            _client.WriteControl(false, true, true, "测试", "test");

            var r = _host.CallTool("aptmcp_status", Args("{}"));

            Assert.False(r.IsError);
            Assert.Contains("桥接活着", r.Text);
            Assert.Contains("RoomScene", r.Text);
            Assert.Contains("发送操作=只读", r.Text);
            Assert.Contains("急停=开", r.Text);
            Assert.Contains("演练=开", r.Text);
            Assert.Contains("selectRelic", r.Text);
        }

        [Fact]
        public void state_原样回状态JSON()
        {
            WriteHeartbeat();
            WriteState("selectRelic", 5211);

            var r = _host.CallTool("aptmcp_state", Args("{}"));

            Assert.False(r.IsError);
            Assert.Contains("\"StateSeq\":7", r.Text);
            Assert.Contains("幸运硬币", r.Text);
        }

        [Fact]
        public void pending_没有窗口时说明在等别人()
        {
            WriteHeartbeat();
            WriteState("none", 0, actionable: false);

            var r = _host.CallTool("aptmcp_pending", Args("{}"));

            Assert.False(r.IsError);
            Assert.Contains("没有需要你响应", r.Text);
        }

        /// <summary>
        /// 契约: 真机 state.json 里没有窗口时 <c>Kind</c> = <c>"none"</c>(小写 camelCase 常量,
        /// 见 <c>AgentPendingKind</c> —— 桥接模型里没有枚举)。
        /// 这里额外覆盖大小写变体: 早先按 Ordinal 比较, 一旦哪一侧改了大小写,
        /// "没有窗口"就会被当成一个名叫 None 的真窗口报给 agent(sn=0 且没有候选), agent 会空转。
        /// </summary>
        [Theory]
        [InlineData("none")]
        [InlineData("None")]
        [InlineData("NONE")]
        [InlineData(" none ")]
        [InlineData("")]
        public void pending_没有窗口的判定忽略大小写(string kind)
        {
            WriteHeartbeat();
            WriteState(kind, 0, actionable: false);

            var r = _host.CallTool("aptmcp_pending", Args("{}"));

            Assert.False(r.IsError);
            Assert.Contains("没有需要你响应", r.Text);
            Assert.DoesNotContain("待响应:", r.Text);
        }

        [Fact]
        public void pending_列出候选价格与可用操作()
        {
            WriteHeartbeat();
            WriteState("selectRelic", 5211);

            var r = _host.CallTool("aptmcp_pending", Args("{}"));

            Assert.False(r.IsError);
            Assert.Contains("待响应: selectRelic", r.Text);
            Assert.Contains("sn=5211", r.Text);
            Assert.Contains("[0] 50001  幸运硬币", r.Text);
            Assert.Contains("价格 3", r.Text);
            Assert.Contains("已售罄", r.Text);
            Assert.Contains("剩余时间: 4500ms", r.Text);
            Assert.Contains("aptmcp_select_relic", r.Text);
        }

        [Fact]
        public void pending_读不到状态时提示先看status()
        {
            var r = _host.CallTool("aptmcp_pending", Args("{}"));

            Assert.True(r.IsError);
            Assert.Contains("aptmcp_status", r.Text);
        }

        [Fact]
        public void events与actions_没内容时不报错()
        {
            WriteHeartbeat();
            var e = _host.CallTool("aptmcp_events", Args("{}"));
            var a = _host.CallTool("aptmcp_actions", Args("{}"));

            Assert.False(e.IsError);
            Assert.False(a.IsError);
            Assert.Contains("还没有内容", e.Text);
            Assert.Contains("还没有内容", a.Text);
        }

        [Fact]
        public void events_只回尾部limit条()
        {
            var lines = new List<string>();
            for (int i = 1; i <= 60; i++) lines.Add("{\"AtMs\":" + i + ",\"Kind\":\"CardUsed\",\"N\":" + i + "}");
            File.WriteAllText(AgentBridgeLayout.EventsPath(_root), string.Join("\n", lines) + "\n");

            var r = _host.CallTool("aptmcp_events", Args("{\"limit\":5}"));

            Assert.False(r.IsError);
            Assert.Contains("最后 5 条", r.Text);
            Assert.Contains("\"N\":60", r.Text);
            Assert.DoesNotContain("\"N\":55", r.Text);
        }

        // ============================== 动作工具的参数校验 ==============================

        [Fact]
        public void move_缺landId时直接报错_不下发命令()
        {
            WriteHeartbeat();
            var r = _host.CallTool("aptmcp_move", Args("{}"));

            Assert.True(r.IsError);
            Assert.Contains("landId", r.Text);
            Assert.Empty(Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root)));
        }

        [Fact]
        public void use_quick_card_缺targetId时报错()
        {
            WriteHeartbeat();
            var r = _host.CallTool("aptmcp_use_quick_card", Args("{\"cardId\":90001}"));
            Assert.True(r.IsError);
            Assert.Contains("targetId", r.Text);
        }

        [Fact]
        public void use_card_既没cardId也没cardGuid时报错()
        {
            WriteHeartbeat();
            var r = _host.CallTool("aptmcp_use_card", Args("{}"));
            Assert.True(r.IsError);
            Assert.Contains("cardId", r.Text);
        }

        [Fact]
        public void atm_transfer_缺targetId时报错()
        {
            WriteHeartbeat();
            var r = _host.CallTool("aptmcp_atm_transfer", Args("{}"));
            Assert.True(r.IsError);
            Assert.Contains("targetId", r.Text);
        }

        [Fact]
        public void speed_缺speed时报错()
        {
            WriteHeartbeat();
            var r = _host.CallTool("aptmcp_speed", Args("{}"));
            Assert.True(r.IsError);
            Assert.Contains("speed", r.Text);
        }

        [Fact]
        public void 桥接没有心跳时_动作工具拒绝下发并提示()
        {
            var r = _host.CallTool("aptmcp_throw_dice", Args("{}"));

            Assert.True(r.IsError);
            Assert.Contains("桥接没有心跳", r.Text);
            Assert.Empty(Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root)));
        }

        [Fact]
        public void 未知工具名_回错误()
        {
            var r = _host.CallTool("aptmcp_nope", Args("{}"));
            Assert.True(r.IsError);
            Assert.Contains("aptmcp_nope", r.Text);
        }

        [Fact]
        public void 所有动作工具都会把参数写进命令文件()
        {
            WriteHeartbeat();
            StartFakeGame();

            var cases = new[]
            {
                Tuple.Create("aptmcp_throw_dice", "{\"noOper\":true}"),
                Tuple.Create("aptmcp_move", "{\"landId\":31}"),
                Tuple.Create("aptmcp_use_card", "{\"cardId\":90001}"),
                Tuple.Create("aptmcp_use_effect_card", "{\"cardId\":90001,\"targetIds\":[1001],\"landIds\":[31]}"),
                Tuple.Create("aptmcp_use_quick_card", "{\"cardId\":90001,\"targetId\":1002}"),
                Tuple.Create("aptmcp_abandon_card", "{\"cardIds\":[90001,90002]}"),
                Tuple.Create("aptmcp_select_relic", "{\"index\":1}"),
                Tuple.Create("aptmcp_select_reward_card", "{\"index\":0}"),
                Tuple.Create("aptmcp_shop_buy", "{\"indexes\":[0,2]}"),
                Tuple.Create("aptmcp_atm_transfer", "{\"targetId\":1002}"),
                Tuple.Create("aptmcp_buy_relic", "{\"confirm\":true}"),
                Tuple.Create("aptmcp_speed", "{\"speed\":2.0}")
            };

            foreach (var c in cases)
            {
                var r = _host.CallTool(c.Item1, Args(c.Item2));
                Assert.False(r.IsError, c.Item1 + " 应该成功, 实际: " + r.Text);
                Assert.Contains("往返", r.Text);
            }
        }

        // ============================== 开关 ==============================

        [Fact]
        public void 急停写入control并保留其它开关()
        {
            _client.WriteControl(false, false, true, "初始", "test");

            var stop = _host.CallTool("aptmcp_emergency_stop", Args("{\"reason\":\"误操作\"}"));
            Assert.False(stop.IsError);
            Assert.Contains("已急停", stop.Text);

            using (var doc = _client.ReadControl())
            {
                var r = doc.RootElement;
                Assert.True(r.GetProperty("PauseActions").GetBoolean());
                // 没被这次操作碰到的开关必须保持原值
                Assert.False(r.GetProperty("EnableActions").GetBoolean());
                Assert.True(r.GetProperty("DryRun").GetBoolean());
                Assert.Equal("误操作", r.GetProperty("Note").GetString());
            }
        }

        [Fact]
        public void 解除急停只改急停()
        {
            _client.WriteControl(null, true, null, "先急停", "test");

            var resume = _host.CallTool("aptmcp_resume", Args("{}"));
            Assert.False(resume.IsError);

            using (var doc = _client.ReadControl())
            {
                Assert.False(doc.RootElement.GetProperty("PauseActions").GetBoolean());
                Assert.True(doc.RootElement.GetProperty("EnableActions").GetBoolean());
            }
        }

        [Fact]
        public void control_一次只改传进来的开关()
        {
            var r = _host.CallTool("aptmcp_control", Args("{\"dryRun\":true,\"reason\":\"先演练\"}"));
            Assert.False(r.IsError);
            Assert.Contains("演练", r.Text);

            using (var doc = _client.ReadControl())
            {
                Assert.True(doc.RootElement.GetProperty("DryRun").GetBoolean());
                Assert.False(doc.RootElement.GetProperty("PauseActions").GetBoolean());
            }
        }

        // ============================== 命令通道(真往返) ==============================

        /// <summary>扮演游戏内 mod: 轮询 commands, 立刻回一个成功回执并删掉命令文件。</summary>
        private CancellationTokenSource StartFakeGame(string detail = "已发送(假游戏)", bool ok = true)
        {
            var cts = new CancellationTokenSource();
            Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        foreach (var file in Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root), "*.json"))
                        {
                            long seq;
                            string id;
                            if (!AgentBridgeLayout.TryParseCommandFileName(Path.GetFileName(file), out seq, out id)) continue;

                            AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.ResultPath(_root, id),
                                "{\"Schema\":1,\"Id\":\"" + id + "\",\"Ok\":" + (ok ? "true" : "false") +
                                ",\"Code\":\"" + (ok ? "ok" : "rejected") + "\",\"Detail\":\"" + detail + "\",\"LatencyMs\":4}");
                            File.Delete(file);
                            break;
                        }
                    }
                    catch { }
                    Thread.Sleep(5);
                }
            }, cts.Token);
            return cts;
        }

        [Fact]
        public void 命令往返_拿到回执并且两侧文件都被清掉()
        {
            WriteHeartbeat();
            using (var game = StartFakeGame())
            {
                var r = _host.CallTool("aptmcp_throw_dice", Args("{\"noOper\":true}"));

                Assert.False(r.IsError);
                Assert.Contains("已发送(假游戏)", r.Text);
                Assert.Contains("往返 4ms", r.Text);
                Assert.Empty(Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root), "*.json"));
                Assert.Empty(Directory.GetFiles(AgentBridgeLayout.ResultsDir(_root), "*.json"));
            }
        }

        /// <summary>扮演游戏内 mod: 把收到的命令 JSON 原样记下来, 再回一个成功回执。</summary>
        private CancellationTokenSource StartCapturingGame(List<string> captured)
        {
            var cts = new CancellationTokenSource();
            Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        foreach (var file in Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root), "*.json"))
                        {
                            long seq;
                            string id;
                            if (!AgentBridgeLayout.TryParseCommandFileName(Path.GetFileName(file), out seq, out id)) continue;

                            string body;
                            try { body = File.ReadAllText(file); }
                            catch { continue; }   // 可能已被清掉, 下一轮再看

                            lock (captured) captured.Add(body);
                            AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.ResultPath(_root, id),
                                "{\"Schema\":1,\"Id\":\"" + id + "\",\"Ok\":true,\"Code\":\"ok\",\"Detail\":\"captured\",\"LatencyMs\":1}");
                            File.Delete(file);
                            break;
                        }
                    }
                    catch { }
                    Thread.Sleep(5);
                }
            }, cts.Token);
            return cts;
        }

        [Fact]
        public void 战斗询问与闪避工具_把布尔值送进命令文件()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_ask_battle", Args("{\"accept\":true}")).IsError);
                Assert.False(_host.CallTool("aptmcp_battle_choice", Args("{\"dodge\":false}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.AskBattle, captured[0]);
            Assert.Contains("accept", captured[0]);
            Assert.Contains("true", captured[0]);
            Assert.Contains(AgentBridgeLayout.Tool.BattleChoice, captured[1]);
            Assert.Contains("dodge", captured[1]);
            Assert.Contains("false", captured[1]);
        }

        [Fact]
        public void 战斗出牌_支持出牌与不出牌两种给法()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_use_card", Args("{\"cardId\":42}")).IsError);
                Assert.False(_host.CallTool("aptmcp_use_card", Args("{\"pass\":true}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.UseCard, captured[0]);
            Assert.Contains("cardId", captured[0]);
            Assert.Contains("42", captured[0]);
            Assert.Contains("pass", captured[1]);
            Assert.Contains("true", captured[1]);
        }

        [Fact]
        public void 战斗询问_缺少accept直接报错且不落命令()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                var r = _host.CallTool("aptmcp_ask_battle", Args("{}"));
                Assert.True(r.IsError);
            }
            Assert.Empty(captured);
        }

        [Fact]
        public void 加油站工具_把停留决定送进命令文件()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_stop_or_continue", Args("{\"stop\":true}")).IsError);
                Assert.False(_host.CallTool("aptmcp_stop_or_continue", Args("{}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.StopOrContinue, captured[0]);
            Assert.Contains("\"stop\":true", captured[0].Replace(" ", ""));
            // 不传 stop = 继续走(false)
            Assert.Contains("\"stop\":false", captured[1].Replace(" ", ""));
        }

        [Fact]
        public void 追击工具_支持追怪与不追两种给法()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_pursue_monster", Args("{\"monsterId\":1080857}")).IsError);
                Assert.False(_host.CallTool("aptmcp_pursue_monster", Args("{\"pass\":true}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.PursueMonster, captured[0]);
            Assert.Contains("monsterId", captured[0]);
            Assert.Contains("1080857", captured[0]);
            Assert.Contains("pass", captured[1]);
            Assert.Contains("true", captured[1]);
        }

        [Fact]
        public void 追击工具_既没给monsterId也没pass时报错且不落命令()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                var r = _host.CallTool("aptmcp_pursue_monster", Args("{}"));
                Assert.True(r.IsError);
                Assert.Contains("monsterId", r.Text);
            }
            Assert.Empty(captured);
        }

        [Fact]
        public void 商人买卡工具_把买不买送进命令文件()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_vendor_buy_card", Args("{\"buy\":true}")).IsError);
                Assert.False(_host.CallTool("aptmcp_vendor_buy_card", Args("{\"buy\":false}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.VendorBuyCard, captured[0]);
            Assert.Contains("\"buy\":true", captured[0].Replace(" ", ""));
            Assert.Contains("\"buy\":false", captured[1].Replace(" ", ""));
        }

        [Fact]
        public void 选点工具_默认1点并可显式给点数()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                Assert.False(_host.CallTool("aptmcp_select_point", Args("{}")).IsError);
                Assert.False(_host.CallTool("aptmcp_select_point", Args("{\"point\":4}")).IsError);
            }

            Assert.Equal(2, captured.Count);
            Assert.Contains(AgentBridgeLayout.Tool.SelectPoint, captured[0]);
            Assert.Contains("\"point\":1", captured[0].Replace(" ", ""));
            Assert.Contains("\"point\":4", captured[1].Replace(" ", ""));
        }

        [Fact]
        public void 事件选择工具_把index送进命令文件()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                var r = _host.CallTool("aptmcp_select_event", Args("{\"index\":1}"));
                Assert.False(r.IsError);
            }

            Assert.Single(captured);
            Assert.Contains(AgentBridgeLayout.Tool.SelectEvent, captured[0]);
            Assert.Contains("index", captured[0]);
        }

        [Fact]
        public void 重摇筹码_命令里带reroll标记()
        {
            WriteHeartbeat();
            var captured = new List<string>();
            using (var game = StartCapturingGame(captured))
            {
                var r = _host.CallTool("aptmcp_select_relic", Args("{\"reroll\":true}"));
                Assert.False(r.IsError);
            }

            Assert.Single(captured);
            Assert.Contains(AgentBridgeLayout.Tool.SelectRelic, captured[0]);
            Assert.Contains("reroll", captured[0]);
            Assert.Contains("true", captured[0]);
        }

        [Fact]
        public void 命令被游戏侧拒绝_回isError并带错误码()
        {
            WriteHeartbeat();
            using (var game = StartFakeGame(ok: false))
            {
                var r = _host.CallTool("aptmcp_throw_dice", Args("{}"));

                Assert.True(r.IsError);
                Assert.Contains("rejected", r.Text);
            }
        }

        [Fact]
        public void 命令超时_标记超时并清理命令文件()
        {
            WriteHeartbeat();
            var client = new AgentBridgeClient(_root);
            var res = client.SendCommand(AgentBridgeLayout.Tool.Ping, null, 300);

            Assert.False(res.Ok);
            Assert.True(res.TimedOut);
            Assert.Equal("timeout", res.Code);
            Assert.Empty(Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root), "*.json"));
        }

        [Fact]
        public void 命令文件与结果文件的命名规则一致()
        {
            var client = new AgentBridgeClient(_root);
            Task.Run(() =>
            {
                // 只检查文件名形态: {seq:D8}-{id}.json 且在 commands 目录下
                for (int i = 0; i < 100; i++)
                {
                    var files = Directory.GetFiles(AgentBridgeLayout.CommandsDir(_root), "*.json");
                    if (files.Length == 0) { Thread.Sleep(10); continue; }

                    long seq;
                    string id;
                    Assert.True(AgentBridgeLayout.TryParseCommandFileName(Path.GetFileName(files[0]), out seq, out id));
                    Assert.True(seq > 0);
                    Assert.True(id.Length > 0);
                    AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.ResultPath(_root, id),
                        "{\"Id\":\"" + id + "\",\"Ok\":true,\"Detail\":\"ok\"}");
                    File.Delete(files[0]);
                    return;
                }
            });

            var res = client.SendCommand(AgentBridgeLayout.Tool.Move, new Dictionary<string, object> { { "landId", 31 } }, 3000);
            Assert.True(res.Ok);
        }

        [Fact]
        public void 多条命令按seq顺序排队()
        {
            var a = AgentBridgeLayout.CommandFileName(3, "a");
            var b = AgentBridgeLayout.CommandFileName(1, "b");
            var c = AgentBridgeLayout.CommandFileName(2, "c");

            var sorted = new List<string> { a, b, c };
            sorted.Sort(StringComparer.Ordinal);

            Assert.Equal(new[] { b, c, a }, sorted);
        }

        // ============================== 工具清单 ==============================

        [Fact]
        public void 工具清单_包含全部接管所需的能力()
        {
            var names = new List<string>();
            foreach (var t in _host.ListTools()) names.Add(t.Name);

            Assert.Contains("aptmcp_status", names);
            Assert.Contains("aptmcp_state", names);
            Assert.Contains("aptmcp_pending", names);
            Assert.Contains("aptmcp_events", names);
            Assert.Contains("aptmcp_actions", names);
            Assert.Contains("aptmcp_throw_dice", names);
            Assert.Contains("aptmcp_move", names);
            Assert.Contains("aptmcp_use_card", names);
            Assert.Contains("aptmcp_ask_battle", names);
            Assert.Contains("aptmcp_battle_choice", names);
            Assert.Contains("aptmcp_use_effect_card", names);
            Assert.Contains("aptmcp_use_quick_card", names);
            Assert.Contains("aptmcp_abandon_card", names);
            Assert.Contains("aptmcp_select_relic", names);
            Assert.Contains("aptmcp_select_reward_card", names);
            Assert.Contains("aptmcp_select_event", names);
            Assert.Contains("aptmcp_shop_buy", names);
            Assert.Contains("aptmcp_atm_transfer", names);
            Assert.Contains("aptmcp_buy_relic", names);
            Assert.Contains("aptmcp_stop_or_continue", names);
            Assert.Contains("aptmcp_pursue_monster", names);
            Assert.Contains("aptmcp_vendor_buy_card", names);
            Assert.Contains("aptmcp_select_point", names);
            Assert.Contains("aptmcp_revive_teammate", names);
            Assert.Contains("aptmcp_select_mechanism", names);
            Assert.Contains("aptmcp_hospital_check", names);
            Assert.Contains("aptmcp_battery_pick", names);
            Assert.Contains("aptmcp_divination_pick", names);
            Assert.Contains("aptmcp_gamble_guess", names);
            Assert.Contains("aptmcp_gamble_dice", names);
            Assert.Contains("aptmcp_lottery_pick", names);
            Assert.Contains("aptmcp_pursue_player", names);
            Assert.Contains("aptmcp_assist_vote_select", names);
            Assert.Contains("aptmcp_assist_vote_sure", names);
            Assert.Contains("aptmcp_speed", names);
            Assert.Contains("aptmcp_control", names);
            Assert.Contains("aptmcp_emergency_stop", names);
            Assert.Contains("aptmcp_resume", names);
        }

        /// <summary>
        /// 漂移守卫: <see cref="AgentBridgeLayout.Tool"/> 是"游戏侧工具名"的唯一出处, 宿主必须为每个
        /// 常量暴露 <c>aptmcp_&lt;工具名&gt;</c>。加了新窗口却忘了在 AptMcpToolHost 里暴露(或反过来把
        /// 名字拼错)时, 这条会失败 —— 比上面逐个手写名字的清单更能防漏。
        /// </summary>
        [Fact]
        public void 工具清单_与桥接契约的Tool常量双向一致()
        {
            // 宿主自有工具: 它们不经过"命令文件"这条通道, 所以不在 AgentBridgeLayout.Tool 里。
            var hostOnly = new HashSet<string>(StringComparer.Ordinal)
            {
                "aptmcp_status", "aptmcp_state", "aptmcp_pending", "aptmcp_events",
                "aptmcp_actions", "aptmcp_control", "aptmcp_emergency_stop", "aptmcp_resume",
                "aptmcp_dev_logs", "aptmcp_dev_shell"
            };

            // Tool.Prefix 是前缀不是工具名; Tool.Ping 是桥接自检用的原生命令, 故意不暴露成 MCP 工具。
            var toolNames = new List<string>();
            foreach (var f in typeof(AgentBridgeLayout.Tool).GetFields(
                         System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
            {
                if (!f.IsLiteral || f.IsInitOnly || f.FieldType != typeof(string)) continue;
                var v = (string)f.GetRawConstantValue();
                if (v == AgentBridgeLayout.Tool.Prefix || v == AgentBridgeLayout.Tool.Ping) continue;
                Assert.False(toolNames.Contains(v), "AgentBridgeLayout.Tool 里有重名常量: " + v);
                toolNames.Add(v);
            }
            Assert.NotEmpty(toolNames);

            var exposed = new List<string>();
            foreach (var t in _host.ListTools()) exposed.Add(t.Name);

            // 1) 契约声明的每个游戏侧工具都要有对应的 MCP 工具
            foreach (var v in toolNames)
            {
                var name = AgentBridgeLayout.ExternalToolName(v);
                Assert.True(exposed.Contains(name), "桥接契约声明了 " + name + ", 但宿主没有暴露它");
            }

            // 2) 反向: 宿主暴露的每个 aptmcp_* 都要有出处(宿主自有, 或契约常量)
            foreach (var name in exposed)
            {
                if (!name.StartsWith(AgentBridgeLayout.Tool.Prefix, StringComparison.Ordinal)) continue;
                if (hostOnly.Contains(name)) continue;
                Assert.True(toolNames.Contains(name.Substring(AgentBridgeLayout.Tool.Prefix.Length)),
                    "宿主暴露了 " + name + ", 但它既不是宿主自有工具, 也不是 AgentBridgeLayout.Tool 里的常量(拼错了?)");
            }
        }

        [Fact]
        public void 工具清单_只读与破坏性分类正确()
        {
            foreach (var t in _host.ListTools())
            {
                bool readOnlyTool = t.Name == "aptmcp_status" || t.Name == "aptmcp_state" ||
                                    t.Name == "aptmcp_pending" || t.Name == "aptmcp_events" ||
                                    t.Name == "aptmcp_actions" ||
                                    t.Name.StartsWith("aptmcp_dev_", StringComparison.Ordinal);
                Assert.Equal(readOnlyTool, t.ReadOnly);
                Assert.False(t.ReadOnly && t.Destructive, t.Name + " 不能既只读又有破坏性");
                Assert.False(string.IsNullOrEmpty(t.Description), t.Name + " 必须有说明");
                Assert.Equal(JsonValueKind.Object, t.InputSchema.ValueKind);
            }
        }

        [Fact]
        public void 说明里告诉agent先看status再动手()
        {
            Assert.Contains("aptmcp_status", _host.Instructions);
            Assert.Contains("aptmcp_emergency_stop", _host.Instructions);
        }

        [Fact]
        public void 新工具的入参说明_带上重摇与事件选择()
        {
            string relicSchema = null, eventSchema = null;
            foreach (var t in _host.ListTools())
            {
                if (t.Name == "aptmcp_select_relic") relicSchema = t.InputSchema.GetRawText();
                if (t.Name == "aptmcp_select_event") eventSchema = t.InputSchema.GetRawText();
            }

            Assert.NotNull(relicSchema);
            Assert.Contains("reroll", relicSchema);   // 重摇是筹码窗口的一个动作
            Assert.NotNull(eventSchema);
            Assert.Contains("eventId", eventSchema);   // 可按事件 id 选
            Assert.Contains("index", eventSchema);
        }

        [Fact]
        public void 工具清单数量与新增330200窗口工具完整()
        {
            var names = new List<string>();
            foreach (var t in _host.ListTools()) names.Add(t.Name);

            Assert.Equal(48, names.Count);
            Assert.Contains("aptmcp_buy_plant", names);
            Assert.Contains("aptmcp_select_plant_card", names);
            Assert.Contains("aptmcp_select_card", names);
            Assert.Contains("aptmcp_relic_contend_select", names);
            Assert.Contains("aptmcp_relic_contend_confirm", names);
        }
    }
}
