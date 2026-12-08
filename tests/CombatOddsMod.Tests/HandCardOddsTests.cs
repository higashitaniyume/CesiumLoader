using System;
using Xunit;

namespace CombatOddsMod.Tests
{
    public class HandCardOddsTests
    {
        [Fact]
        public void AttackPreviewIncludesAllCardAndJudgeRolls()
        {
            var odds = CombatMath.PreviewCardOdds(true, 1, 3, 5, new[] { 6 }, 0, new[] { 6 }, 8);
            Assert.Equal(46.0 / 108, odds, 10);
        }

        [Theory]
        [InlineData(3, 21)]
        [InlineData(5, 30)]
        [InlineData(6, 33)]
        public void FixedAttackBonusStillIncludesBothJudgeDice(int bonus, int winningRolls)
        {
            var odds = CombatMath.PreviewCardOdds(true, bonus, bonus, 5, new[] { 6 }, 0, new[] { 6 }, 8);
            Assert.Equal(winningRolls / 36.0, odds, 10);
        }

        [Theory]
        [InlineData(false, 16, 1.0)]
        [InlineData(true, 17, 0.5)]
        public void PowerfulAttackRoundsUpAfterTheRollAndDoesNotStack(bool alreadyPlayed, int targetHp, double expected)
        {
            // Totals 11 and 12 become 17 and 18, dealing 16 and 17 damage.
            var odds = CombatMath.PreviewCardOdds(true, 6, 6, 4, new[] { 2 }, 1, null, targetHp,
                cardId: CombatMath.PowerfulAttackCardId, powerfulAttackActive: alreadyPlayed);
            Assert.Equal(expected, odds, 10);
        }

        [Theory]
        [InlineData(4, 4)]
        [InlineData(1, 5)]
        [InlineData(0, 5)]
        public void DragonRoarReducesBaseDefenseAndKeepsCardAndJudgeBonuses(int baseDefense, int targetHp)
        {
            var odds = CombatMath.PreviewCardOdds(true, 3, 3, 5, null, baseDefense + 2, new[] { 2 }, targetHp,
                cardId: CombatMath.DragonRoarCardId, baseDefense: baseDefense);
            Assert.Equal(0.5, odds, 10);
        }

        [Fact]
        public void AttackPreviewDoesNotFlattenTheSumOfTwoRandomBonuses()
        {
            var odds = CombatMath.PreviewCardOdds(true, 1, 3, 0, new[] { 3 }, 0, null, 5);
            Assert.Equal(3.0 / 9, odds, 10);
        }

        [Fact]
        public void DefensePreviewUsesSurvivalAndKeepsAnAlreadyRolledAttackFixed()
        {
            var odds = CombatMath.PreviewCardOdds(false, 1, 3, 10, Array.Empty<int>(), 0, new[] { 6 }, 8);
            Assert.Equal(17.0 / 18, odds, 10);
        }

        [Fact]
        public void DamageCapAppliesToThePreview()
        {
            var odds = CombatMath.PreviewCardOdds(true, 1, 3, 20, new[] { 6 }, 0, new[] { 6 }, 8, maxDamage: 7);
            Assert.Equal(0.0, odds);
        }

        [Fact]
        public void DodgeCardPreview_PreRollAveragesOverAttackerRangeAndJudgeDie()
        {
            // 攻方固定面板 5 攻（总攻 = 5 + d6 = 6..11），防守方 6 血（未闪过必被击倒）。
            // 【闪避反击】(+2)：各攻骰存活率分别为 1, 1, 5/6, 4/6, 3/6, 3/6 → 均值 27/36 = 0.75
            var odds = CombatMath.PreviewDodgeCardOdds(
                CombatMath.EvadeCounterDodgeBonus, 0,
                5, 5, targetHp: 6);
            Assert.Equal(27.0 / 36.0, odds, 10);

            // 若防守方 8 血：攻骰 1,2 时总攻 6,7 < 8（失败也存活），其余同上，仍为 27/36
            Assert.Equal(27.0 / 36.0, CombatMath.PreviewDodgeCardOdds(2, 0, 5, 5, targetHp: 8), 10);

            // 若防守方 10 血：攻骰 1..4 失败也存活，仅 5,6 致死（3/6, 3/6）→ (4 + 6/6) / 6 = 30/36
            Assert.Equal(30.0 / 36.0, CombatMath.PreviewDodgeCardOdds(2, 0, 5, 5, targetHp: 10), 10);
        }

        [Fact]
        public void DodgeCardPreview_RespectsExistingDodgeBonusAndRolledState()
        {
            // 已有 +2 闪避点数，再预览一张 +2（总 +4），攻方已投 6 点且 10 攻打 6 血 → 5/6 存活
            var odds = CombatMath.PreviewDodgeCardOdds(
                2, 2, 0, 0, targetHp: 6,
                attackerRolled: true, rolledAttackerPoint: 6, rolledFinalAttack: 10);
            Assert.Equal(5.0 / 6.0, odds, 10);
        }
    }
}
