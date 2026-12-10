using System.ComponentModel;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 回合、移动、战斗与手牌操作工具（8 个）。
/// </summary>
[McpServerToolType]
public sealed class BattleAndCardTools
{
    private readonly BridgeToolService _service;

    public BattleAndCardTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_throw_dice", Title = "投骰子", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("行动回合投骰。普通回合用 noOper=true 表示无牌可出直接过、moveNow=true 表示投完立刻移动; 战斗中(battle=true)是攻击判定投骰。")]
    public Task<CallToolResult> ThrowDice(
        [Description("true=战斗攻击骰(BattleThrowDice)")] bool? battle = null,
        [Description("无牌可出直接跳过")] bool? noOper = null,
        [Description("投完立即移动")] bool? moveNow = null,
        [Description("可选: 指定响应哪个 sn(默认用当前待响应 sn)")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (battle.HasValue) dict["battle"] = battle.Value;
        if (noOper.HasValue) dict["noOper"] = noOper.Value;
        if (moveNow.HasValue) dict["moveNow"] = moveNow.Value;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.ThrowDice, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_move", Title = "移动到目标地块", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("投骰后选择移动目标。landId 从 pending(kind=move)的候选里取 —— 候选是客户端按棋盘拓扑算出来的合法落点。")]
    public Task<CallToolResult> Move(
        [Description("目标地块 id(取 pending 候选，必填)")] int? landId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        if (!landId.HasValue)
            return Task.FromResult(BridgeToolService.Error("缺少 landId(目标地块 id)"));

        var dict = new Dictionary<string, object> { { "landId", landId.Value } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.Move, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_use_card", Title = "战斗出牌", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "战斗出牌窗口(5035)里出一张手牌, 或不出牌。cardId 取 pending(kind=fightCard)候选里的 id —— " +
        "**那个 id 就是手牌 Guid**(服务器这条链路上用的就是 Guid, 不是卡牌配置 CardId, 别拿 aptmcp_state 的 Hand[].CardId 来填); " +
        "pass=true 表示这一轮不出牌(与客户端点\"结束出牌\"/超时同一条路径)。候选已按客户端口径过滤: 我是攻方只能出攻击牌、守方只能出防御牌, Cost 是这张牌的战斗消耗。")]
    public Task<CallToolResult> UseCard(
        [Description("要出的手牌 id(取 pending 候选, 就是手牌 Guid)")] int? cardId = null,
        [Description("同上, 显式给手牌 Guid")] int? cardUid = null,
        [Description("同上, 手牌 Guid 兼容别名")] int? cardGuid = null,
        [Description("true=这一轮不出牌(CardUid=0)")] bool? pass = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (pass == true) dict["pass"] = true;
        else if (cardUid.HasValue) dict["cardUid"] = cardUid.Value;
        else if (cardId.HasValue) dict["cardId"] = cardId.Value;
        else if (cardGuid.HasValue) dict["cardGuid"] = cardGuid.Value;
        else return Task.FromResult(BridgeToolService.Error("需要 cardId(取 pending 候选里那个手牌 id)或 pass=true(不出牌)"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.UseCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_ask_battle", Title = "战斗询问: 打不打", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "别人对你发起战斗时的询问(5047)。accept=true 接受这场战斗, false 拒绝。注意**服务器超时代答 = 拒绝(不打)**, " +
        "而且反击(服务器下发 FightBack)那一次是客户端自动接受、不会开窗口, 桥接也不会给你这个窗口。")]
    public Task<CallToolResult> AskBattle(
        [Description("true=接受战斗, false=不打（必填）")] bool? accept = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        if (!accept.HasValue)
            return Task.FromResult(BridgeToolService.Error("缺少 accept(true=接受战斗 / false=不打)"));

        var dict = new Dictionary<string, object> { { "accept", accept.Value } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.AskBattle, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_battle_choice", Title = "战斗闪避选择", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "战斗结算前问你要不要闪避(5039)。dodge=true 闪避(消耗防守点), false 硬吃。**超时代答 = 不闪避**; " +
        "若 pending 里 noDodge=true 则这一击不能闪避, 只能 dodge=false。")]
    public Task<CallToolResult> BattleChoice(
        [Description("true=闪避, false=不闪避")] bool? dodge = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "dodge", dodge ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.BattleChoice, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_use_effect_card", Title = "使用棋盘效果牌", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("使用一张棋盘效果牌(可能带目标玩家/目标地块/效果项下标)。")]
    public Task<CallToolResult> UseEffectCard(
        [Description("卡牌 ID")] int? cardId = null,
        [Description("手牌 Guid")] int? cardGuid = null,
        [Description("卡牌 ID 列表兼容别名(取第一项)")] int[]? cardIds = null,
        [Description("目标玩家 id 列表")] int[]? targetIds = null,
        [Description("目标地块 id 列表")] int[]? landIds = null,
        [Description("选择的效果项下标, 默认 0")] int? effectIndex = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = BridgeToolService.BuildCardArgs(cardId, cardGuid, cardIds);
        if (dict == null)
            return Task.FromResult(BridgeToolService.Error("需要 cardId 或 cardGuid"));

        if (targetIds != null) dict["targetIds"] = targetIds.ToList();
        if (landIds != null) dict["landIds"] = landIds.ToList();
        if (effectIndex.HasValue) dict["effectIndex"] = effectIndex.Value;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.UseEffectCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_use_quick_card", Title = "跟牌/快速卡", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("用一张快速卡跟别人的牌。targetId 是被跟的玩家 id。")]
    public Task<CallToolResult> UseQuickCard(
        [Description("卡牌 ID")] int? cardId = null,
        [Description("手牌 Guid")] int? cardGuid = null,
        [Description("卡牌 ID 列表兼容别名(取第一项)")] int[]? cardIds = null,
        [Description("被跟的玩家 id（必填）")] long? targetId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = BridgeToolService.BuildCardArgs(cardId, cardGuid, cardIds);
        if (dict == null)
            return Task.FromResult(BridgeToolService.Error("需要 cardId 或 cardGuid"));
        if (!targetId.HasValue)
            return Task.FromResult(BridgeToolService.Error("缺少 targetId(被跟的玩家 id)"));

        dict["targetId"] = targetId.Value;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.UseQuickCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_abandon_card", Title = "弃牌", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("弃掉一张或多张手牌(按 CardId)。")]
    public Task<CallToolResult> AbandonCard(
        [Description("要弃掉的卡牌 ID 列表")] int[]? cardIds = null,
        [Description("要弃掉的单张卡牌 ID")] int? cardId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (cardIds != null) dict["cardIds"] = cardIds.ToList();
        else if (cardId.HasValue) dict["cardId"] = cardId.Value;
        else return Task.FromResult(BridgeToolService.Error("需要 cardIds 或 cardId"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.AbandonCard, dict, cancellationToken: cancellationToken);
    }
}
