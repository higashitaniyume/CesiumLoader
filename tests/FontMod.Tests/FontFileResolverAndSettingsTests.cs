using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using CesiumLoader.SDK.Configuration;
using FontMod;
using Xunit;

namespace FontMod.Tests
{
    public sealed class FontFileResolverAndSettingsTests
    {
        [Fact]
        public void NormalizeName_StripsSpacesHyphensUnderscoresAndLowercases()
        {
            Assert.Equal("microsoftyaheiui", FontFileResolver.NormalizeName("Microsoft YaHei UI"));
            Assert.Equal("fzxiaozhuantis13", FontFileResolver.NormalizeName("FZXiaoZhuanTi-S13"));
            Assert.Equal("方正小篆体gbk", FontFileResolver.NormalizeName("方正小篆体_GBK"));
            Assert.Equal("", FontFileResolver.NormalizeName(null));
            Assert.Equal("", FontFileResolver.NormalizeName("   "));
        }

        [Fact]
        public void Resolve_ExplicitFontPath_FindsAbsoluteAndRelativeFiles()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "FontModTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string fakeFont = Path.Combine(tempDir, "demo.ttf");
                File.WriteAllBytes(fakeFont, new byte[] { 0, 1, 0, 0 });

                ResolvedFontFile abs = FontFileResolver.Resolve(fakeFont, "", "", "", "", null, null, null);
                Assert.NotNull(abs);
                Assert.Equal(Path.GetFullPath(fakeFont), abs.FilePath);
                Assert.Equal(0, abs.FaceIndex);

                ResolvedFontFile rel = FontFileResolver.Resolve("demo.ttf", "", "", tempDir, "", null, null, null);
                Assert.NotNull(rel);
                Assert.Equal(Path.GetFullPath(fakeFont), rel.FilePath);

