using System;

namespace PlayerBehaviorMod
{
    /// <summary>玩家行为统计模组配置（纯托管对象，支持离线单测与热重载）。</summary>
    internal sealed class PlayerBehaviorConfig
    {
        public const int MinRecordsLimit = 20;
        public const int MaxRecordsLimit = 1000;

        public const bool DefaultEnabled = true;
        public const bool DefaultIncludeSelfValue = false;
        public const bool DefaultIncludeSkillsValue = false;
        public const bool DefaultNewestFirstValue = true;
        public const int DefaultMaxRecordsValue = 200;
        public const bool DefaultEnableStatsOverlayValue = true;
        public const string DefaultStatsHoldKeyName = "Tab";
        public const bool DefaultRewriteEscMenuValue = false;

        public bool Enabled { get; set; } = DefaultEnabled;
        public bool DefaultIncludeSelf { get; set; } = DefaultIncludeSelfValue;
        public bool IncludeSkills { get; set; } = DefaultIncludeSkillsValue;
        public bool NewestFirst { get; set; } = DefaultNewestFirstValue;
        public int MaxRecords { get; set; } = DefaultMaxRecordsValue;
        public bool EnableStatsOverlay { get; set; } = DefaultEnableStatsOverlayValue;
        public string StatsHoldKeyName { get; set; } = DefaultStatsHoldKeyName;
        public bool RewriteEscMenu { get; set; } = DefaultRewriteEscMenuValue;

        public static int ClampMaxRecords(int value)
        {
            if (value < MinRecordsLimit) return MinRecordsLimit;
            if (value > MaxRecordsLimit) return MaxRecordsLimit;
            return value;
        }

        public static string NormalizeKeyName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DefaultStatsHoldKeyName;
            return raw.Trim();
        }
    }
}
