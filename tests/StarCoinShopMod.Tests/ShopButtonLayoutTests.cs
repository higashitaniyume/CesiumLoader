using Xunit;

namespace StarCoinShopMod.Tests
{
    public class ShopButtonLayoutTests
    {
        [Fact]
        public void ComputeForStoreExchange_PlacesLargeButtonLeftOfRightAlignedRefreshTime()
        {
            // 来自实机 StoreExchange_fui 的真实坐标：txt_RefreshTime 在 (1233, 148) 尺寸 552×61，右对齐
            var rect = ShopButtonLayout.ComputeForStoreExchange(
                hasRefreshTime: true,
                refreshX: 1233f,
                refreshY: 148f,
                refreshWidth: 552f,
                refreshHeight: 61f,
                refreshTextWidth: 380f,
                refreshAlign: TextHorizontalAlign.Right,
                hasVisibleTabs: false,
                tabsRightEdge: 0f,
                userOffsetX: 0f);

            // visualLeft = 1233 + 552 - 380 = 1405; buttonX = 1405 - 210 - 24 = 1171
            Assert.Equal(ShopButtonLayout.ExchangeButtonWidth, rect.Width);
            Assert.Equal(ShopButtonLayout.ExchangeButtonHeight, rect.Height);
            Assert.Equal(210f, rect.Width);
            Assert.Equal(70f, rect.Height);
            Assert.Equal(1171f, rect.X, 1);
            Assert.Equal(143.5f, rect.Y, 1);
            // 底部必须在分隔线 y=218 之上
            Assert.True(rect.Y + rect.Height < 218f);
        }

        [Fact]
        public void ComputeForStoreExchange_AvoidsVisibleShopTabsAndAppliesUserOffset()
        {
            var rect = ShopButtonLayout.ComputeForStoreExchange(
                hasRefreshTime: true,
                refreshX: 1233f,
                refreshY: 148f,
                refreshWidth: 552f,
                refreshHeight: 61f,
                refreshTextWidth: 520f,
                refreshAlign: TextHorizontalAlign.Right,
                hasVisibleTabs: true,
                tabsRightEdge: 1100f,
                userOffsetX: -20f);

            // 未避让时 baseX = (1233 + 552 - 520) - 210 - 24 = 1031 < 1100 + 16 = 1116 -> 避让到 1116，再叠加 userOffsetX (-20) = 1096
            Assert.Equal(1096f, rect.X, 1);
        }

        [Fact]
        public void ComputeForStoreExchange_FallbackWhenRefreshTimeMissing()
        {
            var rect = ShopButtonLayout.ComputeForStoreExchange(
                hasRefreshTime: false,
                refreshX: 0f,
                refreshY: 0f,
                refreshWidth: 0f,
                refreshHeight: 0f,
                refreshTextWidth: 0f,
                refreshAlign: TextHorizontalAlign.Right,
                hasVisibleTabs: false,
                tabsRightEdge: 0f,
                userOffsetX: 15f);

            Assert.Equal(1195f, rect.X, 1);
            Assert.Equal(150f, rect.Y, 1);
        }

        [Fact]
        public void ComputeForProductRecommendation_EnlargedButtonRespectsTimeRightEdge()
        {
            var rect = ShopButtonLayout.ComputeForProductRecommendation(
                hasTitle: true,
                titleX: 400f,
                titleY: 10f,
                titleWidth: 200f,
                titleHeight: 40f,
                titleTextWidth: 120f,
                titleAlign: TextHorizontalAlign.Left,
                hasTime: true,
                timeX: 20f,
                timeTextWidth: 230f,
                userOffsetX: 0f);

            Assert.Equal(168f, rect.Width);
            Assert.Equal(56f, rect.Height);
            // titleVisualLeft=400 -> baseX = 400 - 168 - 24 = 208 < timeRight (20 + 230 + 12 = 262) -> clamp to 262
            Assert.Equal(262f, rect.X, 1);
            Assert.Equal(2f, rect.Y, 1);
        }
    }
}
