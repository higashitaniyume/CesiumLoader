using System;
using System.Collections.Generic;

namespace CombatOddsMod
{
    internal enum ChallengePreviewMode
    {
        /// <summary>不在确认战斗阶段或已关闭预估开关，应退出/清理预览。</summary>
        Clear = 0,
        /// <summary>处于确认战斗弹窗（STEP_CHALLENGE）且正常可见，应计算并展示预估胜率。</summary>
        Show = 1,
        /// <summary>玩家主动点开了「隐藏窗口看棋盘」，暂时隐藏覆层但不销毁上下文。</summary>
        HideTemporarily = 2,
        /// <summary>刚点完「战斗」正播开战过场（STEP_SHOWTIME），保持已有预览直到首帧 BattleS2C 接管。</summary>
        Hold = 3,
    }

    /// <summary>确认战斗前（STEP_CHALLENGE）模拟「如果此刻开战」的输入快照（纯数据，可离线单测）。</summary>
    public struct PreBattleSimInput
    {
        public int AttackerPanelAtk;
        public int AttackerHeroId;
        public bool AttackerIsMonster;
        public int AttackerHp;
        public int AttackerMaxHp;
        public int AttackerHandCount;

        public int DefenderHeroId;
        public bool DefenderIsMonster;
        public int DefenderHandCount;
        public int DefenderMarkLayers;
        public bool DefenderMoveSpeedAffected;
        public bool DefenderCannotFightBack;

        /// <summary>攻方筹码实时输入（星币锤 / 手电筒 / 美工刀）。</summary>
        public RelicAtkBonus.Input AttackerRelicInput;

        // 其他进战条件筹码
        public bool HasNormalScope;     // 50052 普通瞄具：攻击时施加 1 层标记
        public bool HasHawkScope;       // 50044 鹰眼瞄具：攻击时施加 1 层标记，本次攻击 +(目标标记层数×2)
        public bool HasSportBand;       // 50073 运动手环：目标移速受影响时 +4 攻
        public bool HasTeaCake;         // 50049 佐茶蛋糕：攻击茶壶(1023/1024)时 +1 攻
        public bool HasAdrenalineHigh;  // 50024 肾上腺素-高效：HP<=50% 时无法被反击
        public bool HasTwinKoi;         // 50059 交错双鲤：攻击骰点必为 6，且无法被反击

        // 进战条件 Buff / 角色状态
        public bool AttackerHasBonnieStealth;     // 1270202 隐匿：主动挑战怪物时，增加目标标记层数的攻击力（全队均可获得）
        public bool AttackerHasMosesPrecisionAtk; // 1251102 精密攻击：下次交战 +4 攻
        public bool AttackerHasChaoFanDebuff;     // 3010102/3011202 粉丝：攻击超天酱(301)时 -1 攻
        public bool DefenderHasHero307PvpMark;    // 3071202 不正确(PVP)：希罗(307)攻击 +3 攻
        public bool DefenderHasHero307PveMark;    // 3071402 不正确(PVE)：希罗(307)攻击 +2 攻
    }

    /// <summary>模拟开战后的攻防与进战加成结果。</summary>
    public sealed class PreBattleSimResult
    {
        public int SimulatedAtk;
        public int ExtraMarkLayers;
        /// <summary>进战新上标记实际带来的受伤修正增量（0 或 1；标记固定受伤+1，不按层数叠加）。</summary>
        public int ExtraMarkDamageDelta;
        public bool CannotFightBack;
        public readonly List<string> BonusItems = new List<string>();
    }

    /// <summary>
    /// 战斗投骰同步态、「未确认战斗（STEP_CHALLENGE）」交战模拟与摩西【破绽】印记的纯逻辑判定
    /// （零 Unity/SDK 依赖，可完全离线单测）。
    /// </summary>
    public static class BattleRollState
    {
        internal const int StepChallenge = 1;
        internal const int StepShowtime = 2;

        // 角色 ID 常量
        public const int NadisHeroId = 116;         // 娜蒂斯：【威压】手牌差最多 +3 攻
        public const int BonnieHeroId = 127;        // 邦妮：攻击带标记怪物时 +3 攻（正式战斗已并入 BattleRole.Atk，仅进战前预览模拟）
        public const int ChaoTianJiangHeroId = 301; // 超天酱：粉丝攻击时 -1 攻
        public const int Hero307Id = 307;           // 希罗：【正义的执行者】攻击【不正确】目标 +2(PVE)/+3(PVP) 攻

        // 筹码 ID 常量
        public const int AdrenalineHighRelicId = 50024;
        public const int HawkScopeRelicId = 50044;
        public const int TeaCakeRelicId = 50049;
        public const int NormalScopeRelicId = 50052;
        public const int SportBandRelicId = 50073;

