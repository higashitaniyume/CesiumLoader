using System.Collections.Generic;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// state.json 的结构(供外部 MCP server 读取)。
    ///
    /// 命名约定: 公有字段名 = JSON 字段名, 与 SDK 的 <c>RuntimeDump</c> 一致
    /// (CesiumJson 直接按字段名写; 外部用 System.Text.Json 大小写不敏感读)。
    /// </summary>
    public sealed class AgentState
    {
        public int Schema;
        public string ModVersion;
        public string SdkVersion;
        public long UpdatedAtMs;
        public string UpdatedAtUtc;

        /// <summary>状态序号, 单调递增。外部靠它判断"是否读到新状态"。</summary>
        public long StateSeq;

        /// <summary>当前 Unity 场景名。</summary>
        public string Scene;

        /// <summary>是否在房间里(能读到玩家/怪物面板)。</summary>
        public bool InRoom;

        /// <summary>是否在战斗中。</summary>
        public bool InBattle;

        /// <summary>当前是否处于我方行动回合(<c>BattleLogic.IsCurrentPlayer(selfId)</c>，而非仅看 throwDiceSn)。</summary>
        public bool IsMyTurn;

        /// <summary>当前行动玩家的 playerId(<c>BattleLogic.CurPlayerId</c>，0 = 未读到/不在战斗)。</summary>
        public long CurPlayerId;

        /// <summary>当前本地行动阶段(<c>ActionLogic.playerAction</c>: NONE / CARD / MOVE)。</summary>
        public string PlayerAction;

        /// <summary>当前是否处于可投骰阶段(5021: throwDiceSn &gt; 0 且 playerAction == MOVE 且未在 _finishSn 中)。</summary>
        public bool CanThrowDice;

        /// <summary>当前活跃的操作序列号(投骰 sn 或出牌/技能 CardSN)。</summary>
        public long CurrentSn;

        /// <summary>本次行动不允许移动(<c>ActionLogic.NotMove</c>)。</summary>
        public bool NotMove;

        /// <summary>我方主动技能状态(CD/是否可用/服务器禁用标志)。</summary>
        public AgentSkillState SelfSkill;

        /// <summary>本回合效果牌出牌次数限制(效果牌没有费用，仅受本回合已用/上限次数限制)。</summary>
        public AgentEffectCardQuota EffectCardQuota;

        /// <summary>当前阻塞界面的通用模态弹窗(MessageBoxWindow, 如 11018 报错弹窗; 无弹窗为 null)。</summary>
        public AgentDialogState Dialog;

        public AgentSelf Self;
        public List<AgentUnit> Units = new List<AgentUnit>();
        public List<AgentCard> Hand = new List<AgentCard>();
        public List<AgentBuff> SelfBuffs = new List<AgentBuff>();

        /// <summary>当前待 agent 做的决策(核心字段: agent 的循环就是"等它变 + 回应它")。</summary>
        public AgentPending Pending = new AgentPending();

        public AgentCounters Counters = new AgentCounters();
        public AgentControl Control = new AgentControl();

        /// <summary>最近若干条原始动作(来自服务器 1002), 用于观测事件系统没覆盖的信息。</summary>
        public List<AgentActionRecord> RecentActions = new List<AgentActionRecord>();
    }

    /// <summary>我方玩家信息。</summary>
    public sealed class AgentSelf
    {
        public long PlayerId;
        public string Nick;
        public int Gold;
        public int HandCount;
    }

    /// <summary>房间里的一个单位(玩家或怪物), 取自 <c>Players.Roster()</c>。</summary>
    public sealed class AgentUnit
    {
        public long Id;
        public string Name;
        /// <summary>角色/怪物配置 id（HeroId / MonsterId；未知为 0）。</summary>
        public int CharacterId;
        /// <summary>角色/怪物配置名（用于区分玩家昵称与所选角色/怪物名）。</summary>
        public string CharacterName;
        public bool IsSelf;
        public bool IsMonster;
        public bool IsBot;
        public int Atk;
        public int Def;
        public int Hp;
        public int MaxHp;
        public int Gold;
        public int HandCount;
        /// <summary>怪物/角色机制说明（来自配置表 MechanismID / BiographyID，已清理富文本）。</summary>
        public string Description;
        /// <summary>该单位的主动/被动/突破技能及描述列表（按当前 PVE 难度解析）。</summary>
        public List<AgentUnitSkill> Skills;
        /// <summary>该单位当前身上的 Buff 及描述列表。</summary>
        public List<AgentBuff> Buffs;
    }

    /// <summary>单位（玩家角色或怪物）的一项技能说明。</summary>
    public sealed class AgentUnitSkill
    {
        public int SkillId;
        public string Name;
        /// <summary>Active / Passive / Talent</summary>
        public string Type;
        public int Cooldown;
        public string Description;
    }

    /// <summary>手牌(只有自己的能看到; 队友手牌被服务器掩码)。</summary>
    public sealed class AgentCard
    {
        /// <summary>手牌唯一 id(战斗用牌走这个)。</summary>
        public int Guid;
        /// <summary>卡牌配置 id。</summary>
        public int CardId;
        public string Name;
        /// <summary>卡牌效果描述（包含当前属性加成替换并已清理富文本标签）。</summary>
        public string Description;
        /// <summary>卡牌大类(Attack / Defend / Effect / Counter / Build 等；未知为 null)。</summary>
        public string CardType;
        /// <summary>卡牌子类型(Attack / Defense / Dodge / Direct / Reply / Quick / Trap / Normal / Choose 等；未知为 null)。</summary>
        public string EffectType;
        public bool IsTemp;
        public int PurifyNum;
        /// <summary>仅战斗牌(攻/守/闪避)有战斗费用(战斗点数)；效果牌等非战斗牌没有费用，固定为 null(仅受本回合出牌次数限制)。</summary>
        public int? BattleCost;
    }

    /// <summary>
    /// 区分战斗牌与效果牌/非战斗牌的费用口径：
    /// 游戏中只有战斗牌(攻/守/闪避)有战斗费用(BattleCost)，效果牌没有费用，仅受本回合出牌次数限制；
    /// 配置表/协议里的默认 0 不能当作效果牌的“0 费”。
    /// </summary>
    public static class CardCostRules
    {
        public static bool IsBattleCard(string cardType, string effectType)
        {
            if (string.Equals(cardType, "Attack", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cardType, "Defend", System.StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(effectType, "Attack", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(effectType, "Defense", System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(effectType, "Dodge", System.StringComparison.OrdinalIgnoreCase))
                return true;
            return false;
        }

        public static int? ResolveBattleCost(string cardType, string effectType, int rawBattleCost, int? configCost)
        {
            bool hasTypeInfo = !string.IsNullOrEmpty(cardType) || !string.IsNullOrEmpty(effectType);
            if (hasTypeInfo)
            {
                if (!IsBattleCard(cardType, effectType))
                    return null;
                if (rawBattleCost >= 0) return rawBattleCost;
                if (configCost.HasValue && configCost.Value >= 0) return configCost.Value;
                return 0;
            }
            // 读不到配置类型时的兜底: 仅正数才视为战斗费用，绝不把未知牌的默认 0 报成 0 费
            return rawBattleCost > 0 ? (int?)rawBattleCost : null;
        }
    }

    /// <summary>本回合效果牌出牌次数限制(效果牌没有费用，仅受本回合出牌次数限制)。</summary>
    public sealed class AgentEffectCardQuota
    {
        /// <summary>本回合已使用效果牌次数(<c>BattleProperty.cardUseTimes</c>)。</summary>
        public int Used;
        /// <summary>本回合效果牌出牌上限(<c>BattleProperty.CardMaxVailUseCount</c>)。</summary>
        public int Max;
        /// <summary>本回合剩余可出效果牌次数(<c>Math.Max(0, Max - Used)</c>)。</summary>
        public int Remaining;
    }

    public sealed class AgentBuff
    {
        public int BuffId;
        public string Name;
        public string Description;
        public int Layers;
        public int KeepRound;
    }

    /// <summary>我方主动技能状态(用于 5055 主行动窗口决策是否释放技能)。</summary>
    public sealed class AgentSkillState
    {
        public int SkillId;
        public string Name;
        public string Description;
        public int Cooldown;
        /// <summary>客户端 <c>Skill.SkillUsable(selfId)</c> 判定结果。</summary>
        public bool Usable;
        /// <summary>5055 服务器下发的 <c>NotUseSkill</c>(<c>Character.ServerSkillNotVailStatus</c>)。</summary>
        public bool NotUseSkill;
    }

    /// <summary>当前正在显示的通用模态提示弹窗(<c>UI.MessageBoxWindow</c>)。</summary>
    public sealed class AgentDialogState
    {
        public string Title;
        public string Content;
        /// <summary>"ok" | "okCancel"</summary>
        public string Mode;
        public string OkText;
        public string CancelText;
        public bool HasCloseButton;
    }

    /// <summary>一个候选项(筹码 / 奖励卡 / 商店卡 / 地块 / 可出的牌 / 怪物)。</summary>
    public sealed class AgentCandidate
    {
        public int Id;
        /// <summary>候选 id 的 64 位版本(怪物/玩家 id 走这个; 其余为 0)。</summary>
        public long LongId;
        public string Name;
        /// <summary>候选项的效果/机制说明（卡牌、筹码、事件、占卜、怪物、英雄等；无说明为 null）。</summary>
        public string Description;
        /// <summary>relic | rewardCard | shopCard | card | land | player | monster | event | divination</summary>
        public string Kind;
        /// <summary>商店卡价格(其他类型为 0)。</summary>
        public int Price;
        /// <summary>仅战斗用牌(fightCard)候选的战斗费用(战斗点数)；效果牌及非战斗候选无费用，固定为 null。</summary>
        public int? Cost;
        /// <summary>商店卡是否已售罄。</summary>
        public bool SoldOut;
        /// <summary>商店卡是否免费(天赋免费格/免费卡位)。</summary>
        public bool Free;
    }

    /// <summary>
    /// 当前待响应窗口。Kind=throwDice 时 Options 给出可用的投骰变体;
    /// Actionable=false 表示桥接目前没有能应答它的工具(缺口会写进 Notes)。
    /// </summary>
    public sealed class AgentPending
    {
        public string Kind = AgentPendingKind.None;
        public bool Actionable;
        public long Sn;
        /// <summary>这个 pending 是从哪来的: sdk(CanThrowDice/UsableCards) | event(候选事件) | action(原始动作流)</summary>
        public string Source;
        public long SinceMs;
        /// <summary>绝对截止时刻(0 = 未知)。</summary>
        public long DeadlineMs;
        /// <summary>剩余毫秒(-1 = 未知)。到点游戏会自己代打(选第一项/空购买离店), 所以别拖。</summary>
        public long RemainingMs = -1;
        public List<AgentCandidate> Candidates = new List<AgentCandidate>();
        /// <summary>5047 战斗询问: 被挑战目标(防守方)的 playerId(AskBattleC2S.AskPlayerId；我方是先手攻击方); 其它窗口为 0。</summary>
        public long AskPlayerId;
        /// <summary>5047 战斗询问: 被挑战目标(防守方)显示名称。</summary>
        public string AskTargetName;
        /// <summary>5047 战斗询问: 被挑战目标(防守方)是否为怪物。</summary>
        public bool AskTargetIsMonster;
        /// <summary>5047 战斗询问: 被挑战目标(防守方)属性与机制摘要。</summary>
        public string AskTargetSummary;
        /// <summary>5039 战斗防守选择: true = 这一击不能闪避(反编译 FightWindow.ChooseActive 里会直接拒绝闪避请求，只能防御)。</summary>
        public bool NoDodge;
        /// <summary>5039 战斗防守选择: 攻方当前总攻击力(含骰点/攻击牌加成；0 = 未读到)。</summary>
        public int FightAttackerAtk;
        /// <summary>5039 战斗防守选择: 攻方已投出的攻击骰点(-1 = 未读到；0..6 均为有效点数)。</summary>
        public int FightAttackerPoint = -1;
        /// <summary>5039 战斗防守选择: 我方当前防御力(含已打出的防御牌加成；-1 = 未读到)。</summary>
        public int FightDefenderDef = -1;
        /// <summary>5039 战斗防守选择: 我方本场已打出的战斗牌张数（含防御牌/闪避牌）。</summary>
        public int FightDefenderCardCount;
        /// <summary>5039 战斗防守选择: 我方当前闪避点数加成（来自闪避牌/被动）。</summary>
        public int FightDefenderDodgeBonus;
        /// <summary>5039 战斗防守选择: 本场是否已通过卡牌获得防御力加成（选防御 dodge=false 才会生效）。</summary>
        public bool FightDefenderHasDefBonus;
        /// <summary>5039 战斗防守选择: 我方当前血量。</summary>
        public int FightDefenderHp;
        /// <summary>5039 战斗防守选择: 我方最大血量。</summary>
        public int FightDefenderMaxHp;
        /// <summary>5035 战斗用牌: 我方剩余战斗点数(超额的牌服务器会拒)。-1 = 未读到。</summary>
        public int ResidueCost = -1;
        /// <summary>5035 战斗用牌: 我在这场战斗里是攻击方(true)还是防守方; 决定哪些手牌可用。only 该窗口有意义。</summary>
        public bool IsAttacker;
        /// <summary>5077 加油站/出生点: 我站在哪种地块上(born/fillingStation/other; 空 = 没读到)。</summary>
        public string Land;
        /// <summary>5323 商人买卡: 要买的卡牌配置 id(客户端窗口其实不展示, 只给 agent 做参考)。</summary>
        public long VendorCardId;
        /// <summary>5323 商人买卡: 卡牌名称。</summary>
        public string VendorCardName;
        /// <summary>5323 商人买卡: 卡牌效果描述。</summary>
        public string VendorCardDescription;
        /// <summary>5323 商人买卡: 价格(星币)。</summary>
        public int VendorPrice;
        /// <summary>5067 控制移动卡选点: 可选点数上限(应答 Point ∈ 1..MaxPoint)。</summary>
        public int MaxPoint;
        /// <summary>5063 炮台选目标: 最多能选几个英雄(应答 TargetIds 的数量 1..TargetNum)。</summary>
        public int TargetNum;
        /// <summary>5063 炮台选目标: 候选英雄 playerId(本地按 characterType==Hero &amp;&amp; CanTargetIds[id] 过滤)。</summary>
        public long[] TargetIds;
        /// <summary>5081/5083 赌场: 客户端这边的按钮可不可点(false = 已死/星币不足, 按钮被置灰, 真人点不动)。</summary>
        public bool GambleCanAct = true;
        /// <summary>5081 赌场押注: 这一注多少星币(纯展示)。</summary>
        public int BetGold;
        /// <summary>当前是否处于我方行动回合(即使暂无待答窗口也能区分“我方结算演出间隙”与“等别的玩家”)。</summary>
        public bool IsMyTurn;
        /// <summary>当前本地行动阶段(NONE / CARD / MOVE)。</summary>
        public string PlayerAction;
        /// <summary>5055 主行动窗口: 当前是否可直接点击移动/投骰(!NotMove)。</summary>
        public bool CanMove;
        /// <summary>5055 主行动窗口: 我方主动技能状态(CD/是否可用)。</summary>
        public AgentSkillState Skill;
        /// <summary>5055 主行动窗口: 本回合效果牌出牌次数限制(效果牌无费用，仅受本回合出牌次数限制)。</summary>
        public AgentEffectCardQuota EffectCardQuota;
        /// <summary>5073 跟牌窗口: 触发跟牌的上家玩家 id。</summary>
        public long QuickPrevPlayerId;
        /// <summary>5073 跟牌窗口: 触发跟牌的卡牌 id。</summary>
        public int QuickPrevCardId;
        /// <summary>5073 跟牌窗口: 触发跟牌的卡牌名称。</summary>
        public string QuickPrevCardName;
        /// <summary>5073 跟牌窗口: 触发跟牌的卡牌效果描述。</summary>
        public string QuickPrevCardDescription;
        /// <summary>阻塞性模态弹窗(Kind=messageBox 时有值)。</summary>
        public AgentDialogState Dialog;
        /// <summary>可用来应答它的工具名(自解释, 让 agent 不必猜)。</summary>
        public List<string> Options = new List<string>();
        public List<string> Notes = new List<string>();
    }

    /// <summary>pending 的种类常量(两边共用字面量)。</summary>
    public static class AgentPendingKind
    {
        public const string None = "none";
        /// <summary>通用模态提示弹窗(UI.MessageBoxWindow, 如 11018 错误提示)。需先关闭/确认以恢复同步或解除遮挡。</summary>
        public const string MessageBox = "messageBox";
        public const string ThrowDice = "throwDice";
        public const string BattleDice = "battleDice";
        public const string SelectRelic = "selectRelic";
        public const string RewardCard = "rewardCard";
        public const string Shop = "shop";
        public const string Move = "move";
        /// <summary>5055 己方回合主行动阶段(可出效果牌 / 放主动技能 / 结束出牌直接投骰移动)。</summary>
        public const string CardChoice = "cardChoice";
        /// <summary>5073 快速卡/跟牌响应窗口(可出快速卡跟牌，或 pass=true 不跟牌)。</summary>
        public const string QuickCard = "quickCard";
        /// <summary>5075 强制弃牌窗口(DealAbandonCard)。</summary>
        public const string AbandonCard = "abandonCard";
        /// <summary>筹码地块: 要不要花星币买这个筹码(5249)。</summary>
        public const string BuyRelic = "buyRelic";
        /// <summary>棋盘事件弹窗: 从若干个事件里选一个(5317, 候选 = SelectEventC2S.Events)。</summary>
        public const string SelectEvent = "selectEvent";
        /// <summary>战斗询问 5047(AskFight): 你路过目标(怪物/敌方角色)，作为先手攻击方决定是否主动发起战斗。超时不答 = 放过不打。</summary>
        public const string AskFight = "askFight";
        /// <summary>战斗准备阶段用牌 5035(ReadyFightUseCard)。候选 = 手牌里 EffectType 匹配我方角色的牌; 超时 = 不出牌。</summary>
        public const string FightCard = "fightCard";
        /// <summary>战斗防守选择 5039(ReadyFightChoice): 防御(dodge=false, 投防御骰+防御力/防牌减伤)或闪避(dodge=true, 成功无伤但失败吃全额伤害)。超时 = 防御。</summary>
        public const string FightChoice = "fightChoice";
        /// <summary>加油站/出生点 5077(StopOrContinue): 停留还是继续走。超时 = 继续走。</summary>
        public const string StopOrContinue = "stopOrContinue";
        /// <summary>怪物追击 5213(MonsterPursuit): 追哪只怪。候选由客户端本地算; 超时 = 不追击。</summary>
        public const string PursueMonster = "pursueMonster";
        /// <summary>商人买卡 5323(VendorBuyCard): 花 N 星币买下这张卡。超时 = 不买。</summary>
        public const string VendorCard = "vendorCard";
        /// <summary>控制移动卡选点 5067(ThrowDiceResult): 用几点移动力(1..MaxPoint)。超时 = 1 点。</summary>
        public const string SelectPoint = "selectPoint";
        /// <summary>复活队友 5233(AskReviveTeammate): 救不救倒下的队友。超时 = 不复活。</summary>
        public const string ReviveTeammate = "reviveTeammate";
        /// <summary>机制选择 5259(SelectMechanism): 启不启动地块机制。超时 = 不启动。</summary>
        public const string SelectMechanism = "selectMechanism";
        /// <summary>医院 5093(TriggerHospital): 接受检查(唯一合法上行)。超时 = 同样发检查。</summary>
        public const string HospitalCheck = "hospitalCheck";
        /// <summary>炮台选目标 5063(LandChoiceTarget, 仅 LandType==11): 选 1..TargetNum 个英雄, 或离开。超时 = 离开。</summary>
        public const string BatteryTarget = "batteryTarget";
        /// <summary>占卜 5069(TriggerDivination): 两张占卜牌选一张(候选 = CanChoiceIds)。超时 = 第 1 张。</summary>
        public const string Divination = "divination";
        /// <summary>赌场押注 5081(StartGamble): GuessCode 1=奇数 2=偶数。超时 = 押奇数。</summary>
        public const string GambleGuess = "gambleGuess";
        /// <summary>赌场掷骰 5083(GambleThrowDic): 唯一合法上行(没有可选参数)。超时 = 也走它。</summary>
        public const string GambleDice = "gambleDice";
        /// <summary>抽奖选号 5041(LotteryChoice): 选 Num 个还没被自己占的号码。超时 = 最小的那几个。</summary>
        public const string LotteryPick = "lotteryPick";
        /// <summary>追击地块 5033(Pursuit, 与 5213 怪物追击不是同一个窗口): 追哪个敌方英雄。超时 = 停留。</summary>
        public const string PursuePlayer = "pursuePlayer";
        /// <summary>助力投票 5309(Vote): 先选左/右(中)路, 再确认。<b>超时 = 直接确认</b>(没选就等于弃票)。</summary>
        public const string AssistVote = "assistVote";
        /// <summary>建筑商店购买 5399(BuyPlant): 花星币购买建筑商店或离开。超时 = 不买。</summary>
        public const string BuyPlant = "buyPlant";
        /// <summary>建筑商店选卡 5401(SelectPlantCard): 从建筑商店候选中选一张。超时 = 第 0 项。</summary>
        public const string SelectPlantCard = "selectPlantCard";
        /// <summary>通用选卡 5403(SelectCard): 从卡牌候选中选一张。</summary>
        public const string SelectCard = "selectCard";
        /// <summary>筹码争夺 5413(RelicContend): 先选筹码(无 sn, 可反复改), 再确认。</summary>
        public const string RelicContend = "relicContend";
    }

    public sealed class AgentCounters
    {
        public long CommandsExecuted;
        public long CommandsRejected;
        public long EventsLogged;
        public long ActionsLogged;
        public long Ticks;
        public long StateWrites;
    }

    /// <summary>当前生效的开关(配置 + control.json 合并后的结果)。</summary>
    public sealed class AgentControl
    {
        public bool EnableActions;
        public bool PauseActions;
        public bool DryRun;
        public long ControlReadAtMs;
        public string ControlSource;
    }

    /// <summary>原始动作流的一条记录。</summary>
    public sealed class AgentActionRecord
    {
        public long AtMs;
        public long Id;
        public long Sn;
        public long PlayerId;
        public bool IsSelf;
        public int Len;
        /// <summary>已知消息类型时给出解码摘要, 否则为空。</summary>
        public string Decoded;
    }
}
