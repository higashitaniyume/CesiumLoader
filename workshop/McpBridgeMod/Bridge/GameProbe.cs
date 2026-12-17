using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.UserInterface;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UI;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 倒计时 / 棋盘 / 用牌窗口 / 回合归属 / 主动技能 / 模态弹窗的桥接探针。
    /// 全部只在主线程调用；涉及 FairyGUI 与游戏单例的访问均做 hasInstance 保护与 NoInlining 隔离。
    /// </summary>
    internal static class GameProbe
    {
        public static bool Available => GameOperationProbe.IsOperationTimerAvailable;

        public static long RemainingMs(long sn) => GameOperationProbe.GetRemainingMs(sn);

        private static bool _localTimerFieldInit;
        private static FieldInfo _localTimerDictField;

        public static long[] ActiveOperationSns()
        {
            // 直接读取 OperationTimer.timerDict 的 IDictionary.Keys（兼容已安装旧版 SDK 中按 IEnumerable 遍历返回空数组的缺陷）
            try
            {
                if (!_localTimerFieldInit)
                {
                    _localTimerFieldInit = true;
                    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                    _localTimerDictField = typeof(OperationTimer).GetField("timerDict", Flags)
                                           ?? typeof(OperationTimer).GetField("_timerDict", Flags);
                }
                if (_localTimerDictField != null && _localTimerDictField.GetValue(null) is IDictionary idict)
                {
                    var result = new List<long>(idict.Count);
                    foreach (object key in idict.Keys)
                    {
                        if (key is long l && l > 0) result.Add(l);
                        else
                        {
                            try
                            {
                                long parsed = Convert.ToInt64(key);
                                if (parsed > 0) result.Add(parsed);
                            }
                            catch { }
                        }
                    }
                    return result.ToArray();
                }
            }
            catch { }
            return GameOperationProbe.GetActiveOperationSns();
        }

        public static void CancelOperationTimer(long sn) => GameOperationProbe.CancelOperationTimer(sn);

        public static bool TryReadCardWindow(out long cardSn, out int[] usableCards, out bool notMove)
            => GameOperationProbe.TryReadCardWindow(out cardSn, out usableCards, out notMove);

        public static int[] SelfMoveTargets() => GameOperationProbe.GetMovableLandIds();

        public static bool TrySelfFightCards(out int[] cardUids, out int[] costs, out int residueCost, out bool isAttacker)
        {
            cardUids = null;
            costs = null;
            residueCost = -1;
            isAttacker = false;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance &&
                    TrySelfFightCardsCore(out cardUids, out costs, out residueCost, out isAttacker))
                {
                    return true;
                }
            }
            catch { }
            return GameOperationProbe.TryGetFightCards(out cardUids, out costs, out residueCost, out isAttacker);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TrySelfFightCardsCore(out int[] cardUids, out int[] costs, out int residueCost, out bool isAttacker)
        {
            cardUids = null;
            costs = null;
            residueCost = -1;
            isAttacker = false;

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var fight = gm?.fight;
            if (fight == null) return false;

            var attacker = fight.attackData;
            var defender = fight.defendData;
            if (attacker == null || defender == null) return false;

            long self = 0;
            try { self = gm.account.GetPlayerID(); } catch { }
            if (self == 0) return false;

            bool iAmAttacker = attacker.PlayerId == self;
            bool iAmDefender = defender.PlayerId == self;
            if (!iAmAttacker && !iAmDefender) return false;
            isAttacker = iAmAttacker;
            residueCost = iAmAttacker ? attacker.Cost : defender.Cost;

            var hand = Players.MyHandCards();
            if (hand == null) return false;

            var cardActions = gm.card?.cardActions;
            var uids = new List<int>();
            var cs = new List<int>();
            for (int i = 0; i < hand.Count; i++)
            {
                var hc = hand[i];
                if (hc == null || hc.Guid == 0) continue;
                try
                {
                    var cfg = hc.Config;
                    if (cfg == null) continue;
                    // 与原版 UI.FightWindow.GetVailCard() 保持完全一致：攻方 Attack，守方 Defense 或 Dodge
                    bool matched = iAmAttacker
                        ? cfg.EffectType == EffectType.Attack
                        : (cfg.EffectType == EffectType.Defense || cfg.EffectType == EffectType.Dodge);
                    if (!matched) continue;
                }
                catch { continue; }

                int cost = hc.BattleCost;
                try
                {
                    if (cardActions != null && cardActions.TryGetValue(hc.CardId, out var act) && act != null)
                        cost = act.GetCostValue(self, hc);
                }
                catch { }
                if (cost < 0) cost = 0;

                uids.Add(hc.Guid);
                cs.Add(cost);
            }
            cardUids = uids.ToArray();
            costs = cs.ToArray();
            return true;
        }

        public static bool TrySelfPursuitMonsters(out long[] monsterIds)
            => GameOperationProbe.TryGetPursuitMonsters(out monsterIds);

        public static bool TryBatteryTargets(Func<long, bool> isCandidate, out long[] playerIds)
            => GameOperationProbe.TryGetBatteryTargets(isCandidate, out playerIds);

        public static bool TrySelfGambleHall(out bool inHall, out bool canAct)
            => GameOperationProbe.TryGetGambleHallState(out inHall, out canAct);

        public static bool TrySelfLottery(out int numbLimit, out int[] ownedNumbers)
            => GameOperationProbe.TryGetLotteryState(out numbLimit, out ownedNumbers);

        public static bool TrySelfPursuitPlayers(out long[] playerIds)
            => GameOperationProbe.TryGetPursuitPlayers(out playerIds);

        public static bool TrySelfAssistVote(out int rightId, out int leftId, out int centerId)
            => GameOperationProbe.TryGetAssistVoteSlots(out rightId, out leftId, out centerId);

        public static string SelfStandLand() => GameOperationProbe.GetStandLandKind();

        /// <summary>
        /// 返回当前 <c>RoomInfo</c> 对象引用（用于检测断线重连后重建房间实例，及时清理陈旧的 <c>_answeredSn</c>）。
        /// </summary>
        public static object GetCurrentRoomInfoRef()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                return GetCurrentRoomInfoRefCore();
            }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static object GetCurrentRoomInfoRefCore()
        {
            return SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
        }

        /// <summary>
        /// 从客户端 <c>MoveArrowManager.ArrowPool</c> 读取屏幕上正在显示的可点击移动箭头目标地块 ID。
        /// 相比纯拓扑计算，直接读取实时箭头既兼容 <c>ForceDir=true</c>，也能在事件竞态或重连后自愈缺失的 Move 窗口。
        /// </summary>
        public static bool TryReadActiveMoveArrows(out int[] landIds)
        {
            landIds = null;
            try
            {
                if (!SimpleSingletonProvider<MoveArrowManager>.hasInstance) return false;
                return TryReadActiveMoveArrowsCore(out landIds);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadActiveMoveArrowsCore(out int[] landIds)
        {
            landIds = null;
            var mgr = SimpleSingletonProvider<MoveArrowManager>.inst;
            if (mgr == null || !mgr.IsSelectDir()) return false;
            var pool = mgr.ArrowPool;
            if (pool == null || pool.Count == 0) return false;

            var result = new List<int>(pool.Count);
            for (int i = 0; i < pool.Count; i++)
            {
                var arrow = pool[i];
                if (arrow == null || arrow.EndLandId == 0) continue;
                if (!IsArrowGameObjectActive(arrow)) continue;
                if (!result.Contains(arrow.EndLandId))
                    result.Add(arrow.EndLandId);
            }
            if (result.Count < 2) return false;
            landIds = result.ToArray();
            return true;
        }

        private static bool IsArrowGameObjectActive(MoveArrow arrow)
        {
            try { return IsArrowGameObjectActiveCore(arrow); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsArrowGameObjectActiveCore(MoveArrow arrow)
        {
            var go = arrow.gameObject;
            return go != null && go.activeInHierarchy;
        }

        /// <summary>读取 5047 战斗询问的目标(防守方)基础信息（名称、是否怪物、攻防血摘要）。</summary>
        public static bool TryReadAskFightTarget(long targetId, out string targetName, out bool isMonster, out string summary)
        {
            targetName = null;
            isMonster = false;
            summary = null;
            if (targetId == 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadAskFightTargetCore(targetId, out targetName, out isMonster, out summary);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadAskFightTargetCore(long targetId, out string targetName, out bool isMonster, out string summary)
        {
            targetName = null;
            isMonster = false;
            summary = null;

            var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
            var pd = battle?.GetPlayerDataById(targetId);
            if (pd == null) return false;

            isMonster = pd.characterType == CharacterType.Monster;
            if (isMonster)
            {
                int cid = pd.player?.Hero != null ? pd.player.Hero.HeroId : 0;
                int diff = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.Difficulty ?? 0;
                if (cid > 0)
                {
                    try { targetName = CharacterHandle.GetCharacterName(cid, diff, CharacterType.Monster); } catch { }
                    if (string.IsNullOrEmpty(targetName))
                    {
                        try { targetName = CharacterHandle.GetCharacterName(cid); } catch { }
                    }
                }
            }
            if (string.IsNullOrEmpty(targetName) && pd.player != null)
            {
                try { targetName = pd.player.GetNick(); } catch { }
            }

            var prop = pd.Property;
            if (prop != null)
            {
                int hp = prop.HP != null ? prop.HP.Value : 0;
                int maxHp = prop.maxHP;
                int atk = prop.ATK != null ? prop.ATK.Value : 0;
                int def = prop.DEF != null ? prop.DEF.Value : 0;
                bool counter = prop.Counter != null && prop.Counter.Value;
                summary = (isMonster ? "怪物" : "英雄") +
                          " HP=" + hp + "/" + maxHp +
                          " ATK=" + atk +
                          " DEF=" + def +
                          (counter ? " (可反击)" : " (无法反击)");
            }
            return !string.IsNullOrEmpty(targetName) || !string.IsNullOrEmpty(summary);
        }

        /// <summary>读取 5039 战斗防守选择阶段的实时战况（攻方总攻/骰点，我方防御/已出牌数/闪避加成/血量）。</summary>
        public static bool TryReadFightChoiceContext(
            long selfId,
            out int attackerAtk,
            out int attackerPoint,
            out int defenderDef,
            out int defenderCardCount,
            out int defenderDodgeBonus,
            out bool defenderHasDefBonus,
            out int defenderHp,
            out int defenderMaxHp)
        {
            attackerAtk = 0;
            attackerPoint = -1;
            defenderDef = -1;
            defenderCardCount = 0;
            defenderDodgeBonus = 0;
            defenderHasDefBonus = false;
            defenderHp = 0;
            defenderMaxHp = 0;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadFightChoiceContextCore(
                    selfId,
                    out attackerAtk, out attackerPoint,
                    out defenderDef, out defenderCardCount,
                    out defenderDodgeBonus, out defenderHasDefBonus,
                    out defenderHp, out defenderMaxHp);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadFightChoiceContextCore(
            long selfId,
            out int attackerAtk,
            out int attackerPoint,
            out int defenderDef,
            out int defenderCardCount,
            out int defenderDodgeBonus,
            out bool defenderHasDefBonus,
            out int defenderHp,
            out int defenderMaxHp)
        {
            attackerAtk = 0;
            attackerPoint = -1;
            defenderDef = -1;
            defenderCardCount = 0;
            defenderDodgeBonus = 0;
            defenderHasDefBonus = false;
            defenderHp = 0;
            defenderMaxHp = 0;

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var fightData = gm?.fight?.battleFightData;
            if (fightData == null) return false;

            var atkRole = fightData.attackerInfo;
            var defRole = fightData.defenderInfo;
            if (atkRole == null || defRole == null) return false;
            if (selfId != 0 && defRole.PlayerId != 0 && defRole.PlayerId != selfId) return false;

            // 兼容 5038 先于 1007 到达的窗口期：若快照 Point 仍为 0 而 GameEvents.AttackerPoint 已收到正数骰点，补加上骰点。
            int sdkPoint = -1;
            try { sdkPoint = GameEvents.AttackerPoint; } catch { }
            int snapPoint = atkRole.Point;
            if (snapPoint > 0)
            {
                attackerPoint = snapPoint;
                attackerAtk = atkRole.Atk;
            }
            else if (sdkPoint > 0)
            {
                attackerPoint = sdkPoint;
                attackerAtk = atkRole.Atk + sdkPoint;
            }
            else if (sdkPoint == 0)
            {
                // 0 点是有效攻方骰点（如摩西【破绽】压制攻骰为 0）
                attackerPoint = 0;
                attackerAtk = atkRole.Atk;
            }
            else
            {
                attackerPoint = -1;
                attackerAtk = atkRole.Atk;
            }

            defenderDef = defRole.Def != 0 ? defRole.Def : defRole.InitDef;
            if (defRole.MinDef > defenderDef) defenderDef = defRole.MinDef;
            defenderCardCount = defRole.UseCards != null ? defRole.UseCards.Count : 0;
            defenderDodgeBonus = defRole.DodgePoint;
            defenderHasDefBonus = defRole.Def > defRole.InitDef || defRole.MaxDef > defRole.InitDef;

            long defPid = defRole.PlayerId != 0 ? defRole.PlayerId : selfId;
            if (defPid != 0)
            {
                var prop = gm.battle?.GetPlayerDataById(defPid)?.Property;
                if (prop != null)
                {
                    defenderHp = prop.HP != null ? prop.HP.Value : 0;
                    defenderMaxHp = prop.maxHP;
                }
            }
            return true;
        }

        // ============================== 回合归属 / 阶段 / _finishSn ==============================

        /// <summary>
        /// 一次读取完整的回合与行动上下文（主线程调用）。
        /// 结合 <c>BattleLogic.CurPlayerId</c>、<c>ActionLogic.playerAction</c> 与 <c>RoomInfo._finishSn</c>，
        /// 避免将 <c>ActionLogic.DealThrowDice</c>(IsNoOper/IsMoveNow) 残留的旧 <c>throwDiceSn</c> 误判为可投骰。
        /// </summary>
        public static bool TryReadTurnContext(
            long selfId,
            out long curPlayerId,
            out bool isMyTurn,
            out string playerAction,
            out long throwDiceSn,
            out bool throwDiceFinished,
            out long cardSn,
            out bool cardSnFinished,
            out int[] usableCards,
            out bool notMove)
        {
            curPlayerId = 0;
            isMyTurn = false;
            playerAction = "NONE";
            throwDiceSn = 0;
            throwDiceFinished = false;
            cardSn = 0;
            cardSnFinished = false;
            usableCards = null;
            notMove = false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadTurnContextCore(
                    selfId,
                    out curPlayerId, out isMyTurn, out playerAction,
                    out throwDiceSn, out throwDiceFinished,
                    out cardSn, out cardSnFinished,
                    out usableCards, out notMove);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadTurnContextCore(
            long selfId,
            out long curPlayerId,
            out bool isMyTurn,
            out string playerAction,
            out long throwDiceSn,
            out bool throwDiceFinished,
            out long cardSn,
            out bool cardSnFinished,
            out int[] usableCards,
            out bool notMove)
        {
            curPlayerId = 0;
            isMyTurn = false;
            playerAction = "NONE";
            throwDiceSn = 0;
            throwDiceFinished = false;
            cardSn = 0;
            cardSnFinished = false;
            usableCards = null;
            notMove = false;

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            if (gm == null) return false;

            var battle = gm.battle;
            if (battle != null && battle.PlayerDatas != null && battle.PlayerDatas.Count > 0)
            {
                curPlayerId = battle.curPlayerId;
                if (selfId != 0 && curPlayerId != 0)
                    isMyTurn = battle.IsCurrentPlayer(selfId);
            }

            var finishSn = gm.room?.curRoomInfo?._finishSn;

            var action = gm.action;
            if (action != null)
            {
                playerAction = action.playerAction.ToString();
                throwDiceSn = action.throwDiceSn;
                cardSn = action.CardSN;
                notMove = action.NotMove;

                if (finishSn != null)
                {
                    if (throwDiceSn > 0) throwDiceFinished = finishSn.Contains(throwDiceSn);
                    if (cardSn > 0) cardSnFinished = finishSn.Contains(cardSn);
                }

                var usable = action.UsableCards;
                if (usable != null && usable.Count > 0)
                {
                    var list = new List<int>(usable.Count);
                    var e = ((IEnumerable)usable).GetEnumerator();
                    while (e.MoveNext())
                    {
                        try { list.Add(Convert.ToInt32(e.Current)); } catch { }
                    }
                    usableCards = list.ToArray();
                }
            }

            return true;
        }

        /// <summary>检查某个操作序列号是否已被客户端登记进 <c>RoomInfo._finishSn</c>。</summary>
        public static bool IsSnFinished(long sn)
        {
            if (sn <= 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return IsSnFinishedCore(sn);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsSnFinishedCore(long sn)
        {
            var finishSn = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?._finishSn;
            return finishSn != null && finishSn.Contains(sn);
        }

        /// <summary>
        /// 主动清理已由桥接发出的 <c>ActionLogic.CardSN</c> / <c>throwDiceSn</c>。
        /// 战役/教学等无倒计时模式不会触发 <c>OperationTimer.onCancel</c>，主动清零可防止重复发送旧 sn 触发 11018。
        /// </summary>
        public static void ClearConsumedActionSn(long sn)
        {
            if (sn <= 0) return;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                ClearConsumedActionSnCore(sn);
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ClearConsumedActionSnCore(long sn)
        {
            var action = SimpleSingletonProvider<GameLogicManager>.inst?.action;
            if (action == null) return;
            if (action.throwDiceSn == sn)
            {
                action.throwDiceSn = 0L;
                if (action.playerAction == PlayerActionEnum.MOVE)
                    action.playerAction = PlayerActionEnum.NONE;
            }
            if (action.CardSN == sn)
            {
                action.CardSN = 0L;
                if (action.playerAction == PlayerActionEnum.CARD)
                    action.playerAction = PlayerActionEnum.NONE;
            }
        }

        // ============================== 手牌类型/战斗费用 & 效果牌出牌次数探针 ==============================

        /// <summary>
        /// 读取单张手牌的卡牌大类、子类型及战斗费用。
        /// 仅战斗牌(攻/守/闪避)返回战斗费用；效果牌等非战斗牌返回 <c>battleCost = null</c>（避免误报为 0 费）。
        /// </summary>
        public static bool TryReadHandCardMeta(
            long selfId,
            HandCardData card,
            out string cardType,
            out string effectType,
            out int? battleCost)
        {
            cardType = null;
            effectType = null;
            battleCost = null;
            if (card == null) return false;
            try
            {
                return TryReadHandCardMetaCore(selfId, card, out cardType, out effectType, out battleCost);
            }
            catch
            {
                try { battleCost = CardCostRules.ResolveBattleCost(null, null, card.BattleCost, null); } catch { battleCost = null; }
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadHandCardMetaCore(
            long selfId,
            HandCardData card,
            out string cardType,
            out string effectType,
            out int? battleCost)
        {
            cardType = null;
            effectType = null;
            battleCost = null;

            int? configCost = null;
            try
            {
                var cfg = card.Config;
                if (cfg != null)
                {
                    if (cfg.CardType != CardType.None) cardType = cfg.CardType.ToString();
                    if (cfg.EffectType != EffectType.None) effectType = cfg.EffectType.ToString();
                    configCost = cfg.Cost;
                }
            }
            catch { }

            int rawCost = -1;
            try { rawCost = card.BattleCost; } catch { }

            if (CardCostRules.IsBattleCard(cardType, effectType) &&
                selfId != 0 &&
                SimpleSingletonProvider<GameLogicManager>.hasInstance)
            {
                try
                {
                    var actions = SimpleSingletonProvider<GameLogicManager>.inst?.card?.cardActions;
                    if (actions != null && actions.TryGetValue(card.CardId, out var act) && act != null)
                        rawCost = act.GetCostValue(selfId, card);
                }
                catch { }
            }

            battleCost = CardCostRules.ResolveBattleCost(cardType, effectType, rawCost, configCost);
            return !string.IsNullOrEmpty(cardType) || !string.IsNullOrEmpty(effectType);
        }

        /// <summary>读取我方本回合效果牌出牌次数限制（已用 / 上限 / 剩余）。</summary>
        public static bool TryReadEffectCardQuota(long selfId, out AgentEffectCardQuota quota)
        {
            quota = null;
            if (selfId == 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadEffectCardQuotaCore(selfId, out quota);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadEffectCardQuotaCore(long selfId, out AgentEffectCardQuota quota)
        {
            quota = null;
            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var prop = gm?.battle?.GetPlayerDataById(selfId)?.Property;
            if (prop == null) return false;

            int used = prop.cardUseTimes != null ? prop.cardUseTimes.Value : 0;
            int max = prop.CardMaxVailUseCount != null ? prop.CardMaxVailUseCount.Value : 0;
            if (used < 0) used = 0;
            if (max < 0) max = 0;

            quota = new AgentEffectCardQuota
            {
                Used = used,
                Max = max,
                Remaining = Math.Max(0, max - used)
            };
            return true;
        }

        // ============================== 主动技能探针 ==============================

        /// <summary>读取我方角色当前主动技能 ID、名称、冷却与 <c>Skill.SkillUsable(selfId)</c>。</summary>
        public static bool TryReadActiveSkill(long selfId, out AgentSkillState skillState)
        {
            skillState = null;
            if (selfId == 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryReadActiveSkillCore(selfId, out skillState);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadActiveSkillCore(long selfId, out AgentSkillState skillState)
        {
            skillState = null;
            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var pd = gm?.battle?.GetPlayerDataById(selfId);
            var ch = pd?.CharacterInst;
            var skill = ch?.skill;
            if (ch == null || skill == null) return false;

            int skillId = skill.skillId;
            if (skillId <= 0 && skill.skillConfig != null) skillId = skill.skillConfig.Id;
            if (skillId <= 0) return false;

            int cd = 0;
            try { cd = pd.Property != null && pd.Property.activeSkillCD != null ? pd.Property.activeSkillCD.Value : 0; }
            catch { }

            bool notUseSkill = ch.ServerSkillNotVailStatus;
            bool usable = false;
            try { usable = skill.SkillUsable(selfId); } catch { }

            string name = null;
            try { name = Names.Skill(skillId, withId: false); } catch { }

            string desc = null;
            try { desc = GameDescriptionProbe.ResolveSkillDescription(skillId, isMonster: false); } catch { }

            skillState = new AgentSkillState
            {
                SkillId = skillId,
                Name = name,
                Description = desc,
                Cooldown = cd,
                Usable = usable,
                NotUseSkill = notUseSkill
            };
            return true;
        }

        // ============================== 模态提示弹窗探针与关闭 ==============================

        /// <summary>
        /// 检测当前是否有正在显示的通用模态弹窗(<c>UI.MessageBoxWindow</c>，例如 <c>11018</c> 报错窗)。
        /// 直接扫描已挂载到 <c>GRoot</c> 的子窗口，绝不懒加载新建 <c>MessageBoxWindow</c> 或 <c>GRoot</c>。
        /// </summary>
        public static bool TryReadMessageBox(out AgentDialogState dialog)
        {
            dialog = null;
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
                return TryReadMessageBoxCore(out dialog);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadMessageBoxCore(out AgentDialogState dialog)
        {
            dialog = null;
            var mb = FindShowingMessageBoxCore();
            if (mb == null) return false;

            var win = mb.contentPane as UIMessageBoxWindow;
            var bottom = win != null ? win.bottom as UICom_PopUpWindow_Bottom : null;
            int modeIndex = bottom != null && bottom.btnsState != null ? bottom.btnsState.selectedIndex : 2;
            bool isOkCancel = modeIndex == 1;

            dialog = new AgentDialogState
            {
                Title = bottom != null ? (bottom.title ?? string.Empty) : string.Empty,
                Content = win != null && win.content != null ? (win.content.text ?? string.Empty) : string.Empty,
                Mode = isOkCancel ? "okCancel" : "ok",
                OkText = bottom != null
                    ? (isOkCancel ? (bottom.btn_Sure != null ? bottom.btn_Sure.text : null)
                                  : (bottom.btn_Sure_Only != null ? bottom.btn_Sure_Only.text : null))
                    : null,
                CancelText = isOkCancel && bottom != null && bottom.btn_Cancel != null ? bottom.btn_Cancel.text : null,
                HasCloseButton = bottom != null && bottom.closeButton != null && bottom.closeButton.visible
            };
            return true;
        }

        /// <summary>
        /// 关闭/确认当前正在显示的 <c>UI.MessageBoxWindow</c>（必须在主线程调用）。
        /// 通过直接触发对应按钮的 <c>onClick.Call()</c>，完整执行原版 <c>OnClickOk</c>/<c>OnClickCancel</c>
        /// 及其挂载的回调（例如 11018 的 <c>ReconnectNet</c> 重连恢复同步与 <c>ResumeFocus</c>）。
        /// </summary>
        public static bool TryDismissMessageBox(string action, out string detail, out string error)
        {
            detail = null;
            error = null;
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    error = "UIManager 尚未就绪";
                    return false;
                }
                return TryDismissMessageBoxCore(action, out detail, out error);
            }
            catch (Exception e)
            {
                error = e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryDismissMessageBoxCore(string action, out string detail, out string error)
        {
            detail = null;
            error = null;

            var mb = FindShowingMessageBoxCore();
            if (mb == null)
            {
                error = "当前没有打开的提示弹窗 (MessageBoxWindow 未显示)";
                return false;
            }

            var win = mb.contentPane as UIMessageBoxWindow;
            var bottom = win != null ? win.bottom as UICom_PopUpWindow_Bottom : null;
            if (bottom == null)
            {
                error = "弹窗内容尚未初始化完成，请稍后重试";
                return false;
            }

            string title = bottom.title ?? string.Empty;
            string content = win.content != null ? (win.content.text ?? string.Empty) : string.Empty;
            int modeIndex = bottom.btnsState != null ? bottom.btnsState.selectedIndex : 2;
            bool isOkCancel = modeIndex == 1;
            string act = string.IsNullOrEmpty(action) ? "ok" : action.Trim().ToLowerInvariant();

            if (act == "cancel" || act == "close")
            {
                if (isOkCancel && bottom.btn_Cancel != null)
                {
                    bottom.btn_Cancel.onClick.Call();
                    detail = "已点击弹窗取消按钮 (标题=" + title + ", 内容=" + content.Replace("\n", " ") + ")";
                    return true;
                }
                if (bottom.closeButton != null && bottom.closeButton.visible)
                {
                    bottom.closeButton.onClick.Call();
                    detail = "已点击弹窗右上角关闭按钮 (标题=" + title + ", 内容=" + content.Replace("\n", " ") + ")";
                    return true;
                }
                error = "当前弹窗为单按钮确认窗(无取消/关闭按钮)，请使用 action=\"ok\"";
                return false;
            }

            if (act == "ok" || act == "confirm" || act == "sure")
            {
                GButton btn = isOkCancel ? bottom.btn_Sure : bottom.btn_Sure_Only;
                if (btn == null) btn = bottom.btn_Sure_Only ?? bottom.btn_Sure;
                if (btn == null)
                {
                    error = "找不到弹窗确定按钮";
                    return false;
                }
                btn.onClick.Call();
                detail = "已点击弹窗确定按钮 (标题=" + title + ", 内容=" + content.Replace("\n", " ") + ")";
                return true;
            }

            error = "无效的 action=\"" + action + "\"，仅支持 ok / cancel";
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MessageBoxWindow FindShowingMessageBoxCore()
        {
            var root = FairyGuiHelper.GetRoot();
            if (root == null) return null;
            int count = root.numChildren;
            for (int i = count - 1; i >= 0; i--)
            {
                var child = root.GetChildAt(i);
                var mb = child as MessageBoxWindow;
                if (mb != null && mb.isShowing)
                    return mb;
            }
            return null;
        }
    }
}
