using Xunit;

namespace CombatOddsMod.Tests
{
    public class OfflineTeammateRulesTests
    {
        [Fact]
        public void ShouldMarkOffline_MarksDisconnectedPveTeammateAndRestoresWhenOnline()
        {
            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1002, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 10, hasSelf: true, selfTeamId: 10, isPve: true));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1002, isOnline: true, isSelf: false, isBot: false,
                playerTeamId: 10, hasSelf: true, selfTeamId: 10, isPve: true));
        }

        [Fact]
        public void ShouldMarkOffline_ExcludesSelfBotsAndInvalidIds()
        {
            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1001, isOnline: false, isSelf: true, isBot: false,
                playerTeamId: 10, hasSelf: true, selfTeamId: 10, isPve: true));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1003, isOnline: false, isSelf: false, isBot: true,
                playerTeamId: 10, hasSelf: true, selfTeamId: 10, isPve: true));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 0, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 10, hasSelf: true, selfTeamId: 10, isPve: true));
        }

        [Fact]
        public void ShouldMarkOffline_RespectsTeamIdInTeamPvpAndFreeForAllPvp()
        {
            // 幸运星 2v2 / 非对称阵营：同队标记，敌队不标
            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 2002, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 100, hasSelf: true, selfTeamId: 100, isPve: false));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 2003, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 110, hasSelf: true, selfTeamId: 100, isPve: false));

            // 普通 PVP 4 人混战（每人 TeamId 不同）：不标对手
            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 3002, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 11, hasSelf: true, selfTeamId: 10, isPve: false));
        }

        [Fact]
        public void ShouldMarkOffline_SpectatorModeMarksPveHumansOnly()
        {
            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 4002, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 10, hasSelf: false, selfTeamId: 0, isPve: true));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 4002, isOnline: false, isSelf: false, isBot: false,
                playerTeamId: 10, hasSelf: false, selfTeamId: 0, isPve: false));
        }

        [Theory]
        [InlineData("SimplifiedChinese", "离线")]
        [InlineData("TraditionalChinese", "離線")]
        [InlineData("English", "OFFLINE")]
        [InlineData("Japanese", "オフライン")]
        [InlineData("Korean", "오프라인")]
        [InlineData("", "离线")]
        [InlineData("Unknown", "OFFLINE")]
        public void ResolveBadgeText_MapsSupportedLanguages(string language, string expected)
        {
            Assert.Equal(expected, OfflineTeammateRules.ResolveBadgeText(language));
        }

        [Theory]
        [InlineData("离线")]
        [InlineData("離線")]
        [InlineData("OFFLINE")]
        [InlineData("オフライン")]
        [InlineData("오프라인")]
        public void ComputeBadgeLayout_StaysCenteredInsideHeadBottomWithoutTouchingSidePills(string text)
        {
            var layout = OfflineTeammateRules.ComputeBadgeLayout(
                headX: 2f, headY: -2f, headWidth: 135f, headHeight: 118f, text: text);

            // 居中在头像水平中心 (2 + 135/2 = 69.5)
            Assert.Equal(69.5f, layout.CenterX, 1);
            // 严格留在头像左右边缘内（x=2..137），绝不碰到右上角 CD 胶囊（x>=136）或右侧属性文字
            Assert.True(layout.Left >= 2f + OfflineTeammateRules.HorizontalMargin - 0.1f);
            Assert.True(layout.Right <= 137f - OfflineTeammateRules.HorizontalMargin + 0.1f);
            // 位于头像下半部分底部边缘，不压住上半部眼睛/五官
            Assert.True(layout.Top > 75f);
            Assert.True(layout.Bottom <= 116f - OfflineTeammateRules.BottomInset + 0.1f);
        }

        [Fact]
        public void ComputeBadgeLayout_ClampsWidthOnNarrowHead()
        {
            var layout = OfflineTeammateRules.ComputeBadgeLayout(
                headX: 0f, headY: 0f, headWidth: 90f, headHeight: 90f, text: "オフライン");

            Assert.True(layout.VisualWidth <= 90f - OfflineTeammateRules.HorizontalMargin * 2f + 0.1f);
        }
    }
}
