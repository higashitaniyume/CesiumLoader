using System;
using System.Collections.Generic;

namespace GameStallDetectorMod
{
    /// <summary>
    /// 从异常堆栈里归类最可疑的来源（第三方模组 / CesiumLoader SDK / 游戏本体 / Unity 引擎），
    /// 帮助在软卡死发生时快速区分责任边界。
    /// </summary>
    public static class StackSuspectClassifier
    {
        private static readonly string[] IgnoredNamespaces =
        {
            "System.",
            "Microsoft.",
            "UnityEngine.",
            "Unity.",
            "Cysharp.Threading.Tasks.",
            "Mono.",
            "mscorlib",
            "DelegateList",
            "GameStallDetectorMod.",
        };

        private static readonly string[] KnownGamePrefixes =
        {
            "GameLogic.",
            "Core.",
            "UI.",
            "Tools.",
            "FairyGUI.",
            "SinglePlayer.",
            "App.",
            "BnSdk.",
            "CriWare.",
            "party.",
            "Spine.",
            "DG.Tweening.",
            "Render.",
        };

        public static string Classify(string stackTrace, string message = null)
        {
            string combined = string.IsNullOrEmpty(stackTrace) ? (message ?? "") : stackTrace;
            if (string.IsNullOrWhiteSpace(combined))
                return "未知来源";

            string firstGameFrame = null;
            string firstSdkFrame = null;
            var lines = combined.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string typePrefix = ExtractTypePrefix(lines[i]);
                if (string.IsNullOrEmpty(typePrefix)) continue;

                if (StartsWithAny(typePrefix, IgnoredNamespaces))
                    continue;

                if (typePrefix.StartsWith("CesiumLoader.", StringComparison.Ordinal))
                {
                    if (firstSdkFrame == null) firstSdkFrame = TrimRootNamespace(typePrefix);
                    continue;
                }

                if (StartsWithAny(typePrefix, KnownGamePrefixes))
                {
                    if (firstGameFrame == null) firstGameFrame = TrimRootNamespace(typePrefix);
                    continue;
                }

                // 既不是系统/Unity/SDK，也不是已知游戏命名空间，大概率是具体模组命名空间
                return "模组(" + TrimRootNamespace(typePrefix) + ")";
            }

            if (firstSdkFrame != null)
                return "加载器SDK(" + firstSdkFrame + ")";
            if (firstGameFrame != null)
                return "游戏本体(" + firstGameFrame + ")";

            return "引擎/运行时";
        }

        private static string ExtractTypePrefix(string rawLine)
        {
            if (string.IsNullOrWhiteSpace(rawLine)) return null;
            string line = rawLine.Trim();

            // 兼容 "at Foo.Bar.Baz (...)" 与 Unity IL2CPP 格式 "Foo.Bar:Baz(...)"
            if (line.StartsWith("at ", StringComparison.Ordinal))
                line = line.Substring(3).TrimStart();
            else if (line.StartsWith("在 ", StringComparison.Ordinal))
                line = line.Substring(2).TrimStart();

            int paren = line.IndexOf('(');
            if (paren > 0) line = line.Substring(0, paren);
            int colon = line.IndexOf(':');
            if (colon > 0) line = line.Substring(0, colon);

            line = line.Trim();
            if (line.Length == 0) return null;
            return line;
        }

        private static string TrimRootNamespace(string fullSymbol)
        {
            int dot = fullSymbol.IndexOf('.');
            if (dot <= 0) return fullSymbol;
            int secondDot = fullSymbol.IndexOf('.', dot + 1);
            if (secondDot > 0)
                return fullSymbol.Substring(0, secondDot);
            return fullSymbol.Substring(0, dot);
        }

        private static bool StartsWithAny(string value, IReadOnlyList<string> prefixes)
        {
            for (int i = 0; i < prefixes.Count; i++)
            {
                if (value.StartsWith(prefixes[i], StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
