using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CesiumLoader.SDK.Configuration
{
    /// <summary>
    /// 保留原有 // / /* */ 注释、缩进、键顺序与 _comments 的顶层 JSONC 标量原地替换器。
    ///
    /// 只替换 JSON 顶层对象（花括号嵌套深度 depth == 1）的已有标量键；
    /// 不会误改嵌套子对象或 _comments 中的同名键。若任一目标键不在原文顶层中、
    /// 原文不是顶层对象、或替换结果无法通过 <see cref="CesiumJson.TryDeserialize"/>，
    /// 一律返回 false，由调用方安全回落到整文件重写。
    /// </summary>
    public static class JsonScalarPatcher
    {
        private struct SpanReplacement
        {
            public int Start;
            public int Length;
            public string Replacement;
        }

        /// <summary>尝试在保留注释与排版的前提下原地替换顶层标量值。</summary>
        public static bool TryPatchTopLevelScalars(
            string sourceText,
            IReadOnlyDictionary<string, object> updates,
            out string patchedText)
        {
            patchedText = null;
            if (string.IsNullOrEmpty(sourceText) || updates == null || updates.Count == 0)
                return false;

            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in updates)
            {
                if (string.IsNullOrEmpty(pair.Key) || string.Equals(pair.Key, ModConfig.CommentsKey, StringComparison.Ordinal))
                    return false;
                string token = FormatScalarToken(pair.Value);
                if (token == null) return false;
                tokens[pair.Key] = token;
            }

            if (tokens.Count == 0) return false;

            if (!TryScanTopLevelScalars(sourceText, tokens, out var replacements))
                return false;

            if (replacements.Count != tokens.Count)
                return false;

            replacements.Sort((a, b) => a.Start.CompareTo(b.Start));
            var sb = new StringBuilder(sourceText.Length + 64);
            int cursor = 0;
            for (int i = 0; i < replacements.Count; i++)
            {
                var rep = replacements[i];
                if (rep.Start < cursor) return false;
                sb.Append(sourceText, cursor, rep.Start - cursor);
                sb.Append(rep.Replacement);
                cursor = rep.Start + rep.Length;
            }
            sb.Append(sourceText, cursor, sourceText.Length - cursor);

            string candidate = sb.ToString();
            if (!CesiumJson.TryDeserialize(candidate, out object parsed) || !(parsed is Dictionary<string, object>))
                return false;

            patchedText = candidate;
            return true;
        }

        /// <summary>将受支持的标量值格式化为 JSON 字面量；非标量返回 null。</summary>
        public static string FormatScalarToken(object value)
        {
            if (value == null) return "null";
            if (value is bool b) return b ? "true" : "false";
            if (value is Enum) return QuoteString(value.ToString());
            if (value is string s) return QuoteString(s);
            if (value is char ch) return QuoteString(ch.ToString());

            if (value is sbyte || value is byte || value is short || value is ushort ||
                value is int || value is uint || value is long || value is ulong)
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            }

            if (value is float f)
            {
                if (float.IsNaN(f) || float.IsInfinity(f)) return null;
                double rounded = Math.Round(f, 4, MidpointRounding.AwayFromZero);
                return rounded.ToString("0.######", CultureInfo.InvariantCulture);
            }

            if (value is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) return null;
                double rounded = Math.Round(d, 6, MidpointRounding.AwayFromZero);
                return rounded.ToString("0.######", CultureInfo.InvariantCulture);
            }

            if (value is decimal dec)
            {
                double rounded = Math.Round((double)dec, 6, MidpointRounding.AwayFromZero);
                return rounded.ToString("0.######", CultureInfo.InvariantCulture);
            }

            return null;
        }

        /// <summary>按 JSON 规则转义字符串。</summary>
        public static string QuoteString(string value)
        {
            if (value == null) return "null";
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static bool TryScanTopLevelScalars(
            string text,
            Dictionary<string, string> targetTokens,
            out List<SpanReplacement> replacements)
        {
            replacements = new List<SpanReplacement>(targetTokens.Count);
            var matchedKeys = new HashSet<string>(StringComparer.Ordinal);

            int pos = 0;
            SkipTrivia(text, ref pos);
            if (pos >= text.Length || text[pos] != '{')
                return false;

            pos++; // enter root object (depth = 1)
            SkipTrivia(text, ref pos);
            if (pos < text.Length && text[pos] == '}')
                return false;

            while (pos < text.Length)
            {
                SkipTrivia(text, ref pos);
                if (pos >= text.Length) return false;
                if (text[pos] == '}') break;
                if (text[pos] != '"') return false;

                if (!TryReadJsonString(text, ref pos, out string key))
                    return false;

                SkipTrivia(text, ref pos);
                if (pos >= text.Length || text[pos] != ':')
                    return false;
                pos++; // consume ':'

                SkipTrivia(text, ref pos);
                if (pos >= text.Length) return false;

                int valueStart = pos;
                if (!TrySkipJsonValue(text, ref pos, out bool isScalar))
                    return false;
                int valueEnd = pos;

                if (targetTokens.TryGetValue(key, out string replacementToken))
                {
                    if (!isScalar) return false;
                    if (!matchedKeys.Add(key)) return false; // duplicate key in JSON
                    replacements.Add(new SpanReplacement
                    {
                        Start = valueStart,
                        Length = valueEnd - valueStart,
                        Replacement = replacementToken
                    });
                }

                SkipTrivia(text, ref pos);
                if (pos >= text.Length) return false;
                if (text[pos] == ',')
                {
                    pos++;
                    continue;
                }
                if (text[pos] == '}')
                {
                    break;
                }
                return false;
            }

            return true;
        }

        private static void SkipTrivia(string text, ref int pos)
        {
            while (pos < text.Length)
            {
                char c = text[pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF')
                {
                    pos++;
                    continue;
                }
                if (c == '/' && pos + 1 < text.Length)
                {
                    char next = text[pos + 1];
                    if (next == '/')
                    {
                        pos += 2;
                        while (pos < text.Length && text[pos] != '\n' && text[pos] != '\r') pos++;
                        continue;
                    }
                    if (next == '*')
                    {
                        pos += 2;
                        while (pos + 1 < text.Length && !(text[pos] == '*' && text[pos + 1] == '/')) pos++;
                        pos = pos + 1 < text.Length ? pos + 2 : text.Length;
                        continue;
                    }
                }
                break;
            }
        }

        private static bool TryReadJsonString(string text, ref int pos, out string value)
        {
            value = null;
            if (pos >= text.Length || text[pos] != '"') return false;
            pos++;
            var sb = new StringBuilder();
            while (pos < text.Length)
            {
                char c = text[pos++];
                if (c == '"')
                {
                    value = sb.ToString();
                    return true;
                }
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }
                if (pos >= text.Length) return false;
                char esc = text[pos++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (pos + 4 > text.Length) return false;
                        if (!int.TryParse(text.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                            return false;
                        sb.Append((char)code);
                        pos += 4;
                        break;
                    default:
                        return false;
                }
            }
            return false;
        }

        private static bool TrySkipJsonValue(string text, ref int pos, out bool isScalar)
        {
            isScalar = false;
            if (pos >= text.Length) return false;
            char c = text[pos];

            if (c == '"')
            {
                isScalar = true;
                return TryReadJsonString(text, ref pos, out _);
            }

            if (c == 't')
            {
                isScalar = true;
                return TryMatchLiteral(text, ref pos, "true");
            }
            if (c == 'f')
            {
                isScalar = true;
                return TryMatchLiteral(text, ref pos, "false");
            }
            if (c == 'n')
            {
                isScalar = true;
                return TryMatchLiteral(text, ref pos, "null");
            }

            if ((c >= '0' && c <= '9') || c == '-')
            {
                int start = pos;
                if (text[pos] == '-') pos++;
                bool hasDigit = false;
                while (pos < text.Length)
                {
                    char d = text[pos];
                    if (d >= '0' && d <= '9') { hasDigit = true; pos++; }
                    else if (d == '.' || d == 'e' || d == 'E' || d == '+' || d == '-') pos++;
                    else break;
                }
                isScalar = hasDigit;
                return hasDigit && pos > start;
            }

            if (c == '{' || c == '[')
            {
                isScalar = false;
                int depth = 0;
                while (pos < text.Length)
                {
                    SkipTrivia(text, ref pos);
                    if (pos >= text.Length) return false;
                    char cur = text[pos];
                    if (cur == '"')
                    {
                        if (!TryReadJsonString(text, ref pos, out _)) return false;
                        continue;
                    }
                    if (cur == '{' || cur == '[')
                    {
                        depth++;
                        pos++;
                        continue;
                    }
                    if (cur == '}' || cur == ']')
                    {
                        depth--;
                        pos++;
                        if (depth == 0) return true;
                        continue;
                    }
                    pos++;
                }
                return false;
            }

            return false;
        }

        private static bool TryMatchLiteral(string text, ref int pos, string literal)
        {
            if (pos + literal.Length > text.Length) return false;
            if (string.CompareOrdinal(text, pos, literal, 0, literal.Length) != 0) return false;
            pos += literal.Length;
            return true;
        }
    }
}
