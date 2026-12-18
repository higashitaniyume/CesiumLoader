using Xunit;

namespace AutoThanksMod.Tests
{
    public sealed class EscLikePanelLayoutTests
    {
        [Fact]
        public void NormalizeDisplayNickStripsFriendRemarkColorTagsWithoutBreakingClanBrackets()
        {
            string raw = "[color=#FC1494](好友备注)[/color]星野爱丽丝";
            Assert.Equal("(好友备注)星野爱丽丝", EscLikePanelLayout.NormalizeDisplayNick(raw));

            string clan = "[color=#FC1494](老王)[/color][星辰社]Alice";
            Assert.Equal("(老王)[星辰社]Alice", EscLikePanelLayout.NormalizeDisplayNick(clan));

            string plainClan = "[VIP]PlayerOne";
            Assert.Equal("[VIP]PlayerOne", EscLikePanelLayout.NormalizeDisplayNick(plainClan));

            string multiline = "  玩家一\r\n第二行\t名称  ";
            Assert.Equal("玩家一 第二行 名称", EscLikePanelLayout.NormalizeDisplayNick(multiline));
        }

        [Fact]
        public void ComputeNameWidthExpandsOnWideEscScreenAndClampsOnNarrowScreen()
        {
            const float fixedOuterW = 364f;

            // Standard 1920x1080 ESC window: left side has ~700px available -> expands to full 240px.
            float wideNameW = EscLikePanelLayout.ComputeNameWidth(
                windowWidth: 1920f,
                hasAnchorBounds: true,
                anchorMinX: 760f,
                anchorMaxX: 1160f,
                fixedOuterWidth: fixedOuterW);
            Assert.Equal(EscLikePanelLayout.PreferredNameWidth, wideNameW);

            // Mid-width window where left side has 560px available -> adapts to 196px without colliding.
            float midNameW = EscLikePanelLayout.ComputeNameWidth(
                windowWidth: 1600f,
                hasAnchorBounds: true,
                anchorMinX: 620f,
                anchorMaxX: 1020f,
                fixedOuterWidth: fixedOuterW);
            Assert.Equal(196f, midNameW, precision: 2);

            // Very narrow window -> clamps cleanly to MinNameWidth.
            float narrowNameW = EscLikePanelLayout.ComputeNameWidth(
                windowWidth: 1280f,
                hasAnchorBounds: true,
                anchorMinX: 460f,
                anchorMaxX: 820f,
                fixedOuterWidth: fixedOuterW);
            Assert.Equal(EscLikePanelLayout.MinNameWidth, narrowNameW);
        }
    }
}
