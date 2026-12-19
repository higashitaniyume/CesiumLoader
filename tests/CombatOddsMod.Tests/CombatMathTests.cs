using System;
using System.Collections.Generic;
using Xunit;
using CombatOddsMod;

namespace CombatOddsMod.Tests
{
    public class CombatMathTests
    {
        private const double Eps = 1e-9;

        // ============================ 骰池分布 ============================

        [Fact]
        public void Distribution_NoDice_IsDeterministicFlat()
        {
            int min;
            var d = CombatMath.Distribution(5, null, out min);
            Assert.Equal(5, min);
            Assert.Single(d);
            Assert.Equal(1.0, d[0], 12);
        }

        [Fact]
        public void Distribution_SingleD6_IsUniform()
        {
            int min;
            var d = CombatMath.Distribution(0, new[] { 6 }, out min);
            Assert.Equal(1, min);            // 最小 1
            Assert.Equal(6, d.Length);       // 1..6
            foreach (var p in d) Assert.Equal(1.0 / 6.0, p, 12);
            Assert.Equal(1.0, Sum(d), 12);
        }

        [Fact]
        public void Distribution_D6PlusD10_IsConvolution_NotUniform()
        {
            int min;
            var d = CombatMath.Distribution(0, new[] { 6, 10 }, out min);
            Assert.Equal(2, min);            // 1+1
            Assert.Equal(15, d.Length);      // 2..16
            Assert.Equal(1.0, Sum(d), 12);
            // 和=2 只有 (1,1) 一种 => 1/60
            Assert.Equal(1.0 / 60.0, d[0], 12);
            // 和=4 => (1,3)(2,2)(3,1) = 3/60
            Assert.Equal(3.0 / 60.0, d[2], 12);
        }

        // ============================ 显示用的代表值(众数/中位数) ============================

        [Fact]
        public void TypicalDamageOf_UniqueModeWins()
        {
            // 用户例子: 受到的伤害 3、2、1、1、1、1 → 众数 1。
            var dist = new Dictionary<int, double>
            {
                { 3, 1.0 / 6.0 }, { 2, 1.0 / 6.0 }, { 1, 4.0 / 6.0 },
            };
            Assert.Equal(1, CombatMath.TypicalDamageOf(dist));
        }

        [Fact]
        public void TypicalDamageOf_UniformValues_UseMedianRounded()
        {
            // 4、5、6、7、8、9 各 1/6, 无唯一众数 → 中位数 6.5 → 7。
            var dist = new Dictionary<int, double>();
            for (int v = 4; v <= 9; v++) dist[v] = 1.0 / 6.0;
            Assert.Equal(7, CombatMath.TypicalDamageOf(dist));
        }

        [Fact]
        public void TypicalDamageOf_TiedModes_UseMedian()
        {
            // 1 和 2 并列最高, 无唯一众数 → 中位数 1.5 → 2。
            var dist = new Dictionary<int, double> { { 1, 0.5 }, { 2, 0.5 } };
            Assert.Equal(2, CombatMath.TypicalDamageOf(dist));
        }

        [Fact]
        public void TypicalDamageOf_EmptyOrZeroProb_IsZero()
        {
            Assert.Equal(0, CombatMath.TypicalDamageOf(null));
            Assert.Equal(0, CombatMath.TypicalDamageOf(new Dictionary<int, double>()));
            Assert.Equal(0, CombatMath.TypicalDamageOf(new Dictionary<int, double> { { 5, 0.0 } }));
        }

        [Fact]
        public void Defend_TypicalDamage_UsesMode()
        {
            // 攻 5, 防 1+d6 → 伤害 3、2、1、1、1、1 → 众数 1。
            var r = CombatMath.Defend(5, 6, 1, new[] { 6 });
            Assert.Equal(1, r.TypicalDamage);
            Assert.Equal(1.5, r.ExpectedDamage, 12);
        }

        [Fact]
        public void Attack_TypicalDamage_UsesMode()
        {
            var r = CombatMath.Attack(5, null, 1, new[] { 6 }, targetHp: 6);
            Assert.Equal(1, r.TypicalDamage);
        }

        [Fact]
        public void Defend_TypicalDamage_Uniform_UsesMedian()
        {
            // 攻 13, 防 3+d6 → 伤害 4..9 各 1/6 → 中位数 6.5 → 7。
            var r = CombatMath.Defend(13, 6, 3, new[] { 6 });
            Assert.Equal(7, r.TypicalDamage);
        }

        [Fact]
        public void Attack_TypicalDamage_Uniform_UsesMedian()
        {
            var r = CombatMath.Attack(13, null, 3, new[] { 6 }, targetHp: 6);
            Assert.Equal(7, r.TypicalDamage);
        }

        [Fact]
        public void Dodge_TypicalDamage_IsMostLikelyOutcome()
        {
            // 阈值 5 → 闪避只成功 1/6, 失败(10 伤) 5/6 → 众数 10。
            Assert.Equal(10, CombatMath.Dodge(10, 3, 5).TypicalDamage);
            // 阈值 1 → 闪避成功 5/6 → 众数 0。
            Assert.Equal(0, CombatMath.Dodge(10, 3, 1).TypicalDamage);
        }

        [Fact]
        public void TypicalDamage_ImmuneTarget_IsZero()
        {
            Assert.Equal(0, CombatMath.Defend(99, 1, 0, null, 1, 0, true).TypicalDamage);
            Assert.Equal(0, CombatMath.Attack(99, null, 0, null, 1, 1, 0, true).TypicalDamage);
        }

        // ============================ c204 的实例(红绿校验) ============================
        //
        // 场景: 怪 13 攻, 你防 3+1~6+1~10, 怪扔 3(闪避阈值), 你 6 血。该防该闪?
        //
        //  - 防御: 受伤 = max(0, 13 − 防御); 防御 = 3 + d6 + d10 (区间 5..19)。
        //          被击倒需 受伤>=6 => 防御<=7 => d6+d10<=4 => 6/60 = 10%。
        //  - 闪避: d6 需 >3 才成功 => {4,5,6} = 3/6 = 50% 成功; 失败承受全额 13 => 必被击倒 => 50%。
        //  => 防御被击倒 10% ≪ 闪避被击倒 50%, 应当【防御】。
        //     (c204 口算防御 15% 是人为估计, 精确卷积是 10%; 闪避 50% 与其口算一致。)

        [Fact]
        public void C204Example_Defend_Knockdown_Is10Percent()
        {
            var r = CombatMath.Defend(finalAttack: 13, defenderHp: 6, defenseFlat: 3, defenseDice: new[] { 6, 10 }, minChip: 1);
            Assert.Equal(0.10, r.KnockdownProb, 6);       // 保底伤害 1 < 6, 不改被击倒率
            Assert.Equal(1, r.MinDamage);                 // 防御 19 时 13-19<0, 命中保底 => 1(回放校准)
            Assert.Equal(8, r.MaxDamage);                 // 防御 5 时 13-5 = 8
            Assert.False(r.Approx);
            // 期望受伤 = E[max(1,13-def)], def=3+d6+d10。
            Assert.Equal(ExpectedDefendDamage(), r.ExpectedDamage, 6);
        }

        [Fact]
        public void C204Example_Defend_PureClamp_NoChip_Is10PercentAndZeroFloor()
        {
            // 传 minChip:0 退回纯 max(0,Atk-Def), 便于与"无保底"口径对照。
            var r = CombatMath.Defend(13, 6, 3, new[] { 6, 10 }, minChip: 0);
            Assert.Equal(0.10, r.KnockdownProb, 6);
            Assert.Equal(0, r.MinDamage);
        }

        [Fact]
        public void C204Example_Dodge_Knockdown_Is50Percent()
        {
            var r = CombatMath.Dodge(finalAttack: 13, defenderHp: 6, attackerPoint: 3);
            Assert.Equal(0.5, r.SuccessProb, 12);
            Assert.Equal(0.5, r.KnockdownProb, 12);
            Assert.Equal(0.5 * 13, r.ExpectedDamage, 12);
        }

        [Fact]
        public void C204Example_DefendIsSaferThanDodge()
        {
            var def = CombatMath.Defend(13, 6, 3, new[] { 6, 10 });
            var dodge = CombatMath.Dodge(13, 6, 3);
            Assert.True(def.KnockdownProb < dodge.KnockdownProb);
        }

        // ============================ 均匀整数区间 + 单颗判定骰 ============================

        [Fact]
        public void RangeWithJudgeDice_WideRange_IsConvolutionWithSingleD6()
        {
            int flat; int[] randomTerms; int min;
            CombatMath.RangeWithJudgeDice(2, 23, out flat, out randomTerms);
            var d = CombatMath.Distribution(flat, randomTerms, out min);
            Assert.Equal(3, min);
            Assert.Equal(29, min + d.Length - 1);
            Assert.Equal(1.0, Sum(d), 12);
            Assert.Equal(1.0 / 132.0, d[0], 12);
            Assert.Equal(1.0 / 132.0, d[d.Length - 1], 12);
            Assert.Equal(6.0 / 132.0, d[5], 12);
        }

