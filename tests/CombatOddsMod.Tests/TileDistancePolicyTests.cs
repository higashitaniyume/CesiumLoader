using Xunit;

namespace CombatOddsMod.Tests
{
    public class TileDistancePolicyTests
    {
        [Fact]
        public void ConfigDefaultsDisableTileDistanceWithF6()
        {
            var cfg = new CombatOddsConfig();
            Assert.False(cfg.AlwaysShowTileDistance);
            Assert.Equal("F6", cfg.ToggleTileDistanceKey);
        }

        [Theory]
        [InlineData(null, "F6")]
        [InlineData("", "None")]
        [InlineData("   ", "None")]
        [InlineData("none", "None")]
        [InlineData("None", "None")]
        [InlineData("`", "BackQuote")]
        [InlineData("~", "BackQuote")]
        [InlineData("·", "BackQuote")]
        [InlineData("esc", "Escape")]
        [InlineData("空格", "Space")]
        [InlineData(" F7 ", "F7")]
        [InlineData("G", "G")]
        public void NormalizeToggleKeyHandlesDefaultsDisabledAndAliases(string raw, string expected)
        {
            Assert.Equal(expected, TileDistancePolicy.NormalizeToggleKey(raw));
        }

        [Fact]
        public void MixLandStateProducesOrderIndependentCombinedHash()
        {
            ulong ab = TileDistancePolicy.MixLandState(1, false) ^ TileDistancePolicy.MixLandState(2, true);
            ulong ba = TileDistancePolicy.MixLandState(2, true) ^ TileDistancePolicy.MixLandState(1, false);
            ulong changed = TileDistancePolicy.MixLandState(1, true) ^ TileDistancePolicy.MixLandState(2, true);

            Assert.Equal(ab, ba);
            Assert.NotEqual(ab, changed);
        }

        [Fact]
        public void NeedsRecomputeTriggersOnlyWhenRelevantStateChanges()
        {
            var dictA = new object();
            var dictB = new object();

            Assert.True(TileDistancePolicy.NeedsRecompute(
                false, dictA, 10, 1, 100UL, true, dictA, 10, 1, 100UL, true));
            Assert.False(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, true, dictA, 10, 1, 100UL, true));
            Assert.True(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, true, dictB, 10, 1, 100UL, true));
            Assert.True(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, true, dictA, 11, 1, 100UL, true));
            Assert.True(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, true, dictA, 10, 2, 100UL, true));
            Assert.True(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, true, dictA, 10, 1, 101UL, true));
            Assert.True(TileDistancePolicy.NeedsRecompute(
                true, dictA, 10, 1, 100UL, false, dictA, 10, 1, 100UL, true));
        }

        [Fact]
        public void ShouldDisplayStepHidesZeroOnSelfByDefault()
        {
            Assert.False(TileDistancePolicy.ShouldDisplayStep(landId: 7, selfLandId: 7, steps: 0));
            Assert.True(TileDistancePolicy.ShouldDisplayStep(landId: 7, selfLandId: 7, steps: 0, hideZeroOnSelf: false));
            Assert.True(TileDistancePolicy.ShouldDisplayStep(landId: 8, selfLandId: 7, steps: 0));
            Assert.True(TileDistancePolicy.ShouldDisplayStep(landId: 8, selfLandId: 7, steps: 3));
            Assert.True(TileDistancePolicy.ShouldDisplayStep(landId: 9, selfLandId: 7, steps: -1));
        }

        [Theory]
        [InlineData(-1, "—")]
        [InlineData(0, "0")]
        [InlineData(5, "5")]
        [InlineData(12, "12")]
        public void FormatStepTextMatchesNativeBehavior(int steps, string expected)
        {
            Assert.Equal(expected, TileDistancePolicy.FormatStepText(steps));
        }

        [Fact]
        public void IsWithinViewportChecksBoundsAndDepth()
        {
            Assert.True(TileDistancePolicy.IsWithinViewport(0f, 0f, 1f, 1920f, 1080f));
            Assert.True(TileDistancePolicy.IsWithinViewport(1920f, 1080f, 5f, 1920f, 1080f));
            Assert.False(TileDistancePolicy.IsWithinViewport(500f, 500f, 0f, 1920f, 1080f));
            Assert.False(TileDistancePolicy.IsWithinViewport(-1f, 500f, 5f, 1920f, 1080f));
            Assert.False(TileDistancePolicy.IsWithinViewport(500f, 1081f, 5f, 1920f, 1080f));
        }

        [Fact]
        public void YieldAndToggleHelpersReturnExpectedValues()
        {
            Assert.True(TileDistancePolicy.ShouldYieldToNative(true, true));
            Assert.False(TileDistancePolicy.ShouldYieldToNative(true, false));
            Assert.False(TileDistancePolicy.ShouldYieldToNative(false, true));
            Assert.False(TileDistancePolicy.NextToggleState(true));
            Assert.True(TileDistancePolicy.NextToggleState(false));
            Assert.Equal("地块距离常显：开", TileDistancePolicy.ToggleNoticeText(true));
            Assert.Equal("地块距离常显：关", TileDistancePolicy.ToggleNoticeText(false));
        }
    }
}
