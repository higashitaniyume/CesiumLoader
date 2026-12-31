using Xunit;

namespace CombatOddsMod.Tests
{
    public class PlayerSideHudStyleTests
    {
        [Fact]
        public void FormatCompact_MatchesCooldownRulesWithoutPrefix()
        {
            Assert.Equal("0/3", SkillCooldownText.FormatCompact(0, 3));
            Assert.Equal("2/3", SkillCooldownText.FormatCompact(2, 3));
            Assert.Equal("3/3", SkillCooldownText.FormatCompact(3, 2));
            Assert.Equal("0/3", SkillCooldownText.FormatCompact(-1, 3));
        }

        [Fact]
        public void ClassifyCooldown_DistinguishesReadyAlmostReadyAndCooling()
        {
            Assert.Equal(CooldownVisualState.Ready, PlayerSideHudStyle.ClassifyCooldown(0));
            Assert.Equal(CooldownVisualState.Ready, PlayerSideHudStyle.ClassifyCooldown(-1));
            Assert.Equal(CooldownVisualState.AlmostReady, PlayerSideHudStyle.ClassifyCooldown(1));
            Assert.Equal(CooldownVisualState.Cooling, PlayerSideHudStyle.ClassifyCooldown(2));
            Assert.Equal(CooldownVisualState.Cooling, PlayerSideHudStyle.ClassifyCooldown(5));
        }

        [Fact]
        public void ComputeCooldownProgress_ReflectsRemainingFraction()
        {
            Assert.Equal(1f, PlayerSideHudStyle.ComputeCooldownProgress(0, 3), 3);
            Assert.Equal(1f, PlayerSideHudStyle.ComputeCooldownProgress(-1, 3), 3);
            Assert.Equal(2f / 3f, PlayerSideHudStyle.ComputeCooldownProgress(1, 3), 3);
            Assert.Equal(1f / 3f, PlayerSideHudStyle.ComputeCooldownProgress(2, 3), 3);
            Assert.Equal(0f, PlayerSideHudStyle.ComputeCooldownProgress(3, 3), 3);
            Assert.Equal(0f, PlayerSideHudStyle.ComputeCooldownProgress(4, 3), 3);
        }

        [Fact]
        public void GetCooldownChipPalette_UsesDistinctColorsPerState()
        {
            var ready = PlayerSideHudStyle.GetCooldownChipPalette(CooldownVisualState.Ready);
            var almost = PlayerSideHudStyle.GetCooldownChipPalette(CooldownVisualState.AlmostReady);
            var cooling = PlayerSideHudStyle.GetCooldownChipPalette(CooldownVisualState.Cooling);

            // 就绪：绿主导
            Assert.True(ready.AccentBar.G > ready.AccentBar.R);
            Assert.True(ready.PrimaryText.G > ready.PrimaryText.R);
            Assert.True(ready.IconTint.G > ready.IconTint.R);

            // 剩 1 回合：琥珀金主导
            Assert.True(almost.AccentBar.R > almost.AccentBar.B);
            Assert.True(almost.AccentBar.G > almost.AccentBar.B);
            Assert.True(almost.PrimaryText.R > almost.PrimaryText.B);

            // 冷却中：珊瑚红主导
            Assert.True(cooling.AccentBar.R > cooling.AccentBar.G);
            Assert.True(cooling.AccentBar.R > cooling.AccentBar.B);
            Assert.True(cooling.PrimaryText.R > cooling.PrimaryText.G);

            Assert.NotEqual(ready.AccentBar, almost.AccentBar);
            Assert.NotEqual(ready.AccentBar, cooling.AccentBar);
            Assert.NotEqual(almost.AccentBar, cooling.AccentBar);
        }

