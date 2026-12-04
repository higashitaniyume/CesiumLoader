using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace CesiumLoader.ContentPatcher
{
    public sealed class ContentTokenContext
    {
        private readonly Dictionary<string, string> _tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public void Set(string key, string value)
        {
            if (!string.IsNullOrWhiteSpace(key))
                _tokens[key.Trim()] = value ?? "";
        }

        public bool TryGet(string key, out string value)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                value = "";
                return false;
            }
            return _tokens.TryGetValue(key.Trim(), out value);
        }

        public ContentTokenContext Clone()
        {
            var copy = new ContentTokenContext();
            foreach (var kv in _tokens) copy._tokens[kv.Key] = kv.Value;
            return copy;
        }
    }

    public static class ContentConditionEvaluator
    {
        private static readonly Regex TokenPattern = new Regex(@"\{\{([A-Za-z0-9_.:-]+)\}\}", RegexOptions.Compiled);

        public static string ResolveTokens(string input, ContentTokenContext ctx)
        {
            if (string.IsNullOrEmpty(input) || ctx == null || input.IndexOf("{{", StringComparison.Ordinal) < 0)
                return input ?? "";

            string current = input;
            for (int pass = 0; pass < 4; pass++)
            {
                bool replaced = false;
                string next = TokenPattern.Replace(current, match =>
                {
                    string name = match.Groups[1].Value;
                    if (ctx.TryGet(name, out string val))
                    {
                        replaced = true;
                        return val ?? "";
                    }
                    return match.Value;
                });
                current = next;
                if (!replaced || current.IndexOf("{{", StringComparison.Ordinal) < 0) break;
            }
            return current;
        }

        public static bool MatchesWhen(IDictionary<string, string> when, ContentTokenContext ctx)
        {
            if (when == null || when.Count == 0) return true;
            foreach (var pair in when)
            {
                if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                string key = pair.Key.Trim();
                bool negate = false;
                if (key.StartsWith("!", StringComparison.Ordinal))
                {
                    negate = true;
                    key = key.Substring(1).Trim();
                }

                // 若 key 含 {{Token}} 则先求值，否则作为 token 名查表
                string actual = key.IndexOf("{{", StringComparison.Ordinal) >= 0
                    ? ResolveTokens(key, ctx)
                    : (ctx != null && ctx.TryGet(key, out string v) ? v : "");

                string expectedExpr = ResolveTokens(pair.Value ?? "", ctx);
                bool matched = MatchesValueExpression(actual, expectedExpr);
                if (negate) matched = !matched;
                if (!matched) return false;
            }
            return true;
        }

        private static bool MatchesValueExpression(string actual, string expectedExpr)
        {
            string normActual = (actual ?? "").Trim();
            if (string.IsNullOrEmpty(expectedExpr))
                return normActual.Length == 0;

            string[] parts = expectedExpr.Split(',');
            bool hasPositive = false;
            bool positiveMatched = false;

            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i].Trim();
                if (token.Length == 0) continue;
                if (token.StartsWith("!", StringComparison.Ordinal))
                {
                    string forbidden = token.Substring(1).Trim();
                    if (string.Equals(normActual, forbidden, StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                else
                {
                    hasPositive = true;
                    if (string.Equals(normActual, token, StringComparison.OrdinalIgnoreCase))
                        positiveMatched = true;
                }
            }

            return !hasPositive || positiveMatched;
        }
    }
}
