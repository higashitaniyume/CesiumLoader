using System;
using CesiumLoader.SDK.Audio;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    /// <summary>
    /// 背景音乐（BGM）替换链路测试。
    ///
    /// 游戏 BGM 走 BGMHelper → AudioManager.PlayBGM → BGMModule → AkSoundEngine.PostEvent，
    /// 不经过 Stage.playSoundCallback，因此 SDK 用「当前在播哪首 BGM」重新判定规则，
    /// 命中后用循环 BGM 覆盖并静音原版 Wwise 音乐。这里的测试直接投递识别到的 BGM 事件。
    /// </summary>
    [Collection("Audio")]
    public class AudioBgmTests
    {
        private readonly FakeAudioBackend _backend;

        public AudioBgmTests()
        {
            AudioService.ClearBgmOverride();
            AudioService.ClearReplacements();
            AudioEvents.ResetStatsForTesting();
            _backend = new FakeAudioBackend();
            AudioService.Backend = _backend;
            AudioService.SyncWithGameSettings = false;
        }

        [Fact]
        public void BgmRule_WithCustomClip_OverridesGameBgmAndLoops()
        {
            var clip = new object();
            // 故意用默认通道(Sfx)注册: BGM 语义由事件类型决定，不依赖 Mod 是否声明通道。
            AudioService.RegisterReplacement(10011, clip, 0.9f);

            bool suppressed = AudioEvents.DispatchBgmForTesting(10011, "BGM_Login", bankId: 1001);

            Assert.True(suppressed);
            Assert.True(AudioService.IsBgmOverrideActive);
            Assert.False(AudioService.IsBgmMuteOnly);
            Assert.Same(clip, _backend.CurrentBgmClip);
            Assert.True(_backend.CurrentBgmLoop);
            Assert.Equal(0.9f, _backend.CurrentBgmVolume);
            Assert.Equal(1, AudioEvents.BgmReplacedCount);
            Assert.Equal(0, AudioEvents.BgmMutedCount);
            Assert.Equal(10011, AudioEvents.CurrentBgmEventConfigId);
            Assert.Equal("BGM_Login", AudioEvents.CurrentBgmEventName);
        }

        [Fact]
        public void BgmRule_LoopDisabled_HonoursRuleLoop()
        {
            var clip = new object();
            var rule = AudioReplacementRule.ForConfigId(10021, clip);
            rule.Channel = AudioChannel.Bgm;
            rule.Loop = false;
            AudioService.RegisterReplacement(rule);

            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home");

            Assert.Same(clip, _backend.CurrentBgmClip);
            Assert.False(_backend.CurrentBgmLoop);
        }

        [Fact]
        public void BgmMuteRule_SilencesOriginalWithoutCustomMusic()
        {
            AudioService.RegisterReplacement(AudioReplacementRule.Mute(10011));

            bool suppressed = AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");

            Assert.True(suppressed);
            Assert.True(AudioService.IsBgmOverrideActive);
            Assert.True(AudioService.IsBgmMuteOnly);
            Assert.Null(_backend.CurrentBgmClip);
            Assert.False(_backend.IsBgmPlaying);
            Assert.Equal(1, AudioEvents.BgmMutedCount);
            Assert.Equal(0, AudioEvents.BgmReplacedCount);
        }

        [Fact]
        public void BgmWithoutRule_RestoresOriginalMusic()
        {
            AudioService.RegisterReplacement(10011, new object(), 0.5f);
            AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");
            Assert.True(AudioService.IsBgmOverrideActive);

            // 换到一首没有配置替换的曲子: 自定义音乐必须停下来，原版音乐放回去。
            bool suppressed = AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);

            Assert.False(suppressed);
            Assert.False(AudioService.IsBgmOverrideActive);
            Assert.False(_backend.IsBgmPlaying);
            Assert.Equal(20031, AudioEvents.CurrentBgmEventConfigId);
        }

        [Fact]
        public void BgmStopped_ReleasesOverrideAfterWatchTicks()
        {
            AudioService.RegisterReplacement(10011, new object(), 1.0f);
            AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");
            Assert.True(AudioService.IsBgmOverrideActive);

            // 测试环境没有游戏 BGM 状态: 连续两个监视 tick 未发现播放中的 BGM 即视为已停止。
            AudioEvents.ProcessBgmWatch();
            AudioEvents.ProcessBgmWatch();

            Assert.False(AudioService.IsBgmOverrideActive);
            Assert.Equal(0, AudioEvents.CurrentBgmEventConfigId);
        }

        [Fact]
        public void RulesCleared_ReleasesOverriddenBgm()
        {
            AudioService.RegisterReplacement(10011, new object(), 1.0f);
            AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");
            Assert.True(AudioService.IsBgmOverrideActive);

            AudioService.ClearReplacements();
            AudioEvents.ProcessBgmWatch();

            Assert.False(AudioService.IsBgmOverrideActive);
        }

        [Fact]
        public void BeforeBgmPlay_SubscriberCanProvideCustomClip()
        {
            var clip = new object();
            int seenBankId = 0;

            EventHandler<BgmPlayEventArgs> handler = (sender, e) =>
            {
                seenBankId = e.BankId;
                e.Cancel = true;
                e.CustomClip = clip;
                e.CustomVolume = 0.4f;
                e.Loop = true;
            };

            AudioEvents.BeforeBgmPlay += handler;
            try
            {
                bool suppressed = AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015);

                Assert.True(suppressed);
                Assert.Equal(2015, seenBankId);
                Assert.Same(clip, _backend.CurrentBgmClip);
                Assert.Equal(0.4f, _backend.CurrentBgmVolume);
                Assert.Equal(1, AudioEvents.BgmReplacedCount);
            }
            finally
            {
                AudioEvents.BeforeBgmPlay -= handler;
            }
        }

        [Fact]
        public void BgmRedirectRule_IsIgnoredSoOriginalKeepsPlaying()
        {
            AudioService.RegisterReplacement(AudioReplacementRule.Redirect(10011, 20031));

            bool suppressed = AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");

            Assert.False(suppressed);
            Assert.False(AudioService.IsBgmOverrideActive);
        }

        [Fact]
        public void BgmRules_DoNotLeakIntoOneShotSfxPlayback()
        {
            var clip = new object();
            AudioService.RegisterReplacement(10011, clip, 1.0f);

            AudioEvents.DispatchBgmForTesting(10011, "BGM_Login");

            // BGM 必须是循环覆盖，不能像音效那样走 PlayOneShot。
            Assert.Empty(_backend.PlayedSounds);
            Assert.Same(clip, _backend.CurrentBgmClip);
        }

        [Fact]
        public void MapBgm_InterruptedByVanillaBattle_PausesAndResumesWithoutRestart()
        {
            var mapClip = new object();
            AudioService.RegisterReplacement(20031, mapClip, 0.8f);

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            // 1. 地图 BGM 开始播放
            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.Equal(1, _backend.PlayBgmCount);

            // 2. 进战斗切原版战斗曲，同时原版地图 bank 被置为 Suspended
            suspendedBanks.Add(2003);
            bool battleSuppressed = AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);
            Assert.False(battleSuppressed);
            Assert.False(AudioService.IsBgmOverrideActive);
            Assert.Equal(1, _backend.PauseBgmCount);
            Assert.Equal(0, _backend.StopBgmCount);
            Assert.True(_backend.IsBgmPaused);

            // 3. 战斗结束恢复地图 BGM：必须从暂停位置续播，而不是 Stop+Play 重头开始
            suspendedBanks.Remove(2003);
            bool mapResumed = AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.True(mapResumed);
            Assert.True(AudioService.IsBgmOverrideActive);
            Assert.True(_backend.IsBgmPlaying);
            Assert.False(_backend.IsBgmPaused);
            Assert.Equal(1, _backend.PlayBgmCount);
            Assert.Equal(1, _backend.ResumedFromSuspendedCount);
        }

        [Fact]
        public void MapBgm_InterruptedByReplacedBattle_PushesAndResumesMapWithoutRestart()
        {
            var mapClip = new object();
            var battleClip = new object();
            AudioService.RegisterReplacement(20031, mapClip, 0.8f);
            AudioService.RegisterReplacement(30011, battleClip, 0.9f);

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.Equal(1, _backend.PlayBgmCount);

            // 进战斗：地图曲目入挂起槽位，播放战斗自定义曲目
            suspendedBanks.Add(2003);
            AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);
            Assert.Equal(1, _backend.PushBgmCount);
            Assert.Same(battleClip, _backend.CurrentBgmClip);
            Assert.Single(_backend.SuspendedBgmClips);
            Assert.Same(mapClip, _backend.SuspendedBgmClips[0]);

            // 战斗结束回到地图：从挂起槽位恢复地图曲目，而非重新 PlayBgm
            suspendedBanks.Remove(2003);
            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.Same(mapClip, _backend.CurrentBgmClip);
            Assert.True(_backend.IsBgmPlaying);
            Assert.Empty(_backend.SuspendedBgmClips);
            Assert.Equal(1, _backend.PlayBgmCount);
            Assert.Equal(1, _backend.ResumedFromSuspendedCount);
        }

        [Fact]
        public void MapBgm_InterruptedByMutedBattle_PausesAndResumesWithoutRestart()
        {
            var mapClip = new object();
            AudioService.RegisterReplacement(20031, mapClip, 0.8f);
            AudioService.RegisterReplacement(AudioReplacementRule.Mute(30011));

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);

            suspendedBanks.Add(2003);
            AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);
            Assert.True(AudioService.IsBgmMuteOnly);
            Assert.Equal(1, _backend.PauseBgmCount);
            Assert.Equal(0, _backend.StopBgmCount);

            suspendedBanks.Remove(2003);
            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.False(AudioService.IsBgmMuteOnly);
            Assert.Same(mapClip, _backend.CurrentBgmClip);
            Assert.True(_backend.IsBgmPlaying);
            Assert.Equal(1, _backend.PlayBgmCount);
            Assert.Equal(1, _backend.ResumedFromSuspendedCount);
        }

        [Fact]
        public void MapBgm_NotSuspendedWhenSwitched_RestartsFromBeginning()
        {
            var mapClip = new object();
            AudioService.RegisterReplacement(20031, mapClip, 0.8f);

            // 游戏自身未挂起上一首（正常换曲/回大厅后重新进图）
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = _ => false;

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002);
            Assert.Equal(1, _backend.StopBgmCount);
            Assert.Equal(0, _backend.PauseBgmCount);

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            Assert.Equal(2, _backend.PlayBgmCount);
            Assert.Equal(0, _backend.ResumedFromSuspendedCount);
        }

        [Fact]
        public void MapBgm_RuleChangedWhileSuspended_PlaysNewClipFromBeginning()
        {
            var oldClip = new object();
            var newClip = new object();
            AudioService.RegisterReplacement(20031, oldClip, 0.8f);

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            suspendedBanks.Add(2003);
            AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);

            // 暂停期间热切了替换曲目
            AudioService.RegisterReplacement(20031, newClip, 0.8f);

            suspendedBanks.Remove(2003);
            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);

            Assert.Same(newClip, _backend.CurrentBgmClip);
            Assert.Equal(2, _backend.PlayBgmCount);
            Assert.Equal(0, _backend.ResumedFromSuspendedCount);
        }

        [Fact]
        public void MapBgm_StaleSuspendedEntryPrunedWhenBankReleased()
        {
            var mapClip = new object();
            var battleClip = new object();
            AudioService.RegisterReplacement(20031, mapClip, 0.8f);
            AudioService.RegisterReplacement(30011, battleClip, 0.9f);

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            AudioEvents.DispatchBgmForTesting(20031, "BGM_Map_Phoenix", bankId: 2003);
            suspendedBanks.Add(2003);
            AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);
            Assert.Single(_backend.SuspendedBgmClips);

            // 游戏释放了原先挂起的地图 bank（如对局中途退回大厅），切到大厅曲目时应清理掉旧挂起槽位
            suspendedBanks.Clear();
            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002);
            Assert.Empty(_backend.SuspendedBgmClips);
        }
    }
}
