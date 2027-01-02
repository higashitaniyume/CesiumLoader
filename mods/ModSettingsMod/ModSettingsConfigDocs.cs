using CesiumLoader.SDK.Configuration;

namespace ModSettingsMod
{
    /// <summary>ModSettingsMod 默认配置、四语 _comments 与字段界面元数据。</summary>
    public static class ModSettingsConfigDocs
    {
        [ModConfigDefaults]
        public static bool Populate(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            var secBasic = D("基础控制", "基礎控制", "General", "基本設定");
            var secAppearance = D("外观与布局", "外觀與版面", "Appearance & Layout", "外観とレイアウト");

            changed |= config.SetDefault("enabled", true,
                D(
                    "总开关：开启后允许在游戏内打开模组设置中心；关闭后禁用快捷键、原生设置入口与呼出。",
                    "總開關：開啟後允許在遊戲內開啟模組設定中心；關閉後停用快捷鍵、原生設定入口與喚出。",
                    "Master switch: enables the in-game Mod Settings hub; when off, disables hotkey, native settings button, and opening.",
                    "全体スイッチ：オンにするとゲーム内の Mod 設定センターを利用できます。オフでホットキーと設定ボタンを無効化します。"),
                ConfigFieldMeta.SectionOf(secBasic, displayName: D("启用模组设置", "啟用模組設定", "Enable Mod Settings", "Mod 設定を有効化"), order: 0));

            changed |= config.SetDefault("toggleKey", "F7",
                D(
                    "PC 端随时呼出/收起模组设置界面的快捷键，默认 F7；填 None 禁用快捷键。",
                    "PC 端隨時喚出/收合模組設定介面的快捷鍵，預設 F7；填 None 停用快捷鍵。",
                    "Hotkey to toggle Mod Settings on PC (default F7; set None to disable).",
                    "PC で Mod 設定を開閉するホットキー（既定 F7、None で無効）。"),
                new ConfigFieldMeta
                {
                    Section = secBasic,
                    DisplayName = D("呼出快捷键", "喚出快捷鍵", "Toggle Hotkey", "開閉ホットキー"),
                    KindHint = ConfigFieldKindHint.KeyBinding,
                    Order = 1
                });

            changed |= config.SetDefault("injectNativeSettings", true,
                D(
                    "在游戏原生「设置」界面底栏注入「模组设置」入口按钮；关闭后仍可通过快捷键打开。",
                    "在遊戲原生「設定」介面底欄注入「模組設定」入口按鈕；關閉後仍可透過快捷鍵開啟。",
                    "Inject a \"Mod Settings\" entry button into the bottom bar of the game's native Settings window; when off, use the hotkey.",
                    "ゲームの標準「設定」画面下部バーに「Mod 設定」ボタンを追加します。オフ時はホットキーから開けます。"),
                ConfigFieldMeta.SectionOf(secBasic, displayName: D("原生设置入口", "原生設定入口", "Native Settings Button", "標準設定への入口"), order: 2));

            changed |= config.SetDefault("language", "auto",
                D(
                    "设置界面语言：auto 跟随游戏当前语言，或强制指定 zh-Hans / zh-Hant / en / ja。",
                    "設定介面語言：auto 跟隨遊戲目前語言，或強制指定 zh-Hans / zh-Hant / en / ja。",
                    "UI language: auto follows the current game language, or override with zh-Hans / zh-Hant / en / ja.",
                    "UI 言語：auto でゲーム言語に追従、または zh-Hans / zh-Hant / en / ja を指定します。"),
                ConfigFieldMeta.Select(
                    new[]
                    {
                        new ConfigChoice("auto", D("跟随游戏 (auto)", "跟隨遊戲 (auto)", "Auto (Game Language)", "自動 (ゲーム言語)")),
                        new ConfigChoice("zh-Hans", ConfigDoc.All("简体中文")),
                        new ConfigChoice("zh-Hant", ConfigDoc.All("繁體中文")),
                        new ConfigChoice("en", ConfigDoc.All("English")),
                        new ConfigChoice("ja", ConfigDoc.All("日本語"))
                    },
                    secBasic,
                    D("界面语言", "介面語言", "UI Language", "UI 言語"),
                    order: 3));

            changed |= config.SetDefault("theme", "light",
                D(
                    "设置面板配色主题：light（原版浅色）或 dark（星趴深色）。",
                    "設定面板配色主題：light（原版淺色）或 dark（星趴深色）。",
                    "Panel color theme: light (Native Light) or dark (Astral Dark).",
                    "パネルの配色テーマ：light（標準ライト）または dark（ダーク）。"),
                ConfigFieldMeta.Select(
                    new[]
                    {
                        new ConfigChoice("light", D("原版浅色", "原版淺色", "Native Light", "標準ライト")),
                        new ConfigChoice("dark", D("星趴深色", "星趴深色", "Astral Dark", "ダーク"))
                    },
                    secAppearance,
                    D("配色主题", "配色主題", "Color Theme", "テーマ"),
                    order: 10));

            changed |= config.SetDefault("opacity", 0.92f,
                D(
                    "普通模式下设置面板的不透明度（0.35–1.00），默认 0.92。",
                    "普通模式下設定面板的不透明度（0.35–1.00），預設 0.92。",
                    "Window opacity in normal mode (0.35–1.00, default 0.92).",
                    "通常モード時のウィンドウ不透明度（0.35～1.00、既定 0.92）。"),
                ConfigFieldMeta.Range(0.35, 1.0, 0.05, secAppearance,
                    D("普通模式不透明度", "普通模式不透明度", "Window Opacity", "通常モード不透明度"), order: 11));

            changed |= config.SetDefault("peekOpacity", 0.78f,
                D(
                    "透视/停靠模式下侧边面板的不透明度（0.30–1.00），方便边看局内 HUD 边调参，默认 0.78。",
                    "透視/停靠模式下側邊面板的不透明度（0.30–1.00），方便邊看局內 HUD 邊調參，預設 0.78。",
                    "Sidebar opacity in Peek/Dock mode (0.30–1.00, default 0.78) so you can watch HUD changes live.",
                    "透視/ドックモード時の不透明度（0.30～1.00、既定 0.78）。"),
                ConfigFieldMeta.Range(0.30, 1.0, 0.05, secAppearance,
                    D("透视模式不透明度", "透視模式不透明度", "Peek Mode Opacity", "透視モード不透明度"), order: 12));

            changed |= config.SetDefault("fontScale", 1.0f,
                D(
                    "面板文字与控件整体缩放倍率（0.85–1.50），默认 1.0。",
                    "面板文字與控制項整體縮放倍率（0.85–1.50），預設 1.0。",
                    "UI font & control scale (0.85–1.50, default 1.0).",
                    "文字とコントロールの表示倍率（0.85～1.50、既定 1.0）。"),
                ConfigFieldMeta.Range(0.85, 1.50, 0.05, secAppearance,
                    D("界面缩放", "介面縮放", "UI Scale", "UI 倍率"), order: 13));

            changed |= config.SetDefault("peekSide", "right",
                D(
                    "透视/停靠模式下面板默认停靠在屏幕哪一侧：left 或 right。",
                    "透視/停靠模式下面板預設停靠在螢幕哪一側：left 或 right。",
                    "Default dock side in Peek mode: left or right.",
                    "透視モード時のドック位置：left（左）または right（右）。"),
                ConfigFieldMeta.Select(
                    new[]
                    {
                        new ConfigChoice("left", D("靠左", "靠左", "Left", "左")),
                        new ConfigChoice("right", D("靠右", "靠右", "Right", "右"))
                    },
                    secAppearance,
                    D("透视停靠方向", "透視停靠方向", "Peek Dock Side", "透視ドック側"),
                    order: 14));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
