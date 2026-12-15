namespace CombatOddsMod
{
    internal enum ChallengePreviewMode
    {
        /// <summary>不在确认战斗阶段，应退出/清理预览。</summary>
        Clear = 0,
        /// <summary>处于确认战斗弹窗（STEP_CHALLENGE）且正常可见，应计算并展示预估胜率。</summary>
        Show = 1,
        /// <summary>玩家主动点开了「隐藏窗口看棋盘」，暂时隐藏覆层但不销毁上下文。</summary>
        HideTemporarily = 2,
        /// <summary>刚点完「战斗」正播开战过场（STEP_SHOWTIME），保持已有预览直到首帧 BattleS2C 接管。</summary>
        Hold = 3,
    }

    /// <summary>
    /// 战斗投骰同步态与「未确认战斗（STEP_CHALLENGE）」预估态的纯逻辑判定（零 Unity/SDK 依赖，可完全离线单测）。
    /// </summary>
    public static class BattleRollState
    {
        internal const int StepChallenge = 1;
        internal const int StepShowtime = 2;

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
        /// 计算未确认战斗预估阶段，攻方尚未并入面板 <c>Property.ATK</c> 的条件筹码加攻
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
        /// 判定未确认战斗预览当前应采取的动作。
        /// </summary>
        internal static ChallengePreviewMode ResolveChallengePreviewMode(
            bool hasActiveBattle,
            bool fightWindowShowing,
            int fightStep,
            bool challengeWindowHiddenByUser)
        {
            if (hasActiveBattle || !fightWindowShowing) return ChallengePreviewMode.Clear;
            if (fightStep == StepChallenge)
                return challengeWindowHiddenByUser ? ChallengePreviewMode.HideTemporarily : ChallengePreviewMode.Show;
            if (fightStep == StepShowtime)
                return ChallengePreviewMode.Hold;
            return ChallengePreviewMode.Clear;
        }
    }
}
