using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Mods;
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

        [Fact]
        public void DirectFileBackends_DeclareWindowsAndAndroidFormats()
        {
            IDirectFileAudioBackend win = new NativeAudioBackend();
            Assert.True(win.SupportsDirectAudioFile("a.wav", AudioChannel.Bgm));
            Assert.True(win.SupportsDirectAudioFile("a.MP3", AudioChannel.Bgm));
            Assert.True(win.SupportsDirectAudioFile("sfx.mp3", AudioChannel.Sfx));
            Assert.False(win.SupportsDirectAudioFile("a.ogg", AudioChannel.Bgm));

            IDirectFileAudioBackend android = new AndroidAudioBackend();
            Assert.True(android.SupportsDirectAudioFile("a.wav", AudioChannel.Bgm));
            Assert.True(android.SupportsDirectAudioFile("a.mp3", AudioChannel.Bgm));
            Assert.True(android.SupportsDirectAudioFile("a.OGG", AudioChannel.Bgm));
            Assert.True(android.SupportsDirectAudioFile("a.m4a", AudioChannel.Voice));
            Assert.True(android.SupportsDirectAudioFile("a.flac", AudioChannel.Bgm));
            Assert.False(android.SupportsDirectAudioFile("a.txt", AudioChannel.Bgm));
        }

        [Fact]
        public void LoadAudioFile_OnDirectFileBackend_ReturnsPathHandleWithoutDecoding()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "cesium-audio-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string mp3Path = Path.Combine(tempDir, "theme.mp3");
            string oggPath = Path.Combine(tempDir, "shop.ogg");
            File.WriteAllBytes(mp3Path, new byte[] { 0x49, 0x44, 0x33 });
            File.WriteAllBytes(oggPath, new byte[] { 0x4F, 0x67, 0x67, 0x53 });

            try
            {
                // 非直传后端不支持 MP3 / OGG
                Assert.False(AudioService.SupportsAudioFile(mp3Path, AudioChannel.Bgm));
                Assert.Null(AudioService.LoadAudioFile(mp3Path, AudioChannel.Bgm));

                // 模拟 Android 直传后端
                _backend.DirectFilePredicate = (p, _) =>
                    p.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase) ||
                    p.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase);

                Assert.True(AudioService.SupportsAudioFile(mp3Path, AudioChannel.Bgm));
                Assert.True(AudioService.SupportsAudioFile(oggPath, AudioChannel.Bgm));

                var mp3Clip = Assert.IsType<AudioClipHandle>(AudioService.LoadAudioFile(mp3Path, AudioChannel.Bgm));
                Assert.Equal(mp3Path, mp3Clip.SourcePath);
                Assert.Equal("theme", mp3Clip.Name);
                Assert.Null(mp3Clip.RawClip);

                var oggClip = Assert.IsType<AudioClipHandle>(AudioService.LoadAudioFile(oggPath, AudioChannel.Bgm));
                Assert.Equal(oggPath, oggClip.SourcePath);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        [Fact]
        public void SameBankStateChange_SameClip_KeepsPlayingWithoutRestart()
        {
            var baseClip = new AudioClipHandle(null, "home", 0, 0, 0, 0, "home.mp3");
            AudioService.RegisterReplacement(10021, baseClip, 0.8f);

            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002, stateName: "BGM_HomeSystem.Home");
            Assert.Equal(1, _backend.PlayBgmCount);
            Assert.Equal("BGM_HomeSystem.Home", AudioEvents.CurrentBgmStateName);

            // 同 bank 切换到没有单独曲目的状态，仍命中同一个 clip：不得重头起播
            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002, stateName: "BGM_HomeSystem.Room");
            Assert.Equal(1, _backend.PlayBgmCount);
            Assert.Same(baseClip, _backend.CurrentBgmClip);
            Assert.Equal("BGM_HomeSystem.Room", AudioEvents.CurrentBgmStateName);
        }

        [Fact]
        public void SameBankStateChange_DifferentClip_FadesSmoothlyWithoutPollutingChannelVolume()
        {
            var phase1Clip = new AudioClipHandle(null, "p1", 0, 0, 0, 0, "p1.mp3");
            var phase2Clip = new AudioClipHandle(null, "p2", 0, 0, 0, 0, "p2.mp3");
            AudioService.RegisterReplacement(20151, phase1Clip, 0.8f);
            AudioService.SetVolume(AudioChannel.Bgm, 0.9f);
            AudioEvents.UseFadeTransitionsForTesting = true;
            AudioService.BgmStateFadeStepsForTesting = 4;

            EventHandler<BgmPlayEventArgs> handler = (sender, e) =>
            {
                if (e.StateName == "BGM_Map_Phase.Phase2")
                {
                    e.CustomClip = phase2Clip;
                }
            };

            AudioEvents.BeforeBgmPlay += handler;
            try
            {
                AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015, stateName: "BGM_Map_Phase.Phase1");
                Assert.Same(phase1Clip, _backend.CurrentBgmClip);
                Assert.Equal(1, _backend.PlayBgmCount);

                // 状态切换到 Phase2：应进入淡出，而不是立刻硬切，且全局 Bgm 通道音量始终为 0.9
                AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015, stateName: "BGM_Map_Phase.Phase2");
                Assert.True(AudioService.IsBgmFading);
                Assert.Same(phase1Clip, _backend.CurrentBgmClip);
                Assert.Equal(0.9f, AudioService.GetVolume(AudioChannel.Bgm), 4);

                // 步进至第 4 步（静音点）时完成换曲
                AudioService.StepBgmFade(); // step 2 -> 0.5
                AudioService.StepBgmFade(); // step 3 -> 0.25
                Assert.Same(phase1Clip, _backend.CurrentBgmClip);
                AudioService.StepBgmFade(); // step 4 -> 0 & swap
                Assert.Same(phase2Clip, _backend.CurrentBgmClip);
                Assert.Equal(2, _backend.PlayBgmCount);
                Assert.Equal(0f, _backend.CurrentBgmVolume, 4);

                // 4 步淡入回到目标单轨音量 0.8，且全局通道音量仍未被污染
                AudioService.StepBgmFade(); // step 5 -> 0.25
                AudioService.StepBgmFade(); // step 6 -> 0.5
                AudioService.StepBgmFade(); // step 7 -> 0.75
                AudioService.StepBgmFade(); // step 8 -> 1.0 & complete
                Assert.False(AudioService.IsBgmFading);
                Assert.Equal(0.8f, _backend.CurrentBgmVolume, 4);
                Assert.Equal(0.9f, AudioService.GetVolume(AudioChannel.Bgm), 4);
            }
            finally
            {
                AudioEvents.BeforeBgmPlay -= handler;
                AudioService.SetVolume(AudioChannel.Bgm, 1.0f);
                AudioService.BgmStateFadeStepsForTesting = 4;
            }
        }

        [Fact]
        public void SameBankStateChange_BattleSuspendResumesCurrentPhaseClip()
        {
            var phase1Clip = new AudioClipHandle(null, "p1", 0, 0, 0, 0, "p1.mp3");
            var phase2Clip = new AudioClipHandle(null, "p2", 0, 0, 0, 0, "p2.mp3");
            var battleClip = new AudioClipHandle(null, "battle", 0, 0, 0, 0, "battle.mp3");
            AudioService.RegisterReplacement(20151, phase1Clip, 1.0f);
            AudioService.RegisterReplacement(30011, battleClip, 1.0f);

            var suspendedBanks = new System.Collections.Generic.HashSet<int>();
            AudioEvents.IsBgmBankSuspendedOverrideForTesting = bankId => suspendedBanks.Contains(bankId);

            EventHandler<BgmPlayEventArgs> handler = (sender, e) =>
            {
                if (e.EventConfigId == 20151 && e.StateName == "BGM_Map_Phase.Phase2")
                    e.CustomClip = phase2Clip;
            };

            AudioEvents.BeforeBgmPlay += handler;
            try
            {
                AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015, stateName: "BGM_Map_Phase.Phase1");
                AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015, stateName: "BGM_Map_Phase.Phase2");
                Assert.Same(phase2Clip, _backend.CurrentBgmClip);

                // 进战斗挂起 Phase2
                suspendedBanks.Add(2015);
                AudioEvents.DispatchBgmForTesting(30011, "BGM_Battle", bankId: 3001);
                Assert.Same(battleClip, _backend.CurrentBgmClip);
                Assert.Single(_backend.SuspendedBgmClips);
                Assert.Same(phase2Clip, _backend.SuspendedBgmClips[0]);

                // 战斗结束回到地图 Phase2：应直接从挂起槽位续播 Phase2
                suspendedBanks.Remove(2015);
                AudioEvents.DispatchBgmForTesting(20151, "BGM_Map_School", bankId: 2015, stateName: "BGM_Map_Phase.Phase2");
                Assert.Same(phase2Clip, _backend.CurrentBgmClip);
                Assert.Equal(1, _backend.ResumedFromSuspendedCount);
            }
            finally
            {
                AudioEvents.BeforeBgmPlay -= handler;
            }
        }

        [Fact]
        public void ClearBgmOverride_WhenQuitting_StopsBgmAndPreservesChannelVolume()
        {
            var clip = new AudioClipHandle(null, "home", 0, 0, 0, 0, "home.mp3");
            AudioService.RegisterReplacement(10021, clip, 0.7f);
            AudioService.SetVolume(AudioChannel.Bgm, 0.6f);
            AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002);

            try
            {
                ModHost.StopAll("test-quit");
                AudioService.ClearBgmOverride(0f);

                Assert.False(_backend.IsBgmPlaying);
                Assert.False(AudioService.IsBgmOverrideActive);
                Assert.Equal(0.6f, AudioService.GetVolume(AudioChannel.Bgm), 4);
            }
            finally
            {
                ModHost.ResetQuitStateForTesting();
                AudioService.SetVolume(AudioChannel.Bgm, 1.0f);
            }
        }

        [Fact]
        public void GameAudioBridge_VolumeCache_AvoidsRepeatedReadsAndRefreshesWithSettingWindow()
        {
            long nowTicks = new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc).Ticks;
            float masterVol = 80f;
            float bgmVol = 50f;
            bool settingOpen = false;
            int masterReads = 0;
            int bgmReads = 0;

            GameAudioBridge.ResetVolumeCacheForTesting();
            GameAudioBridge.UtcNowTicksForTesting = () => nowTicks;
            GameAudioBridge.IsSettingWindowOpenForTesting = () => settingOpen;
            GameAudioBridge.MasterVolumeReaderForTesting = () => { masterReads++; return masterVol; };
            GameAudioBridge.BgmVolumeReaderForTesting = () => { bgmReads++; return bgmVol; };
            AudioService.SyncWithGameSettings = true;

            try
            {
                // 1. 常态下连续高频调用 ComputeEffectiveVolume / SyncActiveBgmVolume，30s 内每个通道只读一次底层设置（零重复 ES3 I/O）
                Assert.Equal(0.4f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                Assert.Equal(1, masterReads);
                Assert.Equal(1, bgmReads);

                for (int i = 0; i < 20; i++)
                {
                    nowTicks += TimeSpan.TicksPerMillisecond * 250; // 累计 5 秒
                    Assert.Equal(0.4f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                }
                Assert.Equal(1, masterReads);
                Assert.Equal(1, bgmReads);

                // 2. 超过常态 TTL (30s) 后刷新一次
                nowTicks += TimeSpan.TicksPerSecond * 26;
                bgmVol = 60f;
                Assert.Equal(0.48f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                Assert.Equal(2, masterReads);
                Assert.Equal(2, bgmReads);

                // 3. 打开设置窗口后 TTL 缩短为 250ms，拖动滑条可即时响应
                settingOpen = true;
                nowTicks += TimeSpan.TicksPerMillisecond * 300;
                bgmVol = 100f;
                Assert.Equal(0.8f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                Assert.Equal(3, masterReads);
                Assert.Equal(3, bgmReads);

                // 设置窗口内 100ms (< 250ms) 仍命中缓存，避免单帧内反复读盘
                nowTicks += TimeSpan.TicksPerMillisecond * 100;
                bgmVol = 25f;
                Assert.Equal(0.8f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                Assert.Equal(3, masterReads);
                Assert.Equal(3, bgmReads);

                // 4. 关闭设置窗口瞬间（即使仅过了 50ms）立即失效缓存，精准读回最终滑条值
                settingOpen = false;
                nowTicks += TimeSpan.TicksPerMillisecond * 50;
                Assert.Equal(0.2f, AudioService.ComputeEffectiveVolume(AudioChannel.Bgm, 1.0f), 4);
                Assert.Equal(4, masterReads);
                Assert.Equal(4, bgmReads);

                // 5. 显式调用 SyncVolumeFromGameSettings 立即失效缓存并刷新正在播放的自定义 BGM 音量
                var clip = new AudioClipHandle(null, "home", 0, 0, 0, 0, "home.mp3");
                AudioService.RegisterReplacement(10021, clip, 1.0f);
                AudioEvents.DispatchBgmForTesting(10021, "BGM_Home", bankId: 1002);
                Assert.Equal(0.2f, _backend.CurrentBgmVolume, 4);

                bgmVol = 50f;
                AudioService.SyncVolumeFromGameSettings();
                Assert.Equal(5, masterReads);
                Assert.Equal(5, bgmReads);
                Assert.Equal(0.4f, _backend.CurrentBgmVolume, 4);
            }
            finally
            {
                AudioService.SyncWithGameSettings = false;
                GameAudioBridge.ResetVolumeCacheForTesting();
            }
        }

        [Fact]
        public void AndroidAudioBackend_DoesNotPauseOnFocusLoss()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            Assert.Null(typeof(AndroidAudioBackend).GetMethod("OnApplicationFocusChanged", flags));
            Assert.Null(typeof(AndroidAudioBackend).GetField("_pausedByFocusLoss", flags));
        }

        [Fact]
        public void AndroidAudioBackend_PlayBgm_PrepareRunsOffMainThreadWithoutBlockingCaller()
        {
            var prepareEntered = new ManualResetEventSlim(false);
            var releasePrepare = new ManualResetEventSlim(false);
            var bgmStarted = new ManualResetEventSlim(false);
            int callerThreadId = Thread.CurrentThread.ManagedThreadId;
            int prepareThreadId = -1;
            int startThreadId = -1;

            var bridge = new FakeAndroidMediaPlayerBridge(supportsWorkerThread: true)
            {
                OnCall = (player, method, args) =>
                {
                    if (method == "prepare" && player.DataSource == "a.mp3")
                    {
                        prepareThreadId = Thread.CurrentThread.ManagedThreadId;
                        prepareEntered.Set();
                        releasePrepare.Wait(3000);
                    }
                    else if (method == "start" && player.DataSource == "a.mp3")
                    {
                        startThreadId = Thread.CurrentThread.ManagedThreadId;
                        bgmStarted.Set();
                    }
                }
            };

            var backend = new AndroidAudioBackend(bridge, skipFileExistsCheckForTesting: true);
            try
            {
                Assert.True(backend.UsesBackgroundWorker);

                var sw = Stopwatch.StartNew();
                backend.PlayBgm("a.mp3", loop: true, volume: 0.8f, fadeTime: 0f);
                backend.PlayOneShot("sfx.wav", volume: 0.5f, channel: AudioChannel.Sfx);
                sw.Stop();

                Assert.True(sw.ElapsedMilliseconds < 250, "主线程调用 PlayBgm/PlayOneShot 不应被 prepare() 阻塞: " + sw.ElapsedMilliseconds + "ms");
                Assert.True(prepareEntered.Wait(3000), "后台音频线程未进入 prepare()");
                Assert.NotEqual(callerThreadId, prepareThreadId);
                Assert.True(backend.IsBgmPlaying);

                releasePrepare.Set();
                Assert.True(bgmStarted.Wait(3000), "释放 prepare() 门闩后应启动播放");
                Assert.Equal(prepareThreadId, startThreadId);
                Assert.Equal(1, bridge.AttachCount);
            }
            finally
            {
                releasePrepare.Set();
                backend.ShutdownForTesting();
                prepareEntered.Dispose();
                releasePrepare.Dispose();
                bgmStarted.Dispose();
            }

            Assert.Equal(1, bridge.DetachCount);
            Assert.True(bridge.ReleaseCount >= 1);
        }

        [Fact]
        public void AndroidAudioBackend_SwitchOrStopDuringPrepare_PreventsStaleTrackFromStarting()
        {
            var aPrepareEntered = new ManualResetEventSlim(false);
            var releaseAPrepare = new ManualResetEventSlim(false);
            var bStarted = new ManualResetEventSlim(false);
            var cPrepareEntered = new ManualResetEventSlim(false);
            var releaseCPrepare = new ManualResetEventSlim(false);
            var stopCompleted = new ManualResetEventSlim(false);

            var bridge = new FakeAndroidMediaPlayerBridge(supportsWorkerThread: true)
            {
                OnCall = (player, method, args) =>
                {
                    if (method == "prepare" && player.DataSource == "a.mp3")
                    {
                        aPrepareEntered.Set();
                        releaseAPrepare.Wait(3000);
                    }
                    else if (method == "start" && player.DataSource == "b.mp3")
                    {
                        bStarted.Set();
                    }
                    else if (method == "prepare" && player.DataSource == "c.mp3")
                    {
                        cPrepareEntered.Set();
                        releaseCPrepare.Wait(3000);
                    }
                    else if (method == "stop" && player.DataSource == "c.mp3")
                    {
                        stopCompleted.Set();
                    }
                }
            };

            var backend = new AndroidAudioBackend(bridge, skipFileExistsCheckForTesting: true);
            try
            {
                // 1. a.mp3 正在 prepare 时切歌到 b.mp3：a 绝不能抢先 start，最终只有 b 启动
                backend.PlayBgm("a.mp3", loop: true, volume: 0.7f, fadeTime: 0f);
                Assert.True(aPrepareEntered.Wait(3000));

                backend.PlayBgm("b.mp3", loop: true, volume: 0.9f, fadeTime: 0f);
                releaseAPrepare.Set();
                Assert.True(bStarted.Wait(3000));

                Assert.DoesNotContain(bridge.SnapshotCalls(), c => c.Method == "start" && c.DataSource == "a.mp3");
                Assert.Contains(bridge.SnapshotCalls(), c => c.Method == "start" && c.DataSource == "b.mp3");

                // 2. c.mp3 正在 prepare 时调用 StopBgm：c 绝不能在 prepare 返回后 start
                backend.PlayBgm("c.mp3", loop: true, volume: 0.5f, fadeTime: 0f);
                Assert.True(cPrepareEntered.Wait(3000));

                backend.StopBgm(0f);
                releaseCPrepare.Set();
                Assert.True(stopCompleted.Wait(3000));

                Assert.False(backend.IsBgmPlaying);
                Assert.DoesNotContain(bridge.SnapshotCalls(), c => c.Method == "start" && c.DataSource == "c.mp3");
            }
            finally
            {
                releaseAPrepare.Set();
                releaseCPrepare.Set();
                backend.ShutdownForTesting();
                aPrepareEntered.Dispose();
                releaseAPrepare.Dispose();
                bStarted.Dispose();
                cPrepareEntered.Dispose();
                releaseCPrepare.Dispose();
                stopCompleted.Dispose();
            }
        }

        [Fact]
        public void AndroidAudioBackend_PushAndResumeBgm_PreservesSuspendedPlayerAndSkipsPauseOnPrepared()
        {
            int mapStartCount = 0;
            var mapFirstStarted = new ManualResetEventSlim(false);
            var battleStarted = new ManualResetEventSlim(false);
            var mapResumed = new ManualResetEventSlim(false);
            var xPrepareEntered = new ManualResetEventSlim(false);
            var releaseXPrepare = new ManualResetEventSlim(false);
            var yStarted = new ManualResetEventSlim(false);

            var bridge = new FakeAndroidMediaPlayerBridge(supportsWorkerThread: true)
            {
                OnCall = (player, method, args) =>
                {
                    if (method == "start" && player.DataSource == "map.mp3")
                    {
                        int count = Interlocked.Increment(ref mapStartCount);
                        if (count == 1) mapFirstStarted.Set();
                        else if (count == 2) mapResumed.Set();
                    }
                    else if (method == "start" && player.DataSource == "battle.mp3")
                    {
                        battleStarted.Set();
                    }
                    else if (method == "prepare" && player.DataSource == "x.mp3")
                    {
                        xPrepareEntered.Set();
                        releaseXPrepare.Wait(3000);
                    }
                    else if (method == "start" && player.DataSource == "y.mp3")
                    {
                        yStarted.Set();
                    }
                }
            };

            var backend = new AndroidAudioBackend(bridge, skipFileExistsCheckForTesting: true);
            try
            {
                // 正常场景：map.mp3 播起 -> PushBgm(battle.mp3) 暂停 map -> ResumeOrPlayBgm(map.mp3) 续播（不再重新 prepare）
                backend.PlayBgm("map.mp3", loop: true, volume: 0.8f, fadeTime: 0f);
                Assert.True(mapFirstStarted.Wait(3000));

                backend.PushBgm("battle.mp3", loop: true, volume: 0.9f, fadeTime: 0f);
                Assert.True(battleStarted.Wait(3000));

                backend.ResumeOrPlayBgm("map.mp3", loop: true, volume: 0.8f, fadeTime: 0f);
                Assert.True(mapResumed.Wait(3000));

                var calls = bridge.SnapshotCalls();
                Assert.Equal(1, calls.Count(c => c.Method == "prepare" && c.DataSource == "map.mp3"));
                Assert.Equal(1, calls.Count(c => c.Method == "pause" && c.DataSource == "map.mp3"));
                Assert.Equal(2, calls.Count(c => c.Method == "start" && c.DataSource == "map.mp3"));

                // 竞态场景：x.mp3 尚在 prepare 未 start 时立即 PushBgm(y.mp3)，挂起 x 时不应调 pause() 避免 MediaPlayer(-38)
                backend.PlayBgm("x.mp3", loop: true, volume: 0.8f, fadeTime: 0f);
                Assert.True(xPrepareEntered.Wait(3000));

                backend.PushBgm("y.mp3", loop: true, volume: 0.8f, fadeTime: 0f);
                releaseXPrepare.Set();
                Assert.True(yStarted.Wait(3000));

                calls = bridge.SnapshotCalls();
                Assert.DoesNotContain(calls, c => c.Method == "start" && c.DataSource == "x.mp3");
                Assert.DoesNotContain(calls, c => c.Method == "pause" && c.DataSource == "x.mp3");
                Assert.Contains(calls, c => c.Method == "start" && c.DataSource == "y.mp3");
            }
            finally
            {
                releaseXPrepare.Set();
                backend.ShutdownForTesting();
                mapFirstStarted.Dispose();
                battleStarted.Dispose();
                mapResumed.Dispose();
                xPrepareEntered.Dispose();
                releaseXPrepare.Dispose();
                yStarted.Dispose();
            }
        }

        [Fact]
        public void AndroidAudioBackend_SetActiveBgmVolume_AppliesLatestVolumeOnWorker()
        {
            var bgmStarted = new ManualResetEventSlim(false);
            var targetVolumeApplied = new ManualResetEventSlim(false);

            var bridge = new FakeAndroidMediaPlayerBridge(supportsWorkerThread: true)
            {
                OnCall = (player, method, args) =>
                {
                    if (method == "start" && player.DataSource == "bgm.mp3")
                    {
                        bgmStarted.Set();
                    }
                    else if (method == "setVolume" && player.DataSource == "bgm.mp3" && args != null && args.Length >= 1 && args[0] is float v && Math.Abs(v - 0.6f) < 0.005f)
                    {
                        targetVolumeApplied.Set();
                    }
                }
            };

            var backend = new AndroidAudioBackend(bridge, skipFileExistsCheckForTesting: true);
            try
            {
                backend.PlayBgm("bgm.mp3", loop: true, volume: 1.0f, fadeTime: 0f);
                Assert.True(bgmStarted.Wait(3000));

                backend.SetActiveBgmVolume(0.2f);
                backend.SetActiveBgmVolume(0.4f);
                backend.SetActiveBgmVolume(0.6f);

                Assert.True(targetVolumeApplied.Wait(3000), "最新目标音量应由后台线程生效");
            }
            finally
            {
                backend.ShutdownForTesting();
                bgmStarted.Dispose();
                targetVolumeApplied.Dispose();
            }
        }

        [Fact]
        public void AndroidAudioBackend_SyncFallback_WorksWhenWorkerUnsupported()
        {
            int callerThreadId = Thread.CurrentThread.ManagedThreadId;
            var bridge = new FakeAndroidMediaPlayerBridge(supportsWorkerThread: false);
            var backend = new AndroidAudioBackend(bridge, skipFileExistsCheckForTesting: true);

            Assert.False(backend.UsesBackgroundWorker);

            backend.PlayBgm("fallback.mp3", loop: true, volume: 0.75f, fadeTime: 0f);
            backend.PushBgm("battle.mp3", loop: true, volume: 0.85f, fadeTime: 0f);
            backend.ResumeOrPlayBgm("fallback.mp3", loop: true, volume: 0.75f, fadeTime: 0f);
            backend.StopBgm(0f);

            Assert.Equal(0, bridge.AttachCount);
            Assert.Equal(0, bridge.DetachCount);
            Assert.False(backend.IsBgmPlaying);

            var calls = bridge.SnapshotCalls();
            Assert.All(calls, c => Assert.Equal(callerThreadId, c.ThreadId));
            Assert.Equal(1, calls.Count(c => c.Method == "prepare" && c.DataSource == "fallback.mp3"));
            Assert.Equal(2, calls.Count(c => c.Method == "start" && c.DataSource == "fallback.mp3"));
        }

        private sealed class FakeAndroidMediaPlayer
        {
            public int Id;
            public string DataSource;
            public bool Released;
        }

        private readonly struct FakeBridgeCall
        {
            public readonly int PlayerId;
            public readonly string DataSource;
            public readonly string Method;
            public readonly int ThreadId;

            public FakeBridgeCall(int playerId, string dataSource, string method, int threadId)
            {
                PlayerId = playerId;
                DataSource = dataSource;
                Method = method;
                ThreadId = threadId;
            }
        }

        private sealed class FakeAndroidMediaPlayerBridge : IAndroidMediaPlayerBridge
        {
            private readonly object _gate = new object();
            private readonly List<FakeBridgeCall> _calls = new List<FakeBridgeCall>();
            private int _nextId;
            public int AttachCount;
            public int DetachCount;
            public int ReleaseCount;
            public Action<FakeAndroidMediaPlayer, string, object[]> OnCall;

            public FakeAndroidMediaPlayerBridge(bool supportsWorkerThread)
            {
                SupportsWorkerThread = supportsWorkerThread;
            }

            public bool SupportsWorkerThread { get; }

            public bool AttachCurrentThread()
            {
                Interlocked.Increment(ref AttachCount);
                return true;
            }

            public void DetachCurrentThread()
            {
                Interlocked.Increment(ref DetachCount);
            }

            public object CreateMediaPlayer()
            {
                return new FakeAndroidMediaPlayer { Id = Interlocked.Increment(ref _nextId) };
            }

            public void Call(object player, string method, params object[] args)
            {
                var p = (FakeAndroidMediaPlayer)player;
                if (method == "setDataSource" && args != null && args.Length > 0)
                    p.DataSource = args[0] as string;
                else if (method == "reset")
                    p.DataSource = null;

                lock (_gate)
                {
                    _calls.Add(new FakeBridgeCall(p.Id, p.DataSource, method, Thread.CurrentThread.ManagedThreadId));
                }

                OnCall?.Invoke(p, method, args);
            }

            public void ReleasePlayer(object player)
            {
                var p = (FakeAndroidMediaPlayer)player;
                p.Released = true;
                Interlocked.Increment(ref ReleaseCount);
                lock (_gate)
                {
                    _calls.Add(new FakeBridgeCall(p.Id, p.DataSource, "release", Thread.CurrentThread.ManagedThreadId));
                }
            }

            public List<FakeBridgeCall> SnapshotCalls()
            {
                lock (_gate)
                {
                    return new List<FakeBridgeCall>(_calls);
                }
            }
        }
    }
}
