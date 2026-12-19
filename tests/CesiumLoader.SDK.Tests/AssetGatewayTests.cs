using System;
using System.Collections.Generic;
using CesiumLoader.SDK;
using CesiumLoader.SDK.Assets;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class AssetGatewayTests
    {
        private sealed class FakeAudioEvent
        {
            public string EventName { get; set; }
            public uint EventID { get; set; }
        }

        private sealed class FakeAudioBank
        {
            public uint PlayEventId { get; set; }
            public uint StopEventId { get; set; }
        }

        private sealed class FakeAudioConfig
        {
            public Dictionary<int, FakeAudioEvent> EventDict { get; set; }
            public Dictionary<int, FakeAudioBank> BankDict { get; set; }
        }

        private sealed class FakeAkCallbackInfo
        {
            public ulong gameObjID = 0;
        }

        private enum FakeAkCallbackType
        {
            AK_EndOfEvent = 1
        }

        [Fact]
        public void ContentPacksDirectory_DefaultsUnderLoaderDirectory()
        {
            string expected = System.IO.Path.Combine(SdkPath.LoaderDirectory, "content-packs");
            Assert.Equal(expected, SdkPath.ContentPacksDirectory);
            Assert.Equal(System.IO.Path.Combine(expected, "my.pack", "content.json"), SdkPath.GetContentPackPath("my.pack", "content.json"));
        }

        [Fact]
        public void ComputeWwiseEventHash_MatchesGameAudioCatalogFnv1()
        {
            Assert.Equal(unchecked((uint)-1359221864), AssetGateway.ComputeWwiseEventHash("Voice_308_heavyhurt"));
            Assert.Equal(unchecked((uint)-1377891795), AssetGateway.ComputeWwiseEventHash("Voice_308_lighthurt"));
            Assert.Equal(1827884763u, AssetGateway.ComputeWwiseEventHash("Voice_308_negative"));
            Assert.Equal(
                AssetGateway.ComputeWwiseEventHash("Voice_308_heavyhurt"),
                AssetGateway.ComputeWwiseEventHash("VOICE_308_HEAVYHURT"));
            Assert.Equal(0u, AssetGateway.ComputeWwiseEventHash(""));
            Assert.Equal(0u, AssetGateway.ComputeWwiseEventHash(null));
        }

        [Fact]
        public void NativeTryInterceptWwiseEvent_MapsVoiceAndSkipsBankBgmEvents()
        {
            uint heavyHurtHash = AssetGateway.ComputeWwiseEventHash("Voice_308_heavyhurt");
            uint bgmPlayHash = AssetGateway.ComputeWwiseEventHash("BGM_Login");
            uint bgmStopHash = AssetGateway.ComputeWwiseEventHash("BGM_Login_Stop");

            var fakeCfg = new FakeAudioConfig
            {
                EventDict = new Dictionary<int, FakeAudioEvent>
                {
                    [3080204] = new FakeAudioEvent { EventName = "Voice_308_heavyhurt", EventID = heavyHurtHash },
                    [10011] = new FakeAudioEvent { EventName = "BGM_Login", EventID = bgmPlayHash },
                    [10012] = new FakeAudioEvent { EventName = "BGM_Login_Stop", EventID = bgmStopHash }
                },
                BankDict = new Dictionary<int, FakeAudioBank>
                {
                    [1] = new FakeAudioBank { PlayEventId = 10011u, StopEventId = 10012u }
                }
            };

            try
            {
                Assert.True(AssetGateway.LoadAudioEventMapFromConfig(fakeCfg));

                var seenConfigIds = new List<int>();
                var seenHashes = new List<uint>();
                using var sub = AssetGateway.AddAudioEventInterceptor(ctx =>
                {
                    seenConfigIds.Add(ctx.ConfigId);
                    seenHashes.Add(ctx.WwiseEventId);
                    if (ctx.ConfigId == 3080204)
                    {
                        ctx.Handled = true;
                        return true;
                    }
                    return false;
                });

                bool callbackFired = false;
                Action<object, FakeAkCallbackType, FakeAkCallbackInfo> cb = (cookie, type, info) =>
                {
                    if (ReferenceEquals(cookie, "test-cookie") && type == FakeAkCallbackType.AK_EndOfEvent && info != null)
                        callbackFired = true;
                };

                // 角色受击语音应被成功映射并拦截，且通知回调结束
                Assert.True(AssetGateway.NativeTryInterceptWwiseEvent(heavyHurtHash, null, 1u, cb, "test-cookie"));
                Assert.True(callbackFired);
                Assert.Equal(new[] { 3080204 }, seenConfigIds);
                Assert.Equal(new[] { heavyHurtHash }, seenHashes);

                // BankDict 中的 BGM 播放与停止事件必须豁免，不能进入拦截器打断 BGMModule
                Assert.False(AssetGateway.NativeTryInterceptWwiseEvent(bgmPlayHash, null, 1u, cb, "bgm"));
                Assert.False(AssetGateway.NativeTryInterceptWwiseEvent(bgmStopHash, null, 0u, null, null));
                Assert.Single(seenConfigIds);
            }
            finally
            {
                AssetGateway.ResetAudioEventMapForTesting();
            }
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

#pragma warning disable CS0169, CS0414, CS0649
        private sealed class FakeTextureManagerExact
        {
            private Dictionary<string, object> _otherCache;
            private Dictionary<string, object> _cachedTextureDict;
        }

        private class FakeTextureManagerBase
        {
            private Dictionary<string, object> _renamedTextureCache;
        }

        private sealed class FakeTextureManagerDerived : FakeTextureManagerBase
        {
            private Dictionary<int, object> _unrelated;
        }

        private sealed class FakeTextureManagerEmpty
        {
            private string _cachedTextureDict;
        }
#pragma warning restore CS0169, CS0414, CS0649

        [Fact]
        public void DispatchTextureLoad_ReturnsFalseWhenNotIntercepted()
        {
            bool okCalled = false;
            bool handled = AssetGateway.DispatchTextureLoad("UT_NonExistent", _ => okCalled = true, null);
            Assert.False(handled);
            Assert.False(okCalled);
        }

        [Fact]
        public void FindTextureCacheField_PrefersExactNameAndFallsBackByType()
        {
            var expectedType = typeof(Dictionary<string, object>);

            var exact = AssetGateway.FindTextureCacheField(typeof(FakeTextureManagerExact), expectedType);
            Assert.NotNull(exact);
            Assert.Equal("_cachedTextureDict", exact.Name);

            var fallback = AssetGateway.FindTextureCacheField(typeof(FakeTextureManagerDerived), expectedType);
            Assert.NotNull(fallback);
            Assert.Equal("_renamedTextureCache", fallback.Name);

            Assert.Null(AssetGateway.FindTextureCacheField(typeof(FakeTextureManagerEmpty), expectedType));
            Assert.Null(AssetGateway.FindTextureCacheField(null, expectedType));
        }
    }
}
