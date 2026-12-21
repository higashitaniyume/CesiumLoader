using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public class SkillVideoFitTests
    {
        [Theory]
        [InlineData(1920,1080,1920,1080)]
        [InlineData(2560,1440,2560,1440)]
        [InlineData(2560,1080,2560,1440)]
        [InlineData(1440,1080,1920,1080)]
        [InlineData(1920,1200,2133.3333f,1200)]
        public void Cover(float width, float height, float expectedW, float expectedH)
        {
            SkillVideoFit.Cover(width, height, out float w, out float h);
            Assert.Equal(expectedW, w, 2);
            Assert.Equal(expectedH, h, 2);
        }

        [Fact]
        public void FullScreenIsOptIn()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""{"Changes":[{"FullScreen":true},{"Action":"Load"}]}""");
            Assert.True(doc.Changes[0].FullScreen);
            Assert.False(doc.Changes[1].FullScreen);
        }
    }
}
