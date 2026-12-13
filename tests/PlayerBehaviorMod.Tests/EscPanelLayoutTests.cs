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
    }
}
