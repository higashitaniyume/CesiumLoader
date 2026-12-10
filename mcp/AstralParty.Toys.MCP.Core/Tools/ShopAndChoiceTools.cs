using System.ComponentModel;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 筹码选择、商店购买、ATM 转账、建筑商店与通用选卡工具（12 个）。
/// </summary>
[McpServerToolType]
public sealed class ShopAndChoiceTools
{
    private readonly BridgeToolService _service;

    public ShopAndChoiceTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_select_relic", Title = "选择筹码(三选一)", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("筹码三选一窗口选一个。只给 index 即可(桥接会带上当前候选列表); 也可显式给 relicIds+index 或单个 relicId。reroll=true 是重摇这组候选(不结束窗口, 服务器会推新的一组)。")]
    public Task<CallToolResult> SelectRelic(
        [Description("候选下标 0..N-1")] int? index = null,
        [Description("候选筹码 id 列表(通常不用给)")] int[]? relicIds = null,
        [Description("直接指定要选的筹码 id")] int? relicId = null,
        [Description("true=重摇候选(SelectRelicC2S.IsReroll=true), 与 index 互斥")] bool? reroll = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (index.HasValue) dict["index"] = index.Value;
        if (relicIds != null) dict["relicIds"] = relicIds.ToList();
        if (relicId.HasValue) dict["relicId"] = relicId.Value;
        if (reroll == true) dict["reroll"] = true;
        // 重摇不带 index(客户端也只填 Info+IsReroll); 其余情况默认选第 0 个
        if (dict.Count == 0) dict["index"] = 0;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectRelic, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_reward_card", Title = "选择奖励卡", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("回合结束的奖励卡选择(cmd 5377)。只给 index 即可(桥接会带候选列表), 也可显式给 cardIds+index。")]
    public Task<CallToolResult> SelectRewardCard(
        [Description("候选下标 0..N-1")] int? index = null,
        [Description("候选卡牌 id 列表")] int[]? cardIds = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (index.HasValue) dict["index"] = index.Value;
        if (cardIds != null) dict["cardIds"] = cardIds.ToList();
        if (dict.Count == 0) dict["index"] = 0;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectRewardCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_event", Title = "选择棋盘事件", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("棋盘事件弹窗(cmd 5317)从若干事件里选一个。候选见 pending(kind=selectEvent)的 candidates。不选的话服务器超时会代选第 0 项。")]
    public Task<CallToolResult> SelectEvent(
        [Description("候选下标 0..N-1(默认 0)")] int? index = null,
        [Description("直接按事件 id 选(桥接会在候选里查下标)")] int? eventId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (index.HasValue) dict["index"] = index.Value;
        if (eventId.HasValue) dict["eventId"] = eventId.Value;
        if (dict.Count == 0) dict["index"] = 0; // 与游戏一致: 不选=第 0 项
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectEvent, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_shop_buy", Title = "卡牌商店购买/离店", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("在商店里买卡或空手离店。indexes 是**槽位下标**(见 pending 的候选序号), 不是卡牌 id; 不传 indexes 就是离店。桥接会自动按 PVE(5215)/PVP(5029) 选对消息类。")]
    public Task<CallToolResult> ShopBuy(
        [Description("要买的槽位下标列表; 空/不传=离店")] int[]? indexes = null,
        [Description("只买一格时的简写")] int? index = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (indexes != null) dict["indexes"] = indexes.ToList();
        else if (index.HasValue) dict["index"] = index.Value;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.ShopBuy, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_atm_transfer", Title = "ATM 给队友转星币", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("PVE 商店里的 ATM: 转 5 星币给指定队友(AssistPlayer=目标玩家 id)。只能在 PVE 商店窗口内用。")]
    public Task<CallToolResult> AtmTransfer(
        [Description("收款的队友 playerId（必填）")] long? targetId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        if (!targetId.HasValue)
            return Task.FromResult(BridgeToolService.Error("缺少 targetId(收款的队友 playerId)"));

        var dict = new Dictionary<string, object> { { "targetId", targetId.Value } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.AtmTransfer, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_buy_relic", Title = "筹码地块购买", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("筹码地块问你要不要花星币买下这个筹码(cmd 5249)。confirm=true 买(Select=2), false 不买离开(Select=0)。")]
    public Task<CallToolResult> BuyRelic(
        [Description("true=买下, false=放弃离开(默认 true)")] bool? confirm = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "confirm", confirm ?? true } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.BuyRelic, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_vendor_buy_card", Title = "商人买卡", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "商人问要不要花 N 星币买下这张卡(5323)。buy=true 买下, false 不买。价格见 pending 的 vendorPrice。 " +
        "**超时代答 = 不买**; 星币不足时客户端会拒绝购买请求, 桥接同样不发。")]
    public Task<CallToolResult> VendorBuyCard(
        [Description("true=买下, false=不买(默认)")] bool? buy = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "buy", buy ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.VendorBuyCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_buy_plant", Title = "建筑商店购买询问", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("建筑商店购买询问(5399): 花星币买下或离开。buy=true 买, false 离开(默认 false)。**超时代答 = 不买**。")]
    public Task<CallToolResult> BuyPlant(
        [Description("true=买, false=不买离开(默认 false)")] bool? buy = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "buy", buy ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.BuyPlant, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_plant_card", Title = "建筑商店选卡", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("建筑商店选卡(5401): 从候选中选一张建筑卡。可传 index 或 cardId。**超时代答 = 第 0 项**。")]
    public Task<CallToolResult> SelectPlantCard(
        [Description("候选下标 0..N-1")] int? index = null,
        [Description("候选卡牌 id")] int? cardId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (index.HasValue) dict["index"] = index.Value;
        if (cardId.HasValue) dict["cardId"] = cardId.Value;
        if (dict.Count == 0) dict["index"] = 0;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectPlantCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_card", Title = "通用选卡", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("通用选卡窗口(5403): 从卡牌候选中选一张。可传 index 或 cardId。")]
    public Task<CallToolResult> SelectCard(
        [Description("候选下标 0..N-1")] int? index = null,
        [Description("候选卡牌 id")] int? cardId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (index.HasValue) dict["index"] = index.Value;
        if (cardId.HasValue) dict["cardId"] = cardId.Value;
        if (dict.Count == 0) dict["index"] = 0;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectCard, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_relic_contend_select", Title = "筹码争夺: 选筹码", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("筹码争夺(5413)第一步: 选择一个候选筹码(可传 relicId 或 index, 不带 sn, 可反复改选)。选好后需再调 aptmcp_relic_contend_confirm。")]
    public Task<CallToolResult> RelicContendSelect(
        [Description("候选筹码 id")] int? relicId = null,
        [Description("候选下标 0..N-1")] int? index = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (relicId.HasValue) dict["relicId"] = relicId.Value;
        if (index.HasValue) dict["index"] = index.Value;
        if (dict.Count == 0) dict["index"] = 0;
        return _service.SendActionAsync(AgentBridgeLayout.Tool.RelicContendSelect, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_relic_contend_confirm", Title = "筹码争夺: 确认选择", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("筹码争夺(5413)第二步: 确认锁定已选筹码。")]
    public Task<CallToolResult> RelicContendConfirm(
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.RelicContendConfirm, dict, cancellationToken: cancellationToken);
    }
}
