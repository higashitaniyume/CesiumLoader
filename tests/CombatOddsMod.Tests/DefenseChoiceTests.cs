using System;
using Xunit;

namespace CombatOddsMod.Tests
{
    public class DefenseChoiceTests
    {
        private const double Eps = 1e-9;

        [Fact]
        public void DefendChoice_StandardFixedDefense_ReportsSurviveProbDamageAndSafeRolls()
        {
            // 攻 10，防 2 + d6(1..6) → 防总 3..8 → 伤害 7,6,5,4,3,2
            // 5 血：伤害 < 5 即 4,3,2 存活（骰点 4,5,6）→ 存活 50%，伤 2~7，骰点 ≥4活
            var r = CombatMath.EvaluateDefendChoice(
                finalAttack: 10, defenderHp: 5, defCardMin: 2, defCardMax: 2);

            Assert.Equal(0.5, r.SurviveProb, 9);
            Assert.Equal(0.5, r.KnockdownProb, 9);
            Assert.Equal(2, r.MinDamage);
            Assert.Equal(7, r.MaxDamage);
            Assert.Equal("伤 2~7", r.DamageText);
            Assert.Equal(new[] { 4, 5, 6 }, r.GuaranteedSafeRolls);
            Assert.Empty(r.PossibleSafeRolls);
            Assert.Equal("骰点 ≥4活", r.SafeDiceText);
        }

        [Fact]
        public void DefendChoice_OnlySixSurvives_UsesSingleRollCopy()
        {
            // 攻 10，防 0 + d6(1..6) → 伤害 9,8,7,6,5,4
            // 5 血：仅骰 6（伤 4 < 5）存活 → 1/6，骰点 出6活
            var r = CombatMath.EvaluateDefendChoice(
                finalAttack: 10, defenderHp: 5, defCardMin: 0, defCardMax: 0);

            Assert.Equal(1.0 / 6.0, r.SurviveProb, 9);
            Assert.Equal("伤 4~9", r.DamageText);
            Assert.Equal(new[] { 6 }, r.GuaranteedSafeRolls);
            Assert.Equal("骰点 出6活", r.SafeDiceText);
        }

        [Fact]
        public void DefendChoice_OneHpWithMinChip_AlwaysFatalUnlessReducedOrShielded()
        {
            // 1 血普通战斗保底 1 伤 → 防御任意点必死
            var fatal = CombatMath.EvaluateDefendChoice(
                finalAttack: 2, defenderHp: 1, defCardMin: 10, defCardMax: 10);
            Assert.Equal(0.0, fatal.SurviveProb, 9);
            Assert.Equal("伤 1", fatal.DamageText);
            Assert.Equal("任意点必死", fatal.SafeDiceText);

            // 有减伤 -1（如逆鳞/大铜锣）→ 伤害归 0 → 任意点必活
            var reduced = CombatMath.EvaluateDefendChoice(
                finalAttack: 2, defenderHp: 1, defCardMin: 10, defCardMax: 10, damageAdjust: -1);
            Assert.Equal(1.0, reduced.SurviveProb, 9);
            Assert.Equal("伤 0", reduced.DamageText);
            Assert.Equal("任意点必活", reduced.SafeDiceText);

            // 免疫或安全气囊 → 伤害归 0 → 任意点必活
            var immune = CombatMath.EvaluateDefendChoice(
                finalAttack: 20, defenderHp: 1, defCardMin: 0, defCardMax: 0, immune: true);
            Assert.Equal(1.0, immune.SurviveProb, 9);
            Assert.Equal("伤 0", immune.DamageText);
            Assert.Equal("任意点必活", immune.SafeDiceText);

            var airbag = CombatMath.EvaluateDefendChoice(
                finalAttack: 20, defenderHp: 5, defCardMin: 0, defCardMax: 0, lethalShield: true);
            Assert.Equal(1.0, airbag.SurviveProb, 9);
            Assert.Equal("伤 0", airbag.DamageText);
            Assert.Equal("任意点必活", airbag.SafeDiceText);
        }