        [Fact]
        public void GetHandChipPalette_UsesSlotAccentAndHighlightsEmpty()
        {
            var slot0 = PlayerSideHudStyle.GetHandChipPalette(4, 0);
            var slot2 = PlayerSideHudStyle.GetHandChipPalette(4, 2);
            var empty = PlayerSideHudStyle.GetHandChipPalette(0, 2);

            Assert.NotEqual(slot0.AccentBar, slot2.AccentBar);
            Assert.NotEqual(slot2.AccentBar, empty.AccentBar);
            Assert.Equal(PlayerSideHudStyle.TextColorWhite, slot0.PrimaryText);
            Assert.Equal(PlayerSideHudStyle.TextColorWhite, empty.PrimaryText);
        }

        [Fact]
        public void ComputeSubRowLayout_SitsBelowCoinBarWithGapAndClearsNextSlotAndHandViewer()
        {
            // 来自实机 Com_PlayerInfo (290×118, 槽位纵距 141px):
            // com_Head 右缘 137，星币主条 n82/n83 下缘 107，下一槽位 com_Head 顶缘 139，HandViewerMod 箭头在 x=321
            float startX = PlayerSideHudStyle.ResolveStartX(137f);
            float topY = PlayerSideHudStyle.ResolveSubRowTopY(107f);

            var hand = PlayerSideHudStyle.ComputeHandChipLayout(startX, topY, "6");
            var cd = PlayerSideHudStyle.ComputeCooldownChipLayout(startX, topY, hasVisibleHand: true, handRightX: hand.Right, text: "2/3");

            // 左侧手牌微标停靠在头像右缘 x=136，右侧 CD 充能微标紧挨其右 6px
            Assert.Equal(136f, hand.Left, 1);
            Assert.Equal(hand.Right + PlayerSideHudStyle.PillGapX, cd.Left, 1);

            // 垂直区间 y=109..136：位于星币主条 (y<=107) 下方，且留出空间不侵占下一槽位头像 (y>=139)
            Assert.Equal(109f, hand.Top, 1);
            Assert.Equal(136f, hand.Bottom, 1);
            Assert.True(hand.Top > 107f);
            Assert.True(hand.Bottom < 139f);
            Assert.Equal(hand.Top, cd.Top, 1);
            Assert.Equal(hand.Bottom, cd.Bottom, 1);

            // 水平右缘严格在 HandViewerMod 箭头 (x=321) 之前
            Assert.True(cd.Right <= PlayerSideHudStyle.SubRowMaxRightX);
            Assert.True(cd.Right < 315f);
        }

        [Fact]
        public void ComputeSubRowLayout_FitsWideReadoutsAndAlignsCdLeftWhenHandHidden()
        {
            float startX = PlayerSideHudStyle.ResolveStartX(137f);
            float topY = PlayerSideHudStyle.ResolveSubRowTopY(107f);

            var hand = PlayerSideHudStyle.ComputeHandChipLayout(startX, topY, "100");
            var cd = PlayerSideHudStyle.ComputeCooldownChipLayout(startX, topY, hasVisibleHand: true, handRightX: hand.Right, text: "10/10");
            Assert.True(cd.Right <= PlayerSideHudStyle.SubRowMaxRightX);
            Assert.True(cd.Right < 315f);

            var soloCd = PlayerSideHudStyle.ComputeCooldownChipLayout(startX, topY, hasVisibleHand: false, handRightX: 0f, text: "0/3");
            Assert.Equal(136f, soloCd.Left, 1);
        }

        [Fact]
        public void ComputeSubRowLayout_ClearsPinnedRelicsAboveNextSlot()
        {
            // 槽位 N 的副栏下缘 y=136，在槽位 N+1 的本地坐标系中为 136 - 141 = -5。
            // PinnedRelicsMod 默认 iconSize=28、offsetY=-1、昵称条顶缘 y=25 -> 上缘 = 25 - 28 - 1 = -4，留有 1px 间隙。
            float bottomInNextSlot = PlayerSideHudStyle.SubRowTopY + PlayerSideHudStyle.SubRowHeight - 141f;
            float pinnedTopInNextSlot = 25f - 28f - 1f;
            Assert.True(pinnedTopInNextSlot > bottomInNextSlot);
        }

