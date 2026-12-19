using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class ContentPatcherTests
    {
        private sealed class MemoryPackSource : IContentPackSource
        {
            private readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public string SourceName { get; }
            public bool IsArchive { get; }

            public MemoryPackSource(string name, bool isArchive = false)
            {
                SourceName = name;
                IsArchive = isArchive;
            }

            public void AddText(string rel, string text) => _files[ContentPackRules.NormalizeRelativePath(rel)] = System.Text.Encoding.UTF8.GetBytes(text);
            public void AddBytes(string rel, byte[] bytes) => _files[ContentPackRules.NormalizeRelativePath(rel)] = bytes;
            public bool Exists(string relativePath) => _files.ContainsKey(ContentPackRules.NormalizeRelativePath(relativePath));
            public byte[] ReadBytes(string relativePath) => _files[ContentPackRules.NormalizeRelativePath(relativePath)];
            public string ReadText(string relativePath) => System.Text.Encoding.UTF8.GetString(ReadBytes(relativePath));
            public IEnumerable<string> ListFiles(string prefix = "") => _files.Keys;
            public string TryGetPhysicalPath(string relativePath) => null;
            public void Dispose() { }
        }

        [Theory]
        [InlineData("assets/card.png", "assets/card.png")]
        [InlineData("./assets\\sub/card.png", "assets/sub/card.png")]
        public void NormalizeRelativePath_AcceptsSafePaths(string input, string expected)
        {
            Assert.Equal(expected, ContentPackRules.NormalizeRelativePath(input));
        }

        [Theory]
        [InlineData("../secret.png")]
        [InlineData("assets/../../evil.png")]
        [InlineData("C:\\Windows\\system32\\a.png")]
        [InlineData("/etc/passwd")]
        [InlineData("")]
        public void NormalizeRelativePath_RejectsTraversalAndAbsolutePaths(string input)
        {
            Assert.Throws<ArgumentException>(() => ContentPackRules.NormalizeRelativePath(input));
        }

        [Fact]
        public void ConditionEvaluator_ResolvesDynamicTokensAndNegation()
        {
            var ctx = new ContentTokenContext();
            ctx.Set("Language", "Simplified");
            ctx.Set("Platform", "Windows");
            ctx.Set("Config:Variant", "Summer");

            Assert.True(ContentConditionEvaluator.MatchesWhen(new Dictionary<string, string>
            {
                ["Language"] = "Simplified, Traditional",
                ["Platform"] = "!Android"
            }, ctx));

            Assert.False(ContentConditionEvaluator.MatchesWhen(new Dictionary<string, string>
            {
                ["Platform"] = "!Windows"
            }, ctx));

            string resolved = ContentConditionEvaluator.ResolveTokens("assets/{{Config:Variant}}/{{Language}}_card.png", ctx);
            Assert.Equal("assets/Summer/Simplified_card.png", resolved);
        }

        [Fact]
        public void Planner_SortsDependenciesExpandsIncludesAndOrdersPriority()
        {
            var srcA = new MemoryPackSource("pack.a");
            var srcB = new MemoryPackSource("pack.b");
            srcB.AddText("sub/extra.json", @"{
                ""Changes"": [
                    { ""Action"": ""EditImage"", ""Target"": ""Texture:UT_HandCard_10001"", ""FromFile"": ""overlay/{{Config:Mode}}.png"", ""Priority"": ""Early"" }
                ]
            }");
            var srcMissing = new MemoryPackSource("pack.missing");

            var packA = new LoadedContentPack
            {
                Source = srcA,
                Manifest = new ContentPackManifest { Id = "pack.a", Name = "Pack A" },
                Document = new ContentPatchDocument
                {
                    Changes = new List<ContentPatchEntry>
                    {
                        new ContentPatchEntry { Action = "EditData", Target = "Data:STRCard/10001", Fields = new Dictionary<string, object> { ["Simplified"] = "加速" }, Priority = "Late" }
                    }
                }
            };

            var packB = new LoadedContentPack
            {
                Source = srcB,
                Manifest = new ContentPackManifest
                {
                    Id = "pack.b",
                    Dependencies = new List<ContentPackDependency> { new ContentPackDependency { Id = "pack.a", IsRequired = true } },
                    ConfigSchema = new Dictionary<string, ContentConfigSchemaEntry>
                    {
                        ["Mode"] = new ContentConfigSchemaEntry { Default = "Neon" }
                    }
                },
                EffectiveConfig = new Dictionary<string, string> { ["Mode"] = "Neon" },
                Document = new ContentPatchDocument
                {
                    Changes = new List<ContentPatchEntry>
                    {
                        new ContentPatchEntry { Action = "Include", FromFile = "sub/extra.json" },
                        new ContentPatchEntry { Action = "Load", Target = "Texture:UT_HandCard_10001", FromFile = "base.png" }
                    }
                }
            };

            var packMissing = new LoadedContentPack
            {
                Source = srcMissing,
                Manifest = new ContentPackManifest
                {
                    Id = "pack.missing",
                    Dependencies = new List<ContentPackDependency> { new ContentPackDependency { Id = "non.existent", IsRequired = true } }
                },
                Document = new ContentPatchDocument()
            };

            var sorted = ContentPackPlanner.SortPacks(new[] { packB, packA, packMissing }, out var warnings, out var skipped);
            Assert.Single(skipped);
            Assert.Equal("pack.missing", skipped[0].Manifest.Id);
            Assert.Equal(new[] { "pack.a", "pack.b" }, sorted.Select(p => p.Manifest.Id).ToArray());

            var plan = ContentPackPlanner.BuildPlan(sorted, new ContentTokenContext(), json => CesiumJson.Deserialize<ContentPatchDocument>(json), warnings);
            Assert.Equal(3, plan.Count);
            // Early EditImage (-1000) -> Default Load (0) -> Late EditData (+1000)
            Assert.Equal("EditImage", plan[0].Action);
            Assert.Equal("overlay/Neon.png", plan[0].FromFile);
            Assert.Equal("Load", plan[1].Action);
            Assert.Equal("EditData", plan[2].Action);
        }

        [Fact]
        public void Planner_PreventsInfiniteIncludeCycles()
        {
            var src = new MemoryPackSource("pack.cycle");
            src.AddText("a.json", @"{ ""Changes"": [ { ""Action"": ""Include"", ""FromFile"": ""b.json"" } ] }");
            src.AddText("b.json", @"{ ""Changes"": [ { ""Action"": ""Include"", ""FromFile"": ""a.json"" }, { ""Action"": ""Load"", ""Target"": ""Texture:X"", ""FromFile"": ""x.png"" } ] }");

            var pack = new LoadedContentPack
            {
                Source = src,
                Manifest = new ContentPackManifest { Id = "pack.cycle" },
                Document = new ContentPatchDocument
                {
                    Changes = new List<ContentPatchEntry> { new ContentPatchEntry { Action = "Include", FromFile = "a.json" } }
                }
            };

            var warnings = new List<string>();
            var plan = ContentPackPlanner.BuildPlan(new[] { pack }, new ContentTokenContext(), json => CesiumJson.Deserialize<ContentPatchDocument>(json), warnings);
            Assert.Single(plan);
            Assert.Contains(warnings, w => w.Contains("循环 Include"));
        }

        [Fact]
        public void AtlasParser_ParsesHashJsonArrayJsonAndGrid()
        {
            string hashJson = @"{
                ""frames"": {
                    ""Idle_0001.png"": { ""frame"": { ""x"": 10, ""y"": 20, ""w"": 64, ""h"": 80 }, ""sourceSize"": { ""w"": 100, ""h"": 100 }, ""spriteSourceSize"": { ""x"": 18, ""y"": 10 }, ""pivot"": { ""x"": 0.5, ""y"": 0.2 } },
                    ""Idle_0000.png"": { ""frame"": { ""x"": 0, ""y"": 0, ""w"": 64, ""h"": 80 } }
                }
            }";
            Assert.True(CesiumJson.TryDeserialize(hashJson, out object hashNode));
            var hashFrames = AtlasParser.ParseFromJsonObject(hashNode as IDictionary<string, object>);
            Assert.Equal(2, hashFrames.Count);
            Assert.Equal("Idle_0000.png", hashFrames[0].Name);
            Assert.Equal(10, hashFrames[1].X);
            Assert.Equal(18, hashFrames[1].TrimOffsetX);
            Assert.True(hashFrames[1].HasPivot);

            var gridFrames = AtlasParser.BuildGridFrames(256, 128, 4, 2, 0, 0, 7);
            Assert.Equal(7, gridFrames.Count);
            Assert.Equal(64, gridFrames[0].Width);
            Assert.Equal(64, gridFrames[6].Height);
            Assert.Equal(128, gridFrames[6].X);
            Assert.Equal(64, gridFrames[6].Y);
        }

        [Fact]
        public void DirectoryContentPackSource_ReadsAndBlocksTraversal()
        {
            string root = Path.Combine(Path.GetTempPath(), "cesium-cp-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "assets"));
            File.WriteAllText(Path.Combine(root, "manifest.json"), @"{ ""Id"": ""test.dir"" }");
            File.WriteAllBytes(Path.Combine(root, "assets", "a.bin"), new byte[] { 1, 2, 3 });

            try
            {
                using var src = new DirectoryContentPackSource(root);
                Assert.True(src.Exists("manifest.json"));
                Assert.Equal(new byte[] { 1, 2, 3 }, src.ReadBytes("assets/a.bin"));
                Assert.False(src.Exists("../outside.txt"));
                Assert.Contains("assets/a.bin", src.ListFiles("assets"));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Fact]
        public void CharacterAnimLogic_ResolvesGameSpellingAliasesAndVariants()
        {
            var actions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Idle"] = "clip_idle",
                ["Walk"] = "clip_walk",
                ["Walk-back"] = "clip_walk_back",
                ["Electricshock"] = "clip_shock",
                ["Fight-idle-attack"] = "clip_fia",
                ["Fight-idle-defense"] = "clip_fid",
                ["Fight-attack"] = "clip_fa",
                ["Talent"] = "clip_talent"
            };

            CharacterAnimLogic.ParseSpriteName("Fight-idle-defence_00010", out string act1, out int idx1);
            Assert.Equal("Fight-idle-defence", act1);
            Assert.Equal(10, idx1);
            Assert.Equal("clip_fid", CharacterAnimLogic.ResolveAction(actions, act1, "clip_idle"));

            Assert.Equal("clip_shock", CharacterAnimLogic.ResolveAction(actions, "Elecitricshock", "clip_idle"));
            Assert.Equal("clip_shock", CharacterAnimLogic.ResolveAction(actions, "Elecitricshoc", "clip_idle"));
            Assert.Equal("clip_shock", CharacterAnimLogic.ResolveAction(actions, "Electraicshock", "clip_idle"));
            Assert.Equal("clip_walk_back", CharacterAnimLogic.ResolveAction(actions, "Wack-back", "clip_idle"));
            Assert.Equal("clip_fia", CharacterAnimLogic.ResolveAction(actions, "Fight-idle-attack-start", "clip_idle"));
            Assert.Equal("clip_fa", CharacterAnimLogic.ResolveAction(actions, "Fight-attack-normal", "clip_idle"));
            Assert.Equal("clip_fa", CharacterAnimLogic.ResolveAction(actions, "Fight-attack-a", "clip_idle"));
            Assert.Equal("clip_fa", CharacterAnimLogic.ResolveAction(actions, "Fight-attack-end", "clip_idle"));
            Assert.Equal("clip_idle", CharacterAnimLogic.ResolveAction(actions, "Idle2", "clip_walk"));
            Assert.Equal("clip_talent", CharacterAnimLogic.ResolveAction(actions, "Talent2", "clip_idle"));
            Assert.Equal("clip_walk", CharacterAnimLogic.ResolveAction(actions, "Walk-2", "clip_idle"));
        }

        [Fact]
        public void CharacterAnimLogic_HandlesBattleLoopingAndClockResetWithoutMidCycleSnaps()
        {
            // 战斗待机即使 AnimationClip.m_LoopTime=false 也应按循环播放
            Assert.True(CharacterAnimLogic.ResolveEffectiveLoop(false, isBattleActor: true, isDirectorLooping: true, "Fight-idle-defense"));
            Assert.True(CharacterAnimLogic.ResolveEffectiveLoop(false, isBattleActor: true, isDirectorLooping: false, "Fight-idle-attack"));
            Assert.True(CharacterAnimLogic.ResolveEffectiveLoop(false, isBattleActor: true, isDirectorLooping: false, "Fight-move"));
            Assert.False(CharacterAnimLogic.ResolveEffectiveLoop(false, isBattleActor: true, isDirectorLooping: false, "Fight-attack"));

            // 循环动作同动作原版帧回绕时不复位时钟；非循环动作重播时复位时钟；切换动作必复位
            Assert.False(CharacterAnimLogic.ShouldResetClock(sameAction: true, effectiveLoop: true, origIdx: 0, lastOrigIdx: 14));
            Assert.True(CharacterAnimLogic.ShouldResetClock(sameAction: true, effectiveLoop: false, origIdx: 0, lastOrigIdx: 14));
            Assert.True(CharacterAnimLogic.ShouldResetClock(sameAction: false, effectiveLoop: true, origIdx: 3, lastOrigIdx: 2));

            // 10 帧 10fps 循环动作，1.55 秒应落在第 5 帧而不是卡死在最后一帧
            Assert.Equal(5, CharacterAnimLogic.ComputeFrameIndex(10, 10f, effectiveLoop: true, fixFlicker: true, origIdx: 0, elapsedSec: 1.55));
            Assert.Equal(9, CharacterAnimLogic.ComputeFrameIndex(10, 10f, effectiveLoop: false, fixFlicker: true, origIdx: 0, elapsedSec: 1.55));
        }

        [Fact]
        public void CharacterAnimLogic_ExtractsUiCharacterLabelsAndResolvesMultiPageAtlas()
        {
            Assert.True(CharacterAnimLogic.TryExtractLabelFromExternalAnimKey("Hero114_MaxWalk", out string label1));
            Assert.Equal("Hero114_Max", label1);
            Assert.True(CharacterAnimLogic.TryExtractLabelFromExternalAnimKey("Hero107_04Idle", out string label2));
            Assert.Equal("Hero107_04", label2);
            Assert.True(CharacterAnimLogic.TryExtractLabelFromExternalAnimKey("Hero303Walk", out string label3));
            Assert.Equal("Hero303", label3);

            Assert.True(CharacterAnimLogic.TryExtractLabelFromControllerName("Hero114_Max_Controller", out string ctrlLabel));
            Assert.Equal("Hero114_Max", ctrlLabel);

            string multiPageJson = @"{
                ""frames"": [
                    { ""filename"": ""0000"", ""page"": 0, ""frame"": { ""x"": 0, ""y"": 0, ""w"": 64, ""h"": 64 } },
                    { ""filename"": ""0001"", ""page"": 1, ""frame"": { ""x"": 0, ""y"": 0, ""w"": 64, ""h"": 64 } }
                ],
                ""meta"": {
                    ""image"": ""114_Fight.png"",
                    ""pages"": [
                        { ""image"": ""114_Fight.png"", ""w"": 128, ""h"": 128 },
                        { ""image"": ""114_Fight_p1.png"", ""w"": 128, ""h"": 128 }
                    ]
                }
            }";
            Assert.True(CesiumJson.TryDeserialize(multiPageJson, out object node));
            var frames = AtlasParser.ParseFromJsonObject(node as IDictionary<string, object>, out var pageImages);
            Assert.Equal(2, frames.Count);
            Assert.Equal(0, frames[0].Page);
            Assert.Equal(1, frames[1].Page);
            Assert.Equal(new[] { "114_Fight.png", "114_Fight_p1.png" }, pageImages.ToArray());
            Assert.Equal(
                "assets/atlases/114_Fight_p1.png",
                CharacterAnimLogic.ResolveAtlasPagePath("assets/atlases/114_Fight.png", pageImages, 1));
        }

        [Fact]
        public void CharacterAnimLogic_OrdersPrewarmPrioritiesAndKeepsPrewarmedTexturesIntoBattle()
        {
            // 进图最先播出的动作优先级最高 (0)，其次战斗动作 (1)，最后其余状态动作 (2)
            Assert.Equal(0, CharacterAnimLogic.GetActionPrewarmPriority("Show"));
            Assert.Equal(0, CharacterAnimLogic.GetActionPrewarmPriority("Idle"));
            Assert.Equal(0, CharacterAnimLogic.GetActionPrewarmPriority("Walk"));
            Assert.Equal(0, CharacterAnimLogic.GetActionPrewarmPriority("Walk-back"));

            Assert.Equal(1, CharacterAnimLogic.GetActionPrewarmPriority("Fight-fanfare"));
            Assert.Equal(1, CharacterAnimLogic.GetActionPrewarmPriority("Fight-idle-attack"));
            Assert.Equal(1, CharacterAnimLogic.GetActionPrewarmPriority("Fight-attack"));
            Assert.Equal(1, CharacterAnimLogic.GetActionPrewarmPriority("Fight-hit"));

            Assert.Equal(2, CharacterAnimLogic.GetActionPrewarmPriority("Cheer"));
            Assert.Equal(2, CharacterAnimLogic.GetActionPrewarmPriority("Electricshock"));
            Assert.Equal(2, CharacterAnimLogic.GetActionPrewarmPriority("Die"));

            // 从大厅选人加载界面进入对局（尚未进入过 Battle）时，不应释放选人期预热好的图集
            Assert.False(CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(
                unloaded: true, inBattle: false, hasEnteredBattle: false, activeActorCount: 0));

            // 对局进行中不应释放
            Assert.False(CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(
                unloaded: true, inBattle: true, hasEnteredBattle: true, activeActorCount: 0));

            // 结束对局退回大厅且无存活追踪角色时释放，防止跨局显存累积
            Assert.True(CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(
                unloaded: true, inBattle: false, hasEnteredBattle: true, activeActorCount: 0));
            Assert.True(CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(
                unloaded: false, inBattle: false, hasEnteredBattle: true, activeActorCount: 0));

            // 大厅仍有存活预览角色时暂不释放
            Assert.False(CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(
                unloaded: false, inBattle: false, hasEnteredBattle: true, activeActorCount: 1));
        }
    }
}
