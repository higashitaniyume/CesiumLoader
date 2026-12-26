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
        public void GetCooldownPalette_UsesDistinctColorsPerState()
        {
            var ready = PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.Ready);
            var almost = PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.AlmostReady);
            var cooling = PlayerSideHudStyle.GetCooldownPalette(CooldownVisualState.Cooling);

            // 技能已就绪为绿色主导（底色与图标）
            Assert.True(ready.FillTint.G > ready.FillTint.R);
            Assert.True(ready.IconTint.G > ready.IconTint.R);

            // 剩 1 回合为琥珀金（红绿高、蓝低）
            Assert.True(almost.FillTint.R > almost.FillTint.B);
            Assert.True(almost.FillTint.G > almost.FillTint.B);

            // 冷却中为珊瑚红（红高于绿蓝）
            Assert.True(cooling.FillTint.R > cooling.FillTint.G);
            Assert.True(cooling.FillTint.R > cooling.FillTint.B);

            Assert.NotEqual(ready.FillTint, almost.FillTint);
            Assert.NotEqual(ready.FillTint, cooling.FillTint);
            Assert.NotEqual(almost.FillTint, cooling.FillTint);
        }

        [Fact]
        public void GetHandCountPalette_DifferentiatesEmptyAndNonEmpty()
        {
            var normal = PlayerSideHudStyle.GetHandCountPalette(3);
            var empty = PlayerSideHudStyle.GetHandCountPalette(0);

            Assert.NotEqual(normal.FillTint, empty.FillTint);
            Assert.Equal(PlayerSideHudStyle.TextColorWhite, normal.TextColor);
            Assert.Equal(PlayerSideHudStyle.TextColorWhite, empty.TextColor);
        }

        [Fact]
        public void ComputeHeaderRowLayout_SitsBesideAvatarAboveNameBarAndClearsHandViewerMod()
        {
            // 来自实机 Com_PlayerInfo (290×118): com_Head 右缘 137，名字黑底上缘 25，HandViewerMod 箭头在 x=321
            float startX = PlayerSideHudStyle.ResolveStartX(137f);
            float topY = PlayerSideHudStyle.ResolveTopY(25f);

            var cd = PlayerSideHudStyle.ComputeCooldownLayout(startX, topY, "0/3");
            var hand = PlayerSideHudStyle.ComputeHandLayout(startX, topY, hasVisibleCd: true, cdRightX: cd.Right, text: "6");

            // 起点在头像右侧 x=136
            Assert.Equal(136f, cd.Left, 1);
            // 手牌胶囊紧挨在 CD 胶囊右侧 6px
            Assert.Equal(cd.Right + PlayerSideHudStyle.PillGapX, hand.Left, 1);
            // 两者整体右缘必须严格在 HandViewerMod 箭头 (x=321) 之前，留出充裕间距
            Assert.True(hand.Right < 310f);
            // 垂直区间 y=-6..+26：不碰上方槽位筹码栏 (y<=-10)，也不压到昵称文字
            Assert.Equal(-6f, cd.Top, 1);
            Assert.Equal(26f, cd.Bottom, 1);
            Assert.Equal(cd.Top, hand.Top, 1);
        }

        [Fact]
        public void ComputeHandLayout_AlignsLeftWhenCooldownHidden()
        {
            var hand = PlayerSideHudStyle.ComputeHandLayout(136f, -6f, hasVisibleCd: false, cdRightX: 0f, text: "6");
            Assert.Equal(136f, hand.Left, 1);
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

        [Fact]
        public void WideReadouts_StillClearHandViewerModArrow()
        {
            var cd = PlayerSideHudStyle.ComputeCooldownLayout(136f, -6f, "10/10");
            var hand = PlayerSideHudStyle.ComputeHandLayout(136f, -6f, hasVisibleCd: true, cdRightX: cd.Right, text: "12");
            Assert.True(hand.Right < 315f);
        }
    }
}