                ResolvedFontFile missing = FontFileResolver.Resolve(
                    Path.Combine(tempDir, "does-not-exist.ttf"), "", "", tempDir, "", null, null, null);
                Assert.Null(missing);
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public async Task FontFileCache_ReusesBackgroundParsedFaces()
        {
            string path = Path.Combine(Path.GetTempPath(), "FontMod_" + Guid.NewGuid().ToString("N") + ".ttf");
            try
            {
                File.WriteAllBytes(path, MinimalFont("Preloaded"));
                var cache = new FontFileResolver.FontFileCache();

                var preloaded = await Task.Run(() => cache.Read(path, out _));
                Assert.Equal("preloaded", Assert.Single(Assert.Single(preloaded).Names));

                var reused = cache.Read(path, out bool cacheHit);
                Assert.True(cacheHit);
                Assert.Same(preloaded, reused);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FontFileCache_ReparsesWhenTheFileChanges()
        {
            string path = Path.Combine(Path.GetTempPath(), "FontMod_" + Guid.NewGuid().ToString("N") + ".ttf");
            try
            {
                File.WriteAllBytes(path, MinimalFont("Before"));
                var before = DateTime.UtcNow.AddMinutes(-2);
                File.SetLastWriteTimeUtc(path, before);
                var cache = new FontFileResolver.FontFileCache();
                Assert.Equal("before", Assert.Single(Assert.Single(cache.Read(path, out _)).Names));

                File.WriteAllBytes(path, MinimalFont("After"));
                File.SetLastWriteTimeUtc(path, before.AddMinutes(1));
                var updated = cache.Read(path, out bool cacheHit);

                Assert.False(cacheHit);
                Assert.Equal("after", Assert.Single(Assert.Single(updated).Names));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void FontFileCache_RestoresAnIndexAcrossInstancesAndInvalidatesChangedFiles()
        {
            string font = Path.Combine(Path.GetTempPath(), "FontMod_" + Guid.NewGuid().ToString("N") + ".ttf");
            string snapshot = Path.ChangeExtension(font, ".json");
            try
            {
                File.WriteAllBytes(font, MinimalFont("Original"));
                var stamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234);
                File.SetLastWriteTimeUtc(font, stamp);

                var original = new FontFileResolver.FontFileCache();
                original.Read(font, out _);
                original.Save(snapshot, new[] { font });

                var restarted = new FontFileResolver.FontFileCache();
                Assert.Equal(1, restarted.Restore(snapshot));
                Assert.Equal("original", Assert.Single(Assert.Single(restarted.Read(font, out bool reused)).Names));
                Assert.True(reused);

                File.WriteAllBytes(font, MinimalFont("Changed"));
                File.SetLastWriteTimeUtc(font, stamp.AddMinutes(1));
                Assert.Equal("changed", Assert.Single(Assert.Single(restarted.Read(font, out reused)).Names));
                Assert.False(reused);
            }
            finally
            {
                File.Delete(font);
                File.Delete(snapshot);
            }
        }

        private static byte[] MinimalFont(string family)
        {
            const int tableStart = 28;
            const int stringsStart = 18;
            byte[] name = Encoding.BigEndianUnicode.GetBytes(family);
            byte[] font = new byte[tableStart + stringsStart + name.Length];

            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(0), 0x00010000);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), 1);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(12), 0x6E616D65);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(20), tableStart);
            BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(24), (uint)(stringsStart + name.Length));

            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 4), stringsStart);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 6), 3);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 8), 1);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 10), 0x0409);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 12), 1);
            BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(tableStart + 14), (ushort)name.Length);
            Array.Copy(name, 0, font, tableStart + stringsStart, name.Length);
            return font;
        }


        [Fact]
        public void FontSettings_ReadNull_ReturnsExpectedV11Defaults()
        {
            FontSettings s = FontSettings.Read(null);

            Assert.True(s.Enabled);
            Assert.Equal("", s.FontFamily);
            Assert.Equal("", s.FontPath);
            Assert.True(s.ApplyToAllFonts);
            Assert.True(s.ReplaceTmpFonts);
            Assert.True(s.BridgeDynamicToSdf);
            Assert.True(s.ReplaceSceneTmpText);
            Assert.Equal(4096, s.AtlasSize);
            Assert.Equal(48, s.SamplingPointSize);
            Assert.Equal(5, s.AtlasPadding);
            Assert.Equal(1.0f, s.TmpFontScale);
            Assert.Equal(0.0f, s.NormalWeight);
            Assert.Equal(0.15f, s.BoldWeight);
            Assert.True(s.WarmupGameCharset);
            Assert.False(s.HasTarget);
        }

        [Fact]
        public void FontSettings_HasTargetAndComparison_RespectsFontPathAndSdfParams()
        {
            FontSettings a = FontSettings.Read(null);
            FontSettings b = FontSettings.Read(null);

            Assert.True(a.SameTarget(b));

            a.FontPath = @"C:\Fonts\Test.ttf";
            Assert.True(a.HasTarget);
            Assert.False(a.SameAssetConfig(b));

            b.FontPath = @"C:\Fonts\Test.ttf";
            Assert.True(a.SameAssetConfig(b));

            b.BoldWeight = 0.0f;
            Assert.False(a.SameAssetConfig(b));

            b.BoldWeight = a.BoldWeight;
            b.ApplyToAllFonts = false;
            Assert.True(a.SameAssetConfig(b));
            Assert.False(a.SameTarget(b));
        }

        [Fact]
        public void FontSettings_ClampsOutOfRangeValuesFromConfig()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "FontModCfg_" + Guid.NewGuid().ToString("N"));
            string prevLoaderDir = Environment.GetEnvironmentVariable("CESIUM_LOADER_DIR");
            try
            {
                Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", tempDir);
                ModConfig.ClearCache();

                string modId = "FontModTest_" + Guid.NewGuid().ToString("N");
                // 4.0.0 起配置只在模组目录里：<mods>\<ModId>\config.json。
                string modDir = Path.Combine(tempDir, "mods", modId);
                Directory.CreateDirectory(modDir);
                string cfgFile = Path.Combine(modDir, "config.json");
                File.WriteAllText(cfgFile,
                    "{\"atlasSize\": 128, \"samplingPointSize\": 999, \"atlasPadding\": 99, \"tmpFontScale\": 5.0, \"normalWeight\": -2.0, \"boldWeight\": 3.0}");

                ModConfig cfg = ModConfig.ForModId(modId, modDir);
                FontSettings s = FontSettings.Read(cfg);

                Assert.Equal(1024, s.AtlasSize);
                Assert.Equal(96, s.SamplingPointSize);
                Assert.Equal(16, s.AtlasPadding);
                Assert.Equal(1.0f, s.TmpFontScale);
                Assert.Equal(-0.5f, s.NormalWeight);
                Assert.Equal(1.0f, s.BoldWeight);
            }
            finally
            {
                ModConfig.ClearCache();
                Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", prevLoaderDir);
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }
    }
}
