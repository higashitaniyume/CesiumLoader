using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using AstralParty.Toys.MCP.Shared;

namespace AstralParty.Toys.MCP
{
    /// <summary>
    /// 工具面: 把"游戏内桥接文件通道"包装成 MCP 工具。
    ///
    /// 分工: 这个进程**不做任何决策**, 只负责
    ///   - 读: 状态/事件/原始动作 → 给 agent 看;
    ///   - 写: 命令文件 → 游戏内 mod 在主线程执行 → 读回执。
    /// 决策全在 agent 那边, 所以这里的工具描述要写得让 agent 一眼看懂什么时候该用哪个。
    /// </summary>
    public sealed class AptMcpToolHost : IMcpToolHost
    {
        private readonly AgentBridgeClient _client;
        private readonly int _defaultTimeoutMs;
        private readonly List<McpTool> _tools = new List<McpTool>();

        public AptMcpToolHost(AgentBridgeClient client, int defaultTimeoutMs = 5000)
        {
            _client = client ?? throw new ArgumentNullException(nameof(client));
            _defaultTimeoutMs = defaultTimeoutMs;
            BuildTools();
        }

        public AgentBridgeClient Client { get { return _client; } }

        public string Instructions
        {
            get
            {
                return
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
            }
        }

        public IReadOnlyList<McpTool> ListTools() { return _tools; }

        // ============================== 工具定义 ==============================

