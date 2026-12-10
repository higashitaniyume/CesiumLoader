using System.Text;
using System.Text.Json;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;

namespace AstralParty.Toys.MCP;

/// <summary>
/// 共享桥接工具上下文：封装所有 [McpServerToolType] 工具类复用的状态解析、心跳校验、命令往返与结果构造。
/// </summary>
public sealed class BridgeToolService
{
    public const string ServerName = "astralparty-toys-mcp";
    public const string ServerVersion = "1.0.0";

    public const string ServerInstructions =
        "《吉星派对 / Astral Party》对局接管 server(派对模式, 服务器权威)。\n" +
        "典型循环:\n" +
        "  1) aptmcp_status —— 确认游戏内桥接活着(心跳 < 5s)以及三个开关的状态;\n" +
        "  2) aptmcp_pending {\"waitMs\":15000} —— 等你需要响应的窗口(轮到你投骰/选筹码/选奖励卡…);\n" +
        "  3) 看清 pending.kind 后出招: aptmcp_throw_dice / aptmcp_move / aptmcp_use_card /\n" +
        "     aptmcp_ask_battle / aptmcp_battle_choice / aptmcp_select_relic / aptmcp_select_reward_card /\n" +
        "     aptmcp_select_event / aptmcp_use_quick_card / aptmcp_stop_or_continue / aptmcp_pursue_monster /\n" +
        "     aptmcp_vendor_buy_card / aptmcp_select_point / aptmcp_revive_teammate /\n" +
        "     aptmcp_select_mechanism / aptmcp_hospital_check / aptmcp_battery_pick /\n" +
        "     aptmcp_divination_pick / aptmcp_gamble_guess / aptmcp_gamble_dice /\n" +
        "     aptmcp_lottery_pick / aptmcp_pursue_player /\n" +
        "     aptmcp_assist_vote_select / aptmcp_assist_vote_sure /\n" +
        "     aptmcp_shop_buy / aptmcp_buy_relic / aptmcp_atm_transfer …(pending.Options 里会列出本窗口可用的操作);\n" +
        "  4) 重复 2-3。需要手牌/场上数值时用 aptmcp_state; 想复盘刚发生了什么用 aptmcp_events / aptmcp_actions。\n" +
        "注意:\n" +
        "  - 桥接只发\"和玩家手动点 UI 完全相同\"的 C2S 请求, 不修改内存、不伪造结果, 服务器照常校验;\n" +
        "  - 战斗类窗口都有倒计时(10/20/40 秒), **超时会被服务器按默认值代答**: 战斗询问=不打、\n" +
        "    出牌=不出牌、闪避=不闪避、加油站/出生点=继续走、怪物追击=不追、商人买卡=不买、控移选点=1 点\n" +
        "    —— 别拖到超时, 而且反复超时会被判挂机(AFK)惩罚;\n" +
        "  - 动作失败会返回 isError, 先读 error/notes(常见原因: 不在对局、没轮到你、窗口已过、开关没开);\n" +
        "  - 不确定就先用只读工具(`aptmcp_state`/`aptmcp_pending`), 别盲目连发动作;\n" +
        "  - 要立刻停手用 aptmcp_emergency_stop。";

    public AgentBridgeClient Client { get; }
    public int DefaultTimeoutMs { get; }

    public BridgeToolService(AgentBridgeClient client, int defaultTimeoutMs = 5000)
    {
        Client = client ?? throw new ArgumentNullException(nameof(client));
        DefaultTimeoutMs = defaultTimeoutMs < 200 ? 200 : defaultTimeoutMs;
    }

    public static CallToolResult Ok(string text) => new()
    {
        IsError = false,
        Content = [new TextContentBlock { Text = text ?? string.Empty }]
    };

