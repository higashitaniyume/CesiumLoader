using System;
using System.Collections.Generic;
using System.Text;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Gameplay;
using Core.Net;
using party.protocol;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 原始动作流的观察者: 订阅 SDK 的 <see cref="GameEvents.RawAction"/>, 把每条动作
    /// 记进 actions.jsonl, 并把其中与"待响应窗口"有关的动作喂给 <see cref="PendingTracker"/>。
    ///
    /// 为什么用 SDK 的事件而不是自己包装 RPC 回调: GameEvents 每秒会重挂回调,
    /// 两个 mod 各自包装同一条回调链会让包装层层套娃(历史上踩过), 所以原始动作流
    /// 由 SDK 统一提供 —— 见 <c>loader\CesiumLoader.SDK\GameEvents.cs</c> 的 RawAction。
    ///
    /// 解码坐标见 mcp/README.md(命令号 → 消息类 → 字段), 全部来自反编译实证。
    /// 线程: 回调在**网络线程**。这里只做纯计算 + 入队(加锁), 不碰 Unity API。
    /// </summary>
    internal sealed class RawActionObserver
    {
        private readonly BridgeJournal _journal;
        private readonly PendingTracker _tracker;
        private readonly bool _logActions;

        /// <summary>我方 playerId 的读取器(不在战斗/房间时可能为 0)。</summary>
        private readonly Func<long> _selfId;

        private bool _subscribed;

        public RawActionObserver(BridgeJournal journal, PendingTracker tracker, Func<long> selfId, bool logActions)
        {
            _journal = journal;
            _tracker = tracker;
            _selfId = selfId;
            _logActions = logActions;
        }

        public void Subscribe()
        {
            if (_subscribed) return;
            try
            {
                GameEvents.RawAction += OnRawAction;
                // 双保险: 战斗掷骰的窗口也可能只以 RPC 回执(5038)的形式到达 —— 那条回执在 SDK 里已经
                // 包装成强类型事件, 直接订阅它比"赌 5038 一定会出现在 1002 动作流里"更可靠。
                GameEvents.BattleDice += OnBattleDiceEvent;
                _subscribed = true;
            }
            catch { }
        }

        public void Unsubscribe()
        {
            if (!_subscribed) return;
            try { GameEvents.RawAction -= OnRawAction; } catch { }
            try { GameEvents.BattleDice -= OnBattleDiceEvent; } catch { }
            _subscribed = false;
        }

        /// <summary>战斗掷骰回执(强类型事件, Action&lt;playerId, val&gt;): 关掉战斗骰窗口。</summary>
        private void OnBattleDiceEvent(long playerId, int val)
        {
            try { _tracker.OnBattleDiceDone(playerId, AgentBridgeLayout.NowMs()); } catch { }
        }

        private void OnRawAction(RawActionEvent e)
        {
            if (e == null) return;
            try
            {
                long now = AgentBridgeLayout.NowMs();
                long self = 0;
                try { self = _selfId != null ? _selfId() : 0; } catch { }
                bool isSelf = self != 0 && e.PlayerId == self;

                string decoded = Decode(e, isSelf, now);

                if (_logActions)
                {
                    _journal.AddAction(new AgentActionRecord
                    {
                        AtMs = now,
                        Id = e.Id,
                        Sn = e.Sn,
                        PlayerId = e.PlayerId,
                        IsSelf = isSelf,
                        Len = e.Data == null ? 0 : e.Data.Length,
                        Decoded = decoded
                    });
                }
            }
            catch { }
        }

        /// <summary>
        /// 按动作 id 解码(已知类型才解, 其余留空只记长度)。
        /// 解出来的信息同时喂给 pending 状态机 —— 这是"服务器在等我做什么"的主要来源之一。
        /// </summary>
        private string Decode(RawActionEvent e, bool isSelf, long now)
        {
            // 空负载必须先处理: protobuf 会把"全部字段都是默认值"的消息序列化成 **0 字节**。
            // 5027 MoveC2S 的默认值恰好就是 Direction==0, 也就是"服务器在问该你走哪儿了" ——
            // 如果这里直接 return, "该我移动"的窗口会被整个吞掉(agent 永远等不到 aptmcp_move)。
            // 反向是安全的: "某人已经决定走哪"必然带 Direction != 0, 不可能是空负载。
            if (e.Data == null || e.Data.Length == 0)
            {
                if (e.Id == 5027) // 空负载 = 全默认 = Direction==0 = 该我选落点
                {
                    _tracker.OnMoveAction(e.PlayerId, e.Sn, now);
                    return "MoveOffer{空负载}";
                }
                // 5077 加油站/出生点 与 5213 怪物追击: offer **本身就是零负载**(客户端从不读 Data,
                // 3 局真实回放里 Data 长度恒为 0)。所以"空负载 = 服务器在问要不要/要不要追",
                // 而"有负载 = 某人的答案(Info.Sn 非 0)被回播", 两者必须分开处理, 否则要么漏窗口,
                // 要么把自己的答案当成新窗口重开(回声)。
                if (e.Id == 5077)
                {
                    _tracker.OnStopOrContinueOffer(e.PlayerId, e.Sn, now);
                    return "StopOrContinueOffer{空负载}";
                }
                if (e.Id == 5213)
                {
                    _tracker.OnPursueMonsterOffer(e.PlayerId, e.Sn, now);
                    return "PursueMonsterOffer{空负载}";
                }
                // 5093 医院 / 5233 复活队友 / 5259 机制选择: 这三条 offer 同样是**零负载**
                // (对应窗口只读 action.Sn, 从不 ReadObject), 所以"空负载 = 服务器在问",
                // "有负载 = 某人的答案(Info.Sn 非 0)被回播", 两者分开处理。
                if (e.Id == 5093)
                {
                    _tracker.OnHospitalOffer(e.PlayerId, e.Sn, now);
                    return "HospitalOffer{空负载}";
                }
                if (e.Id == 5233)
                {
                    _tracker.OnReviveTeammateOffer(e.PlayerId, e.Sn, now);
                    return "ReviveTeammateOffer{空负载}";
                }
                if (e.Id == 5259)
                {
                    _tracker.OnSelectMechanismOffer(e.PlayerId, e.Sn, now);
                    return "SelectMechanismOffer{空负载}";
                }
                // 5033 追击地块: 同样零负载(客户端从不解码 Data, 只用 action.Sn), 而且**只给本人开**。
                // 候选是本地算的敌方英雄(GameProbe.TrySelfPursuitPlayers), 与 5213 怪物追击不是一个窗口。
                if (e.Id == 5033)
                {
                    long self5033 = _selfId != null ? _selfId() : 0;
                    if (self5033 != 0 && e.PlayerId != self5033)
                        return "PursuePlayerOffer{不是我的窗口(客户端只给本人开), 忽略}";
                    long[] cands5033;
                    if (!GameProbe.TrySelfPursuitPlayers(out cands5033)) cands5033 = null;
                    _tracker.OnPursuePlayerOffer(e.PlayerId, cands5033, e.Sn, now);
                    return "PursuePlayerOffer{空负载, candidates=" + (cands5033 == null ? -1 : cands5033.Length) + "}";
                }
                // Protobuf 所有字段为默认值时序列化为 0 字节: 战斗三连窗口(5035/5037/NoDodge=false 的 5039)、
                // 默认投骰(5021)、赌场掷骰(5083)等都会走这里，不能直接吞掉。
                return HandleEmptyPayload(e, now);
            }
            try
            {
                switch (e.Id)
                {
                    case 5055: // 主行动出牌/放技能(offer 由主线程 ActionLogic.CardSN + playerAction 驱动, 这里记录可读解码)
                        {
                            var d = ByteBuf.ReadObject<UseEffectCardC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0)
                                return "UseEffectCardAnswer{sn=" + answerSn + ", cardId=" + d.CardId +
                                       ", useSkill=" + d.UseSkill + ", skillId=" + d.SkillId + "}";
                            var canUse = ToList(d.CanUseCardIds);
                            return "UseEffectCardOffer{canUse=[" + Join(canUse) + "], cardId=" + d.CardId +
                                   ", notMove=" + d.NotMove + ", notUseSkill=" + d.NotUseSkill + "}";
                        }

                    case 5056:
                        {
                            var d = ByteBuf.ReadObject<UseEffectCardS2C>(e.Data);
                            if (d == null) return null;
                            return "UseEffectCardResult{playerId=" + d.PlayerId + ", cardId=" + d.CardId +
                                   ", useSkill=" + d.UseSkill + ", skillId=" + d.SkillId + "}";
                        }

                    case 5073: // 快速卡/跟牌窗口(区分于 5055 主行动)
                        {
                            var d = ByteBuf.ReadObject<UseQuickCardC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0)
                                return "QuickCardAnswer{sn=" + answerSn + ", cardId=" + d.CardId +
                                       ", targetId=" + d.TargetId + "}";
                            _tracker.OnQuickCardOffer(e.PlayerId, d.PrevPlayerId, d.PrevCardId, e.Sn, now);
                            return "QuickCardOffer{prevPlayerId=" + d.PrevPlayerId + ", prevCardId=" + d.PrevCardId + "}";
                        }

                    case 5074:
                        {
                            var d = ByteBuf.ReadObject<UseQuickCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnQuickCardDone(d.PlayerId, now);
                            return "QuickCardResult{playerId=" + d.PlayerId + ", cardId=" + d.CardId + "}";
                        }

                    case 5075: // 强制弃牌窗口
                        {
                            var d = ByteBuf.ReadObject<AbandonCardC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0)
                                return "AbandonCardAnswer{sn=" + answerSn + ", cards=[" + Join(ToList(d.CardUniqueIds)) + "]}";
                            _tracker.OnAbandonCardOffer(e.PlayerId, e.Sn, now);
                            return "AbandonCardOffer{len=" + e.Data.Length + "}";
                        }

                    case 5076:
                        {
                            var d = ByteBuf.ReadObject<AbandonCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnAbandonCardDone(d.PlayerId, now);
                            return "AbandonCardResult{playerId=" + d.PlayerId + ", count=" + d.CardUniqueIds.Count + "}";
                        }

                    case 5021: // 掷骰
                        {
                            var d = ByteBuf.ReadObject<ThrowDiceC2S>(e.Data);
                            if (d == null) return null;
                            return "ThrowDice{dev=" + d.DevPoint + ", noOper=" + d.IsNoOper +
                                   ", moveNow=" + d.IsMoveNow + "}";
                        }

                    case 5027: // 移动: 优先按 Info.Sn 区分答案回播与服务器询问，避免旧步骤回声误杀新分叉 MoveOffer
                        {
                            var d = ByteBuf.ReadObject<MoveC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0)
                            {
                                _tracker.OnMoved(e.PlayerId, answerSn, now);
                                return "MoveAnswer{sn=" + answerSn + ", landId=" + d.Direction + ", force=" + d.ForceDir + "}";
                            }
                            if (d.Direction != 0)
                            {
                                if (_tracker.IsCurrentWindow(AgentPendingKind.Move, e.Sn))
                                {
                                    _tracker.OnMoved(e.PlayerId, e.Sn, now);
                                    return "Move{sn=" + e.Sn + ", landId=" + d.Direction + ", force=" + d.ForceDir + "}";
                                }
                                if (_tracker.HasAnswered(e.Sn))
                                {
                                    return "MoveEcho{sn=" + e.Sn + ", landId=" + d.Direction + ", force=" + d.ForceDir + "}";
                                }
                                // 仅对本人(或尚未拿到 selfId)把“全新 sn 且无 Info.Sn”按 offer 处理；
                                // 其他玩家的 Direction!=0 移动广播不污染当前窗口。
                                long self5027 = _selfId != null ? _selfId() : 0;
                                if (self5027 == 0 || isSelf)
                                {
                                    _tracker.OnMoveAction(e.PlayerId, e.Sn, now);
                                    return "MoveOffer{landId=" + d.Direction + ", force=" + d.ForceDir + ", landEffect=" + d.LandEffect + "}";
                                }
                                return "Move{sn=" + e.Sn + ", landId=" + d.Direction + ", force=" + d.ForceDir + "}";
                            }
                            _tracker.OnMoveAction(e.PlayerId, e.Sn, now);
                            return "MoveOffer{force=" + d.ForceDir + ", landEffect=" + d.LandEffect + "}";
                        }

                    case 5029: // PVP 商店(offer 与"我的回复"共用同一个 Action.Id)
                        {
                            var d = ByteBuf.ReadObject<ShopBuyC2S>(e.Data);
                            if (d == null) return null;
                            var cards = ToList(d.Cards);
                            var already = ToBoolList(d.Alreadys);
                            var buys = ToList(d.BuyCards);
                            if (cards.Count == 0 && buys.Count > 0)
                                return "ShopBuy{buyIndexes=[" + Join(buys) + "]}"; // 我/别人的购买动作, 不改窗口
                            var prices = new int[cards.Count];
                            var soldOut = new bool[cards.Count];
                            var free = new bool[cards.Count];
                            for (int i = 0; i < cards.Count; i++)
                            {
                                prices[i] = d.Gold;
                                soldOut[i] = i < already.Count && already[i];
                                free[i] = d.FreeCardNum > 0 && i < d.FreeCardNum;
                            }
                            _tracker.OnShopCandidates(e.PlayerId, cards.ToArray(), prices, soldOut, free, false, e.Sn, now);
                            return "PVPShop{gold=" + d.Gold + ", freeNum=" + d.FreeCardNum +
                                   ", cards=[" + Join(cards) + "], soldOut=[" + JoinFlags(already) + "]}";
                        }

                    case 5215: // PVE 商店 / ATM
                        {
                            var d = ByteBuf.ReadObject<PVEShopBuyC2S>(e.Data);
                            if (d == null) return null;
                            var cards = ToList(d.Cards);
                            var already = ToBoolList(d.Alreadys);
                            var buys = ToList(d.BuyCards);
                            if (cards.Count == 0 && (buys.Count > 0 || d.AssistPlayer != 0 || d.IsClose))
                                return "PVEShopBuy{buyIndexes=[" + Join(buys) + "], assistPlayer=" + d.AssistPlayer +
                                       ", close=" + d.IsClose + "}";
                            var prices = new int[cards.Count];
                            var soldOut = new bool[cards.Count];
                            var free = new bool[cards.Count];
                            var talentFree = ToBoolList(d.TalentSkillFreeCard);
                            for (int i = 0; i < cards.Count; i++)
                            {
                                int price = d.Gold - d.DisCountGold;
                                if (price < 0) price = 0;
                                prices[i] = price;
                                soldOut[i] = i < already.Count && already[i];
                                free[i] = i < talentFree.Count && talentFree[i];
                            }
                            _tracker.OnShopCandidates(e.PlayerId, cards.ToArray(), prices, soldOut, free, true, e.Sn, now);
                            return "PVEShop{gold=" + d.Gold + ", discount=" + d.DisCountGold +
                                   ", assistGold=" + d.AssistGold + ", cards=[" + Join(cards) + "]}" ;
                        }

                    case 5211: // 筹码三选一候选(Relics 非空 = 服务器给候选)
                        {
                            var d = ByteBuf.ReadObject<SelectRelicC2S>(e.Data);
                            if (d == null) return null;
                            var relics = ToList(d.Relics);
                            if (relics.Count > 0) _tracker.OnRelicCandidates(e.PlayerId, relics, e.Sn, now);
                            return "RelicCandidates{lv=" + d.Lv + ", supLv=" + d.SupLv +
                                   ", reroll=" + d.IsReroll + ", idx=" + d.Idx + ", relics=[" + Join(relics) + "]}";
                        }

                    case 5377: // 奖励卡候选(注意: 不是 5211!)
                        {
                            var d = ByteBuf.ReadObject<SelectRewardCardC2S>(e.Data);
                            if (d == null) return null;
                            var cardIds = ToList(d.CardIds);
                            if (cardIds.Count > 0) _tracker.OnRewardCandidates(e.PlayerId, cardIds, e.Sn, now);
                            return "RewardCandidates{idx=" + d.Idx + ", cardIds=[" + Join(cardIds) + "]}";
                        }

                    case 5249: // 筹码地块购买 offer(Data 带价格)
                        {
                            var d = ByteBuf.ReadObject<BuyRelicC2S>(e.Data);
                            if (d == null) return null;
                            _tracker.OnBuyRelicOffer(e.PlayerId, e.Sn, d.RelicGold, d.DivinationGold, now);
                            return "BuyRelicOffer{relicGold=" + d.RelicGold + ", divinationGold=" + d.DivinationGold +
                                   ", select=" + d.Select + "}";
                        }

                    case 5250: // 筹码地块回执: 窗口关闭(Select 2=买了 / 0=没买)
                        {
                            var d = ByteBuf.ReadObject<BuyRelicS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnBuyRelicDone(e.PlayerId, now);
                            return "BuyRelicResult{select=" + d.Select + ", exit=" + d.Exit + "}";
                        }

                    case 5030: // PVP 商店回执(注意: ShopBuyS2C 没有 IsClose 字段)
                        {
                            var d = ByteBuf.ReadObject<ShopBuyS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnShopDone(e.PlayerId, now);
                            return "PVPShopResult{buyIndexes=[" + Join(ToList(d.BuyCards)) + "]}";
                        }

                    case 5216: // PVE 商店回执
                        {
                            var d = ByteBuf.ReadObject<PVEShopBuyS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnShopDone(e.PlayerId, now);
                            return "PVEShopResult{buyIndexes=[" + Join(ToList(d.BuyCards)) + "], close=" + d.IsClose + "}";
                        }

                    // ---------- 战斗攻击骰(5037 / 回执 5038) ----------
                    // 反编译 FightLogic.ReadyFightThrowDice: 客户端**不解 Data**, 只用 action.PlayerId/action.Sn 开窗口,
                    // 所以这里也不解码 —— 有负载反而说明是我自己的决定被回播(那个由"已应答 sn"挡板处理)。
                    case 5037:
                        _tracker.OnBattleDiceOffer(e.PlayerId, e.Sn, now);
                        return "BattleDiceOffer{len=" + e.Data.Length + "}";

                    case 5038:
                        {
                            var d = ByteBuf.ReadObject<BattleThrowDiceS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnBattleDiceDone(e.PlayerId, now);
                            return "BattleDiceResult{playerId=" + d.PlayerId + ", val=" + d.Val + "}";
                        }

                    // ---------- 事件选择(5317 / 回执 5318) ----------
                    // 候选 = SelectEventC2S.Events(应答时必须原样回传), sn = action.Sn。
                    case 5317:
                        {
                            var d = ByteBuf.ReadObject<SelectEventC2S>(e.Data);
                            if (d == null) return null;
                            var events = ToList(d.Events);
                            if (events.Count > 0) _tracker.OnEventCandidates(e.PlayerId, events, e.Sn, now);
                            return "EventCandidates{idx=" + d.Idx + ", events=[" + Join(events) + "]}";
                        }

                    case 5318:
                        {
                            var d = ByteBuf.ReadObject<SelectEventS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnEventSelected(e.PlayerId, now);
                            return "EventResult{playerId=" + d.PlayerId + ", eventId=" + d.EventId + "}";
                        }

                    // ---------- 战斗询问(5047 / 回执 5048) ----------
                    // 反编译 FightLogic.AskFight: Data = AskBattleC2S{AskPlayerId, FightBack}。
                    // FightBack=true = 反击成立, 客户端**自己会立刻以 IsBattle=true 自动应答**(真人没机会选),
                    // 所以这时桥接**绝不能开窗口**(会和客户端抢答同一条 sn)。
                    case 5047:
                        {
                            var d = ByteBuf.ReadObject<AskBattleC2S>(e.Data);
                            if (d == null) return null;
                            if (d.FightBack)
                                return "AskFightAutoAccept{askPlayerId=" + d.AskPlayerId + "}";
                            _tracker.OnAskFightOffer(e.PlayerId, d.AskPlayerId, e.Sn, now);
                            return "AskFight{askPlayerId=" + d.AskPlayerId + "}";
                        }

                    case 5048:
                        {
                            var d = ByteBuf.ReadObject<AskBattleS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnAskFightDone(e.PlayerId, now);
                            return "AskFightResult{playerId=" + d.PlayerId + ", isBattle=" + d.IsBattle + "}";
                        }

                    // ---------- 战斗用牌(5035 / 回执 5036) ----------
                    // 反编译 FightWindow.RefreshPKCard: 客户端只用 action.PlayerId + action.Sn 开窗口, 不读 Data。
                    // 候选由客户端本地算(GetVailCard: 手牌里 EffectType 匹配我方角色的牌), 桥接在 StateProbe 里复刻。
                    case 5035:
                        _tracker.OnFightCardOffer(e.PlayerId, e.Sn, now);
                        return "FightCardOffer{len=" + e.Data.Length + "}";

                    case 5036:
                        {
                            var d = ByteBuf.ReadObject<BattleUseCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnFightCardDone(e.PlayerId, now);
                            // 注意: 这条消息里名叫 CardId 的字段装的其实是手牌 Guid(CardId==0 表示"没出牌")
                            return "FightCardResult{playerId=" + d.PlayerId + ", cardUid=" + d.CardId + "}";
                        }

                    // ---------- 战斗闪避选择(5039 / 回执 5040) ----------
                    // 反编译 FightWindow.RefreshDefendReadyChoice: Data = BattleChoiceC2S{NoDodge}。
                    case 5039:
                        {
                            var d = ByteBuf.ReadObject<BattleChoiceC2S>(e.Data);
                            if (d == null) return null;
                            _tracker.OnFightChoiceOffer(e.PlayerId, d.NoDodge, e.Sn, now);
                            return "FightChoice{noDodge=" + d.NoDodge + "}";
                        }

                    case 5040:
                        {
                            var d = ByteBuf.ReadObject<BattleChoiceS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnFightChoiceDone(e.PlayerId, now);
                            return "FightChoiceResult{playerId=" + d.PlayerId + ", val=" + d.Val +
                                   ", dodge=" + d.Dodge + ", existFightBack=" + d.ExistFightBack + "}";
                        }

                    // ---------- 加油站/出生点(5077 / 回执 5078) ----------
                    // 空负载的 5077 是 offer(见上面); 走到这里说明有负载 = 某人的答案(Info.Sn 非 0)被回播。
                    // 这条动作没有独立的消息类型可区分双方, 只能用 Info.Sn 判断 —— 有 sn 就不是新窗口。
                    case 5077:
                        {
                            var d = ByteBuf.ReadObject<StopOrContinueC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0) return "StopOrContinueAnswer{sn=" + answerSn + ", stop=" + d.Stop + "}";
                            // 理论上到不了(offer 是空负载), 但真出现"带负载却没有 sn"就按 offer 处理, 免得漏窗口
                            _tracker.OnStopOrContinueOffer(e.PlayerId, e.Sn, now);
                            return "StopOrContinueOffer{len=" + e.Data.Length + "}";
                        }

                    case 5078:
                        {
                            var d = ByteBuf.ReadObject<StopOrContinueS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnStopOrContinueDone(e.PlayerId, now);
                            return "StopOrContinueResult{playerId=" + d.PlayerId + ", stop=" + d.Stop + "}";
                        }

                    // ---------- 医院(5093 / 回执 5094) ----------
                    case 5093:
                        {
                            var d = ByteBuf.ReadObject<TriggerHospitalC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0) return "HospitalAnswer{sn=" + answerSn + "}";
                            _tracker.OnHospitalOffer(e.PlayerId, e.Sn, now);
                            return "HospitalOffer{len=" + e.Data.Length + "}";
                        }

                    case 5094:
                        {
                            var d = ByteBuf.ReadObject<TriggerHospitalS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnHospitalDone(e.PlayerId, now);
                            return "HospitalResult{playerId=" + d.PlayerId + ", inHospital=" + d.InHospital + "}";
                        }

                    // ---------- 复活队友(5233 / 回执 5234) ----------
                    case 5233:
                        {
                            var d = ByteBuf.ReadObject<AskReviveTeammateC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0) return "ReviveTeammateAnswer{sn=" + answerSn + ", revive=" + d.IsRevive + "}";
                            _tracker.OnReviveTeammateOffer(e.PlayerId, e.Sn, now);
                            return "ReviveTeammateOffer{len=" + e.Data.Length + "}";
                        }

                    case 5234:
                        {
                            var d = ByteBuf.ReadObject<AskReviveTeammateS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnReviveTeammateDone(e.PlayerId, now);
                            return "ReviveTeammateResult{playerId=" + d.PlayerId + ", revive=" + d.IsRevive + "}";
                        }

                    // ---------- 机制选择(5259 / 回执 5260) ----------
                    case 5259:
                        {
                            var d = ByteBuf.ReadObject<SelectMechanismC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0) return "SelectMechanismAnswer{sn=" + answerSn + ", select=" + d.Select + "}";
                            _tracker.OnSelectMechanismOffer(e.PlayerId, e.Sn, now);
                            return "SelectMechanismOffer{len=" + e.Data.Length + "}";
                        }

                    case 5260:
                        {
                            var d = ByteBuf.ReadObject<SelectMechanismS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnSelectMechanismDone(e.PlayerId, now);
                            return "SelectMechanismResult{playerId=" + d.PlayerId + ", select=" + d.Select + "}";
                        }

                    // ---------- 怪物追击(5213 / 回执 5214) ----------
                    case 5213:
                        {
                            var d = ByteBuf.ReadObject<MonsterPursuitC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0) return "PursueMonsterAnswer{sn=" + answerSn + ", selectId=" + d.SelectId + "}";
                            _tracker.OnPursueMonsterOffer(e.PlayerId, e.Sn, now);
                            return "PursueMonsterOffer{len=" + e.Data.Length + "}";
                        }

                    case 5214:
                        {
                            var d = ByteBuf.ReadObject<MonsterPursuitS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnPursueMonsterDone(e.PlayerId, now);
                            return "PursueMonsterResult{playerId=" + d.PlayerId + ", nodeId=" + d.NodeId +
                                   ", exit=" + d.Exit + "}";
                        }

                    // ---------- 商人买卡(5323 / 回执 5324) ----------
                    // offer 与答案**是同一个消息类**: offer 只有 CardId+Gold(没有 Info),
                    // 答案是 Info.Sn + IsBuy(不回填 CardId/Gold) —— 所以用 Info.Sn 是否为 0 区分。
                    case 5323:
                        {
                            var d = ByteBuf.ReadObject<VendorBuyCardC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "VendorBuyAnswer{sn=" + offerSn + ", isBuy=" + d.IsBuy + "}";
                            _tracker.OnVendorCardOffer(e.PlayerId, d.CardId, d.Gold, e.Sn, now);
                            return "VendorBuyOffer{cardId=" + d.CardId + ", gold=" + d.Gold + "}";
                        }

                    case 5324:
                        {
                            var d = ByteBuf.ReadObject<VendorBuyCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnVendorCardDone(e.PlayerId, now);
                            return "VendorBuyResult{playerId=" + d.PlayerId + ", isBuy=" + d.IsBuy + "}";
                        }

                    // ---------- 控制移动卡选点(5067 / 回执 5068) ----------
                    case 5067:
                        {
                            var d = ByteBuf.ReadObject<ThrowDiceResultC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "SelectPointAnswer{sn=" + offerSn + ", point=" + d.Point + "}";
                            _tracker.OnSelectPointOffer(e.PlayerId, d.MaxPoint, e.Sn, now);
                            return "SelectPointOffer{maxPoint=" + d.MaxPoint + "}";
                        }

                    // ---------- 炮台选目标(5063 / 回执 5064) ----------
                    // offer 与答案**是同一个消息类**(和 5323/5067 一样): offer 有 LandType(=11)+TargetNum+CanTargetIds,
                    // 答案是 Info.Sn + TargetIds(或 Exit=true) —— 用 Info.Sn 是否为 0 区分。
                    // 只有 LandType==11 才是炮台(客户端 DealLand_LandChoiceTarget 里只处理 11)。
                    case 5063:
                        {
                            var d = ByteBuf.ReadObject<LandChoiceTargetC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "BatteryPickAnswer{sn=" + offerSn + ", targets=" + d.TargetIds.Count +
                                       ", exit=" + d.Exit + "}";
                            if (d.LandType != 11)
                                return "LandChoiceTargetOffer{landType=" + d.LandType + "(非炮台, 忽略)}";

                            long[] cands;
                            var map = d.CanTargetIds;
                            if (!GameProbe.TryBatteryTargets(id => map.TryGetValue(id, out bool v) && v, out cands))
                            {
                                // 战斗数据还没就绪: 退回协议里给的 id(至少不丢候选; 客户端也会按 battle 过滤, 只是此刻读不到)
                                var keys = new List<long>();
                                foreach (var kv in map) if (kv.Value) keys.Add(kv.Key);
                                cands = keys.ToArray();
                            }
                            _tracker.OnBatteryOffer(e.PlayerId, d.TargetNum, cands, e.Sn, now);
                            return "BatteryPickOffer{targetNum=" + d.TargetNum + ", candidates=" + cands.Length + "}";
                        }

                    case 5064:
                        {
                            var d = ByteBuf.ReadObject<LandChoiceTargetS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnBatteryDone(e.PlayerId, now);
                            return "BatteryPickResult{playerId=" + d.PlayerId + ", targets=" + d.TargetIds.Count +
                                   ", exit=" + d.Exit + "}";
                        }

                    // ---------- 占卜(5069 / 回执 5070) ----------
                    // offer 与答案**是同一个消息类**(同 5323/5067/5063): offer 带 CanChoiceIds(恰好两张),
                    // 答案是 Info.Sn + Id —— 用 Info.Sn 是否为 0 区分。
                    case 5069:
                        {
                            var d = ByteBuf.ReadObject<TriggerDivinationC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "DivinationAnswer{sn=" + offerSn + ", id=" + d.Id + "}";
                            var cards = ToList(d.CanChoiceIds);
                            if (cards.Count > 0) _tracker.OnDivinationOffer(e.PlayerId, cards, e.Sn, now);
                            return "DivinationOffer{cards=[" + Join(cards) + "]}";
                        }

                    case 5070:
                        {
                            var d = ByteBuf.ReadObject<TriggerDivinationS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnDivinationDone(e.PlayerId, now);
                            return "DivinationResult{playerId=" + d.PlayerId + ", id=" + d.Id +
                                   ", targetType=" + d.TargetType + "}";
                        }

                    // ---------- 赌场(5081 押注 / 5083 掷骰; 回执 5082/5084; 状态 1022) ----------
                    // 5081 又是"offer 与答案同一个消息类"(offer 带 Hall + IsExec, 答案带 Info + IsExec + GuessCode),
                    // 靠 Info.Sn 区分; 5083 的 Data 客户端从不读(状态来自 room.curRoomInfo.Hall), 所以
                    // "我能不能参与/按钮能不能点"要本地探针算(GameProbe.TrySelfGambleHall)。
                    // 押注/掷骰窗口真正的关闭信号是 1022 GambleChangeS2C{Hall}(不是 id+1 回执)。
                    case 5081:
                        {
                            var d = ByteBuf.ReadObject<StartGambleC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "GambleGuessAnswer{sn=" + offerSn + ", guess=" + d.GuessCode +
                                       ", isExec=" + d.IsExec + "}";
                            var hall = d.Hall;
                            var mine = FindGambleRole(hall, e.PlayerId);
                            bool canAct = mine == null || !(mine.IsDie || mine.GoldLack);
                            int bet = hall != null ? hall.BetGold : 0;
                            _tracker.OnGambleGuessOffer(e.PlayerId, e.Sn, d.IsExec, canAct, bet, now);
                            return "GambleGuessOffer{isExec=" + d.IsExec + ", canAct=" + canAct + ", bet=" + bet + "}";
                        }

                    case 5082:
                        // StartGambleS2C **没有任何字段**, 所以关窗不认人(playerId=0 = 谁都关)
                        _tracker.OnGambleGuessDone(0, now);
                        return "GambleGuessResult{无字段}";

                    case 5083:
                        return HandleGambleDice(e, now);

                    case 5084:
                        {
                            var d = ByteBuf.ReadObject<GambleThrowDicS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnGambleDiceDone(d.PlayerId, now);
                            return "GambleDiceResult{playerId=" + d.PlayerId + ", point=" + d.Point + "}";
                        }

                    // 赌场状态变化(1022): 按 Hall 算"两个窗口还开不开", 只用来关窗
                    case 1022:
                        {
                            var d = ByteBuf.ReadObject<GambleChangeS2C>(e.Data);
                            if (d == null) return null;
                            var hall = d.Hall;
                            if (hall == null) return "GambleChange{没有 Hall}";
                            long self = _selfId != null ? _selfId() : 0;
                            var mine = FindGambleRole(hall, self);
                            bool guessOpen, diceOpen;
                            if (self == 0) { guessOpen = true; diceOpen = true; }
                            else if (mine == null) { guessOpen = false; diceOpen = false; }
                            else
                            {
                                guessOpen = hall.S == party.model.Gamble.Types.state.Guess && mine.GuessCode == 0;
                                diceOpen = hall.S == party.model.Gamble.Types.state.Throw && mine.Point == 0;
                            }
                            _tracker.OnGambleState(guessOpen, diceOpen);
                            return "GambleChange{state=" + hall.S + ", guessOpen=" + guessOpen +
                                   ", diceOpen=" + diceOpen + "}";
                        }

                    // ---------- 抽奖选号(5041 / 回执 5042) ----------
                    // offer = LotteryChoiceC2S{Num}(Num = 这次能选几个), 答案是 {Info, Vals} —— 靠 Info.Sn 区分。
                    // 候选**不在协议里**: 号码上限来自 StaticGlobalData.GAME_LAND_LOTTERY_NUMB_LIMIT,
                    // 还要刨掉自己已经占了的(player.Hero.Lotterys), 所以本地算。
                    // 客户端 DealLand_Lottery 对非本人直接 return(只弹"思考中"), 所以只认我自己的 offer。
                    case 5041:
                        {
                            var d = ByteBuf.ReadObject<LotteryChoiceC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "LotteryAnswer{sn=" + offerSn + ", vals=[" + Join(ToList(d.Vals)) + "]}";
                            long self = _selfId != null ? _selfId() : 0;
                            if (self != 0 && e.PlayerId != self)
                                return "LotteryOffer{不是我的窗口(客户端也只给本人开), 忽略}";

                            int limit;
                            int[] owned;
                            if (!GameProbe.TrySelfLottery(out limit, out owned))
                                return "LotteryOffer{读不到号码上限/我的号码, 不开窗}";
                            var cands = new List<int>();
                            for (int n = 1; n <= limit; n++)
                            {
                                bool has = false;
                                if (owned != null)
                                    for (int i = 0; i < owned.Length; i++) if (owned[i] == n) { has = true; break; }
                                if (!has) cands.Add(n);
                            }
                            _tracker.OnLotteryOffer(e.PlayerId, d.Num, cands, e.Sn, now);
                            return "LotteryOffer{num=" + d.Num + ", limit=" + limit + ", candidates=" + cands.Count + "}";
                        }

                    case 5042:
                        {
                            var d = ByteBuf.ReadObject<LotteryChoiceS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnLotteryDone(d.PlayerId, now);
                            return "LotteryResult{playerId=" + d.PlayerId + "}";
                        }

                    // ---------- 追击地块(5033 / 回执 5034) ----------
                    // 与 5213 怪物追击**不是一个窗口**: 5213 追怪(MonsterPursuitC2S), 5033 追敌方英雄(PursuitC2S)。
                    // offer 基本是零负载(上面空负载分支处理); 带负载的 5033 有两种可能: 某人的答案被回播
                    // (Info.Sn 非 0), 或者服务器这次真的带了 Data —— 用 Info.Sn 区分, 后者照常开窗。
                    case 5033:
                        {
                            var d = ByteBuf.ReadObject<PursuitC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "PursuePlayerAnswer{sn=" + offerSn + ", selectId=" + d.SelectPlayerId + "}";
                            long self = _selfId != null ? _selfId() : 0;
                            if (self != 0 && e.PlayerId != self)
                                return "PursuePlayerOffer{不是我的窗口, 忽略}";
                            long[] cands;
                            if (!GameProbe.TrySelfPursuitPlayers(out cands)) cands = null;
                            _tracker.OnPursuePlayerOffer(e.PlayerId, cands, e.Sn, now);
                            return "PursuePlayerOffer{len=" + e.Data.Length + ", candidates=" +
                                   (cands == null ? -1 : cands.Length) + "}";
                        }

                    case 5034:
                        {
                            var d = ByteBuf.ReadObject<PursuitS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnPursuePlayerDone(d.PlayerId, now);
                            return "PursuePlayerResult{playerId=" + d.PlayerId + ", nodeId=" + d.NodeId +
                                   ", exit=" + d.Exit + "}";
                        }

                    // ---------- 助力投票(5309 选/确认 / 5310 已确认 / 5312 已选路 / 1093 PK 结束) ----------
                    // 5309 又是"offer 与答案同一个消息类": offer 带 VoteIds(只有 count > 0 时客户端才开窗),
                    // 答案是 {Info}(只有 sn, 不带选择) —— 靠 Info.Sn 区分。
                    // 候选**不在协议里**(客户端用本地配置 StaticConfigure.PVEMission.Votes), 所以本地算。
                    // 只有本人开窗; 关窗信号是 1093(PK 结束), 不是 5310。
                    case 5309:
                        {
                            var d = ByteBuf.ReadObject<VoteC2S>(e.Data);
                            if (d == null) return null;
                            long offerSn = d.Info != null ? d.Info.Sn : 0;
                            if (offerSn != 0)
                                return "AssistVoteAnswer{sn=" + offerSn + "}";
                            var voteIds = ToList(d.VoteIds);
                            if (voteIds.Count == 0)
                                return "AssistVoteOffer{VoteIds 为空, 客户端也不开窗}";
                            long self = _selfId != null ? _selfId() : 0;
                            if (self != 0 && e.PlayerId != self)
                                return "AssistVoteOffer{不是我的窗口, 忽略}";
                            int rightId, leftId, centerId;
                            if (!GameProbe.TrySelfAssistVote(out rightId, out leftId, out centerId))
                                return "AssistVoteOffer{读不到本地投票配置(地图/配置对不上), 不开窗}";
                            _tracker.OnAssistVoteOffer(e.PlayerId, new int[] { rightId, leftId, centerId }, e.Sn, now);
                            return "AssistVoteOffer{voteIds=[" + Join(voteIds) + "], 左=" + leftId +
                                   ", 右=" + rightId + ", 中=" + centerId + "}";
                        }

                    case 5310:
                        {
                            var d = ByteBuf.ReadObject<VoteS2C>(e.Data);
                            if (d == null) return null;
                            // 只是"某人确认了", 窗口还得等 1093 才关
                            return "AssistVoteResult{playerId=" + d.PlayerId + ", selectId=" + d.SelectId + "}";
                        }

                    case 5312:
                        {
                            var d = ByteBuf.ReadObject<VoteSelectS2C>(e.Data);
                            if (d == null) return null;
                            return "AssistVoteSelect{playerId=" + d.PlayerId + ", selectId=" + d.SelectId + "}";
                        }

                    case 1093:
                        {
                            // PkAfterVoteS2C 没有 PlayerId, 所以关窗不认人
                            _tracker.OnAssistVoteDone(0, now);
                            return "AssistVoteOver{1093 PK 结束}";
                        }

                    case 5068:
                        {
                            var d = ByteBuf.ReadObject<ThrowDiceResultS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnSelectPointDone(e.PlayerId, now);
                            return "SelectPointResult{playerId=" + d.PlayerId + ", maxPoint=" + d.MaxPoint +
                                   ", point=" + d.Point + "}";
                        }

                    // ---------- 建筑商店购买(5399 / 回执 5400) ----------
                    case 5399:
                        {
                            var d = ByteBuf.ReadObject<BuyPlantC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            if (answerSn != 0)
                                return "BuyPlantAnswer{sn=" + answerSn + ", isBuy=" + d.IsBuy + "}";
                            _tracker.OnBuyPlantOffer(e.PlayerId, d.Gold, e.Sn, now);
                            return "BuyPlantOffer{gold=" + d.Gold + ", candidateNum=" + d.CandidateNum + "}";
                        }

                    case 5400:
                        {
                            var d = ByteBuf.ReadObject<BuyPlantS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnBuyPlantDone(e.PlayerId, now);
                            return "BuyPlantResult{playerId=" + d.PlayerId + ", isBuy=" + d.IsBuy + "}";
                        }

                    // ---------- 建筑商店选卡(5401 / 回执 5402) ----------
                    case 5401:
                        {
                            var d = ByteBuf.ReadObject<SelectPlantCardC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            var cards = ToList(d.CardIds);
                            if (answerSn != 0)
                                return "SelectPlantCardAnswer{sn=" + answerSn + ", idx=" + d.Idx + "}";
                            if (cards.Count > 0) _tracker.OnSelectPlantCardOffer(e.PlayerId, cards, e.Sn, now);
                            return "SelectPlantCardOffer{cards=[" + Join(cards) + "]}";
                        }

                    case 5402:
                        {
                            var d = ByteBuf.ReadObject<SelectPlantCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnSelectPlantCardDone(e.PlayerId, now);
                            return "SelectPlantCardResult{playerId=" + d.PlayerId + ", cardId=" + d.CardId + "}";
                        }

                    // ---------- 通用选卡(5403 / 回执 5404) ----------
                    case 5403:
                        {
                            var d = ByteBuf.ReadObject<SelectCardC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            var cards = ToList(d.CardIds);
                            if (answerSn != 0)
                                return "SelectCardAnswer{sn=" + answerSn + ", idx=" + d.Idx + "}";
                            if (cards.Count > 0) _tracker.OnSelectCardOffer(e.PlayerId, cards, e.Sn, now);
                            return "SelectCardOffer{cards=[" + Join(cards) + "]}";
                        }

                    case 5404:
                        {
                            var d = ByteBuf.ReadObject<SelectCardS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnSelectCardDone(e.PlayerId, now);
                            return "SelectCardResult{playerId=" + d.PlayerId + ", cardId=" + d.CardId + "}";
                        }

                    // ---------- 筹码争夺(5413 / 回执 5414 / PK结束 5417) ----------
                    case 5413:
                        {
                            var d = ByteBuf.ReadObject<RelicContendC2S>(e.Data);
                            if (d == null) return null;
                            long answerSn = d.Info != null ? d.Info.Sn : 0;
                            var relics = ToList(d.RelicIds);
                            if (answerSn != 0)
                                return "RelicContendAnswer{sn=" + answerSn + "}";
                            if (relics.Count > 0) _tracker.OnRelicContendOffer(e.PlayerId, relics, e.Sn, now);
                            return "RelicContendOffer{relics=[" + Join(relics) + "]}";
                        }

                    case 5414:
                        {
                            var d = ByteBuf.ReadObject<RelicContendS2C>(e.Data);
                            if (d == null) return null;
                            _tracker.OnRelicContendDone(d.PlayerId, now);
                            return "RelicContendResult{playerId=" + d.PlayerId + "}";
                        }

                    case 5417:
                        {
                            _tracker.OnRelicContendDone(0, now);
                            return "RelicContendPkEnd";
                        }

                    default:
                        return null; // 未知动作: 只记 id/sn/pid/长度, 保留原始可见性
                }
            }
            catch
            {
                return null; // 解码失败不影响记录(仍然有 id/sn/pid/len)
            }
        }

        private string HandleEmptyPayload(RawActionEvent e, long now)
        {
            switch (e.Id)
            {
                case 5055:
                    return "UseEffectCardOffer{len=0}";
                case 5073:
                    _tracker.OnQuickCardOffer(e.PlayerId, 0, 0, e.Sn, now);
                    return "QuickCardOffer{len=0}";
                case 5075:
                    _tracker.OnAbandonCardOffer(e.PlayerId, e.Sn, now);
                    return "AbandonCardOffer{len=0}";
                case 5021:
                    return "ThrowDice{len=0}";
                case 5035:
                    _tracker.OnFightCardOffer(e.PlayerId, e.Sn, now);
                    return "FightCardOffer{len=0}";
                case 5037:
                    _tracker.OnBattleDiceOffer(e.PlayerId, e.Sn, now);
                    return "BattleDiceOffer{len=0}";
                case 5039:
                    _tracker.OnFightChoiceOffer(e.PlayerId, false, e.Sn, now);
                    return "FightChoice{noDodge=false, len=0}";
                case 5083:
                    return HandleGambleDice(e, now);
                case 5399:
                    _tracker.OnBuyPlantOffer(e.PlayerId, 0, e.Sn, now);
                    return "BuyPlantOffer{len=0}";
                case 5417:
                    _tracker.OnRelicContendDone(0, now);
                    return "RelicContendPkEnd{len=0}";
                case 5043:
                    return "MoveAgainOffer{len=0}";
                case 5049:
                    return "RollGoldOffer{len=0}";
                case 5053:
                    return "TriggerEventOffer{len=0}";
                case 5059:
                    return "BombThrowDiceOffer{len=0}";
                case 5071:
                    return "TriggerDestinyOffer{len=0}";
                default:
                    return null;
            }
        }

        private string HandleGambleDice(RawActionEvent e, long now)
        {
            long answerSn = 0;
            int devPoint = 0;
            if (e.Data != null && e.Data.Length > 0)
            {
                var d = ByteBuf.ReadObject<GambleThrowDicC2S>(e.Data);
                if (d != null)
                {
                    answerSn = d.Info != null ? d.Info.Sn : 0;
                    devPoint = d.DevPoint;
                }
            }
            if (answerSn != 0)
                return "GambleDiceAnswer{sn=" + answerSn + ", devPoint=" + devPoint + "}";
            bool inHall, canAct;
            if (!GameProbe.TrySelfGambleHall(out inHall, out canAct))
                return "GambleDiceOffer{读不到房间/大厅, 不开窗}";
            if (!inHall)
                return "GambleDiceOffer{我不在大厅里(客户端也不会发上行), 不开窗}";
            _tracker.OnGambleDiceOffer(e.PlayerId, e.Sn, canAct, now);
            return "GambleDiceOffer{canAct=" + canAct + "}";
        }

        private static List<int> ToList(IEnumerable<int> src)
        {
            var list = new List<int>();
            if (src == null) return list;
            foreach (var v in src) list.Add(v);
            return list;
        }

        /// <summary>
        /// 从赌场大厅(<c>party.model.Gamble</c>)里找某个玩家的 role(找不到返回 null)。
        /// 全限定类型名是故意的: 加 <c>using party.model;</c> 会让 <c>Action</c> 与 <c>System.Action</c> 冲突。
        /// </summary>
        private static party.model.GambleRole FindGambleRole(party.model.Gamble hall, long playerId)
        {
            try
            {
                if (hall == null || hall.Roles == null || playerId == 0) return null;
                for (int i = 0; i < hall.Roles.Count; i++)
                {
                    var r = hall.Roles[i];
                    if (r != null && r.PlayerId == playerId) return r;
                }
            }
            catch { }
            return null;
        }

        private static List<bool> ToBoolList(IEnumerable<bool> src)
        {
            var list = new List<bool>();
            if (src == null) return list;
            foreach (var v in src) list.Add(v);
            return list;
        }

        private static string Join(List<int> ids)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(ids[i]);
            }
            return sb.ToString();
        }

        private static string JoinFlags(List<bool> flags)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < flags.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(flags[i] ? "1" : "0");
            }
            return sb.ToString();
        }
    }
}
