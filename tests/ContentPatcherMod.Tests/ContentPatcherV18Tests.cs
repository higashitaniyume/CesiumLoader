using System;
using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class ContentPatcherV18Tests
    {
        private sealed class MemoryPackSource : IContentPackSource
        {
            public string SourceName => "v18-test";
            public bool IsArchive => false;
            public bool Exists(string relativePath) => false;
            public byte[] ReadBytes(string relativePath) => Array.Empty<byte>();
            public string ReadText(string relativePath) => "";
            public IEnumerable<string> ListFiles(string prefix = "") => Array.Empty<string>();
            public string TryGetPhysicalPath(string relativePath) => null;
            public void Dispose() { }
        }

        [Fact]
        public void CharacterAnimSpeedMode_LinearTimeScalePrevents4xDoubleMultiplyAndHonorsCapAndPause()
        {
            Assert.Equal(CharacterAnimSpeedMode.LinearTimeScale,
                CharacterAnimLogic.ResolveSpeedMode("LinearTimeScale", null, null, null));
            Assert.Equal(CharacterAnimSpeedMode.LinearTimeScale,
                CharacterAnimLogic.ResolveSpeedMode("", null, null, respectBattleSpeed: true));
            Assert.Equal(CharacterAnimSpeedMode.LinearTimeScale,
                CharacterAnimLogic.ResolveSpeedMode("", null, respectTimeScale: true, null));
            Assert.Equal(CharacterAnimSpeedMode.WallClock,
                CharacterAnimLogic.ResolveSpeedMode("", useUnscaledTime: true, respectTimeScale: true, respectBattleSpeed: true));
            Assert.Equal(CharacterAnimSpeedMode.ActorRate,
                CharacterAnimLogic.ResolveSpeedMode("ActorRate", null, null, null));

            // 模拟 SpeedHack 2x 下 unityDt = 0.032 (已被 timeScale 放大), actorRate = 2.0 (PlayableGraph 加速), wallDt = 0.016
            // LinearTimeScale 必须严格等于 wallDt * timeScale = 0.032，而不是 unityDt * actorRate = 0.064 (4x 鬼畜)
            double linearDt = CharacterAnimLogic.ComputeDeltaSec(
                CharacterAnimSpeedMode.LinearTimeScale,
                wallDt: 0.016,
                unityDt: 0.032,
                timeScale: 2.0f,
                actorRate: 2.0f,
                isPaused: false,
                maxSpeedMultiplier: null);
            Assert.Equal(0.032, linearDt, 5);

            // MaxSpeedMultiplier 限制 2.5x 入场速度到 1.5x
            double cappedDt = CharacterAnimLogic.ComputeDeltaSec(
                CharacterAnimSpeedMode.LinearTimeScale,
                wallDt: 0.020,
                unityDt: 0.050,
                timeScale: 2.5f,
                actorRate: 2.5f,
                isPaused: false,
                maxSpeedMultiplier: 1.5f);
            Assert.Equal(0.030, cappedDt, 5);

            // 暂停态严格返回 0
            double pausedDt = CharacterAnimLogic.ComputeDeltaSec(
                CharacterAnimSpeedMode.LinearTimeScale,
                wallDt: 0.016,
                unityDt: 0.016,
                timeScale: 2.0f,
                actorRate: 2.0f,
                isPaused: true,
                maxSpeedMultiplier: null);
            Assert.Equal(0.0, pausedDt, 5);
        }

        [Fact]
        public void BattleAnimTrigger_SupportsNextLoopActionHandoff_BattleEntered_AndDefenderDead()
        {
            Assert.True(BattleAnimTriggerLogic.TryParseTriggerPhase("BattleEntered", out var entered));
            Assert.Equal(BattleAnimTriggerPhase.BattleEntered, entered);
            Assert.Equal(BattleAnimRole.Attacker, BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, entered));

            Assert.True(BattleAnimTriggerLogic.TryParseTriggerPhase("DefenderDead", out var dead));
            Assert.Equal(BattleAnimTriggerPhase.DefenderDead, dead);
            Assert.Equal(BattleAnimRole.Attacker, BattleAnimTriggerLogic.ResolveEffectiveRole(BattleAnimRole.Auto, dead));

            // BattleEntered 在 Fight-fanfare 与 Fight-idle 期间继续播，骰点/出招/受击立即打断
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-fanfare-attack", entered, false, false, false, 30, 30f, 0.4));
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-idle-attack", entered, false, false, false, 30, 30f, 0.4));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-move", entered, false, false, false, 30, 30f, 0.4));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-attack-a", entered, false, false, false, 30, 30f, 0.4));

            // NextLoopAction：播完且仍在待机窗口 -> 零毫秒接活循环并保留亚帧溢出
            Assert.True(BattleAnimTriggerLogic.ShouldChainToNextLoop(
                isBattleActor: true,
                vanillaAction: "Fight-idle-defense",
                originPhase: BattleAnimTriggerPhase.AttackerRolled,
                clipLoop: false,
                completeBeforeYield: false,
                nextLoopAction: "Fight-def-hold",
                frameCount: 15,
                fps: 30f,
                elapsedSec: 0.515,
                out double overflow));
            Assert.Equal(0.015, overflow, 4);

            // 被攻击 / 受击瞬间立即拒绝衔接活循环（第 0 帧让位）
            Assert.False(BattleAnimTriggerLogic.ShouldChainToNextLoop(
                isBattleActor: true,
                vanillaAction: "Fight-hit",
                originPhase: BattleAnimTriggerPhase.AttackerRolled,
                clipLoop: false,
                completeBeforeYield: false,
                nextLoopAction: "Fight-def-hold",
                frameCount: 15,
                fps: 30f,
                elapsedSec: 0.55,
                out _));

            // DefenderDead 即使原版已切 Fight-win / Fight-dead 也完整播完一遍
            Assert.False(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-win", dead, false, false, false, 30, 30f, 0.5));
            Assert.True(BattleAnimTriggerLogic.ShouldEndPhaseOverride(true, "Fight-win", dead, false, false, false, 30, 30f, 1.0));
        }

        [Fact]
        public void RuntimeWhenAndPlanner_PreservesBattleConditionsAndEvaluatesCorrectly()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
            {
              "Changes": [
                {
                  "Action": "Load",
                  "Target": "Audio:203",
                  "Mute": true,
                  "When": {
                    "Config:EnableMute": "true",
                    "BattleAttackerHero": "120"
                  }
                },
                {
                  "Action": "Load",
                  "Target": "VfxTexture:FightBG",
                  "FromFile": "stage/vanilla.png",
                  "HidePlatform": true,
                  "HideBlurBg": true,
                  "When": { "BattleHero": "120" }
                }
              ]
            }
            """);

            var pack = new LoadedContentPack
            {
                Source = new MemoryPackSource(),
                Manifest = new ContentPackManifest { Id = "Test.RuntimeWhen" },
                Document = doc,
                EffectiveConfig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["EnableMute"] = "true"
                }
            };

            var warnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), CesiumJson.Deserialize<ContentPatchDocument>, warnings);

            Assert.Empty(warnings);
            Assert.Equal(2, plan.Count);
            Assert.True(plan[0].Entry.Mute);
            Assert.NotNull(plan[0].RuntimeWhen);
            Assert.Equal("120", plan[0].RuntimeWhen["BattleAttackerHero"]);

            var hero120Atk = new BattleRuntimeContext(true, 1, 10, 120, 22001, 20, 114, 21401);
            var hero120Def = new BattleRuntimeContext(true, 2, 20, 114, 21401, 10, 120, 22001);
            var otherFight = new BattleRuntimeContext(true, 3, 20, 114, 21401, 30, 101, 20101);

            Assert.True(RuntimeConditionLogic.MatchesBattleContext(plan[0].RuntimeWhen, hero120Atk));
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(plan[0].RuntimeWhen, hero120Def));
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(plan[0].RuntimeWhen, otherFight));
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(plan[0].RuntimeWhen, BattleRuntimeContext.Inactive));

            Assert.True(RuntimeConditionLogic.MatchesBattleContext(plan[1].RuntimeWhen, hero120Atk));
            Assert.True(RuntimeConditionLogic.MatchesBattleContext(plan[1].RuntimeWhen, hero120Def));
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(plan[1].RuntimeWhen, otherFight));

            // 否定条件："!120" 在 BattleHero 下要求双方都不是 120
            var negateWhen = new Dictionary<string, string> { ["BattleHero"] = "!120" };
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(negateWhen, hero120Atk));
            Assert.False(RuntimeConditionLogic.MatchesBattleContext(negateWhen, hero120Def));
            Assert.True(RuntimeConditionLogic.MatchesBattleContext(negateWhen, otherFight));
        }

        [Fact]
        public void AudioReplacementRule_ConditionFiltersMatches()
        {
            bool active = false;
            var conditionalRule = AudioReplacementRule.Mute(999123);
            conditionalRule.Condition = _ => active;

            var args = new SoundPlayEventArgs(999123, "Play_Hit_203", 12345u);
            Assert.False(conditionalRule.Matches(args));
            active = true;
            Assert.True(conditionalRule.Matches(args));
            Assert.False(conditionalRule.Matches(new SoundPlayEventArgs(999124, "Play_Other", 1u)));
        }

        [Fact]
        public void BattleStage_VfxAnim_AnimatedTexture_ParsersWorkCorrectly()
        {
            Assert.True(BattleStageLogic.TryParseTarget("BattleStage:120:22001", out int h, out int s, out bool w));
            Assert.Equal(120, h);
            Assert.Equal(22001, s);
            Assert.False(w);

            Assert.True(BattleStageLogic.TryParseTarget("BattleStage:*", out _, out _, out w));
            Assert.True(w);
            Assert.True(BattleStageLogic.IsUsmPath("stages/loop.USM"));
            Assert.False(BattleStageLogic.IsUsmPath("stages/bg.png"));

            Assert.True(VfxAnimLogic.TryParseTarget("VfxAnim:120_fight_vfx(Clone)/Sprite", out string prefab, out string child));
            Assert.Equal("120_fight_vfx", prefab);
            Assert.Equal("Sprite", child);
            Assert.Equal("120_fight_vfx", VfxAnimLogic.NormalizePrefabName("120_fight_vfx(Clone)(Clone) "));

            Assert.True(AnimatedTextureLogic.TryParseTarget("AnimatedTexture:UT_Hero_Card_120", out string texKey));
            Assert.Equal("UT_Hero_Card_120", texKey);
            Assert.False(AnimatedTextureLogic.TryParseTarget("Texture:UT_Hero_Card_120", out _));
        }

        [Fact]
        public void BoardAnimTriggerLogic_ParsesAllEventsAndEnforcesIdleAndCooldown()
        {
            Assert.True(BoardAnimTriggerLogic.TryParseTarget("BoardAnimTrigger:120/HandGained", "", out int hero, out int skin, out bool wc, out var kind));
            Assert.Equal(120, hero);
            Assert.Equal(0, skin);
            Assert.False(wc);
            Assert.Equal(BoardAnimEventKind.HandGained, kind);

            Assert.True(BoardAnimTriggerLogic.TryParseTarget("BoardAnimTrigger:*", "BoardHurt", out _, out _, out wc, out kind));
            Assert.True(wc);
            Assert.Equal(BoardAnimEventKind.BoardHurt, kind);

            Assert.True(BoardAnimTriggerLogic.TryParseEventKind("CardUsed", out _));
            Assert.True(BoardAnimTriggerLogic.TryParseEventKind("ShopBought", out _));
            Assert.True(BoardAnimTriggerLogic.TryParseEventKind("RewardSelected", out _));
            Assert.True(BoardAnimTriggerLogic.TryParseEventKind("BoardHeal", out _));

            Assert.False(BoardAnimTriggerLogic.IsHandGain(-1, 4));
            Assert.True(BoardAnimTriggerLogic.IsHandGain(4, 5));
            Assert.False(BoardAnimTriggerLogic.IsHandGain(5, 4));

            Assert.True(BoardAnimTriggerLogic.IsBoardActorIdle(false, false, false, false, false, "Idle"));
            Assert.False(BoardAnimTriggerLogic.IsBoardActorIdle(true, false, false, false, false, "Idle"));
            Assert.False(BoardAnimTriggerLogic.IsBoardActorIdle(false, false, false, false, true, "Idle"));
            Assert.False(BoardAnimTriggerLogic.IsBoardActorIdle(false, false, false, false, false, "Walk"));

            long t0 = 10_000_000_000L;
            Assert.True(BoardAnimTriggerLogic.CanFireAfterCooldown(0, t0, 1.5));
            Assert.False(BoardAnimTriggerLogic.CanFireAfterCooldown(t0, t0 + TimeSpan.TicksPerMillisecond * 1000, 1.5));
            Assert.True(BoardAnimTriggerLogic.CanFireAfterCooldown(t0, t0 + TimeSpan.TicksPerMillisecond * 1500, 1.5));
        }

        [Fact]
        public void KoVfxLogic_ParsesCompilesAndEvaluatesTrajectoryWithDirectionMirror()
        {
            Assert.True(KoVfxLogic.TryParseTarget("KoVfx:120:22001", out int hero, out int skin, out bool wc));
            Assert.Equal(120, hero);
            Assert.Equal(22001, skin);
            Assert.False(wc);

            var warnings = new List<string>();
            var elems = KoVfxLogic.CompileElements(new[]
            {
                new KoVfxElementEntry { Kind = "BurstRing", DurationSec = 0.4f, StartScale = 0.2f, EndScale = 2.0f, Color = "#66E0FF" },
                new KoVfxElementEntry { Kind = "CometTrail", DurationSec = 0.5f, StartOffsetX = 0f, StartOffsetY = 0f, EndOffsetX = 4f, EndOffsetY = 3f, ArcHeight = 1.0f, TrailCount = 5 },
                new KoVfxElementEntry { Kind = "SkyFlash", DelaySec = 0.45f, DurationSec = 0.35f, StartScale = 0.1f, EndScale = 2.5f }
            }, warnings.Add);

            Assert.Empty(warnings);
            Assert.Equal(3, elems.Count);

            // CometTrail 在 t=0.5 处向右击飞到达 (2.0, 2.5)（含抛物线弧高 1.0）；换边 sign=-1 镜像为 (-2.0, 2.5)
            KoVfxLogic.EvaluateElement(elems[1], 0.5f, +1f, out float oxR, out float oyR, out _, out _, out _);
            KoVfxLogic.EvaluateElement(elems[1], 0.5f, -1f, out float oxL, out float oyL, out _, out _, out _);
            Assert.Equal(2.0f, oxR, 3);
            Assert.Equal(2.5f, oyR, 3);
            Assert.Equal(-2.0f, oxL, 3);
            Assert.Equal(2.5f, oyL, 3);

            // SkyFlash 在 t=0.22 达到峰值，t=1.0 精确归零
            KoVfxLogic.EvaluateElement(elems[2], 0.22f, +1f, out _, out _, out float peakScale, out _, out float peakAlpha);
            KoVfxLogic.EvaluateElement(elems[2], 1.0f, +1f, out _, out _, out _, out _, out float endAlpha);
            Assert.True(peakScale > 2.4f && peakAlpha > 0.95f);
            Assert.Equal(0f, endAlpha, 4);

            var sfx = KoVfxLogic.CompileSfxCues(new[]
            {
                new KoSfxCueEntry { TimeSec = 0.42, Sfx = "sfx/star.wav", Volume = 0.9f },
                new KoSfxCueEntry { TimeSec = 0.0, Sfx = "sfx/boom.wav", Volume = 1.0f }
            }, null, warnings.Add);
            Assert.Empty(warnings);
            Assert.Equal(2, sfx.Count);
            Assert.Equal(0.0, sfx[0].TimeSec, 4);
            Assert.Equal(0.42, sfx[1].TimeSec, 4);
        }

        [Fact]
        public void BattleStageLogic_ResolvesLayerAndViewportForOrthoAndPerspectiveCameras()
        {
            Assert.Equal(6, BattleStageLogic.ResolveLayerFromMask(1 << 6, 6));
            Assert.Equal(6, BattleStageLogic.ResolveLayerFromMask(0, 6));
            Assert.Equal(6, BattleStageLogic.ResolveLayerFromMask(-1, 6));
            Assert.Equal(8, BattleStageLogic.ResolveLayerFromMask(1 << 8, 6));
            Assert.Equal(3, BattleStageLogic.ResolveLayerFromMask((1 << 3) | (1 << 9), 6));

            BattleStageLogic.ComputeCameraViewportSize(true, 5f, 60f, 16f, 16f / 9f, out float ow, out float oh);
            Assert.Equal(10f, oh, 3);
            Assert.Equal(10f * (16f / 9f), ow, 3);

            BattleStageLogic.ComputeCameraViewportSize(false, 5f, 60f, 16f, 16f / 9f, out float pw, out float ph);
            float expectedH = 2f * 16f * (float)Math.Tan(30.0 * Math.PI / 180.0);
            Assert.Equal(expectedH, ph, 3);
            Assert.Equal(expectedH * (16f / 9f), pw, 3);
        }

        [Fact]
        public void AnimatedTextureLogic_ReadsPngIhdrAndComputesLogicalDisplaySize()
        {
            // Minimal 24-byte PNG header with IHDR 864x1824 (0x00000360 x 0x00000720)
            byte[] header =
            {
                0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                0x00, 0x00, 0x00, 0x0D,
                0x49, 0x48, 0x44, 0x52,
                0x00, 0x00, 0x03, 0x60,
                0x00, 0x00, 0x07, 0x20
            };
            Assert.True(AnimatedTextureLogic.TryReadPngDimensions(header, out int w, out int h));
            Assert.Equal(864, w);
            Assert.Equal(1824, h);
            Assert.False(AnimatedTextureLogic.TryReadPngDimensions(new byte[10], out _, out _));

            // Explicit Scale > 1 wins
            AnimatedTextureLogic.ComputeLogicalDisplaySize(432, 912, 2f, 1000, 2000, out float sw, out float sh);
            Assert.Equal(864f, sw, 2);
            Assert.Equal(1824f, sh, 2);

            // Scale == 1 inherits static Texture:<Key> PNG IHDR dimensions
            AnimatedTextureLogic.ComputeLogicalDisplaySize(432, 912, 1f, 864, 1824, out float iw, out float ih);
            Assert.Equal(864f, iw, 2);
            Assert.Equal(1824f, ih, 2);

            // Fallback to frame size when neither Scale nor static PNG is present
            AnimatedTextureLogic.ComputeLogicalDisplaySize(432, 912, 1f, 0, 0, out float fw, out float fh);
            Assert.Equal(432f, fw, 2);
            Assert.Equal(912f, fh, 2);
        }
    }
}
