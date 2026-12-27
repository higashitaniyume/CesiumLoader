using System;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    public enum BornLandTargetKind
    {
        None = 0,
        Hero = 1,
        TextureName = 2
    }

    /// <summary>
    /// 3D 角色出生格地块贴图规则的目标解析与优先级匹配（纯逻辑，无 Unity 依赖）：
    /// - BornLand:&lt;HeroId&gt;               通配该角色所有皮肤
    /// - BornLand:&lt;HeroId&gt;:&lt;SkinItemId&gt;  精确匹配指定皮肤
    /// - BornLand:&lt;LandTexName&gt;          按角色配置 LandTex 贴图名匹配（如 UT_Land_101）
    /// </summary>
    public static class BornLandLogic
    {
        public static long MakeHeroSkinKey(int heroId, int skinId) => ((long)heroId << 32) | (uint)skinId;

        public static BornLandTargetKind TryParseTarget(
            string target,
            out int heroId,
            out int skinId,
            out string textureName)
        {
            heroId = 0;
            skinId = 0;
            textureName = "";
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith("BornLand:", StringComparison.OrdinalIgnoreCase))
                return BornLandTargetKind.None;

            string spec = target.Substring("BornLand:".Length).Trim();
            if (spec.Length == 0) return BornLandTargetKind.None;

            int colon = spec.IndexOf(':');
            if (colon > 0)
            {
                string left = spec.Substring(0, colon).Trim();
                string right = spec.Substring(colon + 1).Trim();
                if (int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) && h > 0
                    && int.TryParse(right, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) && s >= 0)
                {
                    heroId = h;
                    skinId = s;
                    return BornLandTargetKind.Hero;
                }
                return BornLandTargetKind.None;
            }

            if (int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out int heroOnly))
            {
                if (heroOnly <= 0) return BornLandTargetKind.None;
                heroId = heroOnly;
                skinId = 0;
                return BornLandTargetKind.Hero;
            }

            if (spec.IndexOf('/') >= 0 || spec.IndexOf('\\') >= 0 || spec.IndexOf(':') >= 0)
                return BornLandTargetKind.None;

            textureName = spec;
            return BornLandTargetKind.TextureName;
        }

        /// <summary>
        /// 按 精确皮肤 (HeroId:SkinId) → 通配角色 (HeroId) → 贴图名 (LandTex) 的顺序解析匹配规则。
        /// </summary>
        public static T ResolveRule<T>(
            IDictionary<long, T> byHeroSkin,
            IDictionary<string, T> byTextureName,
            int heroId,
            int skinId,
            string landTexName) where T : class
        {
            if (byHeroSkin != null && heroId > 0)
            {
                if (skinId > 0 && byHeroSkin.TryGetValue(MakeHeroSkinKey(heroId, skinId), out var exact))
                    return exact;
                if (byHeroSkin.TryGetValue(MakeHeroSkinKey(heroId, 0), out var wildcard))
                    return wildcard;
            }

            if (byTextureName != null && !string.IsNullOrEmpty(landTexName))
            {
                if (byTextureName.TryGetValue(landTexName, out var byTex))
                    return byTex;
            }

            return null;
        }
    }
}
