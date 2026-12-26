using System;

namespace CombatOddsMod
{
    /// <summary>主动技能冷却视觉档位：用于驱动原生胶囊底色、时钟图标与数字着色。</summary>
    internal enum CooldownVisualState
    {
        /// <summary>技能已就绪（剩余 0 回合）— 翡翠绿高亮。</summary>
        Ready = 0,
        /// <summary>下回合就绪（剩余 1 回合）— 琥珀金提示。</summary>
        AlmostReady = 1,
        /// <summary>冷却中（剩余 2 回合及以上）— 柔和珊瑚红。</summary>
        Cooling = 2
    }

    /// <summary>RGBA 32 位颜色快照（纯数据，不依赖 UnityEngine 以便离线单测）。</summary>
    internal readonly struct HudRgba
    {
        public HudRgba(byte r, byte g, byte b, byte a = 255)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public byte R { get; }
        public byte G { get; }
        public byte B { get; }
        public byte A { get; }
    }

    /// <summary>单个侧边胶囊的完整配色方案（胶囊灰底染色 + 图标着色 + 数字颜色）。</summary>
    internal readonly struct SideBadgePalette
    {
        public SideBadgePalette(HudRgba fillTint, HudRgba fallbackBg, HudRgba fallbackBorder, HudRgba iconTint, HudRgba textColor)
        {
            FillTint = fillTint;
            FallbackBg = fallbackBg;
            FallbackBorder = fallbackBorder;
            IconTint = iconTint;
            TextColor = textColor;
        }

        /// <summary>叠加在游戏原生灰底贴图（#686868）上的乘法染色。</summary>
        public HudRgba FillTint { get; }
        /// <summary>回退自绘时的深色底。</summary>
        public HudRgba FallbackBg { get; }
        /// <summary>回退自绘时的描边色。</summary>
        public HudRgba FallbackBorder { get; }
        /// <summary>图标染色（全彩卡牌图标使用纯白不偏色）。</summary>
        public HudRgba IconTint { get; }
        /// <summary>数字文本颜色。</summary>
        public HudRgba TextColor { get; }
    }

    /// <summary>侧边胶囊布局坐标（UICom_PlayerInfo 本地坐标系）。</summary>
    internal readonly struct SideBadgeLayout
    {
        public SideBadgeLayout(float centerX, float centerY, float nativeWidth, float nativeHeight, float scale)
        {
            CenterX = centerX;
            CenterY = centerY;
            NativeWidth = nativeWidth;
            NativeHeight = nativeHeight;
            Scale = scale;
        }

        public float CenterX { get; }
        public float CenterY { get; }
        public float NativeWidth { get; }
        public float NativeHeight { get; }
        public float Scale { get; }
        public float VisualWidth => NativeWidth * Scale;
        public float VisualHeight => NativeHeight * Scale;
        public float Left => CenterX - VisualWidth * 0.5f;
        public float Right => CenterX + VisualWidth * 0.5f;
        public float Top => CenterY - VisualHeight * 0.5f;
        public float Bottom => CenterY + VisualHeight * 0.5f;
    }

    /// <summary>
    /// 左上角玩家头像卡片（UICom_PlayerInfo）顶部侧边的 CD / 手牌原生胶囊样式与坐标计算（纯逻辑）。
    ///
    /// 实机像素基线（Common_Internal/Com_PlayerInfo，290×118，相邻玩家纵距 141px）：
    ///   - 左侧头像 com_Head: (2, -2) 尺寸 135×118 -> 右边缘 x=137
    ///   - 昵称黑底 n79: (83, 25) 尺寸 240×40 -> 上边缘 y=25
    ///   - 底部状态灰底 n82/n83: (-5, 57) 尺寸 313×50 -> 右边缘 x=308
    ///   - HandViewerMod 箭头在 x=321..380、牌面在 x>=384；上方玩家 PinnedRelicsMod 止于本槽 y=-10
    ///   - 因此将 CD 与手牌两个原生胶囊（50px 高 × 0.64 缩放 = 32px 视觉高）横向并排停靠在
    ///     头像右上侧、昵称条正上方（x=136..298, y=-6..+26）：完全落在卡片宽度内，零遮挡看牌 Mod、头像与昵称。
    /// </summary>
    internal static class PlayerSideHudStyle
    {
        public const float NativeHeight = 50f;
        public const float PillScale = 0.64f;
        public const float VisualHeight = NativeHeight * PillScale; // 32.0

        public const float CdBaseNativeWidth = 132f;   // 视觉宽 84.5px（如 0/3）
        public const float CdWideNativeWidth = 148f;   // 视觉宽 94.7px（如 10/10）
        public const float HandBaseNativeWidth = 112f; // 视觉宽 71.7px（如 6、12）
        public const float HandWideNativeWidth = 128f; // 视觉宽 81.9px（3 位及以上）

        public const float RowStartX = 136f;
        public const float RowTopY = -6f;
        public const float PillGapX = 6f;

        /// <summary>HUD 侧边胶囊（手牌数量 / 技能 CD）与怪物击杀星币胶囊统一使用纯白无描边字体。</summary>
        public static readonly HudRgba TextColorWhite = new HudRgba(0xFF, 0xFF, 0xFF, 0xFF);
        public const float TextOutlineWidth = 0f;