        // 怪物与 Buff ID 常量
        public const int MagicTeapotMonsterId = 1023;
        public const int MutantTeapotMonsterId = 1024;
        public const int ChaoFanBuff1Id = 3010102;
        public const int ChaoFanBuff2Id = 3011202;
        public const int Hero307PvpMarkBuffId = 3071202;
        public const int Hero307PveMarkBuffId = 3071402;

        /// <summary>
        /// 判断攻方投骰结果是否已经同步到当前 <c>Battle</c> 快照：
        /// <list type="bullet">
        /// <item><paramref name="trackedAttackerPoint"/> &lt; 0：尚未收到投骰广播 → 未投骰（按期望分布计算）；</item>
        /// <item><paramref name="trackedAttackerPoint"/> == 0：摩西【破绽】压出的有效 0 点 → 快照里 Point 本身也是 0，视为已投骰；</item>
        /// <item><paramref name="trackedAttackerPoint"/> &gt; 0：必须等快照里的 <paramref name="snapshotAttackerPoint"/> 也 &gt; 0（即
        /// 服务端下发了包含骰点后的最新 <c>BattleS2C</c> 与最终 <c>Atk</c>）才视为已投骰。
        /// 在 5038 <c>BattleThrowDiceS2C</c> 先到达、播投骰动画期间，旧快照的 <c>Point</c> 仍为 0、<c>Atk</c> 仍未加骰点，
        /// 此时返回 false 以继续按期望分布显示，避免先按 0 骰点暴跌、动画结束后再回弹。</item>
        /// </list>
        /// </summary>
        public static bool IsAttackerRollSynced(int trackedAttackerPoint, int snapshotAttackerPoint)
        {
            if (trackedAttackerPoint < 0) return false;
            if (trackedAttackerPoint == 0) return true;
            return snapshotAttackerPoint > 0;
        }

        /// <summary>
        /// 计算未确认战斗预估阶段，攻方尚未并入面板 <c>Property.ATK</c> 的基础条件筹码加攻
        /// （星币锤、满血美工刀治愈层数、以及仅对怪物生效的手电筒星光层数）。
        /// </summary>
        public static int EvaluateChallengeRelicAtkBonus(RelicAtkBonus.Input input, bool defenderIsMonster)
        {
            var bonuses = RelicAtkBonus.Evaluate(input);
            int sum = 0;
            for (int i = 0; i < bonuses.Count; i++)
            {
                if (!defenderIsMonster && bonuses[i].RelicId == RelicAtkBonus.FlashlightId)
                    continue;
                sum += bonuses[i].Value;
            }
            return sum;
        }

