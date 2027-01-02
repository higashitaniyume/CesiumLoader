using ModSettingsMod.UI;
using Xunit;

namespace ModSettingsMod.Tests
{
    public class SettingsThemeTests
    {
        [Fact]
        public void Font_At1080p_ScalesAndClampsWithinExpectedBounds()
        {
            var standard = new SettingsTheme(isDark: true, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 1.0f, rootWidth: 1920f, rootHeight: 1080f, isTouchDevice: false);

            Assert.Equal(1.0f, standard.Scale);
            Assert.Equal(1.0f, standard.FontScale);
            Assert.Equal(15, standard.Font(15));
            Assert.Equal(20, standard.Font(20));
            Assert.Equal(13, standard.Font(8));
            Assert.Equal(54, standard.Font(80));

            var scaledUp = new SettingsTheme(isDark: false, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 1.50f, rootWidth: 1920f, rootHeight: 1080f, isTouchDevice: false);
            Assert.Equal(1.50f, scaledUp.FontScale);
            Assert.Equal(22, scaledUp.Font(15));
            Assert.Equal(24, scaledUp.Font(16));
            Assert.Equal(54, scaledUp.Font(40));

            var clamped = new SettingsTheme(isDark: false, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 2.5f, rootWidth: 1920f, rootHeight: 1080f, isTouchDevice: false);
            Assert.Equal(1.50f, clamped.FontScale);

            var clampedLow = new SettingsTheme(isDark: false, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 0.5f, rootWidth: 1920f, rootHeight: 1080f, isTouchDevice: false);
            Assert.Equal(0.85f, clampedLow.FontScale);
            Assert.Equal(13, clampedLow.Font(15));
        }

        [Fact]
        public void ControlScale_TextPx_And_MinControlHeight_RespectTouchAndFontScale()
        {
            var pc = new SettingsTheme(isDark: true, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 1.50f, rootWidth: 1920f, rootHeight: 1080f, isTouchDevice: false);

            Assert.Equal(1.35f, pc.ControlScale, 3);
            Assert.Equal(54f, pc.TextPx(40f));
            Assert.Equal(54f, pc.MinControlHeight(40f));

            var touch = new SettingsTheme(isDark: false, opacity: 0.92f, peekOpacity: 0.78f,
                fontScale: 0.85f, rootWidth: 1280f, rootHeight: 720f, isTouchDevice: true);

            Assert.True(touch.Scale >= 0.92f);
            Assert.Equal(touch.Px(44f), touch.MinControlHeight(34f));
        }
    }
}
