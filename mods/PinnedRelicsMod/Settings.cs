using System;
using CesiumLoader.SDK.Configuration;

namespace PinnedRelicsMod
{
    internal sealed class Settings
    {
        internal readonly bool Enabled, GrayInactive;
        internal readonly int Position;
        internal readonly float Size, Gap, X, Y;
        internal readonly RelicIcon[] Selection;
        internal readonly string[] UnknownNames;

        private Settings(bool enabled, bool grayInactive, int position, float size, float gap, float x, float y, string names)
        {
            Enabled = enabled; GrayInactive = grayInactive; Position = position; Size = size; Gap = gap; X = x; Y = y;
            Selection = RelicCatalog.Select(names, out var unknown);
            UnknownNames = unknown;
        }

        internal static Settings Load(ModConfig config)
        {
            return new Settings(config.GetBool("enabled", true), config.GetBool("grayInactive", true),
                RelicRowLayout.ParsePosition(config.GetDouble("position", RelicRowLayout.DefaultPosition), RelicRowLayout.DefaultPosition),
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
            config.SetDefault("position", RelicRowLayout.DefaultPosition);
            config.Describe("position", ConfigDoc.Of(
                "置顶筹码显示位置（1=名字上方-上层，2=名字上方-贴昵称，3=名字下方-贴星币，4=名字下方-下层；默认 2；与手牌/CD 同号时筹码避让到外层 1/4，手牌/CD 优先占内层 2/3；1 与上一名玩家的 3 重叠，4 与下一名玩家的 2 重叠）。",
                "置頂籌碼顯示位置（1=名字上方-上層，2=名字上方-貼暱稱，3=名字下方-貼星幣，4=名字下方-下層；預設 2；與手牌/CD 同號時籌碼避讓到外層 1/4，手牌/CD 優先佔內層 2/3；1 與上一位玩家的 3 重疊，4 與下一位玩家的 2 重疊）。",
                "Row position for pinned relics (1=Above name (outer), 2=Above name (near nickname), 3=Below name (under coin bar), 4=Below name (outer); default 2. When colliding with hand/CD chips on the same slot, relics shift to outer rows 1/4 and chips keep inner rows 2/3).",
                "固定チップの表示行位置（1=名前の上・外側，2=名前の上・名前寄り，3=名前の下・コインバー直下，4=名前の下・外側；既定 2。手札・CDと同番号の場合はチップが外側 1/4 に退避し、手札・CDが内側 2/3 を優先します）。"));
            config.Describe("iconSize", ConfigDoc.Of("图标边长，默认 28，范围 16～64；一行空间不足或与手牌/CD 同侧共用上下行时自动缩小至不重叠。",
                "圖示邊長，預設 28，範圍 16～64；一行空間不足或與手牌/CD 同側共用上下行時自動縮小至不重疊。", "Icon size, 16–64 (default 28). Shrinks to keep all icons on one row and capped to 28 when sharing a side with hand/CD chips.", "アイコンサイズ（16～64、既定 28）。一列に収まるよう自動縮小し、手札・CDと同じ側を共有する時は 28 以下に制限。"));
            config.Describe("iconGap", ConfigDoc.Of("图标间距，默认 3，范围 0～20。",
                "圖示間距，預設 3，範圍 0～20。", "Spacing between icons, 0–20.", "アイコン間隔（0～20）。"));
            config.Describe("offsetX", ConfigDoc.Of("相对头像右侧（左起点）的水平偏移，正数向右。",
                "相對頭像右側（左起點）的水平偏移，正數向右。", "Horizontal offset from the right edge of the avatar; positive moves right.", "アイコン右端基準の横位置。正数は右。"));
            config.Describe("offsetY", ConfigDoc.Of("相对所选行基准位置的垂直偏移，默认 -1，正数向下。",
                "相對所選行基準位置的垂直偏移，預設 -1，正數向下。", "Vertical offset relative to the selected row anchor (default -1); positive moves down.", "選択した行の基準位置からの縦位置（既定 -1）。正数は下。"));

            var secBasic = ConfigDoc.Of("置顶与外观", "置頂與外觀", "Pinned Relics & Layout", "固定チップと配置");
            config.DescribeMeta("enabled", ConfigFieldMeta.SectionOf(secBasic, order: 1));
            config.DescribeMeta("grayInactive", ConfigFieldMeta.SectionOf(secBasic, order: 2));
            config.DescribeMeta("pinnedRelicNames", ConfigFieldMeta.SectionOf(secBasic, order: 3));
            config.DescribeMeta("position", ConfigFieldMeta.Select(
                new[]
                {
                    new ConfigChoice("1", ConfigDoc.Of("1: 名字上方-上层", "1: 名字上方-上層", "1: Above name (outer)", "1: 名前の上・外側")),
                    new ConfigChoice("2", ConfigDoc.Of("2: 名字上方-贴昵称", "2: 名字上方-貼暱稱", "2: Above name (near)", "2: 名前の上・内側")),
                    new ConfigChoice("3", ConfigDoc.Of("3: 名字下方-贴星币", "3: 名字下方-貼星幣", "3: Below name (near)", "3: 名前の下・内側")),
                    new ConfigChoice("4", ConfigDoc.Of("4: 名字下方-下层", "4: 名字下方-下層", "4: Below name (outer)", "4: 名前の下・外側"))
                }, secBasic, order: 4));
            config.DescribeMeta("iconSize", ConfigFieldMeta.Range(16, 64, 2, secBasic, order: 5));
            config.DescribeMeta("iconGap", ConfigFieldMeta.Range(0, 20, 1, secBasic, order: 6));
            config.DescribeMeta("offsetX", ConfigFieldMeta.Range(-300, 300, 10, secBasic, order: 7));
            config.DescribeMeta("offsetY", ConfigFieldMeta.Range(-100, 200, 5, secBasic, order: 8));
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
