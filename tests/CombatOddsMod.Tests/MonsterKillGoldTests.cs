using System.Collections.Generic;
using Xunit;

namespace CombatOddsMod.Tests
{
    public class MonsterKillGoldTests
    {
        [Fact]
        public void NormalMonster_UsesLiveOrConfigGold()
        {
            var owl = MonsterKillGoldCalculator.Calculate(heroId: 1074, configGold: 6, liveHeroGold: 6, buffs: null);
            Assert.Equal(6, owl.TotalGold);
            Assert.Equal(6, owl.BaseGold);
            Assert.False(owl.HasBonus);
            Assert.Equal("+6", MonsterKillGoldCalculator.FormatPillText(owl.TotalGold));
            Assert.Equal("🪙 击倒奖励 +6 星币", MonsterKillGoldCalculator.FormatCombatSummary(owl));

            var dinoFallback = MonsterKillGoldCalculator.Calculate(heroId: 1072, configGold: 13, liveHeroGold: 0, buffs: null);
            Assert.Equal(13, dinoFallback.TotalGold);
            Assert.False(dinoFallback.HasBonus);
        }

        [Fact]
        public void BossWithZeroGold_ReturnsZeroAndEmptyText()
        {
            var boss = MonsterKillGoldCalculator.Calculate(heroId: 1071, configGold: 0, liveHeroGold: 0, buffs: null);
            Assert.Equal(0, boss.TotalGold);
            Assert.False(boss.HasBonus);
            Assert.Equal(string.Empty, MonsterKillGoldCalculator.FormatPillText(boss.TotalGold));
            Assert.Equal(string.Empty, MonsterKillGoldCalculator.FormatCombatSummary(boss));
        }

        [Fact]
        public void Thief_TracksCarriedStolenGoldWithoutMisreadingHiddenPassiveBuff()
        {
            // 10011101 / 10011201 为隐藏被动标记，哪怕 Progress=1 也不能误加 1 星币。
            var hiddenPassive = new List<CombatMath.TargetBuff>
            {
                new CombatMath.TargetBuff(10011101, 1),
                new CombatMath.TargetBuff(10011201, 1)
            };

            var fresh = MonsterKillGoldCalculator.Calculate(MonsterKillGoldCalculator.ThiefHeroId, configGold: 5, liveHeroGold: 5, buffs: hiddenPassive);
            Assert.Equal(5, fresh.TotalGold);
            Assert.Equal(0, fresh.StolenGold);
            Assert.False(fresh.HasBonus);

            var stoleOnce = MonsterKillGoldCalculator.Calculate(MonsterKillGoldCalculator.ThiefHeroId, configGold: 5, liveHeroGold: 9, buffs: hiddenPassive);
            Assert.Equal(9, stoleOnce.TotalGold);
            Assert.Equal(4, stoleOnce.StolenGold);
            Assert.True(stoleOnce.HasBonus);
            Assert.Equal("🪙 击倒奖励 +9 星币（基础 5 + 偷取 4）", MonsterKillGoldCalculator.FormatCombatSummary(stoleOnce));

            var stoleTwice = MonsterKillGoldCalculator.Calculate(MonsterKillGoldCalculator.ThiefHeroId, configGold: 5, liveHeroGold: 13, buffs: hiddenPassive);
            Assert.Equal(13, stoleTwice.TotalGold);
            Assert.Equal(8, stoleTwice.StolenGold);
            Assert.True(stoleTwice.HasBonus);
        }

        [Theory]
        [InlineData(0, 6, 12, 0, 6)]   // 未偷取过：基础 6 + 盗亦有道额外 6 = 12
        [InlineData(4, 6, 10, 4, 0)]   // 仅 Buff 记账偷了 4：6 + 4 = 10（不触发额外 6）
        [InlineData(4, 10, 10, 4, 0)]  // Buff 与 Hero.Gold 同时 +4：不重复计算，仍为 10
        [InlineData(8, 14, 14, 8, 0)]  // 偷了 8：6 + 8 = 14
        [InlineData(12, 6, 24, 12, 6)] // 偷满 12（仅 Buff 记账）：6 + 12 + 6 = 24
        [InlineData(12, 18, 24, 12, 6)] // 偷满 12（Hero.Gold 同步）：不重复计算，仍为 24
        [InlineData(16, 22, 28, 16, 6)] // 偷了 16：6 + 16 + 6 = 28
        public void Bandit_CalculatesStolenAndPassiveBonusWithoutDoubleCounting(
            int buffProgress,
            int liveHeroGold,
            int expectedTotal,
            int expectedStolen,
            int expectedBanditBonus)
        {
            var buffs = new List<CombatMath.TargetBuff>
            {
                new CombatMath.TargetBuff(MonsterKillGoldCalculator.BanditStolenBuffId, buffProgress)
            };

            var r = MonsterKillGoldCalculator.Calculate(
                MonsterKillGoldCalculator.BanditHeroId,
                configGold: 6,
                liveHeroGold: liveHeroGold,
                buffs: buffs);

            Assert.Equal(expectedTotal, r.TotalGold);
            Assert.Equal(expectedStolen, r.StolenGold);
            Assert.Equal(expectedBanditBonus, r.BanditBonus);
            Assert.True(r.HasBonus);
        }

        [Fact]
        public void Bandit_CombatSummaryFormatsBreakdownCleanly()
        {
            var untouched = MonsterKillGoldCalculator.Calculate(
                MonsterKillGoldCalculator.BanditHeroId,
                configGold: 6,
                liveHeroGold: 6,
                buffs: new List<CombatMath.TargetBuff> { new CombatMath.TargetBuff(MonsterKillGoldCalculator.BanditStolenBuffId, 0) });
            Assert.Equal("🪙 击倒奖励 +12 星币（基础 6 + 盗亦有道 +6）", MonsterKillGoldCalculator.FormatCombatSummary(untouched));

            var rich = MonsterKillGoldCalculator.Calculate(
                MonsterKillGoldCalculator.BanditHeroId,
                configGold: 6,
                liveHeroGold: 18,
                buffs: new List<CombatMath.TargetBuff> { new CombatMath.TargetBuff(MonsterKillGoldCalculator.BanditStolenBuffId, 12) });
            Assert.Equal("🪙 击倒奖励 +24 星币（基础 6 + 偷取 12 + 盗亦有道 +6）", MonsterKillGoldCalculator.FormatCombatSummary(rich));
        }
    }
}
