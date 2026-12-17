using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Shared;

namespace AstralParty.Toys.MCP.Mod.Mcp
{
    /// <summary>单个 MCP 工具的参数定义（用于构造 JSON Schema）。</summary>
    internal sealed class McpParamDef
    {
        public readonly string Name;
        public readonly string Type;
        public readonly string ItemType;
        public readonly string Description;

        public McpParamDef(string name, string type, string description, string itemType = null)
        {
            Name = name;
            Type = type;
            Description = description;
            ItemType = itemType;
        }
    }

    /// <summary>单个 MCP 工具的声明式元数据。</summary>
    internal sealed class McpToolDef
    {
        public readonly string Name;
        public readonly string Title;
        public readonly string Description;
        public readonly bool ReadOnlyHint;
        public readonly bool DestructiveHint;
        public readonly bool IdempotentHint;
        public readonly bool OpenWorldHint;
        public readonly McpParamDef[] Params;

        public McpToolDef(
            string name,
            string title,
            string description,
            bool readOnly,
            bool destructive,
            params McpParamDef[] parameters)
        {
            Name = name;
            Title = title;
            Description = description;
            ReadOnlyHint = readOnly;
            DestructiveHint = destructive;
            IdempotentHint = false;
            OpenWorldHint = true;
            Params = parameters ?? new McpParamDef[0];
        }

        /// <summary>转为 MCP <c>tools/list</c> 规范要求的字典结构。</summary>
        public Dictionary<string, object> ToProtocolObject()
        {
            var props = new Dictionary<string, object>(StringComparer.Ordinal);
            for (int i = 0; i < Params.Length; i++)
            {
                var p = Params[i];
                var schema = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "type", p.Type },
                    { "description", p.Description }
                };
                if (!string.IsNullOrEmpty(p.ItemType))
                {
                    schema["items"] = new Dictionary<string, object>(StringComparer.Ordinal)
                    {
                        { "type", p.ItemType }
                    };
                }
                props[p.Name] = schema;
            }

