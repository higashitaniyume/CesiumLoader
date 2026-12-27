using CesiumLoader.ContentPatcher;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class SelfCardOwnershipTests
    {
        [Fact]
        public void ObserveEffectCard_TracksSelfVsOpponentForShowAndReverseSlots()
        {
            var tracker = new SelfCardOwnershipTracker();
            const long selfId = 1001;
            const long otherId = 2002;

            // 我方打出效果牌 20001
            tracker.ObserveEffectCard(selfId, 20001);
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));

            // 敌方打出效果牌 20005：主展示卡与反制槽均不为自己
            tracker.ObserveEffectCard(otherId, 20005);
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: true, selfSlot: 0, displayedSelfSlot: 0));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: true, selfSlot: 0, displayedSelfSlot: 0));
        }

        [Fact]
        public void ObserveQuickCard_PreservesOriginalReverseOwnerSeparatelyFromCounterPlayer()
        {
            var tracker = new SelfCardOwnershipTracker();
            const long selfId = 1001;
            const long otherId = 2002;

            // 场景 A：我方先打出 20001，敌方用 20015 反制
            tracker.ObserveEffectCard(selfId, 20001);
            tracker.ObserveQuickCard(otherId, 20015, originalCardId: 20001);

            // 主展示卡是敌方的反制卡 -> false；底部被反制的原卡是我方的 -> true
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));

            // 场景 B：敌方先打出 20008，我方用 20017 反制
            tracker.ObserveEffectCard(otherId, 20008);
            tracker.ObserveQuickCard(selfId, 20017, originalCardId: 20008);

            // 主展示卡是我方的反制卡 -> true；被反制的原卡是敌方的 -> false
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: false, selfSlot: 0, displayedSelfSlot: -1));
        }

        [Fact]
        public void FallbackAndReset_HandlesMissingRpcSafely()
        {
            var tracker = new SelfCardOwnershipTracker();
            const long selfId = 1001;

            // 未收到 RPC 时，仅主展示卡且存在明确目标关系头像槽位时允许槽位兜底
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: true, selfSlot: 2, displayedSelfSlot: 2));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: true, selfSlot: 2, displayedSelfSlot: 1));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: false, selfSlot: 2, displayedSelfSlot: 2));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: true, selfSlot: 2, displayedSelfSlot: 2));

            // 重连后直接收到未知原卡的反制时，原卡归属保守返回 false
            tracker.ObserveQuickCard(selfId, 20015, originalCardId: 20099);
            Assert.True(tracker.IsCardResultOwnedBySelf(isReverseSlot: false, selfId, hasTargetRelation: false, selfSlot: 2, displayedSelfSlot: -1));
            Assert.False(tracker.IsCardResultOwnedBySelf(isReverseSlot: true, selfId, hasTargetRelation: false, selfSlot: 2, displayedSelfSlot: -1));

            tracker.Reset();
            Assert.Equal(0, tracker.ShowCardPlayerId);
            Assert.Equal(0, tracker.ReverseCardPlayerId);
        }

        [Fact]
        public void IsFightValueCardOwnedBySelf_MatchesAttackerAndDefenderLists()
        {
            const long selfId = 1001;
            const long enemyId = 2002;

            // 我方攻、敌方守
            Assert.True(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: true, selfId, attackerId: selfId, defenderId: enemyId));
            Assert.False(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: false, selfId, attackerId: selfId, defenderId: enemyId));

            // 敌方攻、我方守
            Assert.False(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: true, selfId, attackerId: enemyId, defenderId: selfId));
            Assert.True(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: false, selfId, attackerId: enemyId, defenderId: selfId));

            // 观战/他人互打
            Assert.False(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: true, selfId, attackerId: enemyId, defenderId: 3003));
            Assert.False(SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAttackerList: false, selfId, attackerId: enemyId, defenderId: 3003));
        }
    }
}
