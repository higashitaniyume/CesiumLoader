using System;
using System.Collections.Generic;

namespace CombatOddsMod
{
    /// <summary>
    /// 战斗概率计算核心 —— <b>纯逻辑, 零游戏/SDK 依赖, 可完全离线单测</b>。
    ///
    /// 机制来源(反编译 party.model.BattleRole / UI.FightWindow / Global.bin 验证):
    ///  - 攻/防最终值 = Min..Max 范围内的随机整数 + 一颗判定骰；范围随机项暂按等概率建模。
    ///  - 防御方在攻方投骰后做"防御 / 闪避"二选一(FightLogic.ReadyFightChoice)。
    ///  - 防御: 受伤 = max(1, 最终攻击 − 防御总值); 防御总值 = 防御范围随机值 + 单颗判定骰。
    ///  - 闪避: 掷一颗判定骰(GAME_JUDGE_DICE_LIMIT=6, 即 d6), 点数 > 攻方骰点则闪避成功、不受伤;
    ///          攻方骰点 == 骰上限(6) 时需掷出 = 6 才成功(UI.FightWindow.RefreshDodgeInfo 的 ">"/"=" 语义)。
    ///          闪避失败则承受未防御的攻击。
    ///  - 击倒判定: 受伤 >= 当前血量 → 被击倒(血量归零)。
    ///
    /// 关于骰子分布(重要): 多颗骰子之和 <b>不是</b>均匀分布, 必须做卷积。
    /// 若只知道 Min/Max 而不知每颗骰子面数, 会退化成"均匀近似"(EstimateFromRange), 精度较低,
    /// 调用方应尽量提供每颗骰子的面数 (Dice[])。
    /// </summary>
    public static partial class CombatMath
    {
        /// <summary>游戏判定骰面数(Global.GAME_JUDGE_DICE_LIMIT), 闪避判定用。</summary>
        public const int DefaultJudgeDiceFaces = 6;

        /// <summary>摩西(枪匠)的角色 id。</summary>
        public const int MosesHeroId = 125;

        /// <summary>摩西 PVP【破绽】的 buff id（下次交战攻防骰点最大为 3）。</summary>
        public const int MosesPvpFlawBuffId = 1250101;

        /// <summary>摩西 PVE【破绽】的 buff id（与摩西交战时攻防骰点变为 0；带此印记的怪物挑战摩西时摩西反击）。</summary>
        public const int MosesPveFlawBuffId = 1250201;

        /// <summary>摩西 PVP【精密攻击】的 buff id（下次交战时攻击力 +4）。</summary>
        public const int MosesPrecisionAtkBuffId = 1251102;

        /// <summary>摩西 PVE 被动【精密技巧】的 buff id。</summary>
        public const int PrecisionBuffId = 1251201;

        /// <summary>【精密技巧】最高层数。</summary>
        public const int MaxPrecisionStacks = 3;

        /// <summary>赛克斯(魔渊幼体)的角色 id，【渊蚀印记】的伤害来源之一。</summary>
        public const int SeaxHeroId = 129;

        /// <summary>【渊蚀印记】的 buff id。</summary>
        public const int AbyssMarkBuffId = 1291202;

        /// <summary>照(三神御主)的角色 id。</summary>
        public const int ZhaoHeroId = 124;

        /// <summary>照释放 PVE【降神】后挂在自身的回合 buff id。</summary>
        public const int ZhaoCasterBuffId = 1240201;

        /// <summary>队友身上的 PVE【降神】buff id（触发狐光叠层与追击）。</summary>
        public const int DivineDescentBuffId = 1240202;

        /// <summary>照 PVE 被动【狐火】叠在照身上的【狐光】buff id。</summary>
        public const int FoxLightBuffId = 1241201;

        /// <summary>森秋幻境建筑/卡牌【开花仙人球】赋予攻方的【多刺】buff id（下次攻击无视防御方防御力，防御骰仍生效）。</summary>
        public const int ThornyBuffId = 8000501;

        /// <summary>樱羽艾玛(308) PVE 主动技能【可能性】选到战斗牌时赋予目标的【拿出勇气】buff id（攻+2已并入面板，造成伤害+1）。</summary>
        public const int EmmaCourageBuffId = 3080101;

        /// <summary>筹码【仪礼剑】(50100) 的 buff id（累计增加造成伤害；获得时进度即 1，每次被击倒进度 +1）。</summary>
        public const int CeremonialSwordBuffId = 5010001;

        /// <summary>筹码【甜点旗帜】(50102) 的 buff id（使用巧克力蛋糕后每层使自身造成伤害 +1）。</summary>
        public const int DessertFlagBuffId = 5010201;