    public static CallToolResult Error(string text) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = text ?? string.Empty }]
    };

    public async Task<CallToolResult> SendActionAsync(
        string tool,
        Dictionary<string, object> args,
        int timeoutMs = 0,
        CancellationToken cancellationToken = default)
    {
        var lv = Client.ReadLiveness();
        if (!lv.Alive)
        {
            return Error("桥接没有心跳(" + (lv.HeartbeatExists ? FormatAge(lv.AgeMs) + " 未更新" : "没有 bridge.json") +
                         "), 命令没有下发。先 aptmcp_status 排查。");
        }

        var res = await Client.SendCommandAsync(tool, args, timeoutMs > 0 ? timeoutMs : DefaultTimeoutMs, cancellationToken)
            .ConfigureAwait(false);
        if (res.Ok)
            return Ok("✅ " + (res.Detail ?? "已发送") + "\n(往返 " + res.LatencyMs + "ms)");

        return Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误") +
                     (res.TimedOut ? "\n提示: 游戏没开 / 桥接 mod 未加载 / 命令被跳过。" : ""));
    }

    public async Task<CallToolResult> SendReadOnlyAsync(
        string tool,
        Dictionary<string, object>? args,
        CancellationToken cancellationToken = default)
    {
        var lv = Client.ReadLiveness();
        if (!lv.Alive)
        {
            return Error("桥接没有心跳(" + (lv.HeartbeatExists ? FormatAge(lv.AgeMs) + " 未更新" : "没有 bridge.json") +
                         "), 无法执行游戏内诊断工具 " + tool + "。先用 aptmcp_dev_logs 或 aptmcp_dev_shell 排查。");
        }

        var res = await Client.SendCommandAsync(tool, args, DefaultTimeoutMs, cancellationToken)
            .ConfigureAwait(false);
        if (res.Ok)
            return Ok(res.Detail ?? "{}");

        return Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误"));
    }

    public static void PutSn(long? sn, Dictionary<string, object> dict)
    {
        if (sn.HasValue && sn.Value > 0)
            dict["sn"] = sn.Value;
    }

    public static Dictionary<string, object>? BuildCardArgs(int? cardId, int? cardGuid, int[]? cardIds)
    {
        var dict = new Dictionary<string, object>();
        if (cardId.HasValue) dict["cardId"] = cardId.Value;
        else if (cardGuid.HasValue) dict["cardGuid"] = cardGuid.Value;
        else if (cardIds is { Length: > 0 }) dict["cardId"] = cardIds[0];
        else return null;
        return dict;
    }

    public CallToolResult BuildPendingResult()
    {
        using var doc = Client.ReadState();
        if (doc == null)
        {
            var lv = Client.ReadLiveness();
            return Error("读不到状态: " + (lv.HeartbeatExists
                ? "桥接有心跳但 state.json 缺失(等 1 秒再试)"
                : "桥接未连接 —— 先 aptmcp_status"));
        }

        if (!AgentBridgeClient.TryGetObject(doc.RootElement, "Pending", out var pending))
            return Error("状态里没有 Pending 字段(状态结构不兼容?)");

        string? kind = AgentBridgeClient.GetString(pending, "Kind");
        long sn = AgentBridgeClient.GetLong(pending, "Sn");
        long since = AgentBridgeClient.GetLong(pending, "SinceMs");
        long remaining = AgentBridgeClient.GetLong(pending, "RemainingMs");
        bool actionable = AgentBridgeClient.GetBool(pending, "Actionable");
        string? source = AgentBridgeClient.GetString(pending, "Source");

        var sb = new StringBuilder();
        if (IsNoPending(kind))
        {
            sb.AppendLine("当前没有需要你响应的窗口(可能在等别的玩家, 或不在对局里)。");
            string? notes = JoinStringArray(pending, "Notes");
            if (!string.IsNullOrEmpty(notes)) sb.AppendLine("备注: " + notes);
            sb.AppendLine("建议: aptmcp_pending {\"waitMs\":15000} 等窗口出现, 或 aptmcp_status 看是否在对局。");
            return Ok(sb.ToString().TrimEnd());
        }

        sb.AppendLine("待响应: " + kind + "   (sn=" + sn + ", 来源 " + (source ?? "?") + ", 已等待 " + FormatAge(since > 0 ? AgentBridgeLayout.NowMs() - since : -1) + ")");
        if (remaining >= 0) sb.AppendLine("剩余时间: " + remaining + "ms");
        sb.AppendLine("是否可直接应答: " + (actionable ? "是" : "否"));

        long vendorPrice = AgentBridgeClient.GetLong(pending, "VendorPrice");
        if (vendorPrice > 0) sb.AppendLine("价格: " + vendorPrice + " 星币");
        long maxPoint = AgentBridgeClient.GetLong(pending, "MaxPoint");
        if (maxPoint > 0) sb.AppendLine("可选点数: 1.." + maxPoint);
        string? land = AgentBridgeClient.GetString(pending, "Land");
        if (!string.IsNullOrEmpty(land)) sb.AppendLine("当前地块: " + land);

        string? candidates = DescribeCandidates(pending);
        if (candidates != null) sb.Append(candidates);

        string? options = JoinStringArray(pending, "Options");
        if (!string.IsNullOrEmpty(options)) sb.AppendLine("可用操作:\n" + options);

        string? pendingNotes = JoinStringArray(pending, "Notes");
        if (!string.IsNullOrEmpty(pendingNotes)) sb.AppendLine("备注:\n" + pendingNotes);

        return Ok(sb.ToString().TrimEnd());
    }

    public string DescribePending()
    {
        var sig = ReadPendingSignature();
        if (sig == null || IsNoPending(sig.Kind)) return "待响应窗口: 无";
        return "待响应窗口: " + sig.Kind + " (sn=" + sig.Sn + (sig.Actionable ? ", 可直接应答" : ", 暂不可应答") + ")";
    }

    /// <summary>
    /// <c>Pending.Kind</c> 是否为"没有窗口"（忽略大小写容错）。
    /// </summary>
    public static bool IsNoPending(string? kind)
    {
        if (string.IsNullOrEmpty(kind)) return true;
        return string.Equals(kind.Trim(), "none", StringComparison.OrdinalIgnoreCase);
    }

    public sealed record PendingSignature(string? Kind, long Sn, bool Actionable, long StateSeq);

    public PendingSignature? ReadPendingSignature()
    {
        using var doc = Client.ReadState();
        if (doc == null) return null;
        if (!AgentBridgeClient.TryGetObject(doc.RootElement, "Pending", out var p)) return null;
        return new PendingSignature(
            AgentBridgeClient.GetString(p, "Kind"),
            AgentBridgeClient.GetLong(p, "Sn"),
            AgentBridgeClient.GetBool(p, "Actionable"),
            AgentBridgeClient.GetLong(doc.RootElement, "StateSeq"));
    }

    private static string? DescribeCandidates(JsonElement pending)
    {
        if (!TryGetArray(pending, "Candidates", out var arr)) return null;
        var sb = new StringBuilder();
        sb.AppendLine("候选:");
        int i = 0;
        foreach (var c in arr.EnumerateArray())
        {
            string? name = AgentBridgeClient.GetString(c, "Name");
            var line = new StringBuilder();
            // 怪物候选的 id 是 playerId(64 位, 放在 LongId 里); 其余候选只有 Id
            long cid = AgentBridgeClient.GetLong(c, "LongId");
            if (cid == 0) cid = AgentBridgeClient.GetLong(c, "Id");
            line.Append("  [").Append(i).Append("] ").Append(cid);
            if (!string.IsNullOrEmpty(name)) line.Append("  ").Append(name);

            long price = AgentBridgeClient.GetLong(c, "Price");
            if (price > 0) line.Append("  价格 ").Append(price);
            long cost = AgentBridgeClient.GetLong(c, "Cost");
            if (cost > 0) line.Append("  消耗 ").Append(cost);
            if (AgentBridgeClient.GetBool(c, "Free")) line.Append("  (免费)");
            if (AgentBridgeClient.GetBool(c, "SoldOut")) line.Append("  (已售罄)");

            sb.AppendLine(line.ToString());
            i++;
        }
        return i == 0 ? null : sb.ToString();
    }

    private static string? JoinStringArray(JsonElement obj, string name)
    {
        if (!TryGetArray(obj, name, out var arr)) return null;
        var sb = new StringBuilder();
        foreach (var el in arr.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.String) continue;
            if (sb.Length > 0) sb.Append('\n');
            sb.Append("  - ").Append(el.GetString());
        }
        return sb.Length == 0 ? null : sb.ToString();
    }

    private static bool TryGetArray(JsonElement obj, string name, out JsonElement value)
    {
        value = default;
        if (obj.ValueKind != JsonValueKind.Object) return false;
        foreach (var p in obj.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (p.Value.ValueKind != JsonValueKind.Array) return false;
            value = p.Value;
            return true;
        }
        return false;
    }

    public static string Yes(bool b) => b ? "是" : "否";

    public static string FormatAge(long ageMs)
    {
        if (ageMs < 0) return "未知";
        if (ageMs < 1000) return ageMs + "ms";
        if (ageMs < 60000) return (ageMs / 1000.0).ToString("0.0") + "s";
        return (ageMs / 60000.0).ToString("0.0") + "min";
    }
}
