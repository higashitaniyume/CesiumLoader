using System;
using System.Text;

namespace PlayerBehaviorMod
{
    /// <summary>矩形区域（纯托管结构，脱离 UnityEngine.Rect 以便离线单测）。</summary>
    internal readonly struct PanelRect
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Width;
        public readonly float Height;

        public PanelRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    /// <summary>虚拟滚动视口切片结果。</summary>
    internal readonly struct ScrollWindow
    {
        public readonly float ClampedScrollY;
        public readonly float MaxScrollY;
        public readonly int FirstIndex;
        public readonly int VisibleCount;

        public ScrollWindow(float clampedScrollY, float maxScrollY, int firstIndex, int visibleCount)
        {
            ClampedScrollY = clampedScrollY;
            MaxScrollY = maxScrollY;
            FirstIndex = firstIndex;
            VisibleCount = visibleCount;
        }
    }

    /// <summary>统一重写后的 ESC 菜单枢纽布局（纯托管结构，脱离 Unity/FairyGUI 依赖）。</summary>
    internal readonly struct EscHubLayout
    {
        public readonly PanelRect Hub;
        public readonly PanelRect Header;
        public readonly PanelRect LeftRail;
        public readonly PanelRect Showcase;
        public readonly float ActionScale;
        public readonly float ActionWidth;
        public readonly float ActionHeight;
        public readonly float ActionGap;
        public readonly float ContinueScale;
        public readonly float LockAvatarScale;
        public readonly bool IsWideShowcase;
        public readonly int StatsTileColumns;

        public EscHubLayout(
            PanelRect hub,
            PanelRect header,
            PanelRect leftRail,
            PanelRect showcase,
            float actionScale,
            float actionWidth,
            float actionHeight,
            float actionGap,
            float continueScale,
            float lockAvatarScale,
            bool isWideShowcase,
            int statsTileColumns)
        {
            Hub = hub;
            Header = header;
            LeftRail = leftRail;
            Showcase = showcase;
            ActionScale = actionScale;
            ActionWidth = actionWidth;
            ActionHeight = actionHeight;
            ActionGap = actionGap;
            ContinueScale = continueScale;
            LockAvatarScale = lockAvatarScale;
            IsWideShowcase = isWideShowcase;
            StatsTileColumns = statsTileColumns;
        }
    }

    /// <summary>
    /// ESC 行为统计面板的位置自适应与虚拟列表窗口计算（零 Unity/FairyGUI 依赖）。
    /// 优先停靠在原版 ESC 按钮列右侧，与左侧 AutoThanksMod 形成对称布局；
    /// 统一枢纽重写模式下则将原版操作栏与数据看板整合进同一个原生风格窗口内。
    /// </summary>
    internal static class EscPanelLayout
    {
        public const float Margin = 24f;
        public const float AnchorGap = 28f;
        public const float PreferredWidth = 640f;
        public const float MinWidth = 360f;
        public const float MinHeight = 440f;
        public const float MaxHeight = 820f;

        public const float NativeActionWidth = 331f;
        public const float NativeActionHeight = 106f;
        public const float NativeContinueWidth = 200f;
        public const float NativeContinueHeight = 106f;
        public const float NativeLockAvatarSize = 160f;
        public const float NativeLockColumnGap = 16f;
        public const float AutoThanksMargin = 28f;
        public const float AutoThanksGap = 20f;

