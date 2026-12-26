using System;
using System.Collections.Generic;

namespace CombatOddsMod
{
    public static partial class CombatMath
    {
        /// <summary>防御按钮上方的计算结果（防御存活率、伤害区间与不死骰点）。</summary>
        public struct DefendChoiceAnalysis
        {
            public double SurviveProb;
            public double KnockdownProb;
            public double ExpectedDamage;
            public int TypicalDamage;
            public int MinDamage;
            public int MaxDamage;
            public int[] AllRolls;
            public int[] GuaranteedSafeRolls;
            public int[] PossibleSafeRolls;
            public string DamageText;
            public string SafeDiceText;
        }

        /// <summary>闪避按钮上方的计算结果（闪避成功率、存活率、失败受伤与不死骰点）。</summary>
        public struct DodgeChoiceAnalysis
        {
            public bool Available;
            public double DodgeSuccessProb;
            public double SurviveProb;
            public double KnockdownProb;
            public double ExpectedDamage;
            public int TypicalDamage;
            public int FailDamage;
            public int[] AllRolls;
            public int[] DodgeSuccessRolls;
            public int[] SurvivingRolls;
            public string DamageText;
            public string SafeDiceText;
        }

        /// <summary>
        /// 计算防御选择按钮的存活概率、预计受伤区间与不死骰点条件。
        /// 兼容确定防御值（<paramref name="defCardMin"/> == <paramref name="defCardMax"/>）、
        /// 未锁定防牌区间（<paramref name="defCardMin"/> &lt; <paramref name="defCardMax"/>）、
        /// 以及【多刺】/【迷幻海鲜汤】/摩西 PVP【破绽】/【安全气囊】/免疫/伤害上限等全部修正。
        /// </summary>
        public static DefendChoiceAnalysis EvaluateDefendChoice(
            int finalAttack, int defenderHp, int defCardMin, int defCardMax,
            int judgeFaces = DefaultJudgeDiceFaces, int minChip = 1, int damageAdjust = 0,
            bool immune = false, int maxDamage = 0, int[] defenseDieOutcomes = null,
            bool lethalShield = false)
        {
            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            if (defCardMax < defCardMin)
            {
                int t = defCardMin;
                defCardMin = defCardMax;
                defCardMax = t;
            }

            RangeWithOptionalCustomDie(defCardMin, defCardMax, out int flat, out int[] dice,
                judgeFaces, knownPoint: null, customDieOutcomes: defenseDieOutcomes);
            var def = Defend(finalAttack, defenderHp, flat, dice, minChip, damageAdjust,
                immune, maxDamage, defenseDieOutcomes, lethalShield);

            int[] uniqueRolls = BuildUniqueSortedRolls(judgeFaces, minPoint: 1, defenseDieOutcomes, clampToMinMax: false);
            var guaranteed = new List<int>(uniqueRolls.Length);
            var possible = new List<int>(uniqueRolls.Length);

            for (int i = 0; i < uniqueRolls.Length; i++)
            {
                int r = uniqueRolls[i];
                bool allSafe = true;
                bool anySafe = false;
                for (int c = defCardMin; c <= defCardMax; c++)
                {
                    int dmg = ComputeSingleDefendDamage(finalAttack, c + r, defenderHp,
                        minChip, damageAdjust, immune, maxDamage, lethalShield);
                    bool alive = defenderHp <= 0 || dmg < defenderHp;
                    if (alive) anySafe = true;
                    else allSafe = false;
                }
                if (allSafe) guaranteed.Add(r);
                else if (anySafe) possible.Add(r);
            }

            int[] guaranteedArr = guaranteed.ToArray();
            int[] possibleArr = possible.ToArray();
            double knock = ClampProb(def.KnockdownProb);
            double survive = ClampProb(1.0 - knock);

            return new DefendChoiceAnalysis
            {
                SurviveProb = survive,
                KnockdownProb = knock,
                ExpectedDamage = def.ExpectedDamage,
                TypicalDamage = def.TypicalDamage,
                MinDamage = def.MinDamage,
                MaxDamage = def.MaxDamage,
                AllRolls = uniqueRolls,
                GuaranteedSafeRolls = guaranteedArr,
                PossibleSafeRolls = possibleArr,
                DamageText = def.MinDamage == def.MaxDamage
                    ? ("伤 " + def.MinDamage)
                    : ("伤 " + def.MinDamage + "~" + def.MaxDamage),
                SafeDiceText = FormatDefendSafeRolls(uniqueRolls, guaranteedArr, possibleArr),
            };
        }

