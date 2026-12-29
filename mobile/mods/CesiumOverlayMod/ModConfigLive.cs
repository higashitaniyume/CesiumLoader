// In-game live ModConfig editor: reads ModConfig.All + _comments, classifies scalar
// fields for touch controls, patches config.json in place when writable (preserving
// comments/formatting), debounces rapid numeric steps, and notifies both Config.Changed
// subscribers (e.g. CombatOddsMod, ActivityLogMod) and ModBase.OnConfigChanged overrides.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using CesiumAndroid;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;

namespace CesiumOverlayMod
{
    internal enum LiveFieldKind
    {
        Boolean,
        Integer,
        Float,
        Choice,
        Key,
        Text,
        Complex,
    }

    internal enum LiveSaveOutcome
    {
        Saved,
        PendingDebounce,
        MemoryOnly,
    }

    internal sealed class LiveConfigField
    {
        internal string Key;
        internal LiveFieldKind Kind;
        internal object Value;
        internal string Display;
        internal string Description;
        internal string[] Choices;
        internal double Step;
        internal bool HasMin;
        internal double Min;
        internal bool HasMax;
        internal double Max;
    }

    internal static class ModConfigLive
    {
        private const float SaveDebounceSeconds = 0.6f;

        private static readonly MethodInfo InvokeChangedMethod =
            typeof(ModConfig).GetMethod("InvokeChanged", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo LastLoadedTextField =
            typeof(ModConfig).GetField("_lastLoadedText", BindingFlags.Instance | BindingFlags.NonPublic);

        private sealed class PendingSave
        {
            internal ModContext Mod;
            internal float FlushAt;
            internal readonly Dictionary<string, string> Tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static readonly Dictionary<string, PendingSave> pending =
            new Dictionary<string, PendingSave>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, string[]> KnownChoices =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                { "pressMode", new[] { "Hold", "Toggle" } },
                { "language", new[] { "auto", "zh-Hans", "zh-Hant", "en", "ja" } },
                { "targetLanguage", new[] { "auto", "zh-Hans", "zh-Hant", "en", "ja" } },
            };

        internal static bool HasEditableConfig(ModContext mod)
        {
            if (mod == null || mod.Config == null) return false;
            if (string.Equals(mod.ModId, OverlayPresentation.SpeedId, StringComparison.OrdinalIgnoreCase)) return false;
            return mod.Config.Count > 0;
        }

        internal static string GetComment(ModConfig config, string key)
        {
            if (config == null || string.IsNullOrEmpty(key)) return string.Empty;
            var comments = config.Get<IDictionary<string, object>>(ModConfig.CommentsKey, null);
            return ResolveComment(comments, key);
        }

        internal static List<LiveConfigField> ReadFields(ModContext mod)
        {
            var result = new List<LiveConfigField>();
            if (mod == null || mod.Config == null) return result;
            var all = mod.Config.All;
            if (all == null || all.Count == 0) return result;

            var comments = mod.Config.Get<IDictionary<string, object>>(ModConfig.CommentsKey, null);
            string rawDisk = ReadRawDisk(mod.Config);

            foreach (var pair in all)
            {
                if (string.Equals(pair.Key, ModConfig.CommentsKey, StringComparison.Ordinal)) continue;
                string desc = ResolveComment(comments, pair.Key);
                result.Add(BuildField(pair.Key, pair.Value, desc, rawDisk));
            }

            // Hoist enabled / Enabled to the top while preserving the natural order of everything else.
            int masterIndex = result.FindIndex(f =>
                string.Equals(f.Key, "enabled", StringComparison.OrdinalIgnoreCase) && f.Kind == LiveFieldKind.Boolean);
            if (masterIndex > 0)
            {
                var master = result[masterIndex];
                result.RemoveAt(masterIndex);
                result.Insert(0, master);
            }
            return result;
        }

        internal static LiveConfigField BuildField(string key, object value, string description, string rawDisk)
        {
            if (value is bool b)
            {
                return new LiveConfigField
                {
                    Key = key,
                    Kind = LiveFieldKind.Boolean,
                    Value = b,
                    Display = b ? "开" : "关",
                    Description = description ?? string.Empty,
                };
            }

            if (IsNumeric(value, out double num, out bool typedIntegral))
            {
                bool decimalHint = !typedIntegral && (Math.Abs(num - Math.Round(num)) > 1e-6 || HasDecimalHint(key, description, rawDisk));
                bool isFloat = decimalHint;
                double step = ChooseStep(key, description, num, isFloat, out bool hasMin, out double min, out bool hasMax, out double max);
                return new LiveConfigField
                {
                    Key = key,
                    Kind = isFloat ? LiveFieldKind.Float : LiveFieldKind.Integer,
                    Value = isFloat ? (object)num : (object)(long)Math.Round(num),
                    Display = FormatNumber(num, isFloat),
                    Description = description ?? string.Empty,
                    Step = step,
                    HasMin = hasMin,
                    Min = min,
                    HasMax = hasMax,
                    Max = max,
                };
            }

            if (value is string s)
            {
                if (IsKeyField(key))
                {
                    return new LiveConfigField
                    {
                        Key = key,
                        Kind = LiveFieldKind.Key,
                        Value = s,
                        Display = string.IsNullOrWhiteSpace(s) ? "None" : s,
                        Description = description ?? string.Empty,
                    };
                }

                string[] choices = ResolveChoices(key, s, description);
                if (choices != null && choices.Length >= 2)
                {
                    return new LiveConfigField
                    {
                        Key = key,
                        Kind = LiveFieldKind.Choice,
                        Value = s,
                        Display = s,
                        Description = description ?? string.Empty,
                        Choices = choices,
                    };
                }

                return new LiveConfigField
                {
                    Key = key,
                    Kind = LiveFieldKind.Text,
                    Value = s,
                    Display = s,
                    Description = description ?? string.Empty,
                };
            }

            string summary;
            if (value == null) summary = "null";
            else if (value is ICollection col) summary = "复杂项（" + col.Count + " 项），请在 Toys App 编辑";
            else summary = "复杂项，请在 Toys App 编辑";

            return new LiveConfigField
            {
                Key = key,
                Kind = LiveFieldKind.Complex,
                Value = value,
                Display = summary,
                Description = description ?? string.Empty,
            };
        }

        internal static LiveSaveOutcome ApplyScalar(ModContext mod, string key, object newValue, bool deferDiskSave, float now)
        {
            if (mod == null || mod.Config == null) throw new InvalidOperationException("模组配置尚未就绪。");
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("配置键为空。", nameof(key));

            mod.Config.Set(key, newValue);
            NotifyModConfigChanged(mod);

            string token = ToJsonToken(newValue);
            if (deferDiskSave)
            {
                if (!pending.TryGetValue(mod.ModId, out var batch))
                {
                    batch = new PendingSave { Mod = mod };
                    pending[mod.ModId] = batch;
                }
                batch.Mod = mod;
                batch.Tokens[key] = token;
                batch.FlushAt = now + SaveDebounceSeconds;
                return LiveSaveOutcome.PendingDebounce;
            }

            // Fold any previously queued edits for this mod into the immediate save.
            var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
            if (pending.TryGetValue(mod.ModId, out var queued))
            {
                foreach (var pair in queued.Tokens) tokens[pair.Key] = pair.Value;
                pending.Remove(mod.ModId);
            }
            tokens[key] = token;

            return PersistBatch(mod, tokens) ? LiveSaveOutcome.Saved : LiveSaveOutcome.MemoryOnly;
        }

        internal static void TickPendingSaves(float now, bool force = false)
        {
            if (pending.Count == 0) return;
            List<string> ready = null;
            foreach (var pair in pending)
            {
                if (force || now >= pair.Value.FlushAt)
                {
                    if (ready == null) ready = new List<string>();
                    ready.Add(pair.Key);
                }
            }
            if (ready == null) return;
            for (int i = 0; i < ready.Count; i++)
            {
                string id = ready[i];
                if (!pending.TryGetValue(id, out var batch)) continue;
                pending.Remove(id);
                if (!PersistBatch(batch.Mod, batch.Tokens) && !force)
                {
                    AndroidApi.ShowNotice("已在本局生效（配置文件只读，未持久化）");
                }
            }
        }

        internal static bool ReloadFromDisk(ModContext mod)
        {
            if (mod == null || mod.Config == null) return false;
            pending.Remove(mod.ModId);
            bool ok = mod.Config.Reload();
            // Reload() already fires Config.Changed; also invoke OnConfigChanged for ModBase subclasses.
            InvokeModBaseConfigChanged(mod);
            return ok;
        }

        /// <summary>
        /// Notifies both <see cref="ModConfig.Changed"/> subscribers (e.g. CombatOddsMod, ActivityLogMod)
        /// and <see cref="ModBase.OnConfigChanged"/> overrides on the main thread.
        /// </summary>
        internal static void NotifyModConfigChanged(ModContext mod)
        {
            if (mod == null || mod.Config == null) return;
            try { InvokeChangedMethod?.Invoke(mod.Config, null); }
            catch (Exception error) { AndroidApi.LogError("NotifyModConfigChanged(Changed) " + mod.ModId + ": " + error.Message); }
            InvokeModBaseConfigChanged(mod);
        }

        private static void InvokeModBaseConfigChanged(ModContext mod)
        {
            if (mod == null) return;
            var instance = mod.Mod as ModBase;
            if (instance == null) return;
            string state = mod.State.ToString();
            if (state != "Initialized" && state != "Enabled") return;
            try
            {
                var changed = instance.GetType().GetMethod("OnConfigChanged", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (changed != null && changed.DeclaringType != typeof(ModBase))
                    instance.OnConfigChanged();
            }
            catch (Exception error)
            {
                AndroidApi.LogError("OnConfigChanged " + mod.ModId + ": " + error.Message);
            }
        }

        private static bool PersistBatch(ModContext mod, Dictionary<string, string> tokens)
        {
            if (mod == null || mod.Config == null) return false;
            string path = mod.Config.Path;
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && tokens != null && tokens.Count > 0)
                {
                    string raw = File.ReadAllText(path);
                    string patched = raw;
                    bool allPatched = true;
                    foreach (var pair in tokens)
                    {
                        string next = PatchJsonScalar(patched, pair.Key, pair.Value);
                        if (next == null) { allPatched = false; break; }
                        patched = next;
                    }
                    if (allPatched && WriteTextAtomic(path, patched))
                    {
                        // Sync _lastLoadedText so ModHost's background poller doesn't trigger a redundant reload.
                        try { LastLoadedTextField?.SetValue(mod.Config, patched); }
                        catch { }
                        return true;
                    }
                }
                return mod.Config.Save();
            }
            catch (Exception error)
            {
                AndroidApi.LogError("PersistBatch " + mod.ModId + ": " + error.Message);
                return false;
            }
        }

