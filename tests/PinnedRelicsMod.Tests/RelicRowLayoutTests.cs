using PinnedRelicsMod;
using Xunit;

namespace PinnedRelicsMod.Tests
{
    public sealed class RelicRowLayoutTests
    {
        [Fact]
        public void ParsePosition_NormalizesValidAndInvalidValues()
        {
            Assert.Equal(1, RelicRowLayout.ParsePosition(1));
            Assert.Equal(2, RelicRowLayout.ParsePosition(2));
            Assert.Equal(3, RelicRowLayout.ParsePosition(3));
            Assert.Equal(4, RelicRowLayout.ParsePosition(4));
            Assert.Equal(2, RelicRowLayout.ParsePosition(0));
            Assert.Equal(2, RelicRowLayout.ParsePosition(5));
            Assert.Equal(2, RelicRowLayout.ParsePosition(double.NaN));
            Assert.Equal(2, RelicRowLayout.ParsePosition(double.PositiveInfinity));
        }

        [Fact]
        public void ResolveRowTopY_PlacesAllFourSlotsInsideBounds()
        {
            float size = 28f;
            float r1 = RelicRowLayout.ResolveRowTopY(1, 25f, 107f, size, -1f);
            float r2 = RelicRowLayout.ResolveRowTopY(2, 25f, 107f, size, -1f);
            float r3 = RelicRowLayout.ResolveRowTopY(3, 25f, 107f, size, -1f);
            float r4 = RelicRowLayout.ResolveRowTopY(4, 25f, 107f, size, -1f);

            // 1: [-33..-5] 避开上槽星币条(-34)与槽 2(-3..24)
            Assert.Equal(-33f, r1, 1);
            Assert.True(r1 > -34f);
            Assert.True(r1 + size <= -5f);

            // 2: [-4..24] 与旧版 1.4.0 完全一致
            Assert.Equal(-4f, r2, 1);
            Assert.Equal(24f, r2 + size, 1);

            // 3: [109..137] 与星币条(107)留 2px 缝
            Assert.Equal(109f, r3, 1);
            Assert.True(r3 > 107f);

            // 4: [137..165] 避开槽 3 微标底(136)与下槽昵称条(166)
            Assert.Equal(137f, r4, 1);
            Assert.True(r4 > 136f);
            Assert.True(r4 + size < 166f);

            Assert.Equal(1, RelicRowLayout.ClassifyRowSlot(r1 + size * 0.5f, 25f, 107f));
            Assert.Equal(2, RelicRowLayout.ClassifyRowSlot(r2 + size * 0.5f, 25f, 107f));
            Assert.Equal(3, RelicRowLayout.ClassifyRowSlot(r3 + size * 0.5f, 25f, 107f));
            Assert.Equal(4, RelicRowLayout.ClassifyRowSlot(r4 + size * 0.5f, 25f, 107f));
        }

        [Fact]
        public void CollisionMatrix_ConvergesToChipsInnerAndRelicsOuterWithoutPingPong()
        {
            for (int chipsCfg = 1; chipsCfg <= 4; chipsCfg++)
            {
                for (int relicsCfg = 1; relicsCfg <= 4; relicsCfg++)
                {
                    int chips = chipsCfg;
                    int relics = relicsCfg;

                    // 模拟 4 轮交替刷新，必须收敛到稳定且不重叠的槽位
                    for (int step = 0; step < 4; step++)
                    {
                        chips = ResolveChips(chipsCfg, relics);
                        relics = RelicRowLayout.ResolveEffectiveSlot(relicsCfg, chips);
                    }

                    Assert.NotEqual(chips, relics);
                    Assert.Equal(chips, ResolveChips(chipsCfg, relics));
                    Assert.Equal(relics, RelicRowLayout.ResolveEffectiveSlot(relicsCfg, chips));

                    if (chipsCfg == relicsCfg)
                    {
                        if (chipsCfg <= 2)
                        {
                            Assert.Equal(2, chips);
                            Assert.Equal(1, relics);
                        }
                        else
                        {
                            Assert.Equal(3, chips);
                            Assert.Equal(4, relics);
                        }
                    }
                    else
                    {
                        Assert.Equal(chipsCfg, chips);
                        Assert.Equal(relicsCfg, relics);
                    }
                }
            }
        }

        [Fact]
        public void ResolveEffectiveIconSize_CapsOnlyWhenSharingSideOrUsingOuterRow()
        {
            Assert.Equal(40f, RelicRowLayout.ResolveEffectiveIconSize(40f, 2, hasSameSideChips: false));
            Assert.Equal(28f, RelicRowLayout.ResolveEffectiveIconSize(40f, 2, hasSameSideChips: true));
            Assert.Equal(28f, RelicRowLayout.ResolveEffectiveIconSize(40f, 1, hasSameSideChips: false));
            Assert.Equal(28f, RelicRowLayout.ResolveEffectiveIconSize(40f, 4, hasSameSideChips: false));
            Assert.Equal(22f, RelicRowLayout.ResolveEffectiveIconSize(22f, 1, hasSameSideChips: true));
        }

        private static int ResolveChips(int configuredSlot, int visibleRelicsSlot)
        {
            if (configuredSlot == 1 && visibleRelicsSlot == 1) return 2;
            if (configuredSlot == 4 && visibleRelicsSlot == 4) return 3;
            return configuredSlot;
        }
    }
}
