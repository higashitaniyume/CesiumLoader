using System;
using Xunit;

namespace UnlockFrameRateMod.Tests
{
    public class FrameRateIndexCacheTests
    {
        [Fact]
        public void SteadyState_UsesThirtySecondTtlWithoutRepeatedReads()
        {
            var cache = new FrameRateIndexCache();
            long now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc).Ticks;
            int value = 4;
            int reads = 0;

            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return value; }, out int idx));
            Assert.Equal(4, idx);
            Assert.Equal(1, reads);

            // 连续 29 秒内高频调用应全部命中缓存，不触发 ES3 同步读盘
            value = 5;
            for (int i = 1; i <= 29; i++)
            {
                now += TimeSpan.TicksPerSecond;
                Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return value; }, out idx));
                Assert.Equal(4, idx);
            }
            Assert.Equal(1, reads);

            // 满 30 秒后刷新一次
            now += TimeSpan.TicksPerSecond;
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return value; }, out idx));
            Assert.Equal(5, idx);
            Assert.Equal(2, reads);
        }

        [Fact]
        public void SettingWindowOpen_UsesShortTtlAndClosingInvalidatesImmediately()
        {
            var cache = new FrameRateIndexCache();
            long now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc).Ticks;
            int value = 3;
            int reads = 0;

            // 先在常态预热缓存
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return value; }, out int idx));
            Assert.Equal(3, idx);
            Assert.Equal(1, reads);

            // 打开设置窗口 300ms (> 250ms TTL)：立刻感知变更
            now += TimeSpan.TicksPerMillisecond * 300;
            value = 6;
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: true, () => { reads++; return value; }, out idx));
            Assert.Equal(6, idx);
            Assert.Equal(2, reads);

            // 打开期间 100ms (< 250ms TTL)：继续命中缓存，避免单帧反复读盘
            now += TimeSpan.TicksPerMillisecond * 100;
            value = 7;
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: true, () => { reads++; return value; }, out idx));
            Assert.Equal(6, idx);
            Assert.Equal(2, reads);

            // 关闭设置窗口瞬间（即使仅过去 50ms）：立刻失效并回读最终值
            now += TimeSpan.TicksPerMillisecond * 50;
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return value; }, out idx));
            Assert.Equal(7, idx);
            Assert.Equal(3, reads);
        }

        [Fact]
        public void UpdateFromEvent_RefreshesCacheWithoutDiskRead()
        {
            var cache = new FrameRateIndexCache();
            long now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc).Ticks;
            int reads = 0;

            cache.UpdateFromEvent(5, now);
            Assert.True(cache.HasCached);

            now += TimeSpan.TicksPerSecond * 10;
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return 0; }, out int idx));
            Assert.Equal(5, idx);
            Assert.Equal(0, reads);

            // 显式失效后下一次才会读取底层
            cache.Invalidate();
            Assert.False(cache.HasCached);
            Assert.True(cache.TryGetIndex(now, settingWindowOpen: false, () => { reads++; return 2; }, out idx));
            Assert.Equal(2, idx);
            Assert.Equal(1, reads);
        }

        [Fact]
        public void ReaderFailure_FallsBackToPreviousCachedValue()
        {
            var cache = new FrameRateIndexCache();
            long now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc).Ticks;
            Exception captured = null;

            Assert.False(cache.TryGetIndex(now, false, () => throw new InvalidOperationException("es3 boom"), out _, ex => captured = ex));
            Assert.NotNull(captured);

            cache.UpdateFromEvent(4, now);
            now += TimeSpan.TicksPerSecond * 40;
            captured = null;

            Assert.True(cache.TryGetIndex(now, false, () => throw new InvalidOperationException("transient io"), out int idx, ex => captured = ex));
            Assert.Equal(4, idx);
            Assert.NotNull(captured);
        }
    }
}
