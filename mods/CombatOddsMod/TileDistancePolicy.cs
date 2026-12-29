using System;

namespace CombatOddsMod
{
    /// <summary>
    /// 棋盘常显地块距离的纯逻辑策略（零 Unity / 游戏运行态依赖，供离线单测验证）。
    /// 测距算法本体始终由游戏原生 <c>LandManager.GetMinimumStepsFromSelf()</c> 提供。
    /// </summary>
    internal static class TileDistancePolicy
    {
        public const string DefaultToggleKey = "F6";
        public const string DisabledKeyName = "None";
        public const string NativePackageName = "MapDistanceTips";
        public const string NativeStepNumUrl = "ui://vy04t6m0l38o2";

        /// <summary>
        /// 规范化配置中的热键名称。缺失（null）回退到默认 <c>F6</c>；
        /// 显式空串或 <c>None</c> 表示禁用热键；支持常用别名。
        /// </summary>
        public static string NormalizeToggleKey(string raw)
        {
            if (raw == null) return DefaultToggleKey;
            string trimmed = raw.Trim();
            if (trimmed.Length == 0 || string.Equals(trimmed, DisabledKeyName, StringComparison.OrdinalIgnoreCase))
                return DisabledKeyName;
            if (trimmed == "`" || trimmed == "~" || trimmed == "·")
                return "BackQuote";
            if (string.Equals(trimmed, "Esc", StringComparison.OrdinalIgnoreCase))
                return "Escape";
            if (trimmed == "空格")
                return "Space";
            return trimmed;
        }

        /// <summary>
        /// 顺序无关的地块状态指纹混洗，用于低频探测 <c>UnitLand.Disable</c> 是否发生动态变化。
        /// </summary>
        public static ulong MixLandState(int landId, bool disabled)
        {
            ulong x = ((ulong)(uint)landId << 1) | (disabled ? 1UL : 0UL);
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        /// <summary>判断缓存的距离结果是否需要重新调用原生 <c>GetMinimumStepsFromSelf()</c>。</summary>
        public static bool NeedsRecompute(
            bool hasCache,
            object cachedDictRef,
            int cachedCount,
            int cachedSelfLandId,
            ulong cachedDisableHash,
            bool cachedNativeView,
            object dictRef,
            int count,
            int selfLandId,
            ulong disableHash,
            bool useNativeView)
        {
            if (!hasCache) return true;
            if (!ReferenceEquals(cachedDictRef, dictRef)) return true;
            if (cachedCount != count) return true;
            if (cachedSelfLandId != selfLandId) return true;
            if (cachedDisableHash != disableHash) return true;
            if (cachedNativeView != useNativeView) return true;
            return false;
        }

        /// <summary>默认隐藏自己脚下格（距离 0），避免数字压住角色模型。</summary>
        public static bool ShouldDisplayStep(int landId, int selfLandId, int steps, bool hideZeroOnSelf = true)
        {
            if (hideZeroOnSelf && landId == selfLandId && steps == 0) return false;
            return true;
        }

        /// <summary>与原版 <c>MapDistanceTipsWindow</c> 一致：不可达（-1）显示破折号。</summary>
        public static string FormatStepText(int steps)
        {
            return steps >= 0 ? steps.ToString() : "—";
        }

        /// <summary>与原版一致的视口裁剪判定。</summary>
        public static bool IsWithinViewport(float screenX, float screenY, float screenZ, float screenWidth, float screenHeight)
        {
            return screenZ > 0f &&
                   screenX >= 0f && screenX <= screenWidth &&
                   screenY >= 0f && screenY <= screenHeight;
        }

        /// <summary>当原版 <c>MapDistanceTipsWindow</c> 正在展示（放大镜/选点）时自动避让。</summary>
        public static bool ShouldYieldToNative(bool nativeWindowShowing, bool nativeStepVisible)
        {
            return nativeWindowShowing && nativeStepVisible;
        }

        /// <summary>热键翻转后的目标开关状态。</summary>
        public static bool NextToggleState(bool current) => !current;

        /// <summary>热键切换后的简短提示文本。</summary>
        public static string ToggleNoticeText(bool enabled)
        {
            return enabled ? "地块距离常显：开" : "地块距离常显：关";
        }
    }
}
