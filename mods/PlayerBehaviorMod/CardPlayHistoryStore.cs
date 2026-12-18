using System;
using System.Collections.Generic;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 玩家行为统计面板页签标识。
    /// 后续新增行为维度（如骰子/商店/筹码/伤害）时在此追加并向面板注册新模块即可。
    /// </summary>
    internal enum BehaviorTabId
    {
        CardHistory = 0,
        MatchStats = 1
    }

    /// <summary>出牌记录类别。</summary>
    internal enum CardPlayKind
    {
        EffectCard = 0,
        BattleAttack = 1,
        BattleDefend = 2,
        BattleCard = 3,
        QuickCard = 4,
        Skill = 5
    }

    /// <summary>出牌记录筛选模式。</summary>
    internal enum CardHistoryFilterMode
    {
        OthersOnly = 0,
        All = 1,
        SinglePlayer = 2
    }

    /// <summary>出牌记录筛选条件（值类型，零分配）。</summary>
    internal readonly struct CardHistoryFilter : IEquatable<CardHistoryFilter>
    {
        public readonly CardHistoryFilterMode Mode;
        public readonly long TargetPlayerId;

        public CardHistoryFilter(CardHistoryFilterMode mode, long targetPlayerId = 0)
        {
            Mode = mode;
            TargetPlayerId = mode == CardHistoryFilterMode.SinglePlayer ? targetPlayerId : 0;
        }

        public static CardHistoryFilter OthersOnly => new CardHistoryFilter(CardHistoryFilterMode.OthersOnly);
        public static CardHistoryFilter All => new CardHistoryFilter(CardHistoryFilterMode.All);
        public static CardHistoryFilter ForPlayer(long playerId) => new CardHistoryFilter(CardHistoryFilterMode.SinglePlayer, playerId);

        public bool Matches(long recordPlayerId, long selfPlayerId)
        {
            switch (Mode)
            {
                case CardHistoryFilterMode.OthersOnly:
                    return selfPlayerId == 0 || recordPlayerId != selfPlayerId;
                case CardHistoryFilterMode.SinglePlayer:
                    return recordPlayerId == TargetPlayerId;
                default:
                    return true;
            }
        }

        public bool Equals(CardHistoryFilter other)
            => Mode == other.Mode && TargetPlayerId == other.TargetPlayerId;

        public override bool Equals(object obj)
            => obj is CardHistoryFilter other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((int)Mode * 397) ^ TargetPlayerId.GetHashCode();
            }
        }
    }

    /// <summary>单条出牌 / 技能记录。</summary>
    internal sealed class CardPlayRecord
    {
        public long Sequence { get; }
        public int Round { get; }
        public long PlayerId { get; }
        public CardPlayKind Kind { get; internal set; }
        public int CardId { get; internal set; }
        public int RawCardGuid { get; }
        public int OriginalCardId { get; }
        public long[] TargetPlayerIds { get; }
        public long RecordedUtcTicks { get; }

        public bool IsSkill => Kind == CardPlayKind.Skill;
        public bool IsResolved => CardId > 0;

        public CardPlayRecord(
            long sequence,
            int round,
            long playerId,
            CardPlayKind kind,
            int cardId,
            int rawCardGuid,
            int originalCardId,
            long[] targetPlayerIds,
            long recordedUtcTicks)
        {
            Sequence = sequence;
            Round = round;
            PlayerId = playerId;
            Kind = kind;
            CardId = cardId;
            RawCardGuid = rawCardGuid;
            OriginalCardId = originalCardId;
            TargetPlayerIds = targetPlayerIds ?? Array.Empty<long>();
            RecordedUtcTicks = recordedUtcTicks;
        }

        /// <summary>浅拷贝快照，供 UI 主线程安全读取。</summary>
        public CardPlayRecord CloneSnapshot()
        {
            return new CardPlayRecord(
                Sequence,
                Round,
                PlayerId,
                Kind,
                CardId,
                RawCardGuid,
                OriginalCardId,
                TargetPlayerIds,
                RecordedUtcTicks);
        }
    }

    /// <summary>单个玩家的出牌行为计数摘要。</summary>
    internal readonly struct PlayerCardSummary
    {
        public readonly long PlayerId;
        public readonly int TotalCount;
        public readonly int EffectCount;
        public readonly int BattleCount;
        public readonly int QuickCount;
        public readonly int SkillCount;

        public PlayerCardSummary(
            long playerId,
            int totalCount,
            int effectCount,
            int battleCount,
            int quickCount,
            int skillCount)
        {
            PlayerId = playerId;
            TotalCount = totalCount;
            EffectCount = effectCount;
            BattleCount = battleCount;
            QuickCount = quickCount;
            SkillCount = skillCount;
        }
    }

    /// <summary>
    /// 线程安全的单局出牌记录与对手战斗牌反查仓库（零 Unity / 游戏依赖，支持离线单元测试）。
    ///
    /// <para>
    /// 对手在战斗中出牌（<c>BattleUseCardS2C</c>）时，协议携带的是手牌实例 <c>Guid</c>，
    /// 而对手手牌在 <c>RoomHeroCardChangeS2C</c> 中被服务端掩码成负数。
    /// 本仓库同时维护来自可见手牌与 <c>BattleUpdate</c>（<c>BattleRole.UseCards</c> ↔ <c>CardCombatBonus.CardId</c>）
    /// 的 <c>(playerId, guid) → cardId</c> 映射，支持先收到战斗快照再收到出牌，以及先收到出牌再由战斗快照原地回填两种时序。
    /// </para>
    /// </summary>
    internal sealed class CardPlayHistoryStore
    {
        private readonly struct CardInstanceKey : IEquatable<CardInstanceKey>
        {
            public readonly long PlayerId;
            public readonly int Guid;

            public CardInstanceKey(long playerId, int guid)
            {
                PlayerId = playerId;
                Guid = guid;
            }

            public bool Equals(CardInstanceKey other) => PlayerId == other.PlayerId && Guid == other.Guid;
            public override bool Equals(object obj) => obj is CardInstanceKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked { return (PlayerId.GetHashCode() * 397) ^ Guid; }
            }
        }

        private readonly object _gate = new object();
        private readonly List<CardPlayRecord> _records = new List<CardPlayRecord>(64);
        private readonly Dictionary<CardInstanceKey, int> _handCardMap = new Dictionary<CardInstanceKey, int>();
        private readonly Dictionary<CardInstanceKey, int> _battleCardMap = new Dictionary<CardInstanceKey, int>();
        private readonly Dictionary<int, int> _anyOwnerCardMap = new Dictionary<int, int>();
        private readonly Dictionary<long, string> _entityNames = new Dictionary<long, string>();

        private int _maxRecords;
        private long _nextSequence;
        private long _version;
        private long _currentBattleAttackerId;
        private long _currentBattleDefenderId;

        public CardPlayHistoryStore(int maxRecords = PlayerBehaviorConfig.DefaultMaxRecordsValue)
        {
            _maxRecords = PlayerBehaviorConfig.ClampMaxRecords(maxRecords);
        }

        /// <summary>数据变更版本号（新增、回填、裁剪或重置时递增），供 UI 按需增量刷新。</summary>
        public long Version
        {
            get { lock (_gate) { return _version; } }
        }

        /// <summary>当前保留的总记录数（含未过滤项）。</summary>
        public int TotalCount
        {
            get { lock (_gate) { return _records.Count; } }
        }

        public void SetMaxRecords(int maxRecords)
        {
            int clamped = PlayerBehaviorConfig.ClampMaxRecords(maxRecords);
            lock (_gate)
            {
                _maxRecords = clamped;
                if (TrimToLimitLocked()) _version++;
            }
        }

        /// <summary>清空本局全部记录与反查表（切局 / 离开对局时调用）。</summary>
        public void Reset()
        {
            lock (_gate)
            {
                if (_records.Count == 0 && _handCardMap.Count == 0 && _battleCardMap.Count == 0 &&
                    _anyOwnerCardMap.Count == 0 && _entityNames.Count == 0 &&
                    _currentBattleAttackerId == 0 && _currentBattleDefenderId == 0)
                {
                    return;
                }

                _records.Clear();
                _handCardMap.Clear();
                _battleCardMap.Clear();
                _anyOwnerCardMap.Clear();
                _entityNames.Clear();
                _nextSequence = 0;
                _currentBattleAttackerId = 0;
                _currentBattleDefenderId = 0;
                _version++;
            }
        }

        /// <summary>
        /// 登记本局实体（玩家或 PVE 怪物/Boss）的人类可读名称。
        /// 怪物阵亡后会移出 BattleLogic.PlayerDatas，预先缓存可确保历史记录中始终显示可读名称。
        /// </summary>
        public void RegisterEntityName(long entityId, string displayName)
        {
            if (entityId == 0 || string.IsNullOrWhiteSpace(displayName)) return;
            string trimmed = displayName.Trim();
            lock (_gate)
            {
                if (_entityNames.TryGetValue(entityId, out string existing) &&
                    string.Equals(existing, trimmed, StringComparison.Ordinal))
                {
                    return;
                }
                _entityNames[entityId] = trimmed;
                _version++;
            }
        }

        /// <summary>查询已缓存的实体名称。</summary>
        public bool TryGetEntityName(long entityId, out string displayName)
        {
            if (entityId == 0)
            {
                displayName = null;
                return false;
            }
            lock (_gate)
            {
                return _entityNames.TryGetValue(entityId, out displayName);
            }
        }

        /// <summary>登记可见手牌实例映射（忽略负数掩码牌）。</summary>
        public void RegisterHandCard(long playerId, int uniqueId, int cardId)
        {
            if (uniqueId <= 0 || cardId <= 0) return;
            lock (_gate)
            {
                if (playerId != 0)
                {
                    _handCardMap[new CardInstanceKey(playerId, uniqueId)] = cardId;
                }
                _anyOwnerCardMap[uniqueId] = cardId;

                if (BackfillPendingRecordsLocked(playerId, uniqueId, cardId))
                {
                    _version++;
                }
            }
        }

        /// <summary>
        /// 同步一次战斗快照：记录当前攻防归属，提取双方 <c>UseCards ↔ CardCombatBonus</c> 映射，
        /// 并回填先前先到达的待揭晓战斗出牌记录。
        /// </summary>
        public void RegisterBattleSnapshot(
            long attackerId,
            long defenderId,
            IReadOnlyList<int> attackerUseCards,
            IReadOnlyList<int> attackerBonusCardIds,
            IReadOnlyList<int> defenderUseCards,
            IReadOnlyList<int> defenderBonusCardIds,
            bool isEnd)
        {
            lock (_gate)
            {
                if (attackerId != 0 || defenderId != 0)
                {
                    _currentBattleAttackerId = attackerId;
                    _currentBattleDefenderId = defenderId;
                }

                bool updated = false;
                updated |= RegisterBattleRoleCardsLocked(attackerId, attackerUseCards, attackerBonusCardIds, CardPlayKind.BattleAttack);
                updated |= RegisterBattleRoleCardsLocked(defenderId, defenderUseCards, defenderBonusCardIds, CardPlayKind.BattleDefend);

                if (isEnd)
                {
                    _currentBattleAttackerId = 0;
                    _currentBattleDefenderId = 0;
                }

                if (updated) _version++;
            }
        }

        /// <summary>记录棋盘效果牌使用。</summary>
        public CardPlayRecord RecordEffectCard(int round, long playerId, int cardId, IReadOnlyList<long> targetIds, long utcTicks)
        {
            if (playerId == 0 || cardId <= 0) return null;
            return AppendRecord(round, playerId, CardPlayKind.EffectCard, cardId, 0, 0, CopyTargets(targetIds), utcTicks);
        }

        /// <summary>记录角色主动技能释放（展示与统计受 <c>includeSkills</c> 控制）。</summary>
        public CardPlayRecord RecordSkillUse(int round, long playerId, int skillId, IReadOnlyList<long> targetIds, long utcTicks)
        {
            if (playerId == 0 || skillId <= 0) return null;
            return AppendRecord(round, playerId, CardPlayKind.Skill, skillId, 0, 0, CopyTargets(targetIds), utcTicks);
        }

        /// <summary>记录快速卡 / 跟牌使用。</summary>
        public CardPlayRecord RecordQuickCard(int round, long playerId, int cardId, int originalCardId, long targetId, long utcTicks)
        {
            if (playerId == 0 || cardId <= 0) return null;
            long[] targets = targetId != 0 ? new[] { targetId } : Array.Empty<long>();
            return AppendRecord(round, playerId, CardPlayKind.QuickCard, cardId, 0, originalCardId > 0 ? originalCardId : 0, targets, utcTicks);
        }

        /// <summary>
        /// 记录战斗中出牌（<c>BattleUseCardS2C</c>）。
        /// <paramref name="rawCardGuid"/> 为协议原始字段；<paramref name="preResolvedCardId"/> 为调用方从本地手牌容器预查到的配置 ID（未知传 0）。
        /// 若此刻尚未揭晓对手牌面，会暂存 <c>CardId=0</c>，等待后续 <see cref="RegisterBattleSnapshot"/> 原地回填。
        /// </summary>
        public CardPlayRecord RecordBattleCardUse(int round, long playerId, int rawCardGuid, int preResolvedCardId, long utcTicks)
        {
            if (playerId == 0 || rawCardGuid <= 0) return null;

            lock (_gate)
            {
                int resolvedCardId = ResolveCardConfigIdLocked(playerId, rawCardGuid, preResolvedCardId);
                CardPlayKind kind = InferBattleKindLocked(playerId);
                return AppendRecordLocked(round, playerId, kind, resolvedCardId, rawCardGuid, 0, Array.Empty<long>(), utcTicks);
            }
        }

        /// <summary>按筛选条件与排序方向导出只读快照列表。</summary>
        public void Query(
            long selfPlayerId,
            CardHistoryFilter filter,
            bool includeSkills,
            bool newestFirst,
            List<CardPlayRecord> output)
        {
            if (output == null) return;
            output.Clear();

            lock (_gate)
            {
                if (newestFirst)
                {
                    for (int i = _records.Count - 1; i >= 0; i--)
                    {
                        CardPlayRecord rec = _records[i];
                        if (!includeSkills && rec.IsSkill) continue;
                        if (!filter.Matches(rec.PlayerId, selfPlayerId)) continue;
                        output.Add(rec.CloneSnapshot());
                    }
                }
                else
                {
                    for (int i = 0; i < _records.Count; i++)
                    {
                        CardPlayRecord rec = _records[i];
                        if (!includeSkills && rec.IsSkill) continue;
                        if (!filter.Matches(rec.PlayerId, selfPlayerId)) continue;
                        output.Add(rec.CloneSnapshot());
                    }
                }
            }
        }

        /// <summary>统计所有玩家及“仅他人 / 全部”的出牌计数，用于筛选胶囊与统计摘要。</summary>
        public void BuildCounts(
            long selfPlayerId,
            bool includeSkills,
            out int totalCount,
            out int othersCount,
            Dictionary<long, PlayerCardSummary> perPlayerOutput)
        {
            totalCount = 0;
            othersCount = 0;
            perPlayerOutput?.Clear();

            lock (_gate)
            {
                for (int i = 0; i < _records.Count; i++)
                {
                    CardPlayRecord rec = _records[i];
                    if (!includeSkills && rec.IsSkill) continue;

                    totalCount++;
                    if (selfPlayerId == 0 || rec.PlayerId != selfPlayerId) othersCount++;

                    if (perPlayerOutput == null) continue;
                    perPlayerOutput.TryGetValue(rec.PlayerId, out PlayerCardSummary existing);
                    int effect = existing.EffectCount;
                    int battle = existing.BattleCount;
                    int quick = existing.QuickCount;
                    int skill = existing.SkillCount;
                    switch (rec.Kind)
                    {
                        case CardPlayKind.EffectCard:
                            effect++;
                            break;
                        case CardPlayKind.BattleAttack:
                        case CardPlayKind.BattleDefend:
                        case CardPlayKind.BattleCard:
                            battle++;
                            break;
                        case CardPlayKind.QuickCard:
                            quick++;
                            break;
                        case CardPlayKind.Skill:
                            skill++;
                            break;
                    }
                    perPlayerOutput[rec.PlayerId] = new PlayerCardSummary(
                        rec.PlayerId,
                        existing.TotalCount + 1,
                        effect,
                        battle,
                        quick,
                        skill);
                }
            }
        }

        private CardPlayRecord AppendRecord(
            int round,
            long playerId,
            CardPlayKind kind,
            int cardId,
            int rawCardGuid,
            int originalCardId,
            long[] targetIds,
            long utcTicks)
        {
            lock (_gate)
            {
                return AppendRecordLocked(round, playerId, kind, cardId, rawCardGuid, originalCardId, targetIds, utcTicks);
            }
        }

        private CardPlayRecord AppendRecordLocked(
            int round,
            long playerId,
            CardPlayKind kind,
            int cardId,
            int rawCardGuid,
            int originalCardId,
            long[] targetIds,
            long utcTicks)
        {
            var record = new CardPlayRecord(
                ++_nextSequence,
                round > 0 ? round : 0,
                playerId,
                kind,
                cardId,
                rawCardGuid,
                originalCardId,
                targetIds,
                utcTicks);

            _records.Add(record);
            TrimToLimitLocked();
            _version++;
            return record.CloneSnapshot();
        }

        private bool TrimToLimitLocked()
        {
            int excess = _records.Count - _maxRecords;
            if (excess <= 0) return false;
            _records.RemoveRange(0, excess);
            return true;
        }

        private CardPlayKind InferBattleKindLocked(long playerId)
        {
            if (_currentBattleAttackerId != _currentBattleDefenderId)
            {
                if (playerId == _currentBattleAttackerId) return CardPlayKind.BattleAttack;
                if (playerId == _currentBattleDefenderId) return CardPlayKind.BattleDefend;
            }
            return CardPlayKind.BattleCard;
        }

        private int ResolveCardConfigIdLocked(long playerId, int rawGuid, int preResolvedCardId)
        {
            if (preResolvedCardId > 0 && preResolvedCardId != rawGuid)
            {
                // 预解析命中了真实配置 ID（与实例号不同）时顺手记入缓存
                _handCardMap[new CardInstanceKey(playerId, rawGuid)] = preResolvedCardId;
                _anyOwnerCardMap[rawGuid] = preResolvedCardId;
                return preResolvedCardId;
            }

            if (_handCardMap.TryGetValue(new CardInstanceKey(playerId, rawGuid), out int handCid) && handCid > 0)
                return handCid;

            if (_battleCardMap.TryGetValue(new CardInstanceKey(playerId, rawGuid), out int battleCid) && battleCid > 0)
                return battleCid;

            if (_anyOwnerCardMap.TryGetValue(rawGuid, out int anyCid) && anyCid > 0)
                return anyCid;

            // 部分协议/测试直接传 configId（>=10000），实例 Guid 通常为小整数
            if (preResolvedCardId >= 10000) return preResolvedCardId;
            if (rawGuid >= 10000) return rawGuid;
            return 0;
        }

        private bool RegisterBattleRoleCardsLocked(
            long ownerId,
            IReadOnlyList<int> useCards,
            IReadOnlyList<int> bonusCardIds,
            CardPlayKind inferredKind)
        {
            if (ownerId == 0 || useCards == null || bonusCardIds == null) return false;
            int count = Math.Min(useCards.Count, bonusCardIds.Count);
            if (count <= 0) return false;

            bool updated = false;
            for (int i = 0; i < count; i++)
            {
                int uid = useCards[i];
                int cid = bonusCardIds[i];
                if (uid <= 0 || cid <= 0) continue;

                var key = new CardInstanceKey(ownerId, uid);
                _battleCardMap[key] = cid;
                _anyOwnerCardMap[uid] = cid;
                updated |= BackfillPendingRecordsLocked(ownerId, uid, cid, inferredKind);
            }
            return updated;
        }

        private bool BackfillPendingRecordsLocked(
            long ownerId,
            int rawGuid,
            int cardId,
            CardPlayKind? inferredKind = null)
        {
            bool updated = false;
            for (int i = _records.Count - 1; i >= 0; i--)
            {
                CardPlayRecord rec = _records[i];
                if (rec.RawCardGuid != rawGuid) continue;
                if (ownerId != 0 && rec.PlayerId != ownerId) continue;

                if (rec.CardId <= 0 && cardId > 0)
                {
                    rec.CardId = cardId;
                    updated = true;
                }
                if (inferredKind.HasValue && rec.Kind == CardPlayKind.BattleCard)
                {
                    rec.Kind = inferredKind.Value;
                    updated = true;
                }
            }
            return updated;
        }

        private static long[] CopyTargets(IReadOnlyList<long> targetIds)
        {
            if (targetIds == null || targetIds.Count == 0) return Array.Empty<long>();
            var list = new List<long>(targetIds.Count);
            for (int i = 0; i < targetIds.Count; i++)
            {
                long id = targetIds[i];
                if (id != 0 && !list.Contains(id)) list.Add(id);
            }
            return list.Count > 0 ? list.ToArray() : Array.Empty<long>();
        }
    }
}