        /// <summary>
        /// 计算闪避选择按钮的闪避成功率、存活率、失败受伤与不死骰点条件。
        /// 兼容 <paramref name="available"/>=false（禁止闪避）、摩西【精密技巧】、
        /// 【闪避反击】+2 闪避点数、【迷幻海鲜汤】、【安全气囊】与基础防御保留配置。
        /// </summary>
        public static DodgeChoiceAnalysis EvaluateDodgeChoice(
            bool available, int finalAttack, int defenderHp, int attackerPoint,
            int judgeFaces = DefaultJudgeDiceFaces, int damageOnFail = -1, int damageAdjust = 0,
            bool immune = false, int maxDamage = 0, int minPoint = 0, int dodgeBonus = 0,
            int[] dodgeDieOutcomes = null, bool lethalShield = false)
        {
            if (!available)
            {
                return new DodgeChoiceAnalysis
                {
                    Available = false,
                    AllRolls = Array.Empty<int>(),
                    DodgeSuccessRolls = Array.Empty<int>(),
                    SurvivingRolls = Array.Empty<int>(),
                    DamageText = string.Empty,
                    SafeDiceText = "不可闪避",
                };
            }

            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            if (minPoint < 1) minPoint = 1;
            if (minPoint > judgeFaces) minPoint = judgeFaces;
            if (damageOnFail < 0) damageOnFail = Math.Max(1, finalAttack);

            var dodge = Dodge(finalAttack, defenderHp, attackerPoint, judgeFaces,
                damageOnFail, damageAdjust, immune, maxDamage, minPoint, dodgeBonus,
                dodgeDieOutcomes, lethalShield);

            int failDmg = ComputeDodgeFailDamage(damageOnFail, defenderHp, damageAdjust,
                immune, maxDamage, lethalShield);

            int[] uniqueRolls = BuildUniqueSortedRolls(judgeFaces, minPoint, dodgeDieOutcomes, clampToMinMax: true);
            int threshold = (attackerPoint >= judgeFaces ? judgeFaces - 1 : attackerPoint) - dodgeBonus;

            var dodgeSuccess = new List<int>(uniqueRolls.Length);
            var surviving = new List<int>(uniqueRolls.Length);
            for (int i = 0; i < uniqueRolls.Length; i++)
            {
                int r = uniqueRolls[i];
                bool dodged = r > threshold;
                if (dodged) dodgeSuccess.Add(r);
                if (dodged || defenderHp <= 0 || failDmg < defenderHp)
                    surviving.Add(r);
            }

            int[] dodgeArr = dodgeSuccess.ToArray();
            int[] surviveArr = surviving.ToArray();
            double successProb = ClampProb(dodge.SuccessProb);
            double knock = ClampProb(dodge.KnockdownProb);
            double survive = ClampProb(1.0 - knock);

            string damageText;
            if (successProb >= 1.0 - 1e-9 || failDmg == 0)
                damageText = "伤 0";
            else if (successProb <= 1e-9)
                damageText = "伤 " + failDmg;
            else
                damageText = "成0 / 败" + failDmg + "伤";

            return new DodgeChoiceAnalysis
            {
                Available = true,
                DodgeSuccessProb = successProb,
                SurviveProb = survive,
                KnockdownProb = knock,
                ExpectedDamage = dodge.ExpectedDamage,
                TypicalDamage = dodge.TypicalDamage,
                FailDamage = failDmg,
                AllRolls = uniqueRolls,
                DodgeSuccessRolls = dodgeArr,
                SurvivingRolls = surviveArr,
                DamageText = damageText,
                SafeDiceText = FormatSimpleSafeRolls(uniqueRolls, surviveArr),
            };
        }

        /// <summary>按防守双方存活概率比较推荐项（与左侧战斗面板保持同一 1e-4 容差）。</summary>
        public static void CompareDefenseChoices(
            in DefendChoiceAnalysis defend, in DodgeChoiceAnalysis dodge,
            out bool defendBetter, out bool dodgeBetter)
        {
            if (!dodge.Available)
            {
                defendBetter = false;
                dodgeBetter = false;
                return;
            }
            defendBetter = defend.KnockdownProb < dodge.KnockdownProb - 1e-4;
            dodgeBetter = defend.KnockdownProb > dodge.KnockdownProb + 1e-4;
        }

        private static int ComputeSingleDefendDamage(
            int finalAttack, int defTotal, int defenderHp,
            int minChip, int damageAdjust, bool immune, int maxDamage, bool lethalShield)
        {
            int dmg = finalAttack - defTotal;
            if (dmg < minChip) dmg = minChip;
            if (dmg < 0) dmg = 0;
            dmg += damageAdjust;
            if (dmg < 0) dmg = 0;
            if (maxDamage > 0 && dmg > maxDamage) dmg = maxDamage;
            if (immune) dmg = 0;
            if (lethalShield && defenderHp > 0 && dmg >= defenderHp) dmg = 0;
            return dmg;
        }

