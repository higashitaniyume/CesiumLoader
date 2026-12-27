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

        [Theory]
        [InlineData(0, 1080)]
        [InlineData(1920, 0)]
        [InlineData(-100, 1080)]
        public void CoverReturnsZeroForInvalidViewport(float width, float height)
        {
            SkillVideoFit.Cover(width, height, out float w, out float h);
            Assert.Equal(0f, w, 2);
            Assert.Equal(0f, h, 2);
        }

        [Theory]
        [InlineData(1920, 1080, 1920, 1080, 1500f, 1080f, 420f, 0f)]
        [InlineData(1920, 1080, 2560, 1080, 1500f, 1080f, 1060f, 0f)]
        [InlineData(1920, 1080, 1440, 1080, 1500f, 1080f, -60f, 0f)]
        [InlineData(1920, 1080, 1920, 1200, 1666.6666f, 1200f, 253.3333f, 0f)]
        [InlineData(1920, 1080, 1280, 720, 1000f, 720f, 280f, 0f)]
        public void ComputeRestoredRectAdaptsToParentResize(
            float origParentW, float origParentH,
            float curParentW, float curParentH,
            float expectedW, float expectedH, float expectedX, float expectedY)
        {
            SkillVideoFit.ComputeRestoredRect(
                1500f, 1080f, 420f, 0f,
                origParentW, origParentH,
                curParentW, curParentH,
                out float w, out float h, out float x, out float y);

            Assert.Equal(expectedW, w, 2);
            Assert.Equal(expectedH, h, 2);
            Assert.Equal(expectedX, x, 2);
            Assert.Equal(expectedY, y, 2);
        }

        [Fact]
        public void FullScreenIsOptIn()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""{"Changes":[{"FullScreen":true},{"Action":"Load"}]}""");
            Assert.True(doc.Changes[0].FullScreen);
            Assert.False(doc.Changes[1].FullScreen);
        }

        [Theory]
        [InlineData(16f, 9f, 16f / 9f, 16f, 9f)]
        [InlineData(21f, 9f, 16f / 9f, 21f, 11.8125f)]
        [InlineData(12f, 9f, 16f / 9f, 16f, 9f)]
        [InlineData(16f, 9f, 4f / 3f, 16f, 12f)]
        [InlineData(16f, 9f, 0f, 16f, 9f)]
        public void CoverAspect_FillsViewportForCustomOrFallbackAspect(
            float viewW, float viewH, float aspect, float expectedW, float expectedH)
        {
            SkillVideoFit.CoverAspect(viewW, viewH, aspect, out float w, out float h);
            Assert.Equal(expectedW, w, 3);
            Assert.Equal(expectedH, h, 3);
        }
    }
}
