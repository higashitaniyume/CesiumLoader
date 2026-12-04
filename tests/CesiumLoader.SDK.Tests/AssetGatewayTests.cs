using System;
using CesiumLoader.SDK;
using CesiumLoader.SDK.Assets;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class AssetGatewayTests
    {
        [Fact]
        public void ContentPacksDirectory_DefaultsUnderLoaderDirectory()
        {
            string expected = System.IO.Path.Combine(SdkPath.LoaderDirectory, "content-packs");
            Assert.Equal(expected, SdkPath.ContentPacksDirectory);
            Assert.Equal(System.IO.Path.Combine(expected, "my.pack", "content.json"), SdkPath.GetContentPackPath("my.pack", "content.json"));
        }

        [Fact]
        public void DispatchAudioSendEvent_InvokesInterceptorAndTriggersFinishedCallback()
        {
            int completedObjId = -1;
            int completedCfgId = -1;
            using var sub = AssetGateway.AddAudioEventInterceptor(ctx =>
            {
                if (ctx.ConfigId == 4242)
                {
                    ctx.Handled = true;
                    return true;
                }
                return false;
            });

            bool handled = AssetGateway.DispatchAudioSendEvent(4242, null, 1u, (objId, cfgId) =>
            {
                completedObjId = objId;
                completedCfgId = cfgId;
            });

            Assert.True(handled);
            Assert.Equal(0, completedObjId);
            Assert.Equal(4242, completedCfgId);

            bool unhandled = AssetGateway.DispatchAudioSendEvent(9999, null, 0u, null);
            Assert.False(unhandled);
        }

        [Fact]
        public void DispatchTextureLoad_ReturnsFalseWhenNotIntercepted()
        {
            bool okCalled = false;
            bool handled = AssetGateway.DispatchTextureLoad("UT_NonExistent", _ => okCalled = true, null);
            Assert.False(handled);
            Assert.False(okCalled);
        }
    }
}
