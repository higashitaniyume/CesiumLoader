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
        public void ChallengePreviewMode_TransitionsCleanlyAcrossSteps()
        {
            // 队友/自己未确认战斗（STEP_CHALLENGE=1）→ 展示预览
            Assert.Equal(ChallengePreviewMode.Show,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: false));

            // 玩家点「隐藏窗口看棋盘」→ 临时隐藏覆层
            Assert.Equal(ChallengePreviewMode.HideTemporarily,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: true));

            // 点「战斗」后进入开场动画（STEP_SHOWTIME=2）→ 保持已有预览直到首帧 BattleS2C
            Assert.Equal(ChallengePreviewMode.Hold,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: true, fightStep: 2, challengeWindowHiddenByUser: false));

            // 收到正式 BattleS2C 后 → 退出预览，由正式战斗接管
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: true, fightWindowShowing: true, fightStep: 1, challengeWindowHiddenByUser: false));

            // 点「离开」关闭窗口 → 清空预览
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: false, fightStep: 1, challengeWindowHiddenByUser: false));

            // 战斗结算（STEP_RESULT=6）或无步骤（0）→ 清空预览
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: true, fightStep: 6, challengeWindowHiddenByUser: false));
            Assert.Equal(ChallengePreviewMode.Clear,
                BattleRollState.ResolveChallengePreviewMode(hasActiveBattle: false, fightWindowShowing: true, fightStep: 0, challengeWindowHiddenByUser: false));
        }
    }
}
