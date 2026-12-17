using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Scenes;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 局面观测: 把"游戏里现在是什么情况"采集成本可序列化的 <see cref="AgentState"/>。
    ///
    /// 全部字段都走 SDK 的只读访问器(内部都做了空保护和异常吞噬), 所以这里只负责"组装",
    /// 不在游戏里裸访问 Unity/游戏对象。必须在**主线程**调用。
    /// </summary>
    internal sealed class StateProbe
    {
        private readonly PendingTracker _tracker;
        private object _lastRoomInfoRef;

        /// <summary>我方 playerId(主线程最近一次采集的结果, 供网络线程只读)。</summary>
        public long SelfId { get; private set; }

        public StateProbe(PendingTracker tracker)
        {
            _tracker = tracker;
        }

        /// <summary>采集一次局面。</summary>
        public AgentState Capture(string modVersion, long stateSeq, long now)
        {
            var st = new AgentState();
            st.Schema = AgentBridgeLayout.SchemaVersion;
            st.ModVersion = modVersion;
            st.SdkVersion = SdkVersionText();
            st.UpdatedAtMs = now;
            st.UpdatedAtUtc = AgentBridgeLayout.NowUtcIso();
            st.StateSeq = stateSeq;

            CaptureScene(st);
            CaptureUnits(st);
            CaptureSelf(st);
            CaptureHand(st);
            CaptureBuffs(st);
            if (SelfId != 0) _tracker.SetSelf(SelfId);
            CaptureTurn(st, now);
            return st;
        }

        private void CaptureScene(AgentState st)
        {
            try { st.Scene = SceneService.GetActiveSceneName(); } catch { }
        }

        private void CaptureUnits(AgentState st)
        {
            try
            {
                var roster = Players.Roster();
                if (roster == null) return;
                for (int i = 0; i < roster.Count; i++)
                {
                    var r = roster[i];
                    if (r.Id == 0) continue;
                    var u = new AgentUnit
                    {
                        Id = r.Id,
                        Name = string.IsNullOrEmpty(r.Name) ? (string.IsNullOrEmpty(r.Character) ? null : r.Character) : r.Name,
                        IsSelf = r.IsSelf,
                        IsMonster = r.IsMonster,
                        IsBot = r.IsBot,
                        Atk = r.Atk,
                        Def = r.Def,
                        Hp = r.Hp,
                        MaxHp = r.MaxHp
                    };
                    if (!r.IsMonster)
                    {
                        u.Gold = Players.Gold(r.Id);
                        u.HandCount = Players.HandCount(r.Id);
                    }
                    int charId;
                    string charName;
                    string unitDesc;
                    List<AgentUnitSkill> unitSkills;
                    List<AgentBuff> unitBuffs;
                    if (GameDescriptionProbe.TryReadUnitDetails(r.Id, out charId, out charName, out unitDesc, out unitSkills, out unitBuffs))
                    {
                        u.CharacterId = charId;
                        u.CharacterName = charName;
                        u.Description = unitDesc;
                        u.Skills = unitSkills;
                        u.Buffs = unitBuffs;
                    }
                    st.Units.Add(u);
                    if (r.IsSelf && SelfId == 0) SelfId = r.Id;
                }
                st.InRoom = roster.Count > 0;
            }
            catch { }

            // 战斗中(玩家数据表非空)。Roster 读的是房间, 战斗数据在另一处, 两个都报。
            try { st.InBattle = Players.All().Count > 0; } catch { }
        }

        private void CaptureSelf(AgentState st)
        {
            // 备用路径: 不在房间但在战斗里(BattlePlayerData.player 是 RoomPlayer, id 在 player.Id 上)
            if (SelfId == 0)
            {
                try
                {
                    var all = Players.All();
                    for (int i = 0; i < all.Count; i++)
                    {
                        long pid = 0;
                        try { pid = all[i].player.Id; } catch { }
                        if (pid != 0 && Players.IsSelf(pid)) { SelfId = pid; break; }
                    }
                }
                catch { }
            }

            if (SelfId == 0) return;
            try
            {
                st.Self = new AgentSelf
                {
                    PlayerId = SelfId,
                    Nick = Players.Nick(SelfId),
                    Gold = Players.Gold(SelfId),
                    HandCount = Players.HandCount(SelfId)
                };
            }
            catch { }
        }

        private void CaptureHand(AgentState st)
        {
            try
            {
                var hand = Players.MyHandCards();
                if (hand == null) return;
                for (int i = 0; i < hand.Count; i++)
                {
                    var c = hand[i];
                    if (c == null) continue;
                    string name = null;
                    try { name = Names.Card(c.CardId); } catch { }
                    string desc = GameDescriptionProbe.ResolveCardDescription(SelfId, c.CardId, c);
                    string cardType;
                    string effectType;
                    int? battleCost;
                    GameProbe.TryReadHandCardMeta(SelfId, c, out cardType, out effectType, out battleCost);
                    st.Hand.Add(new AgentCard
                    {
                        Guid = c.Guid,
                        CardId = c.CardId,
                        Name = name,
                        Description = desc,
                        CardType = cardType,
                        EffectType = effectType,
                        IsTemp = c.IsTemp,
                        PurifyNum = c.PurifyNum,
                        BattleCost = battleCost
                    });
                }
            }
            catch { }
        }

        private void CaptureBuffs(AgentState st)
        {
            if (SelfId == 0) return;
            try
            {
                var buffs = Players.BuffsOf(SelfId);
                if (buffs == null) return;
                for (int i = 0; i < buffs.Count; i++)
                {
                    var b = buffs[i];
                    string bName;
                    string bDesc;
                    GameDescriptionProbe.TryResolveBuffInfo(b.BuffId, out bName, out bDesc);
                    st.SelfBuffs.Add(new AgentBuff
                    {
                        BuffId = b.BuffId,
                        Name = bName,
                        Description = bDesc,
                        Layers = b.Layers,
                        KeepRound = b.KeepRound
                    });
                }
            }
            catch { }
        }

        private void CaptureTurn(AgentState st, long now)
        {
            // 断线重连后 OnSyncRoomS2CServerCallBack 会重建 RoomInfo（清空 _finishSn）：
            // 若检测到 RoomInfo 对象引用切换，同步清理 _answeredSn，避免重连重推同 sn 时被旧挡板吞掉。
            object curRoomInfo = GameProbe.GetCurrentRoomInfoRef();
            if (curRoomInfo != null)
            {
                if (_lastRoomInfoRef != null && !ReferenceEquals(curRoomInfo, _lastRoomInfoRef))
                    _tracker.ClearAnsweredSns();
                _lastRoomInfoRef = curRoomInfo;
            }
            else if (st.Units.Count == 0)
            {
                _lastRoomInfoRef = null;
            }

            long curPlayerId = 0;
            bool isCurrentPlayer = false;
            string playerAction = "NONE";
            long throwDiceSn = 0;
            bool throwDiceFinished = false;
            long cardSn = 0;
            bool cardSnFinished = false;
            int[] usable = null;
            bool notMove = false;

            if (GameProbe.TryReadTurnContext(
                SelfId,
                out curPlayerId, out isCurrentPlayer, out playerAction,
                out throwDiceSn, out throwDiceFinished,
                out cardSn, out cardSnFinished,
                out usable, out notMove))
            {
                // 已完整读到回合与行动阶段上下文
            }
            else
            {
                // 兜底: 仅走 SDK 访问器
                try { throwDiceSn = GameActions.CurrentSn; } catch { }
                if (throwDiceSn > 0) playerAction = "MOVE";
                GameProbe.TryReadCardWindow(out cardSn, out usable, out notMove);
            }

            // 只有 playerAction == MOVE 且 throwDiceSn 未进入 _finishSn 才是真正活跃的 5021 投骰窗口。
            // 反编译 ActionLogic.DealThrowDice 证实 IsNoOper/IsMoveNow 会自动发包但不会把 throwDiceSn 清零。
            bool isMovePhase = string.Equals(playerAction, "MOVE", StringComparison.OrdinalIgnoreCase);
            bool isCardPhase = string.Equals(playerAction, "CARD", StringComparison.OrdinalIgnoreCase);
            bool canThrowDice = throwDiceSn > 0 && isMovePhase && !throwDiceFinished;
            long activeThrowSn = canThrowDice ? throwDiceSn : 0;
            long activeCardSn = (cardSn > 0 && !cardSnFinished) ? cardSn : 0;

            AgentSkillState selfSkill = null;
            if (SelfId != 0) GameProbe.TryReadActiveSkill(SelfId, out selfSkill);

            AgentEffectCardQuota effectCardQuota = null;
            if (SelfId != 0) GameProbe.TryReadEffectCardQuota(SelfId, out effectCardQuota);

            AgentDialogState dialog = null;
            GameProbe.TryReadMessageBox(out dialog);

            // isMyTurn 以 BattleLogic.CurPlayerId == selfId 为权威来源(出牌/技能/动画结算/移动期间都保持 true)
            bool isMyTurn = isCurrentPlayer || canThrowDice || (activeCardSn > 0 && isCardPhase);

            st.CurPlayerId = curPlayerId;
            st.IsMyTurn = isMyTurn;
            st.PlayerAction = playerAction;
            st.CanThrowDice = canThrowDice;
            st.CurrentSn = activeThrowSn > 0 ? activeThrowSn : activeCardSn;
            st.NotMove = notMove;
            st.SelfSkill = selfSkill;
            st.EffectCardQuota = effectCardQuota;
            st.Dialog = dialog;

            _tracker.SetDialog(dialog, now);
            _tracker.SetTurnContext(isMyTurn, playerAction, notMove, selfSkill, effectCardQuota);
            _tracker.SetRuntimeHints(canThrowDice, activeThrowSn, activeCardSn, usable, now);
            _tracker.PruneFinishedWindow(GameProbe.IsSnFinished);

            // 轮到我移动时，优先从 MoveArrowManager.ArrowPool 读取屏幕上实时显示的箭头目标：
            // 1) 兼容 ForceDir=true 反向可走地块；
            // 2) 若 MoveS2C 竞态 / 重连导致事件窗口被提前清空或持有已过期的旧 sn，但屏幕仍显示移动箭头，则当帧自动恢复 Move 窗口。
            int[] activeArrowLands;
            if (GameProbe.TryReadActiveMoveArrows(out activeArrowLands) && activeArrowLands != null && activeArrowLands.Length > 0)
            {
                long curMoveSn;
                if (_tracker.TryGetWindowSn(AgentPendingKind.Move, out curMoveSn) && !GameProbe.IsSnFinished(curMoveSn))
                {
                    _tracker.SetMoveCandidates(activeArrowLands);
                }
                else if (SelfId != 0)
                {
                    long recoveredMoveSn = ResolveLiveMoveSn(activeThrowSn, activeCardSn);
                    if (recoveredMoveSn > 0)
                        _tracker.EnsureMoveWindow(SelfId, recoveredMoveSn, activeArrowLands, now);
                }
            }
            else if (_tracker.WindowKind == AgentPendingKind.Move)
            {
                var lands = GameProbe.SelfMoveTargets();
                if (lands != null) _tracker.SetMoveCandidates(lands);
            }

            // 战斗询问(5047): 写入被挑战目标(防守方)的名称、是否怪物与攻防血摘要，避免 AI 误以为自己被攻击
            if (_tracker.WindowKind == AgentPendingKind.AskFight)
            {
                long targetId = _tracker.AskFightTargetId;
                string targetName;
                bool targetIsMonster;
                string targetSummary;
                if (targetId != 0 && GameProbe.TryReadAskFightTarget(targetId, out targetName, out targetIsMonster, out targetSummary))
                    _tracker.SetAskFightTargetInfo(targetName, targetIsMonster, targetSummary);
            }

            // 战斗防守选择(5039): 写入攻方总攻/骰点与我方防御/已出牌数/闪避加成/血量，帮助 AI 正确选择防御或闪避
            if (_tracker.WindowKind == AgentPendingKind.FightChoice)
            {
                int atkTotal, atkPoint, defVal, defCards, defDodgeBonus, defHp, defMaxHp;
                bool defHasDefBonus;
                if (GameProbe.TryReadFightChoiceContext(
                    SelfId,
                    out atkTotal, out atkPoint, out defVal, out defCards,
                    out defDodgeBonus, out defHasDefBonus, out defHp, out defMaxHp))
                {
                    _tracker.SetFightChoiceContext(atkTotal, atkPoint, defVal, defCards, defHp, defMaxHp, defDodgeBonus, defHasDefBonus);
                }
            }

            // 战斗出牌窗口(5035): 候选牌过滤口径与客户端 GetVailCard() 一致
            // (手牌里 EffectType 匹配我方角色的牌; 我是攻击方用 Attack 类, 防守方用 Defense 类)。
            // 只要还挂着这个窗口就刷新一次, 这样出过一张牌之后候选会自动少一张。
            if (_tracker.WindowKind == AgentPendingKind.FightCard)
            {
                int[] uids, costs;
                int residue;
                bool attacker;
                if (GameProbe.TrySelfFightCards(out uids, out costs, out residue, out attacker))
                    _tracker.SetFightCardCandidates(uids, costs, residue, attacker);
            }

            // 追击窗口(5213): 候选怪物**不在协议里**, 只有本地过滤出来的那一份(GetVailPursuitMonster 同口径)
            if (_tracker.WindowKind == AgentPendingKind.PursueMonster)
            {
                long[] monsters;
                if (GameProbe.TrySelfPursuitMonsters(out monsters))
                    _tracker.SetPursuitMonsters(monsters);
            }

            // 加油站/出生点窗口(5077): offer 零负载, 窗口内容(站在哪种地块)只能从本地读, 供 agent 参考
            if (_tracker.WindowKind == AgentPendingKind.StopOrContinue)
                _tracker.SetStandLand(GameProbe.SelfStandLand());

            st.Pending = _tracker.Build(
                SelfId,
                canThrowDice,
                activeThrowSn,
                now,
                DeadlineProbe.RemainingMs,
                ResolveName,
                GameProbe.IsSnFinished,
                (kind, id) => ResolveDescription(SelfId, kind, id));
        }

        private long ResolveLiveMoveSn(long activeThrowSn, long activeCardSn)
        {
            long lastOffer = _tracker.LastSelfMoveOfferSn;
            if (lastOffer > 0 && !_tracker.HasAnswered(lastOffer) && !GameProbe.IsSnFinished(lastOffer))
                return lastOffer;

            long[] activeTimers = GameProbe.ActiveOperationSns();
            if (activeTimers != null)
            {
                for (int i = activeTimers.Length - 1; i >= 0; i--)
                {
                    long sn = activeTimers[i];
                    if (sn <= 0) continue;
                    if (sn == activeThrowSn || sn == activeCardSn) continue;
                    if (_tracker.HasAnswered(sn) || GameProbe.IsSnFinished(sn)) continue;
                    return sn;
                }
            }
            return 0;
        }

        /// <summary>候选项说明解析（纯展示/决策辅助，读不到返回 null）。</summary>
        public static string ResolveDescription(long selfId, string kind, long id)
        {
            if (id == 0) return null;
            try
            {
                switch (kind)
                {
                    case "relic":
                        return id > 0 && id <= int.MaxValue ? GameDescriptionProbe.ResolveRelicDescription((int)id) : null;
                    case "divination":
                        return id > 0 && id <= int.MaxValue ? GameDescriptionProbe.ResolveDivinationDescription((int)id) : null;
                    case "event":
                        return id > 0 && id <= int.MaxValue ? GameDescriptionProbe.ResolveEventDescription((int)id) : null;
                    case "shopCard":
                    case "rewardCard":
                    case "card":
                        return id > 0 && id <= int.MaxValue ? GameDescriptionProbe.ResolveCardDescription(selfId, (int)id, null) : null;
                    case "handCard":
                        {
                            try
                            {
                                var hand = Players.MyHandCards();
                                if (hand != null)
                                {
                                    for (int i = 0; i < hand.Count; i++)
                                    {
                                        if (hand[i] != null && hand[i].Guid == id)
                                            return GameDescriptionProbe.ResolveCardDescription(selfId, hand[i].CardId, hand[i]);
                                    }
                                }
                            }
                            catch { }
                            return null;
                        }
                    case "monster":
                        return GameDescriptionProbe.ResolveUnitCandidateSummary(id, isMonsterHint: true);
                    case "player":
                        return GameDescriptionProbe.ResolveUnitCandidateSummary(id, isMonsterHint: false);
                    default:
                        return null;
                }
            }
            catch { return null; }
        }

        /// <summary>候选项显示名解析(纯展示用, 读不到就退回 #id)。</summary>
        public static string ResolveName(string kind, int id)
        {
            try
            {
                switch (kind)
                {
                    case "relic": return Fallback(Names.Relic(id), id);
                    case "divination": return Fallback(Names.Divination(id), id);
                    case "event": return Fallback(Names.Event(id), id);
                    case "shopCard":
                    case "rewardCard":
                    case "card": return Fallback(Names.Card(id), id);
                    // 战斗用牌的候选 id 是手牌 Guid(不是卡牌配置 id), 名字要拿我方手牌反查 CardId
                    case "handCard":
                        {
                            try
                            {
                                var hand = Players.MyHandCards();
                                if (hand != null)
                                {
                                    for (int i = 0; i < hand.Count; i++)
                                    {
                                        if (hand[i] != null && hand[i].Guid == id)
                                        {
                                            string n = Names.Card(hand[i].CardId);
                                            return string.IsNullOrEmpty(n) ? "手牌#" + id : n;
                                        }
                                    }
                                }
                            }
                            catch { }
                            return "手牌#" + id;
                        }
                    case "land": return "#" + id;
                    // 追击/炮台的候选 id 是玩家(怪物也是玩家)的 playerId, 名字从房间花名册里反查
                    case "player":
                    case "monster":
                        {
                            try
                            {
                                var roster = Players.Roster();
                                if (roster != null)
                                {
                                    for (int i = 0; i < roster.Count; i++)
                                    {
                                        var r = roster[i];
                                        if (r.Id == id)
                                        {
                                            if (!string.IsNullOrEmpty(r.Name)) return r.Name;
                                            if (!string.IsNullOrEmpty(r.Character)) return r.Character;
                                        }
                                    }
                                }
                            }
                            catch { }
                            return "#" + id;
                        }
                    default: return "#" + id;
                }
            }
            catch { return "#" + id; }
        }

        private static string Fallback(string name, int id)
        {
            return string.IsNullOrEmpty(name) ? "#" + id : name;
        }

        private static string SdkVersionText()
        {
            try { return typeof(GameActions).Assembly.GetName().Version.ToString(); }
            catch { return "unknown"; }
        }
    }

    /// <summary>
    /// 读"这个操作还剩多少毫秒"。
    ///
    /// 实现见 <see cref="GameProbe.RemainingMs"/>: 先用 OperationTimer.GetOperateTimer(sn) 拿 Timer
    /// 的 GetTimeRemaining(), 兜底用 OperationTimer 的 operationTime - downtime(秒)。
    /// 读不到(战役图没有倒计时 / 反射失败)时返回 -1, 外部工具应改用 Pending.SinceMs 判断。
    /// </summary>
    internal static class DeadlineProbe
    {
        public static long RemainingMs(string kind, long sn)
        {
            try { return GameProbe.RemainingMs(sn); }
            catch { return -1; }
        }
    }
}
