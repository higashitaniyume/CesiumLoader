using System;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>BattleStage:&lt;HeroId&gt;[:&lt;SkinId&gt;] 与 VfxAnim:&lt;PrefabName&gt;、AnimatedTexture:&lt;Key&gt; 的纯逻辑解析工具。</summary>
    public static class BattleStageLogic
    {
        private const string Prefix = "BattleStage:";

        public static bool TryParseTarget(string target, out int heroId, out int skinId, out bool isWildcard)
        {
            heroId = 0;
            skinId = 0;
            isWildcard = false;
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string spec = target.Substring(Prefix.Length).Trim();
            if (spec.Length == 0) return false;
            if (string.Equals(spec, "*", StringComparison.Ordinal) || string.Equals(spec, "Any", StringComparison.OrdinalIgnoreCase))
            {
                isWildcard = true;
                return true;
            }

            int colon = spec.IndexOf(':');
            if (colon > 0)
            {
                string hStr = spec.Substring(0, colon).Trim();
                string sStr = spec.Substring(colon + 1).Trim();
                if (!int.TryParse(hStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                    return false;
                if (sStr.Length > 0 && !int.TryParse(sStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out skinId))
                    return false;
                if (skinId < 0) return false;
                return true;
            }

            if (!int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                return false;
            return true;
        }

        public static bool MatchesBattle(
            int ruleHeroId,
            int ruleSkinId,
            bool isWildcard,
            BattleAnimRole role,
            BattleRuntimeContext battle)
        {
            if (battle == null || !battle.Active) return false;
            if (isWildcard) return true;
            return battle.MatchesHeroAndSkin(ruleHeroId, ruleSkinId, role);
        }

        /// <summary>计算 BattleStage 匹配特异度（精确皮肤 &gt; 指定角色 &gt; 通配；限定阵营加分）。</summary>
        public static int ComputeSpecificity(int ruleHeroId, int ruleSkinId, bool isWildcard, BattleAnimRole role)
        {
            int score = 0;
            if (!isWildcard) score += 10;
            if (ruleSkinId > 0) score += 5;
            if (role == BattleAnimRole.Attacker || role == BattleAnimRole.Defender) score += 2;
            return score;
        }

        public static bool IsUsmPath(string path)
        {
            return !string.IsNullOrWhiteSpace(path)
                && path.Trim().EndsWith(".usm", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>VfxAnim:&lt;PrefabName&gt;[/&lt;ChildName&gt;] 的纯逻辑解析与归一化工具。</summary>
    public static class VfxAnimLogic
    {
        private const string Prefix = "VfxAnim:";
        private const string CloneSuffix = "(Clone)";

        public static bool TryParseTarget(string target, out string normalizedPrefabName, out string childFilter)
        {
            normalizedPrefabName = "";
            childFilter = "";
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string spec = target.Substring(Prefix.Length).Trim();
            if (spec.Length == 0) return false;

            int slash = spec.IndexOf('/');
            string prefabRaw = slash >= 0 ? spec.Substring(0, slash) : spec;
            string childRaw = slash >= 0 ? spec.Substring(slash + 1).Trim() : "";

            string norm = NormalizePrefabName(prefabRaw);
            if (norm.Length == 0) return false;

            normalizedPrefabName = norm;
            childFilter = childRaw;
            return true;
        }

        public static string NormalizePrefabName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            while (s.Length > CloneSuffix.Length && s.EndsWith(CloneSuffix, StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - CloneSuffix.Length).TrimEnd();
            }
            return s;
        }
    }

    /// <summary>AnimatedTexture:&lt;AssetKey&gt; 目标解析与动画帧推进纯逻辑工具。</summary>
    public static class AnimatedTextureLogic
    {
        private const string Prefix = "AnimatedTexture:";

        public static bool TryParseTarget(string target, out string assetKey)
        {
            assetKey = "";
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string key = target.Substring(Prefix.Length).Trim();
            if (key.Length == 0) return false;
            assetKey = key;
            return true;
        }
    }
}