        [Fact]
        public void DefendChoice_UnresolvedCardRange_SplitsGuaranteedAndPossibleRolls()
        {
            // 攻 12，防牌区间 2..5（如未结算防牌），加 d6(1..6)，血量 6（需防总 ≥ 7 才活）：
            // r=1: 防总 3..6 → 必死
            // r=2: 防总 4..7 → 可能活
            // r=3: 防总 5..8 → 可能活
            // r=4: 防总 6..9 → 可能活
            // r=5: 防总 7..10 → 必活
            // r=6: 防总 8..11 → 必活
            var r = CombatMath.EvaluateDefendChoice(
                finalAttack: 12, defenderHp: 6, defCardMin: 2, defCardMax: 5);

            Assert.Equal(new[] { 5, 6 }, r.GuaranteedSafeRolls);
            Assert.Equal(new[] { 2, 3, 4 }, r.PossibleSafeRolls);
            Assert.Equal("≥5必活 / ≥2有望", r.SafeDiceText);
            Assert.Equal("伤 1~9", r.DamageText);

            // 攻 11，防牌 2..5，血量 6（需防总 ≥ 6）：r=4,5,6 必活，r=1,2,3 有望 → 全点数都有望
            var rAllAny = CombatMath.EvaluateDefendChoice(
                finalAttack: 11, defenderHp: 6, defCardMin: 2, defCardMax: 5);
            Assert.Equal("≥4必活(其余看牌)", rAllAny.SafeDiceText);

            // 攻 15，防牌 2..5，血量 6（需防总 ≥ 10）：无必活，r=5,6 有望
            var rOnlyPossible = CombatMath.EvaluateDefendChoice(
                finalAttack: 15, defenderHp: 6, defCardMin: 2, defCardMax: 5);
            Assert.Empty(rOnlyPossible.GuaranteedSafeRolls);
            Assert.Equal(new[] { 5, 6 }, rOnlyPossible.PossibleSafeRolls);
            Assert.Equal("骰点 ≥5有望活", rOnlyPossible.SafeDiceText);
        }

        [Fact]
        public void DefendChoice_RespectsPsychedelicSoupAndMosesPvpFlaw()
        {
            // 迷幻海鲜汤 {1, 6}：攻 10，防 2，血 5 → 骰 1 伤 7(死)，骰 6 伤 2(活) → 出6活，存活 50%
            var soup = CombatMath.EvaluateDefendChoice(
                finalAttack: 10, defenderHp: 5, defCardMin: 2, defCardMax: 2,
                defenseDieOutcomes: new[] { 1, 6 });
            Assert.Equal(0.5, soup.SurviveProb, 9);
            Assert.Equal(new[] { 6 }, soup.GuaranteedSafeRolls);
            Assert.Equal("骰点 出6活", soup.SafeDiceText);
            Assert.Equal("伤 2~7", soup.DamageText);

            // 摩西 PVP 破绽：防骰上限 3（1..3），攻 10，防 3，血 5 → 防总 4..6 → 伤 6,5,4 → 仅出 3 活
            var flaw = CombatMath.EvaluateDefendChoice(
                finalAttack: 10, defenderHp: 5, defCardMin: 3, defCardMax: 3,
                judgeFaces: 3);
            Assert.Equal(1.0 / 3.0, flaw.SurviveProb, 9);
            Assert.Equal(new[] { 3 }, flaw.GuaranteedSafeRolls);
            Assert.Equal("骰点 出3活", flaw.SafeDiceText);
        }

        [Fact]
        public void DodgeChoice_LethalFail_MatchesDodgeSuccessAndExactThresholds()
        {
            // 攻 10（攻骰 4），守 6 血：闪避需 >4 即 5,6 → 33.3%，成0 / 败10伤，骰点 ≥5活
            var d = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 10, defenderHp: 6, attackerPoint: 4);

            Assert.True(d.Available);
            Assert.Equal(2.0 / 6.0, d.DodgeSuccessProb, 9);
            Assert.Equal(2.0 / 6.0, d.SurviveProb, 9);
            Assert.Equal(10, d.FailDamage);
            Assert.Equal("成0 / 败10伤", d.DamageText);
            Assert.Equal(new[] { 5, 6 }, d.SurvivingRolls);
            Assert.Equal("骰点 ≥5活", d.SafeDiceText);

