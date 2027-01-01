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
            changed |= config.SetDefault("enableStatsOverlay", PlayerBehaviorConfig.DefaultEnableStatsOverlayValue);
            changed |= config.SetDefault("statsHoldKey", PlayerBehaviorConfig.DefaultStatsHoldKeyName);
            changed |= config.SetDefault("rewriteEscMenu", PlayerBehaviorConfig.DefaultRewriteEscMenuValue);

            changed |= Apply(config);
            return changed;
        }

        public static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.Describe("enabled", D(
                "总开关：开启后在局内 Esc 菜单与长按快捷键面板中显示玩家行为统计（出牌记录与本局实时数据）。",
                "總開關：開啟後在局內 Esc 選單與長按快捷鍵面板中顯示玩家行為統計（出牌紀錄與本局即時數據）。",
                "Master switch: show player behavior stats (card play history and live match scoreboard) in the Esc menu and hold-key overlay.",
                "全体スイッチ：オンにすると対戦中の Esc メニューとキー長押しパネルにプレイヤー行動統計（カード履歴・試合データ）を表示します。"));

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

            changed |= config.Describe("enableStatsOverlay", D(
                "是否启用局内长按快捷键弹出「本局玩家数据」悬浮统计表（伤害、星币、转账、击倒怪物、被击倒、出牌数、累计步数）。",
                "是否啟用局內長按快捷鍵彈出「本局玩家數據」懸浮統計表（傷害、星幣、轉帳、擊倒怪物、被擊倒、出牌數、累計步數）。",
                "Enable the hold-key live match stats overlay (damage, gold earned, transfers, monster kills, knockdowns, cards played, steps walked).",
                "対戦中にキー長押しで「試合データ」オーバーレイ（ダメージ・獲得星コイン・送金・撃破数・ダウン回数・カード使用・累計歩数）を表示します。"));

            changed |= config.Describe("statsHoldKey", D(
                "长按呼出本局玩家数据面板的快捷键（默认 Tab，松开隐藏；填 None 可禁用快捷键，仍可在 Esc 面板查看）。",
                "長按呼出本局玩家數據面板的快捷鍵（預設 Tab，放開隱藏；填 None 可停用快捷鍵，仍可在 Esc 面板查看）。",
                "Hold key to show the live match stats overlay (default Tab, release to hide; set None to disable while keeping the Esc tab).",
                "試合データパネルを表示する長押しキー（既定 Tab、離すと非表示。None でキー無効、Esc パネルからは引き続き閲覧可能）。"));

            changed |= config.Describe("rewriteEscMenu", D(
                "是否重写局内 Esc 菜单为原生漫画风统一对局枢纽（默认关闭，改用原版 Esc + 侧边看板，可在 Esc 面板内一键切换；开启时保留全部原版按钮与静音功能，右侧整合本局数据与出牌记录预览）。",
                "是否重寫局內 Esc 選單為原生漫畫風統一對局樞紐（預設關閉，改用原版 Esc + 側邊看板，可在 Esc 面板內一鍵切換；開啟時保留全部原版按鈕與靜音功能，右側整合本局數據與出牌紀錄預覽）。",
                "Rewrite the in-battle Esc menu into a unified native-styled hub (off by default, keeping the classic Esc layout with a side-docked panel; toggleable inside the Esc menu).",
                "対戦中の Esc メニューをゲーム風の統合ハブに再設計するか（既定オフで従来 UI ＋サイドパネル表示、Esc パネル内からワンクリック切替可能）。"));

            var secHistory = D("出牌记录", "出牌紀錄", "Card History", "カード履歴");
            var secStats = D("对局统计与菜单", "對局統計與選單", "Stats Overlay & Esc Menu", "試合統計・Esc メニュー");
            config.DescribeMeta("enabled", ConfigFieldMeta.SectionOf(secHistory, order: 1));
            config.DescribeMeta("defaultIncludeSelf", ConfigFieldMeta.SectionOf(secHistory, order: 2));
            config.DescribeMeta("includeSkills", ConfigFieldMeta.SectionOf(secHistory, order: 3));
            config.DescribeMeta("newestFirst", ConfigFieldMeta.SectionOf(secHistory, order: 4));
            config.DescribeMeta("maxRecords", ConfigFieldMeta.Range(20, 1000, 20, secHistory, order: 5));

            config.DescribeMeta("enableStatsOverlay", ConfigFieldMeta.SectionOf(secStats, order: 10));
            config.DescribeMeta("statsHoldKey", ConfigFieldMeta.SectionOf(secStats, kindHint: ConfigFieldKindHint.KeyBinding, order: 11));
            config.DescribeMeta("rewriteEscMenu", ConfigFieldMeta.SectionOf(secStats, order: 12));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