        /// <summary>
        /// 模拟「如果此刻开战」攻方的实时攻击力、进战施加标记与无法反击状态。
        /// 正式战斗中服务器下发的 <c>BattleRole.Atk/MinAtk/MaxAtk</c> 已包含这些进战修正（含邦妮标记+3）；
        /// 本方法仅用于确认战斗前（<c>STEP_CHALLENGE</c>）补全尚未并入棋盘 <c>Property.ATK</c> 的筹码与被动加成。
        /// </summary>
        public static PreBattleSimResult SimulatePreBattle(PreBattleSimInput input)
        {
            int atk = Math.Max(0, input.AttackerPanelAtk);
            int extraMarks = 0;
            var result = new PreBattleSimResult
            {
                CannotFightBack = input.DefenderCannotFightBack,
            };

            if (!input.AttackerIsMonster)
            {
                // 1) 星币锤 / 手电筒（仅对怪物）/ 满血美工刀治愈层数
                var coreRelics = RelicAtkBonus.Evaluate(input.AttackerRelicInput);
                for (int i = 0; i < coreRelics.Count; i++)
                {
                    var b = coreRelics[i];
                    if (!input.DefenderIsMonster && b.RelicId == RelicAtkBonus.FlashlightId) continue;
                    atk += b.Value;
                    result.BonusItems.Add(b.Name + "+" + b.Value);
                }

                // 2) 普通瞄具(50052) / 鹰眼瞄具(50044)：开战施加标记，鹰眼按施加后总标记层数 × 2 加攻
                if (input.HasNormalScope) extraMarks += 1;
                if (input.HasHawkScope) extraMarks += 1;
                if (extraMarks > 0)
                    result.BonusItems.Add("瞄具+" + extraMarks + "标记");

                if (input.HasHawkScope)
                {
                    int totalMarks = Math.Max(0, input.DefenderMarkLayers) + extraMarks;
                    int hawkBonus = totalMarks * 2;
                    if (hawkBonus > 0)
                    {
                        atk += hawkBonus;
                        result.BonusItems.Add("鹰眼+" + hawkBonus);
                    }
                }

                // 3) 运动手环(50073)：目标移速受影响时 +4 攻
                if (input.HasSportBand && input.DefenderMoveSpeedAffected)
                {
                    atk += 4;
                    result.BonusItems.Add("运动手环+4");
                }

                // 4) 佐茶蛋糕(50049)：攻击茶壶怪物时 +1 攻
                if (input.HasTeaCake && input.DefenderIsMonster &&
                    (input.DefenderHeroId == MagicTeapotMonsterId || input.DefenderHeroId == MutantTeapotMonsterId))
                {
                    atk += 1;
                    result.BonusItems.Add("佐茶蛋糕+1");
                }

                // 5) 肾上腺素-高效(50024)：血量 <= 50% 时无法被反击；交错双鲤(50059)：无法被反击
                if ((input.HasAdrenalineHigh && input.AttackerMaxHp > 0 && input.AttackerHp > 0 &&
                    input.AttackerHp * 2 <= input.AttackerMaxHp) || input.HasTwinKoi)
                {
                    result.CannotFightBack = true;
                }

                // 6) 角色进战被动/Buff
                int totalMarksAfterEntry = Math.Max(0, input.DefenderMarkLayers) + extraMarks;
                if (input.AttackerHeroId == BonnieHeroId && input.DefenderIsMonster && totalMarksAfterEntry > 0)
                {
                    atk += 3;
                    result.BonusItems.Add("邦妮标记+3");
                }

                // 邦妮专属事件【隐匿调查】(Event#12705)赋予的【隐匿】(1270202)：全队任意角色主动挑战怪物时，增加目标标记层数的攻击力
                if (input.AttackerHasBonnieStealth && input.DefenderIsMonster && totalMarksAfterEntry > 0)
                {
                    atk += totalMarksAfterEntry;
                    result.BonusItems.Add("隐匿+" + totalMarksAfterEntry);
                }

                if (input.AttackerHeroId == Hero307Id)
                {
                    if (input.DefenderHasHero307PvpMark)
                    {
                        atk += 3;
                        result.BonusItems.Add("不正确+3");
                    }
                    else if (input.DefenderHasHero307PveMark)
                    {
                        atk += 2;
                        result.BonusItems.Add("不正确+2");
                    }
                }

                if (input.AttackerHeroId == NadisHeroId)
                {
                    int defCards = input.DefenderIsMonster ? 0 : Math.Max(0, input.DefenderHandCount);
                    int diff = Math.Max(0, input.AttackerHandCount - defCards);
                    int nadisBonus = Math.Min(3, diff);
                    if (nadisBonus > 0)
                    {
                        atk += nadisBonus;
                        result.BonusItems.Add("威压+" + nadisBonus);
                    }
                }

                if (input.AttackerHasMosesPrecisionAtk)
                {
                    atk += 4;
                    result.BonusItems.Add("精密攻击+4");
                }
            }

            // 7) 粉丝攻击超天酱(301)时攻击力 -1（怪物或玩家均适用）
            if (input.DefenderHeroId == ChaoTianJiangHeroId && input.AttackerHasChaoFanDebuff)
            {
                atk = Math.Max(0, atk - 1);
                result.BonusItems.Add("粉丝-1");
            }

            result.SimulatedAtk = atk;
            result.ExtraMarkLayers = extraMarks;
            result.ExtraMarkDamageDelta = CombatMath.MarkBonusDelta(input.DefenderMarkLayers, extraMarks);
            return result;
        }

        /// <summary>
        /// 判定怪物打摩西时，攻方怪物是否带有摩西 PVE 技能印记【破绽(1250201)】：
        /// 命中时怪物攻骰必为 0（摩西闪避必成功），且摩西将进行反击。
        /// </summary>
        public static bool IsMonsterWithMosesMarkAttackingMoses(
            bool attackerIsMonster, int defenderHeroId, bool attackerHasMosesPveFlaw)
        {
            return attackerIsMonster && defenderHeroId == CombatMath.MosesHeroId && attackerHasMosesPveFlaw;
        }

        /// <summary>
        /// 判定摩西打怪物时，守方怪物是否带有摩西 PVE 技能印记【破绽(1250201)】：
        /// 命中时怪物防骰必为 0。
        /// </summary>
        public static bool IsMosesAttackingMonsterWithMosesMark(
            int attackerHeroId, bool defenderIsMonster, bool defenderHasMosesPveFlaw)
        {
            return attackerHeroId == CombatMath.MosesHeroId && defenderIsMonster && defenderHasMosesPveFlaw;
        }

        /// <summary>
        /// 判定未确认战斗预览当前应采取的动作。
        /// </summary>
        internal static ChallengePreviewMode ResolveChallengePreviewMode(
            bool previewEnabled,
            bool hasActiveBattle,
            bool fightWindowShowing,
            int fightStep,
            bool challengeWindowHiddenByUser)
        {
            if (!previewEnabled || hasActiveBattle || !fightWindowShowing) return ChallengePreviewMode.Clear;
            if (fightStep == StepChallenge)
                return challengeWindowHiddenByUser ? ChallengePreviewMode.HideTemporarily : ChallengePreviewMode.Show;
            if (fightStep == StepShowtime)
                return ChallengePreviewMode.Hold;
            return ChallengePreviewMode.Clear;
        }
    }
}
