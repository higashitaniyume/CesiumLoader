using System;
using System.IO;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    /// <summary>每个 mod 独立的 config.json: 类型支持 / 落盘 / 损坏文件降级。</summary>
    public class ModConfigTests
    {
        private enum Quality { Low = 0, Medium = 1, High = 2 }

        private sealed class Nested
        {
            public int Level = 7;
            public string Label = "nested";
        }

        private static ModConfig NewConfig(out string dir, string modId)
        {
            dir = TestEnv.NewTempDir("config");
            // 4.0.0 起配置只有一处：模组目录里的 config.json。把加载器目录指到本用例的临时
            // 目录，让 mods 根也落在临时目录里，用例之间才不会共用一份配置
            // （上次运行留下的键或 .bak 会污染断言）。
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", dir);
            ModConfig.ClearCache();
            string modDirectory = Path.Combine(dir, "mods", modId);
            Directory.CreateDirectory(modDirectory);
            return ModConfig.ForModId(modId, modDirectory);
        }

        [Fact]
        public void ForModId_ResolvesConfigInModDirectory()
        {
            string dir;
            var cfg = NewConfig(out dir, "ConfigPathMod");

            Assert.NotNull(cfg.Path);
            Assert.Equal(Path.Combine(dir, "mods", "ConfigPathMod", "config.json"), cfg.Path);
            Assert.Equal("ConfigPathMod", cfg.ModId);
        }

        /// <summary>
        /// 4.0.0 起集中的 configs 目录不再被读取：里面有旧文件也不认。
        /// </summary>
        [Fact]
        public void LegacyConfigsDirectory_IsIgnored()
        {
            string dir;
            var cfg = NewConfig(out dir, "LegacyConfigsMod");

            string legacy = Path.Combine(dir, "configs", "LegacyConfigsMod.json");
            Directory.CreateDirectory(Path.GetDirectoryName(legacy)!);
            File.WriteAllText(legacy, "{\"speed\": 99.5, \"fromConfigs\": true}");

            Assert.False(cfg.Reload());
            Assert.False(cfg.Has("fromConfigs"));
            Assert.Equal(0f, cfg.GetFloat("speed", 0f));
        }

        /// <summary>
        /// 旧平铺布局（mods\X.dll）的 ModContext.Directory 就是 mods 根：必须落到
        /// mods\&lt;ModId&gt;\config.json，不能几个平铺模组共用 mods\config.json。
        /// </summary>
        [Fact]
        public void FlatLayoutMod_DoesNotShareModsRootConfig()
        {
            string dir = TestEnv.NewTempDir("config-flat");
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", dir);
            ModConfig.ClearCache();

            string modsRoot = Path.Combine(dir, "mods");
            Directory.CreateDirectory(modsRoot);

            var cfg = ModConfig.ForModId("FlatMod", modsRoot);

            Assert.Equal(Path.Combine(modsRoot, "FlatMod", "config.json"), cfg.Path);
        }

        [Fact]
        public void MissingFile_LoadsEmptyWithDefaults()
        {
            string dir;
            var cfg = NewConfig(out dir, "MissingFileMod");

            Assert.False(File.Exists(cfg.Path));
            Assert.False(cfg.Has("speed"));
            Assert.Equal(0, cfg.Count);
            Assert.Equal(5.5f, cfg.GetFloat("speed", 5.5f));
            Assert.Equal("fallback", cfg.GetString("name", "fallback"));
        }

        [Fact]
        public void SetAndGet_RoundTripsScalarTypes()
        {
            string dir;
            var cfg = NewConfig(out dir, "ScalarMod");

            cfg.Set("speed", 5.0f);
            cfg.Set("count", 3);
            cfg.Set("enabled", true);
            cfg.Set("label", "hello");
            cfg.Set("ratio", 0.25d);
            cfg.Set("quality", Quality.High);

            Assert.Equal(5.0f, cfg.GetFloat("speed"));
            Assert.Equal(3, cfg.GetInt("count"));
            Assert.True(cfg.GetBool("enabled"));
            Assert.Equal("hello", cfg.GetString("label"));
            Assert.Equal(0.25d, cfg.GetDouble("ratio"));
            Assert.Equal(Quality.High, cfg.GetEnum("quality", Quality.Low));
        }

        [Fact]
        public void Get_TypeMismatchOrMissing_ReturnsDefault()
        {
            string dir;
            var cfg = NewConfig(out dir, "MismatchMod");

            cfg.Set("label", "not a number");

            Assert.Equal(42, cfg.GetInt("label", 42));
            Assert.Equal(1.5f, cfg.GetFloat("nope", 1.5f));
            Assert.Equal(Quality.Medium, cfg.GetEnum("nope", Quality.Medium));
            Assert.False(cfg.TryGet<int>("nope", out _));
        }

        [Fact]
        public void TryGet_ReportsPresence()
        {
            string dir;
            var cfg = NewConfig(out dir, "TryGetMod");
            cfg.Set("fov", 60);

            int value;
            Assert.True(cfg.TryGet("fov", out value));
            Assert.Equal(60, value);
        }

        [Fact]
        public void NestedObject_IsSerializedAndRestored()
        {
            string dir;
            var cfg = NewConfig(out dir, "NestedMod");

            cfg.Set("inner", new Nested { Level = 9, Label = "deep" });
            Assert.True(cfg.Save());

            var reloaded = ModConfig.ForModId("NestedMod", Path.Combine(dir, "mods", "NestedMod"));
            Assert.True(reloaded.Reload());

            var inner = reloaded.Get<Nested>("inner");
            Assert.NotNull(inner);
            Assert.Equal(9, inner.Level);
            Assert.Equal("deep", inner.Label);
        }

        [Fact]
        public void Set_MarksDirty_SaveClearsIt()
        {
            string dir;
            var cfg = NewConfig(out dir, "DirtyMod");

            Assert.False(cfg.IsDirty);
            cfg.Set("speed", 10f);
            Assert.True(cfg.IsDirty);

            Assert.True(cfg.Save());
            Assert.False(cfg.IsDirty);
            Assert.True(cfg.SaveIfDirty());    // 已干净 → 视为成功, 不重复写
        }

        [Fact]
        public void Save_ThenReload_PersistsValues()
        {
            string dir;
            var cfg = NewConfig(out dir, "PersistMod");

            cfg.Set("speed", 12.5f);
            cfg.Set("toggleKey", "F1");
            cfg.Set("invertY", true);
            Assert.True(cfg.Save());

            Assert.True(File.Exists(cfg.Path));
            string text = File.ReadAllText(cfg.Path);
            Assert.Contains("\n", text);         // 美化输出, 便于人工编辑
            Assert.Contains("speed", text);

            // 模拟重启: 清缓存后重新加载
            ModConfig.ClearCache();
            var again = ModConfig.ForModId("PersistMod", Path.Combine(dir, "mods", "PersistMod"));
            Assert.Equal(12.5f, again.GetFloat("speed"));
            Assert.Equal("F1", again.GetString("toggleKey"));
            Assert.True(again.GetBool("invertY"));
        }

        [Fact]
        public void ModifyThenReload_DiscardsUnsavedChanges()
        {
            string dir;
            var cfg = NewConfig(out dir, "ReloadMod");
            cfg.Set("speed", 1f);
            cfg.Save();

            cfg.Set("speed", 99f);
            Assert.True(cfg.Reload());

            Assert.Equal(1f, cfg.GetFloat("speed"));
            Assert.False(cfg.IsDirty);
        }

        [Fact]
        public void RemoveAndClear_UpdateCount()
        {
            string dir;
            var cfg = NewConfig(out dir, "RemoveMod");
            cfg.Set("a", 1);
            cfg.Set("b", 2);
            Assert.Equal(2, cfg.Count);

            Assert.True(cfg.Remove("a"));
            Assert.False(cfg.Remove("a"));
            Assert.Equal(1, cfg.Count);

            cfg.Clear();
            Assert.Equal(0, cfg.Count);
            Assert.True(cfg.IsDirty);
        }

        [Fact]
        public void CorruptFile_IsBackedUpAndLoadsEmpty()
        {
            string dir;
            var cfg = NewConfig(out dir, "CorruptMod");
            File.WriteAllText(cfg.Path, "{ this is not json");

            Assert.False(cfg.Reload());
            Assert.Equal(0, cfg.Count);
            Assert.True(File.Exists(cfg.Path + ".bak"), "损坏的配置应被备份为 .bak");
        }

        [Fact]
        public void NonObjectTopLevel_IsIgnoredWithoutThrowing()
        {
            string dir;
            var cfg = NewConfig(out dir, "ArrayMod");
            File.WriteAllText(cfg.Path, "[1,2,3]");

            Assert.False(cfg.Reload());
            Assert.Equal(0, cfg.Count);
        }

        [Fact]
        public void All_ReturnsSnapshotNotLiveData()
        {
            string dir;
            var cfg = NewConfig(out dir, "SnapshotMod");
            cfg.Set("speed", 1f);

            var snapshot = cfg.All;
            cfg.Set("speed", 2f);

            Assert.Equal(1f, (float)snapshot["speed"]);
        }

        [Fact]
        public void EmptyKeyAndNullValues_DoNotThrow()
        {
            string dir;
            var cfg = NewConfig(out dir, "EdgeMod");

            cfg.Set<string>(null, "x");
            cfg.Set("nullValue", (string)null);

            Assert.False(cfg.Has(null));       // 空 key 被忽略
            Assert.Equal(1, cfg.Count);        // 只有 nullValue 生效
            Assert.True(cfg.Has("nullValue"));
            Assert.Null(cfg.GetString("nullValue"));
        }

        [Fact]
        public void SetDefault_OnlySetsWhenKeyMissing()
        {
            string dir;
            var cfg = NewConfig(out dir, "SetDefaultMod");

            Assert.True(cfg.SetDefault("step", 10));
            Assert.Equal(10, cfg.GetInt("step"));

            // 第二次调用不覆盖已有值
            Assert.False(cfg.SetDefault("step", 20));
            Assert.Equal(10, cfg.GetInt("step"));
        }

        [Fact]
        public void ReloadIfChanged_DetectsExternalFileModificationAndFiresEvent()
        {
            string dir;
            var cfg = NewConfig(out dir, "HotReloadMod");
            cfg.Set("speed", 2.0f);
            cfg.Save();

            long initialRevision = cfg.Revision;
            Assert.True(initialRevision > 0);

            // 未改变时返回 false，且不触发事件
            int eventCount = 0;
            cfg.Changed += _ => eventCount++;
            Assert.False(cfg.ReloadIfChanged());
            Assert.Equal(0, eventCount);
            Assert.Equal(initialRevision, cfg.Revision);

            // 模拟外部编辑器修改文件
            File.WriteAllText(cfg.Path, "{\n  \"speed\": 3.5,\n  \"newKey\": true\n}");

            // 热重载应返回 true 并触发 Changed 事件
            Assert.True(cfg.ReloadIfChanged());
            Assert.Equal(1, eventCount);
            Assert.True(cfg.Revision > initialRevision);
            Assert.Equal(3.5f, cfg.GetFloat("speed"));
            Assert.True(cfg.GetBool("newKey"));

            // 再次调用无变化
            Assert.False(cfg.ReloadIfChanged());
            Assert.Equal(1, eventCount);
        }

        [Fact]
        public void ReloadIfChanged_CorruptExternalFile_KeepsCurrentConfigAndDoesNotBackup()
        {
            string dir;
            var cfg = NewConfig(out dir, "SafeCorruptMod");
            cfg.Set("speed", 5.0f);
            cfg.Save();

            // 模拟外部写入中断或损坏格式
            File.WriteAllText(cfg.Path, "{ broken json content");

            int eventCount = 0;
            cfg.Changed += _ => eventCount++;

            // 热重载失败时应返回 false，不触发 Changed，且绝不能生成 .bak 或修改原文件
            Assert.False(cfg.ReloadIfChanged());
            Assert.Equal(0, eventCount);
            Assert.Equal(5.0f, cfg.GetFloat("speed"));
            Assert.False(File.Exists(cfg.Path + ".bak"), "热重载不应把正在编辑的文件备份为 .bak");
            Assert.True(File.Exists(cfg.Path), "原损坏文件应完整保留供用户修正");
        }

        [Fact]
        public void TryGet_TypeMismatch_ReturnsFalse()
        {
            string dir;
            var cfg = NewConfig(out dir, "TryGetTypeMismatchMod");
            cfg.Set("count", "not-an-int");

            int parsed;
            Assert.False(cfg.TryGet("count", out parsed));
            Assert.Equal(0, parsed);

            cfg.Set("count", "42");
            Assert.True(cfg.TryGet("count", out parsed));
            Assert.Equal(42, parsed);
        }

        [Fact]
        public void ReloadIfChanged_IsolatesThrowingSubscriber()
        {
            string dir;
            var cfg = NewConfig(out dir, "SubscriberIsolationMod");
            cfg.Set("speed", 1.0f);
            cfg.Save();

            int secondCalled = 0;
            cfg.Changed += _ => throw new InvalidOperationException("boom");
            cfg.Changed += _ => secondCalled++;

            File.WriteAllText(cfg.Path, "{\n  \"speed\": 2.0\n}");
            Assert.True(cfg.ReloadIfChanged());
            Assert.Equal(1, secondCalled);
        }
    }
}
