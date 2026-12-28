using System;
using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public class AnimHitCueLogicTests
    {
        private sealed class MemoryPackSource : IContentPackSource
        {
            private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string SourceName => "hitcue-test";
            public bool IsArchive => false;
            public void AddText(string path, string content) => _texts[path] = content;
            public bool Exists(string relativePath) => _texts.ContainsKey(relativePath);
            public byte[] ReadBytes(string relativePath) => System.Text.Encoding.UTF8.GetBytes(_texts[relativePath]);
            public string ReadText(string relativePath) => _texts[relativePath];
            public IEnumerable<string> ListFiles(string prefix = "") => _texts.Keys;
            public string TryGetPhysicalPath(string relativePath) => null;
            public void Dispose() { }
        }

        [Fact]
        public void CompileCues_MergesHitCuesAndFrameEvents_ConvertsFrames_AndStableSorts()
        {
            var warnings = new List<string>();
            var hitCues = new List<AnimHitCueEntry>
            {
                new AnimHitCueEntry { TimeSec = 2.46, Sfx = "assets\\sfx\\zan_cut.wav", Volume = 1.0f, VictimPlayHit = true, VictimKnockback = 1.25f, VictimFlash = true, CameraShake = 0.28f },
                new AnimHitCueEntry { TimeSec = 0.08, Sfx = "assets/sfx/draw.wav", Volume = 0.95f },
                new AnimHitCueEntry { TimeSec = 0.50, Sfx = "assets/sfx/slash_a.wav" },
            };
            var frameEvents = new List<AnimHitCueEntry>
            {
                new AnimHitCueEntry { Frame = 15, Sfx = "assets/sfx/slash_b.wav", VictimPlayHit = true }, // 15 / 30 = 0.50s (same time as slash_a)
                new AnimHitCueEntry { Frame = 6, CameraShake = 0.1f }, // 6 / 30 = 0.20s
            };

            var compiled = AnimHitCueLogic.CompileCues(hitCues, frameEvents, fps: 30f, onWarning: warnings.Add);

            Assert.Empty(warnings);
            Assert.NotNull(compiled);
            Assert.Equal(5, compiled.Count);

            Assert.Equal(0.08, compiled[0].TimeSec, 4);
            Assert.Equal("assets/sfx/draw.wav", compiled[0].SfxPath);
            Assert.Equal(0.95f, compiled[0].Volume, 3);

            Assert.Equal(0.20, compiled[1].TimeSec, 4);
            Assert.Equal(0.1f, compiled[1].CameraShake, 3);

            // Equal timestamp 0.50 preserves declaration order (HitCues before FrameEvents)
            Assert.Equal(0.50, compiled[2].TimeSec, 4);
            Assert.Equal("assets/sfx/slash_a.wav", compiled[2].SfxPath);

            Assert.Equal(0.50, compiled[3].TimeSec, 4);
            Assert.Equal("assets/sfx/slash_b.wav", compiled[3].SfxPath);
            Assert.True(compiled[3].VictimPlayHit);

            Assert.Equal(2.46, compiled[4].TimeSec, 4);
            Assert.Equal("assets/sfx/zan_cut.wav", compiled[4].SfxPath);
            Assert.True(compiled[4].VictimPlayHit);
            Assert.True(compiled[4].VictimFlash);
            Assert.Equal(1.25f, compiled[4].VictimKnockback, 3);
            Assert.Equal(0.28f, compiled[4].CameraShake, 3);
        }

        [Fact]
        public void CompileCues_RejectsInvalidPathsAndNegativeTimes_AndSkipsNoOpCues()
        {
            var warnings = new List<string>();
            var cues = new List<AnimHitCueEntry>
            {
                new AnimHitCueEntry { TimeSec = -0.1, Sfx = "a.wav" },
                new AnimHitCueEntry { Frame = -2, VictimPlayHit = true },
                new AnimHitCueEntry { TimeSec = 0.2, Sfx = "../escape.wav", VictimFlash = true },
                new AnimHitCueEntry { TimeSec = 0.3 }, // no effects -> dropped
                new AnimHitCueEntry { TimeSec = 0.4, Sfx = "ok.wav", Volume = 0f }, // muted sfx + no other effect -> dropped
                new AnimHitCueEntry { TimeSec = 0.5, Sfx = "voice.wav", Channel = "Voice", FlashColor = "not-a-color", VictimFlash = true },
            };

            var compiled = AnimHitCueLogic.CompileCues(cues, null, 30f, warnings.Add);

            Assert.Equal(4, warnings.Count); // -0.1, -2, ../escape.wav, bad FlashColor
            Assert.NotNull(compiled);
            Assert.Equal(2, compiled.Count);

            // Escape path dropped SFX, but VictimFlash kept the cue alive
            Assert.Equal(0.2, compiled[0].TimeSec, 4);
            Assert.False(compiled[0].HasSfx);
            Assert.True(compiled[0].VictimFlash);

            // Voice channel + fallback flash color
            Assert.Equal(0.5, compiled[1].TimeSec, 4);
            Assert.True(compiled[1].IsVoiceChannel);
            Assert.Equal(AnimHitCueLogic.DefaultFlashR, compiled[1].FlashR, 3);
            Assert.Equal(AnimHitCueLogic.DefaultFlashG, compiled[1].FlashG, 3);
            Assert.Equal(AnimHitCueLogic.DefaultFlashB, compiled[1].FlashB, 3);
        }

        [Fact]
        public void CollectTriggeredCues_NonLooping_FiresTimeZeroAndTailOvershootExactlyOnce()
        {
            var compiled = AnimHitCueLogic.CompileCues(
                new[]
                {
                    new AnimHitCueEntry { TimeSec = 0.0, Sfx = "t0.wav" },
                    new AnimHitCueEntry { TimeSec = 0.50, Sfx = "t50.wav" },
                    new AnimHitCueEntry { TimeSec = 2.46, Sfx = "t246.wav" },
                },
                null,
                30f);

            var fired = new List<CompiledAnimHitCue>();

            // Frame 0: prev = -1.0, cur = 0.0 -> fires 0.0
            AnimHitCueLogic.CollectTriggeredCues(compiled, -1.0, 0.0, loop: false, clipDurationSec: 2.50, fired);
            Assert.Single(fired);
            Assert.Equal("t0.wav", fired[0].SfxPath);

            // Frame 1: prev = 0.0, cur = 0.49 -> none
            fired.Clear();
            AnimHitCueLogic.CollectTriggeredCues(compiled, 0.0, 0.49, loop: false, clipDurationSec: 2.50, fired);
            Assert.Empty(fired);

            // Frame 2: prev = 0.49, cur = 0.50 -> fires 0.50
            fired.Clear();
            AnimHitCueLogic.CollectTriggeredCues(compiled, 0.49, 0.50, loop: false, clipDurationSec: 2.50, fired);
            Assert.Single(fired);
            Assert.Equal("t50.wav", fired[0].SfxPath);

            // Frame 3: prev = 0.50, cur = 0.52 -> does NOT re-fire 0.50
            fired.Clear();
            AnimHitCueLogic.CollectTriggeredCues(compiled, 0.50, 0.52, loop: false, clipDurationSec: 2.50, fired);
            Assert.Empty(fired);

            // Final frame overshoot: prev = 2.45, cur = 2.53 (past 2.50 duration) -> still fires 2.46!
            fired.Clear();
            AnimHitCueLogic.CollectTriggeredCues(compiled, 2.45, 2.53, loop: false, clipDurationSec: 2.50, fired);
            Assert.Single(fired);
            Assert.Equal("t246.wav", fired[0].SfxPath);
        }

        [Fact]
        public void CollectTriggeredCues_Looping_WrapsCleanlyAcrossCycles()
        {
            var compiled = AnimHitCueLogic.CompileCues(
                new[]
                {
                    new AnimHitCueEntry { TimeSec = 0.10, Sfx = "start.wav" },
                    new AnimHitCueEntry { TimeSec = 0.90, Sfx = "end.wav" },
                },
                null,
                30f);

            var fired = new List<CompiledAnimHitCue>();

            // Cycle 0: 0.0 -> 0.50 fires start.wav
            AnimHitCueLogic.CollectTriggeredCues(compiled, -1.0, 0.50, loop: true, clipDurationSec: 1.0, fired);
            Assert.Single(fired);
            Assert.Equal("start.wav", fired[0].SfxPath);

            // Cross boundary 0.85 -> 1.15: fires tail end.wav (0.90) and next-cycle start.wav (0.10)
            fired.Clear();
            AnimHitCueLogic.CollectTriggeredCues(compiled, 0.85, 1.15, loop: true, clipDurationSec: 1.0, fired);
            Assert.Equal(2, fired.Count);
            Assert.Equal("end.wav", fired[0].SfxPath);
            Assert.Equal("start.wav", fired[1].SfxPath);
        }

        [Fact]
        public void Curves_ReturnExactZeroAtAndAfterDuration_AndDirectionFlipsByRelativeX()
        {
            Assert.Equal(1.0f, AnimHitCueLogic.ResolveKnockbackDirection(victimWorldX: 5.0f, attackerWorldX: 1.0f));
            Assert.Equal(1.0f, AnimHitCueLogic.ResolveKnockbackDirection(victimWorldX: 2.0f, attackerWorldX: 2.0f));
            Assert.Equal(-1.0f, AnimHitCueLogic.ResolveKnockbackDirection(victimWorldX: -3.0f, attackerWorldX: 1.0f));

            // Peak knockback moves in victim direction
            AnimHitCueLogic.EvaluateKnockbackOffset(0.035f, 0.22f, 1.0f, 1.0f, out float dxPos, out float dyPos);
            Assert.True(dxPos > 0.7f);
            Assert.True(dyPos > 0f);

            AnimHitCueLogic.EvaluateKnockbackOffset(0.035f, 0.22f, 1.0f, -1.0f, out float dxNeg, out _);
            Assert.Equal(-dxPos, dxNeg, 4);

            // Exact zero at boundary (zero drift)
            AnimHitCueLogic.EvaluateKnockbackOffset(0.22f, 0.22f, 1.0f, 1.0f, out float kbEndX, out float kbEndY);
            Assert.Equal(0f, kbEndX);
            Assert.Equal(0f, kbEndY);

            // Camera shake active mid-duration and exact zero at end
            AnimHitCueLogic.EvaluateCameraShakeOffset(0.02f, 0.16f, 0.28f, seed: 3, out float sx, out float sy);
            Assert.True(Math.Abs(sx) > 0f || Math.Abs(sy) > 0f);
            AnimHitCueLogic.EvaluateCameraShakeOffset(0.16f, 0.16f, 0.28f, seed: 3, out float sxEnd, out float syEnd);
            Assert.Equal(0f, sxEnd);
            Assert.Equal(0f, syEnd);

            // Flash holds peak early, decays smoothly, exact zero at end
            Assert.Equal(1.0f, AnimHitCueLogic.EvaluateFlashStrength(0.01f, 0.14f), 4);
            float midFlash = AnimHitCueLogic.EvaluateFlashStrength(0.09f, 0.14f);
            Assert.True(midFlash > 0f && midFlash < 1f);
            Assert.Equal(0f, AnimHitCueLogic.EvaluateFlashStrength(0.14f, 0.14f));
        }

        [Fact]
        public void TryParseHexColor_SupportsShortFullAndAlphaFormats()
        {
            Assert.True(AnimHitCueLogic.TryParseHexColor("#FFF", out float r, out float g, out float b));
            Assert.Equal(1f, r, 4);
            Assert.Equal(1f, g, 4);
            Assert.Equal(1f, b, 4);

            Assert.True(AnimHitCueLogic.TryParseHexColor("#FF8000", out r, out g, out b));
            Assert.Equal(1f, r, 4);
            Assert.Equal(128f / 255f, g, 4);
            Assert.Equal(0f, b, 4);

            Assert.True(AnimHitCueLogic.TryParseHexColor("336699CC", out r, out g, out b));
            Assert.Equal(0x33 / 255f, r, 4);
            Assert.Equal(0x66 / 255f, g, 4);
            Assert.Equal(0x99 / 255f, b, 4);

            Assert.False(AnimHitCueLogic.TryParseHexColor("#12345", out _, out _, out _));
            Assert.False(AnimHitCueLogic.TryParseHexColor("#ZZZZZZ", out _, out _, out _));
        }

        [Fact]
        public void JsonDeserializeAndPlanner_PreservesHitCuesAndResolvesTokens()
        {
            const string json = @"{
                ""Format"": ""1.0"",
                ""Changes"": [
                    {
                        ""Action"": ""Load"",
                        ""Target"": ""CharacterAnim:307/Fight-iaijutsu"",
                        ""AtlasFile"": ""anims/iaijutsu.png"",
                        ""AtlasData"": ""anims/iaijutsu.json"",
                        ""TriggerPhase"": ""AttackerRolled"",
                        ""CompleteBeforeYield"": true,
                        ""RespectTimeScale"": false,
                        ""Loop"": false,
                        ""HitCues"": [
                            { ""TimeSec"": 0.08, ""Sfx"": ""assets/sfx/{{Config:Style}}/draw.wav"", ""Volume"": 0.95 },
                            {
                                ""TimeSec"": 2.46,
                                ""Sfx"": ""assets/sfx/zan_cut.wav"",
                                ""Volume"": 1.0,
                                ""VictimPlayHit"": true,
                                ""VictimKnockback"": 1.25,
                                ""VictimFlash"": true,
                                ""FlashColor"": ""#FFFFFF"",
                                ""CameraShake"": 0.28
                            }
                        ]
                    }
                ]
            }";

            var doc = CesiumJson.Deserialize<ContentPatchDocument>(json);
            Assert.NotNull(doc);
            Assert.Single(doc.Changes);
            var entry = doc.Changes[0];
            Assert.NotNull(entry.HitCues);
            Assert.Equal(2, entry.HitCues.Count);
            Assert.Equal(0.08, entry.HitCues[0].TimeSec.Value, 4);
            Assert.Equal(0.95f, entry.HitCues[0].Volume.Value, 3);
            Assert.True(entry.HitCues[1].VictimPlayHit);
            Assert.Equal(1.25f, entry.HitCues[1].VictimKnockback, 3);
            Assert.True(entry.HitCues[1].VictimFlash);
            Assert.Equal("#FFFFFF", entry.HitCues[1].FlashColor);
            Assert.Equal(0.28f, entry.HitCues[1].CameraShake, 3);

            var src = new MemoryPackSource();
            var pack = new LoadedContentPack
            {
                Source = src,
                Manifest = new ContentPackManifest { Id = "Test.Iaijutsu" },
                Document = doc,
                EffectiveConfig = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Style"] = "katana"
                }
            };

            var warnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(
                new[] { pack },
                new ContentTokenContext(),
                CesiumJson.Deserialize<ContentPatchDocument>,
                warnings);

            Assert.Empty(warnings);
            Assert.Single(plan);
            Assert.NotNull(plan[0].ResolvedHitCues);
            Assert.Equal(2, plan[0].ResolvedHitCues.Count);
            Assert.Equal("assets/sfx/katana/draw.wav", plan[0].ResolvedHitCues[0].Sfx);

            var compiled = AnimHitCueLogic.CompileCues(plan[0].ResolvedHitCues, null, 30f);
            Assert.Equal(2, compiled.Count);
            Assert.Equal("assets/sfx/katana/draw.wav", compiled[0].SfxPath);
            Assert.Equal(1f, compiled[1].FlashR, 4);
            Assert.Equal(1f, compiled[1].FlashG, 4);
            Assert.Equal(1f, compiled[1].FlashB, 4);
        }

        [Fact]
        public void JsonDeserializeAndPlanner_SupportsFrameEventsAlias()
        {
            const string json = @"{
                ""Format"": ""1.0"",
                ""Changes"": [
                    {
                        ""Action"": ""Load"",
                        ""Target"": ""CharacterAnim:307/Fight-slash"",
                        ""AtlasFile"": ""anims/slash.png"",
                        ""AtlasData"": ""anims/slash.json"",
                        ""Fps"": 30,
                        ""FrameEvents"": [
                            { ""Frame"": 15, ""Sfx"": ""assets/sfx/slash.wav"", ""VictimPlayHit"": true, ""CameraShake"": 0.15 }
                        ]
                    }
                ]
            }";

            var doc = CesiumJson.Deserialize<ContentPatchDocument>(json);
            Assert.NotNull(doc);
            var pack = new LoadedContentPack
            {
                Source = new MemoryPackSource(),
                Manifest = new ContentPackManifest { Id = "Test.FrameEvents" },
                Document = doc
            };

            var warnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(
                new[] { pack },
                new ContentTokenContext(),
                CesiumJson.Deserialize<ContentPatchDocument>,
                warnings);

            Assert.Empty(warnings);
            Assert.Single(plan);
            Assert.NotNull(plan[0].ResolvedHitCues);
            var compiled = AnimHitCueLogic.CompileCues(plan[0].ResolvedHitCues, null, 30f);
            Assert.Single(compiled);
            Assert.Equal(0.5, compiled[0].TimeSec, 4);
            Assert.Equal("assets/sfx/slash.wav", compiled[0].SfxPath);
            Assert.True(compiled[0].VictimPlayHit);
            Assert.Equal(0.15f, compiled[0].CameraShake, 4);
        }
    }
}
