using System;
using System.Text;
using System.Text.RegularExpressions;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 将游戏本地化描述里的 FairyGUI 模板占位符与富文本标签清理为纯文本，供 AI agent 直接阅读。
    /// 不依赖任何 Unity / 游戏类型，可在离线单元测试中直接验证。
    /// </summary>
    internal static class DescriptionText
    {
        private static readonly Regex AstralEventTagRegex = new Regex(
            @"\[Astral=EventCards:[^\]]*\](.*?)\[/Astral\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex AstralAnyTagRegex = new Regex(
            @"\[/?Astral(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex UbbImgTagRegex = new Regex(
            @"\[img\].*?\[/img\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex UbbTagRegex = new Regex(
            @"\[/?(?:color|url|size|align|font|b|i|u|s|sup|sub)(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlBrRegex = new Regex(
            @"<br\s*/?>",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlRichTagRegex = new Regex(
            @"</?(?:img|color|b|i|u|size|font|a)\b[^>]*>",
            RegexOptions.IgnoreCase);

        /// <summary>
        /// 展开 FairyGUI 模板默认变量（<c>{damage=5}</c> → <c>5</c>）并剥离 UBB/HTML 富文本标签。
        /// 清理后为空白则返回 <c>null</c>。
        /// </summary>
        public static string Clean(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string text = ExpandTemplateDefaults(raw);
            text = AstralEventTagRegex.Replace(text, "$1");
            text = AstralAnyTagRegex.Replace(text, string.Empty);
            text = UbbImgTagRegex.Replace(text, string.Empty);
            text = UbbTagRegex.Replace(text, string.Empty);
            text = HtmlBrRegex.Replace(text, "\n");
            text = HtmlRichTagRegex.Replace(text, string.Empty);

            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\u00A0', ' ');

            var sb = new StringBuilder(text.Length);
            int consecutiveNewlines = 0;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    if (sb.Length == 0) continue;
                    consecutiveNewlines++;
                    if (consecutiveNewlines <= 1) sb.Append('\n');
                    continue;
                }

                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
                consecutiveNewlines = 0;
            }

            string result = sb.ToString().Trim();
            return result.Length == 0 ? null : result;
        }

        /// <summary>
        /// 复刻 FairyGUI <c>GTextField.ParseTemplate</c> 的无变量默认展开口径：
        /// <c>{key=defaultVal}</c> → <c>defaultVal</c>；<c>\{</c> → <c>{</c>；<c>{}</c> 保留；
        /// 无默认值的 <c>{key}</c> 保持原样或置空（游戏卡牌/技能文案中主要是 <c>{damage=3}</c>/<c>{range=2}</c>）。
        /// </summary>
        internal static string ExpandTemplateDefaults(string template)
        {
            if (string.IsNullOrEmpty(template) || template.IndexOf('{') < 0)
                return template;

            int pos = 0;
            var sb = new StringBuilder(template.Length);
            while (true)
            {
                int open = template.IndexOf('{', pos);
                if (open < 0) break;

                if (open > 0 && template[open - 1] == '\\')
                {
                    sb.Append(template, pos, open - pos - 1);
                    sb.Append('{');
                    pos = open + 1;
                    continue;
                }

                sb.Append(template, pos, open - pos);
                int close = template.IndexOf('}', open + 1);
                if (close < 0)
                {
                    sb.Append(template, open, template.Length - open);
                    return sb.ToString();
                }

                if (close == open + 1)
                {
                    sb.Append("{}");
                    pos = close + 1;
                    continue;
                }

                string inner = template.Substring(open + 1, close - open - 1);
                int eq = inner.IndexOf('=');
                if (eq >= 0)
                {
                    sb.Append(inner, eq + 1, inner.Length - eq - 1);
                }
                else
                {
                    // 没有 '=' 的占位符（非键值默认值）留空会丢失语义，保留原文更安全
                    sb.Append('{').Append(inner).Append('}');
                }
                pos = close + 1;
            }

            if (pos < template.Length)
                sb.Append(template, pos, template.Length - pos);

            return sb.ToString();
        }
    }
}
