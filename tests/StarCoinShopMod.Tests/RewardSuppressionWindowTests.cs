using System;
using Xunit;

namespace StarCoinShopMod.Tests
{
    public class RewardSuppressionWindowTests
    {
        [Fact]
        public void DefaultState_DoesNotSuppress()
        {
            var window = new RewardSuppressionWindow();
            var now = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

            Assert.False(window.ShouldSuppress(modEnabled: true, suppressEnabled: true, errId: 0, now));
        }

        [Fact]
        public void ExtendForPurchase_SuppressesWithinWindowAndExpiresAtBoundary()
        {
            var window = new RewardSuppressionWindow();
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

            window.ExtendForPurchase(t0, 5.0);

            Assert.True(window.ShouldSuppress(true, true, 0, t0));
            Assert.True(window.ShouldSuppress(true, true, 0, t0.AddSeconds(4.999)));
            Assert.False(window.ShouldSuppress(true, true, 0, t0.AddSeconds(5.0)));
        }

        [Fact]
        public void ShouldSuppress_RespectsModEnabledSuppressFlagAndErrorCode()
        {
            var window = new RewardSuppressionWindow();
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
            window.ExtendForPurchase(t0, 5.0);

            Assert.False(window.ShouldSuppress(modEnabled: false, suppressEnabled: true, errId: 0, t0.AddSeconds(1)));
            Assert.False(window.ShouldSuppress(modEnabled: true, suppressEnabled: false, errId: 0, t0.AddSeconds(1)));
            Assert.False(window.ShouldSuppress(modEnabled: true, suppressEnabled: true, errId: 1001, t0.AddSeconds(1)));
        }

        [Fact]
        public void FinishBatch_WithoutRequests_ImmediatelyClearsWindow()
        {
            var window = new RewardSuppressionWindow();
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
            window.ExtendForPurchase(t0, 5.0);

            window.FinishBatch(t0.AddSeconds(0.5), sentAnyRequest: false, tailSeconds: 2.0);

            Assert.False(window.ShouldSuppress(true, true, 0, t0.AddSeconds(0.6)));
        }

        [Fact]
        public void FinishBatch_WithRequests_NarrowsToTailWindow()
        {
            var window = new RewardSuppressionWindow();
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
            window.ExtendForPurchase(t0, 5.0);

            // 在 t0 + 0.5s 结束，收窄为 2.0s 尾窗（截止 t0 + 2.5s，而非原来的 t0 + 5.0s）
            window.FinishBatch(t0.AddSeconds(0.5), sentAnyRequest: true, tailSeconds: 2.0);

            Assert.True(window.ShouldSuppress(true, true, 0, t0.AddSeconds(2.4)));
            Assert.False(window.ShouldSuppress(true, true, 0, t0.AddSeconds(2.5)));
        }

        [Fact]
        public void Clear_ImmediatelyStopsSuppression()
        {
            var window = new RewardSuppressionWindow();
            var t0 = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
            window.ExtendForPurchase(t0, 5.0);

            window.Clear();

            Assert.False(window.ShouldSuppress(true, true, 0, t0.AddSeconds(0.1)));
        }
    }
}
