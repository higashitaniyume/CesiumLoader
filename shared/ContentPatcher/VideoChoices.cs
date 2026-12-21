using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    internal sealed class VideoChoices
    {
        private readonly List<string> _videos = new List<string>();
        private readonly List<string> _voices = new List<string>();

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
            if (!(entry.RandomVideos?.Count > 0) && !(entry.RandomVoices?.Count > 0)) return null;

            string packLabel = string.IsNullOrWhiteSpace(packId) ? source.SourceName : packId;
            var result = new VideoChoices();
            AddFiles(entry.RandomVideos, result._videos, source, ctx, audio: false, fieldName: "RandomVideos", packLabel, warnings);
            AddFiles(entry.RandomVoices, result._voices, source, ctx, audio: true, fieldName: "RandomVoices", packLabel, warnings);

            if (result._videos.Count == 0)
            {
                string fallbackRelative = resolvedFromFile != null
                    ? resolvedFromFile.Trim()
                    : ContentConditionEvaluator.ResolveTokens(entry.FromFile ?? "", ctx).Trim();

                if (string.IsNullOrEmpty(fallbackRelative))
                {
                    warnings?.Add($"[{packLabel}] Video 规则没有可用的 .usm 文件（RandomVideos 无有效项且未提供 FromFile），已跳过: {entry.Target}");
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
                result._videos.Add(fallback);
            }
            return result;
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
                    ? relative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                        || relative.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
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

        internal string PickVideo(Random rng) => _videos.Count == 1 ? _videos[0] : _videos[rng.Next(_videos.Count)];
        internal string PickVoice(Random rng) => _voices.Count == 0 ? null : _voices[rng.Next(_voices.Count)];
    }
}