        /// <summary>潘大猛(110) PVP 被动【有好有坏】的 buff id（受到伤害 +1，STRBuff 描述为空）。</summary>
        public const int PandaVulnerableBuffId = 1101101;

        /// <summary>邦妮(127)专属事件【隐匿调查】(Event#12705)赋予的【隐匿】buff id（主动挑战怪物时，增加目标标记层数的攻击力，全队均可获得）。</summary>
        public const int BonnieStealthBuffId = 1270202;

        /// <summary>果冻大法师(1078) 被动【法术反制】的 buff id（战斗外受到伤害 -3）。</summary>
        public const int SpellCounterBuffId = 10781201;

        /// <summary>筹码【迷幻海鲜汤】的筹码与 buff id（战斗骰点只会是 1 或 6）。</summary>
        public const int PsychedelicSoupRelicId = 50057;
        public const int PsychedelicSoupBuffId = 5005701;

        /// <summary>筹码【交错双鲤】的筹码与 buff id（攻击骰点只会是 6，且无法被反击）。</summary>
        public const int TwinKoiRelicId = 50059;
        public const int TwinKoiBuffId = 5005901;

        /// <summary>筹码【安全气囊】的筹码、buff id 与触发充能消耗（受到 ≥ 当前生命值伤害时消耗 6 充能归零）。</summary>
        public const int AirbagRelicId = 50086;
        public const int AirbagBuffId = 5008601;
        public const int AirbagEnergyCost = 6;

        /// <summary>筹码【电磁炮】的筹码、buff id 与触发充能消耗（挑战怪物后消耗 4 充能造成 ceil(面板攻击/2) 伤害）。</summary>
        public const int RailgunRelicId = 50091;
        public const int RailgunBuffId = 5009101;
        public const int RailgunEnergyCost = 4;

        /// <summary>【金鳞】buff id（毒牙 10011 移除最多 2 层，每层提供 1 点防）。</summary>
        public const int GoldenScaleBuffId = 10271101;

        /// <summary>【觉醒】buff id（撕咬 10012 获得 1 层后，按觉醒层数最多 +4 攻）。</summary>
        public const int AwakeningBuffId = 1261201;

        /// <summary>战斗牌【龙之咆哮】施加给防守方的 -3 防御 debuff id。</summary>
        public const int DragonRoarDebuffId = 1261203;

        /// <summary>战斗牌【闪避反击】的卡 id（闪避骰点+2，闪避成功后获得1层反击）。</summary>
        internal const int EvadeCounterCardId = 10014;

        /// <summary>【闪避反击】提供的闪避骰点加成。</summary>
        internal const int EvadeCounterDodgeBonus = 2;

        // =====================================================================
        // 骰池分布
        // =====================================================================

        /// <summary>
        /// 计算骰池 (flat + 每颗骰子 1..faces) 的总和概率分布。
        /// 返回数组 dist, 其中 dist[i] 是总和为 (min + i) 的概率; min 通过 out 返回。
        /// dice 为空时返回确定值 flat。
        /// </summary>
        public static double[] Distribution(int flat, IReadOnlyList<int> diceFaces, out int min)
        {
            // 起点: 总和 = flat, 概率 1。
            var dist = new double[1] { 1.0 };
            int lo = flat;

            if (diceFaces != null)
            {
                foreach (int faces in diceFaces)
                {
                    if (faces <= 0) continue; // 忽略非法骰子(0 面/负面)
                    // 与 1..faces 的均匀分布卷积。
                    var next = new double[dist.Length + (faces - 1)];
                    double per = 1.0 / faces;
                    for (int i = 0; i < dist.Length; i++)
                    {
                        double p = dist[i];
                        if (p == 0.0) continue;
                        for (int f = 0; f < faces; f++)
                            next[i + f] += p * per;
                    }
                    dist = next;
                    lo += 1; // 每颗骰子最小加 1
                }
            }

            min = lo;
            return dist;
        }

        /// <summary>
        /// 解析单颗判定骰的离散等概率可能点数；返回 null 表示沿用标准连续 1..cap 分布。
        /// 优先级：摩西 PVE 破绽固定点数 → 摩西 PVP 破绽上限截断 → 交错双鲤(攻击必出上限) → 迷幻海鲜汤(仅 1 或上限)。
        /// </summary>
        public static int[] ResolveJudgeDieOutcomes(int judgeFaces, bool hasTwinKoi, bool isAttacking,
            bool hasPsychedelicSoup, int? fixedPoint = null, int maxCap = 0)
        {
            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            if (fixedPoint.HasValue)
                return new[] { Math.Max(0, fixedPoint.Value) };
            int cap = maxCap > 0 ? Math.Min(judgeFaces, maxCap) : judgeFaces;
            if (isAttacking && hasTwinKoi)
                return new[] { Math.Min(judgeFaces, cap) };
            if (hasPsychedelicSoup)
                return new[] { Math.Min(1, cap), Math.Min(judgeFaces, cap) };
            return null;
        }

