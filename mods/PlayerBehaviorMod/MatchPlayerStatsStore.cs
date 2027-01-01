using System;
using System.Collections.Generic;

namespace PlayerBehaviorMod
{
    /// <summary>单名玩家在本局中的实时行为数据快照（值类型，便于 UI 无锁读取）。</summary>
    internal readonly struct PlayerMatchStats
    {
        public readonly long PlayerId;
        public readonly int EffectiveDamage;
        public readonly int RawDamage;
        public readonly int TotalGoldEarned;
        public readonly int TransferGoldSent;
        public readonly int TransferGoldReceived;
        public readonly int MonstersKilled;
        public readonly int TimesKnockedDown;
        public readonly int CardsPlayed;
        public readonly int StepsWalked;

        public PlayerMatchStats(
            long playerId,
            int effectiveDamage,
            int rawDamage,
            int totalGoldEarned,
            int transferGoldSent,
            int transferGoldReceived,
            int monstersKilled,
            int timesKnockedDown,
            int cardsPlayed = 0,
            int stepsWalked = 0)
        {
            PlayerId = playerId;
            EffectiveDamage = effectiveDamage;
            RawDamage = rawDamage;
            TotalGoldEarned = totalGoldEarned;
            TransferGoldSent = transferGoldSent;
            TransferGoldReceived = transferGoldReceived;
            MonstersKilled = monstersKilled;
            TimesKnockedDown = timesKnockedDown;
            CardsPlayed = cardsPlayed;
            StepsWalked = stepsWalked;
        }
    }

    /// <summary>
    /// 本局玩家实时数据仓库（线程安全、零 Unity / 游戏程序集依赖，可直接离线单测）。
    ///
    /// <para>
    /// 统计维度与口径（与 AstralParty.Toys 复盘分析器保持一致）：
    /// 1. 伤害：同时记录「有效伤害」（单次取 min(-RealChangeHp, max(0, OriHp))）与「原始伤害」（-RealChangeHp），
    ///    排除共享血量 Boss 镜像伤害（Buff 10131102 / 10141201）、排除自伤，并支持战斗追击归属修正；
    /// 2. 累计获得星币：累加所有星币正向变动（ChangeGold &gt; 0）；
    /// 3. 转账星币：同时记录「转出」与「收到」，覆盖 PVE 商店 ATM（Cause=ShopBuy）与汉娜技能转账（Skill 30512）；
    /// 4. 击倒怪物：按怪物实体唯一 ID 一次性去重，兼顾 HP 归零与 KillMessage/ReplayDie 补全归属；
    /// 5. 被击倒次数：基于英雄存活→倒地边沿状态机，覆盖战斗、技能、毒/灼烧、地形、炸弹等全部倒地途径；
    /// 6. 出牌数量：独立累加效果牌、战斗牌与快速跟牌（不含主动技能，不受历史记录条数上限裁剪影响），
    ///    与服务端 <c>ConditionalInfo.UseCard</c> 口径一致；
    /// 7. 累计步数：累加 <c>MoveS2C.NodeIds.Count</c>（不含传送与未走完的骰点），
    ///    与服务端 <c>ConditionalInfo.MovePoint</c> / <c>PlayerFinishAchieve.MovePoint</c> 口径一致。
    /// </para>
    /// </summary>
    internal sealed class MatchPlayerStatsStore
    {
        // 与 party.protocol.CauseOrigin.Types.source 枚举值一致
        public const int CauseUnknown = 0;
        public const int CauseSkill = 1;
        public const int CauseCard = 2;
        public const int CauseHeroBuff = 7;
        public const int CauseBombDie = 10;
        public const int CauseBattle = 12;
        public const int CauseShopBuy = 14;

        // 共享血量 Boss 镜像伤害 Buff（狮鹫 / 平台）
        public const int SharedHpBuffLion = 10131102;
        public const int SharedHpBuffPlatform = 10141201;

