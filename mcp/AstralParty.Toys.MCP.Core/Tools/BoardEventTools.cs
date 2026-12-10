using System.ComponentModel;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 棋盘地块事件、追击、复活、机制、医院、炮台、占卜、赌场、抽奖与助力投票工具（14 个）。
/// </summary>
[McpServerToolType]
public sealed class BoardEventTools
{
    private readonly BridgeToolService _service;

    public BoardEventTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_stop_or_continue", Title = "加油站/出生点: 停留还是继续走", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "走到加油站/出生点时服务器问\"停下还是继续走\"(5077)。stop=true 就地停留(拿地块收益/买东西), false 继续走。 " +
        "**超时代答 = 继续走**; 窗口的信息(站在哪种地块、星币、等级)全在本地, 见 pending 的 land 与 aptmcp_state。")]
    public Task<CallToolResult> StopOrContinue(
        [Description("true=停留, false=继续走(默认)")] bool? stop = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "stop", stop ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.StopOrContinue, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_pursue_monster", Title = "怪物追击: 追哪只怪", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "服务器问要不要追击怪物(5213)。monsterId 取 pending(kind=pursueMonster)候选里的 LongId(怪物也是玩家, 用它的 playerId); " +
        "pass=true 表示不追击(SelectId=0)。候选**不在协议里**, 是本地按客户端同口径过滤出来的(血量>0、非医院地块、不同队伍), " +
        "所以桥接只接受候选里的 id。**超时代答 = 不追**。")]
    public Task<CallToolResult> PursueMonster(
        [Description("要追的怪物 playerId(取 pending 候选的 LongId)")] long? monsterId = null,
        [Description("true=不追击")] bool? pass = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (pass == true) dict["pass"] = true;
        else if (monsterId.HasValue) dict["monsterId"] = monsterId.Value;
        else return Task.FromResult(BridgeToolService.Error("需要 monsterId(取 pending 候选的 LongId)或 pass=true(不追)"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.PursueMonster, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_point", Title = "控移卡: 选移动点数", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("控制移动卡要你选这次用几点移动力(5067)。point 必须落在 1..pending.maxPoint。 **超时代答 = 1 点**。")]
    public Task<CallToolResult> SelectPoint(
        [Description("用几点移动力(1..pending.MaxPoint), 默认 1")] int? point = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "point", point ?? 1 } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectPoint, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_revive_teammate", Title = "复活队友: 救不救", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "队友倒下后服务器问要不要花星币复活(5233)。revive=true 复活, false 不复活。 " +
        "**超时代答 = 不复活**; 救谁、花多少星币由服务器决定(这条上行只有 Info 与 IsRevive 两个字段), " +
        "筹码/星币现状看 aptmcp_state。")]
    public Task<CallToolResult> ReviveTeammate(
        [Description("true=复活(花星币), false=不复活(默认)")] bool? revive = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "revive", revive ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.ReviveTeammate, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_select_mechanism", Title = "机制选择: 启不启动", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("地块机制问要不要启动(5259)。select=true 启动, false 不启动。 **超时代答 = 不启动**。")]
    public Task<CallToolResult> SelectMechanism(
        [Description("true=启动, false=不启动(默认)")] bool? select = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object> { { "select", select ?? false } };
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.SelectMechanism, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_hospital_check", Title = "医院: 接受检查", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "走到医院时服务器问要不要接受检查(5093)。这条窗口**只有一个合法上行**" +
        "(TriggerHospitalC2S 里没有\"拒绝\"字段), 所以工具不带选项; 不答的话客户端倒计时结束也会自己发这条。 " +
        "是否住院由服务器在回执里告知。")]
    public Task<CallToolResult> HospitalCheck(
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.HospitalCheck, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_battery_pick", Title = "炮台: 选目标英雄", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "炮台地块问要打哪几个英雄(5063)。targetIds 取 pending(kind=batteryTarget)候选里的 LongId, 共 1..TargetNum 个; " +
        "也可以 leave=true 不选目标直接离开。**超时代答 = 离开**。候选是协议给的 CanTargetIds 再按客户端同口径" +
        "(只收英雄、且要在本地战斗数据里)过滤出来的, 所以桥接只接受候选里的 playerId。")]
    public Task<CallToolResult> BatteryPick(
        [Description("1..TargetNum 个英雄 playerId(取 pending 候选的 LongId)")] long[]? targetIds = null,
        [Description("单个英雄 playerId 兼容别名")] long? targetId = null,
        [Description("true=不选目标直接离开")] bool? leave = null,
        [Description("同 leave=true 兼容别名")] bool? exit = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (leave == true || exit == true) dict["leave"] = true;
        else if (targetIds != null) dict["targetIds"] = targetIds;
        else if (targetId.HasValue) dict["targetIds"] = new long[] { targetId.Value };
        else return Task.FromResult(BridgeToolService.Error("需要 targetIds(1..TargetNum 个英雄 id, 取 pending 候选的 LongId)或 leave=true(离开)"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.BatteryPick, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_divination_pick", Title = "占卜: 两张牌选一张", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "走到占卜地块要翻一张牌(5069)。两张候选牌就在 pending(kind=divination)里, 用 index(0/1)或 divinationId 选一张。 " +
        "不传参数按 index=0 处理。**超时代答 = 第 1 张牌**。")]
    public Task<CallToolResult> DivinationPick(
        [Description("候选下标(0 或 1, 默认 0)")] int? index = null,
        [Description("占卜卡 id(取 pending 候选)")] int? divinationId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (divinationId.HasValue) dict["divinationId"] = divinationId.Value;
        else if (index.HasValue) dict["index"] = index.Value;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.DivinationPick, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_gamble_guess", Title = "赌场: 押奇数/偶数", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "赌场开庄后问押奇数还是偶数(5081)。guessCode 1=奇数 2=偶数(也可写 guess=\"odd\"/\"even\")。 " +
        "**必须明确选** —— 这一注要花星币, 不像选点那样给默认值; **超时代答 = 押奇数**。 " +
        "已死或星币不足时客户端把按钮置灰, 桥接会拒答(客户端自己的超时仍会押奇数)。")]
    public Task<CallToolResult> GambleGuess(
        [Description("1=奇数, 2=偶数")] int? guessCode = null,
        [Description("odd / even(与 guessCode 等价)")] string? guess = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (guessCode.HasValue) dict["guessCode"] = guessCode.Value;
        else if (!string.IsNullOrEmpty(guess)) dict["guess"] = guess;
        else return Task.FromResult(BridgeToolService.Error("需要 guessCode(1=奇数, 2=偶数)或 guess(\"odd\"/\"even\") —— 要花星币, 不替你默认"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.GambleGuess, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_gamble_dice", Title = "赌场: 掷骰", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "轮到你掷骰时(5083)。这条**没有可选参数** —— 唯一合法上行就是掷骰, 客户端超时发的也是它。 " +
        "已死或星币不足时客户端把按钮置灰, 桥接会拒答。")]
    public Task<CallToolResult> GambleDice(
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.GambleDice, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_lottery_pick", Title = "抽奖: 选号码", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "抽奖地块选号码(5041)。要从 pending(kind=lotteryPick)候选里选 **正好 Num 个**还没被你占的号码(候选就是 1..上限里剩下的)。 " +
        "不传 numbers 就按客户端超时的口径: 从最小的可用号码开始补满。**超时代答 = 最小的那几个**。")]
    public Task<CallToolResult> LotteryPick(
        [Description("选中的号码(取 pending 候选的数字), 个数必须等于 Num")] int[]? numbers = null,
        [Description("numbers 的兼容别名")] int[]? vals = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (numbers != null) dict["numbers"] = numbers;
        else if (vals != null) dict["numbers"] = vals;
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.LotteryPick, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_pursue_player", Title = "追击地块: 追哪个敌方英雄", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "追击地块问要不要追某个敌方英雄(5033)。**注意这与 5213 怪物追击不是同一个窗口**: 5213 追怪, 5033 追人。 " +
        "playerId 取 pending(kind=pursuePlayer)候选里的 LongId; stay=true 表示不追、就地停留。 " +
        "候选**不在协议里**(该动作的 Data 客户端从不解码), 是本地按客户端同口径过滤的(是英雄、不是我、不同队、未被禁选, 且血量>0、不在医院地块), " +
        "所以桥接只接受候选里的 playerId。**超时代答 = 不追**。")]
    public Task<CallToolResult> PursuePlayer(
        [Description("要追的敌方英雄 playerId(取 pending 候选的 LongId)")] long? playerId = null,
        [Description("同 playerId 兼容别名")] long? targetId = null,
        [Description("true=不追, 就地停留")] bool? stay = null,
        [Description("同 stay=true 兼容别名")] bool? pass = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (stay == true || pass == true) dict["stay"] = true;
        else if (playerId.HasValue) dict["playerId"] = playerId.Value;
        else if (targetId.HasValue) dict["playerId"] = targetId.Value;
        else return Task.FromResult(BridgeToolService.Error("需要 playerId(取 pending 候选的 LongId)或 stay=true(不追)"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.PursuePlayer, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_assist_vote_select", Title = "助力投票: 选一路", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "助力投票(5309)的**第一步**: 选左/右(中)路。side 取 left/right/center, 或直接给 monsterId。 " +
        "这一步**不带 sn、可以反复改**; 选完还要发 aptmcp_assist_vote_sure 才算把票投出去。 " +
        "候选来自本地配置(哪一路有哪些怪跟地图有关), 见 pending 的 notes。")]
    public Task<CallToolResult> AssistVoteSelect(
        [Description("left / right / center")] string? side = null,
        [Description("直接给候选里的怪物 id(与 side 等价)")] long? monsterId = null,
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (!string.IsNullOrEmpty(side)) dict["side"] = side;
        else if (monsterId.HasValue) dict["monsterId"] = monsterId.Value;
        else return Task.FromResult(BridgeToolService.Error("需要 side(left/right/center)或 monsterId(取 pending 候选)"));

        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.AssistVoteSelect, dict, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_assist_vote_sure", Title = "助力投票: 确认这张票", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description(
        "助力投票(5309)的**第二步**: 确认。客户端倒计时结束时发的也是这一条 —— " +
        "所以**超时代答 = 直接确认**(没先 select 过就等于弃票)。")]
    public Task<CallToolResult> AssistVoteSure(
        [Description("可选: 指定响应哪个 sn")] long? sn = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        BridgeToolService.PutSn(sn, dict);
        return _service.SendActionAsync(AgentBridgeLayout.Tool.AssistVoteSure, dict, cancellationToken: cancellationToken);
    }
}
