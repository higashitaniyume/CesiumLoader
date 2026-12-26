using System;

namespace CombatOddsMod
{
    /// <summary>
    /// 离线队友视觉提示的纯判定与布局规则（零 Unity/游戏依赖，便于离线单测）。
    ///
    /// 布局基线（基于实机 Common_Internal/Com_PlayerInfo 290×118）：
    ///   - 左侧头像 com_Head: (2, -2)，尺寸约 135×118（右缘 x=137，下缘 y=116）
    ///   - 顶部 CD / 手牌胶囊占 x=136..298, y=-6..+26；HandViewerMod 箭头在 x=321
    ///   - 本模块将「离线」漫画描边小条收在 com_Head 底部边缘内部居中（视觉高 23px、宽 72..106px），
    ///     不遮挡角色五官，也绝不侵入右侧血量/星币或外部模组区域。
    /// </summary>
    internal static class OfflineTeammateRules
    {
        public const float DefaultHeadX = 2f;
        public const float DefaultHeadY = -2f;
        public const float DefaultHeadWidth = 135f;
        public const float DefaultHeadHeight = 118f;

        public const float NativeHeight = 50f;
        public const float BadgeScale = 0.46f;
        public const float VisualHeight = NativeHeight * BadgeScale; // 23.0px
        public const float BottomInset = 8f;
        public const float HorizontalMargin = 8f;

        /// <summary>离线队友昵称黑白灰度色（配合 GTextField.grayed 保持黑白风格且在黑底条上清晰可读）。</summary>
        public static readonly HudRgba OfflineNameColor = new HudRgba(0xA8, 0xA8, 0xA8, 0xFF);

        /// <summary>「离线」小条配色：沉稳深暗红原生底 + 暖白高亮文字。</summary>
        public static readonly SideBadgePalette OfflineBadgePalette = new SideBadgePalette(
            fillTint: new HudRgba(0xB8, 0x3A, 0x3E, 0xFF),
            fallbackBg: new HudRgba(0x3D, 0x16, 0x1A, 0xF0),
            fallbackBorder: new HudRgba(0xE0, 0x52, 0x56, 0xFF),
            iconTint: new HudRgba(0xFF, 0xFF, 0xFF, 0xFF),
            textColor: new HudRgba(0xFF, 0xEA, 0xE8, 0xFF));

        /// <summary>
        /// 判定该槽位玩家是否应显示「离线」视觉增强。
        /// 与游戏原版断线图标（UICom_PlayerInfo.isOnline）保持同一覆盖口径：
        /// - 排除无效 ID 与 AI 机器人；
        /// - 实时对局中排除本机自己（避免重连瞬间短暂闪烁）；
        /// - 回放与观战模式下不排除本机账号或当前观战目标，对所有掉线人类玩家生效；
        /// - 同时覆盖合作 PVE、团队 PVP 与普通 PVP，避免游戏已显示断线图标但模组未响应的割裂感。
        /// </summary>
        public static bool ShouldMarkOffline(
            long playerId,
            bool isOnline,
            bool isSelf,
            bool isBot,
            bool isReplayOrWatcher)
        {
            if (isOnline) return false;
            if (playerId <= 0 || isBot) return false;
            if (isSelf && !isReplayOrWatcher) return false;
            return true;
        }

        /// <summary>
        /// 按游戏语言枚举名返回简短「离线」文案（避免在纯逻辑层直接引用 Core.LanguageType）。
        /// </summary>
        public static string ResolveBadgeText(string languageName)
        {
            if (string.IsNullOrEmpty(languageName)) return "离线";
            if (string.Equals(languageName, "SimplifiedChinese", StringComparison.OrdinalIgnoreCase)) return "离线";
            if (string.Equals(languageName, "TraditionalChinese", StringComparison.OrdinalIgnoreCase)) return "離線";
            if (string.Equals(languageName, "Japanese", StringComparison.OrdinalIgnoreCase)) return "オフライン";
            if (string.Equals(languageName, "Korean", StringComparison.OrdinalIgnoreCase)) return "오프라인";
            if (string.Equals(languageName, "English", StringComparison.OrdinalIgnoreCase)) return "OFFLINE";
            return "OFFLINE";
        }

        /// <summary>
        /// 按文案字符形态估算原生未缩放宽度（NativeHeight=50, Scale=0.46），确保小条紧凑贴合且不越出头像框。
        /// </summary>
        public static float ResolveNativeWidth(string text, float headWidth)
        {
            float effectiveHeadW = headWidth > 40f ? headWidth : DefaultHeadWidth;
            float maxVisualW = Math.Max(64f, effectiveHeadW - HorizontalMargin * 2f);
            float maxNativeW = maxVisualW / BadgeScale;

            float desiredNativeW;
            if (string.IsNullOrEmpty(text) || text.Length <= 2)
            {
                // 「离线」「離線」：视觉宽约 74px
                desiredNativeW = 160f;
            }
            else if (text.Length <= 4)
            {
                // 「오프라인」等 3~4 字：视觉宽约 96px
                desiredNativeW = 208f;
            }
            else if (text.Length <= 5)
            {
                // 「オフライン」5 个全角假名：视觉宽约 110px
                desiredNativeW = 238f;
            }
            else
            {
                // 「OFFLINE」等 7 个半角大写字母：视觉宽约 100px
                desiredNativeW = 218f;
            }

            return Math.Min(desiredNativeW, maxNativeW);
        }

        /// <summary>
        /// 计算「离线」小条在 UICom_PlayerInfo 本地坐标系中的停靠位置（居中贴近 com_Head 下缘）。
        /// </summary>
        public static SideBadgeLayout ComputeBadgeLayout(
            float headX,
            float headY,
            float headWidth,
            float headHeight,
            string text)
        {
            float hx = headWidth > 40f ? headX : DefaultHeadX;
            float hy = headHeight > 40f ? headY : DefaultHeadY;
            float hw = headWidth > 40f ? headWidth : DefaultHeadWidth;
            float hh = headHeight > 40f ? headHeight : DefaultHeadHeight;

            float nativeW = ResolveNativeWidth(text, hw);
            float visualH = NativeHeight * BadgeScale;
            float centerX = hx + hw * 0.5f;
            float centerY = hy + hh - visualH * 0.5f - BottomInset;

            return new SideBadgeLayout(
                centerX: centerX,
                centerY: centerY,
                nativeWidth: nativeW,
                nativeHeight: NativeHeight,
                scale: BadgeScale);
        }
    }
}
