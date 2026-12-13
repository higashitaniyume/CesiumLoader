using System.Collections.Generic;
using Xunit;

namespace PlayerBehaviorMod.Tests
{
    public sealed class CardPlayHistoryStoreTests
    {
        [Fact]
        public void RecordsEffectQuickAndSkillWithFilteringAndOrdering()
        {
            var store = new CardPlayHistoryStore();
            const long selfId = 1001;
            const long peerA = 2002;
            const long peerB = 3003;

            store.RecordEffectCard(1, selfId, 10101, new[] { peerA }, 100);
            store.RecordEffectCard(1, peerA, 10202, new[] { peerB, peerB }, 200);
            store.RecordQuickCard(1, peerB, 10303, originalCardId: 10202, targetId: peerA, utcTicks: 300);
            store.RecordSkillUse(2, peerA, 50001, new[] { selfId }, 400);

            var list = new List<CardPlayRecord>();

            // 默认仅他人 + 不含技能 + 最新在前
            store.Query(selfId, CardHistoryFilter.OthersOnly, includeSkills: false, newestFirst: true, list);
            Assert.Equal(2, list.Count);
            Assert.Equal(CardPlayKind.QuickCard, list[0].Kind);
            Assert.Equal(10303, list[0].CardId);
            Assert.Equal(10202, list[0].OriginalCardId);
            Assert.Equal(new[] { peerA }, list[0].TargetPlayerIds);

            Assert.Equal(CardPlayKind.EffectCard, list[1].Kind);
            Assert.Equal(10202, list[1].CardId);
            Assert.Equal(new[] { peerB }, list[1].TargetPlayerIds); // 重复目标已去重

            // 包含技能 + 时间正序 + 全部玩家
            store.Query(selfId, CardHistoryFilter.All, includeSkills: true, newestFirst: false, list);
            Assert.Equal(4, list.Count);
            Assert.Equal(selfId, list[0].PlayerId);
            Assert.Equal(CardPlayKind.Skill, list[3].Kind);
            Assert.Equal(50001, list[3].CardId);

            // 单人筛选
            store.Query(selfId, CardHistoryFilter.ForPlayer(peerA), includeSkills: true, newestFirst: true, list);
            Assert.Equal(2, list.Count);
            Assert.All(list, r => Assert.Equal(peerA, r.PlayerId));
        }

        [Fact]
        public void OpponentBattleCardGuidBackfillsFromSubsequentBattleSnapshot()
        {
            var store = new CardPlayHistoryStore();
            const long attackerId = 2002;
            const long defenderId = 3003;

            // 先收到战斗出牌（对手手牌被掩码，preResolvedCardId=0，Guid=17）
            var pending = store.RecordBattleCardUse(round: 3, playerId: attackerId, rawCardGuid: 17, preResolvedCardId: 0, utcTicks: 1000);
            Assert.NotNull(pending);
            Assert.False(pending.IsResolved);
            Assert.Equal(0, pending.CardId);
            Assert.Equal(CardPlayKind.BattleCard, pending.Kind);

            long versionBefore = store.Version;

            // 紧随其后的 BattleUpdate 揭晓 UseCards[0]=17 对应 CardCombatBonus[0].CardId=20015
            store.RegisterBattleSnapshot(
                attackerId: attackerId,
                defenderId: defenderId,
                attackerUseCards: new[] { 17 },
                attackerBonusCardIds: new[] { 20015 },
                defenderUseCards: new int[0],
                defenderBonusCardIds: new int[0],
                isEnd: false);

            Assert.True(store.Version > versionBefore);

            var list = new List<CardPlayRecord>();
            store.Query(selfPlayerId: 1001, CardHistoryFilter.OthersOnly, includeSkills: false, newestFirst: true, list);
            Assert.Single(list);
            Assert.True(list[0].IsResolved);
            Assert.Equal(20015, list[0].CardId);
            Assert.Equal(CardPlayKind.BattleAttack, list[0].Kind);
        }

        [Fact]
        public void BattleSnapshotBeforeUseCardResolvesImmediatelyAndMarksDefender()
        {
            var store = new CardPlayHistoryStore();
            const long attackerId = 2002;
            const long defenderId = 3003;

            store.RegisterBattleSnapshot(
                attackerId: attackerId,
                defenderId: defenderId,
                attackerUseCards: new int[0],
                attackerBonusCardIds: new int[0],
                defenderUseCards: new[] { 42 },
                defenderBonusCardIds: new[] { 20088 },
                isEnd: false);

            var rec = store.RecordBattleCardUse(round: 4, playerId: defenderId, rawCardGuid: 42, preResolvedCardId: 0, utcTicks: 2000);
            Assert.NotNull(rec);
            Assert.True(rec.IsResolved);
            Assert.Equal(20088, rec.CardId);
            Assert.Equal(CardPlayKind.BattleDefend, rec.Kind);
        }

        [Fact]
        public void HandCardMappingResolvesVisibleCardAndIgnoresMaskedCards()
        {
            var store = new CardPlayHistoryStore();
            const long selfId = 1001;
            const long peerId = 2002;

            store.RegisterHandCard(selfId, uniqueId: 5, cardId: 10055);
            store.RegisterHandCard(peerId, uniqueId: 6, cardId: -999); // 负数掩码必须忽略

            var selfPlay = store.RecordBattleCardUse(2, selfId, rawCardGuid: 5, preResolvedCardId: 0, utcTicks: 100);
            var peerPlay = store.RecordBattleCardUse(2, peerId, rawCardGuid: 6, preResolvedCardId: 0, utcTicks: 200);

            Assert.Equal(10055, selfPlay.CardId);
            Assert.Equal(0, peerPlay.CardId);
            Assert.False(peerPlay.IsResolved);
        }

        [Fact]
        public void CountsTrimAndResetBehaveConsistently()
        {
            var store = new CardPlayHistoryStore(maxRecords: 20);
            const long selfId = 1001;
            const long peerA = 2002;

            for (int i = 1; i <= 25; i++)
            {
                store.RecordEffectCard(i, i % 2 == 0 ? peerA : selfId, 10000 + i, null, i * 10);
            }

            Assert.Equal(20, store.TotalCount);

            var summaries = new Dictionary<long, PlayerCardSummary>();
            store.BuildCounts(selfId, includeSkills: false, out int total, out int others, summaries);
            Assert.Equal(20, total);
            Assert.Equal(10, others);
            Assert.Equal(10, summaries[peerA].TotalCount);
            Assert.Equal(10, summaries[peerA].EffectCount);

            store.Reset();
            Assert.Equal(0, store.TotalCount);
        }

        [Fact]
        public void EntityNameCacheStoresReadableNamesAndClearsOnReset()
        {
            var store = new CardPlayHistoryStore();
            const long monsterId = 9000123;

            store.RegisterEntityName(monsterId, "  森林守护者  ");
            Assert.True(store.TryGetEntityName(monsterId, out string name));
            Assert.Equal("森林守护者", name);

            long versionBefore = store.Version;
            store.RegisterEntityName(monsterId, "森林守护者"); // 相同名称不触发无效刷新
            Assert.Equal(versionBefore, store.Version);

            store.Reset();
            Assert.False(store.TryGetEntityName(monsterId, out _));
        }
    }
}
