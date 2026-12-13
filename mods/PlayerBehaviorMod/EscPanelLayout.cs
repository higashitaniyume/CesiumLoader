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

    /// <summary>
    /// ESC 行为统计面板的位置自适应与虚拟列表窗口计算（零 Unity/FairyGUI 依赖）。
    /// 优先停靠在原版 ESC 按钮列右侧，与左侧 AutoThanksMod 形成对称布局。
    /// </summary>
    internal static class EscPanelLayout
    {
        public const float Margin = 24f;
        public const float AnchorGap = 28f;
        public const float PreferredWidth = 520f;
        public const float MinWidth = 360f;
        public const float MinHeight = 440f;
        public const float MaxHeight = 680f;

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

            float panelH = Math.Max(MinHeight, Math.Min(MaxHeight, safeH - 140f));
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
    }
}
