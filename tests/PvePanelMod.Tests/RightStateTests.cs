using CesiumLoader.SDK.Gameplay;
using PvePanelMod;
using Xunit;

namespace PvePanelMod.Tests
{
    public sealed class RightStateTests
    {
        [Fact]
        public void OnRelicOffered_CountsDistinctSnAsRerollEvenWhenProtocolIsRerollIsFalse()
        {
            using var state = new RightState();

            // 首次三选一（Sn=1001，服务端 IsReroll 恒为 false）
            state.OnRelicOffered(new RelicOffer
            {
                PlayerId = 101,
                Sn = 1001,
                RelicIds = new[] { 50001, 50002, 50003 },
                IsReroll = false,
            });
            var snap1 = state.Snapshot();
            Assert.Equal(0, snap1[101].Rerolls);
            Assert.False(snap1[101].Done);

            // 同 Sn 重复广播必须去重，不计刷新
            state.OnRelicOffered(new RelicOffer
            {
                PlayerId = 101,
                Sn = 1001,
                RelicIds = new[] { 50001, 50002, 50003 },
                IsReroll = false,
            });
            Assert.Equal(0, state.Snapshot()[101].Rerolls);

            // 玩家刷新筹码：服务端推送新 Sn=1002，IsReroll 仍为 false -> 刷新计数应 +1
            state.OnRelicOffered(new RelicOffer
            {
                PlayerId = 101,
                Sn = 1002,
                RelicIds = new[] { 50010, 50011, 50012 },
                IsReroll = false,
            });
            var snap2 = state.Snapshot();
            Assert.Equal(1, snap2[101].Rerolls);
            Assert.Equal(new[] { 50010, 50011, 50012 }, snap2[101].Ids);

            // 选定后再次进入新一轮筹码三选一，刷新计数必须从 0 重新开始
            state.OnRelicSelected(101, 50011);
            Assert.True(state.Snapshot()[101].Done);

            state.OnRelicOffered(new RelicOffer
            {
                PlayerId = 101,
                Sn = 2001,
                RelicIds = new[] { 50020, 50021, 50022 },
                IsReroll = false,
            });
            var snap3 = state.Snapshot();
            Assert.False(snap3[101].Done);
            Assert.Equal(0, snap3[101].Rerolls);
        }
    }
}
