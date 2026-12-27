using System;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>
    /// 3D 粒子与战斗场景特效贴图替换（VfxTexture:&lt;TextureName&gt;）的纯逻辑辅助（无 Unity 依赖）。
    /// </summary>
    public static class VfxTextureLogic
    {
        private const string TargetPrefix = "VfxTexture:";
        private const string InstanceSuffix = " (Instance)";

        private static readonly string[] ImageExtensions =
        {
            ".png", ".jpg", ".jpeg", ".tga", ".psd", ".webp", ".bmp"
        };

        /// <summary>
        /// 解析 VfxTexture:&lt;OriginalTextureName&gt; 目标，返回归一化后的贴图名。
        /// </summary>
        public static bool TryParseTarget(string target, out string normalizedTextureName)
        {
            normalizedTextureName = "";
            if (string.IsNullOrWhiteSpace(target)
                || !target.StartsWith(TargetPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string spec = target.Substring(TargetPrefix.Length).Trim();
            if (spec.Length == 0) return false;
            if (spec.IndexOf('/') >= 0 || spec.IndexOf('\\') >= 0 || spec.IndexOf(':') >= 0)
                return false;

            string norm = NormalizeTextureName(spec);
            if (norm.Length == 0) return false;
            normalizedTextureName = norm;
            return true;
        }

        /// <summary>
        /// 归一化 Unity 贴图名：去除首尾空白、反复剥离 " (Instance)" 与常见图片扩展名（.png/.jpg/.tga 等）。
        /// </summary>
        public static string NormalizeTextureName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();

            while (s.Length > InstanceSuffix.Length
                   && s.EndsWith(InstanceSuffix, StringComparison.OrdinalIgnoreCase))
            {
                s = s.Substring(0, s.Length - InstanceSuffix.Length).TrimEnd();
            }

            for (int i = 0; i < ImageExtensions.Length; i++)
            {
                string ext = ImageExtensions[i];
                if (s.Length > ext.Length && s.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                {
                    s = s.Substring(0, s.Length - ext.Length).TrimEnd();
                    break;
                }
            }

            return s;
        }

        /// <summary>
        /// 规范化可选 Shader 属性名（如 "_MainTex" / "_BaseMap"）；留空表示自动匹配全部贴图属性。
        /// </summary>
        public static string NormalizePropertyName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            return raw.Trim();
        }

        /// <summary>
        /// 计算替换 SpriteRenderer.sprite 时所需的 PixelsPerUnit，
        /// 保持替换后精灵的世界高度与原版 sprite.bounds.size.y 一致（适配 BattleQuadTexture 等按 bounds 缩放的特效）。
        /// </summary>
        public static float ComputeSpritePixelsPerUnit(
            float originalBoundsHeight,
            int replacementPixelHeight,
            float fallbackPpu = 100f)
        {
            if (replacementPixelHeight <= 0)
                return fallbackPpu > 0f ? fallbackPpu : 100f;
            if (originalBoundsHeight > 0.0001f && !float.IsNaN(originalBoundsHeight) && !float.IsInfinity(originalBoundsHeight))
            {
                float ppu = replacementPixelHeight / originalBoundsHeight;
                if (ppu > 0.0001f && !float.IsNaN(ppu) && !float.IsInfinity(ppu))
                    return ppu;
            }
            return fallbackPpu > 0f ? fallbackPpu : 100f;
        }

        /// <summary>
        /// 按原精灵 rect 与 pivot 计算归一化锚点（[0, 1]，异常尺寸回退 0.5, 0.5）。
        /// </summary>
        public static void ComputeNormalizedPivot(
            float rectWidth,
            float rectHeight,
            float pivotX,
            float pivotY,
            out float normX,
            out float normY)
        {
            if (rectWidth > 0.0001f && rectHeight > 0.0001f
                && !float.IsNaN(rectWidth) && !float.IsNaN(rectHeight))
            {
                normX = pivotX / rectWidth;
                normY = pivotY / rectHeight;
                if (float.IsNaN(normX) || float.IsInfinity(normX)) normX = 0.5f;
                if (float.IsNaN(normY) || float.IsInfinity(normY)) normY = 0.5f;
                return;
            }
            normX = 0.5f;
            normY = 0.5f;
        }
    }
}