        [Fact]
        public void ResolveChipsRowTopY_PlacesAllFourSlotsWithoutOverlap()
        {
            float s1Top = PlayerSideHudStyle.ResolveChipsRowTopY(1, 25f, 107f);
            float s2Top = PlayerSideHudStyle.ResolveChipsRowTopY(2, 25f, 107f);
            float s3Top = PlayerSideHudStyle.ResolveChipsRowTopY(3, 25f, 107f);
            float s4Top = PlayerSideHudStyle.ResolveChipsRowTopY(4, 25f, 107f);
            float h = PlayerSideHudStyle.SubRowHeight;

            // 上槽星币条下缘在当前槽为 107 - 141 = -34；下槽昵称条上缘在当前槽为 141 + 25 = 166
            Assert.Equal(-32f, s1Top, 1);
            Assert.Equal(-3f, s2Top, 1);
            Assert.Equal(109f, s3Top, 1);
            Assert.Equal(138f, s4Top, 1);

            Assert.True(s1Top > -34f);
            Assert.True(s1Top + h < s2Top);
            Assert.True(s2Top + h <= 25f);
            Assert.True(s3Top > 107f);
            Assert.True(s3Top + h < s4Top);
            Assert.True(s4Top + h < 166f);

            Assert.Equal(1, PlayerSideHudStyle.ClassifyRowSlot(s1Top + h * 0.5f, 25f, 107f));
            Assert.Equal(2, PlayerSideHudStyle.ClassifyRowSlot(s2Top + h * 0.5f, 25f, 107f));
            Assert.Equal(3, PlayerSideHudStyle.ClassifyRowSlot(s3Top + h * 0.5f, 25f, 107f));
            Assert.Equal(4, PlayerSideHudStyle.ClassifyRowSlot(s4Top + h * 0.5f, 25f, 107f));
        }

        [Fact]
        public void ResolveEffectiveChipsSlot_KeepsInnerRowsWhenCollidingWithRelics()
        {
            Assert.Equal(3, PlayerSideHudStyle.NormalizePosition(0));
            Assert.Equal(3, PlayerSideHudStyle.NormalizePosition(5));
            Assert.Equal(2, PlayerSideHudStyle.ResolveEffectiveChipsSlot(1, visibleRelicsSlot: 1));
            Assert.Equal(1, PlayerSideHudStyle.ResolveEffectiveChipsSlot(1, visibleRelicsSlot: 2));
            Assert.Equal(2, PlayerSideHudStyle.ResolveEffectiveChipsSlot(2, visibleRelicsSlot: 2));
            Assert.Equal(3, PlayerSideHudStyle.ResolveEffectiveChipsSlot(3, visibleRelicsSlot: 3));
            Assert.Equal(3, PlayerSideHudStyle.ResolveEffectiveChipsSlot(4, visibleRelicsSlot: 4));
            Assert.Equal(4, PlayerSideHudStyle.ResolveEffectiveChipsSlot(4, visibleRelicsSlot: 3));
            Assert.Equal(1, PlayerSideHudStyle.ResolveEffectiveChipsSlot(1, visibleRelicsSlot: 0));
            Assert.Equal(4, PlayerSideHudStyle.ResolveEffectiveChipsSlot(4, visibleRelicsSlot: 0));
        }

        [Fact]
        public void PillTextStyle_UsesPureWhiteWithoutOutline()
        {
            var white = new HudRgba(0xFF, 0xFF, 0xFF, 0xFF);
            Assert.Equal(white, PlayerSideHudStyle.TextColorWhite);
            Assert.Equal(0f, PlayerSideHudStyle.TextOutlineWidth, 3);
            Assert.True(PlayerSideHudStyle.IsTmpFont("SHOWG_TMP"));
            Assert.False(PlayerSideHudStyle.IsTmpFont("SIMHEI"));

            var palettes = new[]
            {
                PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.Ready),
                PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.AlmostReady),
                PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.Cooling),
                PlayerSideHudStyle.GetHandCountPalette(5),
                PlayerSideHudStyle.GetHandCountPalette(0),
            };
            foreach (var p in palettes)
            {
                Assert.Equal(white, p.TextColor);
            }
        }
    }
}
