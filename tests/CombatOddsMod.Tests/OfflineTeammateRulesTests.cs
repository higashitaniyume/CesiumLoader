using Xunit;

namespace CombatOddsMod.Tests
{
    public class OfflineTeammateRulesTests
    {
        [Fact]
        public void ShouldMarkOffline_MarksDisconnectedPlayerAndRestoresWhenOnline()
        {
            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1002, isOnline: false, isSelf: false, isBot: false,
                isReplayOrWatcher: false));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1002, isOnline: true, isSelf: false, isBot: false,
                isReplayOrWatcher: false));
        }

        [Fact]
        public void ShouldMarkOffline_ExcludesLiveSelfBotsAndInvalidIds()
        {
            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1001, isOnline: false, isSelf: true, isBot: false,
                isReplayOrWatcher: false));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1003, isOnline: false, isSelf: false, isBot: true,
                isReplayOrWatcher: false));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 0, isOnline: false, isSelf: false, isBot: false,
                isReplayOrWatcher: false));
        }

        [Fact]
        public void ShouldMarkOffline_MarksSelfAndOtherHumansInReplayOrSpectatorMode()
        {
            // 看自己参与的对局回放或观战当前关注目标时（isSelf=true），掉线仍应显示离线标记
            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1059673, isOnline: false, isSelf: true, isBot: false,
                isReplayOrWatcher: true));

            Assert.True(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 4002, isOnline: false, isSelf: false, isBot: false,
                isReplayOrWatcher: true));

            // 回放/观战里 AI 机器人和在线玩家仍不标记
            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 4003, isOnline: false, isSelf: false, isBot: true,
                isReplayOrWatcher: true));

            Assert.False(OfflineTeammateRules.ShouldMarkOffline(
                playerId: 1059673, isOnline: true, isSelf: true, isBot: false,
                isReplayOrWatcher: true));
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
        public void OfflineNameColor_IsNeutralMonochromeGrayscale()
        {
            var c = OfflineTeammateRules.OfflineNameColor;
            Assert.Equal(c.R, c.G);
            Assert.Equal(c.G, c.B);
            Assert.True(c.R >= 0x80 && c.R <= 0xD0);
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
