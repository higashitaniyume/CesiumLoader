using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;

namespace ModSettingsMod.Core
{
    public enum FieldEditorKind
    {
        Boolean = 0,
        Integer = 1,
        Float = 2,
        Choice = 3,
        KeyBinding = 4,
        Text = 5,
        ComplexReadOnly = 6
    }

    public sealed class ResolvedChoice
    {
        public string Value { get; set; }
        public string Label { get; set; }
    }

    public sealed class ResolvedField
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public string Section { get; set; }
        public int Order { get; set; }
        public FieldEditorKind Kind { get; set; }
        public object Value { get; set; }
        public object DefaultValue { get; set; }
        public bool HasDefault { get; set; }
        public bool IsModifiedFromDefault { get; set; }
        public bool HasRange { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public double Step { get; set; }
        public ResolvedChoice[] Choices { get; set; }
        public bool RequiresRestart { get; set; }
        public bool ReadOnly { get; set; }
        public bool Hidden { get; set; }
        public string ComplexSummary { get; set; }
        public string PrettyJson { get; set; }
    }

    public sealed class ResolvedSection
    {
        public string Title { get; set; }
        public List<ResolvedField> Fields { get; } = new List<ResolvedField>();
    }

    public sealed class ResolvedModSchema
    {
        public ModContext Context { get; set; }
        public string DisplayName { get; set; }
        public string Description { get; set; }
        public bool HasConfig { get; set; }
        public bool SupportsHotReload { get; set; }
        public string MasterEnabledKey { get; set; }
        public bool MasterEnabledValue { get; set; }
        public List<ResolvedField> AllFields { get; } = new List<ResolvedField>();
    }

