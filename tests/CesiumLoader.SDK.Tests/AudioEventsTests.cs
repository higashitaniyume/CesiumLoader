using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Audio;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    [Collection("Audio")]
    public class AudioEventsTests : IDisposable
    {
        private readonly FakeAudioBackend _backend;

        public AudioEventsTests()
        {
            _backend = new FakeAudioBackend();
            AudioService.Backend = _backend;
            AudioService.SyncWithGameSettings = false;
            AudioService.ClearReplacements();
            AudioEvents.ResetHookStateForTesting();
            AudioEvents.ResetStatsForTesting();
        }

        public void Dispose()
        {
            AudioEvents.ResetHookStateForTesting();
            AudioService.ClearReplacements();
            AudioEvents.ResetStatsForTesting();
        }

        [Fact]
        public void NormalSound_InvokesOriginalCallback()
        {
            bool originalCalled = false;
            int playedId = 0;

            bool intercepted = AudioEvents.DispatchSoundForTesting(1001, id =>
            {
                originalCalled = true;
                playedId = id;
            });

            Assert.False(intercepted);
            Assert.True(originalCalled);
            Assert.Equal(1001, playedId);
            Assert.Equal(1, AudioEvents.InterceptedCount);
            Assert.Equal(0, AudioEvents.ReplacedCount);
            Assert.Equal(0, AudioEvents.MutedCount);
        }

        [Fact]
        public void CancelSound_PreventsOriginalCallback()
        {
            EventHandler<SoundPlayEventArgs> handler = (sender, e) =>
            {
                if (e.EventConfigId == 2002)
                {
                    e.Cancel = true; // 静音
                }
            };

            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                bool originalCalled = false;
                bool intercepted = AudioEvents.DispatchSoundForTesting(2002, _ => originalCalled = true);

                Assert.True(intercepted);
                Assert.False(originalCalled);
                Assert.Equal(1, AudioEvents.MutedCount);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void ReplaceSound_PlaysCustomClipAndPreventsOriginal()
        {
            var customClip = new object();
            AudioService.RegisterReplacement(3003, customClip, 0.85f);

            bool originalCalled = false;
            bool intercepted = AudioEvents.DispatchSoundForTesting(3003, _ => originalCalled = true);

            Assert.True(intercepted);
            Assert.False(originalCalled);
            Assert.Equal(1, AudioEvents.ReplacedCount);

            Assert.Single(_backend.PlayedSounds);
            var record = _backend.PlayedSounds[0];
            Assert.Same(customClip, record.Clip);
            Assert.Equal(0.85f, record.Volume);
        }

        [Fact]
        public void RedirectSound_CallsTargetConfigId()
        {
            EventHandler<SoundPlayEventArgs> handler = (sender, e) =>
            {
                if (e.EventConfigId == 4004)
                {
                    e.RedirectConfigId = 5005; // 重定向至 5005
                }
            };

            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                int invokedId = 0;
                bool intercepted = AudioEvents.DispatchSoundForTesting(4004, id => invokedId = id);

                Assert.True(intercepted);
                Assert.Equal(5005, invokedId);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void AfterSoundPlay_FiresOnPlayedSound()
        {
            int afterId = 0;
            Action<int, string> handler = (id, name) => afterId = id;

            AudioEvents.AfterSoundPlay += handler;
            try
            {
                AudioEvents.DispatchSoundForTesting(6006, _ => { });
                Assert.Equal(6006, afterId);
            }
            finally
            {
                AudioEvents.AfterSoundPlay -= handler;
            }
        }

        [Fact]
        public void ExternalRehookCycle_BeforeEnsureHookedTick_BreaksCycleAndPlaysGameOriginal()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();

            // 1. 第三方模组(如 AstralSubtitle)先于 SDK 接管游戏原版回调
            env.ExternalClaimStage();

            // 2. AudioEvents 首次挂钩，包裹第三方回调
            AudioEvents.EnsureHooked();

            // 3. 第三方模组轮询检测到 Stage 被改，再次夺回并把 AudioEvents 存成它的原回调 -> 形成互包环
            env.ExternalClaimStage();

            // 4. 在下一个 EnsureHooked() tick 之前直接触发声音，必须由重入守卫断开环并回退至游戏原版
            var seenIds = new List<int>();
            EventHandler<SoundPlayEventArgs> handler = (_, e) => seenIds.Add(e.EventConfigId);
            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                env.StageCallback(7001);
                env.StageCallback(7002);

                Assert.Equal(new[] { 7001, 7002 }, env.GameOriginalCalls);
                Assert.Equal(new[] { 7001, 7002 }, seenIds);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void ExternalRehookCycle_EnsureHookedTick_YieldsAndSwitchesFallbackToGameOriginal()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();

            env.ExternalClaimStage();
            AudioEvents.EnsureHooked();
            env.ExternalClaimStage();

            // 下一次定时 EnsureHooked() 巡检应礼让并主动将 _originalPlaySound 切换为游戏原版
            Action<int> externalRef = env.StageCallback;
            AudioEvents.EnsureHooked();

            Assert.Same(externalRef, env.StageCallback);

            var seenIds = new List<int>();
            EventHandler<SoundPlayEventArgs> handler = (_, e) => seenIds.Add(e.EventConfigId);
            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                env.StageCallback(7101);

                Assert.Single(env.ExternalCalls);
                Assert.Single(seenIds);
                Assert.Single(env.GameOriginalCalls);
                Assert.Equal(7101, env.GameOriginalCalls[0]);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void ExternalWrapsAfterAudioEvents_EnsureHookedDoesNotRewrapOrCycle()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();

            // SDK 先挂钩游戏原版，随后第三方模组把 SDK 包在内层
            AudioEvents.EnsureHooked();
            env.ExternalClaimStage();
            Action<int> externalRef = env.StageCallback;

            AudioEvents.EnsureHooked();
            Assert.Same(externalRef, env.StageCallback);

            var seenIds = new List<int>();
            EventHandler<SoundPlayEventArgs> handler = (_, e) => seenIds.Add(e.EventConfigId);
            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                env.StageCallback(7201);

                Assert.Single(env.ExternalCalls);
                Assert.Single(seenIds);
                Assert.Single(env.GameOriginalCalls);
                Assert.Equal(7201, env.GameOriginalCalls[0]);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void GameResetsCallbackToOriginal_EnsureHookedRehooks()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();

            AudioEvents.EnsureHooked();
            Action<int> sdkWrapped = env.StageCallback;

            // 模拟游戏 AudioManager.InstanceInit 重新把 Stage.playSoundCallback 设回原版
            env.ResetStageToGameOriginal();
            AudioEvents.EnsureHooked();

            Assert.Same(sdkWrapped, env.StageCallback);

            var seenIds = new List<int>();
            EventHandler<SoundPlayEventArgs> handler = (_, e) => seenIds.Add(e.EventConfigId);
            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                env.StageCallback(7301);

                Assert.Equal(new[] { 7301 }, seenIds);
                Assert.Equal(new[] { 7301 }, env.GameOriginalCalls);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void ExternalRehookCycle_WithRedirectRule_BreaksCycleAndPlaysRedirectedSound()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();

            env.ExternalClaimStage();
            AudioEvents.EnsureHooked();
            env.ExternalClaimStage();

            EventHandler<SoundPlayEventArgs> handler = (_, e) =>
            {
                if (e.EventConfigId == 4004)
                {
                    e.RedirectConfigId = 5005;
                }
            };

            AudioEvents.BeforeSoundPlay += handler;
            try
            {
                env.StageCallback(4004);

                Assert.Equal(new[] { 5005 }, env.GameOriginalCalls);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= handler;
            }
        }

        [Fact]
        public void BeforeSoundPlay_NestedSoundCall_IsAllowedAndBounded()
        {
            var env = new FakeStageHookEnv();
            env.InstallHost();
            AudioEvents.EnsureHooked();

            // 正常嵌套一次：播放 8001 时触发播放 8002
            EventHandler<SoundPlayEventArgs> nestedHandler = (_, e) =>
            {
                if (e.EventConfigId == 8001)
                {
                    env.StageCallback(8002);
                }
            };

            AudioEvents.BeforeSoundPlay += nestedHandler;
            try
            {
                env.StageCallback(8001);
                Assert.Equal(new[] { 8002, 8001 }, env.GameOriginalCalls);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= nestedHandler;
            }

            // 无限自递归：必须在 MaxSoundReentryDepth 处截断，不会爆栈
            env.GameOriginalCalls.Clear();
            EventHandler<SoundPlayEventArgs> infiniteHandler = (_, e) => env.StageCallback(e.EventConfigId);

            AudioEvents.BeforeSoundPlay += infiniteHandler;
            try
            {
                env.StageCallback(9001);
                Assert.NotEmpty(env.GameOriginalCalls);
                Assert.True(env.GameOriginalCalls.Count <= 4);
            }
            finally
            {
                AudioEvents.BeforeSoundPlay -= infiniteHandler;
            }
        }

        private sealed class FakeStageHookEnv
        {
            private readonly object _stage = new object();
            private readonly Action<int> _gameOriginal;
            private Action<int> _externalOriginal;

            public Action<int> StageCallback { get; private set; }
            public List<int> GameOriginalCalls { get; } = new List<int>();
            public List<int> ExternalCalls { get; } = new List<int>();

            public FakeStageHookEnv()
            {
                _gameOriginal = id => GameOriginalCalls.Add(id);
                StageCallback = _gameOriginal;
            }

            public void InstallHost()
            {
                AudioEvents.SetHookHostForTesting(new AudioEvents.PlaySoundHookHost
                {
                    GetStage = () => _stage,
                    GetCallback = s => ReferenceEquals(s, _stage) ? StageCallback : null,
                    SetCallback = (s, cb) =>
                    {
                        if (!ReferenceEquals(s, _stage)) return false;
                        StageCallback = cb;
                        return true;
                    },
                    IsGameOriginalCallback = cb => ReferenceEquals(cb, _gameOriginal),
                    TryGetGameOriginalCallback = () => _gameOriginal
                });
            }

            public void ExternalClaimStage()
            {
                Action<int> cur = StageCallback;
                _externalOriginal = cur;
                StageCallback = id =>
                {
                    ExternalCalls.Add(id);
                    _externalOriginal?.Invoke(id);
                };
            }

            public void ResetStageToGameOriginal()
            {
                StageCallback = _gameOriginal;
            }
        }
    }
}
