using System;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 跨模组打开「模组设置」面板的解耦桥接。
    /// <c>ModSettingsMod</c> 启动时注册打开回调；安卓悬浮窗、工坊模组或其他入口可一行唤起并直达指定模组。
    /// </summary>
    public static class ModSettingsBridge
    {
        private static readonly object _lock = new object();
        private static Func<string, bool> _opener;

        private sealed class Registration : IDisposable
        {
            private readonly Func<string, bool> _target;
            private bool _disposed;

            public Registration(Func<string, bool> target)
            {
                _target = target;
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                lock (_lock)
                {
                    if (ReferenceEquals(_opener, _target))
                    {
                        _opener = null;
                    }
                }
            }
        }

        /// <summary>模组设置面板是否已就绪且可被唤起。</summary>
        public static bool IsAvailable
        {
            get
            {
                lock (_lock) { return _opener != null; }
            }
        }

        /// <summary>
        /// 注册设置面板打开回调；若传入 <paramref name="owner"/>，则在模组卸载时自动注销。
        /// </summary>
        public static IDisposable Register(Func<string, bool> opener, ModContext owner = null)
        {
            if (opener == null) throw new ArgumentNullException(nameof(opener));
            lock (_lock)
            {
                _opener = opener;
            }

            var reg = new Registration(opener);
            if (owner != null)
            {
                owner.RegisterCleanup(reg.Dispose);
            }
            return reg;
        }

        /// <summary>尝试打开游戏内模组设置面板，并可选直接定位到 <paramref name="modId"/>。</summary>
        public static bool TryOpen(string modId = null)
        {
            Func<string, bool> opener;
            lock (_lock) { opener = _opener; }
            if (opener == null) return false;

            bool opened = false;
            try
            {
                if (MainThread.IsMainThread || !MainThread.IsPumpRunning)
                {
                    opened = opener(modId);
                }
                else
                {
                    MainThread.Run(() =>
                    {
                        try { opened = opener(modId); }
                        catch (Exception e) { SdkLog.Warn("ModSettingsBridge", "唤起模组设置失败: " + e.Message); }
                    });
                }
            }
            catch (Exception e)
            {
                SdkLog.Warn("ModSettingsBridge", "派发模组设置失败: " + e.Message);
            }
            return opened;
        }
    }
}