        /// <summary>
        /// 在标准骰池基础上再卷积一颗自定义离散等概率骰子（如迷幻海鲜汤 {1, 6} 或交错双鲤 {6}）。
        /// customDieOutcomes 为 null/空时直接复用 <see cref="Distribution"/>，零额外开销。
        /// </summary>
        public static double[] DistributionWithCustomDie(int flat, IReadOnlyList<int> diceFaces,
            int[] customDieOutcomes, out int min)
        {
            if (customDieOutcomes == null || customDieOutcomes.Length == 0)
                return Distribution(flat, diceFaces, out min);
            if (customDieOutcomes.Length == 1)
                return Distribution(flat + customDieOutcomes[0], diceFaces, out min);

            int baseMin;
            var baseDist = Distribution(flat, diceFaces, out baseMin);
            int dieMin = customDieOutcomes[0];
            int dieMax = customDieOutcomes[0];
            for (int k = 1; k < customDieOutcomes.Length; k++)
            {
                if (customDieOutcomes[k] < dieMin) dieMin = customDieOutcomes[k];
                if (customDieOutcomes[k] > dieMax) dieMax = customDieOutcomes[k];
            }

            var next = new double[baseDist.Length + (dieMax - dieMin)];
            double per = 1.0 / customDieOutcomes.Length;
            for (int i = 0; i < baseDist.Length; i++)
            {
                double p = baseDist[i];
                if (p == 0.0) continue;
                for (int k = 0; k < customDieOutcomes.Length; k++)
                    next[i + (customDieOutcomes[k] - dieMin)] += p * per;
            }
            min = baseMin + dieMin;
            return next;
        }

        /// <summary>取出离散骰面的最大值；为 null/空时返回默认上限。</summary>
        public static int MaxOutcome(int[] outcomes, int fallbackMax)
        {
            if (outcomes == null || outcomes.Length == 0) return fallbackMax;
            int best = outcomes[0];
            for (int i = 1; i < outcomes.Length; i++)
                if (outcomes[i] > best) best = outcomes[i];
            return best;
        }

        // =====================================================================
        // 代表值(界面显示口径)
        // =====================================================================

        /// <summary>
        /// 从"伤害值 → 概率"分布里取一个最贴近实际的整数伤害, 供界面显示:
        /// 有唯一众数时取众数; 并列众数或无众数(各值等概率)时取中位数,
        /// 中位数落在两个整数之间时四舍五入。这样不会显示平均值的小数。
        /// </summary>
        public static int TypicalDamageOf(IReadOnlyDictionary<int, double> distribution)
        {
            if (distribution == null || distribution.Count == 0) return 0;

            // Find the mode before allocating a median work buffer. The normal
            // callers use Dictionary, whose concrete enumerator does not box.
            int count = 0;
            double best = -1.0;
            int bestValue = 0;
            bool hasBest = false;
            bool tied = false;
            var concrete = distribution as Dictionary<int, double>;
            if (concrete != null)
            {
                foreach (var pair in concrete)
                    ObserveDamageMode(pair, ref count, ref best, ref bestValue, ref hasBest, ref tied);
            }
            else
            {
                foreach (var pair in distribution)
                    ObserveDamageMode(pair, ref count, ref best, ref bestValue, ref hasBest, ref tied);
            }
            if (count == 0) return 0;
            if (!tied && hasBest) return bestValue;

            // Only the median needs sorted keys. The input is read-only during
            // this synchronous calculation; retain all original epsilon rules.
            var values = new int[count];
            int index = 0;
            if (concrete != null)
            {
                foreach (var pair in concrete)
                    if (!(pair.Value <= 0.0)) values[index++] = pair.Key;
            }
            else
            {
                foreach (var pair in distribution)
                    if (!(pair.Value <= 0.0)) values[index++] = pair.Key;
            }
            Array.Sort(values);

            double cumulative = 0.0;
            for (int k = 0; k < values.Length; k++)
            {
                cumulative += distribution[values[k]];
                if (cumulative > 0.5 + 1e-9) return values[k];
                if (Math.Abs(cumulative - 0.5) <= 1e-9)
                {
                    if (k + 1 < values.Length)
                        return (int)Math.Round((values[k] + values[k + 1]) / 2.0, MidpointRounding.AwayFromZero);
                    return values[k];
                }
            }
            return values[values.Length - 1];
        }

