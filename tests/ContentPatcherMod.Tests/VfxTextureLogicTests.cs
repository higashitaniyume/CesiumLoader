using CesiumLoader.ContentPatcher;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class VfxTextureLogicTests
    {
        [Theory]
        [InlineData("VfxTexture:T_MagicCircle_122", "T_MagicCircle_122")]
        [InlineData("vfxtexture: 307-Fight-bg.png ", "307-Fight-bg")]
        [InlineData("VfxTexture:307-Fight-bg-f (Instance)", "307-Fight-bg-f")]
        [InlineData("VfxTexture:307-Fight-bg-b.TGA (Instance)", "307-Fight-bg-b")]
        public void TryParseTarget_ParsesAndNormalizesTextureName(string target, string expected)
        {
            Assert.True(VfxTextureLogic.TryParseTarget(target, out string norm));
            Assert.Equal(expected, norm);
        }

        [Theory]
        [InlineData("")]
        [InlineData("VfxTexture:")]
        [InlineData("VfxTexture:   ")]
        [InlineData("Texture:T_MagicCircle_122")]
        [InlineData("VfxTexture:folder/T_MagicCircle_122")]
        [InlineData("VfxTexture:a\\b")]
        [InlineData("VfxTexture:307:extra")]
        public void TryParseTarget_RejectsInvalidTargets(string target)
        {
            Assert.False(VfxTextureLogic.TryParseTarget(target, out string norm));
            Assert.Equal("", norm);
        }

        [Fact]
        public void NormalizeTextureName_StripsRepeatedInstanceSuffixAndExtension()
        {
            Assert.Equal("T_MagicCircle_122", VfxTextureLogic.NormalizeTextureName("T_MagicCircle_122 (Instance) (Instance)"));
            Assert.Equal("T_MagicCircle_122", VfxTextureLogic.NormalizeTextureName("  T_MagicCircle_122.png (Instance)  "));
            Assert.Equal("", VfxTextureLogic.NormalizeTextureName("   "));
        }

        [Fact]
        public void ComputeSpritePixelsPerUnit_PreservesOriginalWorldHeight()
        {
            // BattleQuadTexture 原精灵 bounds.size.y = 1.0f，替换 1080px 高贴图时 PPU 应为 1080
            Assert.Equal(1080f, VfxTextureLogic.ComputeSpritePixelsPerUnit(1.0f, 1080), 3);
            // 原精灵 bounds.size.y = 2.5f，替换 500px 高贴图时 PPU 应为 200
            Assert.Equal(200f, VfxTextureLogic.ComputeSpritePixelsPerUnit(2.5f, 500), 3);
            // 异常值回退到 fallbackPpu
            Assert.Equal(100f, VfxTextureLogic.ComputeSpritePixelsPerUnit(0f, 500, 100f), 3);
            Assert.Equal(64f, VfxTextureLogic.ComputeSpritePixelsPerUnit(1.0f, 0, 64f), 3);
        }

        [Fact]
        public void ComputeNormalizedPivot_HandlesNormalAndDegenerateRects()
        {
            VfxTextureLogic.ComputeNormalizedPivot(1000f, 500f, 500f, 250f, out float px, out float py);
            Assert.Equal(0.5f, px, 4);
            Assert.Equal(0.5f, py, 4);

            VfxTextureLogic.ComputeNormalizedPivot(200f, 100f, 50f, 20f, out px, out py);
            Assert.Equal(0.25f, px, 4);
            Assert.Equal(0.2f, py, 4);

            VfxTextureLogic.ComputeNormalizedPivot(0f, 0f, 0f, 0f, out px, out py);
            Assert.Equal(0.5f, px, 4);
            Assert.Equal(0.5f, py, 4);
        }
    }
}
