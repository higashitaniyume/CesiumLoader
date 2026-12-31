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

        /// <summary>
        /// 从相机 cullingMask 解析渲染层索引（如 PKCamera cullingMask=64 → Layer 6）。
        /// 若掩码为 0 则回退 fallbackLayer；若掩码包含 fallbackLayer 则优先使用它，否则取最低置位层。
        /// </summary>
        public static int ResolveLayerFromMask(int cullingMask, int fallbackLayer = 6)
        {
            int safeFallback = fallbackLayer >= 0 && fallbackLayer < 32 ? fallbackLayer : 0;
            if (cullingMask == 0) return safeFallback;
            if ((cullingMask & (1 << safeFallback)) != 0) return safeFallback;
            for (int bit = 0; bit < 32; bit++)
            {
                if ((cullingMask & (1 << bit)) != 0) return bit;
            }
            return safeFallback;
        }

        /// <summary>计算指定深度处的相机视口世界宽高，同时兼容正交相机与透视相机。</summary>
        public static void ComputeCameraViewportSize(
            bool orthographic,
            float orthographicSize,
            float fieldOfViewDeg,
            float distance,
            float aspect,
            out float worldW,
            out float worldH)
        {
            float safeAspect = aspect > 0.001f && !float.IsNaN(aspect) && !float.IsInfinity(aspect)
                ? aspect
                : (16f / 9f);
            if (orthographic)
            {
                worldH = Math.Max(0.001f, orthographicSize * 2f);
            }
            else
            {
                float safeDist = Math.Max(0.1f, Math.Abs(distance));
                float clampedFov = fieldOfViewDeg > 1f && fieldOfViewDeg < 179f ? fieldOfViewDeg : 60f;
                worldH = 2f * safeDist * (float)Math.Tan(clampedFov * 0.5 * (Math.PI / 180.0));
            }
            worldW = worldH * safeAspect;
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

        /// <summary>仅读取 PNG 文件头 IHDR（前 24 字节）提取原始像素宽高，无需整图解码。</summary>
        public static bool TryReadPngDimensions(byte[] data, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (data == null || data.Length < 24) return false;
            // PNG signature: 89 50 4E 47 0D 0A 1A 0A
            if (data[0] != 0x89 || data[1] != 0x50 || data[2] != 0x4E || data[3] != 0x47
                || data[4] != 0x0D || data[5] != 0x0A || data[6] != 0x1A || data[7] != 0x0A)
                return false;
            // IHDR chunk type at offset 12..15
            if (data[12] != 0x49 || data[13] != 0x48 || data[14] != 0x44 || data[15] != 0x52)
                return false;

            uint w = ((uint)data[16] << 24) | ((uint)data[17] << 16) | ((uint)data[18] << 8) | data[19];
            uint h = ((uint)data[20] << 24) | ((uint)data[21] << 16) | ((uint)data[22] << 8) | data[23];
            if (w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue) return false;

            width = (int)w;
            height = (int)h;
            return true;
        }

        /// <summary>
        /// 计算动态 UI 贴图在 FairyGUI NTexture 中的逻辑显示尺寸：
        /// 显式 Scale != 1 优先按 Scale 放大；否则若存在同 Key 静态 PNG 则继承其尺寸；否则使用原帧像素尺寸。
        /// </summary>
        public static void ComputeLogicalDisplaySize(
            int frameW,
            int frameH,
            float scale,
            int inheritedW,
            int inheritedH,
            out float dispW,
            out float dispH)
        {
            if (scale > 0f && Math.Abs(scale - 1f) > 0.0001f)
            {
                dispW = frameW * scale;
                dispH = frameH * scale;
            }
            else if (inheritedW > 0 && inheritedH > 0)
            {
                dispW = inheritedW;
                dispH = inheritedH;
            }
            else
            {
                dispW = frameW;
                dispH = frameH;
            }
        }
    }
}