        private static void ObserveDamageMode(KeyValuePair<int, double> pair, ref int count,
            ref double best, ref int bestValue, ref bool hasBest, ref bool tied)
        {
            double p = pair.Value;
            if (p <= 0.0) return;
            count++;
            if (p > best + 1e-12)
            {
                best = p;
                bestValue = pair.Key;
                hasBest = true;
                tied = false;
            }
            else if (Math.Abs(p - best) <= 1e-12)
            {
                tied = true;
            }
        }

        // =====================================================================
        // 防御
        // =====================================================================

        public struct DefendResult
        {
            /// <summary>期望受到的伤害(概率加权平均, 内部参考值)。</summary>
            public double ExpectedDamage;
            /// <summary>界面上代表"这一下大概掉多少血"的整数伤害(众数/中位数)。</summary>
            public int TypicalDamage;
            /// <summary>被击倒(受伤 >= 血量)的概率, 0..1。</summary>
            public double KnockdownProb;
            /// <summary>最小可能受伤。</summary>
            public int MinDamage;
            /// <summary>最大可能受伤。</summary>
            public int MaxDamage;
            /// <summary>是否为区间均匀近似(缺少每颗骰子面数时为 true, 精度较低)。</summary>
            public bool Approx;
        }

        /// <summary>
        /// 防御结算。finalAttack = 攻方已锁定的最终攻击值(攻方先投骰, 此刻已知)。
        /// defenseFlat = 防御基础(InitDef + 已确定加成), defenseDice = 防御骰面数列表(每颗 1..faces)。
        /// defenderHp = 当前血量。
        /// minChip 为命中保底伤害，普通战斗默认 1；特殊效果在此后修正伤害。
        ///   默认基线 max(1,Atk-Def)；无特殊效果时，1 血目标选择防御必被击倒。
        /// maxDamage 为单次受伤上限(0 = 无上限)，例如宝藏桶"每次最多受到1点伤害"。
        /// </summary>
        public static DefendResult Defend(int finalAttack, int defenderHp, int defenseFlat, IReadOnlyList<int> defenseDice, int minChip = 1, int damageAdjust = 0, bool immune = false, int maxDamage = 0, int[] defenseDieOutcomes = null, bool lethalShield = false)
        {
            int min;
            var dist = DistributionWithCustomDie(defenseFlat, defenseDice, defenseDieOutcomes, out min);

            double expDmg = 0.0, knock = 0.0;
            int minDmg = int.MaxValue, maxDmg = int.MinValue;
            var damageDist = new Dictionary<int, double>();
            for (int i = 0; i < dist.Length; i++)
            {
                double p = dist[i];
                if (p == 0.0) continue;
                int def = min + i;
                int dmg = finalAttack - def;
                if (dmg < minChip) dmg = minChip; // 普通战斗命中保底
                if (dmg < 0) dmg = 0;
                dmg += damageAdjust;                 // buff 易伤/减伤修正
                if (dmg < 0) dmg = 0;
                if (maxDamage > 0 && dmg > maxDamage) dmg = maxDamage; // 单次受伤上限
                if (immune) dmg = 0;                 // 护盾/免疫: 这一击归零
                if (lethalShield && defenderHp > 0 && dmg >= defenderHp) dmg = 0; // 安全气囊: 致死伤害归零
                expDmg += p * dmg;
                damageDist[dmg] = (damageDist.TryGetValue(dmg, out double acc) ? acc : 0.0) + p;
                if (dmg < minDmg) minDmg = dmg;
                if (dmg > maxDmg) maxDmg = dmg;
                if (defenderHp > 0 && dmg >= defenderHp) knock += p;
            }
            if (minDmg == int.MaxValue) { minDmg = 0; maxDmg = 0; }

            return new DefendResult
            {
                ExpectedDamage = expDmg,
                TypicalDamage = TypicalDamageOf(damageDist),
                KnockdownProb = knock,
                MinDamage = minDmg,
                MaxDamage = maxDmg,
                Approx = false
            };
        }

        // =====================================================================
        // 闪避
        // =====================================================================

        public struct DodgeResult
        {
            /// <summary>闪避成功(不受伤)的概率, 0..1。</summary>
            public double SuccessProb;
            /// <summary>被击倒的概率, 0..1。</summary>
            public double KnockdownProb;
            /// <summary>期望受到的伤害(概率加权平均, 内部参考值)。</summary>
            public double ExpectedDamage;
            /// <summary>界面上代表"这一下大概掉多少血"的整数伤害(众数/中位数)。</summary>
            public int TypicalDamage;
        }

