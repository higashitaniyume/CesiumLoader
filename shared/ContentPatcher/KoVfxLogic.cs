using System;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    public enum KoVfxElementKind
    {
        BurstRing = 0,
        CometTrail = 1,
        SkyFlash = 2,
        Sprite = 3,
    }

    public sealed class KoVfxElementEntry
    {
        /// <summary>BurstRing（起爆环）| CometTrail（彗星轨迹）| SkyFlash（天际星闪）| Sprite（自定义贴图）。</summary>
        public string Kind { get; set; } = "BurstRing";
        /// <summary>可选内容包相对 PNG 路径（留空使用内置程序化轻量 2D 纹理）。</summary>
        public string Image { get; set; } = "";
        public float DelaySec { get; set; }
        public float DurationSec { get; set; } = 0.45f;
        public float StartOffsetX { get; set; }
        public float StartOffsetY { get; set; }
        public float EndOffsetX { get; set; }
        public float EndOffsetY { get; set; }
        public float ArcHeight { get; set; }
        public float StartScale { get; set; } = 0.25f;
        public float EndScale { get; set; } = 2.4f;
        public float StartRotation { get; set; }
        public float EndRotation { get; set; }
        /// <summary>十六进制颜色（#RGB / #RRGGBB / #RRGGBBAA），默认 #FFFFFF。</summary>
        public string Color { get; set; } = "#FFFFFF";
        public float Alpha { get; set; } = 1.0f;
        public int SortingOrder { get; set; } = 200;
        /// <summary>CometTrail 拖尾残影数量（0..16，默认 6）。</summary>
        public int TrailCount { get; set; } = 6;
    }

    public sealed class KoSfxCueEntry
    {
        public double TimeSec { get; set; }
        public string Sfx { get; set; } = "";
        public float? Volume { get; set; }
        public string Channel { get; set; } = "Sfx";
    }

    public readonly struct CompiledKoVfxElement
    {
        public KoVfxElementKind Kind { get; }
        public string ImagePath { get; }
        public float DelaySec { get; }
        public float DurationSec { get; }
        public float StartOffsetX { get; }
        public float StartOffsetY { get; }
        public float EndOffsetX { get; }
        public float EndOffsetY { get; }
        public float ArcHeight { get; }
        public float StartScale { get; }
        public float EndScale { get; }
        public float StartRotation { get; }
        public float EndRotation { get; }
        public float R { get; }
        public float G { get; }
        public float B { get; }
        public float Alpha { get; }
        public int SortingOrder { get; }
        public int TrailCount { get; }

        public CompiledKoVfxElement(
            KoVfxElementKind kind,
            string imagePath,
            float delaySec,
            float durationSec,
            float startOffsetX,
            float startOffsetY,
            float endOffsetX,
            float endOffsetY,
            float arcHeight,
            float startScale,
            float endScale,
            float startRotation,
            float endRotation,
            float r,
            float g,
            float b,
            float alpha,
            int sortingOrder,
            int trailCount)
        {
            Kind = kind;
            ImagePath = imagePath ?? "";
            DelaySec = delaySec;
            DurationSec = durationSec;
            StartOffsetX = startOffsetX;
            StartOffsetY = startOffsetY;
            EndOffsetX = endOffsetX;
            EndOffsetY = endOffsetY;
            ArcHeight = arcHeight;
            StartScale = startScale;
            EndScale = endScale;
            StartRotation = startRotation;
            EndRotation = endRotation;
            R = r;
            G = g;
            B = b;
            Alpha = alpha;
            SortingOrder = sortingOrder;
            TrailCount = trailCount;
        }
    }

    public readonly struct CompiledKoSfxCue
    {
        public double TimeSec { get; }
        public string SfxPath { get; }
        public float Volume { get; }
        public bool IsVoice { get; }

        public CompiledKoSfxCue(double timeSec, string sfxPath, float volume, bool isVoice)
        {
            TimeSec = timeSec;
            SfxPath = sfxPath ?? "";
            Volume = volume;
            IsVoice = isVoice;
        }
    }

    /// <summary>斩杀 KO 击飞 2D 特效（KoVfx:&lt;HeroId&gt;[:&lt;SkinId&gt;]）与延时双声效的纯逻辑引擎（不修改敌方 BattleActor Transform/Scale）。</summary>
    public static class KoVfxLogic
    {
        private const string Prefix = "KoVfx:";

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
                if (!int.TryParse(spec.Substring(0, colon).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                    return false;
                string sStr = spec.Substring(colon + 1).Trim();
                if (sStr.Length > 0 && !int.TryParse(sStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out skinId))
                    return false;
                return skinId >= 0;
            }

            if (!int.TryParse(spec, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                return false;
            return true;
        }

        public static bool TryParseKind(string raw, out KoVfxElementKind kind)
        {
            kind = KoVfxElementKind.BurstRing;
            if (string.IsNullOrWhiteSpace(raw)) return true;

            string t = raw.Trim();
            if (string.Equals(t, "BurstRing", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Ring", StringComparison.OrdinalIgnoreCase))
            {
                kind = KoVfxElementKind.BurstRing;
                return true;
            }
            if (string.Equals(t, "CometTrail", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Comet", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Trail", StringComparison.OrdinalIgnoreCase))
            {
                kind = KoVfxElementKind.CometTrail;
                return true;
            }
            if (string.Equals(t, "SkyFlash", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "StarFlash", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Flash", StringComparison.OrdinalIgnoreCase))
            {
                kind = KoVfxElementKind.SkyFlash;
                return true;
            }
            if (string.Equals(t, "Sprite", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "Image", StringComparison.OrdinalIgnoreCase))
            {
                kind = KoVfxElementKind.Sprite;
                return true;
            }
            return false;
        }

        public static List<CompiledKoVfxElement> CompileElements(
            IList<KoVfxElementEntry> rawList,
            Action<string> onWarning = null)
        {
            if (rawList == null || rawList.Count == 0) return null;
            var result = new List<CompiledKoVfxElement>(rawList.Count);
            for (int i = 0; i < rawList.Count; i++)
            {
                var item = rawList[i];
                if (item == null) continue;
                if (!TryParseKind(item.Kind, out var kind))
                {
                    onWarning?.Invoke($"KoVfx Kind 无法识别，已跳过: {item.Kind}");
                    continue;
                }

                string imgPath = "";
                if (!string.IsNullOrWhiteSpace(item.Image))
                {
                    try { imgPath = ContentPackRules.NormalizeRelativePath(item.Image); }
                    catch (ArgumentException ex)
                    {
                        onWarning?.Invoke($"KoVfx Image 路径非法 ({item.Image}): {ex.Message}");
                    }
                }

                float delay = ClampFinite(item.DelaySec, 0f, 10f, 0f);
                float dur = ClampFinite(item.DurationSec, 0.05f, 10f, 0.45f);
                float startScale = ClampFinite(item.StartScale, 0f, 50f, 0.25f);
                float endScale = ClampFinite(item.EndScale, 0f, 50f, 2.4f);
                float alpha = ClampFinite(item.Alpha, 0f, 1f, 1f);
                int trailCount = item.TrailCount < 0 ? 0 : (item.TrailCount > 16 ? 16 : item.TrailCount);

                float r = 1f, g = 1f, b = 1f;
                if (!string.IsNullOrWhiteSpace(item.Color) && !AnimHitCueLogic.TryParseHexColor(item.Color, out r, out g, out b))
                {
                    onWarning?.Invoke($"KoVfx Color 格式非法，回退白色: {item.Color}");
                    r = 1f; g = 1f; b = 1f;
                }

                result.Add(new CompiledKoVfxElement(
                    kind,
                    imgPath,
                    delay,
                    dur,
                    ClampFinite(item.StartOffsetX, -50f, 50f, 0f),
                    ClampFinite(item.StartOffsetY, -50f, 50f, 0f),
                    ClampFinite(item.EndOffsetX, -50f, 50f, 0f),
                    ClampFinite(item.EndOffsetY, -50f, 50f, 0f),
                    ClampFinite(item.ArcHeight, -30f, 30f, 0f),
                    startScale,
                    endScale,
                    ClampFinite(item.StartRotation, -3600f, 3600f, 0f),
                    ClampFinite(item.EndRotation, -3600f, 3600f, 0f),
                    r,
                    g,
                    b,
                    alpha,
                    item.SortingOrder,
                    trailCount));
            }
            return result.Count > 0 ? result : null;
        }

        public static List<CompiledKoSfxCue> CompileSfxCues(
            IList<KoSfxCueEntry> koSfx,
            IList<AnimHitCueEntry> hitCues,
            Action<string> onWarning = null)
        {
            var list = new List<CompiledKoSfxCue>();
            if (koSfx != null)
            {
                for (int i = 0; i < koSfx.Count; i++)
                {
                    var s = koSfx[i];
                    if (s == null || string.IsNullOrWhiteSpace(s.Sfx)) continue;
                    if (double.IsNaN(s.TimeSec) || double.IsInfinity(s.TimeSec) || s.TimeSec < 0.0)
                    {
                        onWarning?.Invoke($"KoSfx TimeSec 非法，已跳过: {s.TimeSec}");
                        continue;
                    }
                    try
                    {
                        string path = ContentPackRules.NormalizeRelativePath(s.Sfx);
                        float vol = s.Volume.HasValue ? ClampFinite(s.Volume.Value, 0f, 2f, 1f) : 1f;
                        if (vol <= 0f) continue;
                        bool isVoice = string.Equals((s.Channel ?? "").Trim(), "Voice", StringComparison.OrdinalIgnoreCase);
                        list.Add(new CompiledKoSfxCue(s.TimeSec, path, vol, isVoice));
                    }
                    catch (ArgumentException ex)
                    {
                        onWarning?.Invoke($"KoSfx Sfx 路径非法 ({s.Sfx}): {ex.Message}");
                    }
                }
            }
            if (hitCues != null)
            {
                var compiled = AnimHitCueLogic.CompileCues(hitCues, null, 30f, onWarning);
                if (compiled != null)
                {
                    for (int i = 0; i < compiled.Count; i++)
                    {
                        if (compiled[i].HasSfx)
                            list.Add(new CompiledKoSfxCue(compiled[i].TimeSec, compiled[i].SfxPath, compiled[i].Volume, compiled[i].IsVoiceChannel));
                    }
                }
            }

            if (list.Count == 0) return null;
            list.Sort((a, b) => a.TimeSec.CompareTo(b.TimeSec));
            return list;
        }

        /// <summary>
        /// 按归一化进度 t∈[0,1] 与击飞方向 sign(+1/-1) 计算元素局部偏移、缩放、旋转与透明度。
        /// 保证不修改敌方 BattleActor 自身 Transform/Scale。
        /// </summary>
        public static void EvaluateElement(
            in CompiledKoVfxElement elem,
            float normalizedT,
            float directionSign,
            out float offsetX,
            out float offsetY,
            out float scale,
            out float rotationDeg,
            out float alpha)
        {
            float t = normalizedT < 0f ? 0f : (normalizedT > 1f ? 1f : normalizedT);
            float dir = directionSign >= 0f ? 1f : -1f;

            float moveT = elem.Kind == KoVfxElementKind.BurstRing
                ? (1f - (1f - t) * (1f - t)) // EaseOutQuad
                : t;
            float sx = elem.StartOffsetX * dir;
            float ex = elem.EndOffsetX * dir;
            offsetX = sx + (ex - sx) * moveT;
            float arc = 4f * elem.ArcHeight * t * (1f - t);
            offsetY = elem.StartOffsetY + (elem.EndOffsetY - elem.StartOffsetY) * moveT + arc;
            rotationDeg = elem.StartRotation + (elem.EndRotation - elem.StartRotation) * t;

            if (elem.Kind == KoVfxElementKind.BurstRing)
            {
                float ease = 1f - (1f - t) * (1f - t);
                scale = elem.StartScale + (elem.EndScale - elem.StartScale) * ease;
                alpha = elem.Alpha * (1f - t) * (1f - t);
            }
            else if (elem.Kind == KoVfxElementKind.SkyFlash)
            {
                // 快速绽放 (0..0.22) 后平滑收束闪灭 (0.22..1.0)
                float pulse = t < 0.22f
                    ? (t / 0.22f)
                    : (1f - (t - 0.22f) / 0.78f);
                pulse = pulse < 0f ? 0f : (pulse > 1f ? 1f : pulse);
                scale = elem.StartScale + (elem.EndScale - elem.StartScale) * pulse;
                alpha = elem.Alpha * pulse;
            }
            else if (elem.Kind == KoVfxElementKind.CometTrail)
            {
                scale = elem.StartScale + (elem.EndScale - elem.StartScale) * t;
                float fadeOut = t > 0.75f ? (1f - (t - 0.75f) / 0.25f) : 1f;
                alpha = elem.Alpha * (fadeOut < 0f ? 0f : fadeOut);
            }
            else
            {
                scale = elem.StartScale + (elem.EndScale - elem.StartScale) * t;
                alpha = elem.Alpha * (1f - t * t);
            }
        }

        private static float ClampFinite(float v, float min, float max, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
