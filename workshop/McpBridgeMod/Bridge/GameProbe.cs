using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.UserInterface;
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

        public static long[] ActiveOperationSns() => GameOperationProbe.GetActiveOperationSns();

        public static void CancelOperationTimer(long sn) => GameOperationProbe.CancelOperationTimer(sn);

        public static bool TryReadCardWindow(out long cardSn, out int[] usableCards, out bool notMove)
            => GameOperationProbe.TryReadCardWindow(out cardSn, out usableCards, out notMove);

        public static int[] SelfMoveTargets() => GameOperationProbe.GetMovableLandIds();

        public static bool TrySelfFightCards(out int[] cardUids, out int[] costs, out int residueCost, out bool isAttacker)
            => GameOperationProbe.TryGetFightCards(out cardUids, out costs, out residueCost, out isAttacker);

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