        // 汉娜主动转账技能 ID
        public const int SkillHannahTransfer = 30512;

        private sealed class MutableStats
        {
            public int EffectiveDamage;
            public int RawDamage;
            public int TotalGoldEarned;
            public int TransferGoldSent;
            public int TransferGoldReceived;
            public int MonstersKilled;
            public int TimesKnockedDown;
            public int CardsPlayed;
            public int StepsWalked;
            public bool HasLiveEvent;
            public bool CondSeeded;
        }

        private sealed class EndedBattleInfo
        {
            public long AttackerId;
            public long DefenderId;
            public long AttackerChainAttacker;
            public int AttackerChainDamage;
            public bool AttackerChainConsumed;
            public long DefenderChainAttacker;
            public int DefenderChainDamage;
            public bool DefenderChainConsumed;
        }

        private readonly object _gate = new object();
        private readonly HashSet<long> _heroIds = new HashSet<long>();
        private readonly HashSet<long> _monsterIds = new HashSet<long>();
        private readonly Dictionary<long, bool> _heroAlive = new Dictionary<long, bool>();
        private readonly Dictionary<long, MutableStats> _stats = new Dictionary<long, MutableStats>();
        private readonly Dictionary<long, int> _buffByUniqueId = new Dictionary<long, int>();
        private readonly Dictionary<long, long> _battleInitiators = new Dictionary<long, long>();
        private readonly Dictionary<long, EndedBattleInfo> _endedBattles = new Dictionary<long, EndedBattleInfo>();
        private readonly Dictionary<long, long> _monsterKillCredited = new Dictionary<long, long>();

        // PVE 商店 ATM 转账会拆成连续两条 UpdateHeroAttrS2C（Cause=ShopBuy）：
        // 先给转出方下发负值扣款（actor==sender, chg=-N），紧接着给收款方下发正值加钱（actor==receiver, chg=+N）。
        // 缓存最近一次 ShopBuy 扣款用于与紧邻的 ShopBuy 加钱配对，精准归属实时转出方。
        private long _goldEventSeq;
        private long _pendingShopDebitPlayerId;
        private int _pendingShopDebitAmount;
        private long _pendingShopDebitSeq;

        private long _version;

        public long Version
        {
            get { lock (_gate) return _version; }
        }

        public void Reset()
        {
            lock (_gate)
            {
                _heroIds.Clear();
                _monsterIds.Clear();
                _heroAlive.Clear();
                _stats.Clear();
                _buffByUniqueId.Clear();
                _battleInitiators.Clear();
                _endedBattles.Clear();
                _monsterKillCredited.Clear();
                _goldEventSeq = 0;
                _pendingShopDebitPlayerId = 0;
                _pendingShopDebitAmount = 0;
                _pendingShopDebitSeq = 0;
                _version++;
            }
        }

        /// <summary>登记英雄实体及其初始存活状态。</summary>
        public void RegisterHero(long playerId, bool isAlive, bool forceAliveState = false)
        {
            if (playerId == 0) return;
            lock (_gate)
            {
                _monsterIds.Remove(playerId);
                bool added = _heroIds.Add(playerId);
                if (forceAliveState || !_heroAlive.ContainsKey(playerId))
                {
                    _heroAlive[playerId] = isAlive;
                }
                if (!_stats.ContainsKey(playerId))
                {
                    _stats[playerId] = new MutableStats();
                }
                if (added) _version++;
            }
        }

        /// <summary>登记怪物实体（每只刷出的怪物都有唯一 ID）。</summary>
        public void RegisterMonster(long monsterId)
        {
            if (monsterId == 0) return;
            lock (_gate)
            {
                if (_heroIds.Contains(monsterId)) return;
                _monsterIds.Add(monsterId);
            }
        }

