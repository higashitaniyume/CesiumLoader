using System;
using CesiumLoader.SDK.Configuration;

namespace PinnedRelicsMod
{
    internal sealed class Settings
    {
        internal readonly bool Enabled, GrayInactive;
        internal readonly float Size, Gap, X, Y;
        internal readonly RelicIcon[] Selection;
        internal readonly string[] UnknownNames;

        private Settings(bool enabled, bool grayInactive, float size, float gap, float x, float y, string names)
        {
            Enabled = enabled; GrayInactive = grayInactive; Size = size; Gap = gap; X = x; Y = y;
            Selection = RelicCatalog.Select(names, out var unknown);
            UnknownNames = unknown;
        }

        internal static Settings Load(ModConfig config)
        {
            return new Settings(config.GetBool("enabled", true), config.GetBool("grayInactive", true),
                Read(config, "iconSize", 28, 16, 64), Read(config, "iconGap", 3, 0, 20),
                Read(config, "offsetX", 0, -300, 300), Read(config, "offsetY", -1, -100, 200),
                config.GetString("pinnedRelicNames", RelicCatalog.DefaultNames));
        }

        private static float Read(ModConfig config, string key, double fallback, double min, double max)
        {
            double value = config.GetDouble(key, fallback);
            return (float)(double.IsNaN(value) || double.IsInfinity(value)
                ? fallback : Math.Max(min, Math.Min(max, value)));
        }

        internal static void Defaults(ModConfig config)
        {
            // 1.2.0 shipped PascalCase keys; carry the user's values over instead of resetting them.
            MigrateBool(config, "enabled", "Enabled", true);
            MigrateNumber(config, "iconSize", "IconSize", 28);
            MigrateNumber(config, "iconGap", "IconGap", 3);
            MigrateNumber(config, "offsetX", "OffsetX", 0);
            MigrateNumber(config, "offsetY", "OffsetY", -1);
            MigrateString(config, "pinnedRelicNames", "PinnedRelicNames", RelicCatalog.DefaultNames);

            config.Describe("pinnedRelicNames", ConfigDoc.Of(
                "置顶筹码中文名，按输入顺序显示，用逗号、顿号、分号或换行分隔。追加名字可新增，删掉名字可取消；留空全部不显示。仅显示玩家已持有的筹码。完整名称见随包《支持的筹码.md》。",
                "置頂籌碼中文名，依輸入順序顯示，以逗號、頓號、分號或換行分隔。可新增、刪除；留空不顯示。僅顯示已持有的籌碼。",
                "Pinned relic Chinese names in display order, separated by commas, semicolons or newlines. Empty hides all. Only owned relics appear. See the supported names file.",
                "中国語のチップ名を表示順に入力し、カンマや改行で区切ります。空欄で非表示。所持中のみ表示。"));
            config.Describe("enabled", ConfigDoc.Of("总开关。仅在玩家持有指定筹码时显示图标。",
                "總開關。僅在玩家持有指定籌碼時顯示圖示。", "Show icons only for selected relics currently owned.", "対象チップを所持している間だけアイコンを表示。"));
            config.SetDefault("grayInactive", true);
            config.Describe("grayInactive", ConfigDoc.Of(
                "条件型筹码未生效时显示为灰色，生效时显示原色。例如美工刀在不满血时、肾上腺素和磨刀石在生命值高于一半时、星币锤在星币不超过 20 时、安全气囊在充能不足 6 层时变灰。无条件筹码始终原色。",
                "條件型籌碼未生效時顯示為灰色，生效時顯示原色。無條件籌碼始終原色。",
                "Grey out conditional relics while their condition is not met (e.g. knives below full HP, Adrenaline/Whetstone above half HP). Unconditional relics keep their colours.",
                "条件付きチップが未発動の間はグレー表示、発動中は元の色で表示します。"));
            config.Describe("iconSize", ConfigDoc.Of("图标边长，默认 28，范围 16～64；一行空间不足时自动缩小。",
                "圖示邊長，預設 28，範圍 16～64；一行空間不足時自動縮小。", "Icon size, 16–64 (default 28). Shrinks to keep all icons on one row.", "アイコンサイズ（16～64、既定 28）。一列に収まるよう自動縮小。"));
            config.Describe("iconGap", ConfigDoc.Of("图标间距，默认 3，范围 0～20。",
                "圖示間距，預設 3，範圍 0～20。", "Spacing between icons, 0–20.", "アイコン間隔（0～20）。"));
            config.Describe("offsetX", ConfigDoc.Of("相对头像右侧（昵称条上方左起点）的水平偏移，正数向右。",
                "相對頭像右側（暱稱條上方左起點）的水平偏移，正數向右。", "Horizontal offset from the right edge of the avatar above the name bar; positive moves right.", "名前バー上方のアイコン右端基準の横位置。正数は右。"));
            config.Describe("offsetY", ConfigDoc.Of("相对昵称条上缘的垂直偏移，默认 -1，正数向下。",
                "相對暱稱條上緣的垂直偏移，預設 -1，正數向下。", "Vertical offset relative to the top edge of the name bar (default -1); positive moves down.", "名前バー上端からの縦位置（既定 -1）。正数は下。"));
            config.Save();
        }

        private static void MigrateBool(ModConfig config, string key, string legacy, bool fallback)
        {
            if (config.Has(key)) { config.Remove(legacy); return; }
            config.Set(key, config.GetBool(legacy, fallback));
            config.Remove(legacy);
        }

        private static void MigrateNumber(ModConfig config, string key, string legacy, int fallback)
        {
            if (config.Has(key)) { config.Remove(legacy); return; }
            double value = config.GetDouble(legacy, fallback);
            if (double.IsNaN(value) || double.IsInfinity(value)) value = fallback;
            config.Set(key, (int)Math.Max(-1000000, Math.Min(1000000, value)));
            config.Remove(legacy);
        }

        private static void MigrateString(ModConfig config, string key, string legacy, string fallback)
        {
            if (config.Has(key)) { config.Remove(legacy); return; }
            config.Set(key, config.GetString(legacy, fallback));
            config.Remove(legacy);
        }
    }
}
