using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;
using ModSettingsMod;
using ModSettingsMod.Core;
using Xunit;

namespace ModSettingsMod.Tests
{
    public class ConfigSchemaResolverTests
    {
        private static ModContext MakeModContext(string modId, Action<ModConfig> setup = null)
        {
            string temp = Path.Combine(Path.GetTempPath(), "modsettings-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(temp, "mods", modId));
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", temp);
            ModConfig.ClearCache();
            ModRegistry.Unregister(modId);
            var ctx = ModRegistry.Register(modId, "1.2.3", "Tester", "Sample mod");
            setup?.Invoke(ctx.Config);
            return ctx;
        }

        [Fact]
        public void ResolveMod_MergesExplicitMetaAndHeuristicsAndHoistsEnabled()
        {
            var ctx = MakeModContext("SchemaTestMod", cfg =>
            {
                cfg.SetDefault("customScale", 1.25f, ConfigDoc.Of("自定义缩放"));
                cfg.SetDefault("enabled", true, ConfigDoc.Of("总开关"));
                cfg.SetDefault("toggleKey", "F7", ConfigDoc.Of("快捷键"));
                cfg.SetDefault("items", new[] { "a", "b" }, ConfigDoc.Of("列表项"));
                cfg.SetDefault("pressMode", "Hold", ConfigDoc.Of("模式"));
                cfg.SetDefault("customRanged", 50, ConfigDoc.Of("有界数值"),
                    ConfigFieldMeta.Range(10, 100, 5, ConfigDoc.All("高级"), ConfigDoc.All("步进数"), requiresRestart: true, order: 5));
            });

            var loc = new SettingsLocalization("zh-Hans");
            var schema = ConfigSchemaResolver.ResolveMod(ctx, loc);

            Assert.True(schema.HasConfig);
            Assert.Equal("enabled", schema.MasterEnabledKey);
            Assert.True(schema.MasterEnabledValue);
            Assert.Equal("enabled", schema.AllFields[0].Key);

            var ranged = schema.AllFields.Find(f => f.Key == "customRanged");
            Assert.NotNull(ranged);
            Assert.Equal(FieldEditorKind.Integer, ranged.Kind);
            Assert.True(ranged.HasRange);
            Assert.Equal(10, ranged.Min);
            Assert.Equal(100, ranged.Max);
            Assert.Equal(5, ranged.Step);
            Assert.True(ranged.RequiresRestart);
            Assert.Equal("步进数", ranged.DisplayName);
            Assert.Equal("高级", ranged.Section);

            var keyField = schema.AllFields.Find(f => f.Key == "toggleKey");
            Assert.Equal(FieldEditorKind.KeyBinding, keyField.Kind);

            var choiceField = schema.AllFields.Find(f => f.Key == "pressMode");
            Assert.Equal(FieldEditorKind.Choice, choiceField.Kind);
            Assert.Equal(2, choiceField.Choices.Length);

            var complexField = schema.AllFields.Find(f => f.Key == "items");
            Assert.Equal(FieldEditorKind.ComplexReadOnly, complexField.Kind);
            Assert.Contains("2", complexField.ComplexSummary);
            Assert.Contains("\"a\"", complexField.PrettyJson);

            ModRegistry.Unregister("SchemaTestMod");
        }

        [Fact]
        public void GroupAndFilter_FiltersByKeyCommentOrSection()
        {
            var ctx = MakeModContext("FilterTestMod", cfg => ModSettingsConfigDocs.Populate(cfg));
            var loc = new SettingsLocalization("en");
            var schema = ConfigSchemaResolver.ResolveMod(ctx, loc);

            var allSections = ConfigSchemaResolver.GroupAndFilter(schema, "", loc);
            Assert.Equal(2, allSections.Count);

            var filtered = ConfigSchemaResolver.GroupAndFilter(schema, "opacity", loc);
            Assert.Single(filtered);
            Assert.Equal(2, filtered[0].Fields.Count);

            var fontScaleField = schema.AllFields.Find(f => f.Key == "fontScale");
            Assert.NotNull(fontScaleField);
            Assert.Equal(FieldEditorKind.Float, fontScaleField.Kind);
            Assert.True(fontScaleField.HasRange);
            Assert.Equal(0.85, fontScaleField.Min, 3);
            Assert.Equal(1.50, fontScaleField.Max, 3);

            Assert.True(ConfigSchemaResolver.MatchesMod(schema, "Mod Settings"));
            Assert.False(ConfigSchemaResolver.MatchesMod(schema, "NoSuchThingXYZ"));

            ModRegistry.Unregister("FilterTestMod");
        }

        [Fact]
        public void TryParseAndSnapNumeric_ClampsAndSnapsCorrectly()
        {
            var field = new ResolvedField
            {
                Key = "opacity",
                Kind = FieldEditorKind.Float,
                HasRange = true,
                Min = 0.35,
                Max = 1.0,
                Step = 0.05,
                Value = 0.5
            };

            object snapped = ConfigSchemaResolver.SnapNumericValue(field, 0.43);
            Assert.Equal(0.45, Convert.ToDouble(snapped));

            Assert.True(ConfigSchemaResolver.TryParseTextValue(field, "1.5", out object clamped));
            Assert.Equal(1.0, Convert.ToDouble(clamped));

            Assert.False(ConfigSchemaResolver.TryParseTextValue(field, "not-num", out _));
        }
    }
}
