using Xunit;

namespace CombatOddsMod.Tests
{
    /// <summary>
    /// 技能冷却表的口径: 只保存服务器给出的绝对值, 按玩家各存一份, 换局清空。
    /// </summary>
    public class SkillCooldownTableTests
    {
        private const long A = 1744079;
        private const long B = 535688;
        private const long C = 3015816;
        private const long D = 2268982;

        [Fact]
        public void UnknownPlayer_HasNoValueUntilSeen()
        {
            var table = new SkillCooldownTable();
            Assert.False(table.TryGet(A, out _));
            table.SetExact(A, 2);
            Assert.True(table.TryGet(A, out int remaining));
            Assert.Equal(2, remaining);
            Assert.Equal(1, table.Count);
        }

        [Fact]
        public void EachPlayerKeepsItsOwnExactValue()
        {
            var table = new SkillCooldownTable();
            table.SetExact(A, 2);
            table.SetExact(B, 2);
            table.SetExact(C, 2);
            table.SetExact(D, 2);
            Assert.Equal(2, Remaining(table, A));
            Assert.Equal(2, Remaining(table, B));
            Assert.Equal(2, Remaining(table, C));
            Assert.Equal(2, Remaining(table, D));
            Assert.Equal(4, table.Count);
        }

        [Fact]
        public void OnePlayersValue_DoesNotTouchTheOthers()
        {
            var table = new SkillCooldownTable();
            table.SetExact(A, 2);
            table.SetExact(B, 1);
            table.SetExact(C, 0);
            Assert.Equal(2, Remaining(table, A));
            Assert.Equal(1, Remaining(table, B));
            Assert.Equal(0, Remaining(table, C));
        }

        [Fact]
        public void ValuesFollowTheServerSequence()
        {
            var table = new SkillCooldownTable();
            int[] sequence = { 2, 1, 0, 2, 1, 0 };
            for (int i = 0; i < sequence.Length; i++)
            {
                table.SetExact(A, sequence[i]);
                Assert.Equal(sequence[i], Remaining(table, A));
            }
        }

        [Fact]
        public void CooldownNeverGoesBelowZero()
        {
            var table = new SkillCooldownTable();
            table.SetExact(B, -3);
            Assert.Equal(0, Remaining(table, B));
        }

        [Fact]
        public void Clear_ResetsEverythingForTheNextBattle()
        {
            var table = new SkillCooldownTable();
            table.SetExact(A, 3);
            table.SetExact(B, 1);
            table.Clear();
            Assert.Equal(0, table.Count);
            Assert.False(table.TryGet(A, out _));
            table.SetExact(A, 2);
            Assert.Equal(2, Remaining(table, A));
        }

        [Fact]
        public void FinalRoundSentinel_IsNotShownAsCooldown()
        {
            // 决赛轮服务器会给每名玩家推 98, 那是结束标记, 不是剩余冷却。
            Assert.False(SkillCooldownRules.IsPlausible(98));
            Assert.False(SkillCooldownRules.IsPlausible(-1));
            Assert.True(SkillCooldownRules.IsPlausible(0));
            Assert.True(SkillCooldownRules.IsPlausible(3));
            Assert.True(SkillCooldownRules.IsPlausible(12));
        }

        [Theory]
        [InlineData(false, true, 4, true)]    // 联机 PVE / 实时观战进行中
        [InlineData(false, true, 1, true)]    // 联机 PVP 进行中
        [InlineData(true, true, 4, false)]    // 本地回放不可发 C2S
        [InlineData(false, true, 2, false)]   // 单机新手引导 (MapType=2) 不可发 C2S
        [InlineData(false, true, 10, false)]  // 单机教学局 (MapType=10) 不可发 C2S
        [InlineData(false, false, 4, false)]  // 非 RUNNING（大厅/等待/结算）不可发 C2S
        public void CanQueryServer_MatchesLiveRunningRoomBoundary(bool isReplay, bool isRunningRoom, int mapType, bool expected)
        {
            Assert.Equal(expected, SkillCooldownRules.CanQueryServer(isReplay, isRunningRoom, mapType));
        }

        [Fact]
        public void ShouldRetryWatchQuery_RetriesOnlyLiveWatchersUntilAllHeroesPopulatedAndWithinBudget()
        {
            Assert.True(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 0, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: SkillCooldownRules.EmptyWatchRetryIntervalMs));

            // 仅拿到部分玩家（如 1/4）时仍应补查
            Assert.True(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 1, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: SkillCooldownRules.EmptyWatchRetryIntervalMs));

            // 集齐全部目标玩家后立即停止补查
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 4, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: 2000));

            // 2 人房集齐 2 人即停止补查
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 2, expectedHeroCount: 2, retryCount: 0,
                elapsedMs: 2000));

            // 未满 500ms 不重试
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 0, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: SkillCooldownRules.EmptyWatchRetryIntervalMs - 1));

            // 非观战 / 不可查（回放或非 RUNNING）不补查
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: false, canQuery: true, sessionCount: 0, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: 2000));
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: false, sessionCount: 0, expectedHeroCount: 4, retryCount: 0,
                elapsedMs: 2000));

            // 达到重试上限后收敛停止
            Assert.False(SkillCooldownRules.ShouldRetryWatchQuery(
                isLiveWatcher: true, canQuery: true, sessionCount: 0, expectedHeroCount: 4,
                retryCount: SkillCooldownRules.MaxEmptyWatchRetries,
                elapsedMs: 2000));
        }

        [Fact]
        public void ResolveQueryPlayerIds_PrefersBattleHeroesAndFallsBackToRoomPlayers()
        {
            var fromBattle = SkillCooldownRules.ResolveQueryPlayerIds(new[] { A, 0L, B, A }, new[] { C, D });
            Assert.Equal(new[] { A, B }, fromBattle);

            var fromRoom = SkillCooldownRules.ResolveQueryPlayerIds(new long[0], new[] { 0L, C, D, C });
            Assert.Equal(new[] { C, D }, fromRoom);

            var empty = SkillCooldownRules.ResolveQueryPlayerIds(null, new[] { 0L });
            Assert.Empty(empty);
        }

        private static int Remaining(SkillCooldownTable table, long playerId)
        {
            Assert.True(table.TryGet(playerId, out int remaining), "玩家 " + playerId + " 没有冷却记录");
            return remaining;
        }
    }
}
