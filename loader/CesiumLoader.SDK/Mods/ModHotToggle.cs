using System;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Mods
{
    /// <summary>没有标准 Enabled 配置的模组可实现此接口，自行管理即时启停及持久化。</summary>
    public interface IModHotToggle
    {
        bool IsEnabled { get; }
        void SetEnabled(bool enabled);
    }

    // 不卸载程序集，不重新执行 Main/OnLoad。切换时由模组本身清理 UI、回调和临时状态。
    internal static class ModHotToggle
    {
        private static bool _changing;

        private static bool Ready(ModContext ctx)
        {
            return !ModHost.IsQuitting && ctx != null && !ctx.IsCleaned &&
                   ctx.State == ModLifecycleState.Initialized && ModRegistry.Get(ctx.ModId) == ctx;
        }

        internal static bool TryGet(ModContext ctx, out bool enabled)
        {
            enabled = false;
            if (!Ready(ctx)) return false;
            try
            {
                if (ctx.Mod is IModHotToggle toggle)
                {
                    enabled = toggle.IsEnabled;
                    return true;
                }
                string key;
                // 一些模组在 Update 中直接读取总开关，并不订阅配置事件。
                return ctx.Config.TryGetEnableSwitch(out key, out enabled);
            }
            catch (Exception e)
            {
                SdkLog.Warn(ctx.ModId, "读取热开关失败: " + e.Message);
                return false;
            }
        }

        internal static bool TrySet(ModContext ctx, bool enabled)
        {
            if (!MainThread.IsMainThread || _changing || !Ready(ctx)) return false;
            _changing = true;
            try
            {
                bool current;
                if (!TryGet(ctx, out current)) return false;
                if (current == enabled) return true;
                if (ctx.Mod is IModHotToggle toggle)
                {
                    toggle.SetEnabled(enabled);
                    return toggle.IsEnabled == enabled;
                }

                string key;
                if (!ctx.Config.TryGetEnableSwitch(out key, out current) ||
                    !ctx.Config.TrySaveEnableSwitch(key, enabled)) return false;
                if (Ready(ctx)) ModHost.NotifyConfigChanged(ctx);
                return TryGet(ctx, out current) && current == enabled;
            }
            catch (Exception e)
            {
                SdkLog.Warn(ctx.ModId, "切换失败: " + e.Message);
                return false;
            }
            finally { _changing = false; }
        }
    }
}