    /// <summary>
    /// 合并 <see cref="ConfigFieldMeta"/> 显式元数据与启发式类型推断，生成渲染所需的表单结构。
    /// 纯托管无 Unity 依赖。
    /// </summary>
    public static class ConfigSchemaResolver
    {
        private static readonly Dictionary<string, string[]> FallbackChoices =
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "pressMode", new[] { "Hold", "Toggle" } },
            { "language", new[] { "auto", "zh-Hans", "zh-Hant", "en", "ja" } },
            { "targetLanguage", new[] { "auto", "zh-Hans", "zh-Hant", "en", "ja" } },
            { "angelMode", new[] { "keep", "sfw", "unsfw" } },
            { "OverlayAnchor", new[] { "left-center", "top-left", "top-center", "top-right", "right-center" } }
        };

        public static ResolvedModSchema ResolveMod(ModContext ctx, SettingsLocalization loc)
        {
            if (ctx == null) return null;
            string lang = loc != null ? loc.Language : ConfigDoc.SimplifiedChinese;
            var schema = new ResolvedModSchema
            {
                Context = ctx,
                DisplayName = ModCatalogInfo.GetDisplayName(ctx, lang),
                Description = ModCatalogInfo.GetDescription(ctx)
            };

            ModConfig cfg = null;
            try { cfg = ctx.Config; } catch { }
            if (cfg == null)
            {
                schema.HasConfig = false;
                schema.SupportsHotReload = true;
                return schema;
            }

            var all = cfg.All;
            schema.HasConfig = all != null && all.Count > 0;
            schema.SupportsHotReload = cfg.HasChangedSubscribers || ModHost.OverridesConfigChanged(ctx);

            if (!schema.HasConfig) return schema;

            string defaultSection = loc != null ? loc.Get("section_general") : "常规设置";
            int naturalIndex = 0;

            foreach (var pair in all)
            {
                if (string.Equals(pair.Key, ModConfig.CommentsKey, StringComparison.Ordinal))
                    continue;

                var meta = cfg.GetFieldMeta(pair.Key);
                if (meta != null && meta.Hidden) continue;

                string comment = cfg.GetComment(pair.Key, lang);
                var field = ResolveField(pair.Key, pair.Value, comment, meta, cfg, loc, defaultSection, naturalIndex++);

                if (field.Kind == FieldEditorKind.Boolean &&
                    string.Equals(field.Key, "enabled", StringComparison.OrdinalIgnoreCase) &&
                    schema.MasterEnabledKey == null)
                {
                    schema.MasterEnabledKey = field.Key;
                    schema.MasterEnabledValue = field.Value is bool b && b;
                }

                schema.AllFields.Add(field);
            }

            schema.AllFields.Sort((a, b) => CompareFields(a, b));
            return schema;
        }

        public static List<ResolvedSection> GroupAndFilter(
            ResolvedModSchema schema,
            string filterText,
            SettingsLocalization loc)
        {
            var sections = new List<ResolvedSection>();
            if (schema == null) return sections;

            string q = string.IsNullOrWhiteSpace(filterText) ? null : filterText.Trim();
            var byName = new Dictionary<string, ResolvedSection>(StringComparer.Ordinal);
            string fallbackTitle = loc != null ? loc.Get("section_general") : "常规设置";

            for (int i = 0; i < schema.AllFields.Count; i++)
            {
                var f = schema.AllFields[i];
                if (q != null && !MatchesField(f, q)) continue;

                string secName = string.IsNullOrEmpty(f.Section) ? fallbackTitle : f.Section;
                if (!byName.TryGetValue(secName, out var sec))
                {
                    sec = new ResolvedSection { Title = secName };
                    byName[secName] = sec;
                    sections.Add(sec);
                }
                sec.Fields.Add(f);
            }

            return sections;
        }

        public static bool MatchesMod(ResolvedModSchema schema, string filterText)
        {
            if (schema == null) return false;
            if (string.IsNullOrWhiteSpace(filterText)) return true;
            string q = filterText.Trim();

            if (ContainsIgnoreCase(schema.Context.ModId, q) ||
                ContainsIgnoreCase(schema.DisplayName, q) ||
                ContainsIgnoreCase(schema.Description, q))
                return true;

            for (int i = 0; i < schema.AllFields.Count; i++)
            {
                if (MatchesField(schema.AllFields[i], q)) return true;
            }
            return false;
        }

        public static bool TryParseTextValue(ResolvedField field, string rawText, out object parsed)
        {
            parsed = null;
            if (field == null) return false;
            string text = rawText ?? string.Empty;

            if (field.Kind == FieldEditorKind.Integer)
            {
                if (!long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v))
                    return false;
                if (field.HasRange)
                {
                    long minL = (long)Math.Ceiling(field.Min);
                    long maxL = (long)Math.Floor(field.Max);
                    if (v < minL) v = minL;
                    if (v > maxL) v = maxL;
                }
                parsed = ClampIntegerRangeToIntIfSmall(v);
                return true;
            }

            if (field.Kind == FieldEditorKind.Float)
            {
                if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                    || double.IsNaN(v) || double.IsInfinity(v))
                    return false;
                if (field.HasRange)
                {
                    if (v < field.Min) v = field.Min;
                    if (v > field.Max) v = field.Max;
                }
                parsed = Math.Round(v, 4, MidpointRounding.AwayFromZero);
                return true;
            }

            parsed = text;
            return true;
        }

        public static object StepNumericValue(ResolvedField field, int direction)
        {
            if (field == null) return 0;
            double cur = ToDouble(field.Value, 0);
            double step = field.Step > 0 ? field.Step : 1.0;
            double next = Math.Round(cur + direction * step, 4, MidpointRounding.AwayFromZero);
            if (field.HasRange)
            {
                if (next < field.Min) next = field.Min;
                if (next > field.Max) next = field.Max;
            }
            if (field.Kind == FieldEditorKind.Integer)
                return ClampIntegerRangeToIntIfSmall((long)Math.Round(next));
            return next;
        }

        public static object SnapNumericValue(ResolvedField field, double target)
        {
            if (field == null) return target;
            double v = target;
            if (field.HasRange)
            {
                if (v < field.Min) v = field.Min;
                if (v > field.Max) v = field.Max;
                if (field.Step > 0)
                {
                    double steps = Math.Round((v - field.Min) / field.Step);
                    v = field.Min + steps * field.Step;
                    if (v < field.Min) v = field.Min;
                    if (v > field.Max) v = field.Max;
                }
            }
            v = Math.Round(v, 4, MidpointRounding.AwayFromZero);
            if (field.Kind == FieldEditorKind.Integer)
                return ClampIntegerRangeToIntIfSmall((long)Math.Round(v));
            return v;
        }

        public static string FormatScalarDisplay(ResolvedField field)
        {
            if (field == null || field.Value == null) return string.Empty;
            if (field.Kind == FieldEditorKind.Integer)
            {
                long l = (long)Math.Round(ToDouble(field.Value, 0));
                return l.ToString(CultureInfo.InvariantCulture);
            }
            if (field.Kind == FieldEditorKind.Float)
            {
                double d = Math.Round(ToDouble(field.Value, 0), 4, MidpointRounding.AwayFromZero);
                return d.ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (field.Kind == FieldEditorKind.Choice && field.Choices != null)
            {
                string cur = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                for (int i = 0; i < field.Choices.Length; i++)
                {
                    if (string.Equals(field.Choices[i].Value, cur, StringComparison.OrdinalIgnoreCase))
                        return field.Choices[i].Label;
                }
            }
            return Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static ResolvedField ResolveField(
            string key,
            object value,
            string comment,
            ConfigFieldMeta meta,
            ModConfig cfg,
            SettingsLocalization loc,
            string defaultSection,
            int naturalOrder)
        {
            string lang = loc != null ? loc.Language : ConfigDoc.SimplifiedChinese;
            string displayName = meta?.DisplayName != null ? meta.DisplayName.Resolve(lang) : string.Empty;
            if (string.IsNullOrEmpty(displayName)) displayName = key;

            string section = meta?.Section != null ? meta.Section.Resolve(lang) : string.Empty;
            if (string.IsNullOrEmpty(section)) section = defaultSection;

            bool hasDefault = cfg.TryGetDefault(key, out object defaultVal);
            bool modified = hasDefault && !ValuesEqual(value, defaultVal);

            int order = meta != null && meta.Order != 0
                ? meta.Order
                : (string.Equals(key, "enabled", StringComparison.OrdinalIgnoreCase) ? -10000 : 1000 + naturalOrder);

            var field = new ResolvedField
            {
                Key = key,
                DisplayName = displayName,
                Description = comment ?? string.Empty,
                Section = section,
                Order = order,
                Value = value,
                DefaultValue = defaultVal,
                HasDefault = hasDefault,
                IsModifiedFromDefault = modified,
                RequiresRestart = meta != null && meta.RequiresRestart,
                ReadOnly = meta != null && meta.ReadOnly
            };

            if (value is bool)
            {
                field.Kind = FieldEditorKind.Boolean;
                return field;
            }

            if (IsNumeric(value, out double num, out bool typedIntegral))
            {
                bool hasMetaRange = meta != null && meta.Min.HasValue && meta.Max.HasValue && meta.Max.Value > meta.Min.Value;
                bool hasStepDecimals = meta?.Step != null && Math.Abs(meta.Step.Value - Math.Round(meta.Step.Value)) > 1e-6;
                bool isFloat = !typedIntegral && (Math.Abs(num - Math.Round(num)) > 1e-6 || hasStepDecimals || HasFloatKeyHint(key));

                if (meta?.Choices != null && meta.Choices.Length >= 2)
                {
                    field.Kind = FieldEditorKind.Choice;
                    field.Choices = BuildChoices(meta.Choices, lang);
                    field.Value = ((long)Math.Round(num)).ToString(CultureInfo.InvariantCulture);
                    return field;
                }

                field.Kind = isFloat ? FieldEditorKind.Float : FieldEditorKind.Integer;
                field.Value = isFloat ? (object)num : ClampIntegerRangeToIntIfSmall((long)Math.Round(num));

                if (hasMetaRange)
                {
                    field.HasRange = true;
                    field.Min = meta.Min.Value;
                    field.Max = meta.Max.Value;
                    field.Step = meta.Step.HasValue && meta.Step.Value > 0 ? meta.Step.Value : (isFloat ? 0.05 : 1.0);
                }
                else
                {
                    field.Step = InferStep(key, num, isFloat, out bool infHasRange, out double infMin, out double infMax);
                    if (meta?.Step != null && meta.Step.Value > 0) field.Step = meta.Step.Value;
                    field.HasRange = infHasRange;
                    field.Min = infMin;
                    field.Max = infMax;
                }
                return field;
            }

            if (value is string s)
            {
                if (meta?.KindHint == ConfigFieldKindHint.KeyBinding || IsKeyFieldName(key))
                {
                    field.Kind = FieldEditorKind.KeyBinding;
                    field.Value = string.IsNullOrWhiteSpace(s) ? "None" : s;
                    return field;
                }

                if (meta?.Choices != null && meta.Choices.Length >= 2)
                {
                    field.Kind = FieldEditorKind.Choice;
                    field.Choices = BuildChoices(meta.Choices, lang);
                    return field;
                }

                if (FallbackChoices.TryGetValue(key, out string[] knownChoices))
                {
                    field.Kind = FieldEditorKind.Choice;
                    var list = new ResolvedChoice[knownChoices.Length];
                    for (int i = 0; i < knownChoices.Length; i++)
                        list[i] = new ResolvedChoice { Value = knownChoices[i], Label = knownChoices[i] };
                    field.Choices = list;
                    return field;
                }

                field.Kind = FieldEditorKind.Text;
                return field;
            }

            // Complex value (List / Dictionary / null)
            field.Kind = FieldEditorKind.ComplexReadOnly;
            field.ReadOnly = true;
            if (value == null)
            {
                field.ComplexSummary = loc != null ? loc.Get("complex_null") : "null";
                field.PrettyJson = "null";
            }
            else if (value is IDictionary dict)
            {
                field.ComplexSummary = loc != null ? loc.Format("complex_object", dict.Count) : ("对象 (" + dict.Count + ")");
                field.PrettyJson = CesiumJson.SerializePretty(value);
            }
            else if (value is ICollection col)
            {
                field.ComplexSummary = loc != null ? loc.Format("complex_array", col.Count) : ("数组 (" + col.Count + ")");
                field.PrettyJson = CesiumJson.SerializePretty(value);
            }
            else
            {
                field.ComplexSummary = value.GetType().Name;
                field.PrettyJson = CesiumJson.SerializePretty(value);
            }
            return field;
        }

        private static ResolvedChoice[] BuildChoices(ConfigChoice[] raw, string lang)
        {
            var result = new ResolvedChoice[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                string label = raw[i].Label != null ? raw[i].Label.Resolve(lang) : null;
                result[i] = new ResolvedChoice
                {
                    Value = raw[i].Value,
                    Label = string.IsNullOrEmpty(label) ? raw[i].Value : label
                };
            }
            return result;
        }

        private static int CompareFields(ResolvedField a, ResolvedField b)
        {
            int cmp = a.Order.CompareTo(b.Order);
            return cmp != 0 ? cmp : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        }

        private static bool MatchesField(ResolvedField f, string q)
        {
            return ContainsIgnoreCase(f.Key, q)
                || ContainsIgnoreCase(f.DisplayName, q)
                || ContainsIgnoreCase(f.Description, q)
                || ContainsIgnoreCase(f.Section, q);
        }

        private static bool ContainsIgnoreCase(string text, string query)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return false;
            return text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsKeyFieldName(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return (key.Length > 3 && key.EndsWith("Key", StringComparison.OrdinalIgnoreCase))
                || string.Equals(key, "hotkey", StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasFloatKeyHint(string key)
        {
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.EndsWith("ms", StringComparison.Ordinal) || lower.Contains("millis")) return false;
            return lower.Contains("opacity") || lower.Contains("alpha") || lower.Contains("scale")
                || lower.Contains("seconds") || lower.Contains("sec") || lower.Contains("duration")
                || lower.Contains("interval") || lower.Contains("ratio") || lower.Contains("factor")
                || lower.Contains("rate") || lower.Contains("speed") || lower.Contains("sensitivity")
                || lower.Contains("zoom") || lower.Contains("delay") || lower.Contains("ttl")
                || lower.Contains("offset");
        }

        private static double InferStep(string key, double value, bool isFloat,
            out bool hasRange, out double min, out double max)
        {
            hasRange = false;
            min = 0;
            max = 0;
            string lower = (key ?? string.Empty).ToLowerInvariant();
            if (lower.Contains("opacity") || lower.Contains("alpha"))
            {
                hasRange = true; min = 0.0; max = 1.0;
                return 0.05;
            }
            if (lower.Contains("scale"))
            {
                hasRange = true; min = 0.25; max = 3.0;
                return 0.05;
            }
            if (isFloat)
            {
                if (Math.Abs(value) >= 20) return 1.0;
                if (Math.Abs(value) <= 1.0) return 0.05;
                return 0.25;
            }
            double abs = Math.Abs(value);
            if (abs >= 1000) return 100;
            if (abs >= 100) return 10;
            if (abs >= 20) return 5;
            return 1;
        }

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
            return false;
        }

        private static object ClampIntegerRangeToIntIfSmall(long v)
        {
            if (v >= int.MinValue && v <= int.MaxValue) return (int)v;
            return v;
        }

        public static bool ValuesEqual(object a, object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null) return false;
            if (a is bool ba && b is bool bb) return ba == bb;
            if (IsNumeric(a, out double da, out _) && IsNumeric(b, out double db, out _))
                return Math.Abs(da - db) < 1e-6;
            string sa = Convert.ToString(a, CultureInfo.InvariantCulture);
            string sb = Convert.ToString(b, CultureInfo.InvariantCulture);
            return string.Equals(sa, sb, StringComparison.Ordinal);
        }

        private static double ToDouble(object value, double fallback)
        {
            if (value == null) return fallback;
            if (value is double d) return d;
            if (value is float f) return f;
            if (value is int i) return i;
            if (value is long l) return l;
            if (double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                return parsed;
            return fallback;
        }
    }
}
