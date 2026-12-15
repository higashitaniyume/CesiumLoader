using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Mod.Mcp;
using AstralParty.Toys.MCP.Shared;
using Xunit;

namespace AstralParty.Toys.MCP.Mod.Tests
{
    public sealed class DescriptionTests
    {
        private const long Self = 10001;

        [Fact]
        public void DescriptionText_Clean_展开模板变量并清理富文本标签()
        {
            Assert.Null(DescriptionText.Clean(null));
            Assert.Null(DescriptionText.Clean("   \r\n  "));

            string raw =
                "对 {range=[color=#94FF46]4[/color]} 格内目标造成 {damage=3} 点伤害，并附加[url=Buff:101][color=#FFB425]流血[/color][/url]。<br/>" +
                "[Astral=EventCards:1|2]事件牌[/Astral]<img src='ui://foo'/>";
            string cleaned = DescriptionText.Clean(raw);

            Assert.Equal("对 4 格内目标造成 3 点伤害，并附加流血。\n事件牌", cleaned);
        }

        [Fact]
        public void DescriptionText_ExpandTemplateDefaults_处理转义与空大括号()
        {
            Assert.Equal("保留 {x} 与 {} 与 {原样", DescriptionText.ExpandTemplateDefaults(@"保留 {x} 与 {} 与 \{原样"));
            Assert.Equal("伤害 6 点", DescriptionText.ExpandTemplateDefaults("伤害 {damage=6} 点"));
        }

        [Fact]
        public void PendingTracker_Build_填充卡牌筹码怪物及商人跟牌描述()
        {
            Func<string, int, string> nameOf = (kind, id) => kind + ":" + id;
            Func<string, long, string> descOf = (kind, id) => kind + "-desc-" + id;

            // 1. 商店卡牌候选
            var shopTracker = new PendingTracker();
            shopTracker.SetSelf(Self);
            shopTracker.OnShopCandidates(Self, new[] { 20001, 20002 }, new[] { 4, 6 }, new[] { false, false }, new[] { false, true }, true, 9001, 1000);
            var shopPending = shopTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Equal(2, shopPending.Candidates.Count);
            Assert.Equal("shopCard-desc-20001", shopPending.Candidates[0].Description);
            Assert.Equal("shopCard-desc-20002", shopPending.Candidates[1].Description);

            // 2. 筹码三选一
            var relicTracker = new PendingTracker();
            relicTracker.SetSelf(Self);
            relicTracker.OnRelicCandidates(Self, new[] { 50001, 50002 }, 9002, 1000);
            var relicPending = relicTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Equal("relic-desc-50001", relicPending.Candidates[0].Description);

            // 3. 战斗出牌（handCard）
            var fightTracker = new PendingTracker();
            fightTracker.SetSelf(Self);
            fightTracker.OnFightCardOffer(Self, 9003, 1000);
            fightTracker.SetFightCardCandidates(new[] { 888 }, new[] { 2 }, 3, true);
            var fightPending = fightTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Single(fightPending.Candidates);
            Assert.Equal("handCard-desc-888", fightPending.Candidates[0].Description);

            // 4. 追击怪物（64 位 LongId）
            var pursueTracker = new PendingTracker();
            pursueTracker.SetSelf(Self);
            pursueTracker.OnPursueMonsterOffer(Self, 9004, 1000);
            pursueTracker.SetPursuitMonsters(new long[] { 900000001L });
            var pursuePending = pursueTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Single(pursuePending.Candidates);
            Assert.Equal("monster-desc-900000001", pursuePending.Candidates[0].Description);

            // 5. 商人买卡（5323）
            var vendorTracker = new PendingTracker();
            vendorTracker.SetSelf(Self);
            vendorTracker.OnVendorCardOffer(Self, 20010, 5, 9005, 1000);
            var vendorPending = vendorTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Equal("card:20010", vendorPending.VendorCardName);
            Assert.Equal("card-desc-20010", vendorPending.VendorCardDescription);

            // 6. 跟牌（5073）
            var quickTracker = new PendingTracker();
            quickTracker.SetSelf(Self);
            quickTracker.OnQuickCardOffer(Self, 20002, 20008, 9006, 1000);
            quickTracker.SetRuntimeHints(false, 0, 9006, new[] { 20009 }, 1050);
            var quickPending = quickTracker.Build(Self, false, 0, 1100, (k, s) => -1, nameOf, null, descOf);
            Assert.Equal("card:20008", quickPending.QuickPrevCardName);
            Assert.Equal("card-desc-20008", quickPending.QuickPrevCardDescription);
            Assert.Single(quickPending.Candidates);
            Assert.Equal("card-desc-20009", quickPending.Candidates[0].Description);
        }

        [Fact]
        public void FormatPendingDetail_输出技能与候选及商人卡牌说明()
        {
            var pending = new AgentPending
            {
                Kind = AgentPendingKind.CardChoice,
                Sn = 505501,
                Source = "sdk",
                Actionable = true,
                PlayerAction = "CARD",
                CanMove = true,
                SinceMs = 1000,
                Skill = new AgentSkillState
                {
                    SkillId = 10101,
                    Name = "星光冲击",
                    Description = "对目标造成 3 点伤害\n并获得 2 星币",
                    Cooldown = 0,
                    Usable = true
                },
                Candidates = new List<AgentCandidate>
                {
                    new AgentCandidate
                    {
                        Id = 20001,
                        Kind = "card",
                        Name = "精准射击(20001)",
                        Description = "对 4 格内一名目标造成 2 点伤害"
                    }
                }
            };

            string text = McpProtocolHandler.FormatPendingDetail(pending, 1500);
            Assert.Contains("技能说明: 对目标造成 3 点伤害 / 并获得 2 星币", text);
            Assert.Contains("精准射击(20001)", text);
            Assert.Contains("说明: 对 4 格内一名目标造成 2 点伤害", text);

            var vendor = new AgentPending
            {
                Kind = AgentPendingKind.VendorCard,
                Sn = 532301,
                Source = "event",
                Actionable = true,
                SinceMs = 1000,
                VendorCardId = 20005,
                VendorCardName = "治疗包(20005)",
                VendorCardDescription = "恢复 3 点生命值",
                VendorPrice = 5
            };
            string vendorText = McpProtocolHandler.FormatPendingDetail(vendor, 1200);
            Assert.Contains("商人卡牌: 治疗包(20005)   价格: 5 星币", vendorText);
            Assert.Contains("卡牌说明: 恢复 3 点生命值", vendorText);
        }

        [Fact]
        public void LookupTool_已注册为只读工具并在目录中声明()
        {
            Assert.True(AgentBridgeLayout.IsReadOnlyTool(AgentBridgeLayout.Tool.Lookup));
            var def = McpToolCatalog.Find("aptmcp_lookup");
            Assert.NotNull(def);
            Assert.True(def.ReadOnlyHint);
            Assert.False(def.DestructiveHint);
        }
    }
}
