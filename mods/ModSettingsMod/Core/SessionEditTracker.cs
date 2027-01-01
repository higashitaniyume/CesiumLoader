using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;

namespace ModSettingsMod.Core
{
    /// <summary>
    /// 管理单次打开窗口期间的修改快照（用于会话撤销）、恢复默认与基于 DateTime.UtcNow 的 500ms 防抖批量落盘。
    /// 不依赖 Stopwatch / Unity Time.timeScale，彻底免疫 SpeedHackMod 变速。
    /// </summary>
    public sealed class SessionEditTracker
    {
        public const int DebounceMs = 500;

        private sealed class PendingBatch
        {
            public ModContext Context;
            public DateTime FlushAtUtc;
            public readonly Dictionary<string, object> Updates = new Dictionary<string, object>(StringComparer.Ordinal);
        }

        // ModId -> (Key -> original value captured before first edit in this session)
        private readonly Dictionary<string, Dictionary<string, object>> _baselines =
            new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<string, PendingBatch> _pending =
            new Dictionary<string, PendingBatch>(StringComparer.OrdinalIgnoreCase);

        private readonly Func<DateTime> _utcNow;
        private readonly Func<ModContext, IReadOnlyDictionary<string, object>, bool, ConfigApplyOutcome> _applyFn;

        public SessionEditTracker(
            Func<DateTime> utcNow = null,
            Func<ModContext, IReadOnlyDictionary<string, object>, bool, ConfigApplyOutcome> applyFn = null)
        {
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _applyFn = applyFn ?? ModHost.ApplyExternalConfig;
        }

        public bool HasPendingFlush => _pending.Count > 0;

        public bool HasUndo(ModContext ctx)
        {
            if (ctx == null || ctx.Config == null) return false;
            if (!_baselines.TryGetValue(ctx.ModId, out var baseline) || baseline.Count == 0)
                return false;

            var all = ctx.Config.All;
            foreach (var pair in baseline)
            {
                all.TryGetValue(pair.Key, out object current);
                if (!ConfigSchemaResolver.ValuesEqual(current, pair.Value))
                    return true;
            }
            return false;
        }

        public ConfigApplyOutcome ApplyEdit(ModContext ctx, string key, object newValue, bool deferDiskSave)
        {
            if (ctx == null || ctx.Config == null || string.IsNullOrEmpty(key))
                return ConfigApplyOutcome.Failed;

            CaptureBaselineIfNeeded(ctx, key);

            if (deferDiskSave)
            {
                if (!_pending.TryGetValue(ctx.ModId, out var batch))
                {
                    batch = new PendingBatch { Context = ctx };
                    _pending[ctx.ModId] = batch;
                }
                batch.Context = ctx;
                batch.Updates[key] = newValue;
                batch.FlushAtUtc = _utcNow().AddMilliseconds(DebounceMs);

                var single = new Dictionary<string, object>(1, StringComparer.Ordinal) { { key, newValue } };
                return _applyFn(ctx, single, false);
            }

            var merged = new Dictionary<string, object>(StringComparer.Ordinal);
            if (_pending.TryGetValue(ctx.ModId, out var queued))
            {
                foreach (var pair in queued.Updates)
                    merged[pair.Key] = pair.Value;
                _pending.Remove(ctx.ModId);
            }
            merged[key] = newValue;

            return _applyFn(ctx, merged, true);
        }

        public ConfigApplyOutcome UndoSession(ModContext ctx)
        {
            if (ctx == null || ctx.Config == null) return ConfigApplyOutcome.Failed;
            if (!_baselines.TryGetValue(ctx.ModId, out var baseline) || baseline.Count == 0)
                return ConfigApplyOutcome.Failed;

            _pending.Remove(ctx.ModId);
            var outcome = _applyFn(ctx, baseline, true);
            if (outcome != ConfigApplyOutcome.Failed)
            {
                _baselines.Remove(ctx.ModId);
            }
            return outcome;
        }

        public ConfigApplyOutcome ResetFieldToDefault(ModContext ctx, string key)
        {
            if (ctx == null || ctx.Config == null || string.IsNullOrEmpty(key))
                return ConfigApplyOutcome.Failed;
            if (!ctx.Config.TryGetDefault(key, out object defVal))
                return ConfigApplyOutcome.Failed;

            return ApplyEdit(ctx, key, defVal, deferDiskSave: false);
        }

        public ConfigApplyOutcome ResetAllToDefaults(ModContext ctx)
        {
            if (ctx == null || ctx.Config == null) return ConfigApplyOutcome.Failed;
            var defaults = ctx.Config.Defaults;
            if (defaults == null || defaults.Count == 0) return ConfigApplyOutcome.Failed;

            foreach (var pair in defaults)
            {
                CaptureBaselineIfNeeded(ctx, pair.Key);
            }

            _pending.Remove(ctx.ModId);
            return _applyFn(ctx, defaults, true);
        }

        public List<KeyValuePair<string, ConfigApplyOutcome>> TickDebounce()
        {
            if (_pending.Count == 0) return null;

            DateTime now = _utcNow();
            List<string> ready = null;
            foreach (var pair in _pending)
            {
                if (now >= pair.Value.FlushAtUtc)
                {
                    if (ready == null) ready = new List<string>();
                    ready.Add(pair.Key);
                }
            }
            if (ready == null) return null;

            var results = new List<KeyValuePair<string, ConfigApplyOutcome>>(ready.Count);
            for (int i = 0; i < ready.Count; i++)
            {
                string modId = ready[i];
                if (!_pending.TryGetValue(modId, out var batch)) continue;
                _pending.Remove(modId);
                var outcome = _applyFn(batch.Context, batch.Updates, true);
                results.Add(new KeyValuePair<string, ConfigApplyOutcome>(modId, outcome));
            }
            return results;
        }

        public void FlushMod(string modId)
        {
            if (string.IsNullOrEmpty(modId)) return;
            if (!_pending.TryGetValue(modId, out var batch)) return;
            _pending.Remove(modId);
            _applyFn(batch.Context, batch.Updates, true);
        }

        public void FlushAll()
        {
            if (_pending.Count == 0) return;
            var copy = new List<PendingBatch>(_pending.Values);
            _pending.Clear();
            for (int i = 0; i < copy.Count; i++)
            {
                _applyFn(copy[i].Context, copy[i].Updates, true);
            }
        }

        public void ClearSession()
        {
            FlushAll();
            _baselines.Clear();
        }

        private void CaptureBaselineIfNeeded(ModContext ctx, string key)
        {
            if (!_baselines.TryGetValue(ctx.ModId, out var baseline))
            {
                baseline = new Dictionary<string, object>(StringComparer.Ordinal);
                _baselines[ctx.ModId] = baseline;
            }
            if (baseline.ContainsKey(key)) return;

            var all = ctx.Config.All;
            if (all.TryGetValue(key, out object current))
                baseline[key] = current;
        }
    }
}
