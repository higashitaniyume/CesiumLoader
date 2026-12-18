using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class BgmStateTests
    {
        [Theory]
        [InlineData("intro.MP3", "Voice", true)]
        [InlineData("home.mp3", "Bgm", true)]
        [InlineData("map.WAV", "bgm", true)]
        [InlineData("click.wav", "Sfx", false)]
        [InlineData("map.wav.bak", "Bgm", false)]
        public void NativePathSelection(string path, string channel, bool expected)
        {
            Assert.Equal(expected, BgmStates.UsePath(path, channel));
        }

        [Fact]
        public void StateNameOverridesHashAndUnknownStateFallsBack()
        {
            var map = BgmStates.Parse("8d28ed4a.bda06a7c = home.mp3\r\nBGM_HomeSystem.Shop=shop.wav");
            Assert.Equal("home.mp3", BgmStates.Lookup(map, "BGM_HOMESystem.Home"));
            Assert.Equal("shop.wav", BgmStates.Lookup(map, "bgm_homesystem.shop"));
            Assert.Null(BgmStates.Lookup(map, "BGM_HomeSystem.Room"));
            map["BGM_HomeSystem.Home"] = "override.wav";
            Assert.Equal("override.wav", BgmStates.Lookup(map, "BGM_HomeSystem.Home"));
        }

        [Theory]
        [InlineData("../other.mp3")]
        [InlineData("..\\other.wav")]
        [InlineData("C:other.wav")]
        [InlineData("file|cmd.mp3")]
        [InlineData("file.ogg")]
        [InlineData("file\rcommand.wav")]
        public void RestrictsStateFilesToSiblingAudio(string value)
        {
            Assert.Empty(BgmStates.Parse("group.state=" + value));
        }

        [Fact]
        public void PhaseChangesSelectOneFileAtATime()
        {
            var map = BgmStates.Parse("# comment\ninvalid\nMap.Phase1=one.wav\nMap.Phase2=two.mp3");
            Assert.Equal(2, map.Count);
            Assert.Equal("one.wav", BgmStates.Lookup(map, "Map.Phase1"));
            Assert.Equal("two.mp3", BgmStates.Lookup(map, "Map.Phase2"));
            Assert.Equal("one.wav", BgmStates.Lookup(map, "Map.Phase1"));
        }

        [Fact]
        public void PlannerResolvesTokensInInlineStates()
        {
            var pack = new LoadedContentPack
            {
                Manifest = new ContentPackManifest { Id = "test.bgm", Name = "BGM", Version = "1.0.0" },
                EffectiveConfig = new Dictionary<string, string> { ["Variant"] = "night" },
                Document = new ContentPatchDocument
                {
                    Changes = new List<ContentPatchEntry>
                    {
                        new ContentPatchEntry
                        {
                            Action = "Load",
                            Target = "Audio:BGM_Map_School",
                            FromFile = "music/{{Config:Variant}}/p1.mp3",
                            Channel = "Bgm",
                            States = new Dictionary<string, string>
                            {
                                ["BGM_Map_Phase.Phase2"] = "music/{{Config:Variant}}/p2.mp3",
                                ["8d28ed4a.bda06a7c"] = "music/home.ogg"
                            }
                        }
                    }
                }
            };

            var warnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), _ => null, warnings);

            Assert.Empty(warnings);
            Assert.Single(plan);
            Assert.Equal("music/night/p1.mp3", plan[0].FromFile);
            Assert.NotNull(plan[0].ResolvedStates);
            Assert.Equal("music/night/p2.mp3", BgmStates.Lookup(plan[0].ResolvedStates, "BGM_Map_Phase.Phase2"));
            Assert.Equal("music/home.ogg", BgmStates.Lookup(plan[0].ResolvedStates, "BGM_HomeSystem.Home"));
        }
    }
}