        internal static bool WriteTextAtomic(string path, string content)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".overlay-tmp";
            try
            {
                File.WriteAllText(tmp, content);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                // Fallback direct write when directory lacks create/rename permission but file is writable.
                File.WriteAllText(path, content);
                return true;
            }
        }

        /// <summary>
        /// Replaces a top-level scalar JSON value before the <c>_comments</c> block in-place,
        /// preserving original key order, indentation and comment text. Returns null on miss.
        /// </summary>
        internal static string PatchJsonScalar(string text, string key, string token)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(token)) return null;
            int commentsAt = text.IndexOf("\"" + ModConfig.CommentsKey + "\"", StringComparison.Ordinal);
            string head = commentsAt > 0 ? text.Substring(0, commentsAt) : text;
            var pattern = new Regex(
                "(\"" + Regex.Escape(key) + "\"\\s*:\\s*)" +
                "(\"(?:[^\"\\\\]|\\\\.)*\"|true|false|-?\\d+(?:\\.\\d+)?(?:[eE][-+]?\\d+)?)",
                RegexOptions.CultureInvariant);
            var match = pattern.Match(head);
            if (!match.Success) return null;
            return text.Substring(0, match.Index) + match.Groups[1].Value + token + text.Substring(match.Index + match.Length);
        }

        internal static string ToJsonToken(object value)
        {
            if (value == null) return "null";
            if (value is bool b) return b ? "true" : "false";
            if (value is int i) return i.ToString(CultureInfo.InvariantCulture);
            if (value is long l) return l.ToString(CultureInfo.InvariantCulture);
            if (value is float f) return RoundClean(f).ToString("0.######", CultureInfo.InvariantCulture);
            if (value is double d) return RoundClean(d).ToString("0.######", CultureInfo.InvariantCulture);
            return QuoteJsonString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }

        internal static string QuoteJsonString(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        internal static object StepNumber(LiveConfigField field, int direction)
        {
            double current = Convert.ToDouble(field.Value, CultureInfo.InvariantCulture);
            double next = RoundClean(current + direction * field.Step);
            if (field.HasMin && next < field.Min) next = field.Min;
            if (field.HasMax && next > field.Max) next = field.Max;
            if (field.Kind == LiveFieldKind.Integer) return (long)Math.Round(next);
            return next;
        }

        internal static bool TryParseInput(LiveConfigField field, string input, out object parsed, out string error)
        {
            parsed = null;
            error = null;
            string trimmed = (input ?? string.Empty).Trim();
            if (field.Kind == LiveFieldKind.Integer)
            {
                if (!long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v))
                {
                    error = "请输入有效整数。";
                    return false;
                }
                if (field.HasMin && v < field.Min) v = (long)Math.Ceiling(field.Min);
                if (field.HasMax && v > field.Max) v = (long)Math.Floor(field.Max);
                parsed = v;
                return true;
            }
            if (field.Kind == LiveFieldKind.Float)
            {
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || double.IsNaN(v) || double.IsInfinity(v))
                {
                    error = "请输入有效数字。";
                    return false;
                }
                if (field.HasMin && v < field.Min) v = field.Min;
                if (field.HasMax && v > field.Max) v = field.Max;
                parsed = RoundClean(v);
                return true;
            }
            if (field.Kind == LiveFieldKind.Key)
            {
                if (string.IsNullOrEmpty(trimmed) || trimmed.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    parsed = "None";
                    return true;
                }
                if (!VirtualKeyboard.TryParse(trimmed, out _))
                {
                    error = "按键名无效（例如 F3、H、BackQuote 或 None）。";
                    return false;
                }
                parsed = trimmed;
                return true;
            }
            parsed = input ?? string.Empty;
            return true;
        }

        internal static bool IsKeyField(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return key.EndsWith("Key", StringComparison.OrdinalIgnoreCase)
                || string.Equals(key, "hotkey", StringComparison.OrdinalIgnoreCase);
        }

        internal static string FormatNumber(double value, bool isFloat)
        {
            if (!isFloat) return ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
            return RoundClean(value).ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static double RoundClean(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero);

        private static bool IsNumeric(object value, out double number, out bool typedIntegral)
        {
            number = 0;
            typedIntegral = false;
            if (value is int i) { number = i; typedIntegral = true; return true; }
            if (value is long l) { number = l; typedIntegral = true; return true; }
            if (value is short s) { number = s; typedIntegral = true; return true; }
            if (value is byte b) { number = b; typedIntegral = true; return true; }
            if (value is uint ui) { number = ui; typedIntegral = true; return true; }
            if (value is ulong ul) { number = ul; typedIntegral = true; return true; }
            if (value is float f) { number = f; return true; }
            if (value is double d) { number = d; return true; }
            if (value is decimal m) { number = (double)m; return true; }
            return false;
        }

        private static bool HasDecimalHint(string key, string description, string rawDisk)
        {
            if (!string.IsNullOrEmpty(rawDisk))
            {
                int commentsAt = rawDisk.IndexOf("\"" + ModConfig.CommentsKey + "\"", StringComparison.Ordinal);
                string head = commentsAt > 0 ? rawDisk.Substring(0, commentsAt) : rawDisk;
                var match = Regex.Match(head, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+\\.\\d+)");
                if (match.Success) return true;
            }
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.Contains("opacity") || lower.Contains("alpha") || lower.Contains("scale")
                || lower.Contains("seconds") || lower.Contains("sec") || lower.Contains("duration")
                || lower.Contains("interval") || lower.Contains("ratio") || lower.Contains("factor")
                || lower.Contains("rate") || lower.Contains("speed") || lower.Contains("sensitivity")
                || lower.Contains("zoom") || lower.Contains("delay"))
            {
                if (!lower.EndsWith("ms", StringComparison.Ordinal) && !lower.Contains("millis"))
                    return true;
            }
            return false;
        }

        private static double ChooseStep(string key, string description, double value, bool isFloat,
            out bool hasMin, out double min, out bool hasMax, out double max)
        {
            hasMin = false; min = 0; hasMax = false; max = 0;
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.Contains("opacity") || lower.Contains("alpha"))
            {
                hasMin = true; min = 0.05; hasMax = true; max = 1.0;
                return 0.05;
            }
            if (lower.Contains("scale"))
            {
                hasMin = true; min = 0.25; hasMax = true; max = 3.0;
                return 0.1;
            }
            if (lower.Contains("fps") || lower.Contains("framerate"))
            {
                hasMin = true; min = -1; hasMax = true; max = 360;
                return 15;
            }
            if (isFloat)
            {
                if (Math.Abs(value) >= 10) return 1.0;
                if (Math.Abs(value) <= 1.0) return 0.1;
                return 0.5;
            }
            double abs = Math.Abs(value);
            if (abs >= 1000) return 100;
            if (abs >= 100) return 10;
            if (abs >= 20) return 5;
            return 1;
        }

        private static string[] ResolveChoices(string key, string current, string description)
        {
            if (KnownChoices.TryGetValue(key, out var known))
                return known;
            return null;
        }

        private static string ResolveComment(IDictionary<string, object> comments, string key)
        {
            if (comments == null || !comments.TryGetValue(key, out object raw) || raw == null) return string.Empty;
            if (raw is string shorthand) return shorthand.Trim();
            var map = raw as IDictionary<string, object>;
            if (map == null) return string.Empty;
            foreach (string lang in new[] { "zh-Hans", "zh-Hant", "en", "ja" })
            {
                if (map.TryGetValue(lang, out object val) && val is string text && !string.IsNullOrWhiteSpace(text))
                    return text.Trim();
            }
            foreach (var pair in map)
            {
                if (pair.Value is string text && !string.IsNullOrWhiteSpace(text)) return text.Trim();
            }
            return string.Empty;
        }

        private static string ReadRawDisk(ModConfig config)
        {
            try
            {
                string path = config.Path;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
                return File.ReadAllText(path);
            }
            catch
            {
                return null;
            }
        }
    }
}
