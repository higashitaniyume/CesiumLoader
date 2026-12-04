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
    }
}