        /// <summary>
        /// 闪避结算。attackerPoint = 攻方投出的骰点(闪避阈值)。judgeFaces = 判定骰面数(默认 6)。
        /// finalAttack = 攻方最终攻击; damageOnFail = 闪避失败时承受的伤害
        /// (通常为全额攻击，保底 1；由调用方按是否保留基础防御决定，特殊 buff 随后修正)。
        /// maxDamage 为单次受伤上限(0 = 无上限)。
        /// minPoint 为闪避骰的最小点数(默认 1)。摩西【精密技巧】把下限抬到 层数+1 时，
        /// 骰面变为 [minPoint, judgeFaces]；minPoint=1 与旧版完全一致。
        /// dodgeBonus 为闪避点数加成(如【闪避反击】+2)，判定按 min(judgeFaces, 骰点 + dodgeBonus) 比较。
        /// </summary>
        public static DodgeResult Dodge(int finalAttack, int defenderHp, int attackerPoint,
            int judgeFaces = DefaultJudgeDiceFaces, int damageOnFail = -1, int damageAdjust = 0, bool immune = false, int maxDamage = 0,
            int minPoint = 0, int dodgeBonus = 0, int[] dodgeDieOutcomes = null, bool lethalShield = false)
        {
            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            if (minPoint < 1) minPoint = 1;
            if (minPoint > judgeFaces) minPoint = judgeFaces;
            if (damageOnFail < 0) damageOnFail = Math.Max(1, finalAttack); // 默认: 失败承受全额攻击(未防御)

            // 闪避点数 = min(judgeFaces, rawRoll + dodgeBonus)。
            // 一般需 > attackerPoint；攻方骰点达到上限时需 = 上限(即 rawRoll + dodgeBonus >= judgeFaces)。
            int threshold = (attackerPoint >= judgeFaces ? judgeFaces - 1 : attackerPoint) - dodgeBonus;
            double success;
            if (dodgeDieOutcomes != null && dodgeDieOutcomes.Length > 0)
            {
                int wins = 0;
                for (int i = 0; i < dodgeDieOutcomes.Length; i++)
                {
                    int roll = dodgeDieOutcomes[i];
                    if (roll < minPoint) roll = minPoint;
                    if (roll > judgeFaces) roll = judgeFaces;
                    if (roll > threshold) wins++;
                }
                success = (double)wins / dodgeDieOutcomes.Length;
            }
            else
            {
                int diceSpan = judgeFaces - minPoint + 1;
                int successFaces = judgeFaces - Math.Max(threshold, minPoint - 1);
                if (successFaces < 0) successFaces = 0;
                if (successFaces > diceSpan) successFaces = diceSpan;
                success = (double)successFaces / diceSpan;
            }
            double fail = 1.0 - success;

            int dmgFail = Math.Max(1, damageOnFail);
            dmgFail += damageAdjust;                    // buff 易伤/减伤修正(闪避失败时才承受)
            if (dmgFail < 0) dmgFail = 0;
            if (maxDamage > 0 && dmgFail > maxDamage) dmgFail = maxDamage; // 单次受伤上限
            if (immune) dmgFail = 0;                     // 护盾/免疫
            if (lethalShield && defenderHp > 0 && dmgFail >= defenderHp) dmgFail = 0; // 安全气囊: 致死伤害归零
            bool knockOnFail = defenderHp > 0 && dmgFail >= defenderHp;

            // This distribution has only zero and dmgFail. Preserve the
            // generic mode/median result without constructing a histogram.
            int typical;
            if (dmgFail == 0 || fail <= 0.0) typical = 0;
            else if (success <= 0.0) typical = dmgFail;
            else if (fail > success + 1e-12) typical = dmgFail;
            else if (Math.Abs(fail - success) <= 1e-12)
                typical = (int)Math.Round(dmgFail / 2.0, MidpointRounding.AwayFromZero);
            else typical = 0;

            return new DodgeResult
            {
                SuccessProb = success,
                KnockdownProb = knockOnFail ? fail : 0.0,
                ExpectedDamage = fail * dmgFail,
                TypicalDamage = typical
            };
        }

        // =====================================================================
        // 攻击(我方攻击目标: 预计伤害 + 击杀率)
        // =====================================================================

        public struct AttackResult
        {
            /// <summary>期望造成的伤害(概率加权平均, 内部参考值)。</summary>
            public double ExpectedDamage;
            /// <summary>界面上代表"这一下大概打多少"的整数伤害(众数/中位数)。</summary>
            public int TypicalDamage;
            /// <summary>击杀(伤害 >= 目标血量)的概率, 0..1。</summary>
            public double KillProb;
            public int MinDamage;
            public int MaxDamage;
            /// <summary>附加的追击伤害（如照【降神】追击，0 表示无追击）。</summary>
            public int PursuitDamage;
        }

