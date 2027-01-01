using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public class ModConfigLiveEditTests
    {
        private sealed class DummyHotMod : ModBase
        {
            public int ConfigChangedCount;
            public override void OnConfigChanged()
            {
                ConfigChangedCount++;
            }
        }

        private static ModConfig NewIsolatedConfig(out string modDir, string modId)
        {
            string root = TestEnv.NewTempDir("sdk-live-cfg");
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", root);
            ModConfig.ClearCache();
            modDir = Path.Combine(root, "mods", modId);
            Directory.CreateDirectory(modDir);
            return ModConfig.ForModId(modId, modDir);
        }

        [Fact]
        public void JsonScalarPatcher_PreservesCommentsFormattingAndNestedKeys()
        {
            string source = "{\n" +
                            "  // 顶部注释\n" +
                            "  \"enabled\": true,\n" +
                            "  \"opacity\": 0.36,\n" +
                            "  \"toggleKey\": \"H\",\n" +
                            "  \"nested\": {\n" +
                            "    \"enabled\": false,\n" +
                            "    \"note\": \"keep me\"\n" +
                            "  },\n" +
                            "  /* 块注释 */\n" +
                            "  \"_comments\": {\n" +
                            "    \"enabled\": {\n" +
                            "      \"zh-Hans\": \"总开关\"\n" +
                            "    }\n" +
                            "  }\n" +
                            "}\n";

            var updates = new Dictionary<string, object>
            {
                { "enabled", false },
                { "opacity", 0.75 },
                { "toggleKey", "F7" }
            };

            Assert.True(JsonScalarPatcher.TryPatchTopLevelScalars(source, updates, out string patched));
            Assert.Contains("// 顶部注释", patched);
            Assert.Contains("/* 块注释 */", patched);
            Assert.Contains("\"enabled\": false", patched);
            Assert.Contains("\"opacity\": 0.75", patched);
            Assert.Contains("\"toggleKey\": \"F7\"", patched);
            Assert.Contains("\"zh-Hans\": \"总开关\"", patched);

            // Verify nested "enabled" was not replaced if we only changed opacity
            var onlyOpacity = new Dictionary<string, object> { { "opacity", 0.5 } };
            Assert.True(JsonScalarPatcher.TryPatchTopLevelScalars(source, onlyOpacity, out string patched2));
            Assert.Contains("\"enabled\": true", patched2);
            Assert.Contains("\"nested\": {\n    \"enabled\": false", patched2);
        }

        [Fact]
        public void JsonScalarPatcher_RejectsMissingKeyOrNonObject()
        {
            Assert.False(JsonScalarPatcher.TryPatchTopLevelScalars("[1,2,3]", new Dictionary<string, object> { { "a", 1 } }, out _));
            Assert.False(JsonScalarPatcher.TryPatchTopLevelScalars("{\"a\":1}", new Dictionary<string, object> { { "missing", 2 } }, out _));
            Assert.False(JsonScalarPatcher.TryPatchTopLevelScalars("{\"nested\":{\"a\":1}}", new Dictionary<string, object> { { "a", 2 } }, out _));
        }

        [Fact]
        public void SetDefault_RecordsDefaultEvenWhenKeyAlreadyExistsInFile()
        {
            var cfg = NewIsolatedConfig(out _, "RecordedDefaultsMod");
            File.WriteAllText(cfg.Path, "{\"speed\": 5.0}");
            Assert.True(cfg.Reload());

            // File already has speed=5.0, so SetDefault returns false, yet records default=2.0
            Assert.False(cfg.SetDefault("speed", 2.0));
            Assert.Equal(5.0, cfg.GetDouble("speed"));
            Assert.True(cfg.TryGetDefault("speed", out object defVal));
            Assert.Equal(2.0, Convert.ToDouble(defVal));
        }

        [Fact]
        public void ApplyExternalValues_WritesDiskAndPreventsDuplicatePollerReload()
        {
            var cfg = NewIsolatedConfig(out _, "NoDupReloadMod");
            File.WriteAllText(cfg.Path, "{\n  // keep comment\n  \"enabled\": true,\n  \"count\": 10\n}\n");
            Assert.True(cfg.Reload());

            int changedEvents = 0;
            cfg.Changed += _ => changedEvents++;

            var outcome = cfg.ApplyExternalValues(new Dictionary<string, object>
            {
                { "enabled", false },
                { "count", 42 }
            }, persist: true, invokeChanged: true);

            Assert.Equal(ConfigApplyOutcome.AppliedAndSaved, outcome);
            Assert.Equal(1, changedEvents);
            Assert.False(cfg.GetBool("enabled"));
            Assert.Equal(42, cfg.GetInt("count"));

            string disk = File.ReadAllText(cfg.Path);
            Assert.Contains("// keep comment", disk);
            Assert.Contains("\"count\": 42", disk);

            // Background poller check immediately afterwards must see no external change
            Assert.False(cfg.ReloadIfChanged());
            Assert.Equal(1, changedEvents);
        }

        [Fact]
        public void ModHost_ApplyExternalConfig_InvokesBothChangedAndOnConfigChanged()
        {
            var cfg = NewIsolatedConfig(out _, "DummyHotMod");
            cfg.SetDefault("power", 10);
            cfg.Save();

            var ctx = ModRegistry.Register("DummyHotMod", "1.0.0");
            var mod = new DummyHotMod();
            ctx.Mod = mod;
            ctx.State = ModLifecycleState.Initialized;

            int eventCount = 0;
            ctx.Config.Changed += _ => eventCount++;

            var outcome = ModHost.ApplyExternalConfig(ctx, "power", 99, persist: true);
            Assert.Equal(ConfigApplyOutcome.AppliedAndSaved, outcome);
            Assert.Equal(1, eventCount);
            Assert.Equal(1, mod.ConfigChangedCount);
            Assert.Equal(99, ctx.Config.GetInt("power"));
            Assert.True(ModHost.OverridesConfigChanged(ctx));

            ModRegistry.Unregister("DummyHotMod");
        }

        [Fact]
        public void GetComment_ResolvesLanguageAndFallbacks()
        {
            var cfg = NewIsolatedConfig(out _, "CommentFallbackMod");
            cfg.SetDefault("alpha", 0.5, ConfigDoc.Of("透明度", "透明度", "Opacity", "不透明度"));
            cfg.SetDefault("onlyZh", true, ConfigDoc.Of("仅中文"));

            Assert.Equal("Opacity", cfg.GetComment("alpha", "en-US"));
            Assert.Equal("透明度", cfg.GetComment("alpha", "zh-TW"));
            Assert.Equal("不透明度", cfg.GetComment("alpha", "ja-JP"));
            Assert.Equal("仅中文", cfg.GetComment("onlyZh", "en"));
        }

        [Fact]
        public void ConfigFieldMeta_RegistersInMemoryWithoutPollutingJson()
        {
            var cfg = NewIsolatedConfig(out _, "MetaCleanJsonMod");
            var meta = ConfigFieldMeta.Range(0.1, 1.0, 0.05, ConfigDoc.All("Visual"));
            cfg.SetDefault("opacity", 0.5, ConfigDoc.All("Opacity"), meta);
            Assert.True(cfg.Save());

            var fetched = cfg.GetFieldMeta("opacity");
            Assert.NotNull(fetched);
            Assert.Equal(0.1, fetched.Min);
            Assert.Equal(1.0, fetched.Max);

            string json = File.ReadAllText(cfg.Path);
            Assert.DoesNotContain("RequiresRestart", json);
            Assert.DoesNotContain("Visual", json);
        }

        [Fact]
        public void ModSettingsBridge_RegisterTryOpenAndCleanup()
        {
            string received = null;
            var reg = ModSettingsBridge.Register(modId => { received = modId ?? "(none)"; return true; });
            Assert.True(ModSettingsBridge.IsAvailable);
            Assert.True(ModSettingsBridge.TryOpen("CombatOddsMod"));
            Assert.Equal("CombatOddsMod", received);

            reg.Dispose();
            Assert.False(ModSettingsBridge.IsAvailable);
            Assert.False(ModSettingsBridge.TryOpen("CombatOddsMod"));
        }
    }
}