        /// <summary>
        /// 计算统一重写后的 ESC 枢纽布局（左操作栏 + 右数据看板），
        /// 在左侧存在 AutoThanksMod 面板时主动预留左侧安全停靠区，避免任何分辨率下重叠。
        /// </summary>
        public static EscHubLayout ComputeUnifiedEscHubLayout(
            float windowWidth,
            float windowHeight,
            bool autoThanksVisible,
            float autoThanksWidth)
        {
            float safeW = Math.Max(688f, windowWidth);
            float safeH = Math.Max(520f, windowHeight);

            float hubW;
            float hubX;
            if (autoThanksVisible)
            {
                float atW = Math.Max(420f, Math.Min(540f, autoThanksWidth > 1f ? autoThanksWidth : 480f));
                float reservedLeft = AutoThanksMargin + atW + AutoThanksGap;
                float availW = safeW - reservedLeft - Margin;
                if (availW >= 640f)
                {
                    hubW = Math.Min(1380f, availW);
                    hubX = reservedLeft;
                }
                else
                {
                    hubW = Math.Max(640f, safeW - Margin * 2f);
                    hubX = (safeW - hubW) * 0.5f;
                }
            }
            else
            {
                hubW = Math.Min(1440f, Math.Max(640f, safeW - 64f));
                hubX = (safeW - hubW) * 0.5f;
            }

            float hubH = Math.Min(900f, Math.Max(560f, safeH - 96f));
            hubH = Math.Min(hubH, Math.Max(480f, safeH - 40f));
            float hubY = (safeH - hubH) * 0.5f;

            float headerH = hubH >= 740f ? 78f : 66f;
            var hub = new PanelRect(hubX, hubY, hubW, hubH);
            var header = new PanelRect(hubX + 16f, hubY + 12f, hubW - 32f, headerH);

            float railY = header.Y + header.Height + 12f;
            float railH = Math.Max(260f, hubY + hubH - railY - 16f);
            float railW = Math.Max(212f, Math.Min(296f, hubW * 0.225f));
            var leftRail = new PanelRect(hubX + 18f, railY, railW, railH);

            float showcaseX = leftRail.X + leftRail.Width + 16f;
            float showcaseW = Math.Max(340f, hubX + hubW - 18f - showcaseX);
            var showcase = new PanelRect(showcaseX, railY, showcaseW, railH);

            float actionScale = Math.Min((railW - 24f) / NativeActionWidth, 0.80f);
            actionScale = Math.Max(0.55f, Math.Min(0.82f, actionScale));
            float actionW = NativeActionWidth * actionScale;
            float actionH = NativeActionHeight * actionScale;
            float actionGap = Math.Max(8f, Math.Min(14f, railH * 0.018f));

            float continueScale = Math.Min((headerH - 12f) / NativeContinueHeight, 0.62f);
            continueScale = Math.Max(0.46f, Math.Min(0.62f, continueScale));

            float lockAvatarScale = Math.Min((railW - 36f) / (3f * NativeLockAvatarSize + 2f * NativeLockColumnGap), 0.44f);
            lockAvatarScale = Math.Max(0.32f, Math.Min(0.44f, lockAvatarScale));

            bool isWideShowcase = showcase.Width >= 740f;
            int statsTileColumns = showcase.Width >= 660f ? 6 : 3;

            return new EscHubLayout(
                hub,
                header,
                leftRail,
                showcase,
                actionScale,
                actionW,
                actionH,
                actionGap,
                continueScale,
                lockAvatarScale,
                isWideShowcase,
                statsTileColumns);
        }

        /// <summary>
        /// 按 FairyGUI 的 Pivot 与缩放规则反算 SetXY 所需坐标，使缩放后控件的视觉左上角精确落在 (visualLeft, visualTop)。
        /// </summary>
        public static void ComputePivotAdjustedPosition(
            float visualLeft,
            float visualTop,
            float width,
            float height,
            float scaleX,
            float scaleY,
            float pivotX,
            float pivotY,
            bool pivotAsAnchor,
            out float x,
            out float y)
        {
            if (pivotAsAnchor)
            {
                x = visualLeft + width * pivotX * scaleX;
                y = visualTop + height * pivotY * scaleY;
            }
            else
            {
                x = visualLeft - width * pivotX * (1f - scaleX);
                y = visualTop - height * pivotY * (1f - scaleY);
            }
        }

        /// <summary>计算玩家有效伤害占队伍总有效伤害的比例 [0..1] 与四舍五入百分比 [0..100]。</summary>
        public static void ComputeDamageShare(int playerEffective, int teamEffective, out float ratio, out int percent)
        {
            if (playerEffective <= 0 || teamEffective <= 0)
            {
                ratio = 0f;
                percent = 0;
                return;
            }

            ratio = (float)playerEffective / teamEffective;
            if (ratio < 0f) ratio = 0f;
            if (ratio > 1f) ratio = 1f;
            percent = (int)Math.Round(ratio * 100f);
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
        }