        /// <summary>登记 Buff 实例唯一 ID 到 Buff 配置 ID 的映射（用于识别共享血量 Boss 镜像伤害）。</summary>
        public void RegisterBuff(long uniqueId, int buffId)
        {
            if (uniqueId <= 0 || buffId <= 0) return;
            lock (_gate)
            {
                _buffByUniqueId[uniqueId] = buffId;
            }
        }

        /// <summary>
        /// 断线重连或中途观战切入时，从服务端同步的 <c>Hero.Cond</c> 快照种子化基线。
        /// 仅在该玩家尚未收到任何本局增量事件且尚未种子化时生效，避免覆盖实时统计或重复叠加。
        /// </summary>
        public void TrySeedFromCond(
            long playerId,
            int condTotalDamage,
            int condGoldEarned,
            int condTransferSent,
            int condMonsterKills,
            int condDeaths,
            int condCardsPlayed = 0,
            int condStepsWalked = 0)
        {
            if (playerId == 0) return;
            lock (_gate)
            {
                MutableStats st = GetOrCreateStatsLocked(playerId);
                if (st.CondSeeded || st.HasLiveEvent) return;

                if (condTotalDamage <= 0 &&
                    condGoldEarned <= 0 &&
                    condTransferSent <= 0 &&
                    condMonsterKills <= 0 &&
                    condDeaths <= 0 &&
                    condCardsPlayed <= 0 &&
                    condStepsWalked <= 0)
                {
                    return;
                }

                st.CondSeeded = true;
                if (condTotalDamage > 0)
                {
                    st.EffectiveDamage = Math.Max(st.EffectiveDamage, condTotalDamage);
                    st.RawDamage = Math.Max(st.RawDamage, condTotalDamage);
                }
                if (condGoldEarned > 0) st.TotalGoldEarned = Math.Max(st.TotalGoldEarned, condGoldEarned);
                if (condTransferSent > 0) st.TransferGoldSent = Math.Max(st.TransferGoldSent, condTransferSent);
                if (condMonsterKills > 0) st.MonstersKilled = Math.Max(st.MonstersKilled, condMonsterKills);
                if (condDeaths > 0) st.TimesKnockedDown = Math.Max(st.TimesKnockedDown, condDeaths);
                if (condCardsPlayed > 0) st.CardsPlayed = Math.Max(st.CardsPlayed, condCardsPlayed);
                if (condStepsWalked > 0) st.StepsWalked = Math.Max(st.StepsWalked, condStepsWalked);
                _version++;
            }
        }

        /// <summary>
        /// 断线重连（SyncRoomS2C）、回放快照（1113）或结算（GameFinishS2C）到达时，
        /// 用服务端权威统计按单调不减原则对账补齐离线期间丢失的增量。
        /// </summary>
        public void ReconcileFromServerStats(
            long playerId,
            int serverTotalDamage,
            int serverGoldEarned,
            int serverTransferSent,
            int serverMonsterKills,
            int serverDeaths,
            int serverCardsPlayed = 0,
            int serverStepsWalked = 0)
        {
            if (playerId == 0) return;
            lock (_gate)
            {
                MutableStats st = GetOrCreateStatsLocked(playerId);
                bool changed = false;

                if (serverTotalDamage > st.RawDamage)
                {
                    int missed = serverTotalDamage - st.RawDamage;
                    st.RawDamage = serverTotalDamage;
                    st.EffectiveDamage = Math.Min(serverTotalDamage, st.EffectiveDamage + missed);
                    changed = true;
                }
                if (serverGoldEarned > st.TotalGoldEarned)
                {
                    st.TotalGoldEarned = serverGoldEarned;
                    changed = true;
                }
                if (serverTransferSent > st.TransferGoldSent)
                {
                    st.TransferGoldSent = serverTransferSent;
                    changed = true;
                }
                if (serverMonsterKills > st.MonstersKilled)
                {
                    st.MonstersKilled = serverMonsterKills;
                    changed = true;
                }
                if (serverDeaths > st.TimesKnockedDown)
                {
                    st.TimesKnockedDown = serverDeaths;
                    changed = true;
                }
                if (serverCardsPlayed > st.CardsPlayed)
                {
                    st.CardsPlayed = serverCardsPlayed;
                    changed = true;
                }
                if (serverStepsWalked > st.StepsWalked)
                {
                    st.StepsWalked = serverStepsWalked;
                    changed = true;
                }

                if (changed)
                {
                    st.CondSeeded = true;
                    _version++;
                }
            }
        }

