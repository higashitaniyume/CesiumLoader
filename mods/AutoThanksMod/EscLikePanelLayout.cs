using System;
using System.Text;

namespace AutoThanksMod
{
    /// <summary>
    /// ESC 自动点赞面板的纯逻辑排版与玩家昵称规范化（零 Unity/FairyGUI 依赖，便于离线单测）。
    /// </summary>
    internal static class EscLikePanelLayout
    {
        public const float Margin = 28f;
        public const float AnchorGap = 32f;
        public const float MinNameWidth = 168f;
        public const float PreferredNameWidth = 240f;

        /// <summary>
        /// 清理用于纯文本 GTextField 展示的玩家昵称：
        /// 1. 剥离原版 FriendLogic.GetDisplayNick 注入的 FairyGUI UBB 样式标签（如 [color=#FC1494](备注)[/color]），
        ///    同时保留普通方括号内容（如 [公会]玩家名）；
        /// 2. 将换行与制表符折叠为单个空格并去首尾空白。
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

                if (c == '\r' || c == '\n' || c == '\t')
                {
                    if (!prevSpace && sb.Length > 0)
                    {
                        sb.Append(' ');
                        prevSpace = true;
                    }
                    idx++;
                    continue;
                }

                if (c == ' ')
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
        /// 根据当前 ESC 窗口宽度与中心按钮外包边界，自适应计算玩家昵称列宽度，
        /// 在宽屏下扩展到 <see cref="PreferredNameWidth"/> 以完整展示较长昵称/备注，
        /// 在窄屏下平滑收缩避免与中心菜单重叠。
        /// </summary>
        public static float ComputeNameWidth(
            float windowWidth,
            bool hasAnchorBounds,
            float anchorMinX,
            float anchorMaxX,
            float fixedOuterWidth)
        {
            float safeWindowW = Math.Max(fixedOuterWidth + MinNameWidth + Margin * 2f, windowWidth);
            float availableSideW;
            if (hasAnchorBounds && anchorMinX < anchorMaxX)
            {
                float leftAvail = anchorMinX - AnchorGap - Margin;
                float rightAvail = safeWindowW - Margin - (anchorMaxX + AnchorGap);
                if (leftAvail >= fixedOuterWidth + MinNameWidth)
                {
                    availableSideW = leftAvail;
                }
                else
                {
                    availableSideW = Math.Max(leftAvail, rightAvail);
                }
            }
            else
            {
                availableSideW = safeWindowW - Margin * 2f;
            }

            float candidate = availableSideW - fixedOuterWidth;
            if (candidate < MinNameWidth) return MinNameWidth;
            if (candidate > PreferredNameWidth) return PreferredNameWidth;
            return candidate;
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
