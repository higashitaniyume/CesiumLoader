using System;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    public sealed class LoadedContentPack
    {
        public IContentPackSource Source { get; set; }
        public ContentPackManifest Manifest { get; set; }
        public ContentPatchDocument Document { get; set; }
        public Dictionary<string, string> EffectiveConfig { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PlannedPatch
    {
        public LoadedContentPack Pack { get; set; }
        public ContentPatchEntry Entry { get; set; }
        public string Action { get; set; }
        public string Target { get; set; }
        public string FromFile { get; set; }
        internal VideoChoices Choices { get; set; }
        public int PriorityScore { get; set; }
        public int SequenceOrder { get; set; }
        public Dictionary<string, object> ResolvedFields { get; set; }
        public Dictionary<string, Dictionary<string, object>> ResolvedEntries { get; set; }
        public Dictionary<string, string> ResolvedStates { get; set; }
        public List<AnimHitCueEntry> ResolvedHitCues { get; set; }
        public Dictionary<string, string> RuntimeWhen { get; set; }
        public List<KoVfxElementEntry> ResolvedKoEffects { get; set; }
        public List<KoSfxCueEntry> ResolvedKoSfx { get; set; }
    }

    public static class ContentPackPlanner
    {
        public static List<LoadedContentPack> SortPacks(
            IEnumerable<LoadedContentPack> packs,
            out List<string> warnings,
            out List<LoadedContentPack> skipped)
        {
            warnings = new List<string>();
            skipped = new List<LoadedContentPack>();

            var byId = new Dictionary<string, LoadedContentPack>(StringComparer.OrdinalIgnoreCase);
            var orderedInput = new List<LoadedContentPack>();
            foreach (var p in packs)
            {
                if (p?.Manifest == null) continue;
                if (byId.ContainsKey(p.Manifest.Id))
                {
                    warnings.Add("发现重复 ContentPack Id，已跳过后者: " + p.Manifest.Id);
                    skipped.Add(p);
                    continue;
                }
                byId[p.Manifest.Id] = p;
                orderedInput.Add(p);
            }

            orderedInput.Sort((a, b) => string.Compare(a.Manifest.Id, b.Manifest.Id, StringComparison.OrdinalIgnoreCase));

            var available = new Dictionary<string, LoadedContentPack>(byId, StringComparer.OrdinalIgnoreCase);
            bool removed;
            do
            {
                removed = false;
                foreach (var p in orderedInput)
                {
                    if (!available.ContainsKey(p.Manifest.Id)) continue;
                    foreach (var dep in p.Manifest.Dependencies)
                    {
                        if (dep == null || string.IsNullOrWhiteSpace(dep.Id)) continue;
                        if (dep.IsRequired && !available.ContainsKey(dep.Id))
                        {
                            warnings.Add($"内容包 {p.Manifest.Id} 缺少必需前置依赖 {dep.Id}，已跳过");
                            available.Remove(p.Manifest.Id);
                            skipped.Add(p);
                            removed = true;
                            break;
                        }
                    }
                }
            } while (removed);

            var result = new List<LoadedContentPack>(available.Count);
            var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); // 0=unvisited, 1=visiting, 2=done
            var warnList = warnings;

            void Visit(LoadedContentPack pack)
            {
                string id = pack.Manifest.Id;
                state.TryGetValue(id, out int st);
                if (st == 2) return;
                if (st == 1)
                {
                    warnList.Add("内容包依赖存在环，按当前顺序截断: " + id);
                    return;
                }
                state[id] = 1;
                foreach (var dep in pack.Manifest.Dependencies)
                {
                    if (dep == null || string.IsNullOrWhiteSpace(dep.Id)) continue;
                    if (available.TryGetValue(dep.Id, out var depPack))
                        Visit(depPack);
                }
                state[id] = 2;
                result.Add(pack);
            }

            foreach (var p in orderedInput)
                if (available.ContainsKey(p.Manifest.Id))
                    Visit(p);

            return result;
        }

        public static Dictionary<string, string> ResolvePackConfig(
            ContentPackManifest manifest,
            IDictionary<string, string> userOverrides)
        {
            var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (manifest?.ConfigSchema != null)
            {
                foreach (var kv in manifest.ConfigSchema)
                    resolved[kv.Key] = kv.Value?.Default ?? "";
            }
            if (userOverrides != null)
            {
                foreach (var kv in userOverrides)
                    resolved[kv.Key] = kv.Value ?? "";
            }
            return resolved;
        }

        public static List<PlannedPatch> BuildPlan(
            IList<LoadedContentPack> sortedPacks,
            ContentTokenContext baseTokens,
            Func<string, ContentPatchDocument> parseDocument,
            List<string> warnings)
        {
            var planned = new List<PlannedPatch>();
            int seq = 0;

            for (int pIdx = 0; pIdx < sortedPacks.Count; pIdx++)
            {
                var pack = sortedPacks[pIdx];
                if (pack.Document == null) continue;

                var ctx = baseTokens != null ? baseTokens.Clone() : new ContentTokenContext();
                foreach (var cfg in pack.EffectiveConfig)
                    ctx.Set("Config:" + cfg.Key, cfg.Value);
                ctx.Set("PackId", pack.Manifest.Id);

                if (pack.Document.DynamicTokens != null)
                {
                    foreach (var dyn in pack.Document.DynamicTokens)
                    {
                        if (dyn == null || string.IsNullOrWhiteSpace(dyn.Name)) continue;
                        if (ContentConditionEvaluator.MatchesWhen(dyn.When, ctx))
                            ctx.Set(dyn.Name, ContentConditionEvaluator.ResolveTokens(dyn.Value, ctx));
                    }
                }

                var visitedIncludes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                ExpandChanges(pack, pack.Document.Changes, ctx, parseDocument, visitedIncludes, 0, planned, ref seq, warnings);
            }

            planned.Sort((a, b) =>
            {
                int cmp = a.PriorityScore.CompareTo(b.PriorityScore);
                if (cmp != 0) return cmp;
                cmp = ActionRank(a.Action).CompareTo(ActionRank(b.Action));
                if (cmp != 0) return cmp;
                return a.SequenceOrder.CompareTo(b.SequenceOrder);
            });

            return planned;
        }

        private static void ExpandChanges(
            LoadedContentPack pack,
            IList<ContentPatchEntry> changes,
            ContentTokenContext ctx,
            Func<string, ContentPatchDocument> parseDocument,
            HashSet<string> visitedIncludes,
            int depth,
            List<PlannedPatch> output,
            ref int seq,
            List<string> warnings)
        {
            if (changes == null) return;
            for (int i = 0; i < changes.Count; i++)
            {
                var entry = changes[i];
                if (entry == null || !entry.Enabled) continue;

                RuntimeConditionLogic.SplitWhenConditions(entry.When, out var staticWhen, out var runtimeWhen);
                if (!ContentConditionEvaluator.MatchesWhen(staticWhen, ctx)) continue;

                string action = (entry.Action ?? "").Trim();
                if (string.Equals(action, "Include", StringComparison.OrdinalIgnoreCase))
                {
                    if (runtimeWhen != null && runtimeWhen.Count > 0)
                    {
                        warnings?.Add($"[{pack.Manifest.Id}] Include 不支持运行期战斗条件，已按静态条件处理: {entry.FromFile}");
                    }
                    if (depth >= ContentPackRules.MaxIncludeDepth)
                    {
                        warnings?.Add($"[{pack.Manifest.Id}] Include 深度超过 {ContentPackRules.MaxIncludeDepth}，已忽略: {entry.FromFile}");
                        continue;
                    }
                    string incFile = ContentConditionEvaluator.ResolveTokens(entry.FromFile ?? "", ctx);
                    try
                    {
                        string normInc = ContentPackRules.NormalizeRelativePath(incFile);
                        if (!visitedIncludes.Add(normInc))
                        {
                            warnings?.Add($"[{pack.Manifest.Id}] 检测到循环 Include，已跳过: {normInc}");
                            continue;
                        }
                        if (!pack.Source.Exists(normInc))
                        {
                            warnings?.Add($"[{pack.Manifest.Id}] Include 文件不存在: {normInc}");
                            continue;
                        }
                        var subDoc = parseDocument(pack.Source.ReadText(normInc));
                        if (subDoc?.Changes != null)
                            ExpandChanges(pack, subDoc.Changes, ctx, parseDocument, visitedIncludes, depth + 1, output, ref seq, warnings);
                    }
                    catch (Exception ex)
                    {
                        warnings?.Add($"[{pack.Manifest.Id}] Include 解析失败 ({incFile}): {ex.Message}");
                    }
                    continue;
                }

                string target = ContentConditionEvaluator.ResolveTokens(entry.Target ?? "", ctx).Trim();
                string fromFile = ContentConditionEvaluator.ResolveTokens(entry.FromFile ?? "", ctx).Trim();

                output.Add(new PlannedPatch
                {
                    Pack = pack,
                    Entry = entry,
                    Action = action,
                    Target = target,
                    FromFile = fromFile,
                    Choices = string.Equals(action, "Load", StringComparison.OrdinalIgnoreCase)
                        && target.StartsWith("Video:", StringComparison.OrdinalIgnoreCase)
                        ? VideoChoices.Resolve(entry, pack.Source, ctx, fromFile, pack.Manifest.Id, warnings)
                        : null,
                    PriorityScore = ParsePriority(entry.Priority),
                    SequenceOrder = seq++,
                    ResolvedFields = ResolveFieldMap(entry.Fields, ctx),
                    ResolvedEntries = ResolveEntryMap(entry.Entries, ctx),
                    ResolvedStates = ResolveStringMap(entry.States, ctx),
                    ResolvedHitCues = ResolveHitCues(entry.HitCues, entry.FrameEvents, ctx),
                    RuntimeWhen = RuntimeConditionLogic.ResolveRuntimeWhen(runtimeWhen, ctx),
                    ResolvedKoEffects = ResolveKoEffects(entry.KoEffects, entry.Effects, ctx),
                    ResolvedKoSfx = ResolveKoSfx(entry.KoSfx, ctx)
                });
            }
        }

        private static Dictionary<string, object> ResolveFieldMap(IDictionary<string, object> fields, ContentTokenContext ctx)
        {
            if (fields == null || fields.Count == 0) return null;
            var res = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in fields)
                res[kv.Key] = kv.Value is string s ? ContentConditionEvaluator.ResolveTokens(s, ctx) : kv.Value;
            return res;
        }

        private static Dictionary<string, string> ResolveStringMap(IDictionary<string, string> map, ContentTokenContext ctx)
        {
            if (map == null || map.Count == 0) return null;
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in map)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value)) continue;
                string resolved = ContentConditionEvaluator.ResolveTokens(kv.Value, ctx).Trim();
                if (resolved.Length > 0) res[kv.Key.Trim()] = resolved;
            }
            return res.Count > 0 ? res : null;
        }

        private static List<AnimHitCueEntry> ResolveHitCues(
            IList<AnimHitCueEntry> hitCues,
            IList<AnimHitCueEntry> frameEvents,
            ContentTokenContext ctx)
        {
            int total = (hitCues?.Count ?? 0) + (frameEvents?.Count ?? 0);
            if (total == 0) return null;

            var res = new List<AnimHitCueEntry>(total);
            AppendResolvedHitCues(hitCues, ctx, res);
            AppendResolvedHitCues(frameEvents, ctx, res);
            return res.Count > 0 ? res : null;
        }

        private static void AppendResolvedHitCues(
            IList<AnimHitCueEntry> source,
            ContentTokenContext ctx,
            List<AnimHitCueEntry> target)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                var cue = source[i];
                if (cue == null) continue;
                target.Add(new AnimHitCueEntry
                {
                    TimeSec = cue.TimeSec,
                    Frame = cue.Frame,
                    Sfx = string.IsNullOrWhiteSpace(cue.Sfx) ? "" : ContentConditionEvaluator.ResolveTokens(cue.Sfx, ctx).Trim(),
                    Volume = cue.Volume,
                    Channel = string.IsNullOrWhiteSpace(cue.Channel) ? "" : ContentConditionEvaluator.ResolveTokens(cue.Channel, ctx).Trim(),
                    VictimPlayHit = cue.VictimPlayHit,
                    VictimKnockback = cue.VictimKnockback,
                    KnockbackDuration = cue.KnockbackDuration,
                    VictimFlash = cue.VictimFlash,
                    FlashColor = string.IsNullOrWhiteSpace(cue.FlashColor) ? "" : ContentConditionEvaluator.ResolveTokens(cue.FlashColor, ctx).Trim(),
                    FlashDuration = cue.FlashDuration,
                    CameraShake = cue.CameraShake,
                    ShakeDuration = cue.ShakeDuration
                });
            }
        }

        private static List<KoVfxElementEntry> ResolveKoEffects(
            IList<KoVfxElementEntry> koEffects,
            IList<KoVfxElementEntry> effects,
            ContentTokenContext ctx)
        {
            int total = (koEffects?.Count ?? 0) + (effects?.Count ?? 0);
            if (total == 0) return null;
            var res = new List<KoVfxElementEntry>(total);
            AppendKoEffects(koEffects, ctx, res);
            AppendKoEffects(effects, ctx, res);
            return res.Count > 0 ? res : null;
        }

        private static void AppendKoEffects(IList<KoVfxElementEntry> source, ContentTokenContext ctx, List<KoVfxElementEntry> target)
        {
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                var item = source[i];
                if (item == null) continue;
                target.Add(new KoVfxElementEntry
                {
                    Kind = string.IsNullOrWhiteSpace(item.Kind) ? "BurstRing" : ContentConditionEvaluator.ResolveTokens(item.Kind, ctx).Trim(),
                    Image = string.IsNullOrWhiteSpace(item.Image) ? "" : ContentConditionEvaluator.ResolveTokens(item.Image, ctx).Trim(),
                    DelaySec = item.DelaySec,
                    DurationSec = item.DurationSec,
                    StartOffsetX = item.StartOffsetX,
                    StartOffsetY = item.StartOffsetY,
                    EndOffsetX = item.EndOffsetX,
                    EndOffsetY = item.EndOffsetY,
                    ArcHeight = item.ArcHeight,
                    StartScale = item.StartScale,
                    EndScale = item.EndScale,
                    StartRotation = item.StartRotation,
                    EndRotation = item.EndRotation,
                    Color = string.IsNullOrWhiteSpace(item.Color) ? "#FFFFFF" : ContentConditionEvaluator.ResolveTokens(item.Color, ctx).Trim(),
                    Alpha = item.Alpha,
                    SortingOrder = item.SortingOrder,
                    TrailCount = item.TrailCount
                });
            }
        }

        private static List<KoSfxCueEntry> ResolveKoSfx(IList<KoSfxCueEntry> source, ContentTokenContext ctx)
        {
            if (source == null || source.Count == 0) return null;
            var res = new List<KoSfxCueEntry>(source.Count);
            for (int i = 0; i < source.Count; i++)
            {
                var s = source[i];
                if (s == null) continue;
                res.Add(new KoSfxCueEntry
                {
                    TimeSec = s.TimeSec,
                    Sfx = string.IsNullOrWhiteSpace(s.Sfx) ? "" : ContentConditionEvaluator.ResolveTokens(s.Sfx, ctx).Trim(),
                    Volume = s.Volume,
                    Channel = string.IsNullOrWhiteSpace(s.Channel) ? "Sfx" : ContentConditionEvaluator.ResolveTokens(s.Channel, ctx).Trim()
                });
            }
            return res.Count > 0 ? res : null;
        }

        private static Dictionary<string, Dictionary<string, object>> ResolveEntryMap(
            IDictionary<string, Dictionary<string, object>> entries,
            ContentTokenContext ctx)
        {
            if (entries == null || entries.Count == 0) return null;
            var res = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in entries)
            {
                string key = ContentConditionEvaluator.ResolveTokens(kv.Key, ctx);
                var inner = ResolveFieldMap(kv.Value, ctx);
                if (inner != null) res[key] = inner;
            }
            return res;
        }

        private static int ParsePriority(string priority)
        {
            if (string.IsNullOrWhiteSpace(priority) || string.Equals(priority, "Default", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (string.Equals(priority, "Early", StringComparison.OrdinalIgnoreCase))
                return -1000;
            if (string.Equals(priority, "Late", StringComparison.OrdinalIgnoreCase))
                return 1000;
            if (int.TryParse(priority, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num))
                return num;
            return 0;
        }

        private static int ActionRank(string action)
        {
            if (string.Equals(action, "Load", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(action, "EditImage", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(action, "EditData", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3;
        }
    }
}