            var inputSchema = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "type", "object" },
                { "properties", props }
            };

            var annotations = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "title", Title },
                { "readOnlyHint", ReadOnlyHint },
                { "destructiveHint", DestructiveHint },
                { "idempotentHint", IdempotentHint },
                { "openWorldHint", OpenWorldHint }
            };

            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "name", Name },
                { "title", Title },
                { "description", Description },
                { "inputSchema", inputSchema },
                { "annotations", annotations }
            };
        }
    }

    /// <summary>
    /// 游戏内直出 MCP 服务的全部 50 个工具目录（唯一数据源）。
    /// 涵盖 6 个观测/查询工具 + 10 个回合/移动/技能/战斗/手牌/弹窗工具 + 12 个筹码/商店/选卡工具
    /// + 14 个地块事件工具 + 4 个变速/控制开关工具 + 4 个开发态只读诊断工具。
    /// </summary>
    internal static class McpToolCatalog
    {
        public const string ServerName = "astralparty-toys-mcp";
        public const string ServerVersion = "2.2.1";

        public const string ServerInstructions =
            "《吉星派对 / Astral Party》游戏内直出 Streamable HTTP MCP 服务(派对模式, 服务器权威)。\n" +
            "典型循环:\n" +
            "  1) aptmcp_status —— 确认当前场景/房间/开关状态与此刻待响应的窗口摘要;\n" +
            "  2) aptmcp_pending {\"waitMs\":15000} —— 事件驱动长轮询, 若已有待响应窗口/阻塞弹窗会立刻返回，否则等窗口出现;\n" +
            "  3) 看清 pending.kind 后出招:\n" +
            "     - messageBox: aptmcp_dismiss_dialog {\"action\":\"ok\"|\"cancel\"} 关闭/确认阻塞提示弹窗(如 11018 错误窗);\n" +
            "     - cardChoice(5055 主行动): aptmcp_use_effect_card(效果牌无费用，仅受本回合出牌次数限制) / aptmcp_release_skill / aptmcp_throw_dice {}(一步结束出牌并投骰);\n" +
            "     - quickCard(5073 跟牌): aptmcp_use_quick_card {\"cardId\":...,\"targetId\":...} 或 {\"pass\":true};\n" +
            "     - 其它窗口: aptmcp_throw_dice / aptmcp_move / aptmcp_use_card / aptmcp_ask_battle / aptmcp_battle_choice /\n" +
            "       aptmcp_select_relic / aptmcp_select_reward_card / aptmcp_select_event / aptmcp_stop_or_continue /\n" +
            "       aptmcp_pursue_monster / aptmcp_vendor_buy_card / aptmcp_select_point / aptmcp_revive_teammate /\n" +
            "       aptmcp_select_mechanism / aptmcp_hospital_check / aptmcp_battery_pick / aptmcp_divination_pick /\n" +
            "       aptmcp_gamble_guess / aptmcp_gamble_dice / aptmcp_lottery_pick / aptmcp_pursue_player /\n" +
            "       aptmcp_assist_vote_select / aptmcp_assist_vote_sure / aptmcp_shop_buy / aptmcp_buy_relic / aptmcp_atm_transfer …\n" +
            "       (pending.Options 里会列出本窗口可用的操作，候选卡牌/筹码/事件/占卜/怪物已附带效果描述);\n" +
            "  4) 重复 2-3。需要手牌/场上单位技能与怪物描述/Buff 说明时用 aptmcp_state; 需要按 ID 查任意卡牌/技能/怪物/筹码/Buff/事件/占卜说明用 aptmcp_lookup; 想复盘刚发生了什么用 aptmcp_events / aptmcp_actions。\n" +
            "注意:\n" +
            "  - 默认只读(enableActions=false), 仅放行观测、词条查询与开发诊断工具; 如需执行对局动作或关闭弹窗需先由 aptmcp_control 或 config.json 开启;\n" +
            "  - 桥接只发\"和玩家手动点 UI 完全相同\"的 C2S 请求, 不修改内存、不伪造结果, 服务器照常校验;\n" +
            "  - 战斗类窗口都有倒计时(10/20/40 秒), **超时会被服务器按默认值代答** —— 别拖到超时;\n" +
            "  - 要立刻停手用 aptmcp_emergency_stop。";

        private static readonly McpToolDef[] AllTools = BuildTools();
        private static readonly Dictionary<string, McpToolDef> ByName = BuildIndex(AllTools);
        private static readonly List<object> CachedProtocolList = BuildProtocolList(AllTools);

        public static int Count { get { return AllTools.Length; } }

        public static IReadOnlyList<McpToolDef> All { get { return AllTools; } }

        public static List<object> GetProtocolToolList()
        {
            return CachedProtocolList;
        }

        public static bool Contains(string name)
        {
            return !string.IsNullOrEmpty(name) && ByName.ContainsKey(name);
        }

        public static McpToolDef Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            McpToolDef def;
            return ByName.TryGetValue(name, out def) ? def : null;
        }

        private static Dictionary<string, McpToolDef> BuildIndex(McpToolDef[] tools)
        {
            var dict = new Dictionary<string, McpToolDef>(tools.Length, StringComparer.Ordinal);
            for (int i = 0; i < tools.Length; i++) dict[tools[i].Name] = tools[i];
            return dict;
        }

        private static List<object> BuildProtocolList(McpToolDef[] tools)
        {
            var list = new List<object>(tools.Length);
            for (int i = 0; i < tools.Length; i++) list.Add(tools[i].ToProtocolObject());
            return list;
        }

        private static McpParamDef P(string name, string type, string desc, string itemType = null)
        {
            return new McpParamDef(name, type, desc, itemType);
        }

        private static McpParamDef SnParam()
        {
            return P("sn", "integer", "可选: 指定响应哪个 sn(默认用当前待响应 sn)");
        }

        private static McpToolDef Read(string name, string title, string desc, params McpParamDef[] ps)
        {
            return new McpToolDef(name, title, desc, readOnly: true, destructive: false, ps);
        }

        private static McpToolDef Action(string name, string title, string desc, params McpParamDef[] ps)
        {
            return new McpToolDef(name, title, desc, readOnly: false, destructive: true, ps);
        }

        private static McpToolDef Control(string name, string title, string desc, params McpParamDef[] ps)
        {
            return new McpToolDef(name, title, desc, readOnly: false, destructive: false, ps);
        }

        private static McpToolDef[] BuildTools()
        {
            return new[]
            {
                // ==================== 只读观测与词条查询 (6) ====================
                Read("aptmcp_status", "桥接状态",
                    "检查游戏内 MCP 服务运行状态、当前场景/房间/战斗、三个安全开关以及此刻待响应的窗口摘要。**每次接管前先调它**。"),

                Read("aptmcp_state", "完整局面快照",
                    "按需在游戏主线程采集完整局面快照 JSON: 自己(星币/手牌数)、主动技能(含描述与 CD)、全体单位(玩家+怪物: 攻/防/血/星币/机制描述/技能列表及描述/Buff 及描述)、自己的手牌(CardId/Guid/Name/Description/CardType/EffectType；仅战斗牌有 BattleCost，效果牌无费用为 null)、本回合效果牌出牌次数限制(EffectCardQuota)、自己的 buff(含名称与描述)、当前待响应窗口(含候选描述)、最近原始动作。"),

                Read("aptmcp_pending", "等我响应的窗口",
                    "只取\"现在服务器在等我做什么\"(kind/候选及效果描述/技能说明/sn/已等待多久/可用操作), 可带 waitMs 事件驱动长轮询等待窗口出现或变化。轮到你时通常第一步就调它。",
                    P("waitMs", "integer", "非 0 时长轮询等待, 直到窗口出现/变化或超时(毫秒, 上限 60000)")),

                Read("aptmcp_lookup", "查询卡牌/技能/怪物/筹码等描述",
                    "按配置 ID 从游戏本地配置表只读查询名称、属性与效果描述（自动清理富文本并按当前难度展开数值，enableActions=false 时也可用）。适合查阅事件流里出现的未知卡牌/Buff/筹码，或提前查看怪物/角色技能。",
                    P("kind", "string", "查询类型（必填）: card / skill / relic / buff / monster / hero / event / divination"),
                    P("id", "integer", "单个配置 ID（与 ids 二选一）"),
                    P("ids", "array", "批量查询配置 ID 列表（最多 50 个）", "integer"),
                    P("difficulty", "integer", "可选: 指定 PVE 难度（用于怪物属性与技能血量缩放，默认取当前房间难度）")),

                Read("aptmcp_events", "事件流(尾部)",
                    "从内存环形缓冲读取 SDK 强类型事件的最后 N 条(CardUsed/EffectCardUsed/QuickCardUsed/DiceResult/Move/BattleDice/RelicCandidates/RelicSelected/ShopCandidates/RewardCardSelected/HandChanged/RelicsSynced/BattleUpdate/SceneLoaded)。",
                    P("limit", "integer", "返回条数, 默认 40, 上限 500")),

                Read("aptmcp_actions", "原始动作流(尾部)",
                    "从内存环形缓冲读取服务器 1002 推送的原始动作最后 N 条(Id=动作类型, Sn=序列号, PlayerId, Len, Decoded)。事件流没覆盖的信息从这里看。",
                    P("limit", "integer", "返回条数, 默认 40, 上限 500")),

                // ==================== 回合/移动/技能/战斗/手牌/弹窗 (10) ====================
                Action("aptmcp_throw_dice", "投骰子 / 结束出牌进入投骰",
                    "行动回合投骰(与点界面「移动」按钮一致)。若当前处于 5055 主行动阶段(cardChoice)且允许移动，会自动发送结束出牌(CardId=0)触发立刻投骰；在 5021 阶段则发送普通投骰；战斗中(battle=true)发送战斗攻击骰(5037)。",
                    P("battle", "boolean", "true=战斗攻击骰(BattleThrowDice, 5037)"),
                    P("noOper", "boolean", "兼容参数(仅 5021 普通投骰)"),
                    P("moveNow", "boolean", "兼容参数(仅 5021 普通投骰)"),
                    SnParam()),

                Action("aptmcp_move", "移动到目标地块",
                    "投骰后选择移动目标。landId 从 pending(kind=move)的候选里取 —— 候选是客户端按棋盘拓扑算出来的合法落点。",
                    P("landId", "integer", "目标地块 id(取 pending 候选，必填)"),
                    SnParam()),

                Action("aptmcp_use_card", "战斗出牌",
                    "战斗出牌窗口(5035)里出一张手牌, 或不出牌。cardId 取 pending(kind=fightCard)候选里的 id(**就是手牌 Guid**); pass=true 表示这一轮不出牌。",
                    P("cardId", "integer", "要出的手牌 id(取 pending 候选, 就是手牌 Guid)"),
                    P("cardUid", "integer", "同上, 显式给手牌 Guid"),
                    P("cardGuid", "integer", "同上, 手牌 Guid 兼容别名"),
                    P("pass", "boolean", "true=这一轮不出牌(CardUid=0)"),
                    SnParam()),

                Action("aptmcp_ask_battle", "战斗询问: 是否主动发起战斗",
                    "你路过怪物或敌方角色时的战斗询问(5047)：**你是先手攻击方**，AskPlayerId 是路过的被挑战目标(防守方)，询问你是否要主动进攻对方（不是你被攻击）。accept=true 主动发起战斗，false 放过不打并继续移动。注意**超时不答 = 放过不打**。",
                    P("accept", "boolean", "true=主动发起战斗(先手进攻对方), false=放过不打（必填）"),
                    SnParam()),

                Action("aptmcp_battle_choice", "战斗防守选择: 防御或闪避",
                    "作为防守方在攻方投骰后选择防守方式(5039)。dodge=false 选择**防御**（投防御骰，按 当前防御力+已出防御牌加成+防御骰点 减伤）；dodge=true 选择**闪避**（投闪避骰，需严格大于攻方骰点[攻方6点时需=6]才无伤，**闪避失败会无视防御力与防御牌承受全额攻击伤害**）。**超时默认选择防御(dodge=false)**；若 pending 里 noDodge=true 则只能选防御(dodge=false)。",
                    P("dodge", "boolean", "false=防御(投防御骰并结算防御力与防御牌减伤), true=闪避(赌无伤，失败无视防御吃全额伤害)"),
                    SnParam()),

                Action("aptmcp_use_effect_card", "使用棋盘效果牌 / 结束出牌阶段",
                    "在 5055 主行动窗口打出一张棋盘效果牌(可带目标玩家/目标地块/目标建筑/效果项下标)，或传 pass=true 结束出牌进入投骰(CardId=0)。注意：效果牌没有费用，仅受本回合出牌次数限制(见 pending/state 的 EffectCardQuota)。",
                    P("cardId", "integer", "卡牌 ID(传 0 等价于 pass=true)"),
                    P("cardGuid", "integer", "手牌 Guid"),
                    P("cardIds", "array", "卡牌 ID 列表兼容别名(取第一项)", "integer"),
                    P("pass", "boolean", "true=不继续出牌，结束出牌阶段进入投骰(CardId=0)"),
                    P("targetIds", "array", "目标玩家 id 列表", "integer"),
                    P("landIds", "array", "目标地块 id 列表", "integer"),
                    P("buildingIds", "array", "目标建筑 Guid 列表", "integer"),
                    P("effectIndex", "integer", "选择的效果项下标, 默认 0"),
                    SnParam()),

                Action("aptmcp_release_skill", "释放角色主动技能",
                    "在 5055 主行动窗口(cardChoice)释放当前角色的主动技能(UseEffectCardC2S{UseSkill=true})。省略 skillId 时自动读取当前角色主动技能；有目标需求的技能可传 targetIds / landIds / bestowCardIds / targetSummons / dicePoint。",
                    P("skillId", "integer", "可选: 主动技能 ID(省略则自动取当前角色技能)"),
                    P("targetIds", "array", "可选: 目标玩家/怪物 playerId 列表", "integer"),
                    P("landIds", "array", "可选: 目标地块 id 列表", "integer"),
                    P("bestowCardIds", "array", "可选: 赠予/选定手牌 Guid 列表", "integer"),
                    P("targetSummons", "array", "可选: 目标召唤物/地块 Buff Guid 列表", "integer"),
                    P("dicePoint", "integer", "可选: 指定骰子点数(部分角色技能使用)"),
                    SnParam()),

                Action("aptmcp_use_quick_card", "跟牌/快速卡 (或不跟牌)",
                    "在 5073 跟牌窗口(quickCard)用一张快速卡跟别人的牌，或传 pass=true 表示不跟牌直接过(CardId=0, TargetId=0)。",
                    P("cardId", "integer", "卡牌 ID(传 0 等价于 pass=true)"),
                    P("cardGuid", "integer", "手牌 Guid"),
                    P("cardIds", "array", "卡牌 ID 列表兼容别名(取第一项)", "integer"),
                    P("targetId", "integer", "被跟的玩家 id(省略时尝试取 5073 窗口的触发者)"),
                    P("pass", "boolean", "true=不跟牌，直接过"),
                    SnParam()),

                Action("aptmcp_abandon_card", "弃牌",
                    "在 5075 强制弃牌窗口(abandonCard)弃掉一张或多张手牌。",
                    P("cardIds", "array", "要弃掉的卡牌 ID 列表", "integer"),
                    P("cardId", "integer", "要弃掉的单张卡牌 ID"),
                    SnParam()),

                Action("aptmcp_dismiss_dialog", "关闭/确认提示弹窗",
                    "关闭当前阻塞界面的通用模态提示弹窗(UI.MessageBoxWindow, 如「错误命令号——11018 动作不存在于预计表里」)。点击「确定」会完整触发原版回调(例如 11018 会触发断线重连并恢复同步)，避免界面卡住。",
                    P("action", "string", "ok(默认, 点击确定) 或 cancel(点击取消/关闭按钮)")),

                // ==================== 筹码/商店/选卡 (12) ====================
                Action("aptmcp_select_relic", "选择筹码(三选一)",
                    "筹码三选一窗口选一个。只给 index 即可; 也可显式给 relicIds+index 或单个 relicId。reroll=true 是重摇这组候选。",
                    P("index", "integer", "候选下标 0..N-1"),
                    P("relicIds", "array", "候选筹码 id 列表(通常不用给)", "integer"),
                    P("relicId", "integer", "直接指定要选的筹码 id"),
                    P("reroll", "boolean", "true=重摇候选(SelectRelicC2S.IsReroll=true), 与 index 互斥"),
                    SnParam()),

                Action("aptmcp_select_reward_card", "选择奖励卡",
                    "回合结束的奖励卡选择(cmd 5377)。只给 index 即可, 也可显式给 cardIds+index。",
                    P("index", "integer", "候选下标 0..N-1"),
                    P("cardIds", "array", "候选卡牌 id 列表", "integer"),
                    SnParam()),

                Action("aptmcp_select_event", "选择棋盘事件",
                    "棋盘事件弹窗(cmd 5317)从若干事件里选一个。候选见 pending(kind=selectEvent)的 candidates。",
                    P("index", "integer", "候选下标 0..N-1(默认 0)"),
                    P("eventId", "integer", "直接按事件 id 选"),
                    SnParam()),

                Action("aptmcp_shop_buy", "卡牌商店购买/离店",
                    "在商店里买卡或空手离店。indexes 是**槽位下标**(见 pending 的候选序号), 不是卡牌 id; 不传 indexes 就是离店。",
                    P("indexes", "array", "要买的槽位下标列表; 空/不传=离店", "integer"),
                    P("index", "integer", "只买一格时的简写"),
                    SnParam()),

                Action("aptmcp_atm_transfer", "ATM 给队友转星币",
                    "PVE 商店里的 ATM: 转 5 星币给指定队友(AssistPlayer=目标玩家 id)。只能在 PVE 商店窗口内用。",
                    P("targetId", "integer", "收款的队友 playerId（必填）"),
                    SnParam()),

                Action("aptmcp_buy_relic", "筹码地块购买",
                    "筹码地块问你要不要花星币买下这个筹码(cmd 5249)。confirm=true 买(Select=2), false 不买离开(Select=0)。",
                    P("confirm", "boolean", "true=买下, false=放弃离开(默认 true)"),
                    SnParam()),

                Action("aptmcp_vendor_buy_card", "商人买卡",
                    "商人问要不要花 N 星币买下这张卡(5323)。buy=true 买下, false 不买。价格见 pending 的 vendorPrice。",
                    P("buy", "boolean", "true=买下, false=不买(默认)"),
                    SnParam()),

                Action("aptmcp_buy_plant", "建筑商店购买询问",
                    "建筑商店购买询问(5399): 花星币买下或离开。buy=true 买, false 离开(默认 false)。",
                    P("buy", "boolean", "true=买, false=不买离开(默认 false)"),
                    SnParam()),

                Action("aptmcp_select_plant_card", "建筑商店选卡",
                    "建筑商店选卡(5401): 从候选中选一张建筑卡。可传 index 或 cardId。",
                    P("index", "integer", "候选下标 0..N-1"),
                    P("cardId", "integer", "候选卡牌 id"),
                    SnParam()),

                Action("aptmcp_select_card", "通用选卡",
                    "通用选卡窗口(5403): 从卡牌候选中选一张。可传 index 或 cardId。",
                    P("index", "integer", "候选下标 0..N-1"),
                    P("cardId", "integer", "候选卡牌 id"),
                    SnParam()),

                Action("aptmcp_relic_contend_select", "筹码争夺: 选筹码",
                    "筹码争夺(5413)第一步: 选择一个候选筹码(可传 relicId 或 index, 不带 sn, 可反复改选)。选好后需再调 aptmcp_relic_contend_confirm。",
                    P("relicId", "integer", "候选筹码 id"),
                    P("index", "integer", "候选下标 0..N-1")),

                Action("aptmcp_relic_contend_confirm", "筹码争夺: 确认选择",
                    "筹码争夺(5413)第二步: 确认锁定已选筹码。",
                    SnParam()),

                // ==================== 地块事件 (14) ====================
                Action("aptmcp_stop_or_continue", "加油站/出生点: 停留还是继续走",
                    "走到加油站/出生点时服务器问\"停下还是继续走\"(5077)。stop=true 就地停留, false 继续走。",
                    P("stop", "boolean", "true=停留, false=继续走(默认)"),
                    SnParam()),

                Action("aptmcp_pursue_monster", "怪物追击: 追哪只怪",
                    "服务器问要不要追击怪物(5213)。monsterId 取 pending(kind=pursueMonster)候选里的 LongId; pass=true 表示不追击。",
                    P("monsterId", "integer", "要追的怪物 playerId(取 pending 候选的 LongId)"),
                    P("pass", "boolean", "true=不追击"),
                    SnParam()),

                Action("aptmcp_select_point", "控移卡: 选移动点数",
                    "控制移动卡要你选这次用几点移动力(5067)。point 必须落在 1..pending.maxPoint。",
                    P("point", "integer", "用几点移动力(1..pending.MaxPoint), 默认 1"),
                    SnParam()),

                Action("aptmcp_revive_teammate", "复活队友: 救不救",
                    "队友倒下后服务器问要不要花星币复活(5233)。revive=true 复活, false 不复活。",
                    P("revive", "boolean", "true=复活(花星币), false=不复活(默认)"),
                    SnParam()),

                Action("aptmcp_select_mechanism", "机制选择: 启不启动",
                    "地块机制问要不要启动(5259)。select=true 启动, false 不启动。",
                    P("select", "boolean", "true=启动, false=不启动(默认)"),
                    SnParam()),

                Action("aptmcp_hospital_check", "医院: 接受检查",
                    "走到医院时服务器问要不要接受检查(5093)。唯一合法上行。",
                    SnParam()),

                Action("aptmcp_battery_pick", "炮台: 选目标英雄",
                    "炮台地块问要打哪几个英雄(5063)。targetIds 取 pending(kind=batteryTarget)候选里的 LongId, 或 leave=true 直接离开。",
                    P("targetIds", "array", "1..TargetNum 个英雄 playerId(取 pending 候选的 LongId)", "integer"),
                    P("targetId", "integer", "单个英雄 playerId 兼容别名"),
                    P("leave", "boolean", "true=不选目标直接离开"),
                    P("exit", "boolean", "同 leave=true 兼容别名"),
                    SnParam()),

                Action("aptmcp_divination_pick", "占卜: 两张牌选一张",
                    "走到占卜地块要翻一张牌(5069)。用 index(0/1)或 divinationId 选一张。",
                    P("index", "integer", "候选下标(0 或 1, 默认 0)"),
                    P("divinationId", "integer", "占卜卡 id(取 pending 候选)"),
                    SnParam()),

                Action("aptmcp_gamble_guess", "赌场: 押奇数/偶数",
                    "赌场开庄后问押奇数还是偶数(5081)。guessCode 1=奇数 2=偶数(也可写 guess=\"odd\"/\"even\")。",
                    P("guessCode", "integer", "1=奇数, 2=偶数"),
                    P("guess", "string", "odd / even(与 guessCode 等价)"),
                    SnParam()),

                Action("aptmcp_gamble_dice", "赌场: 掷骰",
                    "轮到你掷骰时(5083)。唯一合法上行。",
                    SnParam()),

                Action("aptmcp_lottery_pick", "抽奖: 选号码",
                    "抽奖地块选号码(5041)。从 pending(kind=lotteryPick)候选里选正好 Num 个号码。",
                    P("numbers", "array", "选中的号码(取 pending 候选的数字), 个数必须等于 Num", "integer"),
                    P("vals", "array", "numbers 的兼容别名", "integer"),
                    SnParam()),

                Action("aptmcp_pursue_player", "追击地块: 追哪个敌方英雄",
                    "追击地块问要不要追某个敌方英雄(5033)。playerId 取 pending(kind=pursuePlayer)候选里的 LongId; stay=true 表示不追。",
                    P("playerId", "integer", "要追的敌方英雄 playerId(取 pending 候选的 LongId)"),
                    P("targetId", "integer", "同 playerId 兼容别名"),
                    P("stay", "boolean", "true=不追, 就地停留"),
                    P("pass", "boolean", "同 stay=true 兼容别名"),
                    SnParam()),

                Action("aptmcp_assist_vote_select", "助力投票: 选一路",
                    "助力投票(5309)第一步: 选左/右(中)路。side 取 left/right/center, 或直接给 monsterId。不带 sn 可反复改。",
                    P("side", "string", "left / right / center"),
                    P("monsterId", "integer", "直接给候选里的怪物 id(与 side 等价)"),
                    SnParam()),

                Action("aptmcp_assist_vote_sure", "助力投票: 确认这张票",
                    "助力投票(5309)第二步: 确认锁定投票。",
                    SnParam()),

                // ==================== 变速与安全开关 (4) ====================
                Action("aptmcp_speed", "设置游戏倍速",
                    "通过加载器的变速通道调整游戏时间流速(1.0 - 100)。",
                    P("speed", "number", "倍率, 1.0 - 100（必填）")),

                Control("aptmcp_control", "设置开关(只读/演练/急停)",
                    "实时修改游戏内桥接开关(立即生效): enableActions=false 变只读、dryRun=true 只演练不发包、pause=true 急停。",
                    P("enableActions", "boolean", "true=允许动作, false=只读模式"),
                    P("dryRun", "boolean", "true=只演练记录不真实发包"),
                    P("pause", "boolean", "true=急停, false=取消急停"),
                    P("reason", "string", "修改开关的原因说明")),

                Control("aptmcp_emergency_stop", "急停",
                    "立刻停手: 置 PauseActions=true, 之后所有动作命令都会被拒绝(只读工具仍可用)。",
                    P("reason", "string", "急停原因说明")),

                Control("aptmcp_resume", "解除急停",
                    "解除急停(PauseActions=false), 恢复执行动作命令。"),

                // ==================== 开发态只读诊断 (4) ====================
                Read("aptmcp_dev_mods", "已加载模组快照",
                    "从游戏内 ModRegistry 获取当前已注册模组的 ID、版本、生命周期状态、目录、配置键数量与最近错误（只读，enableActions=false 时也可用）。"),

                Read("aptmcp_dev_diagnostics", "运行时完整诊断快照",
                    "在游戏主线程采集 SdkDiagnostics.DumpJson()（SDK/Unity 版本、IL2CPP/HybridCLR 状态、活动场景根对象、相机与 UiService 状态；只读，enableActions=false 时也可用）。"),

                Read("aptmcp_dev_inspect_ui", "检视当前 FairyGUI 界面树",
                    "在游戏主线程枚举当前 FairyGUI GRoot 打开的窗口/组件树（名称、路径、类型、资源包条目、坐标尺寸、文本预览与当前鼠标悬停节点；只读，enableActions=false 时也可用）。",
                    P("maxDepth", "integer", "最大递归深度(1..12, 默认 4)"),
                    P("maxNodes", "integer", "最大返回节点数(1..1000, 默认 200)"),
                    P("filter", "string", "可选: 按名称/类型/资源 URL 子串过滤")),

                Read("aptmcp_dev_logs", "读取加载器最新会话日志",
                    "读取 AstralParty_ModLoader\\logs\\ 下最近一次启动会话的引导、行为与错误日志尾部（只读，enableActions=false 时也可用）。",
                    P("gameDir", "string", "可选: 游戏目录或 logs 所在目录(默认自动定位当前加载器日志目录)"),
                    P("mod", "string", "可选: 按模组名/标签过滤日志行"),
                    P("errorsOnly", "boolean", "仅返回错误日志与 [ERR]/[WRN] 行"),
                    P("limit", "integer", "每个日志文件最多返回行数(默认 60, 上限 500)"))
            };
        }
    }
}
