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

    /// <summary>分体战术微标配色方案（深色切角底 + 左侧强调色刃 + 边框色 + 图标色 + 主/次文字色）。</summary>
    internal readonly struct TacticalChipPalette
    {
        public TacticalChipPalette(
            HudRgba bodyFill,
            HudRgba borderColor,
            HudRgba accentBar,
            HudRgba trackBg,
            HudRgba iconTint,
            HudRgba primaryText,
            HudRgba secondaryText)
        {
            BodyFill = bodyFill;
            BorderColor = borderColor;
            AccentBar = accentBar;
            TrackBg = trackBg;
            IconTint = iconTint;
            PrimaryText = primaryText;
            SecondaryText = secondaryText;
        }

        public HudRgba BodyFill { get; }
        public HudRgba BorderColor { get; }
        public HudRgba AccentBar { get; }
        public HudRgba TrackBg { get; }
        public HudRgba IconTint { get; }
        public HudRgba PrimaryText { get; }
        public HudRgba SecondaryText { get; }
    }

    /// <summary>
    /// 左上角玩家卡片（UICom_PlayerInfo）的 HUD 样式与坐标计算（纯逻辑）。
    ///
    /// 实机像素基线（Common_Internal/Com_PlayerInfo，290×118，相邻玩家纵距 141px）：
    ///   - 左侧头像 com_Head: (2, -2) 尺寸 135×118 -> 右缘 x=137，下缘 y=116
    ///   - 昵称黑底 n79: (83, 25) 尺寸 240×40 -> 上缘 y=25（腾出给 PinnedRelicsMod）
    ///   - 星币+星级主条 n82/n83: (-5, 57) 尺寸 313×50 -> 右缘 x=308，下缘 y=107
    ///   - 下一槽位 com_Head 顶缘: 141 - 2 = 139；HandViewerMod 箭头在 x=321
    ///
    /// 布局设计（「分体切角战术微标」，非整条同款漫画横条）：
    ///   - 停靠在星币+星级主条正下方（y=109..136，视觉高 27px），留出 2px 呼吸缝与 3px 槽位间距；
    ///   - 从左到右为两枚独立的切角深色玻璃微标，中间留 6px 透空缝：
    ///       1) 手牌数微标（左刃取槽位色，空手牌切换暖珊瑚色）；
    ///       2) 技能 CD 充能微标（左刃/边框/图标/剩余数字按就绪绿、剩 1 回合琥珀金、冷却中珊瑚红分色，
    ///          底部内嵌实时充能进度条，直观呈现剩余冷却比例）。
    /// </summary>
    internal static class PlayerSideHudStyle
    {
        // 保留给 OfflineTeammateOverlay / PlayerSidePill 使用的原生胶囊基准高度
        public const float NativeHeight = 50f;
        public const float PillScale = 0.64f;
        public const float VisualHeight = NativeHeight * PillScale; // 32.0

        public const float CdBaseNativeWidth = 132f;
        public const float CdWideNativeWidth = 148f;
        public const float HandBaseNativeWidth = 112f;
        public const float HandWideNativeWidth = 128f;

        // 玩家卡片 4 个垂直行槽（1=上方外层，2=上方贴昵称，3=下方贴星币，4=下方外层）
        public const int DefaultChipsPosition = 3;
        public const int DefaultRelicsPosition = 2;
        public const float DefaultNameBarTopY = 25f;
        public const float NameBarGap = 1f;
        public const float RowStackGap = 2f;

        public const float RowStartX = 136f;
        public const float SubRowDefaultBarBottomY = 107f;
        public const float SubRowGapFromBar = 2f;
        public const float SubRowTopY = SubRowDefaultBarBottomY + SubRowGapFromBar; // 109.0
        public const float SubRowHeight = 27f; // 下缘 136.0，距离下一槽位 com_Head(139) 留 3px
        public const float SubRowMaxBottomY = 137f;
        public const float SubRowMaxRightX = 314f; // 距离 HandViewerMod 箭头(321) 至少留 7px
        public const float PillGapX = 6f;
        public const float ChipChamfer = 5.5f;

        public const float HandChipBaseWidth = 62f;
        public const float HandChipWideWidth = 70f;
        public const float CdChipBaseWidth = 90f;
        public const float CdChipWideWidth = 100f;

        /// <summary>HUD 微标与怪物击杀星币胶囊统一使用纯白无描边数字基色。</summary>
        public static readonly HudRgba TextColorWhite = new HudRgba(0xFF, 0xFF, 0xFF, 0xFF);
        public const float TextOutlineWidth = 0f;

        private static readonly HudRgba ObsidianBody = new HudRgba(0x0E, 0x13, 0x1E, 0xEA);
        private static readonly HudRgba DefaultTrackBg = new HudRgba(0xFF, 0xFF, 0xFF, 0x26);
        private static readonly HudRgba MutedTotalText = new HudRgba(0xB8, 0xC4, 0xD6, 0xE6);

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

        /// <summary>与游戏 GameConfig.slotColor 对齐的槽位强调色（略微提亮调和，适配深色玻璃底）。</summary>
        public static HudRgba GetSlotAccentColor(int slotIndex)
        {
            switch (slotIndex)
            {
                case 0: return new HudRgba(0xFF, 0x5A, 0x5A, 0xFF); // 1st 红
                case 1: return new HudRgba(0x7E, 0xE8, 0x58, 0xFF); // 2nd 绿
                case 2: return new HudRgba(0x4A, 0x98, 0xFF, 0xFF); // 3rd 蓝
                case 3: return new HudRgba(0xFF, 0xB8, 0x46, 0xFF); // 4th 橙黄
                default: return new HudRgba(0x88, 0xA8, 0xFF, 0xFF);
            }
        }

        /// <summary>技能 CD 充能进度（0 = 刚进满额冷却，1 = 已就绪）。</summary>
        public static float ComputeCooldownProgress(int remaining, int total)
        {
            int left = Math.Max(0, remaining);
            if (left == 0) return 1f;
            if (total <= 0) return 0f;
            float ratio = (float)(total - left) / total;
            if (ratio < 0f) return 0f;
            if (ratio > 1f) return 1f;
            return ratio;
        }

        public static TacticalChipPalette GetHandChipPalette(int count, int slotIndex)
        {
            if (count <= 0)
            {
                // 空手牌：暖珊瑚红警示刃与边框
                return new TacticalChipPalette(
                    bodyFill: new HudRgba(0x23, 0x13, 0x12, 0xEE),
                    borderColor: new HudRgba(0xF2, 0x7A, 0x58, 0xD8),
                    accentBar: new HudRgba(0xFF, 0x82, 0x5C, 0xFF),
                    trackBg: DefaultTrackBg,
                    iconTint: new HudRgba(0xFF, 0xE4, 0xDA, 0xFF),
                    primaryText: TextColorWhite,
                    secondaryText: MutedTotalText);
            }

            var slotAccent = GetSlotAccentColor(slotIndex);
            var border = new HudRgba(slotAccent.R, slotAccent.G, slotAccent.B, 0xA0);
            return new TacticalChipPalette(
                bodyFill: ObsidianBody,
                borderColor: border,
                accentBar: slotAccent,
                trackBg: DefaultTrackBg,
                iconTint: TextColorWhite,
                primaryText: TextColorWhite,
                secondaryText: MutedTotalText);
        }

        public static TacticalChipPalette GetCooldownChipPalette(CooldownVisualState state)
        {
            switch (state)
            {
                case CooldownVisualState.Ready:
                    return new TacticalChipPalette(
                        bodyFill: new HudRgba(0x0C, 0x1B, 0x14, 0xEE),
                        borderColor: new HudRgba(0x48, 0xF0, 0x7C, 0xD8),
                        accentBar: new HudRgba(0x4C, 0xF5, 0x80, 0xFF),
                        trackBg: new HudRgba(0x48, 0xF0, 0x7C, 0x33),
                        iconTint: new HudRgba(0x6E, 0xFF, 0x96, 0xFF),
                        primaryText: new HudRgba(0x6E, 0xFF, 0x96, 0xFF),
                        secondaryText: new HudRgba(0xB8, 0xE6, 0xC6, 0xD8));

                case CooldownVisualState.AlmostReady:
                    return new TacticalChipPalette(
                        bodyFill: new HudRgba(0x1E, 0x17, 0x0B, 0xEE),
                        borderColor: new HudRgba(0xFF, 0xBE, 0x42, 0xD8),
                        accentBar: new HudRgba(0xFF, 0xC6, 0x4A, 0xFF),
                        trackBg: new HudRgba(0xFF, 0xBE, 0x42, 0x30),
                        iconTint: new HudRgba(0xFF, 0xD6, 0x66, 0xFF),
                        primaryText: new HudRgba(0xFF, 0xD6, 0x66, 0xFF),
                        secondaryText: new HudRgba(0xE8, 0xD6, 0xB4, 0xD8));

                default:
                    return new TacticalChipPalette(
                        bodyFill: new HudRgba(0x1F, 0x10, 0x12, 0xEE),
                        borderColor: new HudRgba(0xEE, 0x64, 0x60, 0xD0),
                        accentBar: new HudRgba(0xF2, 0x66, 0x60, 0xFF),
                        trackBg: new HudRgba(0xF2, 0x66, 0x60, 0x2E),
                        iconTint: new HudRgba(0xFF, 0x8E, 0x88, 0xFF),
                        primaryText: new HudRgba(0xFF, 0x8E, 0x88, 0xFF),
                        secondaryText: new HudRgba(0xDF, 0xBD, 0xBD, 0xD4));
            }
        }

        public static SideBadgePalette GetCooldownPalette(CooldownVisualState state)
        {
            switch (state)
            {
                case CooldownVisualState.Ready:
                    return new SideBadgePalette(
                        fillTint: new HudRgba(0x46, 0xFF, 0x7A, 0xFF),
                        fallbackBg: new HudRgba(0x19, 0x52, 0x2C, 0xEE),
                        fallbackBorder: new HudRgba(0x52, 0xEB, 0x7E, 0xFF),
                        iconTint: new HudRgba(0x8A, 0xFF, 0xA8, 0xFF),
                        textColor: TextColorWhite);

                case CooldownVisualState.AlmostReady:
                    return new SideBadgePalette(
                        fillTint: new HudRgba(0xFF, 0xB8, 0x38, 0xFF),
                        fallbackBg: new HudRgba(0x54, 0x3C, 0x14, 0xEE),
                        fallbackBorder: new HudRgba(0xFF, 0xC6, 0x4A, 0xFF),
                        iconTint: new HudRgba(0xFF, 0xE2, 0x70, 0xFF),
                        textColor: TextColorWhite);

                default:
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
                return new SideBadgePalette(
                    fillTint: new HudRgba(0xEA, 0x86, 0x64, 0xFF),
                    fallbackBg: new HudRgba(0x4D, 0x2B, 0x1F, 0xEE),
                    fallbackBorder: new HudRgba(0xF2, 0x8E, 0x62, 0xFF),
                    iconTint: new HudRgba(0xFF, 0xFF, 0xFF, 0xFF),
                    textColor: TextColorWhite);
            }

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

        /// <summary>归一化玩家信息栏垂直行号（1..4），非法值回退默认值。</summary>
        public static int NormalizePosition(int value, int fallback = DefaultChipsPosition)
        {
            return value >= 1 && value <= 4 ? value : fallback;
        }

        /// <summary>按兄弟节点垂直中心判定它当前落在 1..4 哪个行槽内。</summary>
        public static int ClassifyRowSlot(float centerY, float nameBarTopY, float coinBarBottomY)
        {
            float nameTop = ResolveNameBarTopY(nameBarTopY);
            float coinBottom = ResolveCoinBarBottomY(coinBarBottomY);
            float aboveSplit = nameTop - NameBarGap - SubRowHeight - RowStackGap * 0.5f; // 默认 -4
            float midSplit = (nameTop + coinBottom) * 0.5f;                             // 默认 66
            float belowSplit = coinBottom + SubRowGapFromBar + SubRowHeight + RowStackGap * 0.5f; // 默认 137
            if (centerY < aboveSplit) return 1;
            if (centerY < midSplit) return 2;
            if (centerY < belowSplit) return 3;
            return 4;
        }

        /// <summary>
        /// 同号冲突解析（手牌+CD 端）：手牌+CD 优先占内层 2/3，因此仅在自身配置外层 1/4 且筹码实际占用同号时退向内层 2/3。
        /// 筹码端对应规则：仅在自身配置内层 2/3 且手牌+CD 实际占用同号时退向外层 1/4。两规则单向互补，不会乒乓震荡。
        /// </summary>
        public static int ResolveEffectiveChipsSlot(int configuredSlot, int visibleRelicsSlot)
        {
            int slot = NormalizePosition(configuredSlot, DefaultChipsPosition);
            if (slot == 1 && visibleRelicsSlot == 1) return 2;
            if (slot == 4 && visibleRelicsSlot == 4) return 3;
            return slot;
        }

        public static float ResolveNameBarTopY(float measuredNameBarTopY)
        {
            return measuredNameBarTopY > 15f && measuredNameBarTopY < 50f
                ? measuredNameBarTopY
                : DefaultNameBarTopY;
        }

        public static float ResolveCoinBarBottomY(float measuredCoinBarBottomY)
        {
            return measuredCoinBarBottomY > 85f && measuredCoinBarBottomY < 120f
                ? measuredCoinBarBottomY
                : SubRowDefaultBarBottomY;
        }

        /// <summary>
        /// 计算 1..4 任意行槽对应的微标顶边 Y（不含跨槽重叠检查）。
        ///   - 1：名字上方外层（默认 y=-32..-5，距上槽星币条 -34 留 2px）
        ///   - 2：名字上方内层（默认 y=-3..24，距昵称条 25 留 1px）
        ///   - 3：名字下方内层（默认 y=109..136，距星币条 107 留 2px）
        ///   - 4：名字下方外层（默认 y=138..165，距下槽昵称条 166 留 1px）
        /// </summary>
        public static float ResolveChipsRowTopY(int effectiveSlot, float measuredNameBarTopY, float measuredCoinBarBottomY)
        {
            int slot = NormalizePosition(effectiveSlot, DefaultChipsPosition);
            float nameTop = ResolveNameBarTopY(measuredNameBarTopY);
            float coinBottom = ResolveCoinBarBottomY(measuredCoinBarBottomY);
            switch (slot)
            {
                case 1:
                    return nameTop - NameBarGap - SubRowHeight - RowStackGap - SubRowHeight; // 默认 -32
                case 2:
                    return nameTop - NameBarGap - SubRowHeight; // 默认 -3
                case 4:
                    return coinBottom + SubRowGapFromBar + SubRowHeight + RowStackGap; // 默认 138
                default:
                    return ResolveSubRowTopY(coinBottom); // 默认 109
            }
        }

        /// <summary>副栏顶边：紧贴星币主条下缘留 2px 呼吸缝，并钳制在不会侵入下一槽位头像的范围内。</summary>
        public static float ResolveSubRowTopY(float coinBarBottomY)
        {
            float baseY = coinBarBottomY > 85f && coinBarBottomY < 120f
                ? coinBarBottomY + SubRowGapFromBar
                : SubRowTopY;
            float maxTopY = SubRowMaxBottomY - SubRowHeight;
            return Math.Min(maxTopY, Math.Max(98f, baseY));
        }

        public static float ResolveHandChipWidth(string text)
        {
            return (!string.IsNullOrEmpty(text) && text.Length >= 3) ? HandChipWideWidth : HandChipBaseWidth;
        }

        public static float ResolveCooldownChipWidth(string text)
        {
            return (!string.IsNullOrEmpty(text) && text.Length >= 4) ? CdChipWideWidth : CdChipBaseWidth;
        }

        /// <summary>左侧微标：剩余手牌数（停靠在头像右缘、星币条正下方）。</summary>
        public static SideBadgeLayout ComputeHandChipLayout(float startX, float topY, string text)
        {
            float w = ResolveHandChipWidth(text);
            return BuildSubRowLayout(startX, topY, w);
        }

        /// <summary>右侧微标：技能冷却充能（紧排在手牌微标右侧 6px；手牌微标隐藏时自动左对齐）。</summary>
        public static SideBadgeLayout ComputeCooldownChipLayout(float startX, float topY, bool hasVisibleHand, float handRightX, string text)
        {
            float leftX = hasVisibleHand && handRightX > startX ? handRightX + PillGapX : startX;
            float w = ResolveCooldownChipWidth(text);
            if (leftX + w > SubRowMaxRightX)
            {
                w = Math.Max(78f, SubRowMaxRightX - leftX);
            }
            return BuildSubRowLayout(leftX, topY, w);
        }

        private static SideBadgeLayout BuildSubRowLayout(float leftX, float topY, float width)
        {
            return new SideBadgeLayout(
                centerX: leftX + width * 0.5f,
                centerY: topY + SubRowHeight * 0.5f,
                nativeWidth: width,
                nativeHeight: SubRowHeight,
                scale: 1f);
        }
    }
}
