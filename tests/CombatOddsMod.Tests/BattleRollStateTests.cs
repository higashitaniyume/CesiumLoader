using Xunit;

namespace CombatOddsMod.Tests
{
    public class BattleRollStateTests
    {
        [Fact]
        public void PendingRoll_IsNotSynced()
        {
            Assert.False(BattleRollState.IsAttackerRollSynced(trackedAttackerPoint: -1, snapshotAttackerPoint: 0));
            Assert.False(BattleRollState.IsAttackerRollSynced(trackedAttackerPoint: -1, snapshotAttackerPoint: 4));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(6)]
        public void PositiveDiceBroadcastBeforeBattleS2CSync_StaysUnsyncedToAvoidZeroDiceDip(int rolledPoint)
        {
            // 实测 5038 BattleThrowDiceS2C(Val=1..6) 永远早于 1007 BattleS2C 到达；
            // 动画期间旧快照里的 Attacker.Point 仍是 0、Atk 仍未加上骰点，必须保持未投骰（期望分布）。
            Assert.False(BattleRollState.IsAttackerRollSynced(rolledPoint, snapshotAttackerPoint: 0));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(4)]
        [InlineData(6)]
        public void PositiveDiceAfterBattleS2CSync_IsSynced(int rolledPoint)
        {
            Assert.True(BattleRollState.IsAttackerRollSynced(rolledPoint, snapshotAttackerPoint: rolledPoint));
        }

        [Fact]
        public void ZeroDiceRoll_MosesFlaw_IsSyncedEvenWithZeroSnapshotPoint()
        {
            // 摩西【破绽】把攻方骰点压到 0 时，快照里的 Point 本身就是 0，应立即视为已投骰。
            Assert.True(BattleRollState.IsAttackerRollSynced(trackedAttackerPoint: 0, snapshotAttackerPoint: 0));
        }

        [Fact]
        public void AttackKillProb_DoesNotDipToZeroDiceDuringRollAnimation()
        {
            // 复现真实回放场景：攻方出完牌 Atk=4 (Min=4, Max=4)，守方 Def=2, HP=5。
            // 1) 投骰前：4 + d6 vs 2 + d6 → 伤害 >= 5 的组合为 (4,1),(5,1..2),(6,1..3) = 6/36 ≈ 16.7%。
            CombatMath.RangeWithJudgeDice(4, 4, out int aFlatExp, out int[] aDiceExp);
            CombatMath.RangeWithJudgeDice(2, 2, out int dFlat, out int[] dDice);
            double expectedKill = CombatMath.Attack(aFlatExp, aDiceExp, dFlat, dDice, targetHp: 5).KillProb;
            Assert.Equal(6.0 / 36.0, expectedKill, 10);

            // 2) 5038(Val=5) 刚到达，但 1007 尚未到达（snapshot.Point 仍为 0，snapshot.Atk 仍为 4）：
            //    旧逻辑误按 attackerThrew=true + finalAtk=4 + aDice=[]（0 骰点）算 → 击杀率跌成 0%；
            //    新逻辑 IsAttackerRollSynced(5, 0) == false → 保持期望分布，不暴跌。
            double zeroDiceDip = CombatMath.Attack(4, new int[0], dFlat, dDice, targetHp: 5).KillProb;
            Assert.Equal(0.0, zeroDiceDip);

            bool syncedDuringAnim = BattleRollState.IsAttackerRollSynced(trackedAttackerPoint: 5, snapshotAttackerPoint: 0);
            Assert.False(syncedDuringAnim);
            double duringAnimKill = syncedDuringAnim
                ? CombatMath.Attack(4, new int[0], dFlat, dDice, targetHp: 5).KillProb
                : CombatMath.Attack(aFlatExp, aDiceExp, dFlat, dDice, targetHp: 5).KillProb;
            Assert.Equal(expectedKill, duringAnimKill, 10);

            // 3) 动画结束后 1007 同步（snapshot.Point=5, snapshot.Atk=9）→ 平滑切换到锁定 9 攻后的准确概率。
            bool syncedAfterS2C = BattleRollState.IsAttackerRollSynced(trackedAttackerPoint: 5, snapshotAttackerPoint: 5);
            Assert.True(syncedAfterS2C);
            double rolledKill = CombatMath.Attack(9, new int[0], dFlat, dDice, targetHp: 5).KillProb;
            Assert.True(rolledKill > expectedKill);
        }

        [Fact]
        public void ChallengeRelicAtkBonus_IncludesFlashlightOnlyAgainstMonsters()
        {
            var input = new RelicAtkBonus.Input
            {
                HasCoinHammer = true,
                HasFlashlight = true,
                HasKnifeBasic = true,
                Gold = 100,        // +30
                SalaryLayers = 12, // +3 (仅对怪物)
                CureLayers = 4,    // +4 (满血)
                Hp = 10,
                MaxHp = 10,
            };

            Assert.Equal(37, BattleRollState.EvaluateChallengeRelicAtkBonus(input, defenderIsMonster: true));
            Assert.Equal(34, BattleRollState.EvaluateChallengeRelicAtkBonus(input, defenderIsMonster: false));
        }

