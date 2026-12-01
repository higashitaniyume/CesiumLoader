using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    /// <summary>
    /// 加载界面配置(boot-overlay.json)与角色动画抽签池的离线行为。
    /// 这些用例不碰 Unity / 游戏程序集, 只验证解析、夹紧、旧键兼容与抽签分布。
    /// </summary>
    [Collection("BootCoordinator")]
    public sealed class BootOverlaySettingsTests : IDisposable
    {
        public BootOverlaySettingsTests()
        {
            BootOverlaySettings.ResetForTesting();
            BootMascotPool.ResetForTesting();
            BootMascotState.ResetForTesting();
            BootCoordinator.ResetForTesting(() => 1000);
            BootCoordinator.OverlayEnabled = false;
        }

        public void Dispose()
        {
            BootCoordinator.ResetForTesting();
            BootMascotPool.ResetForTesting();
            BootOverlaySettings.ResetForTesting();
            BootMascotState.ResetForTesting();
        }

        // =====================================================================
        // 配置文件解析
        // =====================================================================

        [Fact]
        public void Defaults_MatchDocumentedValues()
        {
            var settings = new BootOverlaySettings();
            settings.Normalize();

            Assert.False(settings.Enabled);
            // 默认自动进入游戏(不等点击), 背景不透明度默认 0.95
            Assert.False(settings.WaitForClick);
            Assert.Equal(0.95f, settings.BackgroundOpacity, 3);
            Assert.Equal(9, settings.TimelineRows);
            Assert.Equal(172f, settings.MascotHeightPx, 3);
            Assert.Equal("random", settings.MascotMode);
            Assert.True(settings.MascotEnabled);
            Assert.True(settings.MascotFlip);
            Assert.Equal(3000, settings.MascotLoadTimeoutMs);
            Assert.Equal(3, settings.MascotMaxAttempts);
        }

        [Fact]
        public void DefaultFileText_IsParseableAndStripCommentsKeepsUrls()
        {
            string text = BootOverlaySettings.BuildDefaultFileText();
            var parsed = BootOverlaySettings.Parse(text, "inline");

            Assert.NotNull(parsed);
            Assert.False(parsed.Enabled);
            Assert.False(parsed.WaitForClick);
            Assert.Equal(0.95f, parsed.BackgroundOpacity, 3);
            Assert.Equal("Enter,Space", parsed.EnterKeys);

            // 注释剥离不能误伤字符串里的 //
            string withUrl = "{ \"mascotKey\": \"http://example/a\" }";
            Assert.Contains("http://example/a", BootOverlaySettings.StripComments(withUrl));
        }

        [Fact]
        public void BackgroundOpacity_IsClampedAndIndependentOfColors()
        {
            var settings = BootOverlaySettings.Parse("{ \"backgroundOpacity\": 5, \"backgroundColor\": \"#102030\" }", "inline");

            Assert.NotNull(settings);
            Assert.Equal(1f, settings.BackgroundOpacity, 3);
            Assert.Equal(1f, settings.BackgroundValue.a, 3);
            Assert.Equal(0x10 / 255f, settings.BackgroundValue.r, 3);
            Assert.Equal(0x20 / 255f, settings.BackgroundValue.g, 3);
            Assert.Equal(0x30 / 255f, settings.BackgroundValue.b, 3);
        }

        [Fact]
        public void ZeroOpacity_MakesBackgroundFullyTransparent_ButTextColorsStayOpaque()
        {
            var settings = BootOverlaySettings.Parse("{ \"backgroundOpacity\": 0 }", "inline");

            Assert.NotNull(settings);
            Assert.Equal(0f, settings.BackgroundValue.a, 3);
            // 横幅/进度条不受 backgroundOpacity 影响
            Assert.True(settings.BannerValue.a > 0.5f);
            Assert.True(settings.ProgressValue.a > 0.5f);
        }

        [Theory]
        [InlineData("\"#FBB8D9\"", 0xFB, 0xB8, 0xD9)]
        [InlineData("\"#fbb8d9\"", 0xFB, 0xB8, 0xD9)]
        [InlineData("\"FBB8D9\"", 0xFB, 0xB8, 0xD9)]
        public void ColorParsing_AcceptsHexWithOrWithoutHash(string literal, int r, int g, int b)
        {
            var settings = BootOverlaySettings.Parse("{ \"accentColor\": " + literal + " }", "inline");

            Assert.NotNull(settings);
            Assert.Equal(r / 255f, settings.AccentValue.r, 3);
            Assert.Equal(g / 255f, settings.AccentValue.g, 3);
            Assert.Equal(b / 255f, settings.AccentValue.b, 3);
        }

        [Fact]
        public void InvalidColor_FallsBackToDefault()
        {
            var settings = BootOverlaySettings.Parse("{ \"accentColor\": \"not-a-color\" }", "inline");

            Assert.NotNull(settings);
            Assert.Equal(0xF0 / 255f, settings.AccentValue.r, 3);
        }

        [Fact]
        public void NumericRanges_AreClamped()
        {
            var settings = BootOverlaySettings.Parse(
                "{ \"timelineRows\": 999, \"rowSpacing\": 1, \"mascotHeightPx\": 2, \"mascotSpeed\": 99, " +
                "\"mascotLoadTimeoutMs\": 1, \"mascotMaxAttempts\": 0, \"exitFadeSeconds\": 0 }", "inline");

            Assert.NotNull(settings);
            Assert.Equal(14, settings.TimelineRows);
            Assert.Equal(40f, settings.RowSpacing, 3);
            Assert.Equal(64f, settings.MascotHeightPx, 3);
            Assert.Equal(2f, settings.MascotSpeed, 3);
            Assert.Equal(500, settings.MascotLoadTimeoutMs);
            Assert.Equal(1, settings.MascotMaxAttempts);
            Assert.Equal(0.05f, settings.ExitFadeSeconds, 3);
        }

        [Fact]
        public void MascotMode_IsNormalized()
        {
            Assert.Equal("off", BootOverlaySettings.Parse("{ \"mascotMode\": \"DISABLED\" }", "inline").MascotMode);
            Assert.Equal("fixed", BootOverlaySettings.Parse("{ \"mascotMode\": \"Fixed\" }", "inline").MascotMode);
            Assert.Equal("random", BootOverlaySettings.Parse("{ \"mascotMode\": \"whatever\" }", "inline").MascotMode);
        }

        [Fact]
        public void BrokenJson_ReturnsNull_SoCallerKeepsPreviousSettings()
        {
            Assert.Null(BootOverlaySettings.Parse("{ this is not json", "inline"));
            Assert.Null(BootOverlaySettings.Parse("", "inline"));
        }

        [Fact]
        public void EnvironmentVariables_OverrideFileValues_WhileEnabledStaysHardcodedOff()
        {
            try
            {
                // 默认已经是自动进入(false), 这里反过来用 "1" 才验得出优先级;
                // Enabled 已在代码中硬编码禁用, 即使环境变量与配置文件均为 true 也必须保持 false。
                Environment.SetEnvironmentVariable(BootOverlaySettings.EnabledEnvName, "1");
                Environment.SetEnvironmentVariable(BootOverlaySettings.WaitForClickEnvName, "1");

                var settings = BootOverlaySettings.Parse("{ \"enabled\": true, \"waitForClick\": false }", "inline");

                Assert.NotNull(settings);
                Assert.False(settings.Enabled);
                Assert.True(settings.WaitForClick);
            }
            finally
            {
                Environment.SetEnvironmentVariable(BootOverlaySettings.EnabledEnvName, null);
                Environment.SetEnvironmentVariable(BootOverlaySettings.WaitForClickEnvName, null);
            }
        }

        // =====================================================================
        // 抽签池
        // =====================================================================

        [Fact]
        public void ParseCatalogFile_ExtractsWalkKeysOnly()
        {
            string catalog = "{\"m_KeyDataString\":\"" + ToBase64(
                "Hero101_Walk_PC\u0000Hero101_01_Walk_PC\u0000Hero101_01_Idle_PC\u0000UT_Hero_Card_101\u0000") + "\"}";
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cesium-catalog-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, catalog);
            try
            {
                var pool = BootMascotPool.ParseCatalogFile(path);

                Assert.NotNull(pool);
                Assert.Equal(2, pool.Count);
                Assert.Equal("Hero101_01_Walk_PC", pool[0].Key);
                Assert.Equal("Hero101_01", pool[0].SkinName);
                Assert.Equal(101, pool[0].HeroId);
            }
            finally
            {
                try { File.Delete(path); } catch { }
            }
        }

        private static string ToBase64(string text)
        {
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));
        }

        [Fact]
        public void Pick_ReturnsPoolMembers_AndHonoursAvoidList()
        {
            BootMascotPool.SetPoolForTesting(new List<string>
            {
                "Hero101_Walk_PC", "Hero102_Walk_PC", "Hero103_Walk_PC"
            });

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < 400; i++) seen.Add(BootMascotPool.Pick(null, 0));

            Assert.Equal(3, seen.Count);

            // 最近一条 = Hero101_Walk_PC 时, 应当尽量避开它
            int picked101 = 0;
            for (int i = 0; i < 400; i++)
            {
                if (BootMascotPool.Pick("Hero101_Walk_PC", 1) == "Hero101_Walk_PC") picked101++;
            }
            Assert.True(picked101 < 80, "避重列表应显著降低重复概率, 实际 " + picked101 + "/400");
        }

        [Fact]
        public void Pick_EmptyPool_FallsBackToOfficialDefault()
        {
            BootMascotPool.SetPoolForTesting(new List<string>());

            Assert.Equal(BootMascotPool.DefaultMascotKey, BootMascotPool.Pick(null, 10));
        }

        [Fact]
        public void RecentState_RoundTripsAndDeduplicatesConsecutive()
        {
            BootMascotState.RememberPick("Hero101_Walk_PC");
            BootMascotState.RememberPick("Hero101_Walk_PC");
            BootMascotState.RememberPick("Hero102_Walk_PC");

            var recent = BootMascotPool.ParseRecent(BootMascotState.ReadRecent());
            Assert.Equal(2, recent.Count);
            Assert.Equal("Hero101_Walk_PC", recent[0]);
            Assert.Equal("Hero102_Walk_PC", recent[1]);
        }

        // 回归: 旧实现拿**公司层**目录名(常见是 feimo)去匹配 "Astral",
        // 于是 LocalLow\<公司>\<产品>\com.unity.addressables 永远进不去,
        // 池子一直为空、抽签静默回退到官方默认角色。这里直接验产品层的匹配规则。
        [Theory]
        [InlineData("AstralParty_CN", true)]
        [InlineData("AstralParty_INT", true)]
        [InlineData("AstralParty_CN_profiles", true)]
        [InlineData("feimo", false)]
        [InlineData("toyslab", false)]
        public void IsAstralProduct_MatchesProductLevelNotCompanyLevel(string directoryName, bool expected)
        {
            Assert.Equal(expected, BootMascotPool.IsAstralProductForTesting(directoryName));
        }

        // 回归: 皮肤表的 Character 字段就是 <base>_Walk_PC 里的 <base>,
        // 但同一个表里还有 UT_Hero_Card_107_04 这类 UI 图名, 必须排掉, 否则会拼出不存在的 key。
        [Theory]
        [InlineData("Hero101", true)]
        [InlineData("Hero107_04", true)]
        [InlineData("Hero107_Max", true)]
        [InlineData("Hero_Card_107", false)]
        [InlineData("UT_Hero_Bust_107_04", false)]
        [InlineData("Hero_ThinCard_107", false)]
        [InlineData("Hero107_0", false)]
        [InlineData("Hero1", false)]
        public void IsHeroBaseName_AcceptsSkinBasesOnly(string value, bool expected)
        {
            Assert.Equal(expected, BootMascotPool.IsHeroBaseNameForTesting(value));
        }
    }
}