        /// <summary>
        /// 根据原版 ESC 窗口尺寸、原版菜单按钮外包边界与左侧是否存在其他面板，计算统计面板放置矩形。
        /// </summary>
        public static PanelRect ComputeEscPanelRect(
            float windowWidth,
            float windowHeight,
            bool hasAnchorBounds,
            float anchorMinX,
            float anchorMaxX,
            float anchorTopY,
            bool leftOccupied)
        {
            float safeW = Math.Max(MinWidth + Margin * 2f, windowWidth);
            float safeH = Math.Max(MinHeight + Margin * 2f, windowHeight);

            float panelH = Math.Max(MinHeight, Math.Min(MaxHeight, safeH - 88f));
            panelH = Math.Min(panelH, Math.Max(260f, safeH - Margin * 2f));

            float panelW = PreferredWidth;
            float x;

            if (hasAnchorBounds && anchorMinX < anchorMaxX)
            {
                float rightAvailable = safeW - Margin - (anchorMaxX + AnchorGap);
                float leftAvailable = anchorMinX - AnchorGap - Margin;

                if (rightAvailable >= MinWidth)
                {
                    // 首选：右侧停靠（避免与左侧 AutoThanksMod 冲突）
                    panelW = Math.Min(PreferredWidth, rightAvailable);
                    x = anchorMaxX + AnchorGap;
                }
                else if (!leftOccupied && leftAvailable >= MinWidth)
                {
                    // 次选：左侧空闲时停靠左侧
                    panelW = Math.Min(PreferredWidth, leftAvailable);
                    x = anchorMinX - AnchorGap - panelW;
                }
                else
                {
                    // 极窄窗口回退：贴右侧边缘并收缩宽度
                    panelW = Math.Min(PreferredWidth, Math.Max(MinWidth, safeW - Margin * 2f));
                    x = safeW - Margin - panelW;
                }
            }
            else
            {
                panelW = Math.Min(PreferredWidth, Math.Max(MinWidth, safeW - Margin * 2f));
                x = safeW - Margin - panelW;
            }

            float desiredY = anchorTopY >= 0f ? anchorTopY - 12f : (safeH - panelH) * 0.5f;
            float maxY = Math.Max(Margin, safeH - panelH - Margin);
            float y = Math.Max(Margin, Math.Min(desiredY, maxY));
            float maxX = Math.Max(Margin, safeW - panelW - Margin);
            x = Math.Max(Margin, Math.Min(x, maxX));

            return new PanelRect(x, y, panelW, panelH);
        }

        /// <summary>计算虚拟列表当前可见的起止切片，保证偏移始终合法。</summary>
        public static ScrollWindow ComputeScrollWindow(
            int totalItems,
            float rowHeight,
            float rowGap,
            float viewportHeight,
            float requestedScrollY,
            int maxPoolSize)
        {
            if (totalItems <= 0 || viewportHeight <= 0f || rowHeight <= 0f || maxPoolSize <= 0)
            {
                return new ScrollWindow(0f, 0f, 0, 0);
            }

            float pitch = rowHeight + Math.Max(0f, rowGap);
            float contentHeight = totalItems * rowHeight + Math.Max(0, totalItems - 1) * Math.Max(0f, rowGap);
            float maxScroll = Math.Max(0f, contentHeight - viewportHeight);
            float scrollY = Math.Max(0f, Math.Min(requestedScrollY, maxScroll));

            int first = (int)Math.Floor(scrollY / pitch);
            if (first < 0) first = 0;
            if (first >= totalItems) first = totalItems - 1;

            int visible = (int)Math.Ceiling((viewportHeight + rowGap) / pitch) + 1;
            if (visible < 1) visible = 1;
            if (visible > maxPoolSize) visible = maxPoolSize;
            if (first + visible > totalItems) visible = totalItems - first;

            return new ScrollWindow(scrollY, maxScroll, first, visible);
        }

        /// <summary>将用户拖放后的面板位置夹紧在窗口可视安全边距内。</summary>
        public static PanelRect ClampPanelPosition(
            float x,
            float y,
            float panelWidth,
            float panelHeight,
            float windowWidth,
            float windowHeight)
        {
            float maxX = Math.Max(Margin, windowWidth - panelWidth - Margin);
            float maxY = Math.Max(Margin, windowHeight - panelHeight - Margin);
            float clampedX = Math.Max(Margin, Math.Min(x, maxX));
            float clampedY = Math.Max(Margin, Math.Min(y, maxY));
            return new PanelRect(clampedX, clampedY, panelWidth, panelHeight);
        }

