using System;
using System.Threading;

namespace StarCoinShopMod
{
    /// <summary>
    /// 批量购买期间的奖励弹窗屏蔽时间窗（纯托管、基于 UTC 真实时钟，不受游戏变速影响）。
    /// </summary>
    internal sealed class RewardSuppressionWindow
    {
        private long _suppressUntilUtcTicks;

        /// <summary>
        /// 在真正发起一次购买请求前调用：开启或续期屏蔽窗口，覆盖随后到达的 BagItemChangeS2C 推送。
        /// </summary>
        public void ExtendForPurchase(DateTime utcNow, double windowSeconds = 5.0)
        {
            if (windowSeconds <= 0.0) return;
            long targetTicks = utcNow.AddSeconds(windowSeconds).Ticks;
            while (true)
            {
                long current = Interlocked.Read(ref _suppressUntilUtcTicks);
                if (targetTicks <= current) return;
                if (Interlocked.CompareExchange(ref _suppressUntilUtcTicks, targetTicks, current) == current)
                {
                    return;
                }
            }
        }

        /// <summary>
        /// 批量购买协程结束（正常完成、提前退出或异常退出）时调用：
        /// 若实际发起过购买请求，将窗口收窄为短尾窗以兜住最后一件的推送；否则立即关闭窗口。
        /// </summary>
        public void FinishBatch(DateTime utcNow, bool sentAnyRequest, double tailSeconds = 2.0)
        {
            if (!sentAnyRequest || tailSeconds <= 0.0)
            {
                Interlocked.Exchange(ref _suppressUntilUtcTicks, 0L);
                return;
            }

            long tailTicks = utcNow.AddSeconds(tailSeconds).Ticks;
            Interlocked.Exchange(ref _suppressUntilUtcTicks, tailTicks);
        }

        /// <summary>立即清空屏蔽窗口。</summary>
        public void Clear()
        {
            Interlocked.Exchange(ref _suppressUntilUtcTicks, 0L);
        }

        /// <summary>判断当前到达的 BagItemChangeS2C 是否应屏蔽奖励弹窗。</summary>
        public bool ShouldSuppress(bool modEnabled, bool suppressEnabled, int errId, DateTime utcNow)
        {
            if (!modEnabled || !suppressEnabled || errId != 0)
            {
                return false;
            }
            long untilTicks = Interlocked.Read(ref _suppressUntilUtcTicks);
            return untilTicks > 0L && utcNow.Ticks < untilTicks;
        }
    }
}
