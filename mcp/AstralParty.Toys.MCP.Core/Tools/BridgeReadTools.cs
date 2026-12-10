using System.ComponentModel;
using System.Text;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 只读观测工具（5 个）：心跳、完整状态快照、待响应窗口、事件流与原始动作流。
/// </summary>
[McpServerToolType]
public sealed class BridgeReadTools
{
    private readonly BridgeToolService _service;

    public BridgeReadTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_status", Title = "桥接状态", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("检查游戏内桥接是否活着(心跳年龄)、当前场景/开关/计数、以及此刻待响应的窗口摘要。**每次接管前先调它**。")]
    public CallToolResult Status()
    {
        var client = _service.Client;
        var lv = client.ReadLiveness();
        var sb = new StringBuilder();

        if (!lv.HeartbeatExists)
        {
            sb.AppendLine("❌ 桥接未连接: 找不到心跳文件 bridge.json");
            sb.AppendLine("桥接目录: " + client.Root);
            sb.AppendLine("排查: 1) 游戏是否在运行 2) 加载器是否装了 version.dll 3) mods\\AstralParty.Toys.MCP.Mod\\AstralParty.Toys.MCP.Mod.dll 是否存在");
            return BridgeToolService.Error(sb.ToString());
        }

        if (lv.Alive)
        {
            sb.AppendLine("✅ 桥接活着 (心跳 " + lv.AgeMs + "ms 前, 进程 " + lv.ProcessId + ")");
        }
        else
        {
            sb.AppendLine("❌ 桥接没有心跳 (最后心跳 " + BridgeToolService.FormatAge(lv.AgeMs) + " 前) —— 游戏可能已退出/卡死, 或 mod 被卸载");
            sb.AppendLine("桥接目录: " + client.Root);
            return BridgeToolService.Error(sb.ToString());
        }

        sb.AppendLine("mod: AstralParty.Toys.MCP.Mod " + lv.ModVersion + " (SDK " + lv.SdkVersion + ")");
        sb.AppendLine("场景: " + (lv.Scene ?? "?") + "   房间: " + BridgeToolService.Yes(lv.InRoom) + "   战斗: " + BridgeToolService.Yes(lv.InBattle));
        sb.AppendLine("状态版本: " + lv.StateSeq + "   命令: 成功 " + lv.CommandsExecuted + " / 拒绝 " + lv.CommandsRejected);

        using (var ctrl = client.ReadControl())
        {
            if (ctrl == null)
            {
                sb.AppendLine("开关: 无 control.json(按 mod 的 config.json 默认值运行)");
            }
            else
            {
                var r = ctrl.RootElement;
                sb.AppendLine("开关: 发送操作=" + (AgentBridgeClient.GetBool(r, "EnableActions") ? "允许" : "只读") +
                              "  急停=" + (AgentBridgeClient.GetBool(r, "PauseActions") ? "开" : "关") +
                              "  演练=" + (AgentBridgeClient.GetBool(r, "DryRun") ? "开" : "关") +
                              "  (由 " + (AgentBridgeClient.GetString(r, "UpdatedBy") ?? "?") + " 写入)");
            }
        }

        var pendingText = _service.DescribePending();
        if (pendingText != null) sb.AppendLine(pendingText);

        return BridgeToolService.Ok(sb.ToString().TrimEnd());
    }

    [McpServerTool(Name = "aptmcp_state", Title = "完整局面快照", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("读 state.json: 自己(星币/手牌数)、全体单位(玩家+怪物: 攻/防/血/星币)、自己的手牌(CardId/Guid/费用)、自己的 buff、当前待响应窗口、最近原始动作。")]
    public CallToolResult State()
    {
        string text = _service.Client.ReadStateText();
        if (string.IsNullOrEmpty(text))
            return BridgeToolService.Error("读不到 state.json(桥接可能还没产出状态)。路径: " + AgentBridgeLayout.StatePath(_service.Client.Root));
        return BridgeToolService.Ok(text);
    }

    [McpServerTool(Name = "aptmcp_pending", Title = "等我响应的窗口", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("只取\"现在服务器在等我做什么\"(kind/候选/sn/已等待多久/可用操作), 可带 waitMs 阻塞等待窗口出现或变化。轮到你时通常第一步就调它。")]
    public async Task<CallToolResult> Pending(
        [Description("非 0 时阻塞等待, 直到窗口出现/变化或超时(毫秒, 上限 60000)")] int? waitMs = null,
        CancellationToken cancellationToken = default)
    {
        int wait = waitMs ?? 0;
        if (wait > 0)
        {
            if (wait > 60000) wait = 60000;
            var before = _service.ReadPendingSignature();
            long deadline = AgentBridgeLayout.NowMs() + wait;
            try
            {
                while (AgentBridgeLayout.NowMs() < deadline)
                {
                    await Task.Delay(120, cancellationToken).ConfigureAwait(false);
                    var now = _service.ReadPendingSignature();
                    if (now != null && now != before && !BridgeToolService.IsNoPending(now.Kind)) break;
                }
            }
            catch (OperationCanceledException)
            {
                // 客户端主动取消等待时返回当前窗口快照
            }
        }
        return _service.BuildPendingResult();
    }

    [McpServerTool(Name = "aptmcp_events", Title = "事件流(尾部)", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("SDK 强类型事件的最后 N 条(JSON Lines): CardUsed/EffectCardUsed/QuickCardUsed/DiceResult/Move/BattleDice/RelicCandidates/RelicSelected/ShopCandidates/RewardCardSelected/HandChanged/RelicsSynced/BattleUpdate/SceneLoaded。")]
    public CallToolResult Events(
        [Description("返回条数, 默认 40, 上限 500")] int? limit = null)
    {
        return ReadTail(limit ?? 40, events: true);
    }

    [McpServerTool(Name = "aptmcp_actions", Title = "原始动作流(尾部)", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("服务器 1002 推送的原始动作最后 N 条(JSON Lines: Id=动作类型, Sn=序列号, PlayerId, Len, Decoded)。事件流没覆盖的信息(如 5249 买筹码 offer、未知动作)从这里看。")]
    public CallToolResult Actions(
        [Description("返回条数, 默认 40, 上限 500")] int? limit = null)
    {
        return ReadTail(limit ?? 40, events: false);
    }

    private CallToolResult ReadTail(int limit, bool events)
    {
        if (limit < 1) limit = 1;
        if (limit > 500) limit = 500;

        var list = events ? _service.Client.ReadEvents(limit) : _service.Client.ReadActions(limit);
        if (list.Count == 0)
            return BridgeToolService.Ok((events ? "events.jsonl" : "actions.jsonl") + " 还没有内容(对局还没开始, 或该流被配置关掉了)。");

        var sb = new StringBuilder();
        sb.AppendLine((events ? "事件" : "原始动作") + " 最后 " + list.Count + " 条:");
        foreach (var el in list) sb.AppendLine(el.GetRawText());
        return BridgeToolService.Ok(sb.ToString().TrimEnd());
    }
}
