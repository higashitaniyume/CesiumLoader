using System;

namespace StarCoinShopMod
{
    /// <summary>按钮文本水平对齐方式（脱离 FairyGUI 枚举以便单元测试）。</summary>
    public enum TextHorizontalAlign
    {
        Left = 0,
        Center = 1,
        Right = 2
    }

    /// <summary>计算得出的按钮矩形布局。</summary>
    public readonly struct ShopButtonRect
    {
        public ShopButtonRect(float x, float y, float width, float height, float cornerRadius, int fontSize)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
            CornerRadius = cornerRadius;
            FontSize = fontSize;
        }

        public float X { get; }
        public float Y { get; }
        public float Width { get; }
        public float Height { get; }
        public float CornerRadius { get; }
        public int FontSize { get; }
    }

    /// <summary>
    /// 星币商店「一键购买」按钮布局计算（纯逻辑，支持新版 StoreExchangePanel 与旧版 ProductRecommendationPanel）。
    /// </summary>
    public static class ShopButtonLayout
    {
        // 新版 StoreExchangePanel（1920×1080，顶部标签 201×70，刷新倒计时高度 61、字号 40）
        // 210×70 贴合原生 Button_ConfirmRounded (298×101) 的 3:1 比例，并与左侧页签等高（70px）
        public const float ExchangeButtonWidth = 210f;
        public const float ExchangeButtonHeight = 70f;
        public const float ExchangeCornerRadius = 14f;
        public const int ExchangeFontSize = 26;
        private const float ExchangeGapToRefreshTime = 24f;
        private const float ExchangeGapFromTabs = 16f;
        private const float ExchangeFallbackRefreshTextWidth = 340f;

        // 旧版 ProductRecommendationPanel 回退规格（同样贴合 3:1 原生按钮比例并显著放大）
        public const float LegacyButtonWidth = 168f;
        public const float LegacyButtonHeight = 56f;
        public const float LegacyCornerRadius = 12f;
        public const int LegacyFontSize = 22;
        private const float LegacyGapToTitle = 24f;
        private const float LegacyGapFromTime = 12f;

        /// <summary>计算文本在其容器中的视觉左边缘 X。</summary>
        public static float ComputeTextVisualLeft(
            float containerX,
            float containerWidth,
            float textWidth,
            float fallbackTextWidth,
            TextHorizontalAlign align)
        {
            float effectiveWidth = textWidth > 0f ? textWidth : fallbackTextWidth;
            switch (align)
            {
                case TextHorizontalAlign.Right:
                    return containerX + containerWidth - effectiveWidth;
                case TextHorizontalAlign.Center:
                    return containerX + (containerWidth - effectiveWidth) / 2f;
                default:
                    return containerX;
            }
        }

        /// <summary>
        /// 计算新版兑换商店（StoreExchangePanel）星币商店分页的一键购买按钮位置：
        /// 放置在右上角刷新倒计时（txt_RefreshTime）左侧并与其垂直居中对齐，自动避让左侧子页签（list_ShopTab）。
        /// </summary>
        public static ShopButtonRect ComputeForStoreExchange(
            bool hasRefreshTime,
            float refreshX,
            float refreshY,
            float refreshWidth,
            float refreshHeight,
            float refreshTextWidth,
            TextHorizontalAlign refreshAlign,
            bool hasVisibleTabs,
            float tabsRightEdge,
            float userOffsetX)
        {
            float baseX;
            float y;

            if (hasRefreshTime)
            {
                float timeVisualLeft = ComputeTextVisualLeft(
                    refreshX,
                    refreshWidth,
                    refreshTextWidth,
                    ExchangeFallbackRefreshTextWidth,
                    refreshAlign);
                baseX = timeVisualLeft - ExchangeButtonWidth - ExchangeGapToRefreshTime;
                y = refreshY + (refreshHeight - ExchangeButtonHeight) / 2f;
            }
            else
            {
                // 兜底：1920×1080 顶栏右侧空白区
                baseX = 1180f;
                y = 150f;
            }

            if (hasVisibleTabs)
            {
                float minX = tabsRightEdge + ExchangeGapFromTabs;
                if (baseX < minX)
                {
                    baseX = minX;
                }
            }

            return new ShopButtonRect(
                baseX + userOffsetX,
                y,
                ExchangeButtonWidth,
                ExchangeButtonHeight,
                ExchangeCornerRadius,
                ExchangeFontSize);
        }

        /// <summary>
        /// 计算旧版推荐商城（ProductRecommendationPanel）的一键购买按钮位置。
        /// </summary>
        public static ShopButtonRect ComputeForProductRecommendation(
            bool hasTitle,
            float titleX,
            float titleY,
            float titleWidth,
            float titleHeight,
            float titleTextWidth,
            TextHorizontalAlign titleAlign,
            bool hasTime,
            float timeX,
            float timeTextWidth,
            float userOffsetX)
        {
            float titleVisualLeft = hasTitle
                ? ComputeTextVisualLeft(titleX, titleWidth, titleTextWidth, 160f, titleAlign)
                : 520f;

            float baseX = titleVisualLeft - LegacyButtonWidth - LegacyGapToTitle;
            float y = hasTitle ? titleY + (titleHeight - LegacyButtonHeight) / 2f : 8f;

            if (hasTime)
            {
                float timeRight = timeX + (timeTextWidth > 0f ? timeTextWidth : 200f) + LegacyGapFromTime;
                if (baseX < timeRight)
                {
                    baseX = timeRight;
                }
            }

            return new ShopButtonRect(
                baseX + userOffsetX,
                y,
                LegacyButtonWidth,
                LegacyButtonHeight,
                LegacyCornerRadius,
                LegacyFontSize);
        }
    }
}
