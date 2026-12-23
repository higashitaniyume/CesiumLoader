using System;

namespace UnlockFrameRateMod
{
    /// <summary>
    /// 帧率存档索引内存缓存（纯托管，便于离线单测）。
    ///
    /// 背景：<c>Core.GameSettings.GetFramesIndex()</c> 每次都会走 <c>ES3.Load("FrameType", 0)</c>
    /// 同步读盘；在安卓 <c>/dev/fuse</c> 上高频轮询会在 Unity 主线程制造不必要的同步 I/O 与堆分配。
    ///
    /// 策略（与 SDK <c>GameAudioBridge</c> 音量缓存口径一致）：
    ///   - 常态使用 30 秒 TTL 缓存；
    ///   - 玩家打开游戏设置窗口期间缩短至 250ms，关闭瞬间立即失效一次缓存以精确同步最终选择；
    ///   - 收到 <c>GameSettings.onFrameRateChanged</c> 事件时直接更新缓存，零磁盘读取；
    ///   - 场景切换或配置重载时显式失效。
    /// </summary>
    internal sealed class FrameRateIndexCache
    {
        internal const long SteadyTtlTicks = 30L * TimeSpan.TicksPerSecond;
        internal const long SettingOpenTtlTicks = 250L * TimeSpan.TicksPerMillisecond;

        private bool _hasCached;
        private int _cachedIndex;
        private long _cachedTicks;
        private bool _wasSettingWindowOpen;

        internal bool HasCached { get { return _hasCached; } }

        internal void UpdateFromEvent(int index, long nowTicks)
        {
            _cachedIndex = index;
            _cachedTicks = nowTicks;
            _hasCached = true;
        }

        internal void Invalidate()
        {
            _hasCached = false;
            _cachedTicks = 0;
        }

        internal bool TryGetIndex(
            long nowTicks,
            bool settingWindowOpen,
            Func<int> reader,
            out int index,
            Action<Exception> onError = null)
        {
            if (!settingWindowOpen && _wasSettingWindowOpen)
            {
                _wasSettingWindowOpen = false;
                Invalidate();
            }
            else if (settingWindowOpen)
            {
                _wasSettingWindowOpen = true;
            }

            long ttl = settingWindowOpen ? SettingOpenTtlTicks : SteadyTtlTicks;
            if (_hasCached && nowTicks >= _cachedTicks && (nowTicks - _cachedTicks) < ttl)
            {
                index = _cachedIndex;
                return true;
            }

            if (reader != null)
            {
                try
                {
                    int fresh = reader();
                    _cachedIndex = fresh;
                    _cachedTicks = nowTicks;
                    _hasCached = true;
                    index = fresh;
                    return true;
                }
                catch (Exception e)
                {
                    onError?.Invoke(e);
                }
            }

            if (_hasCached)
            {
                index = _cachedIndex;
                return true;
            }

            index = 0;
            return false;
        }
    }
}