        public static bool IsTmpFont(string fontName)
        {
            return !string.IsNullOrEmpty(fontName)
                && fontName.IndexOf("_TMP", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static CooldownVisualState ClassifyCooldown(int remaining)
        {
            if (remaining <= 0) return CooldownVisualState.Ready;
            if (remaining == 1) return CooldownVisualState.AlmostReady;
            return CooldownVisualState.Cooling;
        }

        public static SideBadgePalette GetCooldownPalette(CooldownVisualState state)
        {
            switch (state)
            {
                case CooldownVisualState.Ready:
                    // 技能已就绪：翡翠绿底 + 纯白无描边数字
                    return new SideBadgePalette(
                        fillTint: new HudRgba(0x46, 0xFF, 0x7A, 0xFF),
                        fallbackBg: new HudRgba(0x19, 0x52, 0x2C, 0xEE),
                        fallbackBorder: new HudRgba(0x52, 0xEB, 0x7E, 0xFF),
                        iconTint: new HudRgba(0x8A, 0xFF, 0xA8, 0xFF),
                        textColor: TextColorWhite);

                case CooldownVisualState.AlmostReady:
                    // 剩余 1 回合：琥珀金底 + 纯白无描边数字
                    return new SideBadgePalette(
                        fillTint: new HudRgba(0xFF, 0xB8, 0x38, 0xFF),
                        fallbackBg: new HudRgba(0x54, 0x3C, 0x14, 0xEE),
                        fallbackBorder: new HudRgba(0xFF, 0xC6, 0x4A, 0xFF),
                        iconTint: new HudRgba(0xFF, 0xE2, 0x70, 0xFF),
                        textColor: TextColorWhite);

                default:
                    // 冷却中（>= 2 回合）：珊瑚红底 + 纯白无描边数字
                    return new SideBadgePalette(
                        fillTint: new HudRgba(0xE8, 0x60, 0x5C, 0xFF),
                        fallbackBg: new HudRgba(0x4E, 0x20, 0x22, 0xEE),
                        fallbackBorder: new HudRgba(0xEE, 0x6C, 0x66, 0xFF),
                        iconTint: new HudRgba(0xFF, 0xB8, 0xB2, 0xFF),
                        textColor: TextColorWhite);
            }
        }

        public static SideBadgePalette GetHandCountPalette(int count)
        {
            if (count <= 0)
            {
                // 空手牌：暖橙珊瑚底 + 纯白无描边数字
                return new SideBadgePalette(
                    fillTint: new HudRgba(0xEA, 0x86, 0x64, 0xFF),
                    fallbackBg: new HudRgba(0x4D, 0x2B, 0x1F, 0xEE),
                    fallbackBorder: new HudRgba(0xF2, 0x8E, 0x62, 0xFF),
                    iconTint: new HudRgba(0xFF, 0xFF, 0xFF, 0xFF),
                    textColor: TextColorWhite);
            }

            // 正常手牌：保留游戏原生灰底质感 + 纯白无描边数字
            return new SideBadgePalette(
                fillTint: new HudRgba(0xCC, 0xE2, 0xFF, 0xFF),
                fallbackBg: new HudRgba(0x23, 0x2C, 0x3A, 0xEE),
                fallbackBorder: new HudRgba(0x5E, 0xB8, 0xF5, 0xFF),
                iconTint: new HudRgba(0xFF, 0xFF, 0xFF, 0xFF),
                textColor: TextColorWhite);
        }

        public static float ResolveStartX(float headRightEdge)
        {
            return headRightEdge > 120f ? Math.Max(RowStartX, headRightEdge - 1f) : RowStartX;
        }

        public static float ResolveTopY(float nameBarTopY)
        {
            // 贴紧昵称黑底条（y=25）上缘留 1px，避免压到昵称文字，也不碰上方槽位的筹码栏（y<=-10）
            float baseY = nameBarTopY > 15f ? nameBarTopY - VisualHeight + 1f : RowTopY;
            return Math.Max(-8f, baseY);
        }

        public static float ResolveCooldownNativeWidth(string text)
        {
            return (!string.IsNullOrEmpty(text) && text.Length >= 4) ? CdWideNativeWidth : CdBaseNativeWidth;
        }

        public static float ResolveHandNativeWidth(string text)
        {
            return (!string.IsNullOrEmpty(text) && text.Length >= 3) ? HandWideNativeWidth : HandBaseNativeWidth;
        }

        public static SideBadgeLayout ComputeCooldownLayout(float startX, float topY, string text)
        {
            float nativeWidth = ResolveCooldownNativeWidth(text);
            return BuildLayout(startX, topY, nativeWidth);
        }

        public static SideBadgeLayout ComputeHandLayout(float startX, float topY, bool hasVisibleCd, float cdRightX, string text)
        {
            float leftX = hasVisibleCd && cdRightX > startX ? cdRightX + PillGapX : startX;
            float nativeWidth = ResolveHandNativeWidth(text);
            return BuildLayout(leftX, topY, nativeWidth);
        }

        private static SideBadgeLayout BuildLayout(float leftX, float topY, float nativeWidth)
        {
            float visualW = nativeWidth * PillScale;
            float visualH = NativeHeight * PillScale;
            return new SideBadgeLayout(
                centerX: leftX + visualW * 0.5f,
                centerY: topY + visualH * 0.5f,
                nativeWidth: nativeWidth,
                nativeHeight: NativeHeight,
                scale: PillScale);
        }
    }
}
