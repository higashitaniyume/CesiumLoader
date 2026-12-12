using AutoThanksMod;
using Xunit;

namespace AutoThanksMod.Tests
{
    public class LikeExclusionPolicyTests
    {
        [Fact]
        public void ToggleMatchSkipSwitchesStateAndIgnoresNonPositiveIds()
        {
            var policy = new LikeExclusionPolicy();
            Assert.False(policy.ToggleMatchSkip(0));
            Assert.False(policy.ToggleMatchSkip(-5));
            Assert.Equal(0, policy.MatchSkipCount);

            Assert.True(policy.ToggleMatchSkip(1001));
            Assert.True(policy.IsMatchSkipped(1001));
            Assert.Equal(LikeSkipReason.MatchSkipped, policy.GetSkipReason(1001, isMutedInBattle: false, skipMutedPlayers: true));
            Assert.True(policy.ShouldSkip(1001, isMutedInBattle: false, skipMutedPlayers: true));

            Assert.False(policy.ToggleMatchSkip(1001));
            Assert.False(policy.IsMatchSkipped(1001));
            Assert.Equal(LikeSkipReason.None, policy.GetSkipReason(1001, isMutedInBattle: false, skipMutedPlayers: true));
            Assert.False(policy.ShouldSkip(1001, isMutedInBattle: false, skipMutedPlayers: true));
        }

        [Fact]
        public void MutedPlayerSkipRespectsSkipMutedPlayersToggle()
        {
            var policy = new LikeExclusionPolicy();
            Assert.Equal(LikeSkipReason.MutedInBattle, policy.GetSkipReason(2002, isMutedInBattle: true, skipMutedPlayers: true));
            Assert.True(policy.ShouldSkip(2002, isMutedInBattle: true, skipMutedPlayers: true));

            Assert.Equal(LikeSkipReason.None, policy.GetSkipReason(2002, isMutedInBattle: true, skipMutedPlayers: false));
            Assert.False(policy.ShouldSkip(2002, isMutedInBattle: true, skipMutedPlayers: false));
        }

        [Fact]
        public void ConfigExcludedParsesMultipleSeparatorsAndIgnoresMalformedEntries()
        {
            var policy = new LikeExclusionPolicy();
            policy.SetConfigExcluded(" 101, 202\uFF0C303;404\uFF1B505\u3001606\n707\r\nnot-a-id, 0, -9, 101 ");
            Assert.Equal(7, policy.ConfigExcludedCount);
            foreach (long id in new long[] { 101, 202, 303, 404, 505, 606, 707 })
            {
                Assert.True(policy.IsConfigExcluded(id));
                Assert.Equal(LikeSkipReason.ConfigExcluded, policy.GetSkipReason(id, isMutedInBattle: false, skipMutedPlayers: false));
            }
            Assert.False(policy.IsConfigExcluded(0));
            Assert.False(policy.IsConfigExcluded(-9));
            Assert.False(policy.IsConfigExcluded(808));
        }

        [Fact]
        public void OfflinePlayerSkipRespectsSkipOfflinePlayersToggleAndReconnect()
        {
            var policy = new LikeExclusionPolicy();
            Assert.Equal(LikeSkipReason.OfflineBeforeEnd,
                policy.GetSkipReason(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));
            Assert.True(policy.ShouldSkip(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));

            // 结束前重连（isOffline=false）后恢复自动点赞
            Assert.Equal(LikeSkipReason.None,
                policy.GetSkipReason(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: false, skipOfflinePlayers: true));
            Assert.False(policy.ShouldSkip(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: false, skipOfflinePlayers: true));

            // 关闭 skipOfflinePlayers 时即使掉线也照常点赞
            Assert.Equal(LikeSkipReason.None,
                policy.GetSkipReason(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: false));
            Assert.False(policy.ShouldSkip(3003, isMutedInBattle: false, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: false));
        }

        [Fact]
        public void SkipReasonPriorityOrdersConfigBeforeMatchBeforeMuteBeforeOffline()
        {
            var policy = new LikeExclusionPolicy();
            policy.SetConfigExcluded("42");
            policy.SetMatchSkip(42, true);
            Assert.Equal(LikeSkipReason.ConfigExcluded,
                policy.GetSkipReason(42, isMutedInBattle: true, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));

            policy.SetConfigExcluded(string.Empty);
            Assert.Equal(LikeSkipReason.MatchSkipped,
                policy.GetSkipReason(42, isMutedInBattle: true, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));

            policy.SetMatchSkip(42, false);
            Assert.Equal(LikeSkipReason.MutedInBattle,
                policy.GetSkipReason(42, isMutedInBattle: true, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));

            Assert.Equal(LikeSkipReason.OfflineBeforeEnd,
                policy.GetSkipReason(42, isMutedInBattle: false, skipMutedPlayers: true, isOffline: true, skipOfflinePlayers: true));
        }

        [Fact]
        public void ResetMatchSkipsClearsOnlyPerMatchEntriesAndPreservesConfigBlacklist()
        {
            var policy = new LikeExclusionPolicy();
            policy.SetConfigExcluded("100");
            policy.SetMatchSkip(200, true);

            policy.ResetMatchSkips();

            Assert.Equal(0, policy.MatchSkipCount);
            Assert.False(policy.IsMatchSkipped(200));
            Assert.False(policy.ShouldSkip(200, isMutedInBattle: false, skipMutedPlayers: true));
            Assert.True(policy.IsConfigExcluded(100));
            Assert.True(policy.ShouldSkip(100, isMutedInBattle: false, skipMutedPlayers: false));
        }
    }
}