        [Fact]
        public void RangeWithJudgeDice_KnownPoint_OnlyRangeRemainsRandom()
        {
            int flat; int[] randomTerms; int min;
            CombatMath.RangeWithJudgeDice(2, 23, out flat, out randomTerms, knownPoint: 4);
            var d = CombatMath.Distribution(flat, randomTerms, out min);
            Assert.Equal(6, min);
            Assert.Equal(27, min + d.Length - 1);
            Assert.Equal(1.0, Sum(d), 12);
            foreach (var p in d) Assert.Equal(1.0 / 22.0, p, 12);
        }

        [Fact]
        public void RangeWithJudgeDice_FixedRange_HasOnlyOneJudgeDie()
        {
            int flat; int[] randomTerms; int min;
            CombatMath.RangeWithJudgeDice(5, 5, out flat, out randomTerms);
            Assert.Equal(5, flat);
            Assert.Equal(new[] { 6 }, randomTerms);
            var d = CombatMath.Distribution(flat, randomTerms, out min);
            Assert.Equal(6, min);
            Assert.Equal(6, d.Length);
            foreach (var p in d) Assert.Equal(1.0 / 6.0, p, 12);
        }

        [Theory]
        [InlineData(2, 23, 3, 8, 6)]
        [InlineData(4, 4, 2, 2, 3)]
        [InlineData(-2, 5, 0, 3, 4)]
        public void RangeBattle_AttackAndDefend_MatchIndependentFourWayEnumeration(
            int attackMin, int attackMax, int defenseMin, int defenseMax, int defenderHp)
        {
            int attackFlat; int[] attackTerms; int defenseFlat; int[] defenseTerms;
            CombatMath.RangeWithJudgeDice(attackMin, attackMax, out attackFlat, out attackTerms);
            CombatMath.RangeWithJudgeDice(defenseMin, defenseMax, out defenseFlat, out defenseTerms);
            var attack = CombatMath.Attack(attackFlat, attackTerms, defenseFlat, defenseTerms,
                defenderHp);

            // 独立枚举区间整数和两颗判定骰，不使用 Distribution 推导期望值。
            double totalDamage = 0, totalKills = 0, defendDamage = 0, defendKnockdowns = 0;
            int outcomes = 0, minDamage = int.MaxValue, maxDamage = int.MinValue;
            for (int a = attackMin; a <= attackMax; a++)
                for (int ap = 1; ap <= 6; ap++)
                {
                    int finalAttack = a + ap;
                    var defend = CombatMath.Defend(finalAttack, defenderHp, defenseFlat, defenseTerms);
                    double lockedDamage = 0, lockedKills = 0;
                    int defenseOutcomes = 0;
                    for (int d = defenseMin; d <= defenseMax; d++)
                        for (int dp = 1; dp <= 6; dp++)
                        {
                            int finalDefense = d + dp;
                            int damage = Math.Max(1, finalAttack - finalDefense);
                            bool knockedDown = damage >= defenderHp;
                            totalDamage += damage;
                            lockedDamage += damage;
                            if (knockedDown) { totalKills++; lockedKills++; }
                            minDamage = Math.Min(minDamage, damage);
                            maxDamage = Math.Max(maxDamage, damage);
                            outcomes++;
                            defenseOutcomes++;
                        }
                    Assert.Equal(lockedDamage / defenseOutcomes, defend.ExpectedDamage, 12);
                    Assert.Equal(lockedKills / defenseOutcomes, defend.KnockdownProb, 12);
                    Assert.False(defend.Approx);
                    defendDamage += defend.ExpectedDamage;
                    defendKnockdowns += defend.KnockdownProb;
                }
            int attackOutcomes = (attackMax - attackMin + 1) * 6;
            Assert.Equal(totalDamage / outcomes, attack.ExpectedDamage, 12);
            Assert.Equal(totalKills / outcomes, attack.KillProb, 12);
            Assert.Equal(minDamage, attack.MinDamage);
            Assert.Equal(maxDamage, attack.MaxDamage);
            Assert.Equal(totalDamage / outcomes, defendDamage / attackOutcomes, 12);
            Assert.Equal(totalKills / outcomes, defendKnockdowns / attackOutcomes, 12);
        }

        [Theory]
        [InlineData(8, 0.0)]
        [InlineData(9, 1.0)]
        [InlineData(10, 1.0)]
        public void Battle_EqualityAtHpPlusDefense_IsKnockdown(int finalAttack, double expectedKnockdown)
        {
            // HP=6、防御=3，只有 A<9 才存活；A=9 已击倒。
            var attack = CombatMath.Attack(finalAttack, null, 3, null, targetHp: 6, minChip: 0);
            var defend = CombatMath.Defend(finalAttack, 6, 3, null, minChip: 0);
            Assert.Equal(expectedKnockdown, attack.KillProb, 12);
            Assert.Equal(expectedKnockdown, defend.KnockdownProb, 12);
        }

        // ============================ 闪避边界 ============================
        [Fact]
        public void Dodge_ThresholdBelowMax_SuccessIsComplement()
        {
            // 阈值 1: 需 >1 => {2,3,4,5,6} = 5/6
            Assert.Equal(5.0 / 6.0, CombatMath.Dodge(10, 3, 1).SuccessProb, 12);
            // 阈值 5: 需 >5 => {6} = 1/6
            Assert.Equal(1.0 / 6.0, CombatMath.Dodge(10, 3, 5).SuccessProb, 12);
        }

        [Fact]
        public void Dodge_ThresholdAtMax_NeedsExactMax()
        {
            // 攻方投出上限 6: 需掷 = 6 => 1/6 (UI 里显示 "=6")
            Assert.Equal(1.0 / 6.0, CombatMath.Dodge(10, 3, 6).SuccessProb, 12);
        }

        [Fact]
        public void Dodge_DeterminedZeroPoint_AlwaysSucceeds()
        {
            // 攻方已投出有效 0 点(例如摩西【破绽】把怪物骰点压到 0): 任意闪避骰都 > 0。
            var r = CombatMath.Dodge(10, 6, 0);
            Assert.Equal(1.0, r.SuccessProb, 12);
            Assert.Equal(0.0, r.KnockdownProb, 12);
            Assert.Equal(0.0, r.ExpectedDamage, 12);
        }

        [Fact]
        public void Dodge_MosesPrecisionStacks_RaiseMinPoint()
        {
            // 2 层【精密技巧】: 闪避骰只有 3..6 (4 面)。
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 2, minPoint: 3).SuccessProb, 12);
            Assert.Equal(3.0 / 4.0, CombatMath.Dodge(10, 6, 3, minPoint: 3).SuccessProb, 12);
            Assert.Equal(2.0 / 4.0, CombatMath.Dodge(10, 6, 4, minPoint: 3).SuccessProb, 12);
            Assert.Equal(1.0 / 4.0, CombatMath.Dodge(10, 6, 5, minPoint: 3).SuccessProb, 12);
            Assert.Equal(1.0 / 4.0, CombatMath.Dodge(10, 6, 6, minPoint: 3).SuccessProb, 12);