        /// <summary>导出全部玩家的当前统计快照（用于本地断点缓存持久化）。</summary>
        public List<PlayerMatchStats> ExportAllStats()
        {
            lock (_gate)
            {
                var list = new List<PlayerMatchStats>(_stats.Count);
                foreach (KeyValuePair<long, MutableStats> kv in _stats)
                {
                    MutableStats st = kv.Value;
                    list.Add(new PlayerMatchStats(
                        kv.Key,
                        st.EffectiveDamage,
                        st.RawDamage,
                        st.TotalGoldEarned,
                        st.TransferGoldSent,
                        st.TransferGoldReceived,
                        st.MonstersKilled,
                        st.TimesKnockedDown,
                        st.CardsPlayed,
                        st.StepsWalked));
                }
                return list;
            }
        }

        /// <summary>从同局本地缓存恢复崩溃/重启前的统计基线（仅按最大值合并，不会覆盖更高值）。</summary>
        public void RestoreSnapshot(IReadOnlyList<PlayerMatchStats> items)
        {
            if (items == null || items.Count == 0) return;
            lock (_gate)
            {
                bool changed = false;
                for (int i = 0; i < items.Count; i++)
                {
                    PlayerMatchStats item = items[i];
                    if (item.PlayerId == 0) continue;
                    _heroIds.Add(item.PlayerId);
                    MutableStats st = GetOrCreateStatsLocked(item.PlayerId);
                    bool itemChanged = false;
                    if (item.EffectiveDamage > st.EffectiveDamage) { st.EffectiveDamage = item.EffectiveDamage; itemChanged = true; }
                    if (item.RawDamage > st.RawDamage) { st.RawDamage = item.RawDamage; itemChanged = true; }
                    if (item.TotalGoldEarned > st.TotalGoldEarned) { st.TotalGoldEarned = item.TotalGoldEarned; itemChanged = true; }
                    if (item.TransferGoldSent > st.TransferGoldSent) { st.TransferGoldSent = item.TransferGoldSent; itemChanged = true; }
                    if (item.TransferGoldReceived > st.TransferGoldReceived) { st.TransferGoldReceived = item.TransferGoldReceived; itemChanged = true; }
                    if (item.MonstersKilled > st.MonstersKilled) { st.MonstersKilled = item.MonstersKilled; itemChanged = true; }
                    if (item.TimesKnockedDown > st.TimesKnockedDown) { st.TimesKnockedDown = item.TimesKnockedDown; itemChanged = true; }
                    if (item.CardsPlayed > st.CardsPlayed) { st.CardsPlayed = item.CardsPlayed; itemChanged = true; }
                    if (item.StepsWalked > st.StepsWalked) { st.StepsWalked = item.StepsWalked; itemChanged = true; }
                    if (itemChanged)
                    {
                        st.HasLiveEvent = true;
                        changed = true;
                    }
                }
                if (changed) _version++;
            }
        }

