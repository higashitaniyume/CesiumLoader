using System;
using System.Collections.Generic;

namespace CesiumLoader.SDK.Configuration
{
    /// <summary>
    /// 单个配置项的多语言说明。由 <see cref="ModConfig.Describe"/> 写进
    /// <c>config.json</c> 的保留键 <c>_comments</c>，Toys 会按当前界面语言显示。
    ///
    /// 用法:
    /// <code>
    /// config.SetDefault("cooldownSeconds", 2, ConfigDoc.Of(
    ///     "冷却秒数", "冷卻秒數", "Cooldown in seconds", "クールダウン（秒）"));
    /// </code>
    ///
    /// 说明是纯文本，不解析 HTML。某一种语言留空/null 时不写入该语言。
    /// </summary>
    public sealed class ConfigDoc
    {
        public const string SimplifiedChinese = "zh-Hans";
        public const string TraditionalChinese = "zh-Hant";
        public const string English = "en";
        public const string Japanese = "ja";

        /// <summary>简体中文说明。</summary>
        public string ZhHans { get; set; }

        /// <summary>繁体中文说明。</summary>
        public string ZhHant { get; set; }

        /// <summary>英文说明。</summary>
        public string En { get; set; }

        /// <summary>日文说明。</summary>
        public string Ja { get; set; }

        /// <summary>四种语言共用同一句说明。</summary>
        public static ConfigDoc All(string text)
        {
            return Of(text, text, text, text);
        }

        /// <summary>按语言分别指定说明；未提供的语言不写入。</summary>
        public static ConfigDoc Of(string zhHans, string zhHant = null, string en = null, string ja = null)
        {
            return new ConfigDoc
            {
                ZhHans = zhHans,
                ZhHant = zhHant,
                En = en,
                Ja = ja
            };
        }

        /// <summary>是否没有任何可写入的说明。</summary>
        public bool IsEmpty
        {
            get
            {
                return string.IsNullOrWhiteSpace(ZhHans)
                    && string.IsNullOrWhiteSpace(ZhHant)
                    && string.IsNullOrWhiteSpace(En)
                    && string.IsNullOrWhiteSpace(Ja);
            }
        }

        internal IEnumerable<KeyValuePair<string, string>> ToPairs()
        {
            if (!string.IsNullOrWhiteSpace(ZhHans))
                yield return new KeyValuePair<string, string>(SimplifiedChinese, ZhHans);
            if (!string.IsNullOrWhiteSpace(ZhHant))
                yield return new KeyValuePair<string, string>(TraditionalChinese, ZhHant);
            if (!string.IsNullOrWhiteSpace(En))
                yield return new KeyValuePair<string, string>(English, En);
            if (!string.IsNullOrWhiteSpace(Ja))
                yield return new KeyValuePair<string, string>(Japanese, Ja);
        }

        /// <summary>将常见语言标签归一到 _comments 使用的 4 个标准语言键之一。</summary>
        public static string NormalizeLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language)) return SimplifiedChinese;
            string s = language.Trim();
            if (s.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-Hans", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-CN", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-SG", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("zh-Hans-", StringComparison.OrdinalIgnoreCase))
                return SimplifiedChinese;

            if (s.Equals("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-TW", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-HK", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("zh-MO", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("zh-Hant-", StringComparison.OrdinalIgnoreCase))
                return TraditionalChinese;

            if (s.Equals("ja", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("ja-", StringComparison.OrdinalIgnoreCase))
                return Japanese;

            if (s.Equals("en", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
                return English;

            return s;
        }

        /// <summary>按目标语言取最匹配文案（支持回退链）。</summary>
        public string Resolve(string language = null)
        {
            string norm = NormalizeLanguage(language);
            if (norm == SimplifiedChinese)
                return FirstNonEmpty(ZhHans, ZhHant, En, Ja);
            if (norm == TraditionalChinese)
                return FirstNonEmpty(ZhHant, ZhHans, En, Ja);
            if (norm == Japanese)
                return FirstNonEmpty(Ja, En, ZhHans, ZhHant);
            if (norm == English)
                return FirstNonEmpty(En, ZhHans, ZhHant, Ja);
            return FirstNonEmpty(ZhHans, En, ZhHant, Ja);
        }

        private static string FirstNonEmpty(string a, string b, string c, string d)
        {
            if (!string.IsNullOrWhiteSpace(a)) return a.Trim();
            if (!string.IsNullOrWhiteSpace(b)) return b.Trim();
            if (!string.IsNullOrWhiteSpace(c)) return c.Trim();
            if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
            return string.Empty;
        }
    }
}