        /// <summary>
        /// 清理游戏卡牌/技能描述文本：
        /// 1. 剥离 [color=#xxx] / [/color] / &lt;...&gt; 等富文本标签；
        /// 2. 将 FairyGUI 模板占位符 {damage=3}、{hp=2} 等展开为可读数值 3、2；
        /// 3. 折叠换行与多余空白。
        /// </summary>
        public static string CleanCardDescription(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;

            // 步骤 1：先剥离富文本标签（含嵌套在 {damage=[color=#94FF46]4[/color]} 内的标签）
            var stripped = new StringBuilder(input.Length);
            bool inBracket = false;
            bool inAngle = false;
            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];
                if (c == '[' && !inAngle) { inBracket = true; continue; }
                if (c == ']' && inBracket) { inBracket = false; continue; }
                if (c == '<' && !inBracket) { inAngle = true; continue; }
                if (c == '>' && inAngle) { inAngle = false; continue; }
                if (!inBracket && !inAngle)
                {
                    stripped.Append(c == '\r' || c == '\n' ? ' ' : c);
                }
            }

            // 步骤 2：展开 FairyGUI 模板变量 {key=value} → value
            string s = stripped.ToString();
            var expanded = new StringBuilder(s.Length);
            int idx = 0;
            while (idx < s.Length)
            {
                if (s[idx] == '{')
                {
                    int close = s.IndexOf('}', idx + 1);
                    if (close > idx + 1)
                    {
                        int eq = s.IndexOf('=', idx + 1);
                        if (eq > idx + 1 && eq < close)
                        {
                            expanded.Append(s, eq + 1, close - eq - 1);
                            idx = close + 1;
                            continue;
                        }
                    }
                }
                expanded.Append(s[idx]);
                idx++;
            }

            // 步骤 3：折叠连续空白
            var normalized = new StringBuilder(expanded.Length);
            bool prevSpace = false;
            for (int i = 0; i < expanded.Length; i++)
            {
                char c = expanded[i];
                bool isSpace = char.IsWhiteSpace(c);
                if (isSpace)
                {
                    if (!prevSpace && normalized.Length > 0) normalized.Append(' ');
                    prevSpace = true;
                }
                else
                {
                    normalized.Append(c);
                    prevSpace = false;
                }
            }

