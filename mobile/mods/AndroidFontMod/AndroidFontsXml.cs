using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace FontMod
{
    internal static class AndroidFontsXml
    {
        private static readonly string[] Languages = { "zh-Hans", "zh-Hant", "ja" };
        private static readonly Regex Comments = new Regex(@"<!--.*?-->", RegexOptions.Singleline);
        private static readonly Regex Families = new Regex(@"<family(?=\s|>)(?![^>]*?/\s*>)([^>]*)>(.*?)</family\s*>", RegexOptions.Singleline);
        private static readonly Regex Fonts = new Regex(@"<font(?=\s|>)(?![^>]*?/\s*>)([^>]*)>([^<]*).*?</font\s*>", RegexOptions.Singleline);
        private static readonly Regex Attributes = new Regex(@"([\w:-]+)\s*=\s*(?:""([^""]*)""|'([^']*)')");

        internal static string[] Parse(string xml, string fontDirectory)
        {
            var byLanguage = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match family in Families.Matches(Comments.Replace(xml ?? "", "")))
            {
                string lang = Attribute(family.Groups[1].Value, "lang");
                if (lang.Length == 0) continue;
                foreach (string language in Languages)
                {
                    if (byLanguage.ContainsKey(language) || !HasLanguage(lang, language)) continue;

                    foreach (Match font in Fonts.Matches(family.Groups[2].Value))
                    {
                        string attributes = font.Groups[1].Value;
                        if (Attribute(attributes, "weight") != "400" ||
                            string.Equals(Attribute(attributes, "style"), "italic", StringComparison.OrdinalIgnoreCase))
                            continue;
                        string index = Attribute(attributes, "index");
                        int face = 0;
                        if (index.Length != 0 && !int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out face))
                            continue;
                        string name = font.Groups[2].Value.Trim();
                        if (name.Length == 0) continue;
                        string path = name.StartsWith("/", StringComparison.Ordinal) ? name : fontDirectory + "/" + name;
                        byLanguage.Add(language, FontPathSpec.Format(path, face));
                        break;
                    }
                }
            }

            var result = new List<string>();
            foreach (string language in Languages)
            {
                if (byLanguage.TryGetValue(language, out string path) && !result.Contains(path))
                    result.Add(path);
            }
            return result.ToArray();
        }

        private static bool HasLanguage(string value, string language)
        {
            foreach (string tag in value.Split(',', ' ', '\t', '\r', '\n'))
            {
                if (tag.Equals(language, StringComparison.OrdinalIgnoreCase) ||
                    tag.StartsWith(language + "-", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string Attribute(string attributes, string name)
        {
            foreach (Match attribute in Attributes.Matches(attributes))
            {
                if (attribute.Groups[1].Value == name)
                    return attribute.Groups[2].Success ? attribute.Groups[2].Value : attribute.Groups[3].Value;
            }
            return "";
        }
    }
}
