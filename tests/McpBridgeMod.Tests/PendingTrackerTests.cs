using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Shared;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Mod.Mcp;
using Xunit;

namespace AstralParty.Toys.MCP.Mod.Tests
{
    /// <summary>
    /// "现在服务器在等我做什么"的状态机。桥接里最容易出错的一块(漏报会让 agent 干等,
    /// 误报会让 agent 发出被服务器拒绝的请求), 所以逐种窗口都钉一遍。
    /// </summary>
    public class PendingTrackerTests
    {
        private const long Self = 1001;
        private const long Other = 2002;

        private static AgentPending Build(PendingTracker t, bool canThrowDice, long currentSn, long now,
            Func<string, long, long> remaining = null)
        {
            return t.Build(Self, canThrowDice, currentSn, now, remaining ?? ((k, sn) => -1), (k, id) => "名" + id);
        }

        [Fact]
        public void 没有窗口也没有投骰时_pending是none()
        {
            var t = new PendingTracker();
            var p = Build(t, false, 0, 1000);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.False(p.Actionable);
            Assert.Equal(0, p.Sn);
            Assert.Empty(p.Candidates);
        }

        [Fact]
        public void 筹码三选一窗口_带候选与可选操作()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 50001, 50042, 50093 }, 5211, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.SelectRelic, p.Kind);
            Assert.Equal(5211, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(3, p.Candidates.Count);
            Assert.Equal(50001, p.Candidates[0].Id);
            Assert.Equal("relic", p.Candidates[0].Kind);
            Assert.Equal("名50042", p.Candidates[1].Name);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_relic"));
            Assert.Equal(1000, p.SinceMs);
        }

        [Fact]
        public void 同一个sn重复广播_不重置等待起点()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2, 3 }, 5211, 1000);
            t.OnRelicCandidates(Self, new List<int> { 1, 2, 3 }, 5211, 5000);

            var p = Build(t, false, 0, 9000);
            Assert.Equal(1000, p.SinceMs);
        }

        [Fact]
        public void 没有sn的窗口一律不上报_避免给出点了没用的窗口()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2, 3 }, 0, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.None, p.Kind);
        }

        [Fact]
        public void 别人的窗口_报none并说明在等别人()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Other, new List<int> { 1, 2, 3 }, 5211, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        [Fact]
        public void 没窗口但可以投骰_报throwDice并给出三种变体()
        {
            var t = new PendingTracker();
            var p = Build(t, true, 777, 1000);

            Assert.Equal(AgentPendingKind.ThrowDice, p.Kind);
            Assert.Equal(777, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal("sdk", p.Source);
            Assert.Contains(p.Options, o => o.Contains("noOper"));
            Assert.Contains(p.Options, o => o.Contains("moveNow"));
        }

        [Fact]
        public void 窗口优先于投骰_不会让agent误以为该投骰()
        {
            var t = new PendingTracker();
            t.OnRewardCandidates(Self, new List<int> { 111, 222 }, 5377, 1000);

            var p = Build(t, true, 777, 1200);
            Assert.Equal(AgentPendingKind.RewardCard, p.Kind);
        }

        [Fact]
        public void 可用牌加CardSN_报cardChoice并列出可出的牌()
        {
            var t = new PendingTracker();
            t.SetRuntimeHints(false, 0, 5073, new[] { 90001, 90002 });

            var p = Build(t, false, 0, 1000);

            Assert.Equal(AgentPendingKind.CardChoice, p.Kind);
            Assert.Equal(5073, p.Sn);
            Assert.Equal(2, p.Candidates.Count);
            Assert.Equal("card", p.Candidates[0].Kind);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_quick_card"));
        }

        [Fact]
        public void 投骰窗口里如果服务器还标了可用牌_作为备注写出来()
        {
            var t = new PendingTracker();
            t.SetRuntimeHints(true, 777, 0, new[] { 90001 });

            var p = Build(t, true, 777, 1000);

            Assert.Equal(AgentPendingKind.ThrowDice, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("90001"));
        }

        [Fact]
        public void 移动窗口_候选地块由主线程算出后填入()
        {
            var t = new PendingTracker();
            t.OnMoveAction(Self, 5027, 1000);
            t.SetMoveCandidates(new[] { 31, 32 });

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.Move, p.Kind);
            Assert.True(p.Actionable);
            Assert.Equal(2, p.Candidates.Count);
            Assert.Equal(31, p.Candidates[0].Id);
            Assert.Equal("land", p.Candidates[0].Kind);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_move"));
        }

        [Fact]
        public void 移动窗口_候选还没算出来时不可应答且说明原因()
        {
            var t = new PendingTracker();
            t.OnMoveAction(Self, 5027, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.Move, p.Kind);
            Assert.False(p.Actionable);
            Assert.Contains(p.Notes, n => n.Contains("没算出目标地块"));
        }

        [Fact]
        public void 移动回执_关掉移动窗口()
        {
            var t = new PendingTracker();
            t.OnMoveAction(Self, 5027, 1000);
            t.SetMoveCandidates(new[] { 31 });
            t.OnMoved(Self, 2000);

            var p = Build(t, false, 0, 2500);
            Assert.Equal(AgentPendingKind.None, p.Kind);
        }

        [Fact]
        public void 商店窗口_候选带价格售罄与免费标记()
        {
            var t = new PendingTracker();
            t.OnShopCandidates(Self, new[] { 3001, 3002, 3003 }, new[] { 3, 3, 0 },
                new[] { false, true, false }, new[] { false, false, true }, true, 5215, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.Shop, p.Kind);
            Assert.Equal(3, p.Candidates.Count);
            Assert.Equal(3, p.Candidates[0].Price);
            Assert.True(p.Candidates[1].SoldOut);
            Assert.True(p.Candidates[2].Free);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_shop_buy"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_atm_transfer")); // PVE 才有 ATM
            Assert.Contains(p.Notes, n => n.Contains("PVE"));
        }

        [Fact]
        public void PVP商店_不提供ATM转账()
        {
            var t = new PendingTracker();
            t.OnShopCandidates(Self, new[] { 3001 }, new[] { 2 }, new[] { false }, new[] { false }, false, 5029, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.DoesNotContain(p.Options, o => o.Contains("aptmcp_atm_transfer"));
            Assert.Contains(p.Notes, n => n.Contains("PVP"));
        }

        [Fact]
        public void 筹码地块购买窗口_给出买与不买两个选项并带价格()
        {
            var t = new PendingTracker();
            t.OnBuyRelicOffer(Self, 5249, 7, 0, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.BuyRelic, p.Kind);
            Assert.True(p.Actionable);
            Assert.Equal(5249, p.Sn);
            Assert.Contains(p.Options, o => o.Contains("confirm") && o.Contains("true"));
            Assert.Contains(p.Options, o => o.Contains("confirm") && o.Contains("false"));
            Assert.Contains(p.Notes, n => n.Contains("7"));
            // 这条是反编译纠正过的坑: 判别依据是 Select 而不是 Exit
            Assert.Contains(p.Notes, n => n.Contains("Select"));
        }

        [Fact]
        public void 筹码地块回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnBuyRelicOffer(Self, 5249, 7, 0, 1000);
            t.OnBuyRelicDone(Self, 1500);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1600).Kind);
        }

        [Fact]
        public void 奖励卡窗口_用5377的sn()
        {
            var t = new PendingTracker();
            t.OnRewardCandidates(Self, new List<int> { 41001, 41002 }, 5377, 1000);

            var p = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.RewardCard, p.Kind);
            Assert.Equal(5377, p.Sn);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_reward_card"));
        }

        [Fact]
        public void 选择回执_关掉对应窗口()
        {
            var t = new PendingTracker();
            t.OnRewardCandidates(Self, new List<int> { 1, 2 }, 5377, 1000);
            t.OnRewardSelected(Self, 1, 1200);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);

            var t2 = new PendingTracker();
            t2.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);
            t2.OnRelicSelected(Self, 1, 1200);
            Assert.Equal(AgentPendingKind.None, Build(t2, false, 0, 1300).Kind);
        }

        [Fact]
        public void 别人选了牌_不会关掉我的窗口()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);
            t.OnRelicSelected(Other, 1, 1200);

            Assert.Equal(AgentPendingKind.SelectRelic, Build(t, false, 0, 1300).Kind);
        }

        [Fact]
        public void 倒计时可读时_填RemainingMs与DeadlineMs()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);

            var p = Build(t, false, 0, 1000, (kind, sn) => 4500);

            Assert.Equal(4500, p.RemainingMs);
            Assert.Equal(5500, p.DeadlineMs);
        }

        [Fact]
        public void 倒计时读不到时_RemainingMs是负一_不编造deadline()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);

            var p = Build(t, false, 0, 1000, (kind, sn) => -1);

            Assert.Equal(-1, p.RemainingMs);
            Assert.Equal(0, p.DeadlineMs);
        }

        [Fact]
        public void TryGetWindowIds_只在类型匹配时给候选()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 11, 22, 33 }, 5211, 1000);

            int[] ids;
            Assert.True(t.TryGetWindowIds(AgentPendingKind.SelectRelic, out ids));
            Assert.Equal(new[] { 11, 22, 33 }, ids);

            int[] notMine;
            Assert.False(t.TryGetWindowIds(AgentPendingKind.RewardCard, out notMine));
            Assert.Null(notMine);

            // 拿到的必须是副本: 改动不能污染状态机
            ids[0] = 999;
            int[] again;
            t.TryGetWindowIds(AgentPendingKind.SelectRelic, out again);
            Assert.Equal(11, again[0]);
        }

        [Fact]
        public void TryGetWindowSn_只在类型匹配时给sn()
        {
            var t = new PendingTracker();
            t.OnBuyRelicOffer(Self, 5249, 7, 0, 1000);

            long sn;
            Assert.True(t.TryGetWindowSn(AgentPendingKind.BuyRelic, out sn));
            Assert.Equal(5249, sn);
            Assert.False(t.TryGetWindowSn(AgentPendingKind.Shop, out sn));
        }

        [Fact]
        public void TryGetShopWindow_区分PVE与PVP()
        {
            var t = new PendingTracker();
            t.OnShopCandidates(Self, new[] { 1, 2 }, new[] { 3, 3 }, new[] { false, false }, new[] { false, false }, true, 5215, 1000);

            bool pve;
            int slots;
            Assert.True(t.TryGetShopWindow(out pve, out slots));
            Assert.True(pve);
            Assert.Equal(2, slots);
        }

        [Fact]
        public void Reset_清掉窗口与运行时提示()
        {
            var t = new PendingTracker();
            t.OnMoveAction(Self, 5027, 1000);
            t.SetMoveCandidates(new[] { 31 });
            t.SetRuntimeHints(true, 777, 5073, new[] { 90001 });

            t.Reset();

            var p = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.None, p.Kind);
        }

        [Fact]
        public void 新窗口顶掉旧窗口_一次只报一件事()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);
            t.OnRewardCandidates(Self, new List<int> { 3, 4 }, 5377, 1100);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.RewardCard, p.Kind);
        }

        // ---------- 事件选择(5317 / 回执 5318) ----------
        // 依据: 反编译 UI.LandEventWindow.ShowSkill10202 —— 候选 = SelectEventC2S.Events, sn = action.Sn。

        [Fact]
        public void 事件选择窗口_列出候选与可用操作()
        {
            var t = new PendingTracker();
            t.OnEventCandidates(Self, new List<int> { 7001, 7002, 7003 }, 5317, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.SelectEvent, p.Kind);
            Assert.Equal(5317, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(3, p.Candidates.Count);
            Assert.Equal(7001, p.Candidates[0].Id);
            Assert.Equal("event", p.Candidates[0].Kind);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_event"));
        }

        [Fact]
        public void 事件选择回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnEventCandidates(Self, new List<int> { 7001 }, 5317, 1000);
            t.OnEventSelected(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 事件候选窗口_能把候选原样取出来应答()
        {
            var t = new PendingTracker();
            t.OnEventCandidates(Self, new List<int> { 7001, 7002 }, 5317, 1000);

            int[] ids;
            Assert.True(t.TryGetWindowIds(AgentPendingKind.SelectEvent, out ids));
            Assert.Equal(new[] { 7001, 7002 }, ids);
        }

        // ---------- 战斗攻击骰(5037 / 回执 5038) ----------
        // 依据: 反编译 FightLogic.ReadyFightThrowDice(窗口归属 action.PlayerId, sn = action.Sn)。

        [Fact]
        public void 战斗掷骰窗口_给出battle投骰选项()
        {
            var t = new PendingTracker();
            t.OnBattleDiceOffer(Self, 5037, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.BattleDice, p.Kind);
            Assert.Equal(5037, p.Sn);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("battle"));
        }

        [Fact]
        public void 战斗掷骰回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnBattleDiceOffer(Self, 5037, 1000);
            t.OnBattleDiceDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        // ---------- 回声防护 ----------
        // 服务器会把我自己的决定当成一条同 sn 的动作广播回来; 若不管, 刚回完的窗口会被自己的回声重新打开。

        [Fact]
        public void 已应答的sn回声_不会把窗口重新打开()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);
            t.NoteAnswered(5211);            // 我们应答了这个窗口
            t.OnRelicSelected(Self, 1, 1100); // 回执关窗
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1200); // 服务器回播我自己的决定

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);
        }

        [Fact]
        public void 应答过旧sn之后_新的sn照常开窗()
        {
            var t = new PendingTracker();
            t.NoteAnswered(5211);
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5212, 1200);

            var p = Build(t, false, 0, 1300);
            Assert.Equal(AgentPendingKind.SelectRelic, p.Kind);
            Assert.Equal(5212, p.Sn);
        }

        [Fact]
        public void 筹码窗口_列出重摇选项()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 1, 2 }, 5211, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Contains(p.Options, o => o.Contains("reroll"));
            Assert.Contains(p.Notes, n => n.Contains("窗口不会关闭") || n.Contains("新的候选"));
        }

        // ---------- 战斗三件套(5047 打不打 / 5035 出牌 / 5039 闪避) ----------
        // 反编译依据: 三者的超时代答分别是"不打""不出牌""不闪避"(见 mcp/README.md §5)。

        [Fact]
        public void 战斗询问窗口_明确我方是先手攻击方并给出打与放过()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);
            t.OnAskFightOffer(Self, Other, 5047, 1000);
            t.SetAskFightTargetInfo("哥布林", true, "怪物 HP=6/6 ATK=3 DEF=1 (可反击)");

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.AskFight, p.Kind);
            Assert.Equal(5047, p.Sn);
            Assert.Equal(Other, p.AskPlayerId);
            Assert.Equal("哥布林", p.AskTargetName);
            Assert.True(p.AskTargetIsMonster);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_ask_battle") && o.Contains("true") && o.Contains("主动发起战斗"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_ask_battle") && o.Contains("false") && o.Contains("放过"));
            Assert.Contains(p.Notes, n => n.Contains("先手攻击方") && n.Contains("不是对方在打你"));
            Assert.DoesNotContain(p.Notes, n => n.Contains("挑战者(AskPlayerId)"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不打"));

            string detail = McpProtocolHandler.FormatPendingDetail(p, 1300);
            Assert.Contains("先手攻击方", detail);
            Assert.Contains("挑战怪物(防守方): 哥布林", detail);
            Assert.Contains("HP=6/6 ATK=3 DEF=1", detail);

            var tool = McpToolCatalog.Find("aptmcp_ask_battle");
            Assert.NotNull(tool);
            Assert.Contains("先手攻击方", tool.Description);
            Assert.DoesNotContain("别人对你发起", tool.Description);
        }

        [Fact]
        public void 战斗询问回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnAskFightOffer(Self, Other, 5047, 1000);
            t.OnAskFightDone(Self, 1500);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1600).Kind);
        }

        [Fact]
        public void 战斗出牌窗口_候选是手牌Guid并带各自消耗()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 5035, 1000);
            t.SetFightCardCandidates(new[] { 11, 22 }, new[] { 1, 3 }, 2, true);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.FightCard, p.Kind);
            Assert.Equal(5035, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(2, p.Candidates.Count);
            Assert.Equal(11, p.Candidates[0].Id);
            Assert.Equal(1, p.Candidates[0].Cost);
            Assert.Equal(3, p.Candidates[1].Cost);
            Assert.True(p.IsAttacker);
            Assert.Equal(2, p.ResidueCost);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_card") && o.Contains("pass"));
            Assert.Contains(p.Notes, n => n.Contains("攻击方"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不出牌"));
        }

        [Fact]
        public void 战斗出牌候选_按handCard口径问名字()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 5035, 1000);
            t.SetFightCardCandidates(new[] { 77 }, new[] { 2 }, 5, false);

            string kindSeen = null;
            long idSeen = 0;
            var p = t.Build(Self, false, 0, 1200, (k, sn) => -1,
                (k, id) => { kindSeen = k; idSeen = id; return "名甲"; });

            Assert.Equal("handCard", kindSeen);
            Assert.Equal(77, idSeen);
            Assert.Equal("名甲", p.Candidates[0].Name);
            Assert.False(p.IsAttacker);
            Assert.Equal(5, p.ResidueCost);
            Assert.Contains(p.Notes, n => n.Contains("防守方"));
        }

        [Fact]
        public void 战斗出牌候选_没有可出的牌时说明原因()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 5035, 1000);
            t.SetFightCardCandidates(new int[0], new int[0], 0, false);

            var p = Build(t, false, 0, 1200);

            Assert.Empty(p.Candidates);
            Assert.Contains(p.Notes, n => n.Contains("没有可出的战斗牌"));
        }

        [Fact]
        public void 战斗出牌回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 5035, 1000);
            t.OnFightCardDone(Self, 1500);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1600).Kind);
        }

        [Fact]
        public void 战斗防守窗口_noDodge时只给防御且不出现误导性硬吃()
        {
            var t = new PendingTracker();
            t.OnFightChoiceOffer(Self, true, 5039, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.FightChoice, p.Kind);
            Assert.Equal(5039, p.Sn);
            Assert.True(p.NoDodge);
            Assert.DoesNotContain(p.Options, o => o.Contains("dodge\":true"));
            Assert.Contains(p.Options, o => o.Contains("dodge\":false") && o.Contains("防御"));
            Assert.DoesNotContain(p.Options, o => o.Contains("硬吃"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不闪避"));
        }

        [Fact]
        public void 战斗防守窗口_可闪避时清楚区分防御与闪避并展示实时战况()
        {
            var t = new PendingTracker();
            t.OnFightChoiceOffer(Self, false, 5039, 1000);
            t.SetFightChoiceContext(attackerAtk: 10, attackerPoint: 4, defenderDef: 6, defenderCardCount: 1, defenderHp: 5, defenderMaxHp: 10, defenderDodgeBonus: 0, defenderHasDefBonus: true);

            var p = Build(t, false, 0, 1200);

            Assert.False(p.NoDodge);
            Assert.Contains(p.Options, o => o.Contains("dodge\":false") && o.Contains("防御"));
            Assert.Contains(p.Options, o => o.Contains("dodge\":true") && o.Contains("闪避") && o.Contains("全额"));
            Assert.DoesNotContain(p.Options, o => o.Contains("硬吃"));
            Assert.Contains(p.Notes, n => n.Contains("攻方总攻击=10") && n.Contains("攻方骰点=4") && n.Contains("已出战斗牌 1 张") && n.Contains("选防御 dodge=false 时生效"));

            string detail = McpProtocolHandler.FormatPendingDetail(p, 1300);
            Assert.Contains("攻方总攻击=10", detail);
            Assert.Contains("已出战斗牌=1张", detail);

            // 攻方骰点为 0（如摩西【破绽】）且我方有闪避牌加成时，不能把 0 吞掉、也不误说成防御牌
            t.SetFightChoiceContext(attackerAtk: 5, attackerPoint: 0, defenderDef: 2, defenderCardCount: 1, defenderHp: 8, defenderMaxHp: 10, defenderDodgeBonus: 2, defenderHasDefBonus: false);
            var pZero = Build(t, false, 0, 1400);
            Assert.Contains(pZero.Notes, n => n.Contains("攻方骰点=0") && n.Contains("闪避点数加成=+2"));
            Assert.DoesNotContain(pZero.Notes, n => n.Contains("防御牌加成仅在选防御"));
            string detailZero = McpProtocolHandler.FormatPendingDetail(pZero, 1450);
            Assert.Contains("攻方骰点=0", detailZero);
            Assert.Contains("闪避加成=+2", detailZero);

            var tool = McpToolCatalog.Find("aptmcp_battle_choice");
            Assert.NotNull(tool);
            Assert.DoesNotContain("硬吃", tool.Description);
            Assert.DoesNotContain("消耗防守点", tool.Description);
            Assert.Contains("防御", tool.Description);
        }

        [Fact]
        public void 效果牌报错重连后_清理已应答挡板使同sn主行动窗口恢复可见()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: null);
            t.SetRuntimeHints(false, 0, cardSn: 505501, usableCards: new[] { 20001 }, nowMs: 1000);

            // 第一次打出效果牌触发错误弹窗：本地已登记 NoteAnswered(505501)
            t.NoteAnswered(505501);
            var blocked = t.Build(Self, false, 0, 1100, (k, s) => -1, (k, id) => "#" + id);
            Assert.Equal(AgentPendingKind.None, blocked.Kind);

            // 重连同步房间（SyncRoomS2C）触发 ResetForReconnect，服务端重推同一 sn=505501
            t.ResetForReconnect();
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: null);
            t.SetRuntimeHints(false, 0, cardSn: 505501, usableCards: new[] { 20001 }, nowMs: 2000);

            var recovered = t.Build(Self, false, 0, 2100, (k, s) => -1, (k, id) => "#" + id);
            Assert.Equal(AgentPendingKind.CardChoice, recovered.Kind);
            Assert.Equal(505501, recovered.Sn);
            Assert.True(recovered.Actionable);
        }

        [Fact]
        public void 移动窗口_旧步骤回声不误杀新MoveOffer且实时箭头可自愈竞态丢窗()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);

            // 新移动询问 sn=127455335 到达
            t.OnMoveAction(Self, 127455335, 1000);
            t.SetMoveCandidates(new[] { 101, 102 });

            // 延迟到达的旧步骤回声 sn=127455334 不应清掉新窗口
            t.OnMoved(Self, 127455334, 1050);
            var stillOpen = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.Move, stillOpen.Kind);
            Assert.Equal(127455335, stillOpen.Sn);

            // 即使无 sn 的 MoveS2C 竞态清掉了窗口，屏幕上仍有 MoveArrowManager 箭头时 EnsureMoveWindow 可立即恢复
            t.OnMoved(Self, 1150);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1160).Kind);
            Assert.Equal(127455335, t.LastSelfMoveOfferSn);

            t.EnsureMoveWindow(Self, t.LastSelfMoveOfferSn, new[] { 101, 102 }, 1200);
            var healed = Build(t, false, 0, 1210);
            Assert.Equal(AgentPendingKind.Move, healed.Kind);
            Assert.Equal(127455335, healed.Sn);
            Assert.Equal(2, healed.Candidates.Count);
            Assert.True(healed.Actionable);

            // 主动应答后 EnsureMoveWindow 不应把刚发出的 sn 重新拉起
            t.NoteAnswered(127455335);
            t.EnsureMoveWindow(Self, 127455335, new[] { 101, 102 }, 1250);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1260).Kind);

            // 若前一个窗口（例如 AskFight）已在 _finishSn 中完成但尚未收到回执清窗，PruneFinishedWindow 后可当帧恢复新移动窗口
            t.OnAskFightOffer(Self, Other, 127455330, 1300);
            t.PruneFinishedWindow(sn => sn == 127455330);
            t.EnsureMoveWindow(Self, 127455336, new[] { 201, 202 }, 1310);
            var afterPrune = Build(t, false, 0, 1320);
            Assert.Equal(AgentPendingKind.Move, afterPrune.Kind);
            Assert.Equal(127455336, afterPrune.Sn);
            Assert.Equal(2, afterPrune.Candidates.Count);
        }

        [Fact]
        public void 闪避窗口_执行器能查到NoDodge好拦下非法闪避()
        {
            var t = new PendingTracker();
            t.OnFightChoiceOffer(Self, true, 5039, 1000);

            bool noDodge;
            Assert.True(t.TryGetNoDodge(out noDodge));
            Assert.True(noDodge);
        }

        [Fact]
        public void 没有闪避窗口时_查不到NoDodge()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 5035, 1000);

            bool noDodge;
            Assert.False(t.TryGetNoDodge(out noDodge));
            Assert.False(noDodge);
        }

        [Fact]
        public void 闪避回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnFightChoiceOffer(Self, false, 5039, 1000);
            t.OnFightChoiceDone(Self, 1500);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1600).Kind);
        }

        [Fact]
        public void 四个人同时被问_别人的窗口既不报给我也不顶掉我的()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);
            t.OnFightCardOffer(Self, 5035, 1000);

            // 其他三个玩家同时各自有窗口(4 人局同一条 5047 会广播给所有人)
            t.OnAskFightOffer(Other, Self, 5047, 1100);
            t.OnFightChoiceOffer(3003, false, 5039, 1100);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.FightCard, p.Kind);
            Assert.Equal(5035, p.Sn);
            Assert.True(p.Actionable);
        }

        [Fact]
        public void 轮到别人时_不报成我的窗口()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);
            t.OnAskFightOffer(Other, Self, 5047, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.False(p.Actionable);
            Assert.Equal(0, p.Sn);
        }

        [Fact]
        public void 战斗窗口_剩余时间用该窗口的sn去问()
        {
            var t = new PendingTracker();
            t.OnAskFightOffer(Self, Other, 5047, 1000);

            long askedSn = 0;
            var p = t.Build(Self, false, 0, 1200, (k, sn) => { askedSn = sn; return 12345; },
                (k, id) => "名" + id);

            Assert.Equal(5047, askedSn);
            Assert.Equal(12345, p.RemainingMs);
        }

        // ---------- 加油站/出生点(5077 / 回执 5078) ----------

        [Fact]
        public void 加油站窗口_给停留与继续两个选项()
        {
            var t = new PendingTracker();
            t.OnStopOrContinueOffer(Self, 5077, 1000);
            t.SetStandLand("fillingStation");

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.StopOrContinue, p.Kind);
            Assert.Equal(5077, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal("fillingStation", p.Land);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_stop_or_continue") && o.Contains("true"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_stop_or_continue") && o.Contains("false"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 继续走"));
        }

        [Fact]
        public void 加油站窗口_没读到地块时也照常开窗()
        {
            var t = new PendingTracker();
            t.OnStopOrContinueOffer(Self, 5077, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.StopOrContinue, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("没读到当前地块"));
        }

        [Fact]
        public void 加油站回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnStopOrContinueOffer(Self, 5077, 1000);
            t.OnStopOrContinueDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 加油站窗口_应答后的同sn回声不会重开()
        {
            var t = new PendingTracker();
            t.OnStopOrContinueOffer(Self, 5077, 1000);
            t.NoteAnswered(5077);                       // 我答了
            t.OnStopOrContinueDone(Self, 1100);         // 回执关窗
            t.OnStopOrContinueOffer(Self, 5077, 1200);  // 服务器把我自己的答案当动作回播(同 sn)

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);
        }

        // ---------- 复活队友(5233 / 回执 5234) ----------

        [Fact]
        public void 复活队友窗口_给复活与不复活两个选项()
        {
            var t = new PendingTracker();
            t.OnReviveTeammateOffer(Self, 5233, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.ReviveTeammate, p.Kind);
            Assert.Equal(5233, p.Sn);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_revive_teammate") && o.Contains("true"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_revive_teammate") && o.Contains("false"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不复活"));
        }

        [Fact]
        public void 复活队友回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnReviveTeammateOffer(Self, 5233, 1000);
            t.OnReviveTeammateDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 复活队友窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnReviveTeammateOffer(Other, 5233, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 机制选择(5259 / 回执 5260) ----------

        [Fact]
        public void 机制选择窗口_给启动与不启动两个选项()
        {
            var t = new PendingTracker();
            t.OnSelectMechanismOffer(Self, 5259, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.SelectMechanism, p.Kind);
            Assert.Equal(5259, p.Sn);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_mechanism") && o.Contains("true"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_mechanism") && o.Contains("false"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不启动"));
        }

        [Fact]
        public void 机制选择回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnSelectMechanismOffer(Self, 5259, 1000);
            t.OnSelectMechanismDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        // ---------- 医院(5093 / 回执 5094) ----------

        [Fact]
        public void 医院窗口_只有一个检查选项且写明没有拒绝()
        {
            var t = new PendingTracker();
            t.OnHospitalOffer(Self, 5093, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.HospitalCheck, p.Kind);
            Assert.Equal(5093, p.Sn);
            Assert.True(p.Actionable);
            Assert.Single(p.Options);
            Assert.Contains("aptmcp_hospital_check", p.Options[0]);
            Assert.Contains(p.Notes, n => n.Contains("只有\"检查\"一个合法上行"));
        }

        [Fact]
        public void 医院回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnHospitalOffer(Self, 5093, 1000);
            t.OnHospitalDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        // ---------- 炮台选目标(5063 / 回执 5064) ----------

        [Fact]
        public void 炮台窗口_列出候选英雄与选择上限()
        {
            var t = new PendingTracker();
            t.OnBatteryOffer(Self, 2, new long[] { 1001, 2002, 3003 }, 555001, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.BatteryTarget, p.Kind);
            Assert.Equal(555001, p.Sn);
            Assert.Equal(2, p.TargetNum);
            Assert.True(p.Actionable);
            Assert.Equal(3, p.Candidates.Count);
            Assert.Contains(p.Candidates, c => c.Kind == "player" && c.LongId == 1001);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_battery_pick") && o.Contains("targetIds"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_battery_pick") && o.Contains("leave"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 离开"));
        }

        [Fact]
        public void 炮台窗口_候选未读出来时只能离开且不伪装成没有目标()
        {
            var t = new PendingTracker();
            t.OnBatteryOffer(Self, 1, null, 555002, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.BatteryTarget, p.Kind);
            Assert.Empty(p.Candidates);
            Assert.Contains(p.Notes, n => n.Contains("候选还没读出来"));
            Assert.Contains(p.Options, o => o.Contains("leave"));
        }

        [Fact]
        public void 炮台窗口_候选为空数组是合法结果()
        {
            var t = new PendingTracker();
            t.OnBatteryOffer(Self, 1, new long[0], 555003, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.BatteryTarget, p.Kind);
            Assert.Empty(p.Candidates);
            Assert.Contains(p.Notes, n => n.Contains("候选有 0 个"));
        }

        [Fact]
        public void 炮台回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnBatteryOffer(Self, 1, new long[] { 1001 }, 555004, 1000);
            t.OnBatteryDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 炮台窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnBatteryOffer(Other, 1, new long[] { 1001 }, 555005, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 占卜(5069 / 回执 5070) ----------

        [Fact]
        public void 占卜窗口_列出两张候选牌()
        {
            var t = new PendingTracker();
            t.OnDivinationOffer(Self, new List<int> { 7001, 7002 }, 555101, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.Divination, p.Kind);
            Assert.Equal(555101, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(2, p.Candidates.Count);
            Assert.All(p.Candidates, c => Assert.Equal("divination", c.Kind));
            Assert.Contains(p.Candidates, c => c.Id == 7001);
            Assert.Contains(p.Candidates, c => c.Id == 7002);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_divination_pick"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 选第 1 张"));
        }

        [Fact]
        public void 占卜回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnDivinationOffer(Self, new List<int> { 7001, 7002 }, 555102, 1000);
            t.OnDivinationDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 占卜窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnDivinationOffer(Other, new List<int> { 7001, 7002 }, 555103, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 赌场(5081 押注 / 5083 掷骰; 回执 5082/5084; 状态 1022) ----------

        [Fact]
        public void 赌场押注窗口_给奇数偶数两个选项()
        {
            var t = new PendingTracker();
            t.OnGambleGuessOffer(Self, 555201, true, true, 5, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.GambleGuess, p.Kind);
            Assert.Equal(555201, p.Sn);
            Assert.True(p.Actionable);
            Assert.True(p.GambleCanAct);
            Assert.Equal(5, p.BetGold);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_gamble_guess") && o.Contains("1"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_gamble_guess") && o.Contains("2"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 押奇数"));
        }

        [Fact]
        public void 赌场押注窗口_按钮被置灰时不可操作且写明桥接会拒答()
        {
            var t = new PendingTracker();
            t.OnGambleGuessOffer(Self, 555202, true, false, 5, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.GambleGuess, p.Kind);
            Assert.False(p.Actionable);
            Assert.False(p.GambleCanAct);
            Assert.Contains(p.Notes, n => n.Contains("按钮是灰的"));
        }

        [Fact]
        public void 赌场押注窗口_不能参与时根本不开窗()
        {
            var t = new PendingTracker();
            t.OnGambleGuessOffer(Self, 555203, false, true, 5, 1000);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 赌场掷骰窗口_只有一个掷骰选项()
        {
            var t = new PendingTracker();
            t.OnGambleDiceOffer(Self, 555204, true, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.GambleDice, p.Kind);
            Assert.True(p.Actionable);
            Assert.Single(p.Options);
            Assert.Contains("aptmcp_gamble_dice", p.Options[0]);
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 也发掷骰"));
        }

        [Fact]
        public void 赌场掷骰窗口_按钮被置灰时不可操作()
        {
            var t = new PendingTracker();
            t.OnGambleDiceOffer(Self, 555205, false, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.GambleDice, p.Kind);
            Assert.False(p.Actionable);
            Assert.Contains(p.Notes, n => n.Contains("按钮是灰的"));
        }

        [Fact]
        public void 赌场回执_分别关掉两个窗口()
        {
            var t = new PendingTracker();
            t.OnGambleGuessOffer(Self, 555206, true, true, 5, 1000);
            t.OnGambleGuessDone(0, 1100);          // 5082 一个字段都没有, 所以关窗不认人
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);

            var t2 = new PendingTracker();
            t2.OnGambleDiceOffer(Self, 555207, true, 1000);
            t2.OnGambleDiceDone(Self, 1100);
            Assert.Equal(AgentPendingKind.None, Build(t2, false, 0, 1200).Kind);
        }

        [Fact]
        public void 赌场状态变化_阶段过了就关窗()
        {
            var t = new PendingTracker();
            t.OnGambleGuessOffer(Self, 555208, true, true, 5, 1000);

            t.OnGambleState(true, false);   // 还在押注阶段且我没押 → 保持
            Assert.Equal(AgentPendingKind.GambleGuess, Build(t, false, 0, 1200).Kind);

            t.OnGambleState(false, true);   // 已经进到掷骰阶段 → 押注窗口该关
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 赌场状态变化_不会凭空开窗()
        {
            var t = new PendingTracker();
            t.OnGambleState(true, true);    // 没有任何 offer

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 赌场窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnGambleDiceOffer(Other, 555209, true, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 抽奖选号(5041 / 回执 5042) ----------

        [Fact]
        public void 抽奖窗口_列出可用号码与要选个数()
        {
            var t = new PendingTracker();
            t.OnLotteryOffer(Self, 2, new int[] { 2, 3, 5 }, 555301, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.LotteryPick, p.Kind);
            Assert.Equal(555301, p.Sn);
            Assert.Equal(2, p.TargetNum);
            Assert.True(p.Actionable);
            Assert.Equal(3, p.Candidates.Count);
            Assert.All(p.Candidates, c => Assert.Equal("lottery", c.Kind));
            Assert.Contains(p.Candidates, c => c.Id == 5);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_lottery_pick"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 从最小的可用号码开始补满"));
        }

        [Fact]
        public void 抽奖窗口_号码全被自己占满时不可操作()
        {
            var t = new PendingTracker();
            t.OnLotteryOffer(Self, 1, new int[0], 555302, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.LotteryPick, p.Kind);
            Assert.Empty(p.Candidates);
            Assert.False(p.Actionable);
        }

        [Fact]
        public void 抽奖回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnLotteryOffer(Self, 1, new int[] { 1, 2 }, 555303, 1000);
            t.OnLotteryDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 抽奖窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnLotteryOffer(Other, 1, new int[] { 1, 2 }, 555304, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 追击地块(5033 / 回执 5034) ----------

        [Fact]
        public void 追击地块窗口_列出候选敌方英雄()
        {
            var t = new PendingTracker();
            t.OnPursuePlayerOffer(Self, new long[] { 2002, 3003 }, 555401, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.PursuePlayer, p.Kind);
            Assert.Equal(555401, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(2, p.Candidates.Count);
            Assert.Contains(p.Candidates, c => c.Kind == "player" && c.LongId == 3003);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_pursue_player") && o.Contains("playerId"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_pursue_player") && o.Contains("stay"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不追"));
        }

        [Fact]
        public void 追击地块窗口_候选为空是合法结果()
        {
            var t = new PendingTracker();
            t.OnPursuePlayerOffer(Self, new long[0], 555402, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.PursuePlayer, p.Kind);
            Assert.Empty(p.Candidates);
            Assert.False(p.Actionable);
            Assert.Contains(p.Notes, n => n.Contains("没有能追的敌方英雄"));
        }

        [Fact]
        public void 追击地块窗口_候选没读出来时只能停留()
        {
            var t = new PendingTracker();
            t.OnPursuePlayerOffer(Self, null, 555403, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.PursuePlayer, p.Kind);
            Assert.Empty(p.Candidates);
            Assert.Contains(p.Notes, n => n.Contains("候选还没读出来"));
        }

        [Fact]
        public void 追击地块回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnPursuePlayerOffer(Self, new long[] { 2002 }, 555404, 1000);
            t.OnPursuePlayerDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 追击地块窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnPursuePlayerOffer(Other, new long[] { 2002 }, 555405, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 助力投票(5309 / 回执 5310 / 选路 5312 / 结束 1093) ----------

        [Fact]
        public void 助力投票窗口_给出左右中三路与两步操作()
        {
            var t = new PendingTracker();
            t.OnAssistVoteOffer(Self, new int[] { 200, 100, 300 }, 555501, 1000);   // 槽位 = [右, 左, 中]

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.AssistVote, p.Kind);
            Assert.Equal(555501, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(3, p.Candidates.Count);
            Assert.All(p.Candidates, c => Assert.Equal("monster", c.Kind));
            Assert.Contains(p.Candidates, c => c.Id == 100);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_assist_vote_select"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_assist_vote_sure"));
            Assert.Contains(p.Notes, n => n.Contains("左=100") && n.Contains("右=200") && n.Contains("中=300"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = **直接确认**"));
        }

        [Fact]
        public void 助力投票窗口_两路图中间那路是0且不进候选()
        {
            var t = new PendingTracker();
            t.OnAssistVoteOffer(Self, new int[] { 200, 100, 0 }, 555502, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(2, p.Candidates.Count);
            Assert.DoesNotContain(p.Candidates, c => c.Id == 0);
            Assert.Contains(p.Notes, n => n.Contains("中=0"));
        }

        [Fact]
        public void 助力投票结束_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnAssistVoteOffer(Self, new int[] { 200, 100, 0 }, 555503, 1000);
            t.OnAssistVoteDone(0, 1100);   // 1093 没有 PlayerId, 关窗不认人

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 助力投票窗口_别人的窗口不当作我的()
        {
            var t = new PendingTracker();
            t.OnAssistVoteOffer(Other, new int[] { 200, 100, 0 }, 555504, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("其他玩家"));
        }

        // ---------- 怪物追击(5213 / 回执 5214) ----------

        [Fact]
        public void 追击窗口_候选是怪物playerId且带64位id()
        {
            var t = new PendingTracker();
            t.OnPursueMonsterOffer(Self, 5213, 1000);
            t.SetPursuitMonsters(new[] { 1080857L, 2287364L });

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.PursueMonster, p.Kind);
            Assert.Equal(5213, p.Sn);
            Assert.True(p.Actionable);
            Assert.Equal(2, p.Candidates.Count);
            Assert.Equal("monster", p.Candidates[0].Kind);
            Assert.Equal(1080857L, p.Candidates[0].LongId);
            Assert.Equal(2287364L, p.Candidates[1].LongId);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_pursue_monster") && o.Contains("monsterId"));
            Assert.Contains(p.Options, o => o.Contains("pass"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不追击"));
        }

        [Fact]
        public void 追击候选_名字按monster口径问()
        {
            var t = new PendingTracker();
            t.OnPursueMonsterOffer(Self, 5213, 1000);
            t.SetPursuitMonsters(new[] { 4242L });

            string kindSeen = null;
            var p = t.Build(Self, false, 0, 1200, (k, sn) => -1,
                (k, id) => { kindSeen = k; return "小怪"; });

            Assert.Equal("monster", kindSeen);
            Assert.Equal("小怪", p.Candidates[0].Name);
        }

        [Fact]
        public void 追击窗口_没有可追的怪时说明只能不追()
        {
            var t = new PendingTracker();
            t.OnPursueMonsterOffer(Self, 5213, 1000);
            t.SetPursuitMonsters(new long[0]);

            var p = Build(t, false, 0, 1200);

            Assert.Empty(p.Candidates);
            Assert.Contains(p.Options, o => o.Contains("pass"));
            Assert.Contains(p.Notes, n => n.Contains("没算出可追的怪"));
        }

        [Fact]
        public void 追击窗口_执行器能取到候选怪物用于校验()
        {
            var t = new PendingTracker();
            t.OnPursueMonsterOffer(Self, 5213, 1000);
            t.SetPursuitMonsters(new[] { 7L, 8L });

            long[] ids;
            Assert.True(t.TryGetMonsterIds(out ids));
            Assert.Equal(new[] { 7L, 8L }, ids);
        }

        [Fact]
        public void 追击回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnPursueMonsterOffer(Self, 5213, 1000);
            t.OnPursueMonsterDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 别人的追击窗口_既不报给我也不顶掉我的()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);

            t.OnStopOrContinueOffer(Self, 5077, 1000);
            t.OnPursueMonsterOffer(Other, 5213, 1100);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.StopOrContinue, p.Kind);
            Assert.Equal(5077, p.Sn);
        }

        // ---------- 商人买卡(5323 / 回执 5324) ----------

        [Fact]
        public void 商人买卡窗口_带上价格与卡牌id()
        {
            var t = new PendingTracker();
            t.OnVendorCardOffer(Self, 21014, 5, 5323, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.VendorCard, p.Kind);
            Assert.Equal(5323, p.Sn);
            Assert.Equal(5, p.VendorPrice);
            Assert.Equal(21014, p.VendorCardId);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_vendor_buy_card") && o.Contains("true"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_vendor_buy_card") && o.Contains("false"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 不买"));
        }

        [Fact]
        public void 商人买卡窗口_执行器能取到价格()
        {
            var t = new PendingTracker();
            t.OnVendorCardOffer(Self, 21015, 7, 5323, 1000);

            int price;
            Assert.True(t.TryGetVendorPrice(out price));
            Assert.Equal(7, price);
        }

        [Fact]
        public void 商人买卡回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnVendorCardOffer(Self, 21016, 5, 5323, 1000);
            t.OnVendorCardDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        // ---------- 控制移动卡选点(5067 / 回执 5068) ----------

        [Fact]
        public void 选点窗口_给出可选上限()
        {
            var t = new PendingTracker();
            t.OnSelectPointOffer(Self, 6, 5067, 1000);

            var p = Build(t, false, 0, 1200);

            Assert.Equal(AgentPendingKind.SelectPoint, p.Kind);
            Assert.Equal(5067, p.Sn);
            Assert.Equal(6, p.MaxPoint);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_select_point") && o.Contains("1..6"));
            Assert.Contains(p.Notes, n => n.Contains("超时不答 = 1 点"));
        }

        [Fact]
        public void 选点窗口_执行器能取到上限()
        {
            var t = new PendingTracker();
            t.OnSelectPointOffer(Self, 6, 5067, 1000);

            int max;
            Assert.True(t.TryGetMaxPoint(out max));
            Assert.Equal(6, max);
        }

        [Fact]
        public void 没有选点窗口时_查不到上限()
        {
            var t = new PendingTracker();
            int max;
            Assert.False(t.TryGetMaxPoint(out max));
        }

        [Fact]
        public void 选点回执_关掉窗口()
        {
            var t = new PendingTracker();
            t.OnSelectPointOffer(Self, 6, 5067, 1000);
            t.OnSelectPointDone(Self, 1100);

            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        // ---------- 实机回归: NoteAnswered 清窗 & 3.3.0-2.0.0 新窗口 ----------

        [Fact]
        public void NoteAnswered_仅清空同sn的当前窗口()
        {
            var t = new PendingTracker();
            t.OnAskFightOffer(Self, Other, 21639063, 1000);

            // 不同 sn 不误清当前窗口
            t.NoteAnswered(99999999);
            Assert.Equal(AgentPendingKind.AskFight, Build(t, false, 0, 1100).Kind);

            // 同 sn 应答后立即清窗，避免残留旧窗口
            t.NoteAnswered(21639063);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1200).Kind);
        }

        [Fact]
        public void 建筑商店购买窗口_与回执闭环()
        {
            var t = new PendingTracker();
            t.OnBuyPlantOffer(Self, 6, 539901, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.BuyPlant, p.Kind);
            Assert.Equal(539901, p.Sn);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_buy_plant") && o.Contains("6"));

            t.OnBuyPlantDone(Self, 1300);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1400).Kind);
        }

        [Fact]
        public void 建筑商店选卡与通用选卡_列出候选与回执关窗()
        {
            var t = new PendingTracker();
            t.OnSelectPlantCardOffer(Self, new List<int> { 21032, 21033 }, 540101, 1000);
            var p1 = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.SelectPlantCard, p1.Kind);
            Assert.Equal(2, p1.Candidates.Count);
            Assert.Contains(p1.Options, o => o.Contains("aptmcp_select_plant_card"));
            t.OnSelectPlantCardDone(Self, 1200);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);

            t.OnSelectCardOffer(Self, new List<int> { 10014, 21034 }, 540301, 1400);
            var p2 = Build(t, false, 0, 1500);
            Assert.Equal(AgentPendingKind.SelectCard, p2.Kind);
            Assert.Equal(2, p2.Candidates.Count);
            Assert.Contains(p2.Options, o => o.Contains("aptmcp_select_card"));
            t.OnSelectCardDone(Self, 1600);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1700).Kind);
        }

        [Fact]
        public void 筹码争夺窗口_列出候选筹码与两步操作()
        {
            var t = new PendingTracker();
            t.OnRelicContendOffer(Self, new List<int> { 50094, 50095, 50096 }, 541301, 1000);

            var p = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.RelicContend, p.Kind);
            Assert.Equal(541301, p.Sn);
            Assert.Equal(3, p.Candidates.Count);
            Assert.All(p.Candidates, c => Assert.Equal("relic", c.Kind));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_relic_contend_select"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_relic_contend_confirm"));

            t.OnRelicContendDone(Self, 1300);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1400).Kind);
        }

        [Fact]
        public void 出完牌后5055可用牌为空但技能可用_仍报cardChoice并给出技能和投骰选项()
        {
            var t = new PendingTracker();
            var skill = new AgentSkillState
            {
                SkillId = 12902,
                Name = "魔域转化",
                Cooldown = 0,
                Usable = true,
                NotUseSkill = false
            };
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: skill);
            t.SetRuntimeHints(false, 0, 505502, new int[0], 2000);

            var p = Build(t, false, 0, 2300);

            Assert.Equal(AgentPendingKind.CardChoice, p.Kind);
            Assert.Equal(505502, p.Sn);
            Assert.True(p.Actionable);
            Assert.True(p.IsMyTurn);
            Assert.True(p.CanMove);
            Assert.Empty(p.Candidates);
            Assert.NotNull(p.Skill);
            Assert.True(p.Skill.Usable);
            Assert.Equal(2000, p.SinceMs);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_release_skill") && o.Contains("12902"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_throw_dice"));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_effect_card") && o.Contains("\"pass\":true"));
            Assert.DoesNotContain(p.Options, o => o.Contains("aptmcp_use_effect_card {\"cardId\""));
        }

        [Fact]
        public void 出完牌后5055可用牌为空且技能冷却_仍报cardChoice并指引一步投骰()
        {
            var t = new PendingTracker();
            var skill = new AgentSkillState
            {
                SkillId = 12902,
                Name = "魔域转化",
                Cooldown = 2,
                Usable = false,
                NotUseSkill = false
            };
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: skill);
            t.SetRuntimeHints(false, 0, 505503, null, 3000);

            var p = Build(t, false, 0, 3500);

            Assert.Equal(AgentPendingKind.CardChoice, p.Kind);
            Assert.Equal(505503, p.Sn);
            Assert.True(p.Actionable);
            Assert.True(p.CanMove);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_throw_dice"));
            Assert.DoesNotContain(p.Options, o => o.Contains("aptmcp_release_skill"));
            Assert.Contains(p.Notes, n => n.Contains("无可用效果牌且主动技能不可用"));
            Assert.Contains(p.Notes, n => n.Contains("CD=2"));
        }

        [Fact]
        public void 动作5055标记NotMove时_不给出移动选项并注明原因()
        {
            var t = new PendingTracker();
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: true, skill: null);
            t.SetRuntimeHints(false, 0, 505504, new[] { 21032 }, 4000);

            var p = Build(t, false, 0, 4200);

            Assert.Equal(AgentPendingKind.CardChoice, p.Kind);
            Assert.True(p.Actionable);
            Assert.False(p.CanMove);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_effect_card {\"cardId\""));
            Assert.DoesNotContain(p.Options, o => o.Contains("aptmcp_throw_dice"));
            Assert.Contains(p.Notes, n => n.Contains("NotMove=true"));
        }

        [Fact]
        public void 我方回合出牌结算间隙无待答窗口_报none但保留IsMyTurn并说明正在结算()
        {
            var t = new PendingTracker();
            t.SetTurnContext(isMyTurn: true, playerAction: "NONE", notMove: false, skill: null);
            t.SetRuntimeHints(false, 0, 0, null, 5000);

            var p = Build(t, false, 0, 5100);

            Assert.Equal(AgentPendingKind.None, p.Kind);
            Assert.True(p.IsMyTurn);
            Assert.Contains(p.Notes, n => n.Contains("当前仍是你的回合"));
        }

        [Fact]
        public void 已进finishSn或已应答的throwDiceSn与cardSn_绝不重复上报()
        {
            var t = new PendingTracker();
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: null);
            t.SetRuntimeHints(false, 0, 505510, new[] { 21032 }, 1000);

            // 模拟 RoomInfo._finishSn 已记录 505510
            var pFinished = t.Build(Self, false, 0, 1100, (k, sn) => -1, (k, id) => "名" + id, sn => sn == 505510);
            Assert.Equal(AgentPendingKind.None, pFinished.Kind);

            // 模拟 5021 IsMoveNow 残留 throwDiceSn 已在 _finishSn 里 → 不会误报 throwDice，而是正确落到活着的 5055 cardChoice
            var pThrowFinished = t.Build(Self, true, 502199, 1200, (k, sn) => -1, (k, id) => "名" + id, sn => sn == 502199);
            Assert.Equal(AgentPendingKind.CardChoice, pThrowFinished.Kind);
            Assert.Equal(505510, pThrowFinished.Sn);

            // 两者均在 _finishSn 里时返回 none
            var pBothFinished = t.Build(Self, true, 502199, 1250, (k, sn) => -1, (k, id) => "名" + id, sn => sn == 502199 || sn == 505510);
            Assert.Equal(AgentPendingKind.None, pBothFinished.Kind);

            // NoteAnswered 立即清掉 cardSn 与 throwDiceSn
            t.NoteAnswered(505510);
            Assert.False(t.TryGetCardSn(out _));
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);
        }

        [Fact]
        public void 错误弹窗11018优先级最高_报messageBox并给出关闭选项()
        {
            var t = new PendingTracker();
            t.OnRelicCandidates(Self, new List<int> { 50001, 50002 }, 521101, 1000);
            t.SetDialog(new AgentDialogState
            {
                Title = "提示",
                Content = "错误命令号——11018\n动作不存在于预计表里",
                Mode = "ok",
                OkText = "确定"
            }, 1500);

            var p = Build(t, true, 777, 1600);

            Assert.Equal(AgentPendingKind.MessageBox, p.Kind);
            Assert.Equal("ui", p.Source);
            Assert.True(p.Actionable);
            Assert.Equal(1500, p.SinceMs);
            Assert.NotNull(p.Dialog);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_dismiss_dialog") && o.Contains("\"ok\""));
            Assert.DoesNotContain(p.Options, o => o.Contains("\"cancel\""));
            Assert.Contains(p.Notes, n => n.Contains("11018") && n.Contains("断线重连"));

            // 关闭弹窗后自动恢复底层业务窗口
            t.SetDialog(null, 1700);
            var pAfter = Build(t, true, 777, 1800);
            Assert.Equal(AgentPendingKind.SelectRelic, pAfter.Kind);
        }

        [Fact]
        public void 双向弹窗okCancel_同时给出确定与取消选项()
        {
            var t = new PendingTracker();
            t.SetDialog(new AgentDialogState
            {
                Title = "确认",
                Content = "是否确认操作？",
                Mode = "okCancel",
                OkText = "确定",
                CancelText = "取消"
            }, 2000);

            var p = Build(t, false, 0, 2100);

            Assert.Equal(AgentPendingKind.MessageBox, p.Kind);
            Assert.Contains(p.Options, o => o.Contains("\"ok\""));
            Assert.Contains(p.Options, o => o.Contains("\"cancel\""));
        }

        [Fact]
        public void 动作5073跟牌窗口与5055主行动分离_给出pass不跟牌选项()
        {
            var t = new PendingTracker();
            t.SetRuntimeHints(false, 0, 507301, new[] { 20010 }, 1000);
            t.OnQuickCardOffer(Self, Other, 20031, 507301, 1000);

            var p = Build(t, false, 0, 1100);

            Assert.Equal(AgentPendingKind.QuickCard, p.Kind);
            Assert.Equal(507301, p.Sn);
            Assert.Equal(Other, p.QuickPrevPlayerId);
            Assert.Equal(20031, p.QuickPrevCardId);
            Assert.Single(p.Candidates);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_quick_card") && o.Contains(Other.ToString()));
            Assert.Contains(p.Options, o => o.Contains("aptmcp_use_quick_card") && o.Contains("\"pass\":true"));

            t.OnQuickCardDone(Self, 1200);
            Assert.Equal(AgentPendingKind.None, t.Build(Self, false, 0, 1300, (k, sn) => -1, (k, id) => "名" + id, sn => sn == 507301).Kind);
        }

        [Fact]
        public void 动作5075强制弃牌窗口_独立追踪sn并可应答()
        {
            var t = new PendingTracker();
            t.OnAbandonCardOffer(Self, 507501, 1000);

            var p = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.AbandonCard, p.Kind);
            Assert.Equal(507501, p.Sn);
            Assert.True(p.Actionable);
            Assert.Contains(p.Options, o => o.Contains("aptmcp_abandon_card"));
            Assert.True(t.TryGetWindowSn(AgentPendingKind.AbandonCard, out long sn));
            Assert.Equal(507501, sn);

            t.OnAbandonCardDone(Self, 1200);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1300).Kind);
        }

        [Fact]
        public void 效果牌不报0费_仅战斗牌保留战斗费用()
        {
            // 效果牌 / 反击牌 / 建筑牌没有费用：即使原始字段为 0，也必须解析为 null
            Assert.Null(CardCostRules.ResolveBattleCost("Effect", "Normal", 0, 0));
            Assert.Null(CardCostRules.ResolveBattleCost("Effect", "Direct", 0, 0));
            Assert.Null(CardCostRules.ResolveBattleCost("Effect", "Quick", 0, 0));
            Assert.Null(CardCostRules.ResolveBattleCost("Counter", "Quick", 0, 0));
            Assert.Null(CardCostRules.ResolveBattleCost("Build", "Normal", 0, 0));

            // 战斗牌（攻/守/闪避）保留真实战斗费用，含合法的 0 费与正数费用
            Assert.Equal(2, CardCostRules.ResolveBattleCost("Attack", "Attack", 2, 2));
            Assert.Equal(0, CardCostRules.ResolveBattleCost("Attack", "Attack", 0, 1));
            Assert.Equal(1, CardCostRules.ResolveBattleCost("Defend", "Defense", -1, 1));
            Assert.Equal(0, CardCostRules.ResolveBattleCost(null, "Dodge", 0, 0));

            // 未知类型兜底：不把默认 0 误报为 0 费
            Assert.Null(CardCostRules.ResolveBattleCost(null, null, 0, null));
            Assert.Equal(3, CardCostRules.ResolveBattleCost(null, null, 3, null));

            // JSON 序列化验证：效果牌 BattleCost 为 null，战斗牌为整数
            var effectCard = new AgentCard
            {
                Guid = 1,
                CardId = 10101,
                Name = "冲刺",
                CardType = "Effect",
                EffectType = "Normal",
                BattleCost = CardCostRules.ResolveBattleCost("Effect", "Normal", 0, 0)
            };
            string effectJson = CesiumLoader.SDK.Configuration.CesiumJson.Serialize(effectCard);
            Assert.Contains("\"BattleCost\":null", effectJson);
            Assert.DoesNotContain("\"BattleCost\":0", effectJson);

            var battleCard = new AgentCard
            {
                Guid = 2,
                CardId = 10001,
                Name = "重击",
                CardType = "Attack",
                EffectType = "Attack",
                BattleCost = CardCostRules.ResolveBattleCost("Attack", "Attack", 2, 2)
            };
            string battleJson = CesiumLoader.SDK.Configuration.CesiumJson.Serialize(battleCard);
            Assert.Contains("\"BattleCost\":2", battleJson);
        }

        [Fact]
        public void 动作5055效果牌候选无Cost且汇报本回合出牌次数限制()
        {
            var t = new PendingTracker();
            var quota = new AgentEffectCardQuota { Used = 1, Max = 2, Remaining = 1 };
            t.SetTurnContext(true, "CARD", false, null, quota);
            t.SetRuntimeHints(false, 0, 505501, new[] { 20101, 20102 }, 1000);

            var p = Build(t, false, 0, 1100);

            Assert.Equal(AgentPendingKind.CardChoice, p.Kind);
            Assert.Equal(2, p.Candidates.Count);
            Assert.All(p.Candidates, c => Assert.Null(c.Cost));
            Assert.NotNull(p.EffectCardQuota);
            Assert.Equal(1, p.EffectCardQuota.Used);
            Assert.Equal(2, p.EffectCardQuota.Max);
            Assert.Equal(1, p.EffectCardQuota.Remaining);
            Assert.Contains(p.Notes, n => n.Contains("没有费用") && n.Contains("已用 1/2") && n.Contains("剩余 1"));

            string json = CesiumLoader.SDK.Configuration.CesiumJson.Serialize(p);
            Assert.Contains("\"Cost\":null", json);
            Assert.DoesNotContain("\"Cost\":0", json);

            string detail = AstralParty.Toys.MCP.Mod.Mcp.McpProtocolHandler.FormatPendingDetail(p, 1100);
            Assert.Contains("本回合效果牌次数: 已用 1/2   剩余 1 次 (效果牌无费用)", detail);
            Assert.DoesNotContain("战斗费用", detail);
        }

        [Fact]
        public void 战斗出牌候选为0费时仍明确显示战斗费用0()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 503501, 1000);
            t.SetFightCardCandidates(new[] { 11, 22 }, new[] { 0, 2 }, 3, true);

            var p = Build(t, false, 0, 1100);

            Assert.Equal(AgentPendingKind.FightCard, p.Kind);
            Assert.Equal(0, p.Candidates[0].Cost);
            Assert.Equal(2, p.Candidates[1].Cost);

            string detail = AstralParty.Toys.MCP.Mod.Mcp.McpProtocolHandler.FormatPendingDetail(p, 1100);
            Assert.Contains("战斗费用 0", detail);
            Assert.Contains("战斗费用 2", detail);
        }

        [Fact]
        public void 效果牌报错弹窗手动关闭后_清空已应答挡板并立即恢复原5055窗口()
        {
            var t = new PendingTracker();
            t.SetSelf(Self);
            t.SetTurnContext(isMyTurn: true, playerAction: "CARD", notMove: false, skill: null);
            t.SetRuntimeHints(false, 0, 505599, new[] { 20101 }, 1000);

            // 发出效果牌后，CommandRunner.OnSent 记为已应答（不再破坏 ActionLogic.CardSN）
            t.NoteAnswered(505599);
            t.SetRuntimeHints(false, 0, 505599, new[] { 20101 }, 1050);
            Assert.Equal(AgentPendingKind.None, Build(t, false, 0, 1050).Kind);

            // 服务端报错弹出模态窗
            t.SetDialog(new AgentDialogState
            {
                Title = "提示",
                Content = "目标非法",
                Mode = "ok",
                OkText = "确定"
            }, 1100);
            Assert.Equal(AgentPendingKind.MessageBox, Build(t, false, 0, 1100).Kind);

            // 玩家手动点击确定关闭弹窗（未调用 aptmcp_dismiss_dialog），SetDialog(null) 清空 _answeredSn
            t.SetDialog(null, 1200);
            t.SetRuntimeHints(false, 0, 505599, new[] { 20101 }, 1200);

            var recovered = Build(t, false, 0, 1200);
            Assert.Equal(AgentPendingKind.CardChoice, recovered.Kind);
            Assert.Equal(505599, recovered.Sn);
            Assert.Single(recovered.Candidates);
        }

        [Fact]
        public void 战斗出牌防守方提示_同时说明防御牌与闪避牌对应5039生效条件()
        {
            var t = new PendingTracker();
            t.OnFightCardOffer(Self, 503502, 1000);
            t.SetFightCardCandidates(new[] { 31, 32 }, new[] { 1, 2 }, 3, false);

            var p = Build(t, false, 0, 1100);
            Assert.Equal(AgentPendingKind.FightCard, p.Kind);
            Assert.Contains(p.Notes, n => n.Contains("防御牌/闪避牌") && n.Contains("dodge=false") && n.Contains("dodge=true"));
        }
    }
}