            int len = normalized.Length;
            while (len > 0 && normalized[len - 1] == ' ') len--;
            return len == normalized.Length ? normalized.ToString() : normalized.ToString(0, len);
        }

        /// <summary>
        /// 清理用于纯文本 GTextField 展示的玩家昵称：
        /// 1. 剥离原版 FriendLogic.GetDisplayNick 注入的 FairyGUI UBB 样式标签（如 [color=#FC1494](备注)[/color]），
        ///    同时保留普通方括号内容（如 [公会]玩家名）；
        /// 2. 将换行与多余空白折叠为单个空格。
        /// </summary>
        public static string NormalizeDisplayNick(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            bool needsWork = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (c == '[' || c == '\r' || c == '\n' || c == '\t')
                {
                    needsWork = true;
                    break;
                }
            }
            if (!needsWork)
            {
                return raw.Trim();
            }

            var sb = new StringBuilder(raw.Length);
            bool prevSpace = false;
            int idx = 0;
            while (idx < raw.Length)
            {
                char c = raw[idx];
                if (c == '[' && TrySkipUbbTag(raw, idx, out int nextIdx))
                {
                    idx = nextIdx;
                    continue;
                }

                if (c == '\r' || c == '\n' || c == '\t' || c == ' ')
                {
                    if (!prevSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                    idx++;
                    continue;
                }

                sb.Append(c);
                prevSpace = false;
                idx++;
            }

            int len = sb.Length;
            while (len > 0 && sb[len - 1] == ' ') len--;
            return len == sb.Length ? sb.ToString() : sb.ToString(0, len);
        }

        /// <summary>
        /// 按字号、加粗与字符宽度类型估算文本像素宽度（含安全余量），用于胶囊和列表行动态配宽。
        /// 实际渲染控件同时开启 <c>AutoSizeType.Shrink</c>，即便自定义字体偏宽也不会静默裁字。
        /// </summary>
        public static float EstimateTextWidth(string text, int fontSize, bool bold, float extraPadding = 8f)
        {
            float pad = Math.Max(0f, extraPadding);
            if (string.IsNullOrEmpty(text) || fontSize <= 0) return pad;

            float boldMul = bold ? 1.05f : 1.0f;
            float px = pad;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                float factor;
                if (c > 0x7F)
                {
                    factor = (c == '\u00B7' || c == '\u2014' || c == '\u2013' || c == '\u2026' || c == '\u2022')
                        ? 0.65f
                        : 1.05f;
                }
                else if (c == 'W' || c == 'M' || c == 'w' || c == 'm' || c == '@' || c == '%' || c == '#')
                {
                    factor = 0.78f;
                }
                else if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    factor = 0.64f;
                }
                else if (c == 'i' || c == 'l' || c == 'I' || c == '!' || c == '|' || c == '.' || c == ',' || c == ':' || c == ';')
                {
                    factor = 0.36f;
                }
                else
                {
                    factor = 0.56f;
                }
                px += fontSize * factor * boldMul;
            }
            return px;
        }

        /// <summary>
        /// 为出牌记录行顶部「玩家昵称 + 类别胶囊 + 卡牌名称」动态分配宽度：
        /// 空间足够时按需足额分配；总宽超限时在保障双方可读底线的前提下按比例共享，避免任一侧被压扁或截断。
        /// </summary>
        public static void ComputeRowHeaderWidths(
            float totalTextWidth,
            float nickDesiredWidth,
            float kindDesiredWidth,
            float cardDesiredWidth,
            float gap,
            out float nickWidth,
            out float kindWidth,
            out float cardWidth)
        {
            float safeTotal = Math.Max(120f, totalTextWidth);
            float safeGap = Math.Max(0f, gap);
            kindWidth = Math.Max(36f, Math.Min(kindDesiredWidth, Math.Max(36f, safeTotal * 0.24f)));

            float available = Math.Max(64f, safeTotal - kindWidth - safeGap * 2f);
            float safeNickDesired = Math.Max(32f, nickDesiredWidth);
            float safeCardDesired = Math.Max(32f, cardDesiredWidth);

            if (safeNickDesired + safeCardDesired <= available)
            {
                nickWidth = safeNickDesired;
                cardWidth = Math.Max(32f, available - nickWidth);
                return;
            }

            float minNick = Math.Min(safeNickDesired, available * 0.42f);
            float minCard = Math.Min(safeCardDesired, available * 0.42f);
            float maxNick = Math.Max(minNick, available - minCard);

            float share = available * (safeNickDesired / (safeNickDesired + safeCardDesired));
            nickWidth = Math.Max(minNick, Math.Min(share, maxNick));
            cardWidth = Math.Max(32f, available - nickWidth);
        }

        private static bool TrySkipUbbTag(string s, int openIndex, out int nextIndex)
        {
            nextIndex = openIndex;
            int close = s.IndexOf(']', openIndex + 1);
            if (close <= openIndex + 1) return false;

            int start = openIndex + 1;
            int len = close - start;
            bool isClosing = s[start] == '/';
            if (isClosing)
            {
                start++;
                len--;
                if (len <= 0) return false;
            }

            int eq = s.IndexOf('=', start, len);
            int nameLen = eq >= 0 ? (eq - start) : len;
            if (nameLen <= 0 || nameLen > 8) return false;
            if (isClosing && eq >= 0) return false;

            if (IsKnownUbbTag(s, start, nameLen, hasValue: eq >= 0))
            {
                nextIndex = close + 1;
                return true;
            }

            return false;
        }

        private static bool IsKnownUbbTag(string s, int start, int len, bool hasValue)
        {
            if (hasValue)
            {
                return EqualsIgnoreCase(s, start, len, "color")
                    || EqualsIgnoreCase(s, start, len, "size")
                    || EqualsIgnoreCase(s, start, len, "font")
                    || EqualsIgnoreCase(s, start, len, "url")
                    || EqualsIgnoreCase(s, start, len, "align");
            }

            return EqualsIgnoreCase(s, start, len, "color")
                || EqualsIgnoreCase(s, start, len, "size")
                || EqualsIgnoreCase(s, start, len, "font")
                || EqualsIgnoreCase(s, start, len, "url")
                || EqualsIgnoreCase(s, start, len, "align")
                || EqualsIgnoreCase(s, start, len, "b")
                || EqualsIgnoreCase(s, start, len, "i")
                || EqualsIgnoreCase(s, start, len, "u")
                || EqualsIgnoreCase(s, start, len, "sub")
                || EqualsIgnoreCase(s, start, len, "sup")
                || EqualsIgnoreCase(s, start, len, "img");
        }

        private static bool EqualsIgnoreCase(string s, int start, int len, string target)
        {
            if (len != target.Length) return false;
            for (int i = 0; i < len; i++)
            {
                char a = s[start + i];
                if (a >= 'A' && a <= 'Z') a = (char)(a + ('a' - 'A'));
                if (a != target[i]) return false;
            }
            return true;
        }
    }
}