        private static int ComputeDodgeFailDamage(
            int damageOnFail, int defenderHp, int damageAdjust,
            bool immune, int maxDamage, bool lethalShield)
        {
            int dmg = Math.Max(1, damageOnFail);
            dmg += damageAdjust;
            if (dmg < 0) dmg = 0;
            if (maxDamage > 0 && dmg > maxDamage) dmg = maxDamage;
            if (immune) dmg = 0;
            if (lethalShield && defenderHp > 0 && dmg >= defenderHp) dmg = 0;
            return dmg;
        }

        private static int[] BuildUniqueSortedRolls(int judgeFaces, int minPoint, int[] customOutcomes, bool clampToMinMax)
        {
            if (customOutcomes != null && customOutcomes.Length > 0)
            {
                var list = new List<int>(customOutcomes.Length);
                for (int i = 0; i < customOutcomes.Length; i++)
                {
                    int v = customOutcomes[i];
                    if (clampToMinMax)
                    {
                        if (v < minPoint) v = minPoint;
                        if (v > judgeFaces) v = judgeFaces;
                    }
                    if (!list.Contains(v)) list.Add(v);
                }
                list.Sort();
                return list.ToArray();
            }

            if (minPoint < 1) minPoint = 1;
            if (minPoint > judgeFaces) minPoint = judgeFaces;
            int count = judgeFaces - minPoint + 1;
            var rolls = new int[count];
            for (int i = 0; i < count; i++) rolls[i] = minPoint + i;
            return rolls;
        }

        internal static string FormatDefendSafeRolls(int[] allRolls, int[] guaranteedSafe, int[] possibleSafe)
        {
            if (allRolls == null || allRolls.Length == 0) return "任意点必死";
            int gLen = guaranteedSafe != null ? guaranteedSafe.Length : 0;
            int pLen = possibleSafe != null ? possibleSafe.Length : 0;

            if (gLen >= allRolls.Length) return "任意点必活";
            if (gLen == 0 && pLen == 0) return "任意点必死";
            if (pLen == 0) return "骰点 " + FormatRollSubset(allRolls, guaranteedSafe) + "活";

            var anyList = new List<int>(gLen + pLen);
            for (int i = 0; i < gLen; i++) anyList.Add(guaranteedSafe[i]);
            for (int i = 0; i < pLen; i++)
                if (!anyList.Contains(possibleSafe[i])) anyList.Add(possibleSafe[i]);
            anyList.Sort();
            int[] anyArr = anyList.ToArray();

            if (gLen > 0)
            {
                string sure = FormatRollSubset(allRolls, guaranteedSafe);
                if (anyArr.Length >= allRolls.Length)
                    return sure + "必活(其余看牌)";
                return sure + "必活 / " + FormatRollSubset(allRolls, anyArr) + "有望";
            }

            if (anyArr.Length >= allRolls.Length)
                return "看防牌点数";
            return "骰点 " + FormatRollSubset(allRolls, anyArr) + "有望活";
        }

        internal static string FormatSimpleSafeRolls(int[] allRolls, int[] survivingRolls)
        {
            if (allRolls == null || allRolls.Length == 0) return "任意点必死";
            int sLen = survivingRolls != null ? survivingRolls.Length : 0;
            if (sLen >= allRolls.Length) return "任意点必活";
            if (sLen == 0) return "任意点必死";
            return "骰点 " + FormatRollSubset(allRolls, survivingRolls) + "活";
        }

        /// <summary>
        /// 把非空真子集骰点格式化为紧凑区间表达式：
        /// 单点 → "出6"；连续上界后缀(≥2点且点数连续) → "≥4"；其余 → "出2/6"。
        /// </summary>
        internal static string FormatRollSubset(int[] allRolls, int[] subset)
        {
            if (subset == null || subset.Length == 0) return string.Empty;
            if (subset.Length == 1) return "出" + subset[0];

            // 仅当 subset 恰好等于 allRolls 的末尾后缀、且该后缀本身在整数上连续递增时才写 "≥N"，
            // 避免把离散骰面（如海鲜汤 {1,6} 或跳跃集合）误写成连续区间。
            if (allRolls != null && subset.Length <= allRolls.Length)
            {
                int offset = allRolls.Length - subset.Length;
                bool isSuffix = true;
                bool isContiguous = true;
                for (int i = 0; i < subset.Length; i++)
                {
                    if (allRolls[offset + i] != subset[i]) { isSuffix = false; break; }
                    if (i > 0 && subset[i] != subset[i - 1] + 1) isContiguous = false;
                }
                if (isSuffix && isContiguous)
                    return "≥" + subset[0];
            }

            var parts = new string[subset.Length];
            for (int i = 0; i < subset.Length; i++) parts[i] = subset[i].ToString();
            return "出" + string.Join("/", parts);
        }

        private static double ClampProb(double p)
        {
            if (p < 0.0) return 0.0;
            if (p > 1.0) return 1.0;
            return p;
        }
    }
}
