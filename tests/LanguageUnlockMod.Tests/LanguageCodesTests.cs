using Xunit;

namespace LanguageUnlockMod.Tests
{
    public class LanguageCodesTests
    {
        [Theory]
        [InlineData(0, "[INT]", LanguageType.None)]
        [InlineData(1, "[INT]", LanguageType.Japanese)]
        [InlineData(2, null, LanguageType.SimplifiedChinese)]
        [InlineData(-1, "3.3.0 [CN]", LanguageType.SimplifiedChinese)]
        public void DetectsLockedClients(int country, string version, LanguageType expected)
        {
            Assert.Equal(expected, LanguageCodes.NativeLanguage(country, version));
        }

        [Theory]
        [InlineData(" Auto ", LanguageType.Japanese)]
        [InlineData("", LanguageType.Japanese)]
        [InlineData("  ", LanguageType.Japanese)]
        [InlineData(null, LanguageType.Japanese)]
        [InlineData("zh", LanguageType.SimplifiedChinese)]
        public void AutoUsesNativeLanguage(string value, LanguageType expected)
        {
            Assert.True(LanguageCodes.TryParseConfig(value, LanguageType.Japanese, out var language));
            Assert.Equal(expected, language);
        }

        [Theory]
        [InlineData("auto")]
        [InlineData("zh")]
        [InlineData("")]
        [InlineData(null)]
        public void TryParseConfig_TreatsEmptyAsSimplified(string value)
        {
            Assert.True(LanguageCodes.TryParseConfig(value, out LanguageType language));
            Assert.Equal(LanguageType.SimplifiedChinese, language);
        }

        [Theory]
        [InlineData("en", LanguageType.English)]
        [InlineData("EN", LanguageType.English)]
        [InlineData("ja", LanguageType.Japanese)]
        [InlineData("jp", LanguageType.Japanese)]
        [InlineData("tc", LanguageType.TraditionalChinese)]
        [InlineData("zh-tw", LanguageType.TraditionalChinese)]
        public void TryParseConfig_AcceptsCodes(string value, LanguageType expected)
        {
            Assert.True(LanguageCodes.TryParseConfig(value, out LanguageType language));
            Assert.Equal(expected, language);
        }

        [Fact]
        public void TryParseConfig_RejectsUnknown()
        {
            Assert.False(LanguageCodes.TryParseConfig("ko", out _));
            Assert.False(LanguageCodes.TryParseConfig("fr", out _));
        }

        [Fact]
        public void DataCode_OnlyCoversShippedLanguages()
        {
            Assert.Equal("zh", LanguageCodes.DataCode(LanguageType.SimplifiedChinese));
            Assert.Equal("en", LanguageCodes.DataCode(LanguageType.English));
            Assert.Equal("ja", LanguageCodes.DataCode(LanguageType.Japanese));
            Assert.Equal("tc", LanguageCodes.DataCode(LanguageType.TraditionalChinese));
            Assert.Null(LanguageCodes.DataCode(LanguageType.Korean));
        }

        [Fact]
        public void Columns_MatchProtobufProperties()
        {
            Assert.Equal("English", LanguageCodes.StrColumn(LanguageType.English));
            Assert.Equal("Japanese", LanguageCodes.StrColumn(LanguageType.Japanese));
            Assert.Equal("Traditional", LanguageCodes.StrColumn(LanguageType.TraditionalChinese));
            Assert.Equal("Simplified", LanguageCodes.StrColumn(LanguageType.SimplifiedChinese));
            Assert.Equal("LoadedKeyCN", LanguageCodes.FontKeyProperty(LanguageType.SimplifiedChinese));
            Assert.Equal("简体中文", LanguageCodes.DisplayName(LanguageType.SimplifiedChinese));

            Assert.Equal("LoadedKeyEN", LanguageCodes.FontKeyProperty(LanguageType.English));
            Assert.Equal("LoadedKeyJP", LanguageCodes.FontKeyProperty(LanguageType.Japanese));
            Assert.Equal("LoadedKeyCHT", LanguageCodes.FontKeyProperty(LanguageType.TraditionalChinese));
        }

        [Fact]
        public void ConfigValue_RoundTrips()
        {
            foreach (LanguageType language in new[]
                     {
                         LanguageType.SimplifiedChinese, LanguageType.English,
                         LanguageType.Japanese, LanguageType.TraditionalChinese
                     })
            {
                string code = LanguageCodes.ConfigValue(language);
                Assert.True(LanguageCodes.TryParseConfig(code, out LanguageType parsed));
                Assert.Equal(language, parsed);
            }
        }
    }
}