        /// <summary>
        /// 我方攻击结算。攻方骰未定时给出 attackDice; 已锁定时用 attackFlat 且 attackDice 传 null。
        /// 目标防御同理(defenseFlat + defenseDice)。targetHp = 目标当前血量。
        /// 对攻/防两侧骰池做联合卷积求 max(1, atk − def) 的分布。
        /// maxDamage 为单次受伤上限(0 = 无上限)。
        /// pursuitDamage 为主攻未击杀目标时追加的追击伤害(0 = 无追击)。
        /// </summary>
        public static AttackResult Attack(int attackFlat, IReadOnlyList<int> attackDice,
            int defenseFlat, IReadOnlyList<int> defenseDice, int targetHp, int minChip = 1, int damageAdjust = 0,
            bool immune = false, int maxDamage = 0, int finalAttackBonusPercent = 0, int pursuitDamage = 0,
            int[] attackDieOutcomes = null, int[] defenseDieOutcomes = null, bool targetLethalShield = false)
        {
            int atkMin;
            var atk = DistributionWithCustomDie(attackFlat, attackDice, attackDieOutcomes, out atkMin);
            int defMin;
            var def = DistributionWithCustomDie(defenseFlat, defenseDice, defenseDieOutcomes, out defMin);

            double expDmg = 0.0, kill = 0.0;
            int minDmg = int.MaxValue, maxDmg = int.MinValue;
            var damageDist = new Dictionary<int, double>();
            for (int a = 0; a < atk.Length; a++)
            {
                double pa = atk[a];
                if (pa == 0.0) continue;
                int atkVal = atkMin + a;
                if (finalAttackBonusPercent != 0)
                    atkVal += (int)Math.Ceiling(atkVal * (finalAttackBonusPercent / 100.0));
                for (int d = 0; d < def.Length; d++)
                {
                    double pd = def[d];
                    if (pd == 0.0) continue;
                    int defVal = defMin + d;
                    int dmg = atkVal - defVal;
                    if (dmg < minChip) dmg = minChip; // 普通战斗命中保底
                    if (dmg < 0) dmg = 0;
                    dmg += damageAdjust;                 // buff 易伤/减伤修正(目标身上)
                    if (dmg < 0) dmg = 0;
                    if (maxDamage > 0 && dmg > maxDamage) dmg = maxDamage; // 单次受伤上限
                    if (immune) dmg = 0;                 // 目标护盾/免疫
                    if (targetLethalShield && targetHp > 0 && dmg >= targetHp) dmg = 0; // 安全气囊: 致死伤害归零
                    int totalDmg = dmg;
                    if (pursuitDamage > 0 && (targetHp <= 0 || dmg < targetHp))
                        totalDmg += pursuitDamage;
                    double p = pa * pd;
                    expDmg += p * totalDmg;
                    damageDist[totalDmg] = (damageDist.TryGetValue(totalDmg, out double acc) ? acc : 0.0) + p;
                    if (totalDmg < minDmg) minDmg = totalDmg;
                    if (totalDmg > maxDmg) maxDmg = totalDmg;
                    if (targetHp > 0 && totalDmg >= targetHp) kill += p;
                }
            }
            if (minDmg == int.MaxValue) { minDmg = 0; maxDmg = 0; }

            return new AttackResult
            {
                ExpectedDamage = expDmg,
                TypicalDamage = TypicalDamageOf(damageDist),
                KillProb = kill,
                MinDamage = minDmg,
                MaxDamage = maxDmg,
                PursuitDamage = pursuitDamage > 0 ? pursuitDamage : 0
            };
        }

        internal const int PowerfulAttackCardId = 10010;
        internal const int FangCardId = 10011;
        internal const int BiteCardId = 10012;
        internal const int DragonRoarCardId = 10013;

