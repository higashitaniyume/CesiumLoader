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

        [Fact]
        public void RewriteEscMenuDefaultsToDisabled()
        {
            Assert.False(PlayerBehaviorConfig.DefaultRewriteEscMenuValue);
            Assert.False(new PlayerBehaviorConfig().RewriteEscMenu);
        }

        [Fact]
        public void ClassicEscPanelUsesFullHeightOn1080pAndFits720p()
        {
            PanelRect rect1080 = EscPanelLayout.ComputeEscPanelRect(
                windowWidth: 1920f,
                windowHeight: 1080f,
                hasAnchorBounds: true,
                anchorMinX: 760f,
                anchorMaxX: 1160f,
                anchorTopY: 180f,
                leftOccupied: true);

            Assert.Equal(EscPanelLayout.PreferredWidth, rect1080.Width);
            Assert.Equal(EscPanelLayout.MaxHeight, rect1080.Height);

            PanelRect rect720 = EscPanelLayout.ComputeEscPanelRect(
                windowWidth: 1280f,
                windowHeight: 720f,
                hasAnchorBounds: true,
                anchorMinX: 460f,
                anchorMaxX: 820f,
                anchorTopY: 120f,
                leftOccupied: false);

            Assert.True(rect720.Height <= 720f - EscPanelLayout.Margin * 2f + 0.5f);
            Assert.True(rect720.Y >= EscPanelLayout.Margin);
        }

        [Theory]
        [InlineData(1920f, 1080f, true, 6)]
        [InlineData(1280f, 720f, true, 6)]
        public void UnifiedEscHubCenteredWithoutAutoThanksFitsViewport(
            float windowW,
            float windowH,
            bool expectWide,
            int expectCols)
        {
            EscHubLayout hub = EscPanelLayout.ComputeUnifiedEscHubLayout(windowW, windowH, autoThanksVisible: false, autoThanksWidth: 0f);

            Assert.True(hub.Hub.X >= 20f);
            Assert.True(hub.Hub.Y >= 16f);
            Assert.True(hub.Hub.X + hub.Hub.Width <= windowW - 20f);
            Assert.True(hub.Hub.Y + hub.Hub.Height <= windowH - 16f);
            Assert.Equal(windowW * 0.5f, hub.Hub.X + hub.Hub.Width * 0.5f, precision: 1);
            Assert.Equal(windowH * 0.5f, hub.Hub.Y + hub.Hub.Height * 0.5f, precision: 1);
            Assert.Equal(expectWide, hub.IsWideShowcase);
            Assert.Equal(expectCols, hub.StatsTileColumns);
            Assert.True(hub.LeftRail.X + hub.LeftRail.Width < hub.Showcase.X);
            Assert.True(hub.Showcase.X + hub.Showcase.Width <= hub.Hub.X + hub.Hub.Width - 16f);
        }

        [Theory]
        [InlineData(1920f, 1080f, 480f)]
        [InlineData(1600f, 900f, 480f)]
        [InlineData(1366f, 768f, 460f)]
        [InlineData(1280f, 720f, 452f)]
        public void UnifiedEscHubNeverOverlapsAutoThanksPanel(float windowW, float windowH, float autoThanksW)
        {
            EscHubLayout hub = EscPanelLayout.ComputeUnifiedEscHubLayout(windowW, windowH, autoThanksVisible: true, autoThanksWidth: autoThanksW);

            // 复刻 AutoThanksMod.PositionEscPanel 的定位逻辑（左侧锚点为 LeftRail.X）
            const float atMargin = 28f;
            const float atGap = 32f;
            float minX = hub.LeftRail.X;
            float maxX = hub.LeftRail.X + hub.LeftRail.Width;
            float atX;
            if (minX - atGap - autoThanksW >= atMargin)
                atX = minX - atGap - autoThanksW;
            else if (atMargin + autoThanksW <= minX - 8f)
                atX = atMargin;
            else if (maxX + atGap + autoThanksW + atMargin <= windowW)
                atX = maxX + atGap;
            else
                atX = atMargin;

            float atRight = atX + autoThanksW;
            Assert.True(atRight < hub.Hub.X, $"AutoThanks right ({atRight}) must sit left of Hub X ({hub.Hub.X}) on {windowW}x{windowH}");
            Assert.True(hub.Hub.X + hub.Hub.Width <= windowW - 20f, $"Hub right ({hub.Hub.X + hub.Hub.Width}) exceeds viewport {windowW}");
            Assert.True(hub.Hub.Y >= 16f && hub.Hub.Y + hub.Hub.Height <= windowH - 16f);
            if (windowW <= 1280f)
            {
                Assert.False(hub.IsWideShowcase);
                Assert.Equal(3, hub.StatsTileColumns);
            }
        }

        [Theory]
        [InlineData(100f, 200f, 331f, 106f, 0.8f, 0.8f, 0.5f, 0.5f, false)]
        [InlineData(100f, 200f, 331f, 106f, 0.5f, 0.5f, 0.5f, 0.5f, true)]
        [InlineData(40f, 60f, 200f, 106f, 1.0f, 1.0f, 0.5f, 0.5f, false)]
        public void ComputePivotAdjustedPositionMatchesFairyGuiMath(
            float visualLeft,
            float visualTop,
            float w,
            float h,
            float sx,
            float sy,
            float px,
            float py,
            bool pivotAsAnchor)
        {
            EscPanelLayout.ComputePivotAdjustedPosition(visualLeft, visualTop, w, h, sx, sy, px, py, pivotAsAnchor, out float x, out float y);

            // 按 GObject.HandlePositionChanged 反推缩放后视觉左上角
            float displayX = pivotAsAnchor ? x : (x + w * px);
            float displayY = pivotAsAnchor ? y : (y + h * py);
            float actualLeft = displayX - w * px * sx;
            float actualTop = displayY - h * py * sy;

            Assert.Equal(visualLeft, actualLeft, precision: 3);
            Assert.Equal(visualTop, actualTop, precision: 3);
        }

        [Fact]
        public void ComputeDamageShareHandlesZeroAndNormalRatios()
        {
            EscPanelLayout.ComputeDamageShare(0, 0, out float r0, out int p0);
            Assert.Equal(0f, r0);
            Assert.Equal(0, p0);

            EscPanelLayout.ComputeDamageShare(10, 0, out float r1, out int p1);
            Assert.Equal(0f, r1);
            Assert.Equal(0, p1);

            EscPanelLayout.ComputeDamageShare(-5, 100, out float r2, out int p2);
            Assert.Equal(0f, r2);
            Assert.Equal(0, p2);

            EscPanelLayout.ComputeDamageShare(25, 100, out float r3, out int p3);
            Assert.Equal(0.25f, r3, precision: 4);
            Assert.Equal(25, p3);

            EscPanelLayout.ComputeDamageShare(150, 100, out float r4, out int p4);
            Assert.Equal(1f, r4);
            Assert.Equal(100, p4);
        }
    }
}
