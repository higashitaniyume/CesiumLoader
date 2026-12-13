using CesiumLoader.SDK.Configuration;

namespace PlayerBehaviorMod
{
    /// <summary>PlayerBehaviorMod 配置默认值与四语说明。</summary>
    public static class PlayerBehaviorConfigDocs
    {
        [ModConfigDefaults]
        public static bool Populate(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.SetDefault("enabled", PlayerBehaviorConfig.DefaultEnabled);
            changed |= config.SetDefault("defaultIncludeSelf", PlayerBehaviorConfig.DefaultIncludeSelfValue);
            changed |= config.SetDefault("includeSkills", PlayerBehaviorConfig.DefaultIncludeSkillsValue);
            changed |= config.SetDefault("newestFirst", PlayerBehaviorConfig.DefaultNewestFirstValue);
            changed |= config.SetDefault("maxRecords", PlayerBehaviorConfig.DefaultMaxRecordsValue);

            changed |= Apply(config);
            return changed;
        }

        public static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.Describe("enabled", D(
                "总开关：开启后在局内 Esc 菜单中显示玩家行为统计面板（出牌记录等）。",
                "總開關：開啟後在局內 Esc 選單中顯示玩家行為統計面板（出牌紀錄等）。",
                "Master switch: show the player behavior stats panel (card play history, etc.) in the in-battle Esc menu.",
                "全体スイッチ：オンにすると対戦中の Esc メニューにプレイヤー行動統計パネル（カード使用履歴など）を表示します。"));

            changed |= config.Describe("defaultIncludeSelf", D(
                "打开出牌记录时默认是否包含自己的出牌（关闭时默认“仅他人”，面板内可随时切换）。",
                "開啟出牌紀錄時預設是否包含自己的出牌（關閉時預設「僅他人」，面板內可隨時切換）。",
                "Include your own plays by default when opening card history (when off, defaults to Others Only; toggleable in the panel).",
                "カード使用履歴を開いた際に自分のプレイも既定で含めるか（オフ時は既定で「他プレイヤーのみ」、パネル内で切替可能）。"));

            changed |= config.Describe("includeSkills", D(
                "是否将角色主动技能释放也记录到出牌记录列表中（默认关闭）。",
                "是否將角色主動技能施放也記錄到出牌紀錄清單中（預設關閉）。",
                "Also record active character skill casts in the card play history list (off by default).",
                "キャラクターのアクティブスキル発動もカード使用履歴に記録します（既定オフ）。"));

            changed |= config.Describe("newestFirst", D(
                "出牌记录默认按最新出牌排在最前（面板内可随时切换排序）。",
                "出牌紀錄預設按最新出牌排在最前（面板內可隨時切換排序）。",
                "Show the newest card plays at the top by default (toggleable inside the panel).",
                "最新のカード使用を先頭に表示します（パネル内で並び順を切替可能）。"));

            changed |= config.Describe("maxRecords", D(
                "单局最多保留的出牌记录条数，范围 20–1000，默认 200。",
                "單局最多保留的出牌紀錄條數，範圍 20–1000，預設 200。",
                "Maximum number of card play records retained per match (20–1000, default 200).",
                "1試合あたりに保持するカード使用履歴の上限件数（20～1000、既定 200）。"));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