        /// <summary>记录战斗快照（用于战斗追击伤害归属修正及缺失 Killer 的回退归属）。</summary>
        public void RecordBattleSnapshot(
            long battleId,
            long attackerId,
            long defenderId,
            long attackerChainAttacker,
            int attackerChainDamage,
            long defenderChainAttacker,
            int defenderChainDamage,
            bool isEnd)
        {
            if (battleId == 0) return;
            lock (_gate)
            {
                if (attackerId != 0 && !_battleInitiators.ContainsKey(battleId))
                {
                    _battleInitiators[battleId] = attackerId;
                }

                if (!isEnd) return;

                _endedBattles[battleId] = new EndedBattleInfo
                {
                    AttackerId = attackerId,
                    DefenderId = defenderId,
                    AttackerChainAttacker = attackerChainAttacker,
                    AttackerChainDamage = attackerChainDamage,
                    DefenderChainAttacker = defenderChainAttacker,
                    DefenderChainDamage = defenderChainDamage
                };
            }
        }

        /// <summary>记录单条星币变化（来自 UpdateHeroAttrS2C / HeroSkillMoveEffectS2C）。</summary>
        public void RecordGoldChange(long actorId, int causeSource, long causeId, long targetId, int changeGold)
        {
            if (changeGold == 0 || targetId == 0) return;

            lock (_gate)
            {
                if (!_heroIds.Contains(targetId)) return;

                _goldEventSeq++;

                if (changeGold < 0)
                {
                    if (causeSource == CauseShopBuy)
                    {
                        _pendingShopDebitPlayerId = targetId;
                        _pendingShopDebitAmount = -changeGold;
                        _pendingShopDebitSeq = _goldEventSeq;
                    }
                    return;
                }

                MutableStats receiver = GetOrCreateStatsLocked(targetId);
                receiver.TotalGoldEarned += changeGold;
                receiver.HasLiveEvent = true;

                // 与 AstralParty.Toys 复盘分析器一致：Cause=ShopBuy 的正向星币变化即 PVE 商店 ATM 转账收款
                // （真实协议中收款帧的 actorId 就是收款人自己，不能用 targetId != actorId 过滤）。
                bool isShopTransfer = causeSource == CauseShopBuy;
                bool isSkillTransfer = causeSource == CauseSkill
                    && causeId == SkillHannahTransfer
                    && actorId != 0
                    && _heroIds.Contains(actorId)
                    && targetId != actorId;

                if (isShopTransfer)
                {
                    receiver.TransferGoldReceived += changeGold;

                    long senderId = 0;
                    if (actorId != 0 && actorId != targetId && _heroIds.Contains(actorId))
                    {
                        senderId = actorId;
                    }
                    else if (_pendingShopDebitPlayerId != 0
                        && _pendingShopDebitPlayerId != targetId
                        && _pendingShopDebitAmount == changeGold
                        && (_goldEventSeq - _pendingShopDebitSeq) <= 4)
                    {
                        senderId = _pendingShopDebitPlayerId;
                        _pendingShopDebitPlayerId = 0;
                        _pendingShopDebitAmount = 0;
                    }

                    if (senderId != 0)
                    {
                        MutableStats sender = GetOrCreateStatsLocked(senderId);
                        sender.TransferGoldSent += changeGold;
                        sender.HasLiveEvent = true;
                    }
                }
                else if (isSkillTransfer)
                {
                    receiver.TransferGoldReceived += changeGold;

                    MutableStats sender = GetOrCreateStatsLocked(actorId);
                    sender.TransferGoldSent += changeGold;
                    sender.HasLiveEvent = true;
                }

                _version++;
            }
        }

