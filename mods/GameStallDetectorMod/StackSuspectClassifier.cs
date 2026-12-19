using System;
using System.Collections.Generic;

namespace GameStallDetectorMod
{
    /// <summary>
    /// 从异常堆栈里归类最可疑的来源（外来热更补丁 / 第三方模组 / CesiumLoader SDK / 游戏本体 / Unity 引擎），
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

        private static readonly HashSet<string> KnownGameGlobalTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "App",
            "AppLauncher",
            "BattleShowDirector",
            "BnSdkManager",
            "CardView",
            "CharacterHandle",
            "DiceController",
            "DynamicResolution",
            "EnvLightingController",
            "GMConfig",
            "GuideLogic",
            "StaticConfigure",
            "StaticGlobalData",
            "SteamPlatform",
            "VerifyStaticConfig",
            "WwiseAudioBehaviour",
            "WwiseAudioClip",
            "WwiseAudioTrack",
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
                if (!TryExtractFrame(lines[i], out string typePrefix, out bool hadColon))
                    continue;

                if (StartsWithAny(typePrefix, IgnoredNamespaces))
                    continue;

                // 优先识别注入到游戏命名空间或全局命名空间的外来静态 IL 补丁帧
                // （如 GameLogic.BattleLogicPatch / Core.Scene.SceneManagerPatch / StaticConfigurePatch / GameLogic.Api），
                // 必须在 KnownGamePrefixes 之前判定，避免跳过后把责任错归给调用链下方的合法模组。
                string declaringType = ExtractDeclaringTypeName(typePrefix, hadColon);
                if (IsForeignRuntimePatchType(declaringType))
                    return "外来热更补丁(" + declaringType + ")";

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

                if (IsKnownGameGlobalType(declaringType))
                {
                    if (firstGameFrame == null) firstGameFrame = declaringType;
                    continue;
                }

                // 既不是系统/Unity/SDK，也不是已知游戏命名空间/全局游戏类，大概率是具体模组命名空间
                return "模组(" + TrimRootNamespace(typePrefix) + ")";
            }

            if (firstSdkFrame != null)
                return "加载器SDK(" + firstSdkFrame + ")";
            if (firstGameFrame != null)
                return "游戏本体(" + firstGameFrame + ")";

            return "引擎/运行时";
        }

        private static bool TryExtractFrame(string rawLine, out string typePrefix, out bool hadColon)
        {
            typePrefix = null;
            hadColon = false;
            if (string.IsNullOrWhiteSpace(rawLine)) return false;

            string line = rawLine.Trim();
            if (line.StartsWith("---", StringComparison.Ordinal) ||
                line.StartsWith("Rethrow as ", StringComparison.Ordinal))
                return false;

            // 兼容 "at Foo.Bar.Baz (...)" 与 Unity IL2CPP 格式 "Foo.Bar:Baz(...)"
            if (line.StartsWith("at ", StringComparison.Ordinal))
                line = line.Substring(3).TrimStart();
            else if (line.StartsWith("在 ", StringComparison.Ordinal))
                line = line.Substring(2).TrimStart();

            int paren = line.IndexOf('(');
            if (paren > 0) line = line.Substring(0, paren);
            int colon = line.IndexOf(':');
            if (colon > 0)
            {
                line = line.Substring(0, colon);
                hadColon = true;
            }

            line = line.Trim();
            if (line.Length == 0) return false;
            typePrefix = line;
            return true;
        }

        private static string ExtractDeclaringTypeName(string symbol, bool hadColon)
        {
            if (string.IsNullOrEmpty(symbol)) return string.Empty;
            string work = symbol;

            int plus = work.IndexOf('+');
            if (plus > 0)
            {
                work = work.Substring(0, plus);
            }
            else if (!hadColon)
            {
                int lastDot = work.LastIndexOf('.');
                if (lastDot > 0) work = work.Substring(0, lastDot);
            }

            int genericTick = work.IndexOf('`');
            if (genericTick > 0) work = work.Substring(0, genericTick);

            return work;
        }

        private static bool IsForeignRuntimePatchType(string declaringType)
        {
            if (string.IsNullOrEmpty(declaringType)) return false;
            if (declaringType.StartsWith("__Cesium", StringComparison.Ordinal) ||
                declaringType.StartsWith("CesiumLoader.", StringComparison.Ordinal) ||
                declaringType.StartsWith("ContentPatcher", StringComparison.Ordinal))
                return false;

            if (string.Equals(declaringType, "GameLogic.Api", StringComparison.Ordinal))
                return true;

            if (!declaringType.EndsWith("Patch", StringComparison.Ordinal))
                return false;

            // 仅把落在游戏既有命名空间或全局命名空间的 *Patch 归类为外来热更补丁，
            // 避免把独立命名空间的正常模组类误报为热更补丁。
            return declaringType.IndexOf('.') < 0 || StartsWithAny(declaringType, KnownGamePrefixes);
        }

        private static bool IsKnownGameGlobalType(string declaringType)
        {
            if (string.IsNullOrEmpty(declaringType) || declaringType.IndexOf('.') >= 0)
                return false;
            if (KnownGameGlobalTypes.Contains(declaringType))
                return true;
            return declaringType.EndsWith("Configure", StringComparison.Ordinal);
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
