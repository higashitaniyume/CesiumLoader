using System;
using System.Collections.Generic;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Configuration;
using Xunit;

namespace ContentPatcherMod.Tests
{
    public sealed class BornLandLogicTests
    {
        [Theory]
        [InlineData("BornLand:101", BornLandTargetKind.Hero, 101, 0, "")]
        [InlineData("bornland:114:21401", BornLandTargetKind.Hero, 114, 21401, "")]
        [InlineData("BornLand:UT_Land_101", BornLandTargetKind.TextureName, 0, 0, "UT_Land_101")]
        [InlineData("BornLand:  UT_Land_Hero114  ", BornLandTargetKind.TextureName, 0, 0, "UT_Land_Hero114")]
        public void TryParseTarget_ParsesValidTargets(
            string target,
            BornLandTargetKind expectedKind,
            int expectedHero,
            int expectedSkin,
            string expectedTex)
        {
            var kind = BornLandLogic.TryParseTarget(target, out int heroId, out int skinId, out string texName);
            Assert.Equal(expectedKind, kind);
            Assert.Equal(expectedHero, heroId);
            Assert.Equal(expectedSkin, skinId);
            Assert.Equal(expectedTex, texName);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Texture:UT_Land_101")]
        [InlineData("BornLand:")]
        [InlineData("BornLand:0")]
        [InlineData("BornLand:-5")]
        [InlineData("BornLand:101:-1")]
        [InlineData("BornLand:101:abc")]
        [InlineData("BornLand:a/b")]
        public void TryParseTarget_RejectsInvalidTargets(string target)
        {
            var kind = BornLandLogic.TryParseTarget(target, out _, out _, out _);
            Assert.Equal(BornLandTargetKind.None, kind);
        }

        [Fact]
        public void ResolveRule_PrioritizesExactSkinThenWildcardHeroThenTextureName()
        {
            var byHero = new Dictionary<long, string>
            {
                [BornLandLogic.MakeHeroSkinKey(114, 0)] = "hero-wildcard",
                [BornLandLogic.MakeHeroSkinKey(114, 21402)] = "skin-exact"
            };
            var byTex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["UT_Land_114"] = "tex-match",
                ["UT_Land_101"] = "tex-101"
            };

            Assert.Equal("skin-exact", BornLandLogic.ResolveRule(byHero, byTex, 114, 21402, "UT_Land_114"));
            Assert.Equal("hero-wildcard", BornLandLogic.ResolveRule(byHero, byTex, 114, 21401, "UT_Land_114"));
            Assert.Equal("tex-101", BornLandLogic.ResolveRule(byHero, byTex, 101, 20101, "ut_land_101"));
            Assert.Null(BornLandLogic.ResolveRule(byHero, byTex, 102, 20201, "UT_Land_102"));
        }

        [Fact]
        public void DeserializesSelfOnlyAndBornLandRulesFromJson()
        {
            var doc = CesiumJson.Deserialize<ContentPatchDocument>("""
            {
              "Changes": [
                {
                  "Action": "Load",
                  "Target": "CardVideo:10001",
                  "FromFile": "cards/10001.usm",
                  "SelfOnly": true
                },
                {
                  "Action": "Load",
                  "Target": "BornLand:114:21401",
                  "FromFile": "lands/114_born.png"
                }
              ]
            }
            """);

            Assert.NotNull(doc);
            Assert.Equal(2, doc.Changes.Count);
            Assert.True(doc.Changes[0].SelfOnly);
            Assert.Equal("BornLand:114:21401", doc.Changes[1].Target);
            Assert.Equal("lands/114_born.png", doc.Changes[1].FromFile);
        }
    }
}
