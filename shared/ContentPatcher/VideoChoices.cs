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

        internal static VideoChoices Resolve(ContentPatchEntry entry, IContentPackSource source, ContentTokenContext ctx)
        {
            if (!(entry.RandomVideos?.Count > 0) && !(entry.RandomVoices?.Count > 0)) return null;
            var result = new VideoChoices();
            AddFiles(entry.RandomVideos, result._videos, source, ctx, false);
            AddFiles(entry.RandomVoices, result._voices, source, ctx, true);
            if (result._videos.Count == 0)
            {
                string fallback = source.TryGetPhysicalPath(ContentConditionEvaluator.ResolveTokens(entry.FromFile ?? "", ctx).Trim());
                if (string.IsNullOrEmpty(fallback)) return null;
                result._videos.Add(fallback);
            }
            return result;
        }

        private static void AddFiles(List<string> files, List<string> output, IContentPackSource source,
            ContentTokenContext ctx, bool audio)
        {
            if (files == null) return;
            foreach (string file in files)
            {
                if (string.IsNullOrWhiteSpace(file)) continue;
                string relative = ContentConditionEvaluator.ResolveTokens(file, ctx).Trim();
                if (audio ? !relative.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                    && !relative.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase)
                    : !relative.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)) continue;
                string path = source.TryGetPhysicalPath(relative);
                if (!string.IsNullOrEmpty(path)) output.Add(path);
            }
        }

        internal string PickVideo(Random rng) => _videos.Count == 1 ? _videos[0] : _videos[rng.Next(_videos.Count)];
        internal string PickVoice(Random rng) => _voices.Count == 0 ? null : _voices[rng.Next(_voices.Count)];
    }
}