            // 3 层: 闪避骰只有 4..6 (3 面)。
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 3, minPoint: 4).SuccessProb, 12);
            Assert.Equal(2.0 / 3.0, CombatMath.Dodge(10, 6, 4, minPoint: 4).SuccessProb, 12);
            Assert.Equal(1.0 / 3.0, CombatMath.Dodge(10, 6, 5, minPoint: 4).SuccessProb, 12);
            Assert.Equal(1.0 / 3.0, CombatMath.Dodge(10, 6, 6, minPoint: 4).SuccessProb, 12);

            // 下限超过骰面上限时按上限处理，必闪。
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 0, minPoint: 9).SuccessProb, 12);
        }

        [Fact]
        public void Dodge_MinPoint_KnockdownUsesFailProbability()
        {
            var r = CombatMath.Dodge(10, 6, 5, damageOnFail: 10, minPoint: 4);
            Assert.Equal(1.0 / 3.0, r.SuccessProb, 12);
            Assert.Equal(2.0 / 3.0, r.KnockdownProb, 12);
        }

        [Fact]
        public void MosesDodgeStacks_OnlyMosesPrecisionBuff()
        {
            var buffs = new[] { new CombatMath.TargetBuff(1251201, 2) };
            Assert.Equal(2, CombatMath.MosesDodgeStacks(125, buffs));
            Assert.Equal(0, CombatMath.MosesDodgeStacks(124, buffs));       // 非摩西
            Assert.Equal(0, CombatMath.MosesDodgeStacks(125, new[] { new CombatMath.TargetBuff(1251102, 3) })); // PVP 被动
            Assert.Equal(3, CombatMath.MosesDodgeStacks(125, new[] { new CombatMath.TargetBuff(1251201, 9) })); // 封顶 3
        }

        [Fact]
        public void Dodge_FailDamageBelowHp_NoKnockdown()
        {
            // 失败只受 2 点, 血 6 => 不会被击倒, 但仍有期望伤害。
            var r = CombatMath.Dodge(finalAttack: 20, defenderHp: 6, attackerPoint: 3, damageOnFail: 2);
            Assert.Equal(0.0, r.KnockdownProb, 12);
            Assert.Equal(0.5 * 2, r.ExpectedDamage, 12);
        }

        // ============================ 防御:确定值 ============================

        [Fact]
        public void Defend_NoDice_Deterministic()
        {
            // 防御固定 10, 攻 13 => 受伤 3, 血 6 => 不倒。
            var r = CombatMath.Defend(13, 6, 10, null);
            Assert.Equal(3.0, r.ExpectedDamage, 12);
            Assert.Equal(0.0, r.KnockdownProb, 12);
            Assert.Equal(3, r.MinDamage);
            Assert.Equal(3, r.MaxDamage);
        }

        [Fact]
        public void Defend_MinChipDamage_DefaultOneWithExplicitZeroOverride()
        {
            // 默认保底模型：Atk<=Def 时仍受1点伤害；显式 0 可用于非普通战斗模型。
            var r = CombatMath.Defend(3, 6, 10, null, minChip: 1);   // 防 10 > 攻 3
            Assert.Equal(1.0, r.ExpectedDamage, 12);
            Assert.Equal(1, r.MinDamage);
            Assert.Equal(1, r.MaxDamage);
            // 显式 minChip:0 时无保底伤害。
            var r0 = CombatMath.Defend(3, 6, 10, null, minChip: 0);
            Assert.Equal(0.0, r0.ExpectedDamage, 12);
            Assert.Equal(0, r0.MaxDamage);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(0)]
        [InlineData(-2)]
        public void AttackAndDefend_DefaultChip_OneHpAlwaysKnockedDown(int finalAttack)
        {
            // 即使防御远高于攻击，普通命中仍保底 1；枚举防御骰不能降低击倒率。
            var attack = CombatMath.Attack(finalAttack, null, 10, new[] { 6 }, targetHp: 1);
            var defend = CombatMath.Defend(finalAttack, 1, 10, new[] { 6 });
            Assert.Equal(1.0, attack.ExpectedDamage, 12);
            Assert.Equal(1.0, attack.KillProb, 12);
            Assert.Equal(1, attack.MinDamage);
            Assert.Equal(1, attack.MaxDamage);
            Assert.Equal(1.0, defend.ExpectedDamage, 12);
            Assert.Equal(1.0, defend.KnockdownProb, 12);
            Assert.Equal(1, defend.MinDamage);
            Assert.Equal(1, defend.MaxDamage);
        }

        [Theory]
        [InlineData(-1, false)]
        [InlineData(0, true)]
        public void OneHp_SpecialBuffCanCancelMinimumDamage(int damageAdjust, bool immune)
        {
            var attack = CombatMath.Attack(3, null, 10, new[] { 6 }, 1,
                damageAdjust: damageAdjust, immune: immune);
            var defend = CombatMath.Defend(3, 1, 10, new[] { 6 },
                damageAdjust: damageAdjust, immune: immune);
            var dodge = CombatMath.Dodge(3, 1, 3, damageOnFail: 0,
                damageAdjust: damageAdjust, immune: immune);
            Assert.Equal(0.0, attack.KillProb, 12);
            Assert.Equal(0.0, attack.ExpectedDamage, 12);
            Assert.Equal(0.0, defend.KnockdownProb, 12);
            Assert.Equal(0.0, defend.ExpectedDamage, 12);
            Assert.Equal(0.0, dodge.KnockdownProb, 12);
            Assert.Equal(0.0, dodge.ExpectedDamage, 12);
        }

        [Theory]
        [InlineData(1, 1.0 / 6)]
        [InlineData(3, 0.5)]
        [InlineData(6, 5.0 / 6)]
        public void OneHp_DodgeCanSurviveButFailureStillHasMinimumDamage(int point, double failProb)
        {
            var dodge = CombatMath.Dodge(0, 1, point, damageOnFail: 0);
            Assert.Equal(failProb, dodge.KnockdownProb, 12);
            Assert.Equal(failProb, dodge.ExpectedDamage, 12);
            Assert.Equal(1.0 - failProb, dodge.SuccessProb, 12);
        }

        // ============================ 攻击:期望伤害 + 击杀率 ============================

        [Fact]
        public void Attack_FixedVsFixed_KillWhenLethal()
        {
            // 我攻固定 10, 目标防固定 2, 目标血 5 => 伤害 8 >= 5 => 必杀。
            var r = CombatMath.Attack(10, null, 2, null, targetHp: 5);
            Assert.Equal(8.0, r.ExpectedDamage, 12);
            Assert.Equal(1.0, r.KillProb, 12);
        }

        [Fact]
        public void Attack_TwoHpWithOneMark_IsGuaranteedKill()
        {
            // 标记 +1 是"受伤侧"修正: 即使攻击低于防御, 命中保底 1 + 标记 1 = 2,
            // 对 2 血目标必定击倒; 缺了这条标记会显示成 <100%。
            var marked = CombatMath.Attack(1, null, 10, null, targetHp: 2, minChip: 1, damageAdjust: 1);
            Assert.Equal(1.0, marked.KillProb, 12);
            Assert.Equal(2, marked.MinDamage);

            var unmarked = CombatMath.Attack(1, null, 10, null, targetHp: 2, minChip: 1, damageAdjust: 0);
            Assert.Equal(0.0, unmarked.KillProb, 12);
            Assert.Equal(1, unmarked.MinDamage);
        }

        [Fact]
        public void Attack_WithDice_KillProbBetweenZeroAndOne()
        {
            // 我攻 = 5 + d6 (6..11), 目标防固定 4, 目标血 5 => 伤害 = max(0, 攻-4) = 2..7。
            // 击杀需 伤害>=5 => 攻>=9 => 5+d6>=9 => d6>=4 => {4,5,6} = 3/6 = 0.5。
            var r = CombatMath.Attack(5, new[] { 6 }, 4, null, targetHp: 5);
            Assert.Equal(0.5, r.KillProb, 12);
        }

        [Fact]
        public void Attack_TotalProbabilityIsOne_OverJointDice()
        {
            // 联合分布应归一(通过击杀率+非击杀率=1 间接校验极端阈值)。
            var rAll = CombatMath.Attack(100, new[] { 6 }, 0, new[] { 6 }, targetHp: 1); // 必杀
            Assert.Equal(1.0, rAll.KillProb, 12);
            var rNone = CombatMath.Attack(1, new[] { 6 }, 0, new[] { 6 }, targetHp: 1000); // 必不杀
            Assert.Equal(0.0, rNone.KillProb, 12);
        }

        // ============================ 区间近似 ============================

        [Fact]
        public void EstimateFromRange_ProducesUniformOverRange()
        {
            int flat; int[] dice;
            CombatMath.EstimateFromRange(5, 19, out flat, out dice);
            int min;
            var d = CombatMath.Distribution(flat, dice, out min);
            Assert.Equal(5, min);
            Assert.Equal(15, d.Length);          // 5..19
            Assert.Equal(1.0, Sum(d), 12);
            foreach (var p in d) Assert.Equal(1.0 / 15.0, p, 12); // 均匀(近似)
        }

        // ============================ Buff 伤害修正 ============================

        [Fact]
        public void BuffTable_HasMarkAndKuangbao()
        {
            var t = CombatMath.DefaultBuffTable();
            Assert.True(t.ContainsKey(10006), "应含标记 10006");
            Assert.True(t.ContainsKey(2000801), "应含卡牌狂暴 2000801");
            Assert.Equal(1, t[10006].PerUnit);
            Assert.False(t[10006].PerLayer);
            Assert.True(t[10006].LayerScoped);
            Assert.True(t[10006].GeneralCombat);
            Assert.Equal(1, t[2000801].PerUnit);
            Assert.True(t[2000801].PerLayer);
        }

        [Fact]
        public void EvaluateTargetBuffs_MarkLayers_AreNotPerLayerDamage()
        {
            var t = CombatMath.DefaultBuffTable();
            // 标记层数是持续时间/消耗次数，不是每层 +1 伤害。
            var buffs = new[] { new CombatMath.TargetBuff(10006, 3) };
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.Equal(1, adj.Delta);
            Assert.False(adj.Immune);
            Assert.Single(adj.Applied);
        }

        [Fact]
        public void WithMarkLayers_AppendsSyntheticMark()
        {
            var list = CombatMath.WithMarkLayers(
                new[] { new CombatMath.TargetBuff(10551101, 1) }, 2); // 稳定中枢 1 层 + 标记 2 层
            var adj = CombatMath.EvaluateTargetBuffs(list, CombatMath.DefaultBuffTable());
            Assert.Equal(0, adj.Delta); // 标记固定 +1, 稳定中枢 -1
        }

        [Fact]
        public void WithMarkLayers_DoesNotDuplicateExistingMark()
        {
            var list = CombatMath.WithMarkLayers(
                new[] { new CombatMath.TargetBuff(10006, 3) }, 2);
            int count = 0, layers = -1;
            foreach (var b in list)
                if (b.BuffId == 10006) { count++; layers = b.Layers; }
            Assert.Equal(1, count);
            Assert.Equal(3, layers); // 保留原有更高层数
        }

        [Fact]
        public void WithMarkLayers_ZeroOrNegativeMark_LeavesListUnchanged()
        {
            var list = CombatMath.WithMarkLayers(
                new[] { new CombatMath.TargetBuff(10551101, 1) }, 0);
            Assert.Single(list);
            Assert.Equal(10551101, list[0].BuffId);
        }

        [Fact]
        public void EvaluateTargetBuffs_MarkPlusKuangbao_SumsDeltas()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[]
            {
                new CombatMath.TargetBuff(10006, 2),   // 标记 x2 => 固定 +1
                new CombatMath.TargetBuff(2000801, 3), // 狂暴 x3 => +3
            };
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.Equal(4, adj.Delta);
        }

        [Fact]
        public void EvaluateTargetBuffs_Reduction_IsNegative()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(10551101, 2) }; // 稳定中枢 每层 -1
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.Equal(-2, adj.Delta);
        }

        [Fact]
        public void EvaluateTargetBuffs_Immunity_SetsImmuneFlag()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(1071101, 1) }; // 护盾: 下次-99
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.True(adj.Immune);
        }

        [Fact]
        public void EvaluateTargetBuffs_DeepModification_ImmuneWhileLayersRemain()
        {
            // 幽魂暗巷科学怪人: 深度改造还有层数时这一击降为 0。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(10331101, 2) }, t);
            Assert.True(adj.Immune);
            Assert.Single(adj.Applied);
        }

        [Fact]
        public void EvaluateTargetBuffs_DeepModification_ZeroLayersIsNoLongerImmune()
        {
            // 三段人工生命体都被击倒后深度改造归零(图标可能还在), BOSS 已可被攻击:
            // 不能继续显示"目标免疫这一击"。—— 幽魂暗巷回归用例。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(10331101, 0) }, t);
            Assert.False(adj.Immune);
            Assert.Equal(0, adj.Delta);
            Assert.Empty(adj.Applied);
            Assert.Empty(adj.ContextOnly);
        }

        [Fact]
        public void EvaluateTargetBuffs_ZeroLayers_StackBuffsStopCounting()
        {
            // 层数为 0 的按层效果不再计入(否则会凭空 +1/-1)。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[]
            {
                new CombatMath.TargetBuff(10006, 0),    // 标记 x0
                new CombatMath.TargetBuff(10531201, 0), // 灰烬 x0
            }, t);
            Assert.Equal(0, adj.Delta);
            Assert.Empty(adj.Applied);
        }

        [Fact]
        public void EvaluateTargetBuffs_OneShotShield_ZeroProgressStillCounts()
        {
            // 一次性 buff(护盾)的进度不是生效条件: 即便读到 0 也要挡下这一击。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(1071101, 0) }, t);
            Assert.True(adj.Immune);
        }

        [Fact]
        public void EvaluateTargetBuffs_WeakShield_ReducesThree()
        {
            // 恋(PVP 被动 10711): 下次受到伤害 -3, 是减伤不是免疫。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(1071102, 1) }, t);
            Assert.False(adj.Immune);
            Assert.Equal(-3, adj.Delta);
        }

        [Fact]
        public void EvaluateTargetBuffs_TreasureBarrel_CapsDamagePerHit()
        {
            // 宝藏桶(1059)机制 / 铁箍宝藏桶 buff: 每次最多受到 1 点伤害。
            var t = CombatMath.DefaultBuffTable();
            var adj = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(10591101, 1) }, t);
            Assert.Equal(1, adj.MaxDamagePerHit);
            Assert.False(adj.Immune);
        }

        [Fact]
        public void DamageCap_LimitsPerHitAndKnockdown()
        {
            // 宝藏桶 6 血: 即便攻 20 也只掉 1 点, 单次攻击杀不死。
            var defend = CombatMath.Defend(20, 6, 0, null, 1, 0, false, 1);
            Assert.Equal(1.0, defend.ExpectedDamage, 12);
            Assert.Equal(1, defend.MaxDamage);
            Assert.Equal(0.0, defend.KnockdownProb, 12);

            var attack = CombatMath.Attack(20, null, 0, null, 6, 1, 0, false, 1);
            Assert.Equal(1.0, attack.ExpectedDamage, 12);
            Assert.Equal(0.0, attack.KillProb, 12);

            // 1 血目标仍会被这一点击倒。
            Assert.Equal(1.0, CombatMath.Attack(20, null, 0, null, 1, 1, 0, false, 1).KillProb, 12);

            // 闪避失败同样受上限约束。
            var dodge = CombatMath.Dodge(20, 6, 3, 6, -1, 0, false, 1);
            Assert.Equal(1.0, dodge.ExpectedDamage / (1.0 - dodge.SuccessProb), 12);
        }

        [Fact]
        public void DamageCap_DoesNotOverrideImmunity()
        {
            var res = CombatMath.Defend(20, 6, 0, null, 1, 0, true, 1);
            Assert.Equal(0.0, res.ExpectedDamage, 12);
        }

        [Fact]
        public void EvaluateTargetBuffs_ContextOnly_NotCounted()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(1291202, 5) }; // 渊蚀印记: 只吃魔渊触须/赛克斯
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.Equal(0, adj.Delta);
            Assert.False(adj.Immune);
            Assert.Single(adj.ContextOnly);
        }

        [Fact]
        public void EvaluateTargetBuffs_ContextOnly_AppliesToSummonContext()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(1291202, 1) };
            var normal = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.NormalBattle);
            var summon = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.Summon, 12911);
            Assert.Equal(0, normal.Delta);
            Assert.Single(normal.ContextOnly);
            Assert.Equal(1, summon.Delta);
            Assert.Empty(summon.ContextOnly);
        }

        [Fact]
        public void AbyssMark_CountsPerLayerAgainstSeax()
        {
            // 渊蚀印记: 每层使自身受到来自赛克斯(129)的伤害 +1。
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(CombatMath.AbyssMarkBuffId, 3) };
            var seax = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.NormalBattle, 0, true, CombatMath.SeaxHeroId);
            Assert.Equal(3, seax.Delta);
            Assert.Empty(seax.ContextOnly);
            Assert.Single(seax.Applied);
            Assert.True(CombatMath.IsSeaxDamageCause(CombatMath.SeaxHeroId));
        }

        [Fact]
        public void AbyssMark_IgnoresOtherAttackers()
        {
            // 其他角色(含怪物)打出的伤害不吃渊蚀印记, 只保留语境提示。
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(CombatMath.AbyssMarkBuffId, 3) };
            var other = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.NormalBattle, 0, true, 1003);
            Assert.Equal(0, other.Delta);
            Assert.Single(other.ContextOnly);
            var unknown = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.NormalBattle);
            Assert.Equal(0, unknown.Delta);
        }

        [Fact]
        public void AbyssMark_CountsPerLayerAgainstTentacleCauses()
        {
            // 魔渊触须: 召唤物 12911/12912, 以及它激活时执行的 perform 12903/12904。
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(CombatMath.AbyssMarkBuffId, 2) };
            foreach (long cause in new long[] { 12911, 12912, 12903, 12904 })
            {
                Assert.True(CombatMath.IsSeaxDamageCause(cause));
                var adj = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.Summon, cause);
                Assert.Equal(2, adj.Delta);
                Assert.Empty(adj.ContextOnly);
            }

            // 与赛克斯无关的来源 id 仍不生效。
            Assert.False(CombatMath.IsSeaxDamageCause(100301));
            Assert.False(CombatMath.IsSeaxDamageCause(1003));
            var other = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.Skill, 100301);
            Assert.Equal(0, other.Delta);
            Assert.Single(other.ContextOnly);
        }

        [Fact]
        public void AbyssMark_ZeroLayersHasNoEffect()
        {
            // KeepRound=1 且 IsShowIconProgressZero: 层数归零后图标可能还在, 但效果已结束。
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(CombatMath.AbyssMarkBuffId, 0) };
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.NormalBattle, 0, true, CombatMath.SeaxHeroId);
            Assert.Equal(0, adj.Delta);
            Assert.Empty(adj.Applied);
        }

        [Fact]
        public void DamageTypeMapsToDamageContext()
        {
            Assert.Equal(CombatMath.DamageContext.Skill, CombatMath.ContextFromDamageType(1));
            Assert.Equal(CombatMath.DamageContext.Summon, CombatMath.ContextFromDamageType(9));
            Assert.Equal(CombatMath.DamageContext.NormalBattle, CombatMath.ContextFromDamageType(7));
        }
        [Fact]
        public void PrecisionStrike_AppliesOnlyToMegasOrbitalBombardment()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(1221202, 1) };
            var ordinarySkill = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.Skill, 103701);
            var orbitalBombardment = CombatMath.EvaluateTargetBuffs(buffs, t, CombatMath.DamageContext.Skill, 12203);
            Assert.Equal(0, ordinarySkill.Delta);
            Assert.Single(ordinarySkill.ContextOnly);
            Assert.Equal(1, orbitalBombardment.Delta);
            Assert.Empty(orbitalBombardment.ContextOnly);
        }

        [Fact]
        public void MegasBombardment_UsesDiscardCountAndTotalCost()
        {
            Assert.Equal(0, CombatMath.MegasOrbitalBombardmentCount(1));
            Assert.Equal(2, CombatMath.MegasOrbitalBombardmentCount(5));
            Assert.Equal(5, CombatMath.MegasOrbitalBombardmentDamage(4, 6));
            Assert.Equal(6, CombatMath.MegasOrbitalBombardmentDamage(6, 9));

            // 用户口径：单炮伤害 = 3 + 总费用 ÷ 3 向上取整。
            Assert.Equal(4, CombatMath.MegasOrbitalBombardmentCount(8));
            Assert.Equal(8, CombatMath.MegasOrbitalBombardmentDamage(8, 14));
            Assert.Equal(32, CombatMath.MegasOrbitalBombardmentTotalDamage(8, 14));

            // 不足 2 张时不开炮；费用为 0 时只吃基础 3 点。
            Assert.Equal(0, CombatMath.MegasOrbitalBombardmentTotalDamage(1, 6));
            Assert.Equal(3, CombatMath.MegasOrbitalBombardmentDamage(2, 0));
            Assert.Equal(4, CombatMath.MegasOrbitalBombardmentDamage(2, 2));
        }

        [Fact]
        public void BonnieBonus_RequiresBonnieMarkedMonster()
        {
            // 真机核对：+3 已并入服务器 Atk，手动加成一律为 0，避免击杀率偏大。
            Assert.Equal(0, CombatMath.BonnieMarkedMonsterAttackBonus(127, true, true));
            Assert.Equal(0, CombatMath.BonnieMarkedMonsterAttackBonus(127, true, false));
            Assert.Equal(0, CombatMath.BonnieMarkedMonsterAttackBonus(127, false, true));
            Assert.Equal(0, CombatMath.BonnieMarkedMonsterAttackBonus(129, true, true));
        }
        [Fact]
        public void BlueHaeGyeongWeakness_AppliesOnlyToMonsterTarget()
        {
            var buffs = new[] { new CombatMath.TargetBuff(1140102, 1) };
            var table = CombatMath.DefaultBuffTable();
            var monster = CombatMath.EvaluateTargetBuffs(buffs, table, CombatMath.DamageContext.NormalBattle, 0, true);
            var player = CombatMath.EvaluateTargetBuffs(buffs, table, CombatMath.DamageContext.NormalBattle, 0, false);
            Assert.Equal(1, monster.Delta);
            Assert.Single(monster.Applied);
            Assert.Equal(0, player.Delta);
            Assert.Single(player.ContextOnly);
        }
        [Fact]
        public void KnownSkillLabels_MatchObservedCharacterSkills()
        {
            Assert.Equal("梅加斯·轨道轰炸", CombatMath.KnownSkillLabel(12203));
            Assert.Equal("照·降神", CombatMath.KnownSkillLabel(12402));
            Assert.Equal("赛克斯·魔域转化", CombatMath.KnownSkillLabel(12902));
            Assert.Equal("蓝海晴·虚弱印记", CombatMath.KnownSkillLabel(11403));
            Assert.Equal("邦妮·隐匿行动", CombatMath.KnownSkillLabel(12702));
            Assert.Null(CombatMath.KnownSkillLabel(99999));
        }

        [Fact]
        public void EvaluateTargetBuffs_UnknownBuff_Ignored()
        {
            var t = CombatMath.DefaultBuffTable();
            var buffs = new[] { new CombatMath.TargetBuff(999999, 4) };
            var adj = CombatMath.EvaluateTargetBuffs(buffs, t);
            Assert.Equal(0, adj.Delta);
            Assert.Empty(adj.Applied);
            Assert.Empty(adj.ContextOnly);
        }

        [Fact]
        public void Defend_WithVulnerability_RaisesKnockdown()
        {
            // 攻13, 防基础3+1×d6, 血6。裸算 vs +2 易伤(标记x2)对比击倒率。
            var baseR = CombatMath.Defend(13, 6, 3, new[] { 6 });
            var buffed = CombatMath.Defend(13, 6, 3, new[] { 6 }, 1, 2, false);
            Assert.True(buffed.KnockdownProb >= baseR.KnockdownProb);
            Assert.True(buffed.ExpectedDamage > baseR.ExpectedDamage);
        }

        [Fact]
        public void Defend_Immune_ZeroDamageNoKnockdown()
        {
            var r = CombatMath.Defend(99, 1, 0, null, 1, 0, true);
            Assert.Equal(0.0, r.ExpectedDamage, 9);
            Assert.Equal(0.0, r.KnockdownProb, 9);
        }

        [Fact]
        public void Attack_WithVulnerability_RaisesKill()
        {
            // 我方攻锁定10, 目标防基础4+1×d6, 目标血5。+2 易伤应提高击杀率。
            var baseR = CombatMath.Attack(10, null, 4, new[] { 6 }, 5);
            var buffed = CombatMath.Attack(10, null, 4, new[] { 6 }, 5, 1, 2, false);
            Assert.True(buffed.KillProb >= baseR.KillProb);
            Assert.True(buffed.ExpectedDamage > baseR.ExpectedDamage);
        }

        [Fact]
        public void Attack_TargetImmune_NoKill()
        {
            var r = CombatMath.Attack(99, null, 0, null, 1, 1, 0, true);
            Assert.Equal(0.0, r.KillProb, 9);
            Assert.Equal(0.0, r.ExpectedDamage, 9);
        }

        [Fact]
        public void Dodge_WithVulnerability_RaisesKnockdownOnFail()
        {
            // 攻8, 血6, 攻方骰点3。闪避失败承受8; 裸算不致命, +? 不改成功率但影响失败伤害/击倒。
            var baseR = CombatMath.Dodge(8, 6, 3, 6, 5);          // 失败承受5, 5<6 不击倒
            var buffed = CombatMath.Dodge(8, 6, 3, 6, 5, 2, false); // 失败承受5+2=7>=6 击倒
            Assert.Equal(baseR.SuccessProb, buffed.SuccessProb, 9); // 易伤不改闪避成功率
            Assert.True(buffed.KnockdownProb > baseR.KnockdownProb);
        }

        [Fact]
        public void EvaluateTargetBuffs_NullSafe()
        {
            var adj = CombatMath.EvaluateTargetBuffs(null, null);
            Assert.Equal(0, adj.Delta);
            Assert.NotNull(adj.Applied);
            Assert.NotNull(adj.ContextOnly);
        }

        // ============================ 森秋幻境 & 新增 Buff ============================

        [Fact]
        public void DefaultBuffTable_NewMapAndMissingBuffs()
        {
            var t = CombatMath.DefaultBuffTable();

            // 圣剑守护 (8000001): 固定减伤 -2，不按层数叠加
            var sword1 = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(8000001, 1) }, t);
            var sword2 = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(8000001, 3) }, t);
            Assert.Equal(-2, sword1.Delta);
            Assert.Equal(-2, sword2.Delta);

            // 磨刀石 (5008202) 与 自适应核心 (5007502): 各自 -1
            Assert.Equal(-1, CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(5008202, 0) }, t).Delta);
            Assert.Equal(-1, CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(5007502, 0) }, t).Delta);

            // 人人平等 (3002001): 下次受到伤害 -10（一次性）
            var eqMain = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(3002001, 0) }, t);
            var eqPursuit = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(3002001, 0) }, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: true);
            Assert.Equal(-10, eqMain.Delta);
            Assert.Equal(0, eqPursuit.Delta);

            // 坚固 (20002): 单次受伤上限 1
            var sturdy = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(20002, 0) }, t);
            Assert.Equal(1, sturdy.MaxDamagePerHit);
            Assert.False(sturdy.Immune);

            // 无敌 (20000) / 格挡 (20001) / 遮蔽气息 (1030201): 免疫
            foreach (int id in new[] { 20000, 20001, 1030201 })
            {
                var imm = CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(id, 0) }, t);
                Assert.True(imm.Immune);
            }
        }

        [Fact]
        public void EvaluateTargetBuffs_ExcludeOneShot_FiltersConsumedOnHitOnly()
        {
            var t = CombatMath.DefaultBuffTable();
            // 一次性受击消耗 buff: 霉运/易伤/好运/护盾-99/护盾-3/人人平等
            var oneShots = new[]
            {
                new CombatMath.TargetBuff(4000401, 0),
                new CombatMath.TargetBuff(3200501, 0),
                new CombatMath.TargetBuff(4000301, 0),
                new CombatMath.TargetBuff(1071101, 0),
                new CombatMath.TargetBuff(1071102, 0),
                new CombatMath.TargetBuff(3002001, 0),
            };
            var mainHit = CombatMath.EvaluateTargetBuffs(oneShots, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: false);
            var pursuit = CombatMath.EvaluateTargetBuffs(oneShots, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: true);
            Assert.True(mainHit.Immune);
            Assert.Equal(0, pursuit.Delta);
            Assert.False(pursuit.Immune);

            // 持续性 buff: 标记(+1)、虚弱印记(+1)、圣剑守护(-2) 在追击时仍生效
            var persistent = new[]
            {
                new CombatMath.TargetBuff(10006, 2),
                new CombatMath.TargetBuff(1140102, 0),
                new CombatMath.TargetBuff(8000001, 0),
            };
            var pAdj = CombatMath.EvaluateTargetBuffs(persistent, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: true);
            Assert.Equal(0, pAdj.Delta); // +1 +1 -2 = 0
            Assert.Equal(3, pAdj.Applied.Count);

            // 持续免疫: 深度改造(10331101, layers>0) 与 格挡(20001, 被挑战后解除) 追击时仍免疫
            Assert.True(CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(10331101, 2) }, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: true).Immune);
            Assert.True(CombatMath.EvaluateTargetBuffs(new[] { new CombatMath.TargetBuff(20001, 0) }, t, CombatMath.DamageContext.NormalBattle, 0, true, 0, excludeOneShot: true).Immune);
        }

        [Fact]
        public void ThornyBuff_DetectedRegardlessOfZeroProgress_AndLeavesDefenseDieOnly()
        {
            // 非叠层一次性 buff 在实时容器里 Progress 可能为 0，必须同样识别
            Assert.True(CombatMath.HasThornyIgnoreDefense(new[] { new CombatMath.TargetBuff(CombatMath.ThornyBuffId, 0) }));
            Assert.True(CombatMath.HasThornyIgnoreDefense(new[] { new CombatMath.TargetBuff(CombatMath.ThornyBuffId, 1) }));
            Assert.False(CombatMath.HasThornyIgnoreDefense(new[] { new CombatMath.TargetBuff(8000001, 1) }));
            Assert.False(CombatMath.HasThornyIgnoreDefense(null));

            // 攻 10 打防 5+d6：常规攻击期望低于无视防御(仅留 d6)
            var normal = CombatMath.Attack(10, null, 5, new[] { 6 }, 6);
            var thorny = CombatMath.Attack(10, null, 0, new[] { 6 }, 6);
            Assert.True(thorny.ExpectedDamage > normal.ExpectedDamage);
            Assert.Equal(4.0, thorny.MinDamage); // 10 - 6
            Assert.Equal(9.0, thorny.MaxDamage); // 10 - 1
            Assert.Equal(4.0 / 6.0, thorny.KillProb, 12); // 防御骰 1..4 时伤害 9..6 >= 6
        }

        // ============================ 照 PVE【降神】追击 ============================

        [Fact]
        public void ZhaoPursuit_BuffDetectionAndFormulaCases()
        {
            // 1240202/1240201 是回合类非叠层 buff (Progress 可为 0)
            Assert.True(CombatMath.HasDivineDescent(new[] { new CombatMath.TargetBuff(CombatMath.DivineDescentBuffId, 0) }));
            Assert.True(CombatMath.HasZhaoCasterBuff(new[] { new CombatMath.TargetBuff(CombatMath.ZhaoCasterBuffId, 0) }));
            Assert.Equal(3, CombatMath.FoxLightStacks(new[] { new CombatMath.TargetBuff(CombatMath.FoxLightBuffId, 3) }));
            Assert.Equal(0, CombatMath.FoxLightStacks(new[] { new CombatMath.TargetBuff(CombatMath.FoxLightBuffId, 0) }));

            // 狐光 0 层：不触发追击
            Assert.Equal(0, CombatMath.ZhaoPursuitAttack(6, 0));
            Assert.Equal(0, CombatMath.ZhaoPursuitDamage(6, 0, 0));

            // 实测日志回归 Case A: 照4攻 + 狐光1 - 目标2防 = 3
            Assert.Equal(5, CombatMath.ZhaoPursuitAttack(4, 1));
            Assert.Equal(3, CombatMath.ZhaoPursuitDamage(4, 1, 2));

            // 实测日志回归 Case B: 照3攻 + 狐光1 - 目标0防 + 标记1 = 5
            Assert.Equal(5, CombatMath.ZhaoPursuitDamage(3, 1, 0, damageAdjust: 1));

            // 保底 1 伤：照2攻 + 狐光1 <= 目标5防 → 基础保底 1，再叠减伤可归零
            Assert.Equal(1, CombatMath.ZhaoPursuitDamage(2, 1, 5));
            Assert.Equal(0, CombatMath.ZhaoPursuitDamage(2, 1, 5, damageAdjust: -2));

            // 单次上限与免疫
            Assert.Equal(1, CombatMath.ZhaoPursuitDamage(8, 2, 0, maxDamage: 1));
            Assert.Equal(0, CombatMath.ZhaoPursuitDamage(8, 2, 0, immune: true));
        }

        [Fact]
        public void Attack_WithZhaoPursuit_AddsPursuitOnlyWhenMainHitDoesNotKill()
        {
            // 主攻确定打 5，目标血 8，追击 3 → 总伤 8，100% 击杀
            var withPursuit = CombatMath.Attack(5, null, 0, null, targetHp: 8, pursuitDamage: 3);
            Assert.Equal(1.0, withPursuit.KillProb, 12);
            Assert.Equal(8, withPursuit.TypicalDamage);
            Assert.Equal(8.0, withPursuit.ExpectedDamage, 12);
            Assert.Equal(3, withPursuit.PursuitDamage);

            // 主攻确定打 5，目标血 5（主攻已击杀）→ 不追加溢出追击伤害
            var mainKills = CombatMath.Attack(5, null, 0, null, targetHp: 5, pursuitDamage: 3);
            Assert.Equal(1.0, mainKills.KillProb, 12);
            Assert.Equal(5, mainKills.TypicalDamage);
            Assert.Equal(5.0, mainKills.ExpectedDamage, 12);

            // 主攻被一次性护盾(immune=true)挡成 0，随后追击(pursuitDamage=4)命中 4 血目标 → 100% 击杀
            var shieldBroken = CombatMath.Attack(10, null, 0, null, targetHp: 4, immune: true, pursuitDamage: 4);
            Assert.Equal(1.0, shieldBroken.KillProb, 12);
            Assert.Equal(4, shieldBroken.TypicalDamage);
        }

        [Fact]
        public void PreviewCardOdds_ZhaoPursuit_HighCostCardAndDragonRoar()
        {
            // 攻 4，目标防 4(无骰)，目标血 7；当前狐光 0 层。
            // 预览 1 费 +1..+1 牌：不触发狐光，总伤 5-4=1 < 7 → 击杀率 0
            double lowCost = CombatMath.PreviewCardOdds(
                attacking: true, minBonus: 1, maxBonus: 1,
                attackFlat: 4, attackDice: Array.Empty<int>(),
                defenseFlat: 4, defenseDice: Array.Empty<int>(),
                targetHp: 7,
                hasZhaoPursuit: true, zhaoPanelAtk: 9, foxLightLayers: 0, cardCost: 1, targetPanelDef: 4);
            Assert.Equal(0.0, lowCost, 12);

            // 预览 2 费 +1..+1 牌：狐光 0→1，追击 = 9+1-4 = 6，主攻1+追击6 = 7 >= 7 → 击杀率 1
            double highCost = CombatMath.PreviewCardOdds(
                attacking: true, minBonus: 1, maxBonus: 1,
                attackFlat: 4, attackDice: Array.Empty<int>(),
                defenseFlat: 4, defenseDice: Array.Empty<int>(),
                targetHp: 7,
                hasZhaoPursuit: true, zhaoPanelAtk: 9, foxLightLayers: 0, cardCost: 2, targetPanelDef: 4);
            Assert.Equal(1.0, highCost, 12);

            // 龙之咆哮(10013，+3 攻，目标防 -3)：防 4→1，主攻(4+3-1=6) + 追击(照3+狐光1-1=3) = 9 >= 9 → 击杀率 1
            double dragonRoar = CombatMath.PreviewCardOdds(
                attacking: true, minBonus: 3, maxBonus: 3,
                attackFlat: 4, attackDice: Array.Empty<int>(),
                defenseFlat: 4, defenseDice: Array.Empty<int>(),
                targetHp: 9,
                cardId: CombatMath.DragonRoarCardId, baseDefense: 4,
                hasZhaoPursuit: true, zhaoPanelAtk: 3, foxLightLayers: 1, cardCost: 1, targetPanelDef: 4);
            Assert.Equal(1.0, dragonRoar, 12);
        }

        // ============================ 闪避反击 (10014) 闪避点数加成 ============================

        [Fact]
        public void Dodge_WithDodgeBonus_CapsEffectiveRollAtJudgeLimit()
        {
            // 闪避点数+2：实际点数 = min(6, 原始骰点 + 2)
            // 攻方投 1 或 2 时，1+2=3 > 2 → 必闪 (6/6)
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 1, dodgeBonus: 2).SuccessProb, 12);
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 2, dodgeBonus: 2).SuccessProb, 12);
            // 攻方投 3：需 2..6 (5/6)
            Assert.Equal(5.0 / 6.0, CombatMath.Dodge(10, 6, 3, dodgeBonus: 2).SuccessProb, 12);
            // 攻方投 4：需 3..6 (4/6)
            Assert.Equal(4.0 / 6.0, CombatMath.Dodge(10, 6, 4, dodgeBonus: 2).SuccessProb, 12);
            // 攻方投 5：4+2=6 > 5，3+2=5 不大于 5 → 4..6 (3/6)
            Assert.Equal(3.0 / 6.0, CombatMath.Dodge(10, 6, 5, dodgeBonus: 2).SuccessProb, 12);
            // 攻方投 6：需 min(6, roll+2) == 6，即 4..6 (3/6)
            Assert.Equal(3.0 / 6.0, CombatMath.Dodge(10, 6, 6, dodgeBonus: 2).SuccessProb, 12);

            // 两张【闪避反击】(+4)：攻方投 6 时 2..6+4>=6 → 5/6；攻方投 4 时必闪
            Assert.Equal(5.0 / 6.0, CombatMath.Dodge(10, 6, 6, dodgeBonus: 4).SuccessProb, 12);
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 4, dodgeBonus: 4).SuccessProb, 12);
        }

        [Fact]
        public void Dodge_WithMosesMinPointAndDodgeBonus_CombinesBoth()
        {
            // 摩西 3 层精密技巧（闪避骰 4..6）+ 【闪避反击】(+2)：最小点数 4+2=6，即使攻方投 6 也必闪
            var r = CombatMath.Dodge(10, 6, 6, minPoint: 4, dodgeBonus: 2);
            Assert.Equal(1.0, r.SuccessProb, 12);
            Assert.Equal(0.0, r.KnockdownProb, 12);

            // 摩西 2 层精密技巧（闪避骰 3..6）+ +1 闪避点数：攻方投 6 时 5,6 成功 → 2/4
            Assert.Equal(2.0 / 4.0, CombatMath.Dodge(10, 6, 6, minPoint: 3, dodgeBonus: 1).SuccessProb, 12);
        }

        // ============================ 攻方造成伤害 Buff (艾玛拿出勇气 / 仪礼剑 / 甜点旗帜) ============================

        [Fact]
        public void EvaluateAttackerBuffs_EmmaCourage_AppliesEvenWithZeroProgressAndStacksAcrossInstances()
        {
            var table = CombatMath.DefaultAttackerBuffTable();

            // 实机回放 1796714044825320：3080101 非叠层回合 Buff 的 Progress 恒为 0，仍稳定 +1 伤害
            var single = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.EmmaCourageBuffId, 0) }, table);
            Assert.Equal(1, single.Delta);
            Assert.Contains("拿出勇气 +1", single.Applied);

            // 实机回放 1796885463550416：同回合获得两份 3080101 实例 → 伤害 +2
            var doubled = CombatMath.EvaluateAttackerBuffs(
                new[]
                {
                    new CombatMath.TargetBuff(CombatMath.EmmaCourageBuffId, 0),
                    new CombatMath.TargetBuff(CombatMath.EmmaCourageBuffId, 0),
                }, table);
            Assert.Equal(2, doubled.Delta);
            Assert.Equal(2, doubled.Applied.Count);
        }

        [Fact]
        public void EvaluateAttackerBuffs_CeremonialSwordAndDessertFlag_ScaleWithProgress()
        {
            var table = CombatMath.DefaultAttackerBuffTable();

            // 仪礼剑 5010001：拿到即 Progress=1 (+1)，每次被击倒递增为 2/3 (+2/+3)；0 层不生效
            var sword0 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 0) }, table);
            Assert.Equal(0, sword0.Delta);
            Assert.Empty(sword0.Applied);

            var sword1 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 1) }, table);
            Assert.Equal(1, sword1.Delta);
            Assert.Contains("仪礼剑 +1", sword1.Applied);

            var sword3 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 3) }, table);
            Assert.Equal(3, sword3.Delta);
            Assert.Contains("仪礼剑x3 +3", sword3.Applied);

            // 甜点旗帜 5010201：每层 +1，0 层忽略
            var flag0 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.DessertFlagBuffId, 0) }, table);
            Assert.Equal(0, flag0.Delta);

            var flag2 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.DessertFlagBuffId, 2) }, table);
            Assert.Equal(2, flag2.Delta);
            Assert.Contains("甜点旗帜x2 +2", flag2.Applied);
        }

        [Fact]
        public void EvaluateAttackerBuffs_CombinesMultipleBuffsAndIgnoresMapEvent()
        {
            var table = CombatMath.DefaultAttackerBuffTable();
            var buffs = new[]
            {
                new CombatMath.TargetBuff(CombatMath.EmmaCourageBuffId, 0),
                new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 2),
                new CombatMath.TargetBuff(CombatMath.DessertFlagBuffId, 1),
                new CombatMath.TargetBuff(999999, 5), // 未知 buff 忽略
            };

            var normal = CombatMath.EvaluateAttackerBuffs(buffs, table, CombatMath.DamageContext.NormalBattle);
            Assert.Equal(4, normal.Delta);
            Assert.Equal(3, normal.Applied.Count);

            var skill = CombatMath.EvaluateAttackerBuffs(buffs, table, CombatMath.DamageContext.Skill);
            Assert.Equal(4, skill.Delta);

            var mapEvent = CombatMath.EvaluateAttackerBuffs(buffs, table, CombatMath.DamageContext.MapEvent);
            Assert.Equal(0, mapEvent.Delta);
            Assert.Empty(mapEvent.Applied);
        }

        [Fact]
        public void AttackerDamageBuffs_CombineWithCombatMathAndRespectImmunityAndCap()
        {
            var atkTable = CombatMath.DefaultAttackerBuffTable();
            var defTable = CombatMath.DefaultBuffTable();

            // 实机回放 1796714044825320：拿出勇气(3080101:0) + 仪礼剑(5010001:1) = +2
            // Atk=21 Def=7 → base=14, actual=16；对 16 血目标必杀，无加成时击杀率为 0
            var atkAdj = CombatMath.EvaluateAttackerBuffs(
                new[]
                {
                    new CombatMath.TargetBuff(CombatMath.EmmaCourageBuffId, 0),
                    new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 1),
                }, atkTable);
            var withoutBonus = CombatMath.Attack(21, null, 7, null, targetHp: 16);
            var withBonus = CombatMath.Attack(21, null, 7, null, targetHp: 16, damageAdjust: atkAdj.Delta);
            Assert.Equal(0.0, withoutBonus.KillProb, 12);
            Assert.Equal(1.0, withBonus.KillProb, 12);
            Assert.Equal(16, withBonus.TypicalDamage);

            // 目标有灰烬(10531201, 3层=-3) + 攻方仪礼剑(5010001, 2层=+2) → 净修正 -1
            var defAdj = CombatMath.EvaluateTargetBuffs(
                new[] { new CombatMath.TargetBuff(10531201, 3) }, defTable);
            var sword2 = CombatMath.EvaluateAttackerBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.CeremonialSwordBuffId, 2) }, atkTable);
            var netAtk = CombatMath.Attack(15, null, 5, null, targetHp: 9, damageAdjust: defAdj.Delta + sword2.Delta);
            Assert.Equal(9, netAtk.TypicalDamage);
            Assert.Equal(1.0, netAtk.KillProb, 12);

            // 目标免疫 / 宝藏桶单次上限 1：攻方增伤不突破免疫与单次受伤上限
            var immuneHit = CombatMath.Attack(21, null, 7, null, targetHp: 1, damageAdjust: atkAdj.Delta, immune: true);
            Assert.Equal(0, immuneHit.TypicalDamage);
            Assert.Equal(0.0, immuneHit.KillProb, 12);

            var cappedHit = CombatMath.Attack(21, null, 7, null, targetHp: 2, damageAdjust: atkAdj.Delta, maxDamage: 1);
            Assert.Equal(1, cappedHit.TypicalDamage);
            Assert.Equal(0.0, cappedHit.KillProb, 12);

            // 防守方闪避失败时同样承受攻方增伤（10 攻打 11 血，有拿出勇气+1 → 失败承受 11 致死）
            var dodgeNoBonus = CombatMath.Dodge(10, defenderHp: 11, attackerPoint: 3, damageAdjust: 0);
            var dodgeWithCourage = CombatMath.Dodge(10, defenderHp: 11, attackerPoint: 3, damageAdjust: 1);
            Assert.Equal(0.0, dodgeNoBonus.KnockdownProb, 12);
            Assert.Equal(0.5, dodgeWithCourage.KnockdownProb, 12);

            // 照【降神】追击：照自身带仪礼剑 2 层，追击伤害同样 +2
            Assert.Equal(5, CombatMath.ZhaoPursuitDamage(zhaoPanelAtk: 5, foxLightLayers: 2, targetPanelDef: 4, damageAdjust: sword2.Delta));
        }

        // ============================ v3.0.8 审计修复：新筹码 / Buff / 骰面 / Bug 回归 ============================

        [Fact]
        public void MarkBonusDelta_IsFixedPlusOneAndDoesNotStack()
        {
            Assert.Equal(0, CombatMath.MarkBonusDelta(0, 0));
            Assert.Equal(1, CombatMath.MarkBonusDelta(0, 1));
            Assert.Equal(1, CombatMath.MarkBonusDelta(0, 2)); // 双瞄具只新增 +1 受伤
            Assert.Equal(0, CombatMath.MarkBonusDelta(1, 1)); // 目标已有标记时不重复加伤
            Assert.Equal(0, CombatMath.MarkBonusDelta(3, 2));
        }

        [Fact]
        public void PandaVulnerable_SpellCounter_AndZhaoPursuitContext()
        {
            var table = CombatMath.DefaultBuffTable();

            // 潘大猛 PVP 被动 1101101（Progress=0 非叠层）→ 受伤 +1
            var panda = CombatMath.EvaluateTargetBuffs(
                new[] { new CombatMath.TargetBuff(CombatMath.PandaVulnerableBuffId, 0) }, table);
            Assert.Equal(1, panda.Delta);

            // 果冻大法师 10781201【法术反制】：普通战斗不减伤，战斗外（Skill/Card/Relic）减 3
            var scBuffs = new[] { new CombatMath.TargetBuff(CombatMath.SpellCounterBuffId, 0) };
            var normal = CombatMath.EvaluateTargetBuffs(scBuffs, table, CombatMath.DamageContext.NormalBattle);
            Assert.Equal(0, normal.Delta);
            Assert.NotEmpty(normal.ContextOnly);
            Assert.Equal(-3, CombatMath.EvaluateTargetBuffs(scBuffs, table, CombatMath.DamageContext.Skill, 12402, true, CombatMath.ZhaoHeroId).Delta);
            Assert.Equal(-3, CombatMath.EvaluateTargetBuffs(scBuffs, table, CombatMath.DamageContext.Relic, CombatMath.RailgunRelicId, true, 102).Delta);
            Assert.Equal(-3, CombatMath.EvaluateTargetBuffs(scBuffs, table, CombatMath.DamageContext.Card).Delta);

            // 赛克斯渊蚀印记(1291202)：照(124)追击不吃渊蚀印记，赛克斯(129)才吃
            var abyss = new[] { new CombatMath.TargetBuff(CombatMath.AbyssMarkBuffId, 3) };
            Assert.Equal(0, CombatMath.EvaluateTargetBuffs(abyss, table, CombatMath.DamageContext.Skill, 12402, true, CombatMath.ZhaoHeroId).Delta);
            Assert.Equal(3, CombatMath.EvaluateTargetBuffs(abyss, table, CombatMath.DamageContext.NormalBattle, 0, true, CombatMath.SeaxHeroId).Delta);
        }

        [Fact]
        public void Airbag_NegatesLethalIncludingExactHpButAllowsNonLethal()
        {
            // 复现回放 1797067145482029 F3274：6 血受 6 伤（刚好相等）触发安全气囊归 0
            var exact = CombatMath.Defend(13, defenderHp: 6, defenseFlat: 7, defenseDice: null, lethalShield: true);
            Assert.Equal(0, exact.TypicalDamage);
            Assert.Equal(0.0, exact.KnockdownProb, 12);

            // 13 血受 31 伤归 0
            var overkill = CombatMath.Defend(43, defenderHp: 13, defenseFlat: 12, defenseDice: null, lethalShield: true);
            Assert.Equal(0, overkill.MaxDamage);
            Assert.Equal(0.0, overkill.KnockdownProb, 12);

            // 6 血受 5 伤（非致死）正常掉血
            var chip = CombatMath.Defend(12, defenderHp: 6, defenseFlat: 7, defenseDice: null, lethalShield: true);
            Assert.Equal(5, chip.TypicalDamage);
            Assert.Equal(0.0, chip.KnockdownProb, 12);

            // 闪避失败原本致死，有安全气囊则归 0、被击倒率 0
            var dodge = CombatMath.Dodge(10, defenderHp: 6, attackerPoint: 3, lethalShield: true);
            Assert.Equal(0.0, dodge.KnockdownProb, 12);
            Assert.Equal(0.0, dodge.ExpectedDamage, 12);

            // 攻击面对有安全气囊的 6 血目标（10 攻 vs 4 防 = 6）→ 归 0 且不击杀
            var atk = CombatMath.Attack(10, null, 4, null, targetHp: 6, targetLethalShield: true);
            Assert.Equal(0, atk.TypicalDamage);
            Assert.Equal(0.0, atk.KillProb, 12);
        }

        [Fact]
        public void RailgunDamage_MatchesOfficialReplaySamples()
        {
            Assert.Equal(3, CombatMath.RailgunDamage(5));
            Assert.Equal(5, CombatMath.RailgunDamage(10));
            Assert.Equal(7, CombatMath.RailgunDamage(14));
            Assert.Equal(11, CombatMath.RailgunDamage(19, damageAdjust: 1)); // ceil(19/2)=10 + 标记1
            Assert.Equal(14, CombatMath.RailgunDamage(22, damageAdjust: 3)); // 11 + 仪礼剑3
            Assert.Equal(15, CombatMath.RailgunDamage(24, damageAdjust: 3)); // 12 + 仪礼剑3
            Assert.Equal(6, CombatMath.RailgunDamage(8, damageAdjust: 2));
            Assert.Equal(0, CombatMath.RailgunDamage(24, damageAdjust: 3, immune: true));
            Assert.Equal(1, CombatMath.RailgunDamage(24, damageAdjust: 3, maxDamage: 1));
        }

        [Fact]
        public void PsychedelicSoupAndTwinKoi_ComputeExactDiscreteDiceDistributions()
        {
            Assert.Equal(new[] { 1, 6 }, CombatMath.ResolveJudgeDieOutcomes(6, false, true, true));
            Assert.Equal(new[] { 1, 3 }, CombatMath.ResolveJudgeDieOutcomes(6, false, true, true, maxCap: 3));
            Assert.Equal(new[] { 6 }, CombatMath.ResolveJudgeDieOutcomes(6, true, true, false));
            Assert.Equal(new[] { 3 }, CombatMath.ResolveJudgeDieOutcomes(6, true, true, true, maxCap: 3));
            Assert.Null(CombatMath.ResolveJudgeDieOutcomes(6, true, false, false)); // 双鲤仅影响攻击骰
            Assert.Equal(new[] { 0 }, CombatMath.ResolveJudgeDieOutcomes(6, true, true, true, fixedPoint: 0));

            // 交错双鲤：5 攻 + 必 6 = 11，打 4 防 7 血 → 100% 击杀
            CombatMath.RangeWithOptionalCustomDie(5, 5, out int aFlat, out int[] aDice, 6, null, new[] { 6 });
            var koiAtk = CombatMath.Attack(aFlat, aDice, 4, null, targetHp: 7, attackDieOutcomes: new[] { 6 });
            Assert.Equal(1.0, koiAtk.KillProb, 12);
            Assert.Equal(7, koiAtk.TypicalDamage);

            // 迷幻海鲜汤：5 攻 + {1,6} = {6,11} 各 50%，打 4 防 7 血 → 50% 击杀，期望 (2+7)/2 = 4.5
            CombatMath.RangeWithOptionalCustomDie(5, 5, out int sFlat, out int[] sDice, 6, null, new[] { 1, 6 });
            var soupAtk = CombatMath.Attack(sFlat, sDice, 4, null, targetHp: 7, attackDieOutcomes: new[] { 1, 6 });
            Assert.Equal(0.5, soupAtk.KillProb, 12);
            Assert.Equal(4.5, soupAtk.ExpectedDamage, 12);

            // 迷幻海鲜汤闪避：面对攻骰 1..6 均为 50% 成功，面对 0 为 100%
            Assert.Equal(0.5, CombatMath.Dodge(10, 6, 1, dodgeDieOutcomes: new[] { 1, 6 }).SuccessProb, 12);
            Assert.Equal(0.5, CombatMath.Dodge(10, 6, 5, dodgeDieOutcomes: new[] { 1, 6 }).SuccessProb, 12);
            Assert.Equal(0.5, CombatMath.Dodge(10, 6, 6, dodgeDieOutcomes: new[] { 1, 6 }).SuccessProb, 12);
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 0, dodgeDieOutcomes: new[] { 1, 6 }).SuccessProb, 12);
            // 叠加【闪避反击】(+2)：面对攻骰 2，1+2=3 > 2 → 100% 必闪
            Assert.Equal(1.0, CombatMath.Dodge(10, 6, 2, dodgeBonus: 2, dodgeDieOutcomes: new[] { 1, 6 }).SuccessProb, 12);

            // 摩西 PVP【破绽】(1250101) 仅限制防御骰上限 3，不限制闪避骰
            var cappedDef = CombatMath.ResolveJudgeDieOutcomes(6, false, isAttacking: false, hasPsychedelicSoup: true, null, maxCap: 3);
            var uncappedDodge = CombatMath.ResolveJudgeDieOutcomes(6, false, isAttacking: false, hasPsychedelicSoup: true, null, maxCap: 0);
            Assert.Equal(new[] { 1, 3 }, cappedDef);
            Assert.Equal(new[] { 1, 6 }, uncappedDodge);
            Assert.Equal(0.5, CombatMath.Dodge(10, 6, 4, dodgeDieOutcomes: uncappedDodge).SuccessProb, 12);
        }

        [Fact]
        public void FormatBuffTail_MergesDuplicatesBeforeLimitingToTwo()
        {
            Assert.Equal(string.Empty, CombatMath.FormatBuffTail(null));
            Assert.Equal(string.Empty, CombatMath.FormatBuffTail(Array.Empty<string>()));
            Assert.Equal("  (拿出勇气x2 / 仪礼剑x2)", CombatMath.FormatBuffTail(new[] { "拿出勇气 +1", "拿出勇气 +1", "仪礼剑x2 +2" }));
            Assert.Equal("  (拿出勇气x3 / 仪礼剑x2)", CombatMath.FormatBuffTail(new[] { "拿出勇气 +1", "仪礼剑x2 +2", "拿出勇气 +1", "甜点旗帜 +1", "拿出勇气 +1" }));
            Assert.Equal("  (标记 / 狂暴x2)", CombatMath.FormatBuffTail(new[] { "标记 +1", "狂暴x2 +2", "虚弱印记 +1" }));
        }

        // ============================ 辅助 ============================

        private static double Sum(double[] a)
        {
            double s = 0; foreach (var x in a) s += x; return s;
        }

        // 精确期望防御伤害: def = 3 + d6 + d10, 受伤 = max(1, 13 - def)(命中保底 1, 回放校准)。
        private static double ExpectedDefendDamage()
        {
            double sum = 0;
            for (int a = 1; a <= 6; a++)
                for (int b = 1; b <= 10; b++)
                {
                    int def = 3 + a + b;
                    int dmg = Math.Max(1, 13 - def);   // finalAttack=13>0, 保底 1
                    sum += dmg;
                }
            return sum / 60.0;
        }
    }
}