        /// <summary>记录单条生命值变化（来自 UpdateHeroAttrS2C / HeroSkillMoveEffectS2C）。</summary>
        public void RecordHpChange(
            long actorId,
            int causeSource,
            long causeId,
            long targetId,
            int oriHp,
            int currHp,
            int realHp,
            int realChangeHp,
            long killerId)
        {
            if (targetId == 0) return;

            lock (_gate)
            {
                bool isTargetHero = _heroIds.Contains(targetId);
                bool isTargetMonster = !isTargetHero && _monsterIds.Contains(targetId);

                // 正向回血或复活：刷新英雄存活状态
                if (realChangeHp > 0 || currHp > 0 || realHp > 0)
                {
                    if (isTargetHero)
                    {
                        _heroAlive[targetId] = true;
                    }
                }

                if (realChangeHp >= 0) return;

                bool changed = false;
                int rawDamage = -realChangeHp;
                int clampedOriHp = Math.Max(0, oriHp);
                int effectiveDamage = Math.Min(rawDamage, clampedOriHp);
                long resolvedKiller = ResolveDamageAttributionLocked(actorId, causeSource, causeId, targetId, realChangeHp, killerId);
                bool isSharedHpMirror = IsSharedHpMirrorLocked(causeSource, causeId);

                // 1. 累计伤害（有效伤害 + 原始伤害），排除共享血量镜像伤害与自伤
                if (!isSharedHpMirror && resolvedKiller != 0 && _heroIds.Contains(resolvedKiller) && resolvedKiller != targetId)
                {
                    MutableStats dealer = GetOrCreateStatsLocked(resolvedKiller);
                    dealer.RawDamage += rawDamage;
                    if (effectiveDamage > 0) dealer.EffectiveDamage += effectiveDamage;
                    dealer.HasLiveEvent = true;
                    changed = true;
                }

                // 2. 判定本次掉血是否致死（注意：RealHp == 0 可能是未提供，须结合 CurrHp 与 OriHp）
                bool isStillAlive = realHp > 0 || currHp > 0;
                if (!isStillAlive)
                {
                    if (isTargetHero)
                    {
                        bool wasAlive = !_heroAlive.TryGetValue(targetId, out bool prev) || prev;
                        if (wasAlive && (clampedOriHp > 0 || prev))
                        {
                            _heroAlive[targetId] = false;
                            MutableStats victim = GetOrCreateStatsLocked(targetId);
                            victim.TimesKnockedDown++;
                            victim.HasLiveEvent = true;
                            changed = true;
                        }
                    }
                    else if (isTargetMonster)
                    {
                        // 怪物实体只死一次；若此处尚无有效 Killer，则标记为 0 等待 KillMessageS2C 补全
                        if (!_monsterKillCredited.ContainsKey(targetId))
                        {
                            if (resolvedKiller != 0 && _heroIds.Contains(resolvedKiller))
                            {
                                _monsterKillCredited[targetId] = resolvedKiller;
                                MutableStats killer = GetOrCreateStatsLocked(resolvedKiller);
                                killer.MonstersKilled++;
                                killer.HasLiveEvent = true;
                                changed = true;
                            }
                            else
                            {
                                _monsterKillCredited[targetId] = 0;
                            }
                        }
                    }
                }

                if (changed) _version++;
            }
        }

        /// <summary>记录击杀广播（KillMessageS2C / ReplayDieS2C），用于补全怪物击杀归属与倒地兜底。</summary>
        public void RecordKillMessage(long attackerId, long victimId)
        {
            if (victimId == 0) return;

            lock (_gate)
            {
                bool changed = false;
                if (_heroIds.Contains(victimId))
                {
                    bool wasAlive = !_heroAlive.TryGetValue(victimId, out bool prev) || prev;
                    if (wasAlive)
                    {
                        _heroAlive[victimId] = false;
                        MutableStats victim = GetOrCreateStatsLocked(victimId);
                        victim.TimesKnockedDown++;
                        victim.HasLiveEvent = true;
                        changed = true;
                    }
                }
                else
                {
                    // 非英雄实体视为怪物；按实体 ID 一次性去重，允许从 0 补全真实击杀者
                    _monsterIds.Add(victimId);
                    if (attackerId != 0 && _heroIds.Contains(attackerId))
                    {
                        if (!_monsterKillCredited.TryGetValue(victimId, out long prevKiller) || prevKiller == 0)
                        {
                            _monsterKillCredited[victimId] = attackerId;
                            MutableStats killer = GetOrCreateStatsLocked(attackerId);
                            killer.MonstersKilled++;
                            killer.HasLiveEvent = true;
                            changed = true;
                        }
                    }
                }

                if (changed) _version++;
            }
        }