        internal static double PreviewCardOdds(bool attacking, int minBonus, int maxBonus,
            int attackFlat, IReadOnlyList<int> attackDice, int defenseFlat, IReadOnlyList<int> defenseDice,
            int targetHp, int damageAdjust = 0, bool immune = false, int maxDamage = 0,
            int cardId = 0, int baseDefense = 0, bool powerfulAttackActive = false,
            bool hasZhaoPursuit = false, int zhaoPanelAtk = 0, int foxLightLayers = 0, int cardCost = 0,
            int targetPanelDef = 0, int pursuitDamageAdjust = 0, bool pursuitImmune = false, int pursuitMaxDamage = 0,
            int[] attackDieOutcomes = null, int[] defenseDieOutcomes = null, bool targetLethalShield = false,
            int targetGoldenScaleLayers = 0, int attackerAwakeningLayers = 0)
        {
            var dice = attacking ? attackDice : defenseDice;
            int flatBonus = minBonus;
            if (maxBonus > minBonus)
            {
                // A shifted die models the card's independent uniform bonus.
                int count = dice?.Count ?? 0;
                var withCard = new int[count + 1];
                for (int i = 0; i < count; i++) withCard[i] = dice[i];
                withCard[count] = maxBonus - minBonus + 1;
                dice = withCard;
                flatBonus--;
            }

            // The multiplier applies to the rolled attack total and does not stack.
            int attackBonusPercent = powerfulAttackActive || (attacking && cardId == PowerfulAttackCardId) ? 50 : 0;
            int removedGoldenScales = 0;
            if (attacking && cardId == DragonRoarCardId)
                defenseFlat -= Math.Min(3, Math.Max(0, baseDefense));
            else if (attacking && cardId == FangCardId)
            {
                removedGoldenScales = Math.Min(2, Math.Max(0, targetGoldenScaleLayers));
                defenseFlat -= Math.Min(removedGoldenScales, Math.Max(0, baseDefense));
            }
            else if (attacking && cardId == BiteCardId)
                flatBonus += Math.Min(4, Math.Max(0, attackerAwakeningLayers) + 1);

            int pursuitDmg = 0;
            if (attacking && hasZhaoPursuit)
            {
                int effFox = foxLightLayers + (cardCost >= 2 ? 1 : 0);
                int pDef = Math.Max(0, targetPanelDef);
                if (cardId == DragonRoarCardId)
                    pDef -= Math.Min(3, pDef);
                else if (removedGoldenScales > 0)
                    pDef -= Math.Min(removedGoldenScales, pDef);
                pursuitDmg = ZhaoPursuitDamage(zhaoPanelAtk, effFox, pDef, pursuitDamageAdjust, pursuitImmune, pursuitMaxDamage);
            }

            var result = attacking
                ? Attack(attackFlat + flatBonus, dice, defenseFlat, defenseDice, targetHp, 1, damageAdjust, immune, maxDamage, attackBonusPercent, pursuitDmg, attackDieOutcomes, defenseDieOutcomes, targetLethalShield)
                : Attack(attackFlat, attackDice, defenseFlat + flatBonus, dice, targetHp, 1, damageAdjust, immune, maxDamage, attackBonusPercent, 0, attackDieOutcomes, defenseDieOutcomes, targetLethalShield);
            double probability = attacking ? result.KillProb : 1 - result.KillProb;
            return Math.Max(0, Math.Min(1, probability));
        }

        /// <summary>
        /// 预览打出加闪避点数手牌（如【闪避反击】）后，选择闪避时的存活概率。
        /// 攻方未投骰时对攻方范围随机项与攻方判定骰联合求平均；已投骰时按锁定值直接结算。
        /// </summary>
        internal static double PreviewDodgeCardOdds(int cardDodgeBonus, int existingDodgeBonus,
            int minAtkRange, int maxAtkRange, int targetHp,
            int judgeFaces = DefaultJudgeDiceFaces, int dodgeFailBaseDefense = 0,
            int damageAdjust = 0, bool immune = false, int maxDamage = 0,
            int dodgeMinPoint = 0, bool powerfulAttackActive = false,
            bool attackerRolled = false, int rolledAttackerPoint = 0, int rolledFinalAttack = 0,
            int attackerJudgeFaces = 0, int[] attackerDieOutcomes = null, int[] defenderDieOutcomes = null,
            bool lethalShield = false)
        {
            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            int atkFaces = attackerJudgeFaces > 0 ? Math.Min(judgeFaces, attackerJudgeFaces) : judgeFaces;
            int totalDodgeBonus = existingDodgeBonus + cardDodgeBonus;
            if (attackerRolled)
            {
                int failDmg = Math.Max(1, rolledFinalAttack - dodgeFailBaseDefense);
                var rolled = Dodge(rolledFinalAttack, targetHp, rolledAttackerPoint, judgeFaces,
                    failDmg, damageAdjust, immune, maxDamage, dodgeMinPoint, totalDodgeBonus, defenderDieOutcomes, lethalShield);
                return Math.Max(0, Math.Min(1, 1.0 - rolled.KnockdownProb));
            }

            if (maxAtkRange < minAtkRange) { int t = minAtkRange; minAtkRange = maxAtkRange; maxAtkRange = t; }
            int rangeWidth = maxAtkRange - minAtkRange + 1;
            bool customAtk = attackerDieOutcomes != null && attackerDieOutcomes.Length > 0;
            int atkCount = customAtk ? attackerDieOutcomes.Length : atkFaces;
            double pOutcome = 1.0 / (atkCount * (double)rangeWidth);
            double survive = 0.0;

            for (int idx = 0; idx < atkCount; idx++)
            {
                int a = customAtk ? attackerDieOutcomes[idx] : (idx + 1);
                double dodgeProb = Dodge(1, targetHp, a, judgeFaces, 1, 0, false, 0, dodgeMinPoint, totalDodgeBonus, defenderDieOutcomes).SuccessProb;
                for (int r = minAtkRange; r <= maxAtkRange; r++)
                {
                    int atkTotal = r + a;
                    if (powerfulAttackActive)
                        atkTotal += (int)Math.Ceiling(atkTotal * (50 / 100.0));
                    int failDmg = Math.Max(1, atkTotal - dodgeFailBaseDefense);
                    failDmg += damageAdjust;
                    if (failDmg < 0) failDmg = 0;
                    if (maxDamage > 0 && failDmg > maxDamage) failDmg = maxDamage;
                    if (immune || (lethalShield && targetHp > 0 && failDmg >= targetHp)) failDmg = 0;
                    bool survivesOnFail = targetHp <= 0 || failDmg < targetHp;
                    survive += pOutcome * (survivesOnFail ? 1.0 : dodgeProb);
                }
            }
            return Math.Max(0, Math.Min(1, survive));
        }