        private void BuildTools()
        {
            Add("aptmcp_status", "桥接状态", true, false,
                "检查游戏内桥接是否活着(心跳年龄)、当前场景/开关/计数、以及此刻待响应的窗口摘要。**每次接管前先调它**。",
                "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}");

            Add("aptmcp_state", "完整局面快照", true, false,
                "读 state.json: 自己(星币/手牌数)、全体单位(玩家+怪物: 攻/防/血/星币)、自己的手牌(CardId/Guid/费用)、自己的 buff、当前待响应窗口、最近原始动作。",
                "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}");

            Add("aptmcp_pending", "等我响应的窗口", true, false,
                "只取\"现在服务器在等我做什么\"(kind/候选/sn/已等待多久/可用操作), 可带 waitMs 阻塞等待窗口出现或变化。轮到你时通常第一步就调它。",
                "{\"type\":\"object\",\"properties\":{\"waitMs\":{\"type\":\"integer\",\"description\":\"非 0 时阻塞等待, 直到窗口出现/变化或超时(毫秒, 上限 60000)\"}},\"additionalProperties\":false}");

            Add("aptmcp_events", "事件流(尾部)", true, false,
                "SDK 强类型事件的最后 N 条(JSON Lines): CardUsed/EffectCardUsed/QuickCardUsed/DiceResult/Move/BattleDice/RelicCandidates/RelicSelected/ShopCandidates/RewardCardSelected/HandChanged/RelicsSynced/BattleUpdate/SceneLoaded。",
                "{\"type\":\"object\",\"properties\":{\"limit\":{\"type\":\"integer\",\"description\":\"返回条数, 默认 40, 上限 500\"}},\"additionalProperties\":false}");

            Add("aptmcp_actions", "原始动作流(尾部)", true, false,
                "服务器 1002 推送的原始动作最后 N 条(JSON Lines: Id=动作类型, Sn=序列号, PlayerId, Len, Decoded)。事件流没覆盖的信息(如 5249 买筹码 offer、未知动作)从这里看。",
                "{\"type\":\"object\",\"properties\":{\"limit\":{\"type\":\"integer\",\"description\":\"返回条数, 默认 40, 上限 500\"}},\"additionalProperties\":false}");

            Add("aptmcp_throw_dice", "投骰子", false, true,
                "行动回合投骰。普通回合用 noOper=true 表示无牌可出直接过、moveNow=true 表示投完立刻移动; 战斗中(battle=true)是攻击判定投骰。",
                "{\"type\":\"object\",\"properties\":{\"battle\":{\"type\":\"boolean\",\"description\":\"true=战斗攻击骰(BattleThrowDice)\"},\"noOper\":{\"type\":\"boolean\",\"description\":\"无牌可出直接跳过\"},\"moveNow\":{\"type\":\"boolean\",\"description\":\"投完立即移动\"},\"sn\":{\"type\":\"integer\",\"description\":\"可选: 指定响应哪个 sn(默认用当前待响应 sn)\"}},\"additionalProperties\":false}");

            Add("aptmcp_move", "移动到目标地块", false, true,
                "投骰后选择移动目标。landId 从 pending(kind=move)的候选里取 —— 候选是客户端按棋盘拓扑算出来的合法落点。",
                "{\"type\":\"object\",\"properties\":{\"landId\":{\"type\":\"integer\",\"description\":\"目标地块 id(取 pending 候选)\"},\"sn\":{\"type\":\"integer\"}},\"required\":[\"landId\"],\"additionalProperties\":false}");

            Add("aptmcp_use_card", "战斗出牌", false, true,
                "战斗出牌窗口(5035)里出一张手牌, 或不出牌。cardId 取 pending(kind=fightCard)候选里的 id —— " +
                "**那个 id 就是手牌 Guid**(服务器这条链路上用的就是 Guid, 不是卡牌配置 CardId, 别拿 aptmcp_state 的 Hand[].CardId 来填); " +
                "pass=true 表示这一轮不出牌(与客户端点\"结束出牌\"/超时同一条路径)。候选已按客户端口径过滤: 我是攻方只能出攻击牌、守方只能出防御牌, Cost 是这张牌的战斗消耗。",
                "{\"type\":\"object\",\"properties\":{\"cardId\":{\"type\":\"integer\",\"description\":\"要出的手牌 id(取 pending 候选, 就是手牌 Guid)\"},\"cardUid\":{\"type\":\"integer\",\"description\":\"同上, 显式给手牌 Guid\"},\"pass\":{\"type\":\"boolean\",\"description\":\"true=这一轮不出牌(CardUid=0)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_ask_battle", "战斗询问: 打不打", false, true,
                "别人对你发起战斗时的询问(5047)。accept=true 接受这场战斗, false 拒绝。注意**服务器超时代答 = 拒绝(不打)**, " +
                "而且反击(服务器下发 FightBack)那一次是客户端自动接受、不会开窗口, 桥接也不会给你这个窗口。",
                "{\"type\":\"object\",\"properties\":{\"accept\":{\"type\":\"boolean\",\"description\":\"true=接受战斗, false=不打\"},\"sn\":{\"type\":\"integer\"}},\"required\":[\"accept\"],\"additionalProperties\":false}");

            Add("aptmcp_battle_choice", "战斗闪避选择", false, true,
                "战斗结算前问你要不要闪避(5039)。dodge=true 闪避(消耗防守点), false 硬吃。**超时代答 = 不闪避**; " +
                "若 pending 里 noDodge=true 则这一击不能闪避, 只能 dodge=false。",
                "{\"type\":\"object\",\"properties\":{\"dodge\":{\"type\":\"boolean\",\"description\":\"true=闪避, false=不闪避\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_use_effect_card", "使用棋盘效果牌", false, true,
                "使用一张棋盘效果牌(可能带目标玩家/目标地块/效果项下标)。",
                "{\"type\":\"object\",\"properties\":{\"cardId\":{\"type\":\"integer\"},\"cardGuid\":{\"type\":\"integer\"},\"targetIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"目标玩家 id 列表\"},\"landIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"目标地块 id 列表\"},\"effectIndex\":{\"type\":\"integer\",\"description\":\"选择的效果项下标, 默认 0\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_use_quick_card", "跟牌/快速卡", false, true,
                "用一张快速卡跟别人的牌。targetId 是被跟的玩家 id。",
                "{\"type\":\"object\",\"properties\":{\"cardId\":{\"type\":\"integer\"},\"cardGuid\":{\"type\":\"integer\"},\"targetId\":{\"type\":\"integer\",\"description\":\"被跟的玩家 id\"},\"sn\":{\"type\":\"integer\"}},\"required\":[\"targetId\"],\"additionalProperties\":false}");

            Add("aptmcp_abandon_card", "弃牌", false, true,
                "弃掉一张或多张手牌(按 CardId)。",
                "{\"type\":\"object\",\"properties\":{\"cardIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"}},\"cardId\":{\"type\":\"integer\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_relic", "选择筹码(三选一)", false, true,
                "筹码三选一窗口选一个。只给 index 即可(桥接会带上当前候选列表); 也可显式给 relicIds+index 或单个 relicId。reroll=true 是重摇这组候选(不结束窗口, 服务器会推新的一组)。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\",\"description\":\"候选下标 0..N-1\"},\"relicIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"候选筹码 id 列表(通常不用给)\"},\"relicId\":{\"type\":\"integer\",\"description\":\"直接指定要选的筹码 id\"},\"reroll\":{\"type\":\"boolean\",\"description\":\"true=重摇候选(SelectRelicC2S.IsReroll=true), 与 index 互斥\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_reward_card", "选择奖励卡", false, true,
                "回合结束的奖励卡选择(cmd 5377)。只给 index 即可(桥接会带候选列表), 也可显式给 cardIds+index。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\"},\"cardIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"}},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_event", "选择棋盘事件", false, true,
                "棋盘事件弹窗(cmd 5317)从若干事件里选一个。候选见 pending(kind=selectEvent)的 candidates。不选的话服务器超时会代选第 0 项。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\",\"description\":\"候选下标 0..N-1(默认 0)\"},\"eventId\":{\"type\":\"integer\",\"description\":\"直接按事件 id 选(桥接会在候选里查下标)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_shop_buy", "卡牌商店购买/离店", false, true,
                "在商店里买卡或空手离店。indexes 是**槽位下标**(见 pending 的候选序号), 不是卡牌 id; 不传 indexes 就是离店。桥接会自动按 PVE(5215)/PVP(5029) 选对消息类。",
                "{\"type\":\"object\",\"properties\":{\"indexes\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"要买的槽位下标列表; 空/不传=离店\"},\"index\":{\"type\":\"integer\",\"description\":\"只买一格时的简写\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_atm_transfer", "ATM 给队友转星币", false, true,
                "PVE 商店里的 ATM: 转 5 星币给指定队友(AssistPlayer=目标玩家 id)。只能在 PVE 商店窗口内用。",
                "{\"type\":\"object\",\"properties\":{\"targetId\":{\"type\":\"integer\",\"description\":\"收款的队友 playerId\"},\"sn\":{\"type\":\"integer\"}},\"required\":[\"targetId\"],\"additionalProperties\":false}");

            Add("aptmcp_buy_relic", "筹码地块购买", false, true,
                "筹码地块问你要不要花星币买下这个筹码(cmd 5249)。confirm=true 买(Select=2), false 不买离开(Select=0)。",
                "{\"type\":\"object\",\"properties\":{\"confirm\":{\"type\":\"boolean\",\"description\":\"true=买下, false=放弃离开(默认 true)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_stop_or_continue", "加油站/出生点: 停留还是继续走", false, true,
                "走到加油站/出生点时服务器问\"停下还是继续走\"(5077)。stop=true 就地停留(拿地块收益/买东西), false 继续走。 " +
                "**超时代答 = 继续走**; 窗口的信息(站在哪种地块、星币、等级)全在本地, 见 pending 的 land 与 aptmcp_state。",
                "{\"type\":\"object\",\"properties\":{\"stop\":{\"type\":\"boolean\",\"description\":\"true=停留, false=继续走(默认)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_pursue_monster", "怪物追击: 追哪只怪", false, true,
                "服务器问要不要追击怪物(5213)。monsterId 取 pending(kind=pursueMonster)候选里的 LongId(怪物也是玩家, 用它的 playerId); " +
                "pass=true 表示不追击(SelectId=0)。候选**不在协议里**, 是本地按客户端同口径过滤出来的(血量>0、非医院地块、不同队伍), " +
                "所以桥接只接受候选里的 id。**超时代答 = 不追**。",
                "{\"type\":\"object\",\"properties\":{\"monsterId\":{\"type\":\"integer\",\"description\":\"要追的怪物 playerId(取 pending 候选的 LongId)\"},\"pass\":{\"type\":\"boolean\",\"description\":\"true=不追击\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_vendor_buy_card", "商人买卡", false, true,
                "商人问要不要花 N 星币买下这张卡(5323)。buy=true 买下, false 不买。价格见 pending 的 vendorPrice。 " +
                "**超时代答 = 不买**; 星币不足时客户端会拒绝购买请求, 桥接同样不发。",
                "{\"type\":\"object\",\"properties\":{\"buy\":{\"type\":\"boolean\",\"description\":\"true=买下, false=不买(默认)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_point", "控移卡: 选移动点数", false, true,
                "控制移动卡要你选这次用几点移动力(5067)。point 必须落在 1..pending.maxPoint。 " +
                "**超时代答 = 1 点**。",
                "{\"type\":\"object\",\"properties\":{\"point\":{\"type\":\"integer\",\"description\":\"用几点移动力(1..pending.MaxPoint), 默认 1\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_revive_teammate", "复活队友: 救不救", false, true,
                "队友倒下后服务器问要不要花星币复活(5233)。revive=true 复活, false 不复活。 " +
                "**超时代答 = 不复活**; 救谁、花多少星币由服务器决定(这条上行只有 Info 与 IsRevive 两个字段), " +
                "筹码/星币现状看 aptmcp_state。",
                "{\"type\":\"object\",\"properties\":{\"revive\":{\"type\":\"boolean\",\"description\":\"true=复活(花星币), false=不复活(默认)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_mechanism", "机制选择: 启不启动", false, true,
                "地块机制问要不要启动(5259)。select=true 启动, false 不启动。 **超时代答 = 不启动**。",
                "{\"type\":\"object\",\"properties\":{\"select\":{\"type\":\"boolean\",\"description\":\"true=启动, false=不启动(默认)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_hospital_check", "医院: 接受检查", false, true,
                "走到医院时服务器问要不要接受检查(5093)。这条窗口**只有一个合法上行**" +
                "(TriggerHospitalC2S 里没有\"拒绝\"字段), 所以工具不带选项; 不答的话客户端倒计时结束也会自己发这条。 " +
                "是否住院由服务器在回执里告知。",
                "{\"type\":\"object\",\"properties\":{\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_battery_pick", "炮台: 选目标英雄", false, true,
                "炮台地块问要打哪几个英雄(5063)。targetIds 取 pending(kind=batteryTarget)候选里的 LongId, 共 1..TargetNum 个; " +
                "也可以 leave=true 不选目标直接离开。**超时代答 = 离开**。候选是协议给的 CanTargetIds 再按客户端同口径" +
                "(只收英雄、且要在本地战斗数据里)过滤出来的, 所以桥接只接受候选里的 playerId。",
                "{\"type\":\"object\",\"properties\":{\"targetIds\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"1..TargetNum 个英雄 playerId(取 pending 候选的 LongId)\"},\"leave\":{\"type\":\"boolean\",\"description\":\"true=不选目标直接离开\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_divination_pick", "占卜: 两张牌选一张", false, true,
                "走到占卜地块要翻一张牌(5069)。两张候选牌就在 pending(kind=divination)里, 用 index(0/1)或 divinationId 选一张。 " +
                "不传参数按 index=0 处理。**超时代答 = 第 1 张牌**。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\",\"description\":\"候选下标(0 或 1, 默认 0)\"},\"divinationId\":{\"type\":\"integer\",\"description\":\"占卜卡 id(取 pending 候选)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_gamble_guess", "赌场: 押奇数/偶数", false, true,
                "赌场开庄后问押奇数还是偶数(5081)。guessCode 1=奇数 2=偶数(也可写 guess=\"odd\"/\"even\")。 " +
                "**必须明确选** —— 这一注要花星币, 不像选点那样给默认值; **超时代答 = 押奇数**。 " +
                "已死或星币不足时客户端把按钮置灰, 桥接会拒答(客户端自己的超时仍会押奇数)。",
                "{\"type\":\"object\",\"properties\":{\"guessCode\":{\"type\":\"integer\",\"description\":\"1=奇数, 2=偶数\"},\"guess\":{\"type\":\"string\",\"description\":\"odd / even(与 guessCode 等价)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_gamble_dice", "赌场: 掷骰", false, true,
                "轮到你掷骰时(5083)。这条**没有可选参数** —— 唯一合法上行就是掷骰, 客户端超时发的也是它。 " +
                "已死或星币不足时客户端把按钮置灰, 桥接会拒答。",
                "{\"type\":\"object\",\"properties\":{\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_lottery_pick", "抽奖: 选号码", false, true,
                "抽奖地块选号码(5041)。要从 pending(kind=lotteryPick)候选里选 **正好 Num 个**还没被你占的号码(候选就是 1..上限里剩下的)。 " +
                "不传 numbers 就按客户端超时的口径: 从最小的可用号码开始补满。**超时代答 = 最小的那几个**。",
                "{\"type\":\"object\",\"properties\":{\"numbers\":{\"type\":\"array\",\"items\":{\"type\":\"integer\"},\"description\":\"选中的号码(取 pending 候选的数字), 个数必须等于 Num\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_pursue_player", "追击地块: 追哪个敌方英雄", false, true,
                "追击地块问要不要追某个敌方英雄(5033)。**注意这与 5213 怪物追击不是同一个窗口**: 5213 追怪, 5033 追人。 " +
                "playerId 取 pending(kind=pursuePlayer)候选里的 LongId; stay=true 表示不追、就地停留。 " +
                "候选**不在协议里**(该动作的 Data 客户端从不解码), 是本地按客户端同口径过滤的(是英雄、不是我、不同队、未被禁选, 且血量>0、不在医院地块), " +
                "所以桥接只接受候选里的 playerId。**超时代答 = 不追**。",
                "{\"type\":\"object\",\"properties\":{\"playerId\":{\"type\":\"integer\",\"description\":\"要追的敌方英雄 playerId(取 pending 候选的 LongId)\"},\"stay\":{\"type\":\"boolean\",\"description\":\"true=不追, 就地停留\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_assist_vote_select", "助力投票: 选一路", false, true,
                "助力投票(5309)的**第一步**: 选左/右(中)路。side 取 left/right/center, 或直接给 monsterId。 " +
                "这一步**不带 sn、可以反复改**; 选完还要发 aptmcp_assist_vote_sure 才算把票投出去。 " +
                "候选来自本地配置(哪一路有哪些怪跟地图有关), 见 pending 的 notes。",
                "{\"type\":\"object\",\"properties\":{\"side\":{\"type\":\"string\",\"description\":\"left / right / center\"},\"monsterId\":{\"type\":\"integer\",\"description\":\"直接给候选里的怪物 id(与 side 等价)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_assist_vote_sure", "助力投票: 确认这张票", false, true,
                "助力投票(5309)的**第二步**: 确认。客户端倒计时结束时发的也是这一条 —— " +
                "所以**超时代答 = 直接确认**(没先 select 过就等于弃票)。",
                "{\"type\":\"object\",\"properties\":{\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_buy_plant", "建筑商店购买询问", false, true,
                "建筑商店购买询问(5399): 花星币买下或离开。buy=true 买, false 离开(默认 false)。**超时代答 = 不买**。",
                "{\"type\":\"object\",\"properties\":{\"buy\":{\"type\":\"boolean\",\"description\":\"true=买, false=不买离开(默认 false)\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_plant_card", "建筑商店选卡", false, true,
                "建筑商店选卡(5401): 从候选中选一张建筑卡。可传 index 或 cardId。**超时代答 = 第 0 项**。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\",\"description\":\"候选下标 0..N-1\"},\"cardId\":{\"type\":\"integer\",\"description\":\"候选卡牌 id\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_select_card", "通用选卡", false, true,
                "通用选卡窗口(5403): 从卡牌候选中选一张。可传 index 或 cardId。",
                "{\"type\":\"object\",\"properties\":{\"index\":{\"type\":\"integer\",\"description\":\"候选下标 0..N-1\"},\"cardId\":{\"type\":\"integer\",\"description\":\"候选卡牌 id\"},\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_relic_contend_select", "筹码争夺: 选筹码", false, true,
                "筹码争夺(5413)第一步: 选择一个候选筹码(可传 relicId 或 index, 不带 sn, 可反复改选)。选好后需再调 aptmcp_relic_contend_confirm。",
                "{\"type\":\"object\",\"properties\":{\"relicId\":{\"type\":\"integer\",\"description\":\"候选筹码 id\"},\"index\":{\"type\":\"integer\",\"description\":\"候选下标 0..N-1\"}},\"additionalProperties\":false}");

            Add("aptmcp_relic_contend_confirm", "筹码争夺: 确认选择", false, true,
                "筹码争夺(5413)第二步: 确认锁定已选筹码。",
                "{\"type\":\"object\",\"properties\":{\"sn\":{\"type\":\"integer\"}},\"additionalProperties\":false}");

            Add("aptmcp_speed", "设置游戏倍速", false, true,
                "通过加载器的变速通道调整游戏时间流速(加速等待动画/演出)。下限 1.0, 上限 100。别调太高(会影响网络超时与演出)。",
                "{\"type\":\"object\",\"properties\":{\"speed\":{\"type\":\"number\",\"description\":\"倍率, 1.0 - 100\"}},\"required\":[\"speed\"],\"additionalProperties\":false}");

            Add("aptmcp_control", "设置开关(只读/演练/急停)", false, false,
                "改桥接开关: enableActions=false 变只读(任何动作都拒绝)、dryRun=true 只演练不发送、pause=true 急停。写入 agent\\control.json, 游戏侧 ~500ms 内生效。",
                "{\"type\":\"object\",\"properties\":{\"enableActions\":{\"type\":\"boolean\"},\"dryRun\":{\"type\":\"boolean\"},\"pause\":{\"type\":\"boolean\"},\"reason\":{\"type\":\"string\"}},\"additionalProperties\":false}");

            Add("aptmcp_emergency_stop", "急停", false, false,
                "立刻停手: 写 PauseActions=true, 之后所有动作命令都会被拒绝(只读工具仍可用)。",
                "{\"type\":\"object\",\"properties\":{\"reason\":{\"type\":\"string\"}},\"additionalProperties\":false}");

            Add("aptmcp_resume", "解除急停", false, false,
                "解除急停(PauseActions=false), 恢复执行动作命令。",
                "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}");

            // ---------- 开发态只读诊断工具（供编码 Agent 与模组开发者调试） ----------
            Add("aptmcp_dev_mods", "已加载模组快照", true, false,
                "从游戏内 ModRegistry 获取当前已注册模组的 ID、版本、生命周期状态、目录、配置键数量与最近错误（只读，enableActions=false 时也可用）。",
                "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}");

            Add("aptmcp_dev_diagnostics", "运行时完整诊断快照", true, false,
                "在游戏主线程采集 SdkDiagnostics.DumpJson()（SDK/Unity 版本、IL2CPP/HybridCLR 状态、活动场景根对象、相机与 UiService 状态；只读，enableActions=false 时也可用）。",
                "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}");

            Add("aptmcp_dev_inspect_ui", "检视当前 FairyGUI 界面树", true, false,
                "在游戏主线程枚举当前 FairyGUI GRoot 打开的窗口/组件树（名称、路径、类型、资源包条目、坐标尺寸、文本预览与当前鼠标悬停节点；只读，enableActions=false 时也可用）。",
                "{\"type\":\"object\",\"properties\":{\"maxDepth\":{\"type\":\"integer\",\"description\":\"最大递归深度(1..12, 默认 4)\"},\"maxNodes\":{\"type\":\"integer\",\"description\":\"最大返回节点数(1..1000, 默认 200)\"},\"filter\":{\"type\":\"string\",\"description\":\"可选: 按名称/类型/资源 URL 子串过滤\"}},\"additionalProperties\":false}");

            Add("aptmcp_dev_logs", "读取加载器最新会话日志", true, false,
                "进程外直接读取 AstralParty_ModLoader\\logs\\ 下最近一次启动会话的引导、行为与错误日志尾部（不依赖游戏进入对局或心跳存活）。",
                "{\"type\":\"object\",\"properties\":{\"gameDir\":{\"type\":\"string\",\"description\":\"可选: 游戏目录或 logs 所在加载器目录(默认读 CESIUM_GAME_DIR 或自动探测 Steam 安装)\"},\"mod\":{\"type\":\"string\",\"description\":\"可选: 按模组名/标签过滤日志行\"},\"errorsOnly\":{\"type\":\"boolean\",\"description\":\"仅返回错误日志与 [ERR]/[WRN] 行\"},\"limit\":{\"type\":\"integer\",\"description\":\"每个日志文件最多返回行数(默认 60, 上限 500)\"}},\"additionalProperties\":false}");

            Add("aptmcp_dev_shell", "向原生 Debug Shell 发送只读/配置命令", true, false,
                "通过本机 Named Pipe (\\\\.\\pipe\\cesium-shell-<pid>) 向运行中的原生 CesiumLoader 发送命令(仅允许安全命令: status/mods/hooks/env/paths/proc/ls/get/set/reload/log/help/update；禁止 exit/dump)。",
                "{\"type\":\"object\",\"properties\":{\"command\":{\"type\":\"string\",\"description\":\"要执行的 Debug Shell 命令(如 'status'、'mods --all'、'get loader.logLevel')\"},\"pid\":{\"type\":\"integer\",\"description\":\"可选: 多开时指定目标游戏进程 PID\"}},\"required\":[\"command\"],\"additionalProperties\":false}");
        }

        private void Add(string name, string title, bool readOnly, bool destructive, string description, string schemaJson)
        {
            _tools.Add(new McpTool
            {
                Name = name,
                Title = title,
                Description = description,
                InputSchema = (JsonObject)JsonNode.Parse(schemaJson),
                ReadOnly = readOnly,
                Destructive = destructive
            });
        }

        // ============================== 分发 ==============================

        public McpToolResult CallTool(string name, JsonElement args)
        {
            switch (name)
            {
                case "aptmcp_status": return Status();
                case "aptmcp_state": return State();
                case "aptmcp_pending": return Pending(args);
                case "aptmcp_events": return Tail(args, true);
                case "aptmcp_actions": return Tail(args, false);

                case "aptmcp_throw_dice": return ThrowDice(args);
                case "aptmcp_move": return Move(args);
                case "aptmcp_use_card": return UseCard(args);
                case "aptmcp_ask_battle": return AskBattle(args);
                case "aptmcp_battle_choice": return BattleChoice(args);
                case "aptmcp_use_effect_card": return UseEffectCard(args);
                case "aptmcp_use_quick_card": return UseQuickCard(args);
                case "aptmcp_abandon_card": return AbandonCard(args);
                case "aptmcp_select_relic": return SelectRelic(args);
                case "aptmcp_select_reward_card": return SelectRewardCard(args);
                case "aptmcp_select_event": return SelectEvent(args);
                case "aptmcp_shop_buy": return ShopBuy(args);
                case "aptmcp_atm_transfer": return AtmTransfer(args);
                case "aptmcp_buy_relic": return BuyRelic(args);
                case "aptmcp_stop_or_continue": return StopOrContinue(args);
                case "aptmcp_pursue_monster": return PursueMonster(args);
                case "aptmcp_vendor_buy_card": return VendorBuyCard(args);
                case "aptmcp_select_point": return SelectPoint(args);
                case "aptmcp_revive_teammate": return ReviveTeammate(args);
                case "aptmcp_select_mechanism": return SelectMechanism(args);
                case "aptmcp_hospital_check": return HospitalCheck(args);
                case "aptmcp_battery_pick": return BatteryPick(args);
                case "aptmcp_divination_pick": return DivinationPick(args);
                case "aptmcp_gamble_guess": return GambleGuess(args);
                case "aptmcp_gamble_dice": return GambleDice(args);
                case "aptmcp_lottery_pick": return LotteryPick(args);
                case "aptmcp_pursue_player": return PursuePlayer(args);
                case "aptmcp_assist_vote_select": return AssistVoteSelect(args);
                case "aptmcp_assist_vote_sure": return AssistVoteSure(args);
                case "aptmcp_buy_plant": return BuyPlant(args);
                case "aptmcp_select_plant_card": return SelectPlantCard(args);
                case "aptmcp_select_card": return SelectCard(args);
                case "aptmcp_relic_contend_select": return RelicContendSelect(args);
                case "aptmcp_relic_contend_confirm": return RelicContendConfirm(args);
                case "aptmcp_speed": return Speed(args);

                case "aptmcp_control": return Control(args);
                case "aptmcp_emergency_stop": return EmergencyStop(args);
                case "aptmcp_resume": return Resume();

                case "aptmcp_dev_mods": return DevMods();
                case "aptmcp_dev_diagnostics": return DevDiagnostics();
                case "aptmcp_dev_inspect_ui": return DevInspectUi(args);
                case "aptmcp_dev_logs": return DevLogs(args);
                case "aptmcp_dev_shell": return DevShell(args);

                default:
                    return McpToolResult.Error("未知工具: " + name + "(用 tools/list 看可用工具)");
            }
        }

        // ============================== 只读工具 ==============================

        private McpToolResult Status()
        {
            var lv = _client.ReadLiveness();
            var sb = new StringBuilder();

            if (!lv.HeartbeatExists)
            {
                sb.AppendLine("❌ 桥接未连接: 找不到心跳文件 bridge.json");
                sb.AppendLine("桥接目录: " + _client.Root);
                sb.AppendLine("排查: 1) 游戏是否在运行 2) 加载器是否装了 version.dll 3) mods\\AstralParty.Toys.MCP.Mod\\AstralParty.Toys.MCP.Mod.dll 是否存在");
                return McpToolResult.Error(sb.ToString());
            }

            if (lv.Alive) sb.AppendLine("✅ 桥接活着 (心跳 " + lv.AgeMs + "ms 前, 进程 " + lv.ProcessId + ")");
            else
            {
                sb.AppendLine("❌ 桥接没有心跳 (最后心跳 " + FormatAge(lv.AgeMs) + " 前) —— 游戏可能已退出/卡死, 或 mod 被卸载");
                sb.AppendLine("桥接目录: " + _client.Root);
                return McpToolResult.Error(sb.ToString());
            }

            sb.AppendLine("mod: AstralParty.Toys.MCP.Mod " + lv.ModVersion + " (SDK " + lv.SdkVersion + ")");
            sb.AppendLine("场景: " + (lv.Scene ?? "?") + "   房间: " + Yes(lv.InRoom) + "   战斗: " + Yes(lv.InBattle));
            sb.AppendLine("状态版本: " + lv.StateSeq + "   命令: 成功 " + lv.CommandsExecuted + " / 拒绝 " + lv.CommandsRejected);

            using (var ctrl = _client.ReadControl())
            {
                if (ctrl == null) sb.AppendLine("开关: 无 control.json(按 mod 的 config.json 默认值运行)");
                else
                {
                    var r = ctrl.RootElement;
                    sb.AppendLine("开关: 发送操作=" + (AgentBridgeClient.GetBool(r, "EnableActions") ? "允许" : "只读") +
                                  "  急停=" + (AgentBridgeClient.GetBool(r, "PauseActions") ? "开" : "关") +
                                  "  演练=" + (AgentBridgeClient.GetBool(r, "DryRun") ? "开" : "关") +
                                  "  (由 " + (AgentBridgeClient.GetString(r, "UpdatedBy") ?? "?") + " 写入)");
                }
            }

            var pendingText = DescribePending();
            if (pendingText != null) sb.AppendLine(pendingText);

            return McpToolResult.Ok(sb.ToString().TrimEnd());
        }

        private McpToolResult State()
        {
            string text = _client.ReadStateText();
            if (string.IsNullOrEmpty(text))
                return McpToolResult.Error("读不到 state.json(桥接可能还没产出状态)。路径: " + AgentBridgeLayout.StatePath(_client.Root));
            return McpToolResult.Ok(text);
        }

        private McpToolResult Pending(JsonElement args)
        {
            int waitMs = Int(args, "waitMs", 0);
            if (waitMs > 0)
            {
                if (waitMs > 60000) waitMs = 60000;
                var before = ReadPendingSignature();
                long deadline = AgentBridgeLayout.NowMs() + waitMs;
                while (AgentBridgeLayout.NowMs() < deadline)
                {
                    Thread.Sleep(120);
                    var now = ReadPendingSignature();
                    if (now != null && now != before && !IsNoPending(now.Kind)) break;
                }
            }
            return PendingResult();
        }

        private McpToolResult PendingResult()
        {
            using (var doc = _client.ReadState())
            {
                if (doc == null)
                {
                    var lv = _client.ReadLiveness();
                    return McpToolResult.Error("读不到状态: " + (lv.HeartbeatExists
                        ? "桥接有心跳但 state.json 缺失(等 1 秒再试)"
                        : "桥接未连接 —— 先 aptmcp_status"));
                }

                if (!AgentBridgeClient.TryGetObject(doc.RootElement, "Pending", out var pending))
                    return McpToolResult.Error("状态里没有 Pending 字段(状态结构不兼容?)");

                string kind = AgentBridgeClient.GetString(pending, "Kind");
                long sn = AgentBridgeClient.GetLong(pending, "Sn");
                long since = AgentBridgeClient.GetLong(pending, "SinceMs");
                long remaining = AgentBridgeClient.GetLong(pending, "RemainingMs");
                bool actionable = AgentBridgeClient.GetBool(pending, "Actionable");
                string source = AgentBridgeClient.GetString(pending, "Source");

                var sb = new StringBuilder();
                if (IsNoPending(kind))
                {
                    sb.AppendLine("当前没有需要你响应的窗口(可能在等别的玩家, 或不在对局里)。");
                    string notes = JoinStringArray(pending, "Notes");
                    if (!string.IsNullOrEmpty(notes)) sb.AppendLine("备注: " + notes);
                    sb.AppendLine("建议: aptmcp_pending {\"waitMs\":15000} 等窗口出现, 或 aptmcp_status 看是否在对局。");
                    return McpToolResult.Ok(sb.ToString().TrimEnd());
                }

                sb.AppendLine("待响应: " + kind + "   (sn=" + sn + ", 来源 " + (source ?? "?") + ", 已等待 " + FormatAge(since > 0 ? AgentBridgeLayout.NowMs() - since : -1) + ")");
                if (remaining >= 0) sb.AppendLine("剩余时间: " + remaining + "ms");
                sb.AppendLine("是否可直接应答: " + (actionable ? "是" : "否"));

                // 窗口自带的标量参数(商人价格/选点上限/加油站地块)单独列一行, 免得 agent 去翻 aptmcp_state
                long vendorPrice = AgentBridgeClient.GetLong(pending, "VendorPrice");
                if (vendorPrice > 0) sb.AppendLine("价格: " + vendorPrice + " 星币");
                long maxPoint = AgentBridgeClient.GetLong(pending, "MaxPoint");
                if (maxPoint > 0) sb.AppendLine("可选点数: 1.." + maxPoint);
                string land = AgentBridgeClient.GetString(pending, "Land");
                if (!string.IsNullOrEmpty(land)) sb.AppendLine("当前地块: " + land);

                string candidates = DescribeCandidates(pending);
                if (candidates != null) sb.Append(candidates);

                string options = JoinStringArray(pending, "Options");
                if (!string.IsNullOrEmpty(options)) sb.AppendLine("可用操作:\n" + options);

                string pendingNotes = JoinStringArray(pending, "Notes");
                if (!string.IsNullOrEmpty(pendingNotes)) sb.AppendLine("备注:\n" + pendingNotes);

                return McpToolResult.Ok(sb.ToString().TrimEnd());
            }
        }

        private McpToolResult Tail(JsonElement args, bool events)
        {
            int limit = Int(args, "limit", 40);
            if (limit < 1) limit = 1;
            if (limit > 500) limit = 500;

            var list = events ? _client.ReadEvents(limit) : _client.ReadActions(limit);
            if (list.Count == 0)
                return McpToolResult.Ok((events ? "events.jsonl" : "actions.jsonl") + " 还没有内容(对局还没开始, 或该流被配置关掉了)。");

            var sb = new StringBuilder();
            sb.AppendLine((events ? "事件" : "原始动作") + " 最后 " + list.Count + " 条:");
            foreach (var el in list) sb.AppendLine(el.GetRawText());
            return McpToolResult.Ok(sb.ToString().TrimEnd());
        }

        // ============================== 动作工具 ==============================

        private McpToolResult ThrowDice(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "battle")) dict["battle"] = Bool(args, "battle", false);
            if (Has(args, "noOper")) dict["noOper"] = Bool(args, "noOper", false);
            if (Has(args, "moveNow")) dict["moveNow"] = Bool(args, "moveNow", false);
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.ThrowDice, dict);
        }

        private McpToolResult Move(JsonElement args)
        {
            if (!Has(args, "landId")) return McpToolResult.Error("缺少 landId(目标地块 id)");
            var dict = new Dictionary<string, object> { { "landId", Int(args, "landId", 0) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.Move, dict);
        }

        private McpToolResult UseCard(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Bool(args, "pass", false)) dict["pass"] = true;
            else if (Has(args, "cardUid")) dict["cardUid"] = Int(args, "cardUid", 0);
            else if (Has(args, "cardId")) dict["cardId"] = Int(args, "cardId", 0);
            else if (Has(args, "cardGuid")) dict["cardGuid"] = Int(args, "cardGuid", 0);
            else return McpToolResult.Error("需要 cardId(取 pending 候选里那个手牌 id)或 pass=true(不出牌)");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.UseCard, dict);
        }

        private McpToolResult AskBattle(JsonElement args)
        {
            if (!Has(args, "accept")) return McpToolResult.Error("缺少 accept(true=接受战斗 / false=不打)");
            var dict = new Dictionary<string, object> { { "accept", Bool(args, "accept", true) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.AskBattle, dict);
        }

        private McpToolResult BattleChoice(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "dodge", Bool(args, "dodge", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.BattleChoice, dict);
        }

        private McpToolResult StopOrContinue(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "stop", Bool(args, "stop", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.StopOrContinue, dict);
        }

        private McpToolResult PursueMonster(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Bool(args, "pass", false)) dict["pass"] = true;
            else if (Has(args, "monsterId")) dict["monsterId"] = Long(args, "monsterId", 0);
            else return McpToolResult.Error("需要 monsterId(取 pending 候选的 LongId)或 pass=true(不追)");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.PursueMonster, dict);
        }

        private McpToolResult VendorBuyCard(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "buy", Bool(args, "buy", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.VendorBuyCard, dict);
        }

        private McpToolResult SelectPoint(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "point", Int(args, "point", 1) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectPoint, dict);
        }

        private McpToolResult ReviveTeammate(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "revive", Bool(args, "revive", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.ReviveTeammate, dict);
        }

        private McpToolResult SelectMechanism(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "select", Bool(args, "select", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectMechanism, dict);
        }

        /// <summary>医院(5093): 唯一合法上行, 没有可选参数(所以不传布尔值, 免得给 agent 错觉)。</summary>
        private McpToolResult HospitalCheck(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.HospitalCheck, dict);
        }

        private McpToolResult BatteryPick(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Bool(args, "leave", false) || Bool(args, "exit", false)) dict["leave"] = true;
            else if (Has(args, "targetIds")) dict["targetIds"] = LongList(args, "targetIds").ToArray();
            else if (Has(args, "targetId")) dict["targetIds"] = new long[] { Long(args, "targetId", 0) };
            else return McpToolResult.Error("需要 targetIds(1..TargetNum 个英雄 id, 取 pending 候选的 LongId)或 leave=true(离开)");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.BatteryPick, dict);
        }

        /// <summary>占卜(5069): 不传参数 = index 0(与客户端超时的选择一致)。</summary>
        private McpToolResult DivinationPick(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "divinationId")) dict["divinationId"] = Int(args, "divinationId", 0);
            else if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.DivinationPick, dict);
        }

        /// <summary>赌场押注(5081): 必须明确选边(要花星币), 不给默认值。</summary>
        private McpToolResult GambleGuess(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "guessCode")) dict["guessCode"] = Int(args, "guessCode", 0);
            else if (Has(args, "guess")) dict["guess"] = String(args, "guess");
            else return McpToolResult.Error("需要 guessCode(1=奇数, 2=偶数)或 guess(\"odd\"/\"even\") —— 要花星币, 不替你默认");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.GambleGuess, dict);
        }

        /// <summary>赌场掷骰(5083): 唯一合法上行, 没有可选参数。</summary>
        private McpToolResult GambleDice(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.GambleDice, dict);
        }

        /// <summary>抽奖选号(5041): 不传 numbers = 让桥接按客户端超时的口径补满。</summary>
        private McpToolResult LotteryPick(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "numbers")) dict["numbers"] = IntList(args, "numbers").ToArray();
            else if (Has(args, "vals")) dict["numbers"] = IntList(args, "vals").ToArray();
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.LotteryPick, dict);
        }

        private McpToolResult PursuePlayer(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Bool(args, "stay", false) || Bool(args, "pass", false)) dict["stay"] = true;
            else if (Has(args, "playerId")) dict["playerId"] = Long(args, "playerId", 0);
            else if (Has(args, "targetId")) dict["playerId"] = Long(args, "targetId", 0);
            else return McpToolResult.Error("需要 playerId(取 pending 候选的 LongId)或 stay=true(不追)");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.PursuePlayer, dict);
        }

        private McpToolResult AssistVoteSelect(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "side")) dict["side"] = String(args, "side");
            else if (Has(args, "monsterId")) dict["monsterId"] = Int(args, "monsterId", 0);
            else return McpToolResult.Error("需要 side(left/right/center)或 monsterId(取 pending 候选)");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.AssistVoteSelect, dict);
        }

        /// <summary>助力投票确认(5309 第二步): 没有可选参数(超时发的也是它)。</summary>
        private McpToolResult AssistVoteSure(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.AssistVoteSure, dict);
        }

        private McpToolResult UseEffectCard(JsonElement args)
        {
            var dict = CardArgs(args);
            if (dict == null) return McpToolResult.Error("需要 cardId 或 cardGuid");
            if (Has(args, "targetIds")) dict["targetIds"] = IntList(args, "targetIds");
            if (Has(args, "landIds")) dict["landIds"] = IntList(args, "landIds");
            if (Has(args, "effectIndex")) dict["effectIndex"] = Int(args, "effectIndex", 0);
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.UseEffectCard, dict);
        }

        private McpToolResult UseQuickCard(JsonElement args)
        {
            var dict = CardArgs(args);
            if (dict == null) return McpToolResult.Error("需要 cardId 或 cardGuid");
            if (!Has(args, "targetId")) return McpToolResult.Error("缺少 targetId(被跟的玩家 id)");
            dict["targetId"] = Long(args, "targetId", 0);
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.UseQuickCard, dict);
        }

        private McpToolResult AbandonCard(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "cardIds")) dict["cardIds"] = IntList(args, "cardIds");
            else if (Has(args, "cardId")) dict["cardId"] = Int(args, "cardId", 0);
            else return McpToolResult.Error("需要 cardIds 或 cardId");
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.AbandonCard, dict);
        }

        private McpToolResult SelectRelic(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (Has(args, "relicIds")) dict["relicIds"] = IntList(args, "relicIds");
            if (Has(args, "relicId")) dict["relicId"] = Int(args, "relicId", 0);
            bool reroll = Bool(args, "reroll", false);
            if (reroll) dict["reroll"] = true;
            // 重摇不带 index(客户端也只填 Info+IsReroll); 其余情况默认选第 0 个
            if (dict.Count == 0) dict["index"] = 0;
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectRelic, dict);
        }

        private McpToolResult SelectEvent(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (Has(args, "eventId")) dict["eventId"] = Int(args, "eventId", 0);
            if (dict.Count == 0) dict["index"] = 0; // 与游戏一致: 不选=第 0 项
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectEvent, dict);
        }

        private McpToolResult SelectRewardCard(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (Has(args, "cardIds")) dict["cardIds"] = IntList(args, "cardIds");
            if (dict.Count == 0) dict["index"] = 0;
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectRewardCard, dict);
        }

        private McpToolResult ShopBuy(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "indexes")) dict["indexes"] = IntList(args, "indexes");
            else if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.ShopBuy, dict);
        }

        private McpToolResult AtmTransfer(JsonElement args)
        {
            if (!Has(args, "targetId")) return McpToolResult.Error("缺少 targetId(收款的队友 playerId)");
            var dict = new Dictionary<string, object> { { "targetId", Long(args, "targetId", 0) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.AtmTransfer, dict);
        }

        private McpToolResult BuyRelic(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "confirm", Bool(args, "confirm", true) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.BuyRelic, dict);
        }

        private McpToolResult BuyPlant(JsonElement args)
        {
            var dict = new Dictionary<string, object> { { "buy", Bool(args, "buy", false) } };
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.BuyPlant, dict);
        }

        private McpToolResult SelectPlantCard(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (Has(args, "cardId")) dict["cardId"] = Int(args, "cardId", 0);
            if (dict.Count == 0) dict["index"] = 0;
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectPlantCard, dict);
        }

        private McpToolResult SelectCard(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (Has(args, "cardId")) dict["cardId"] = Int(args, "cardId", 0);
            if (dict.Count == 0) dict["index"] = 0;
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.SelectCard, dict);
        }

        private McpToolResult RelicContendSelect(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "relicId")) dict["relicId"] = Int(args, "relicId", 0);
            if (Has(args, "index")) dict["index"] = Int(args, "index", 0);
            if (dict.Count == 0) dict["index"] = 0;
            return Send(AgentBridgeLayout.Tool.RelicContendSelect, dict);
        }

        private McpToolResult RelicContendConfirm(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            PutSn(args, dict);
            return Send(AgentBridgeLayout.Tool.RelicContendConfirm, dict);
        }

        private McpToolResult Speed(JsonElement args)        {
            if (!Has(args, "speed")) return McpToolResult.Error("缺少 speed(倍率 1.0-100)");
            var dict = new Dictionary<string, object> { { "speed", Double(args, "speed", 1.0) } };
            return Send(AgentBridgeLayout.Tool.Speed, dict, 8000);
        }

        // ============================== 开关工具 ==============================

        private McpToolResult Control(JsonElement args)
        {
            bool? enable = Has(args, "enableActions") ? Bool(args, "enableActions", true) : (bool?)null;
            bool? dry = Has(args, "dryRun") ? Bool(args, "dryRun", false) : (bool?)null;
            bool? pause = Has(args, "pause") ? Bool(args, "pause", false) : (bool?)null;
            string reason = String(args, "reason") ?? "agent 请求";

            string json = _client.WriteControl(enable, pause, dry, reason, "mcp");
            var sb = new StringBuilder();
            sb.AppendLine("已写入 control.json(游戏侧 ~500ms 内生效):");
            sb.AppendLine(json);
            if (pause == true) sb.AppendLine("⚠ 急停已开: 所有动作命令都会被拒绝, 只读工具仍可用(用 aptmcp_resume 恢复)。");
            if (enable == false) sb.AppendLine("⚠ 只读模式: 桥接不会再发送任何 C2S。");
            return McpToolResult.Ok(sb.ToString().TrimEnd());
        }

        private McpToolResult EmergencyStop(JsonElement args)
        {
            string reason = String(args, "reason") ?? "agent 主动急停";
            _client.WriteControl(null, true, null, reason, "mcp");
            return McpToolResult.Ok("✅ 已急停(PauseActions=true, 原因: " + reason + ")。所有动作命令立刻停止执行; 用 aptmcp_resume 恢复。");
        }

        private McpToolResult Resume()
        {
            _client.WriteControl(null, false, null, "agent 解除急停", "mcp");
            return McpToolResult.Ok("✅ 已解除急停(PauseActions=false), 动作命令恢复执行。");
        }

        // ============================== 开发态诊断工具 ==============================

        private static readonly HashSet<string> AllowedDevShellCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "status", "mods", "hooks", "env", "paths", "proc", "ls", "get", "set", "reload", "log", "help", "update"
        };

        private McpToolResult DevMods()
        {
            return SendReadOnly(AgentBridgeLayout.Tool.DevMods, null);
        }

        private McpToolResult DevDiagnostics()
        {
            return SendReadOnly(AgentBridgeLayout.Tool.DevDiagnostics, null);
        }

        private McpToolResult DevInspectUi(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "maxDepth")) dict["maxDepth"] = Int(args, "maxDepth", 4);
            if (Has(args, "maxNodes")) dict["maxNodes"] = Int(args, "maxNodes", 200);
            string filter = String(args, "filter");
            if (!string.IsNullOrWhiteSpace(filter)) dict["filter"] = filter;
            return SendReadOnly(AgentBridgeLayout.Tool.DevInspectUi, dict);
        }

        private McpToolResult SendReadOnly(string tool, Dictionary<string, object> args)
        {
            var lv = _client.ReadLiveness();
            if (!lv.Alive)
            {
                return McpToolResult.Error("桥接没有心跳(" + (lv.HeartbeatExists ? FormatAge(lv.AgeMs) + " 未更新" : "没有 bridge.json") +
                                           "), 无法执行游戏内诊断工具 " + tool + "。先用 aptmcp_dev_logs 或 aptmcp_dev_shell 排查。");
            }

            var res = _client.SendCommand(tool, args, _defaultTimeoutMs);
            if (res.Ok) return McpToolResult.Ok(res.Detail ?? "{}");
            return McpToolResult.Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误"));
        }

        private McpToolResult DevLogs(JsonElement args)
        {
            string gameDir = String(args, "gameDir");
            string modFilter = String(args, "mod");
            bool errorsOnly = Bool(args, "errorsOnly", false);
            int limit = Int(args, "limit", 60);
            if (limit < 1) limit = 1;
            if (limit > 500) limit = 500;

            string logsDir = ResolveLogsDir(gameDir);
            if (string.IsNullOrEmpty(logsDir) || !Directory.Exists(logsDir))
            {
                return McpToolResult.Error("找不到加载器日志目录（请传入 gameDir 或设置环境变量 CESIUM_GAME_DIR）");
            }

            string[] prefixes = errorsOnly
                ? new[] { "mod-errors-", "cesium-loader-", "activity-mod-" }
                : new[] { "cesium-loader-", "bootstrap-", "activity-mod-", "mod-errors-" };

            var sb = new StringBuilder();
            sb.AppendLine("日志目录: " + logsDir);
            int matchedFiles = 0;

            foreach (string prefix in prefixes)
            {
                string newest = null;
                DateTime newestTime = DateTime.MinValue;
                foreach (string f in Directory.GetFiles(logsDir, prefix + "*.log"))
                {
                    DateTime t = File.GetLastWriteTimeUtc(f);
                    if (t > newestTime) { newestTime = t; newest = f; }
                }
                if (newest == null) continue;
                matchedFiles++;

                var lines = ReadLogTail(newest, limit, errorsOnly && prefix != "mod-errors-", modFilter);
                sb.AppendLine();
                sb.AppendLine("=== " + Path.GetFileName(newest) + " (" + lines.Count + " 行) ===");
                for (int i = 0; i < lines.Count; i++) sb.AppendLine(lines[i]);
            }

            if (matchedFiles == 0) sb.AppendLine("(目录中没有日志文件)");
            return McpToolResult.Ok(sb.ToString().TrimEnd());
        }

        private McpToolResult DevShell(JsonElement args)
        {
            string command = (String(args, "command") ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(command))
                return McpToolResult.Error("缺少 command 参数");

            int space = command.IndexOfAny(new[] { ' ', '\t' });
            string verb = (space > 0 ? command.Substring(0, space) : command).Trim();
            if (!AllowedDevShellCommands.Contains(verb))
            {
                return McpToolResult.Error("命令 '" + verb + "' 不在 MCP 安全白名单内（允许: status/mods/hooks/env/paths/proc/ls/get/set/reload/log/help/update；禁止 exit/dump/clear/detach）");
            }
            if (string.Equals(verb, "update", StringComparison.OrdinalIgnoreCase) &&
                command.IndexOf("open", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return McpToolResult.Error("MCP 不允许执行 'update open'（会拉起外部浏览器）");
            }

            string pipeName = null;
            if (Has(args, "pid"))
            {
                int pid = Int(args, "pid", 0);
                if (pid <= 0) return McpToolResult.Error("pid 必须为正整数");
                pipeName = "cesium-shell-" + pid;
            }
            else
            {
                try
                {
                    foreach (string full in Directory.GetFiles(@"\\.\pipe\", "cesium-shell-*"))
                    {
                        string name = Path.GetFileName(full);
                        if (!string.IsNullOrEmpty(name)) { pipeName = name; break; }
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(pipeName))
                return McpToolResult.Error("未发现运行中的 CesiumLoader Debug Shell 管道（确认游戏已启动且 debugShell=true）");

            try
            {
                using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None))
                {
                    client.Connect(Math.Min(_defaultTimeoutMs, 4000));
                    if (OperatingSystem.IsWindows())
                    {
                        try { client.ReadMode = PipeTransmissionMode.Message; } catch { }
                    }

                    byte[] req = Encoding.UTF8.GetBytes(command);
                    client.Write(req, 0, req.Length);
                    client.Flush();

                    using (var ms = new MemoryStream())
                    {
                        byte[] buf = new byte[4096];
                        do
                        {
                            int n = client.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                        }
                        while (!client.IsMessageComplete);

                        string raw = Encoding.UTF8.GetString(ms.ToArray());
                        return McpToolResult.Ok(raw);
                    }
                }
            }
            catch (Exception ex)
            {
                return McpToolResult.Error("连接 Debug Shell 管道 " + pipeName + " 失败: " + ex.Message);
            }
        }

        private static string ResolveLogsDir(string gameDir)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(gameDir)) candidates.Add(gameDir.Trim());
            string envGame = Environment.GetEnvironmentVariable("CESIUM_GAME_DIR");
            if (!string.IsNullOrWhiteSpace(envGame)) candidates.Add(envGame.Trim());
            candidates.Add(@"C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXn6CN");
            candidates.Add(@"C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXnINT");

            foreach (string cand in candidates)
            {
                if (!Directory.Exists(cand)) continue;
                if (string.Equals(Path.GetFileName(cand.TrimEnd('\\', '/')), "logs", StringComparison.OrdinalIgnoreCase))
                    return cand;
                string directLogs = Path.Combine(cand, "logs");
                if (Directory.Exists(directLogs)) return directLogs;
                string loaderLogs = Path.Combine(cand, "AstralParty_ModLoader", "logs");
                if (Directory.Exists(loaderLogs)) return loaderLogs;
            }
            return null;
        }

        private static List<string> ReadLogTail(string path, int limit, bool onlyErrWarn, string modFilter)
        {
            var lines = new List<string>();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                {
                    while (!sr.EndOfStream)
                    {
                        string line = sr.ReadLine();
                        if (line == null) break;
                        if (onlyErrWarn && line.IndexOf("[ERR]", StringComparison.OrdinalIgnoreCase) < 0
                                        && line.IndexOf("[WRN]", StringComparison.OrdinalIgnoreCase) < 0
                                        && line.IndexOf("error", StringComparison.OrdinalIgnoreCase) < 0
                                        && line.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        if (!string.IsNullOrWhiteSpace(modFilter)
                            && line.IndexOf(modFilter, StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        lines.Add(line);
                    }
                }
            }
            catch { }

            if (lines.Count <= limit) return lines;
            return lines.GetRange(lines.Count - limit, limit);
        }

        // ============================== 公共辅助 ==============================

        private McpToolResult Send(string tool, Dictionary<string, object> args, int timeoutMs = 0)
        {
            var lv = _client.ReadLiveness();
            if (!lv.Alive)
            {
                return McpToolResult.Error("桥接没有心跳(" + (lv.HeartbeatExists ? FormatAge(lv.AgeMs) + " 未更新" : "没有 bridge.json") +
                                           "), 命令没有下发。先 aptmcp_status 排查。");
            }

            var res = _client.SendCommand(tool, args, timeoutMs > 0 ? timeoutMs : _defaultTimeoutMs);
            if (res.Ok) return McpToolResult.Ok("✅ " + (res.Detail ?? "已发送") + "\n(往返 " + res.LatencyMs + "ms)");
            return McpToolResult.Error("❌ " + (res.Code ?? "failed") + ": " + (res.Error ?? "未知错误") +
                                       (res.TimedOut ? "\n提示: 游戏没开 / 桥接 mod 未加载 / 命令被跳过。" : ""));
        }

        private static Dictionary<string, object> CardArgs(JsonElement args)
        {
            var dict = new Dictionary<string, object>();
            if (Has(args, "cardId")) dict["cardId"] = Int(args, "cardId", 0);
            else if (Has(args, "cardGuid")) dict["cardGuid"] = Int(args, "cardGuid", 0);
            else if (Has(args, "cardIds"))
            {
                var list = IntList(args, "cardIds");
                if (list.Count == 0) return null;
                dict["cardId"] = list[0];
            }
            else return null;
            return dict;
        }

        private static void PutSn(JsonElement args, Dictionary<string, object> dict)
        {
            if (Has(args, "sn"))
            {
                long sn = Long(args, "sn", 0);
                if (sn > 0) dict["sn"] = sn;
            }
        }

        private string DescribePending()
        {
            var sig = ReadPendingSignature();
            if (sig == null || IsNoPending(sig.Kind)) return "待响应窗口: 无";
            return "待响应窗口: " + sig.Kind + " (sn=" + sig.Sn + (sig.Actionable ? ", 可直接应答" : ", 暂不可应答") + ")";
        }

        /// <summary>
        /// <c>Pending.Kind</c> 是否为"没有窗口"。
        ///
        /// 真机契约(2026-10-01 从真实 state.json 抄下来): 桥接状态模型里**没有枚举**,
        /// <c>Kind</c> 是 <c>AgentPendingKind</c> 里的小写 camelCase 字符串常量
        /// (<c>none</c>/<c>move</c>/<c>selectRelic</c>…), 游戏侧 <c>CesiumJson</c> 原样写出。
        ///
        /// 这里仍按 <c>OrdinalIgnoreCase</c> 比较, 是**防御**: 早先按 Ordinal 比 <c>"none"</c>,
        /// 只要哪一侧把大小写改了(或夹具照着别处的 camelCase/PascalCase 写), "当前没有窗口"就会被
        /// 当成一个名叫 <c>None</c> 的真窗口报给 agent(sn=0、没有任何候选), agent 会白白空转——
        /// 这类错法不抛异常, 只是行为诡异, 所以固定成忽略大小写。
        /// </summary>
        private static bool IsNoPending(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return true;
            return string.Equals(kind.Trim(), "none", StringComparison.OrdinalIgnoreCase);
        }

        private sealed class PendingSignature
        {
            public string Kind;
            public long Sn;
            public bool Actionable;
            public long StateSeq;
            public override string ToString() { return Kind + "#" + Sn + "#" + StateSeq; }
        }

        private PendingSignature ReadPendingSignature()
        {
            using (var doc = _client.ReadState())
            {
                if (doc == null) return null;
                if (!AgentBridgeClient.TryGetObject(doc.RootElement, "Pending", out var p)) return null;
                return new PendingSignature
                {
                    Kind = AgentBridgeClient.GetString(p, "Kind"),
                    Sn = AgentBridgeClient.GetLong(p, "Sn"),
                    Actionable = AgentBridgeClient.GetBool(p, "Actionable"),
                    StateSeq = AgentBridgeClient.GetLong(doc.RootElement, "StateSeq")
                };
            }
        }

        private static string DescribeCandidates(JsonElement pending)
        {
            JsonElement arr;
            if (!TryGetArray(pending, "Candidates", out arr)) return null;
            var sb = new StringBuilder();
            sb.AppendLine("候选:");
            int i = 0;
            foreach (var c in arr.EnumerateArray())
            {
                string name = AgentBridgeClient.GetString(c, "Name");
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

        private static string JoinStringArray(JsonElement obj, string name)
        {
            JsonElement arr;
            if (!TryGetArray(obj, name, out arr)) return null;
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

        private static bool Has(JsonElement args, string name)
        {
            if (args.ValueKind != JsonValueKind.Object) return false;
            foreach (var p in args.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) &&
                    p.Value.ValueKind != JsonValueKind.Null) return true;
            }
            return false;
        }

        private static int Int(JsonElement args, string name, int fallback)
        {
            if (args.ValueKind != JsonValueKind.Object) return fallback;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int v)) return v;
                if (p.Value.ValueKind == JsonValueKind.String && int.TryParse(p.Value.GetString(), out int s)) return s;
                return fallback;
            }
            return fallback;
        }

        private static long Long(JsonElement args, string name, long fallback)
        {
            if (args.ValueKind != JsonValueKind.Object) return fallback;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out long v)) return v;
                if (p.Value.ValueKind == JsonValueKind.String && long.TryParse(p.Value.GetString(), out long s)) return s;
                return fallback;
            }
            return fallback;
        }

        private static double Double(JsonElement args, string name, double fallback)
        {
            if (args.ValueKind != JsonValueKind.Object) return fallback;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetDouble(out double v)) return v;
                return fallback;
            }
            return fallback;
        }

        private static bool Bool(JsonElement args, string name, bool fallback)
        {
            if (args.ValueKind != JsonValueKind.Object) return fallback;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind == JsonValueKind.True) return true;
                if (p.Value.ValueKind == JsonValueKind.False) return false;
                return fallback;
            }
            return fallback;
        }

        private static string String(JsonElement args, string name)
        {
            return AgentBridgeClient.GetString(args, name);
        }

        private static List<int> IntList(JsonElement args, string name)
        {
            var list = new List<int>();
            if (args.ValueKind != JsonValueKind.Object) return list;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind != JsonValueKind.Array) return list;
                foreach (var el in p.Value.EnumerateArray())
                {
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)) list.Add(v);
                }
                return list;
            }
            return list;
        }

        private static List<long> LongList(JsonElement args, string name)
        {
            var list = new List<long>();
            if (args.ValueKind != JsonValueKind.Object) return list;
            foreach (var p in args.EnumerateObject())
            {
                if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (p.Value.ValueKind != JsonValueKind.Array) return list;
                foreach (var el in p.Value.EnumerateArray())
                {
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out long v)) list.Add(v);
                }
                return list;
            }
            return list;
        }

        private static string Yes(bool b) { return b ? "是" : "否"; }

        private static string FormatAge(long ageMs)
        {
            if (ageMs < 0) return "未知";
            if (ageMs < 1000) return ageMs + "ms";
            if (ageMs < 60000) return (ageMs / 1000.0).ToString("0.0") + "s";
            return (ageMs / 60000.0).ToString("0.0") + "min";
        }
    }
}
