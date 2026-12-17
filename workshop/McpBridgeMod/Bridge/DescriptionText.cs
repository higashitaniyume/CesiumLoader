using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 将游戏本地化描述里的 FairyGUI 模板占位符与富文本标签清理为纯文本，供 AI agent 直接阅读。
    /// 内嵌图标标签（如筹码体系图标 <c>&lt;img src='ui://...'&gt;</c>）会优先映射为可读词条（如【充能】/【治愈】/【标记】/【星光】），
    /// 避免被当作普通富文本标签吞掉。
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
            @"\[img\](.*?)\[/img\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex UbbTagRegex = new Regex(
            @"\[/?(?:color|url|size|align|font|b|i|u|s|sup|sub)(?:=[^\]]*)?\]",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlBrRegex = new Regex(
            @"<br\s*/?>",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlImgTagRegex = new Regex(
            @"<img\b[^>]*>",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlImgSrcRegex = new Regex(
            @"\bsrc\s*=\s*(?:'([^']*)'|""([^""]*)""|([^\s/>]+))",
            RegexOptions.IgnoreCase);

        private static readonly Regex HtmlRichTagRegex = new Regex(
            @"</?(?:img|color|b|i|u|size|font|a)\b[^>]*>",
            RegexOptions.IgnoreCase);

        /// <summary>
        /// 已知 FairyGUI 资源 URL / 图标资源名到可读词条的静态兜底映射（实证自 Common 包与 STRRelic/STRCard）。
        /// 运行时若提供动态解析器（查 UIPackage + StaticConfigure），会优先走当前语言环境的本地化名称。
        /// </summary>
        private static readonly Dictionary<string, string> KnownIconLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // 筹码四大体系图标（Common 包 xuaw6o8j）
            { "ui://xuaw6o8jkva0b0", "治愈" },
            { "ui://xuaw6o8jkva0b1", "标记" },
            { "ui://xuaw6o8jkva0b2", "星光" },
            { "ui://xuaw6o8jy4hks8r", "充能" },
            // 效果牌内嵌 Buff 图标（如高升炮）
            { "ui://xuaw6o8jkva0ay", "炒热气氛" },
            { "ui://xuaw6o8jkva0az", "越战越勇" },
            // 直接按资源名引用时的兜底
            { "UT_Buff_Heal", "治愈" },
            { "UT_Buff_Lock", "标记" },
            { "UT_Buff_StarLight", "星光" },
            { "UT_Buff_Charge", "充能" },
            { "UT_Buff_10150101", "炒热气氛" },
            { "UT_Buff_10131101", "越战越勇" },
            { "UT_Item_Currency_1", "星币" }
        };

        /// <summary>
        /// 展开 FairyGUI 模板默认变量（<c>{damage=5}</c> → <c>5</c>）、还原已知内嵌图标文本并剥离 UBB/HTML 富文本标签。
        /// 清理后为空白则返回 <c>null</c>。
        /// </summary>
        public static string Clean(string raw)
        {
            return Clean(raw, null);
        }

        /// <summary>
        /// 展开模板变量并清理富文本标签，同时允许调用方提供运行时图标解析器
        /// （输入 <c>&lt;img src=...&gt;</c> 或 <c>[img]...[/img]</c> 中的资源地址，返回对应词条名）。
        /// </summary>
        public static string Clean(string raw, Func<string, string> iconLabelResolver)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string text = ExpandTemplateDefaults(raw);
            text = AstralEventTagRegex.Replace(text, "$1");
            text = AstralAnyTagRegex.Replace(text, string.Empty);
            text = UbbImgTagRegex.Replace(text, m => FormatIconToken(m.Groups[1].Value, iconLabelResolver));
            text = UbbTagRegex.Replace(text, string.Empty);
            text = HtmlBrRegex.Replace(text, "\n");
            text = HtmlImgTagRegex.Replace(text, m =>
            {
                var srcMatch = HtmlImgSrcRegex.Match(m.Value);
                if (!srcMatch.Success) return string.Empty;
                string src = srcMatch.Groups[1].Success ? srcMatch.Groups[1].Value
                    : (srcMatch.Groups[2].Success ? srcMatch.Groups[2].Value : srcMatch.Groups[3].Value);
                return FormatIconToken(src, iconLabelResolver);
            });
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

        internal static bool TryResolveKnownIconLabel(string src, out string label)
        {
            label = null;
            if (string.IsNullOrWhiteSpace(src)) return false;
            return KnownIconLabels.TryGetValue(src.Trim(), out label) && !string.IsNullOrEmpty(label);
        }

        private static string FormatIconToken(string rawSrc, Func<string, string> iconLabelResolver)
        {
            if (string.IsNullOrWhiteSpace(rawSrc)) return string.Empty;
            string src = rawSrc.Trim();
            string label = null;
            if (iconLabelResolver != null)
            {
                try { label = iconLabelResolver(src); }
                catch { label = null; }
            }
            if (string.IsNullOrWhiteSpace(label))
            {
                TryResolveKnownIconLabel(src, out label);
            }
            if (string.IsNullOrWhiteSpace(label)) return string.Empty;

            label = label.Trim();
            if (label.StartsWith("【", StringComparison.Ordinal) && label.EndsWith("】", StringComparison.Ordinal))
                return label;
            return "【" + label + "】";
        }
    }
}
