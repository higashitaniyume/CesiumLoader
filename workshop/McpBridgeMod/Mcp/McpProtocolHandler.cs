using System;
using System.Collections.Generic;
using System.Text;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Configuration;

namespace AstralParty.Toys.MCP.Mod.Mcp
{
    /// <summary>待响应窗口的轻量签名（用于事件驱动长轮询判断窗口是否变化）。</summary>
    internal sealed class PendingSnapshotSignature : IEquatable<PendingSnapshotSignature>
    {
        public readonly string Kind;
        public readonly long Sn;
        public readonly bool Actionable;
        public readonly string DetailKey;

        public PendingSnapshotSignature(string kind, long sn, bool actionable, string detailKey = null)
        {
            Kind = kind ?? AgentPendingKind.None;
            Sn = sn;
            Actionable = actionable;
            DetailKey = detailKey ?? string.Empty;
        }

        public bool Equals(PendingSnapshotSignature other)
        {
            if (ReferenceEquals(other, null)) return false;
            return string.Equals(Kind, other.Kind, StringComparison.OrdinalIgnoreCase)
                && Sn == other.Sn
                && Actionable == other.Actionable
                && string.Equals(DetailKey, other.DetailKey, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as PendingSnapshotSignature);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int h = (Kind ?? string.Empty).ToLowerInvariant().GetHashCode();
                h = (h * 397) ^ Sn.GetHashCode();
                h = (h * 397) ^ (Actionable ? 1 : 0);
                h = (h * 397) ^ (DetailKey ?? string.Empty).GetHashCode();
                return h;
            }
        }
    }

    /// <summary>单次 MCP 工具调用的执行结果（对应 MCP <c>CallToolResult</c>）。</summary>
    internal sealed class McpToolOutput
    {
        public bool IsError;
        public string Text;

        public static McpToolOutput Ok(string text)
        {
            return new McpToolOutput { IsError = false, Text = text ?? string.Empty };
        }

        public static McpToolOutput Error(string text)
        {
            return new McpToolOutput { IsError = true, Text = text ?? string.Empty };
        }
    }

    /// <summary>
    /// MCP 协议处理器与游戏运行时的解耦接口。
    /// 游戏内由 <c>AgentBridgeModule</c> 实现；离线单元测试可注入轻量假实现直测完整 HTTP/MCP 协议。
    /// </summary>
    internal interface IMcpToolRuntime
    {
        Dictionary<string, object> BuildHealthInfo(long nowMs);
        McpToolOutput BuildStatusText(long nowMs);
        McpToolOutput CaptureStateJson(long nowMs);
        PendingSnapshotSignature CapturePendingSignature(long nowMs);
        McpToolOutput BuildPendingText(long nowMs);
        McpToolOutput FormatEvents(int limit);
        McpToolOutput FormatActions(int limit);
        McpToolOutput UpdateControl(bool? enableActions, bool? pauseActions, bool? dryRun, string reason, long nowMs);
        McpToolOutput ReadLoaderLogs(string gameDir, string modFilter, bool errorsOnly, int limit);
        BridgeResult ExecuteCommand(BridgeCommand command);
    }

    /// <summary>
    /// MCP Streamable HTTP（<c>2025-03-26</c> / <c>2025-06-18</c> / <c>2025-11-25</c>）JSON-RPC 2.0 处理器。
    /// 直接挂接在 <see cref="LocalHttpServer"/> 上，在游戏进程内零中转响应所有 MCP 请求。
    /// </summary>
    internal sealed class McpProtocolHandler
    {
        private const string DefaultProtocolVersion = "2025-03-26";
        private static readonly HashSet<string> SupportedProtocolVersions = new HashSet<string>(StringComparer.Ordinal)
        {
            "2024-11-05",
            "2025-03-26",
            "2025-06-18",
            "2025-11-25"
        };

        private readonly IMcpToolRuntime _runtime;
        private readonly string _serverVersion;
        private readonly HashSet<string> _sessions = new HashSet<string>(StringComparer.Ordinal);
        private long _cmdSeq;

        public McpProtocolHandler(IMcpToolRuntime runtime, string serverVersion = McpToolCatalog.ServerVersion)
        {
            if (runtime == null) throw new ArgumentNullException("runtime");
            _runtime = runtime;
            _serverVersion = string.IsNullOrEmpty(serverVersion) ? McpToolCatalog.ServerVersion : serverVersion;
        }

        public HttpHandleResult Handle(LocalHttpRequest req, long nowMs)
        {
            if (req == null)
                return HttpHandleResult.FromResponse(LocalHttpResponse.Json(400, "Bad Request", "{\"error\":\"null request\"}"));

            string path = NormalizePath(req.Path);

            if (string.Equals(req.Method, "OPTIONS", StringComparison.Ordinal))
            {
                return HttpHandleResult.FromResponse(LocalHttpResponse.Empty(204, "No Content"));
            }

            if (string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(req.Method, "GET", StringComparison.Ordinal))
                    return MethodNotAllowed("GET, OPTIONS");
                var info = _runtime.BuildHealthInfo(nowMs);
                return HttpHandleResult.FromResponse(LocalHttpResponse.Json(200, "OK", CesiumJson.Serialize(info)));
            }

            if (string.Equals(path, "/", StringComparison.Ordinal))
            {
                if (string.Equals(req.Method, "GET", StringComparison.Ordinal))
                {
                    var rootInfo = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "name", McpToolCatalog.ServerName },
                        { "version", _serverVersion },
                        { "transport", "streamable-http" },
                        { "mcp", "/mcp" },
                        { "health", "/health" },
                        { "tools", McpToolCatalog.Count }
                    };
                    return HttpHandleResult.FromResponse(LocalHttpResponse.Json(200, "OK", CesiumJson.Serialize(rootInfo)));
                }
                return MethodNotAllowed("GET, OPTIONS");
            }

            if (string.Equals(path, "/mcp", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(req.Method, "GET", StringComparison.Ordinal))
                {
                    // Streamable HTTP 规范：不提供独立 SSE 推送流时返回 405 Method Not Allowed
                    return MethodNotAllowed("POST, DELETE, OPTIONS");
                }

                if (string.Equals(req.Method, "DELETE", StringComparison.Ordinal))
                {
                    string sid = req.GetHeader("Mcp-Session-Id");
                    if (!string.IsNullOrEmpty(sid)) _sessions.Remove(sid);
                    return HttpHandleResult.FromResponse(LocalHttpResponse.Empty(204, "No Content"));
                }

                if (string.Equals(req.Method, "POST", StringComparison.Ordinal))
                {
                    return HandleMcpPost(req, nowMs);
                }

                return MethodNotAllowed("POST, DELETE, OPTIONS");
            }

            return HttpHandleResult.FromResponse(LocalHttpResponse.Json(404, "Not Found",
                "{\"error\":\"not found\",\"mcp\":\"/mcp\",\"health\":\"/health\"}"));
        }

        private HttpHandleResult HandleMcpPost(LocalHttpRequest req, long nowMs)
        {
            if (string.IsNullOrEmpty(req.Body))
                return JsonRpcHttpError(null, -32700, "Empty JSON-RPC body", 400);

            object parsed;
            if (!CesiumJson.TryDeserialize(req.Body, out parsed) || parsed == null)
                return JsonRpcHttpError(null, -32700, "Parse error: invalid JSON", 400);

            var msg = parsed as IDictionary<string, object>;
            if (msg != null)
            {
                return HandleSingleRpc(req, msg, nowMs);
            }

            var batch = parsed as IList<object>;
            if (batch != null)
            {
                if (batch.Count == 0)
                    return JsonRpcHttpError(null, -32600, "Invalid Request: empty batch", 400);

                var responses = new List<object>();
                for (int i = 0; i < batch.Count; i++)
                {
                    var item = batch[i] as IDictionary<string, object>;
                    if (item == null)
                    {
                        responses.Add(BuildRpcErrorObject(null, -32600, "Invalid Request"));
                        continue;
                    }
                    object rpcResp;
                    if (TryHandleSyncBatchItem(item, nowMs, out rpcResp) && rpcResp != null)
                        responses.Add(rpcResp);
                }

                if (responses.Count == 0)
                    return HttpHandleResult.FromResponse(LocalHttpResponse.Empty(202, "Accepted"));

                return HttpHandleResult.FromResponse(LocalHttpResponse.Json(200, "OK", CesiumJson.Serialize(responses)));
            }

            return JsonRpcHttpError(null, -32600, "Invalid Request: top-level JSON must be object or array", 400);
        }

        private HttpHandleResult HandleSingleRpc(LocalHttpRequest req, IDictionary<string, object> msg, long nowMs)
        {
            bool hasId = msg.ContainsKey("id");
            object rawId = hasId ? NormalizeJsonRpcId(msg["id"]) : null;
            string method = GetString(msg, "method");

            if (string.IsNullOrEmpty(method))
            {
                // 客户端发来的响应（无 method）或坏请求
                if (!hasId) return HttpHandleResult.FromResponse(LocalHttpResponse.Empty(202, "Accepted"));
                return JsonRpcHttpError(rawId, -32600, "Invalid Request: missing method", 400);
            }

            // 通知（无 id，如 notifications/initialized、notifications/cancelled）→ 202 Accepted
            if (!hasId)
            {
                return HttpHandleResult.FromResponse(LocalHttpResponse.Empty(202, "Accepted"));
            }

            var paramObj = GetObject(msg, "params");

            if (string.Equals(method, "initialize", StringComparison.Ordinal))
            {
                string requestedVersion = paramObj != null ? GetString(paramObj, "protocolVersion") : null;
                string negotiated = NegotiateProtocolVersion(requestedVersion);
                string sessionId = Guid.NewGuid().ToString("N");
                if (_sessions.Count > 128) _sessions.Clear();
                _sessions.Add(sessionId);

                var result = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "protocolVersion", negotiated },
                    { "capabilities", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "tools", new Dictionary<string, object>(StringComparer.Ordinal) { { "listChanged", false } } }
                        }
                    },
                    { "serverInfo", new Dictionary<string, object>(StringComparer.Ordinal)
                        {
                            { "name", McpToolCatalog.ServerName },
                            { "version", _serverVersion }
                        }
                    },
                    { "instructions", McpToolCatalog.ServerInstructions }
                };

                var extraHeaders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Mcp-Session-Id", sessionId },
                    { "MCP-Protocol-Version", negotiated }
                };

                return HttpHandleResult.FromResponse(LocalHttpResponse.Json(
                    200, "OK", CesiumJson.Serialize(BuildRpcResultObject(rawId, result)), extraHeaders));
            }

            if (string.Equals(method, "ping", StringComparison.Ordinal))
            {
                return JsonRpcHttpOk(rawId, new Dictionary<string, object>(StringComparer.Ordinal), req);
            }

            if (string.Equals(method, "tools/list", StringComparison.Ordinal))
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "tools", McpToolCatalog.GetProtocolToolList() }
                };
                return JsonRpcHttpOk(rawId, result, req);
            }

            if (string.Equals(method, "tools/call", StringComparison.Ordinal))
            {
                return HandleToolCall(req, rawId, paramObj, nowMs);
            }

            if (string.Equals(method, "resources/list", StringComparison.Ordinal))
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "resources", new List<object>() }
                };
                return JsonRpcHttpOk(rawId, result, req);
            }

            if (string.Equals(method, "prompts/list", StringComparison.Ordinal))
            {
                var result = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "prompts", new List<object>() }
                };
                return JsonRpcHttpOk(rawId, result, req);
            }

            return JsonRpcHttpError(rawId, -32601, "Method not found: " + method, 200);
        }

        private bool TryHandleSyncBatchItem(IDictionary<string, object> msg, long nowMs, out object response)
        {
            response = null;
            if (!msg.ContainsKey("id")) return false;
            object rawId = NormalizeJsonRpcId(msg["id"]);
            string method = GetString(msg, "method");
            if (string.IsNullOrEmpty(method))
            {
                response = BuildRpcErrorObject(rawId, -32600, "Invalid Request: missing method");
                return true;
            }
            var paramObj = GetObject(msg, "params");

            if (string.Equals(method, "ping", StringComparison.Ordinal))
            {
                response = BuildRpcResultObject(rawId, new Dictionary<string, object>(StringComparer.Ordinal));
                return true;
            }
            if (string.Equals(method, "tools/list", StringComparison.Ordinal))
            {
                response = BuildRpcResultObject(rawId, new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "tools", McpToolCatalog.GetProtocolToolList() }
                });
                return true;
            }
            if (string.Equals(method, "tools/call", StringComparison.Ordinal))
            {
                string toolName = paramObj != null ? GetString(paramObj, "name") : null;
                if (string.IsNullOrEmpty(toolName) || !McpToolCatalog.Contains(toolName))
                {
                    response = BuildRpcErrorObject(rawId, -32602, "Unknown tool: " + (toolName ?? string.Empty));
                    return true;
                }
                var args = paramObj != null ? GetObject(paramObj, "arguments") : null;
                var output = ExecuteToolImmediate(toolName, args, nowMs);
                response = BuildRpcResultObject(rawId, BuildCallToolResultObject(output));
                return true;
            }

            response = BuildRpcErrorObject(rawId, -32601, "Method not found: " + method);
            return true;
        }

        private HttpHandleResult HandleToolCall(LocalHttpRequest req, object rpcId, IDictionary<string, object> paramObj, long nowMs)
        {
            string toolName = paramObj != null ? GetString(paramObj, "name") : null;
            if (string.IsNullOrEmpty(toolName) || !McpToolCatalog.Contains(toolName))
            {
                return JsonRpcHttpError(rpcId, -32602, "Unknown tool: " + (toolName ?? string.Empty), 200);
            }

            var args = paramObj != null ? GetObject(paramObj, "arguments") : null;

            // aptmcp_pending 支持 waitMs 事件驱动长轮询（无忙等、零后台线程）
            if (string.Equals(toolName, "aptmcp_pending", StringComparison.Ordinal))
            {
                int waitMs = args != null ? ClampInt(GetInt(args, "waitMs", 0), 0, 60000) : 0;
                if (waitMs > 0)
                {
                    var before = _runtime.CapturePendingSignature(nowMs);
                    // 如果调用时就已经存在可直接应答的窗口(含阻塞弹窗 messageBox / 新 5055 / 投骰)，
                    // 直接立即返回，避免空耗倒计时。
                    if (before != null && !IsNoPending(before.Kind) && before.Actionable)
                    {
                        var immediateOut = _runtime.BuildPendingText(nowMs);
                        return JsonRpcHttpOk(rpcId, BuildCallToolResultObject(immediateOut), req);
                    }

                    long deadline = nowMs + waitMs;
                    var extraHeaders = BuildSessionHeaders(req);

                    return HttpHandleResult.FromDeferred(deadline, tickNow =>
                    {
                        var cur = _runtime.CapturePendingSignature(tickNow);
                        bool changed = cur != null && !cur.Equals(before) && !IsNoPending(cur.Kind);
                        if (!changed && tickNow < deadline) return null;

                        var pendingOut = _runtime.BuildPendingText(tickNow);
                        return LocalHttpResponse.Json(
                            200, "OK",
                            CesiumJson.Serialize(BuildRpcResultObject(rpcId, BuildCallToolResultObject(pendingOut))),
                            extraHeaders);
                    });
                }
            }

            McpToolOutput output;
            try
            {
                output = ExecuteToolImmediate(toolName, args, nowMs);
            }
            catch (Exception e)
            {
                output = McpToolOutput.Error("❌ exception: " + e.GetType().Name + ": " + e.Message);
            }

            return JsonRpcHttpOk(rpcId, BuildCallToolResultObject(output), req);
        }

        private McpToolOutput ExecuteToolImmediate(string toolName, IDictionary<string, object> args, long nowMs)
        {
            switch (toolName)
            {
                case "aptmcp_status":
                    return _runtime.BuildStatusText(nowMs);

                case "aptmcp_state":
                    return _runtime.CaptureStateJson(nowMs);

                case "aptmcp_pending":
                    return _runtime.BuildPendingText(nowMs);

                case "aptmcp_events":
                    return _runtime.FormatEvents(ClampInt(GetInt(args, "limit", 40), 1, 500));

                case "aptmcp_actions":
                    return _runtime.FormatActions(ClampInt(GetInt(args, "limit", 40), 1, 500));

                case "aptmcp_control":
                    return _runtime.UpdateControl(
                        GetNullableBool(args, "enableActions"),
                        GetNullableBool(args, "pause"),
                        GetNullableBool(args, "dryRun"),
                        GetString(args, "reason") ?? "agent 请求",
                        nowMs);

                case "aptmcp_emergency_stop":
                    return _runtime.UpdateControl(null, true, null, GetString(args, "reason") ?? "agent 主动急停", nowMs);

                case "aptmcp_resume":
                    return _runtime.UpdateControl(null, false, null, "agent 解除急停", nowMs);

                case "aptmcp_dev_logs":
                    return _runtime.ReadLoaderLogs(
                        GetString(args, "gameDir"),
                        GetString(args, "mod"),
                        GetBool(args, "errorsOnly", false),
                        ClampInt(GetInt(args, "limit", 60), 1, 500));
            }

            // 其余 38 个工具（对局操作 + aptmcp_dev_mods / aptmcp_dev_diagnostics / aptmcp_dev_inspect_ui）直接走 CommandRunner
            string internalTool = toolName.StartsWith(AgentBridgeLayout.Tool.Prefix, StringComparison.Ordinal)
                ? toolName.Substring(AgentBridgeLayout.Tool.Prefix.Length)
                : toolName;

            string validationErr = ValidateRequiredArgs(internalTool, args);
            if (validationErr != null)
                return McpToolOutput.Error(validationErr);

            var normalizedArgs = NormalizeToolArgs(internalTool, args);

            long seq = ++_cmdSeq;
            var cmd = new BridgeCommand
            {
                Seq = seq,
                Id = "http-" + nowMs + "-" + seq,
                Tool = internalTool,
                IssuedAtMs = nowMs,
                Args = normalizedArgs
            };

            BridgeResult res = _runtime.ExecuteCommand(cmd);
            if (res == null)
                return McpToolOutput.Error("❌ exception: 命令执行未返回结果");

            if (AgentBridgeLayout.IsReadOnlyTool(internalTool))
            {
                return res.Ok
                    ? McpToolOutput.Ok(res.Detail ?? "{}")
                    : McpToolOutput.Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误"));
            }

            if (res.Ok)
                return McpToolOutput.Ok("✅ " + (res.Detail ?? "已发送") + "\n(往返 " + res.LatencyMs + "ms)");

            return McpToolOutput.Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误"));
        }

        private static string ValidateRequiredArgs(string tool, IDictionary<string, object> args)
        {
            switch (tool)
            {
                case AgentBridgeLayout.Tool.Move:
                    if (!HasKey(args, "landId")) return "缺少 landId(目标地块 id)";
                    return null;
                case AgentBridgeLayout.Tool.UseCard:
                    if (!GetBool(args, "pass", false) && !HasKey(args, "cardUid") && !HasKey(args, "cardId") && !HasKey(args, "cardGuid"))
                        return "需要 cardId(取 pending 候选里那个手牌 id)或 pass=true(不出牌)";
                    return null;
                case AgentBridgeLayout.Tool.AskBattle:
                    if (!HasKey(args, "accept")) return "缺少 accept(true=主动发起战斗 / false=放过不打)";
                    return null;
                case AgentBridgeLayout.Tool.UseEffectCard:
                    if (!GetBool(args, "pass", false) && !HasKey(args, "cardId") && !HasKey(args, "cardGuid") && !HasKey(args, "cardIds"))
                        return "需要 cardId / cardGuid，或 pass=true(结束出牌阶段进入投骰)";
                    return null;
                case AgentBridgeLayout.Tool.ReleaseSkill:
                    return null;
                case AgentBridgeLayout.Tool.UseQuickCard:
                    if (GetBool(args, "pass", false)) return null;
                    if (HasKey(args, "cardId") && GetInt(args, "cardId", -1) == 0) return null;
                    if (!HasKey(args, "cardId") && !HasKey(args, "cardGuid") && !HasKey(args, "cardIds"))
                        return "需要 cardId / cardGuid，或 pass=true(不跟牌)";
                    return null;
                case AgentBridgeLayout.Tool.DismissDialog:
                    return null;
                case AgentBridgeLayout.Tool.AbandonCard:
                    if (!HasKey(args, "cardIds") && !HasKey(args, "cardId")) return "需要 cardIds 或 cardId";
                    return null;
                case AgentBridgeLayout.Tool.AtmTransfer:
                    if (!HasKey(args, "targetId")) return "缺少 targetId(收款的队友 playerId)";
                    return null;
                case AgentBridgeLayout.Tool.PursueMonster:
                    if (!GetBool(args, "pass", false) && !HasKey(args, "monsterId"))
                        return "需要 monsterId(取 pending 候选的 LongId)或 pass=true(不追)";
                    return null;
                case AgentBridgeLayout.Tool.BatteryPick:
                    if (!GetBool(args, "leave", false) && !GetBool(args, "exit", false) && !HasKey(args, "targetIds") && !HasKey(args, "targetId"))
                        return "需要 targetIds(1..TargetNum 个英雄 id, 取 pending 候选的 LongId)或 leave=true(离开)";
                    return null;
                case AgentBridgeLayout.Tool.GambleGuess:
                    if (!HasKey(args, "guessCode") && string.IsNullOrEmpty(GetString(args, "guess")))
                        return "需要 guessCode(1=奇数, 2=偶数)或 guess(\"odd\"/\"even\") —— 要花星币, 不替你默认";
                    return null;
                case AgentBridgeLayout.Tool.PursuePlayer:
                    if (!GetBool(args, "stay", false) && !GetBool(args, "pass", false) && !HasKey(args, "playerId") && !HasKey(args, "targetId"))
                        return "需要 playerId(取 pending 候选的 LongId)或 stay=true(不追)";
                    return null;
                case AgentBridgeLayout.Tool.AssistVoteSelect:
                    if (string.IsNullOrEmpty(GetString(args, "side")) && !HasKey(args, "monsterId"))
                        return "需要 side(left/right/center)或 monsterId(取 pending 候选)";
                    return null;
                case AgentBridgeLayout.Tool.Speed:
                    if (!HasKey(args, "speed")) return "缺少 speed(倍率 1.0-100)";
                    return null;
                case AgentBridgeLayout.Tool.Lookup:
                    if (string.IsNullOrEmpty(GetString(args, "kind")))
                        return "缺少 kind (card / skill / relic / buff / monster / hero / event / divination)";
                    if (!HasKey(args, "id") && !HasKey(args, "ids"))
                        return "缺少 id 或 ids (要查询的配置 ID)";
                    return null;
                default:
                    return null;
            }
        }

        private static Dictionary<string, object> NormalizeToolArgs(string tool, IDictionary<string, object> args)
        {
            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            if (args != null)
            {
                foreach (var kv in args)
                {
                    if (kv.Value != null) dict[kv.Key] = kv.Value;
                }
            }

            // 兼容默认值，与原 MCP 工具类行为完全对齐
            if (string.Equals(tool, AgentBridgeLayout.Tool.BuyRelic, StringComparison.Ordinal) && !dict.ContainsKey("confirm"))
                dict["confirm"] = true;
            else if (string.Equals(tool, AgentBridgeLayout.Tool.SelectPoint, StringComparison.Ordinal) && !dict.ContainsKey("point"))
                dict["point"] = 1;
            else if (string.Equals(tool, AgentBridgeLayout.Tool.BattleChoice, StringComparison.Ordinal) && !dict.ContainsKey("dodge"))
                dict["dodge"] = false;

            return dict;
        }

        // ============================== 文本格式化（复用于 status / pending） ==============================

        public static bool IsNoPending(string kind)
        {
            return string.IsNullOrEmpty(kind) || string.Equals(kind.Trim(), AgentPendingKind.None, StringComparison.OrdinalIgnoreCase);
        }

        public static string FormatPendingSummary(AgentPending p)
        {
            if (p == null || IsNoPending(p.Kind))
                return p != null && p.IsMyTurn ? "待响应窗口: 无 (当前仍是你的回合，等待结算/下一步窗口)" : "待响应窗口: 无";
            if (string.Equals(p.Kind, AgentPendingKind.MessageBox, StringComparison.OrdinalIgnoreCase) && p.Dialog != null)
                return "待响应窗口: messageBox (阻塞弹窗: [" + (p.Dialog.Title ?? "提示") + "] " +
                       (p.Dialog.Content ?? string.Empty).Replace("\r", "").Replace("\n", " ") + ")";
            return "待响应窗口: " + p.Kind + " (sn=" + p.Sn + (p.Actionable ? ", 可直接应答" : ", 暂不可应答") + ")";
        }

        public static string FormatPendingDetail(AgentPending p, long nowMs)
        {
            var sb = new StringBuilder();
            if (p == null || IsNoPending(p.Kind))
            {
                if (p != null && p.IsMyTurn)
                {
                    sb.AppendLine("当前仍是你的回合，但暂时没有需要立即响应的窗口(上一步出牌/技能/移动可能正在结算或播放演出)。");
                }
                else
                {
                    sb.AppendLine("当前没有需要你响应的窗口(可能在等别的玩家, 或不在对局里)。");
                }
                if (p != null && p.Notes != null && p.Notes.Count > 0)
                {
                    sb.AppendLine("备注:");
                    for (int i = 0; i < p.Notes.Count; i++) sb.AppendLine("  - " + p.Notes[i]);
                }
                sb.AppendLine("建议: aptmcp_pending {\"waitMs\":15000} 等窗口出现, 或 aptmcp_status 看是否在对局。");
                return sb.ToString().TrimEnd();
            }

            long waited = p.SinceMs > 0 ? Math.Max(0, nowMs - p.SinceMs) : -1;
            sb.AppendLine("待响应: " + p.Kind + "   (sn=" + p.Sn + ", 来源 " + (p.Source ?? "?") + ", 已等待 " + FormatAge(waited) + ")");
            if (p.RemainingMs >= 0) sb.AppendLine("剩余时间: " + p.RemainingMs + "ms");
            sb.AppendLine("是否可直接应答: " + (p.Actionable ? "是" : "否"));
            if (p.Dialog != null)
            {
                sb.AppendLine("弹窗标题: " + (p.Dialog.Title ?? string.Empty));
                sb.AppendLine("弹窗内容: " + (p.Dialog.Content ?? string.Empty).Replace("\r", "").Replace("\n", " / "));
                sb.AppendLine("按钮模式: " + (p.Dialog.Mode ?? "ok") +
                              (!string.IsNullOrEmpty(p.Dialog.OkText) ? " (确定=" + p.Dialog.OkText + ")" : "") +
                              (!string.IsNullOrEmpty(p.Dialog.CancelText) ? " (取消=" + p.Dialog.CancelText + ")" : ""));
            }
            if (p.Skill != null)
            {
                string skName = !string.IsNullOrEmpty(p.Skill.Name) ? p.Skill.Name + "(" + p.Skill.SkillId + ")" : "#" + p.Skill.SkillId;
                sb.AppendLine("主动技能: " + skName + "   可用=" + (p.Skill.Usable ? "是" : "否") +
                              "   CD=" + p.Skill.Cooldown +
                              (p.Skill.NotUseSkill ? "   (NotUseSkill=true)" : ""));
                if (!string.IsNullOrEmpty(p.Skill.Description))
                    sb.AppendLine("  技能说明: " + OneLine(p.Skill.Description));
            }
            if (p.EffectCardQuota != null)
            {
                sb.AppendLine("本回合效果牌次数: 已用 " + p.EffectCardQuota.Used + "/" + p.EffectCardQuota.Max +
                              "   剩余 " + p.EffectCardQuota.Remaining + " 次 (效果牌无费用)");
            }
            if (string.Equals(p.Kind, AgentPendingKind.CardChoice, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.PlayerAction, "CARD", StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("可直接移动投骰: " + (p.CanMove ? "是" : "否 (NotMove=true)"));
            }
            if (string.Equals(p.Kind, AgentPendingKind.AskFight, StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("战斗角色: 你是先手攻击方（路过目标，决定是否主动发起进攻，并非被攻击）");
                if (p.AskPlayerId != 0)
                {
                    string roleTag = p.AskTargetIsMonster ? "怪物" : "目标";
                    string tName = !string.IsNullOrEmpty(p.AskTargetName) ? p.AskTargetName : ("#" + p.AskPlayerId);
                    sb.AppendLine("挑战" + roleTag + "(防守方): " + tName + "   (playerId=" + p.AskPlayerId + ")");
                    if (!string.IsNullOrEmpty(p.AskTargetSummary))
                        sb.AppendLine("  目标信息: " + OneLine(p.AskTargetSummary));
                }
            }
            if (string.Equals(p.Kind, AgentPendingKind.FightChoice, StringComparison.OrdinalIgnoreCase))
            {
                sb.AppendLine("战斗角色: 你是防守方（选防御 dodge=false 投防御骰并结算防御牌减伤；选闪避 dodge=true 赌无伤但失败吃全额伤害）");
                if (p.FightAttackerAtk > 0 || p.FightAttackerPoint >= 0 || p.FightDefenderDef >= 0)
                {
                    var battleLine = new StringBuilder("实时战况: ");
                    if (p.FightAttackerAtk > 0) battleLine.Append("攻方总攻击=").Append(p.FightAttackerAtk);
                    if (p.FightAttackerPoint >= 0) battleLine.Append("  攻方骰点=").Append(p.FightAttackerPoint);
                    if (p.FightDefenderDef >= 0) battleLine.Append("  我方防御=").Append(p.FightDefenderDef);
                    if (p.FightDefenderCardCount > 0) battleLine.Append("  已出战斗牌=").Append(p.FightDefenderCardCount).Append("张");
                    if (p.FightDefenderDodgeBonus > 0) battleLine.Append("  闪避加成=+").Append(p.FightDefenderDodgeBonus);
                    if (p.FightDefenderMaxHp > 0) battleLine.Append("  我方HP=").Append(p.FightDefenderHp).Append('/').Append(p.FightDefenderMaxHp);
                    sb.AppendLine(battleLine.ToString());
                }
            }
            if (p.QuickPrevPlayerId != 0 || p.QuickPrevCardId != 0)
            {
                string prevCard = !string.IsNullOrEmpty(p.QuickPrevCardName)
                    ? p.QuickPrevCardName
                    : p.QuickPrevCardId.ToString();
                sb.AppendLine("跟牌触发源: 玩家=" + p.QuickPrevPlayerId + ", 卡牌=" + prevCard);
                if (!string.IsNullOrEmpty(p.QuickPrevCardDescription))
                    sb.AppendLine("  触发牌说明: " + OneLine(p.QuickPrevCardDescription));
            }
            if (p.VendorCardId != 0)
            {
                string vCard = !string.IsNullOrEmpty(p.VendorCardName)
                    ? p.VendorCardName
                    : ("#" + p.VendorCardId);
                sb.AppendLine("商人卡牌: " + vCard + (p.VendorPrice > 0 ? "   价格: " + p.VendorPrice + " 星币" : string.Empty));
                if (!string.IsNullOrEmpty(p.VendorCardDescription))
                    sb.AppendLine("  卡牌说明: " + OneLine(p.VendorCardDescription));
            }
            else if (p.VendorPrice > 0)
            {
                sb.AppendLine("价格: " + p.VendorPrice + " 星币");
            }
            if (p.MaxPoint > 0) sb.AppendLine("可选点数: 1.." + p.MaxPoint);
            if (!string.IsNullOrEmpty(p.Land)) sb.AppendLine("当前地块: " + p.Land);

            if (p.Candidates != null && p.Candidates.Count > 0)
            {
                sb.AppendLine("候选:");
                for (int i = 0; i < p.Candidates.Count; i++)
                {
                    var c = p.Candidates[i];
                    if (c == null) continue;
                    long cid = c.LongId != 0 ? c.LongId : c.Id;
                    var line = new StringBuilder();
                    line.Append("  [").Append(i).Append("] ").Append(cid);
                    if (!string.IsNullOrEmpty(c.Name)) line.Append("  ").Append(c.Name);
                    if (c.Price > 0) line.Append("  价格 ").Append(c.Price);
                    if (c.Cost.HasValue) line.Append("  战斗费用 ").Append(c.Cost.Value);
                    if (c.Free) line.Append("  (免费)");
                    if (c.SoldOut) line.Append("  (已售罄)");
                    sb.AppendLine(line.ToString());
                    if (!string.IsNullOrEmpty(c.Description))
                        sb.AppendLine("      说明: " + OneLine(c.Description));
                }
            }

            if (p.Options != null && p.Options.Count > 0)
            {
                sb.AppendLine("可用操作:");
                for (int i = 0; i < p.Options.Count; i++) sb.AppendLine("  - " + p.Options[i]);
            }

            if (p.Notes != null && p.Notes.Count > 0)
            {
                sb.AppendLine("备注:");
                for (int i = 0; i < p.Notes.Count; i++) sb.AppendLine("  - " + p.Notes[i]);
            }

            return sb.ToString().TrimEnd();
        }

        public static string FormatAge(long ageMs)
        {
            if (ageMs < 0) return "未知";
            if (ageMs < 1000) return ageMs + "ms";
            if (ageMs < 60000) return (ageMs / 1000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s";
            return (ageMs / 60000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "min";
        }

        private static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\r\n", " / ").Replace("\r", " / ").Replace("\n", " / ");
        }

        // ============================== JSON-RPC 辅助 ==============================

        private static string NegotiateProtocolVersion(string requested)
        {
            if (!string.IsNullOrEmpty(requested) && SupportedProtocolVersions.Contains(requested))
                return requested;
            return DefaultProtocolVersion;
        }

        private static Dictionary<string, object> BuildCallToolResultObject(McpToolOutput output)
        {
            var textBlock = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "type", "text" },
                { "text", output != null ? (output.Text ?? string.Empty) : string.Empty }
            };
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "content", new List<object> { textBlock } },
                { "isError", output != null && output.IsError }
            };
        }

        private static Dictionary<string, object> BuildRpcResultObject(object id, object result)
        {
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "result", result }
            };
        }

        private static Dictionary<string, object> BuildRpcErrorObject(object id, int code, string message)
        {
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "jsonrpc", "2.0" },
                { "id", id },
                { "error", new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "code", code },
                        { "message", message ?? "error" }
                    }
                }
            };
        }

        private static HttpHandleResult JsonRpcHttpOk(object id, object result, LocalHttpRequest req)
        {
            return HttpHandleResult.FromResponse(LocalHttpResponse.Json(
                200, "OK", CesiumJson.Serialize(BuildRpcResultObject(id, result)), BuildSessionHeaders(req)));
        }

        private static HttpHandleResult JsonRpcHttpError(object id, int code, string message, int httpStatus)
        {
            string reason = httpStatus == 400 ? "Bad Request" : "OK";
            return HttpHandleResult.FromResponse(LocalHttpResponse.Json(
                httpStatus, reason, CesiumJson.Serialize(BuildRpcErrorObject(id, code, message))));
        }

        private static HttpHandleResult MethodNotAllowed(string allow)
        {
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Allow", allow }
            };
            return HttpHandleResult.FromResponse(LocalHttpResponse.Json(
                405, "Method Not Allowed", "{\"error\":\"method not allowed\"}", headers));
        }

        private static Dictionary<string, string> BuildSessionHeaders(LocalHttpRequest req)
        {
            if (req == null) return null;
            string sid = req.GetHeader("Mcp-Session-Id");
            if (string.IsNullOrEmpty(sid)) return null;
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Mcp-Session-Id", sid }
            };
        }

        /// <summary>
        /// <see cref="CesiumJson"/> 把 JSON 数字解析为 <see cref="double"/>；
        /// 若 JSON-RPC id 是整数，还原为 <see cref="long"/> 避免序列化出 <c>1.0</c>。
        /// </summary>
        internal static object NormalizeJsonRpcId(object id)
        {
            if (id == null) return null;
            if (id is double d)
            {
                if (!double.IsNaN(d) && !double.IsInfinity(d) && Math.Floor(d) == d
                    && d >= long.MinValue && d <= long.MaxValue)
                {
                    return (long)d;
                }
            }
            return id;
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "/";
            if (path.Length > 1 && path.EndsWith("/", StringComparison.Ordinal))
                return path.TrimEnd('/');
            return path;
        }

        private static bool HasKey(IDictionary<string, object> map, string key)
        {
            object v;
            return map != null && map.TryGetValue(key, out v) && v != null;
        }

        private static string GetString(IDictionary<string, object> map, string key)
        {
            return map == null ? null : CesiumJson.GetString(map, key, null);
        }

        private static int GetInt(IDictionary<string, object> map, string key, int fallback)
        {
            return map == null ? fallback : CesiumJson.GetInt(map, key, fallback);
        }

        private static bool GetBool(IDictionary<string, object> map, string key, bool fallback)
        {
            return map == null ? fallback : CesiumJson.GetBool(map, key, fallback);
        }

        private static bool? GetNullableBool(IDictionary<string, object> map, string key)
        {
            if (map == null) return null;
            object v;
            if (!map.TryGetValue(key, out v) || v == null) return null;
            if (v is bool b) return b;
            return CesiumJson.GetBool(map, key, false);
        }

        private static IDictionary<string, object> GetObject(IDictionary<string, object> map, string key)
        {
            if (map == null) return null;
            object v;
            return map.TryGetValue(key, out v) ? v as IDictionary<string, object> : null;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
