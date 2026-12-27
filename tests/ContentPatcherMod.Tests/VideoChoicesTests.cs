using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public class VideoChoicesTests
    {
        [Fact]
        public void SingleVideoCanPlayWithVoiceOnlyList()
        {
            string dir = Directory.CreateTempSubdirectory().FullName;
            try
            {
                using var src = new DirectoryContentPackSource(dir);
                File.WriteAllText(Path.Combine(dir, "fixed.usm"), "");
                File.WriteAllText(Path.Combine(dir, "voice.wav"), "");
                var entry = new ContentPatchEntry
                {
                    FromFile = "fixed.usm",
                    RandomVoices = new List<string> { "voice.wav" }
                };
                var ctx = new ContentTokenContext();
                var choices = VideoChoices.Resolve(entry, src, ctx);
                var rng = new Random(12);
                Assert.Equal("fixed.usm", Path.GetFileName(choices.PickVideo(rng)));
                Assert.Equal("voice.wav", Path.GetFileName(choices.PickVoice(rng)));
                entry.FromFile = "missing.usm";
                Assert.Null(VideoChoices.Resolve(entry, src, ctx));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void RandomListsAreIndependentAndInvalidFilesAreSkipped()
        {
            string dir = Directory.CreateTempSubdirectory().FullName;
            try
            {
                using var src = new DirectoryContentPackSource(dir);
                foreach (var file in new[] { "a.usm", "b.usm", "1.wav", "2.mp3" })
                    File.WriteAllText(Path.Combine(dir, file), "");
                var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
                {"Changes":[{"Action":"Load","Target":"Video:Hero","FromFile":"a.usm",
                 "RandomVideos":["a.usm","{{PackId}}.usm","missing.usm","1.wav"],
                 "RandomVoices":["1.wav","2.mp3","a.usm","../bad.wav"]},
                {"Action":"Load","Target":"Video:Old","FromFile":"a.usm"},
                {"Action":"Load","Target":"Video:Fallback","FromFile":"b.usm",
                 "RandomVideos":["missing.usm"]}]}
                """);
                var pack = new LoadedContentPack { Source = src, Document = doc, Manifest = new ContentPackManifest { Id = "b" } };
                var warnings = new List<string>();
                var plan = ContentPackPlanner.BuildPlan(new[] {pack}, new ContentTokenContext(), null, warnings);
                var rng = new Random(17);
                var combos = new HashSet<string>();
                for (int i = 0; i < 100; i++)
                {
                    var choice = plan[0].Choices;
                    combos.Add(Path.GetFileName(choice.PickVideo(rng)) + Path.GetFileName(choice.PickVoice(rng)));
                }
                Assert.True(combos.SetEquals(new[] {"a.usm1.wav","a.usm2.mp3","b.usm1.wav","b.usm2.mp3"}));
                Assert.Null(plan[1].Choices);
                Assert.Equal("b.usm", Path.GetFileName(plan[2].Choices.PickVideo(rng)));
                Assert.Null(plan[2].Choices.PickVoice(rng));
                Assert.Contains(warnings, w => w.Contains("missing.usm"));
                Assert.Contains(warnings, w => w.Contains("1.wav"));
                Assert.Contains(warnings, w => w.Contains("a.usm"));
                Assert.Contains(warnings, w => w.Contains("../bad.wav"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void RejectsNonUsmFallbackAndSkipsNonLoadActions()
        {
            string dir = Directory.CreateTempSubdirectory().FullName;
            try
            {
                using var src = new DirectoryContentPackSource(dir);
                File.WriteAllText(Path.Combine(dir, "not_video.png"), "");
                File.WriteAllText(Path.Combine(dir, "voice.wav"), "");
                var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
                {"Changes":[
                  {"Action":"Load","Target":"Video:BadFallback","FromFile":"not_video.png","RandomVoices":["voice.wav"]},
                  {"Action":"Load","Target":"Video:NoVideo","RandomVoices":["voice.wav"]},
                  {"Action":"EditData","Target":"Video:Ignored","RandomVideos":["missing.usm"]}
                ]}
                """);
                var pack = new LoadedContentPack { Source = src, Document = doc, Manifest = new ContentPackManifest { Id = "testpack" } };
                var warnings = new List<string>();
                var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), null, warnings);

                Assert.Equal(3, plan.Count);
                Assert.Null(plan[0].Choices);
                Assert.Null(plan[1].Choices);
                Assert.Null(plan[2].Choices);
                Assert.Contains(warnings, w => w.Contains("not_video.png"));
                Assert.Contains(warnings, w => w.Contains("Video:NoVideo"));
                Assert.DoesNotContain(warnings, w => w.Contains("missing.usm"));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void PairedVariantsKeepVideoAndVoiceMatchedAndRespectWeightsAndVolume()
        {
            string dir = Directory.CreateTempSubdirectory().FullName;
            try
            {
                using var src = new DirectoryContentPackSource(dir);
                foreach (var file in new[] { "a.usm", "b.usm", "a.wav", "b.mp3" })
                    File.WriteAllText(Path.Combine(dir, file), "");

                var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
                {"Changes":[{"Action":"Load","Target":"Video:VSkill_Hero101","FromFile":"a.usm","Volume":0.8,
                 "Variants":[
                   {"Video":"a.usm","Voice":"a.wav","Volume":0.6,"Weight":3},
                   {"Video":"b.usm","Voice":"b.mp3","Weight":1}
                 ]}]}
                """);
                var pack = new LoadedContentPack { Source = src, Document = doc, Manifest = new ContentPackManifest { Id = "paired" } };
                var warnings = new List<string>();
                var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), null, warnings);

                Assert.Empty(warnings);
                var choices = plan[0].Choices;
                Assert.NotNull(choices);
                Assert.True(choices.HasVariants);

                var rng = new Random(42);
                int countA = 0;
                int countB = 0;
                for (int i = 0; i < 400; i++)
                {
                    var sel = choices.Pick(rng);
                    string v = Path.GetFileName(sel.VideoPath);
                    string s = Path.GetFileName(sel.VoicePath);
                    if (v == "a.usm")
                    {
                        Assert.Equal("a.wav", s);
                        Assert.Equal(0.6f, sel.VolumeOverride, 3);
                        countA++;
                    }
                    else
                    {
                        Assert.Equal("b.usm", v);
                        Assert.Equal("b.mp3", s);
                        Assert.Equal(0f, sel.VolumeOverride, 3);
                        countB++;
                    }
                }
                Assert.True(countA > countB * 2, $"Expected weighted A > 2*B, got A={countA}, B={countB}");
                Assert.True(countB > 40, $"Expected B to be picked, got B={countB}");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void PairedVariantsSupportFromFileFallbackAndGracefulInvalidWarnings()
        {
            string dir = Directory.CreateTempSubdirectory().FullName;
            try
            {
                using var src = new DirectoryContentPackSource(dir);
                foreach (var file in new[] { "base.usm", "line1.wav" })
                    File.WriteAllText(Path.Combine(dir, file), "");

                var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
                {"Changes":[
                  {"Action":"Load","Target":"Video:VSkill_Fallback","FromFile":"base.usm",
                   "Variants":[
                     {"Voice":"line1.wav"},
                     {"Video":"missing.usm","Voice":"line1.wav"},
                     {"Video":"base.usm","Voice":"bad.ogg"}
                   ]},
                  {"Action":"Load","Target":"Video:VSkill_AllBadVariants","FromFile":"base.usm",
                   "Variants":[{"Video":"missing.usm"}],
                   "RandomVoices":["line1.wav"]}
                ]}
                """);
                var pack = new LoadedContentPack { Source = src, Document = doc, Manifest = new ContentPackManifest { Id = "p" } };
                var warnings = new List<string>();
                var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), null, warnings);

                var rng = new Random(7);
                var c0 = plan[0].Choices;
                Assert.NotNull(c0);
                Assert.True(c0.HasVariants);
                bool sawWithVoice = false;
                bool sawWithoutVoice = false;
                for (int i = 0; i < 40; i++)
                {
                    var sel = c0.Pick(rng);
                    Assert.Equal("base.usm", Path.GetFileName(sel.VideoPath));
                    if (sel.VoicePath != null)
                    {
                        Assert.Equal("line1.wav", Path.GetFileName(sel.VoicePath));
                        sawWithVoice = true;
                    }
                    else
                    {
                        sawWithoutVoice = true;
                    }
                }
                Assert.True(sawWithVoice && sawWithoutVoice);

                // All variants invalid -> gracefully falls back to FromFile + RandomVoices
                var c1 = plan[1].Choices;
                Assert.NotNull(c1);
                Assert.False(c1.HasVariants);
                var sel1 = c1.Pick(rng);
                Assert.Equal("base.usm", Path.GetFileName(sel1.VideoPath));
                Assert.Equal("line1.wav", Path.GetFileName(sel1.VoicePath));

                Assert.Contains(warnings, w => w.Contains("missing.usm"));
                Assert.Contains(warnings, w => w.Contains("bad.ogg"));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
