using Xunit;

namespace PlayerBehaviorMod.Tests
{
    public sealed class EscPanelLayoutTests
    {
        [Fact]
        public void PrefersRightSideOfEscMenuToCoexistWithLeftAutoThanksPanel()
        {
            PanelRect rect = EscPanelLayout.ComputeEscPanelRect(
                windowWidth: 1920f,
                windowHeight: 1080f,
                hasAnchorBounds: true,
                anchorMinX: 760f,
                anchorMaxX: 1160f,
                anchorTopY: 180f,
                leftOccupied: true);

            Assert.True(rect.X >= 1160f + EscPanelLayout.AnchorGap - 0.5f);
            Assert.Equal(EscPanelLayout.PreferredWidth, rect.Width);
            Assert.True(rect.X + rect.Width <= 1920f - EscPanelLayout.Margin + 0.5f);
            Assert.True(rect.Y >= EscPanelLayout.Margin);
        }

        [Fact]
        public void FallsBackToLeftWhenRightTooNarrowAndLeftFree()
        {
            PanelRect rect = EscPanelLayout.ComputeEscPanelRect(
                windowWidth: 1280f,
                windowHeight: 720f,
                hasAnchorBounds: true,
                anchorMinX: 620f,
                anchorMaxX: 1050f,
                anchorTopY: 120f,
                leftOccupied: false);

            Assert.True(rect.X + rect.Width <= 620f - EscPanelLayout.AnchorGap + 0.5f);
            Assert.True(rect.Width >= EscPanelLayout.MinWidth);
        }

        [Fact]
        public void ComputeScrollWindowClampsOffsetAndRespectsPoolSize()
        {
            ScrollWindow win = EscPanelLayout.ComputeScrollWindow(
                totalItems: 100,
                rowHeight: 62f,
                rowGap: 6f,
                viewportHeight: 340f,
                requestedScrollY: 99999f,
                maxPoolSize: 11);

            Assert.True(win.MaxScrollY > 0f);
            Assert.Equal(win.MaxScrollY, win.ClampedScrollY);
            Assert.True(win.VisibleCount <= 11);
            Assert.True(win.FirstIndex + win.VisibleCount <= 100);
        }

        [Fact]
        public void CleanCardDescriptionExpandsTemplateVarsAndStripsMarkup()
        {
            string raw1 = "对一名目标造成[color=#FF6666]{damage=3}[/color]点伤害";
            Assert.Equal("对一名目标造成3点伤害", EscPanelLayout.CleanCardDescription(raw1));

            string raw2 = "造成{damage=[color=#94FF46]5[/color]}点伤害，并回复<color=#00FF00>{hp=2}</color>点生命\n持续1回合";
            Assert.Equal("造成5点伤害，并回复2点生命 持续1回合", EscPanelLayout.CleanCardDescription(raw2));
        }

        [Fact]
        public void ClampPanelPositionKeepsDraggedPanelInsideWindowBounds()
        {
            PanelRect topLeft = EscPanelLayout.ClampPanelPosition(-200f, -50f, 520f, 600f, 1920f, 1080f);
            Assert.Equal(EscPanelLayout.Margin, topLeft.X);
            Assert.Equal(EscPanelLayout.Margin, topLeft.Y);

            PanelRect bottomRight = EscPanelLayout.ClampPanelPosition(5000f, 3000f, 520f, 600f, 1920f, 1080f);
            Assert.Equal(1920f - 520f - EscPanelLayout.Margin, bottomRight.X);
            Assert.Equal(1080f - 600f - EscPanelLayout.Margin, bottomRight.Y);
        }

        [Fact]
        public void NormalizeDisplayNickStripsFriendRemarkUbbTagsAndPreservesNormalBrackets()
        {
            Assert.Equal("(老王)星野爱丽丝", EscPanelLayout.NormalizeDisplayNick("[color=#FC1494](老王)[/color]星野爱丽丝"));
            Assert.Equal("(好友)[公会]Player01", EscPanelLayout.NormalizeDisplayNick("[color=#FC1494](好友)[/color][公会]Player01"));
            Assert.Equal("[Clan]Bob", EscPanelLayout.NormalizeDisplayNick("[Clan]Bob"));
            Assert.Equal("A B", EscPanelLayout.NormalizeDisplayNick("  A\r\n\tB  "));
        }

        [Fact]
        public void ComputeRowHeaderWidthsGivesFullWidthWhenRoomAvailableAndSharesFairlyWhenLong()
        {
            // Normal case: 10-char CJK nick + 4-char card easily fits in 370px without starvation.
            float nickDesired = EscPanelLayout.EstimateTextWidth("这是一个十个字的名字", 15, bold: false, extraPadding: 10f);
            float kindDesired = EscPanelLayout.EstimateTextWidth("效果", 12, bold: true, extraPadding: 16f);
            float cardDesired = EscPanelLayout.EstimateTextWidth("紧急治疗", 16, bold: true, extraPadding: 10f);

            EscPanelLayout.ComputeRowHeaderWidths(
                totalTextWidth: 370f,
                nickDesiredWidth: nickDesired,
                kindDesiredWidth: kindDesired,
                cardDesiredWidth: cardDesired,
                gap: 6f,
                out float nickW,
                out float kindW,
                out float cardW);

            Assert.Equal(nickDesired, nickW, precision: 2);
            Assert.True(cardW >= cardDesired);
            Assert.Equal(370f, nickW + kindW + cardW + 12f, precision: 2);

            // Crowded case: very long friend-remark nick + very long card name shares space cleanly without starving either side.
            float longNickDesired = EscPanelLayout.EstimateTextWidth("(超级长的好友备注)很长很长的玩家昵称名字", 15, bold: false, extraPadding: 10f);
            float longCardDesired = EscPanelLayout.EstimateTextWidth("非常非常长的特殊效果卡牌名称", 16, bold: true, extraPadding: 10f);

            EscPanelLayout.ComputeRowHeaderWidths(
                totalTextWidth: 370f,
                nickDesiredWidth: longNickDesired,
                kindDesiredWidth: kindDesired,
                cardDesiredWidth: longCardDesired,
                gap: 6f,
                out float sharedNickW,
                out float sharedKindW,
                out float sharedCardW);

            Assert.True(sharedNickW >= 120f);
            Assert.True(sharedCardW >= 120f);
            Assert.Equal(370f, sharedNickW + sharedKindW + sharedCardW + 12f, precision: 2);
        }
    }
}