            // 攻骰 6 → 需 =6 即仅出 6 活
            var vsSix = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 10, defenderHp: 6, attackerPoint: 6);
            Assert.Equal(1.0 / 6.0, vsSix.SurviveProb, 9);
            Assert.Equal(new[] { 6 }, vsSix.SurvivingRolls);
            Assert.Equal("骰点 出6活", vsSix.SafeDiceText);
        }

        [Fact]
        public void DodgeChoice_NonLethalFail_AlwaysSurvivesWhileReportingDodgeRateAndFailDamage()
        {
            // 攻 6（攻骰 4），守 10 血：闪避率 33.3%，但闪败只掉 6 血不死 → 存活 100%，任意点必活
            var d = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 6, defenderHp: 10, attackerPoint: 4);

            Assert.Equal(2.0 / 6.0, d.DodgeSuccessProb, 9);
            Assert.Equal(1.0, d.SurviveProb, 9);
            Assert.Equal(0.0, d.KnockdownProb, 9);
            Assert.Equal(6, d.FailDamage);
            Assert.Equal("成0 / 败6伤", d.DamageText);
            Assert.Equal("任意点必活", d.SafeDiceText);
        }

        [Fact]
        public void DodgeChoice_RespectsDodgeBonusMosesPrecisionSoupFlawAndNoDodge()
        {
            // 【闪避反击】+2：面对攻骰 5，需原始骰点 +2 > 5 → 原始骰点 ≥4 活（50%）
            var bonus = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 12, defenderHp: 6, attackerPoint: 5, dodgeBonus: 2);
            Assert.Equal(0.5, bonus.DodgeSuccessProb, 9);
            Assert.Equal(new[] { 4, 5, 6 }, bonus.SurvivingRolls);
            Assert.Equal("骰点 ≥4活", bonus.SafeDiceText);

            // 摩西【精密技巧】2 层 → 闪避骰 3..6：面对攻骰 2 → 全部 3,4,5,6 都过 → 必闪 100%，伤 0
            var mosesSure = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 12, defenderHp: 6, attackerPoint: 2, minPoint: 3);
            Assert.Equal(1.0, mosesSure.DodgeSuccessProb, 9);
            Assert.Equal(1.0, mosesSure.SurviveProb, 9);
            Assert.Equal("伤 0", mosesSure.DamageText);
            Assert.Equal("任意点必活", mosesSure.SafeDiceText);

            // 摩西【精密技巧】2 层（3..6）面对攻骰 4 → 5,6 活（2/4 = 50%），骰点 ≥5活
            var mosesHalf = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 12, defenderHp: 6, attackerPoint: 4, minPoint: 3);
            Assert.Equal(0.5, mosesHalf.SurviveProb, 9);
            Assert.Equal(new[] { 5, 6 }, mosesHalf.SurvivingRolls);
            Assert.Equal("骰点 ≥5活", mosesHalf.SafeDiceText);

            // 迷幻海鲜汤 {1, 6} 面对攻骰 6 → 出 6 活（50%）
            var soup = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 12, defenderHp: 6, attackerPoint: 6,
                dodgeDieOutcomes: new[] { 1, 6 });
            Assert.Equal(0.5, soup.SurviveProb, 9);
            Assert.Equal(new[] { 6 }, soup.SurvivingRolls);
            Assert.Equal("骰点 出6活", soup.SafeDiceText);

            // 攻骰 0（摩西 PVE 破绽）→ 必闪，伤 0，任意点必活
            var zeroPoint = CombatMath.EvaluateDodgeChoice(
                available: true, finalAttack: 12, defenderHp: 1, attackerPoint: 0);
            Assert.Equal(1.0, zeroPoint.DodgeSuccessProb, 9);
            Assert.Equal("伤 0", zeroPoint.DamageText);
            Assert.Equal("任意点必活", zeroPoint.SafeDiceText);

            // 禁止闪避（NoDodge）
            var noDodge = CombatMath.EvaluateDodgeChoice(
                available: false, finalAttack: 12, defenderHp: 6, attackerPoint: 3);
            Assert.False(noDodge.Available);
            Assert.Equal("不可闪避", noDodge.SafeDiceText);

            // 对比推荐：不可闪避时不给任何一方打推荐星
            var def = CombatMath.EvaluateDefendChoice(12, 6, 3, 3);
            CombatMath.CompareDefenseChoices(def, noDodge, out bool defBetter, out bool dodBetter);
            Assert.False(defBetter);
            Assert.False(dodBetter);
        }

        [Fact]
        public void Config_ShowDefenseChoiceButtons_DefaultsToFalse()
        {
            var cfg = new CombatOddsConfig();
            Assert.False(cfg.ShowDefenseChoiceButtons);
        }

        [Fact]
        public void CompareDefenseChoices_MatchesHigherSurvivalProbability()
        {
            // 攻 10（攻骰 6），守 5 血、防 2：防御存活 50% (≥4活)，闪避存活 16.7% (出6活) → 推荐防御
            var def = CombatMath.EvaluateDefendChoice(10, 5, 2, 2);
            var dod = CombatMath.EvaluateDodgeChoice(true, 10, 5, 6);
            CombatMath.CompareDefenseChoices(def, dod, out bool defBetter, out bool dodBetter);
            Assert.True(defBetter);
            Assert.False(dodBetter);

            // 攻 10（攻骰 1），守 1 血、防 2：防御 0%，闪避 83.3% → 推荐闪避
            var def1 = CombatMath.EvaluateDefendChoice(10, 1, 2, 2);
            var dod1 = CombatMath.EvaluateDodgeChoice(true, 10, 1, 1);
            CombatMath.CompareDefenseChoices(def1, dod1, out defBetter, out dodBetter);
            Assert.False(defBetter);
            Assert.True(dodBetter);
        }
    }
}