        [Fact]
        public void SimulatePreBattle_Hero307WithBothScopesMatchesReplayNumbers()
        {
            // 对拍真实回放 1796960978487486 F3510：
            // 希罗(307)面板 26 攻，持有普通瞄具(50052) + 鹰眼瞄具(50044)，打带【不正确】(3071402) 0 标记怪物：
            // 进战先上 2 层标记 → 鹰眼 +4、希罗 +2 → 模拟进战攻击 32 攻，附加 2 层标记！
            var sim = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 26,
                AttackerHeroId = BattleRollState.Hero307Id,
                AttackerIsMonster = false,
                DefenderIsMonster = true,
                DefenderMarkLayers = 0,
                HasNormalScope = true,
                HasHawkScope = true,
                DefenderHasHero307PveMark = true,
            });

            Assert.Equal(32, sim.SimulatedAtk);
            Assert.Equal(2, sim.ExtraMarkLayers);
            Assert.Contains("瞄具+2标记", sim.BonusItems);
            Assert.Contains("鹰眼+4", sim.BonusItems);
            Assert.Contains("不正确+2", sim.BonusItems);
        }

        [Fact]
        public void SimulatePreBattle_HandlesSportBandTeaCakeNadisAdrenalineAndChaoFan()
        {
            // 娜蒂斯(116) 满手牌差 + 运动手环 + 佐茶蛋糕打茶壶 + 肾上腺素低血禁反击
            var sim = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 5,
                AttackerHeroId = BattleRollState.NadisHeroId,
                AttackerHp = 4,
                AttackerMaxHp = 10,
                AttackerHandCount = 5,
                DefenderHeroId = BattleRollState.MagicTeapotMonsterId,
                DefenderIsMonster = true,
                DefenderMoveSpeedAffected = true,
                HasSportBand = true,
                HasTeaCake = true,
                HasAdrenalineHigh = true,
            });

            // 5 + 4(运动手环) + 1(佐茶蛋糕) + 3(威压上限3) = 13，且触发肾上腺素无法反击
            Assert.Equal(13, sim.SimulatedAtk);
            Assert.True(sim.CannotFightBack);

            // 带粉丝 debuff 怪物攻击超天酱(301) → 攻击 -1
            var fanSim = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 6,
                AttackerIsMonster = true,
                DefenderHeroId = BattleRollState.ChaoTianJiangHeroId,
                AttackerHasChaoFanDebuff = true,
            });
            Assert.Equal(5, fanSim.SimulatedAtk);
            Assert.Contains("粉丝-1", fanSim.BonusItems);
        }

        [Fact]
        public void MosesMarkDetection_IdentifiesMonsterAttackingMosesAndMosesAttackingMonster()
        {
            Assert.True(BattleRollState.IsMonsterWithMosesMarkAttackingMoses(
                attackerIsMonster: true, defenderHeroId: CombatMath.MosesHeroId, attackerHasMosesPveFlaw: true));
            Assert.False(BattleRollState.IsMonsterWithMosesMarkAttackingMoses(
                attackerIsMonster: true, defenderHeroId: 102, attackerHasMosesPveFlaw: true));
            Assert.False(BattleRollState.IsMonsterWithMosesMarkAttackingMoses(
                attackerIsMonster: true, defenderHeroId: CombatMath.MosesHeroId, attackerHasMosesPveFlaw: false));

            Assert.True(BattleRollState.IsMosesAttackingMonsterWithMosesMark(
                attackerHeroId: CombatMath.MosesHeroId, defenderIsMonster: true, defenderHasMosesPveFlaw: true));
            Assert.False(BattleRollState.IsMosesAttackingMonsterWithMosesMark(
                attackerHeroId: 102, defenderIsMonster: true, defenderHasMosesPveFlaw: true));
        }

        [Fact]
        public void SimulatePreBattle_BonnieWithScopesMatchesReplayNumbers()
        {
            // 对拍真实回放 1797323479784228 F3035：
            // 邦妮(127)面板 12 攻，持有普通瞄具(50052) + 鹰眼瞄具(50044)，打 0 标记怪物：
            // 进战先上 2 层标记 → 鹰眼 +4、邦妮标记 +3 → 模拟进战攻击 19 攻，附加 2 层标记。
            var sim = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 12,
                AttackerHeroId = BattleRollState.BonnieHeroId,
                AttackerIsMonster = false,
                DefenderIsMonster = true,
                DefenderMarkLayers = 0,
                HasNormalScope = true,
                HasHawkScope = true,
            });

            Assert.Equal(19, sim.SimulatedAtk);
            Assert.Equal(2, sim.ExtraMarkLayers);
            Assert.Contains("瞄具+2标记", sim.BonusItems);
            Assert.Contains("鹰眼+4", sim.BonusItems);
            Assert.Contains("邦妮标记+3", sim.BonusItems);

            // 邦妮无瞄具打 0 标记怪不触发 +3；打已有 1 层标记怪触发 +3（对应回放 F338/F355）
            var unmarked = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 2,
                AttackerHeroId = BattleRollState.BonnieHeroId,
                DefenderIsMonster = true,
                DefenderMarkLayers = 0,
            });
            Assert.Equal(2, unmarked.SimulatedAtk);

            var marked = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 2,
                AttackerHeroId = BattleRollState.BonnieHeroId,
                DefenderIsMonster = true,
                DefenderMarkLayers = 1,
            });
            Assert.Equal(5, marked.SimulatedAtk);
            Assert.Contains("邦妮标记+3", marked.BonusItems);
        }

        [Fact]
        public void PreviewDodgeCardOdds_RespectsAttackerPvpFlawCap()
        {
            // 闪避反击(+2) 面对 10 攻必致命攻击，攻方带摩西 PVP 破绽（攻骰 1..3）：
            // a=1 -> 100%(6/6), a=2 -> 100%(6/6), a=3 -> 5/6；平均存活率 = (1 + 1 + 5/6) / 3 = 17/18。
            double survive = CombatMath.PreviewDodgeCardOdds(
                cardDodgeBonus: 2,
                existingDodgeBonus: 0,
                minAtkRange: 10,
                maxAtkRange: 10,
                targetHp: 5,
                judgeFaces: 6,
                attackerJudgeFaces: 3);
            Assert.Equal(17.0 / 18.0, survive, 10);
        }

        [Fact]
        public void ChallengePreviewMode_RespectsToggleAndTransitionsCleanlyAcrossSteps()
        {
            // 关闭开关时即使在 STEP_CHALLENGE 也必须清理隐藏
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: false, hasActiveBattle: false, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: false));

            // 队友/自己未确认战斗（STEP_CHALLENGE=1）→ 展示预览
            Assert.Equal(ChallengePreviewMode.Show,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: false));

            // 玩家点「隐藏窗口看棋盘」→ 临时隐藏覆层
            Assert.Equal(ChallengePreviewMode.HideTemporarily,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: true));

            // 点「战斗」后进入开场动画（STEP_SHOWTIME=2）→ 保持已有预览直到首帧 BattleS2C
            Assert.Equal(ChallengePreviewMode.Hold,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: true, fightStep: 2, challengeWindowHiddenByUser: false));

            // 收到正式 BattleS2C 后 → 退出预览，由正式战斗接管
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: true, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: false));

            // 点「离开」关闭窗口 → 清空预览
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: false, fightStep: 1, challengeWindowHiddenByUser: false));

            // 战斗结算（STEP_RESULT=6）或无步骤（0）→ 清空预览
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: true, fightStep: 6, challengeWindowHiddenByUser: false));
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(previewEnabled: true, hasActiveBattle: false, fightWindowShowing: true, fightStep: 0, challengeWindowHiddenByUser: false));
        }

        [Fact]
        public void SimulatePreBattle_ScopeMarkDamageDoesNotStack_AndHandlesStealthAndTwinKoi()
        {
            // 双瞄具打 0 标记怪：新增 2 层标记（鹰眼 +4），但标记受伤增量仅 +1
            var fresh = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 10,
                DefenderIsMonster = true,
                DefenderMarkLayers = 0,
                HasNormalScope = true,
                HasHawkScope = true,
            });
            Assert.Equal(2, fresh.ExtraMarkLayers);
            Assert.Equal(1, fresh.ExtraMarkDamageDelta);
            Assert.Equal(14, fresh.SimulatedAtk);

            // 双瞄具打已有 1 层标记怪：鹰眼 +6，但标记受伤增量 = 0（不重复加伤）
            var alreadyMarked = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 10,
                DefenderIsMonster = true,
                DefenderMarkLayers = 1,
                HasNormalScope = true,
                HasHawkScope = true,
            });
            Assert.Equal(2, alreadyMarked.ExtraMarkLayers);
            Assert.Equal(0, alreadyMarked.ExtraMarkDamageDelta);
            Assert.Equal(16, alreadyMarked.SimulatedAtk);

            // 复现回放 1797152775385749 B#5507258：邦妮面板 6 攻 + 隐匿(1270202) 打 2 标记怪 → 6 + 3 + 2 = 11
            var bonnieStealth = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 6,
                AttackerHeroId = BattleRollState.BonnieHeroId,
                DefenderIsMonster = true,
                DefenderMarkLayers = 2,
                AttackerHasBonnieStealth = true,
            });
            Assert.Equal(11, bonnieStealth.SimulatedAtk);
            Assert.Contains("隐匿+2", bonnieStealth.BonusItems);

            // 隐匿(1270202)对全队任意角色生效；交错双鲤(50059)禁反击
            var allyStealthKoi = BattleRollState.SimulatePreBattle(new PreBattleSimInput
            {
                AttackerPanelAtk = 8,
                AttackerHeroId = BattleRollState.Hero307Id,
                DefenderIsMonster = true,
                DefenderMarkLayers = 3,
                AttackerHasBonnieStealth = true,
                HasTwinKoi = true,
            });
            Assert.Equal(11, allyStealthKoi.SimulatedAtk);
            Assert.True(allyStealthKoi.CannotFightBack);
        }
    }
}