        /// <summary>记录一次真实出牌（效果牌 / 战斗牌 / 快速跟牌；不含主动技能）。</summary>
        public void RecordCardPlayed(long playerId)
        {
            if (playerId == 0) return;
            lock (_gate)
            {
                if (!_heroIds.Contains(playerId)) return;
                MutableStats st = GetOrCreateStatsLocked(playerId);
                st.CardsPlayed++;
                st.HasLiveEvent = true;
                _version++;
            }
        }

        /// <summary>记录一段真实棋盘移动步数（来自 <c>MoveS2C.NodeIds.Count</c>，不含传送）。</summary>
        public void RecordStepsWalked(long playerId, int steps)
        {
            if (playerId == 0 || steps <= 0) return;
            lock (_gate)
            {
                if (!_heroIds.Contains(playerId)) return;
                MutableStats st = GetOrCreateStatsLocked(playerId);
                st.StepsWalked += steps;
                st.HasLiveEvent = true;
                _version++;
            }
        }

        /// <summary>读取指定玩家的实时数据快照。</summary>
        public PlayerMatchStats GetPlayerStats(long playerId)
        {
            if (playerId == 0) return default;
            lock (_gate)
            {
                if (!_stats.TryGetValue(playerId, out MutableStats st))
                {
                    return new PlayerMatchStats(playerId, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                }
                return new PlayerMatchStats(
                    playerId,
                    st.EffectiveDamage,
                    st.RawDamage,
                    st.TotalGoldEarned,
                    st.TransferGoldSent,
                    st.TransferGoldReceived,
                    st.MonstersKilled,
                    st.TimesKnockedDown,
                    st.CardsPlayed,
                    st.StepsWalked);
            }
        }

        private long ResolveDamageAttributionLocked(long actorId, int causeSource, long causeId, long targetId, int realChangeHp, long killerId)
        {
            long resolved = killerId;
            if (causeSource == CauseBattle && causeId != 0)
            {
                if (_endedBattles.TryGetValue(causeId, out EndedBattleInfo battle))
                {
                    if (targetId == battle.DefenderId &&
                        battle.DefenderChainAttacker > 0 &&
                        !battle.DefenderChainConsumed &&
                        realChangeHp == battle.DefenderChainDamage)
                    {
                        resolved = battle.DefenderChainAttacker;
                        battle.DefenderChainConsumed = true;
                    }
                    else if (targetId == battle.AttackerId &&
                             battle.AttackerChainAttacker > 0 &&
                             !battle.AttackerChainConsumed &&
                             realChangeHp == battle.AttackerChainDamage)
                    {
                        resolved = battle.AttackerChainAttacker;
                        battle.AttackerChainConsumed = true;
                    }
                }

                if (resolved == 0 && _battleInitiators.TryGetValue(causeId, out long initId) && targetId != initId)
                {
                    resolved = initId;
                }
            }
            else if (resolved == 0 &&
                     (causeSource == CauseSkill || causeSource == CauseCard || causeSource == CauseBombDie) &&
                     actorId != 0 &&
                     actorId != targetId &&
                     _heroIds.Contains(actorId))
            {
                resolved = actorId;
            }
            return resolved;
        }

        private bool IsSharedHpMirrorLocked(int causeSource, long causeId)
        {
            if (causeSource != CauseHeroBuff || causeId <= 0) return false;
            return _buffByUniqueId.TryGetValue(causeId, out int buffId)
                && (buffId == SharedHpBuffLion || buffId == SharedHpBuffPlatform);
        }

        private MutableStats GetOrCreateStatsLocked(long playerId)
        {
            if (!_stats.TryGetValue(playerId, out MutableStats st))
            {
                st = new MutableStats();
                _stats[playerId] = st;
            }
            return st;
        }
    }
}