        // =====================================================================
        // 骰池反推(仅有 Min/Max 时的近似 —— 精度低, 尽量避免)
        // =====================================================================

        /// <summary>
        /// 当只知道总值区间 [min,max] 而不知每颗骰子面数时, 用"单颗等效骰"做均匀近似:
        /// flat=min-1?  这里返回一颗 (max-min+1) 面骰 + flat=min-1 的等效, 使总和落在 [min,max] 且均匀。
        /// 明确标注为近似, 期望伤害会偏离真实(真实是钟形分布)。
        /// </summary>
        public static void EstimateFromRange(int min, int max, out int flat, out int[] dice)
        {
            if (max < min) { int t = min; min = max; max = t; }
            int span = max - min + 1;
            if (span <= 1) { flat = min; dice = new int[0]; return; }
            flat = min - 1;
            dice = new int[] { span };
        }

        /// <summary>
        /// 范围随机整数 + 一颗判定骰。范围内整数暂按等概率；两项独立。
        /// randomTerms 是卷积输入，范围项只是数学上的等效均匀项，不是玩家额外投出的骰子。
        /// knownPoint 指定时仅固定判定骰；最终攻击已锁定时应直接使用最终值，不再调用本方法。
        /// </summary>
        public static void RangeWithJudgeDice(int rangeMin, int rangeMax, out int flat,
            out int[] randomTerms, int judgeFaces = DefaultJudgeDiceFaces, int? knownPoint = null)
        {
            if (rangeMax < rangeMin) { int t = rangeMin; rangeMin = rangeMax; rangeMax = t; }
            if (judgeFaces <= 0) judgeFaces = DefaultJudgeDiceFaces;
            int width = rangeMax - rangeMin + 1;
            if (width == 1)
            {
                flat = rangeMin + (knownPoint.HasValue ? knownPoint.Value : 0);
                randomTerms = knownPoint.HasValue ? new int[0] : new[] { judgeFaces };
                return;
            }
            flat = rangeMin - 1;
            if (knownPoint.HasValue)
            {
                flat += knownPoint.Value;
                randomTerms = new[] { width };
            }
            else randomTerms = new[] { width, judgeFaces };
        }

        /// <summary>
        /// 当存在自定义离散判定骰（如迷幻海鲜汤/交错双鲤）时，只拆出 [rangeMin, rangeMax] 的范围随机项，
        /// 判定骰交由 <see cref="DistributionWithCustomDie"/> 独立卷积；否则等价于 <see cref="RangeWithJudgeDice"/>。
        /// </summary>
        public static void RangeWithOptionalCustomDie(int rangeMin, int rangeMax, out int flat,
            out int[] randomTerms, int judgeFaces, int? knownPoint, int[] customDieOutcomes)
        {
            if (customDieOutcomes == null || customDieOutcomes.Length == 0)
            {
                RangeWithJudgeDice(rangeMin, rangeMax, out flat, out randomTerms, judgeFaces, knownPoint);
                return;
            }
            if (rangeMax < rangeMin) { int t = rangeMin; rangeMin = rangeMax; rangeMax = t; }
            int width = rangeMax - rangeMin + 1;
            if (width <= 1) { flat = rangeMin; randomTerms = Array.Empty<int>(); }
            else { flat = rangeMin - 1; randomTerms = new[] { width }; }
        }

    }
}
