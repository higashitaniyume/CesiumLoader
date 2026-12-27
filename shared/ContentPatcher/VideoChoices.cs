using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    internal readonly struct VideoSelection
    {
        public string VideoPath { get; }
        public string VoicePath { get; }
        public float VolumeOverride { get; }

        public VideoSelection(string videoPath, string voicePath, float volumeOverride = 0f)
        {
            VideoPath = videoPath;
            VoicePath = voicePath;
            VolumeOverride = volumeOverride;
        }
    }

    internal sealed class VideoChoices
    {
        private sealed class ResolvedVariant
        {
            public string VideoPath;
            public string VoicePath;
            public float VolumeOverride;
            public double Weight;
        }

        private readonly List<ResolvedVariant> _variants = new List<ResolvedVariant>();
        private readonly List<string> _videos = new List<string>();
        private readonly List<string> _voices = new List<string>();
        private double _totalWeight;

        internal bool HasVariants => _variants.Count > 0;

        internal VideoChoices(string path)
        {
            _videos.Add(path);
        }

        private VideoChoices() { }

        internal static VideoChoices Resolve(
            ContentPatchEntry entry,
            IContentPackSource source,
            ContentTokenContext ctx,
            string resolvedFromFile = null,
            string packId = null,
            List<string> warnings = null)
        {
            if (entry == null || source == null) return null;
            bool hasVariants = entry.Variants?.Count > 0;
            bool hasRandomVideos = entry.RandomVideos?.Count > 0;
            bool hasRandomVoices = entry.RandomVoices?.Count > 0;
            if (!hasVariants && !hasRandomVideos && !hasRandomVoices) return null;

            string packLabel = string.IsNullOrWhiteSpace(packId) ? source.SourceName : packId;
            var result = new VideoChoices();

            if (hasVariants)
            {
                string fallbackVideo = TryResolveFallbackVideo(entry, source, ctx, resolvedFromFile, packLabel, warnings: null);
                ResolveVariants(entry.Variants, result, fallbackVideo, source, ctx, packLabel, warnings);
                if (result._variants.Count > 0)
                    return result;
            }

            AddFiles(entry.RandomVideos, result._videos, source, ctx, audio: false, fieldName: "RandomVideos", packLabel, warnings);
            AddFiles(entry.RandomVoices, result._voices, source, ctx, audio: true, fieldName: "RandomVoices", packLabel, warnings);

            if (result._videos.Count == 0)
            {
                string fallback = TryResolveFallbackVideo(entry, source, ctx, resolvedFromFile, packLabel, warnings);
                if (string.IsNullOrEmpty(fallback)) return null;
                result._videos.Add(fallback);
            }
            return result;
        }

        private static void ResolveVariants(
            List<VideoVariantEntry> variants,
            VideoChoices output,
            string fallbackVideoPath,
            IContentPackSource source,
            ContentTokenContext ctx,
            string packLabel,
            List<string> warnings)
        {
            if (variants == null) return;
            for (int i = 0; i < variants.Count; i++)
            {
                var v = variants[i];
                if (v == null) continue;

                string videoPath = null;
                string rawVideo = ContentConditionEvaluator.ResolveTokens(v.Video ?? "", ctx).Trim();
                if (rawVideo.Length > 0)
                {
                    if (!rawVideo.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
                    {
                        warnings?.Add($"[{packLabel}] Video 规则 Variants[{i}].Video 不支持的文件格式，已跳过: {rawVideo}");
                        continue;
                    }
                    videoPath = source.TryGetPhysicalPath(rawVideo);
                    if (string.IsNullOrEmpty(videoPath))
                    {
                        warnings?.Add($"[{packLabel}] Video 规则 Variants[{i}].Video 文件不存在或路径非法，已跳过: {rawVideo}");
                        continue;
                    }
                }
                else
                {
                    videoPath = fallbackVideoPath;
                    if (string.IsNullOrEmpty(videoPath))
                    {
                        warnings?.Add($"[{packLabel}] Video 规则 Variants[{i}] 未指定有效 Video 且无可用 FromFile 回退，已跳过");
                        continue;
                    }
                }

                string voicePath = null;
                string rawVoice = ContentConditionEvaluator.ResolveTokens(v.Voice ?? "", ctx).Trim();
                if (rawVoice.Length > 0)
                {
                    if (!IsSupportedVoiceExtension(rawVoice))
                    {
                        warnings?.Add($"[{packLabel}] Video 规则 Variants[{i}].Voice 不支持的文件格式，已忽略语音: {rawVoice}");
                    }
                    else
                    {
                        voicePath = source.TryGetPhysicalPath(rawVoice);
                        if (string.IsNullOrEmpty(voicePath))
                            warnings?.Add($"[{packLabel}] Video 规则 Variants[{i}].Voice 文件不存在或路径非法，已忽略语音: {rawVoice}");
                    }
                }

                double weight = (!float.IsNaN(v.Weight) && !float.IsInfinity(v.Weight) && v.Weight > 0f) ? v.Weight : 1.0;
                float vol = (!float.IsNaN(v.Volume) && !float.IsInfinity(v.Volume) && v.Volume > 0f) ? v.Volume : 0f;

                output._variants.Add(new ResolvedVariant
                {
                    VideoPath = videoPath,
                    VoicePath = voicePath,
                    VolumeOverride = vol,
                    Weight = weight
                });
                output._totalWeight += weight;
            }
        }

        private static string TryResolveFallbackVideo(
            ContentPatchEntry entry,
            IContentPackSource source,
            ContentTokenContext ctx,
            string resolvedFromFile,
            string packLabel,
            List<string> warnings)
        {
            string fallbackRelative = resolvedFromFile != null
                ? resolvedFromFile.Trim()
                : ContentConditionEvaluator.ResolveTokens(entry.FromFile ?? "", ctx).Trim();

            if (string.IsNullOrEmpty(fallbackRelative))
            {
                warnings?.Add($"[{packLabel}] Video 规则没有可用的 .usm 文件（Variants/RandomVideos 无有效项且未提供 FromFile），已跳过: {entry.Target}");
                return null;
            }

            if (!fallbackRelative.EndsWith(".usm", StringComparison.OrdinalIgnoreCase))
            {
                warnings?.Add($"[{packLabel}] Video 规则回退 FromFile 必须为 .usm 文件，已跳过: {fallbackRelative}");
                return null;
            }

            string fallback = source.TryGetPhysicalPath(fallbackRelative);
            if (string.IsNullOrEmpty(fallback))
            {
                warnings?.Add($"[{packLabel}] Video 规则回退 FromFile 文件不存在或路径非法，已跳过: {fallbackRelative}");
                return null;
            }
            return fallback;
        }

        private static bool IsSupportedVoiceExtension(string relative)
        {
            return relative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || relative.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddFiles(
            List<string> files,
            List<string> output,
            IContentPackSource source,
            ContentTokenContext ctx,
            bool audio,
            string fieldName,
            string packLabel,
            List<string> warnings)
        {
            if (files == null) return;
            foreach (string file in files)
            {
                if (string.IsNullOrWhiteSpace(file)) continue;
                string relative = ContentConditionEvaluator.ResolveTokens(file, ctx).Trim();
                if (relative.Length == 0) continue;

                bool supported = audio
                    ? IsSupportedVoiceExtension(relative)
                    : relative.EndsWith(".usm", StringComparison.OrdinalIgnoreCase);
                if (!supported)
                {
                    warnings?.Add($"[{packLabel}] Video 规则 {fieldName} 不支持的文件格式，已跳过: {relative}");
                    continue;
                }

                string path = source.TryGetPhysicalPath(relative);
                if (string.IsNullOrEmpty(path))
                {
                    warnings?.Add($"[{packLabel}] Video 规则 {fieldName} 文件不存在或路径非法，已跳过: {relative}");
                    continue;
                }
                output.Add(path);
            }
        }

        internal VideoSelection Pick(Random rng)
        {
            if (_variants.Count > 0)
            {
                ResolvedVariant chosen = PickVariant(rng);
                return new VideoSelection(chosen.VideoPath, chosen.VoicePath, chosen.VolumeOverride);
            }
            return new VideoSelection(PickVideo(rng), PickVoice(rng), 0f);
        }

        private ResolvedVariant PickVariant(Random rng)
        {
            if (_variants.Count == 1) return _variants[0];
            double roll = rng.NextDouble() * _totalWeight;
            double acc = 0.0;
            for (int i = 0; i < _variants.Count; i++)
            {
                acc += _variants[i].Weight;
                if (roll < acc) return _variants[i];
            }
            return _variants[_variants.Count - 1];
        }

        internal string PickVideo(Random rng)
        {
            if (_variants.Count > 0) return PickVariant(rng).VideoPath;
            return _videos.Count == 1 ? _videos[0] : _videos[rng.Next(_videos.Count)];
        }

        internal string PickVoice(Random rng)
        {
            if (_variants.Count > 0) return PickVariant(rng).VoicePath;
            return _voices.Count == 0 ? null : _voices[rng.Next(_voices.Count)];
        }
    }
}
