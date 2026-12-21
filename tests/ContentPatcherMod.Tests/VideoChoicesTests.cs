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
    }
}
