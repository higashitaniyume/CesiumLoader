using CesiumLoader.SDK.Configuration;
using ModSettingsMod.Core;
using Xunit;

namespace ModSettingsMod.Tests
{
    public class SettingsLocalizationTests
    {
        [Fact]
        public void ResolvesFourLanguagesAndNormalizesAliases()
        {
            Assert.Equal("模组设置", new SettingsLocalization("zh-CN").Get("title"));
            Assert.Equal("模組設定", new SettingsLocalization("zh-TW").Get("title"));
            Assert.Equal("Mod Settings", new SettingsLocalization("en-US").Get("title"));
            Assert.Equal("Mod 設定", new SettingsLocalization("ja-JP").Get("title"));
            Assert.Equal(ConfigDoc.SimplifiedChinese, new SettingsLocalization(null).Language);
        }
    }
}
