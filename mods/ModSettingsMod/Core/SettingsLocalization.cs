using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Configuration;

namespace ModSettingsMod.Core
{
    /// <summary>
    /// ModSettingsMod 界面四语文案表（zh-Hans / zh-Hant / en / ja）。
    /// 纯托管无 Unity 依赖，可直接在离线单测中校验。
    /// </summary>
    public sealed class SettingsLocalization
    {
        private static readonly Dictionary<string, string[]> Table =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            // { key, [zh-Hans, zh-Hant, en, ja] }
            { "title", new[] { "模组设置", "模組設定", "Mod Settings", "Mod 設定" } },
            { "subtitle", new[] { "实时生效 · 热重载配置中心", "即時生效 · 熱重載設定中心", "Live Hot-Reload Config Center", "リアルタイム反映・設定センター" } },
            { "native_entry", new[] { "模组设置", "模組設定", "Mod Settings", "Mod 設定" } },
            { "search_mods", new[] { "搜索模组…", "搜尋模組…", "Search mods...", "Mod を検索..." } },
            { "search_fields", new[] { "筛选配置项…", "篩選設定項…", "Filter fields...", "項目を絞り込み..." } },
            { "theme_dark", new[] { "星趴深色", "星趴深色", "Astral Dark", "ダーク" } },
            { "theme_light", new[] { "原版浅色", "原版淺色", "Native Light", "標準ライト" } },
            { "peek_enter", new[] { "透视停靠", "透視停靠", "Peek Dock", "透視ドック" } },
            { "peek_exit", new[] { "返回双栏", "返回雙欄", "Full View", "通常表示" } },
            { "back_list", new[] { "‹ 模组", "‹ 模組", "‹ Mods", "‹ 一覧" } },
            { "undo", new[] { "撤销修改", "復原修改", "Undo", "元に戻す" } },
            { "reset_defaults", new[] { "恢复默认", "恢復預設", "Defaults", "初期化" } },
            { "reload_disk", new[] { "重读磁盘", "重讀磁碟", "Reload", "再読込" } },
            { "reset_field", new[] { "默认", "預設", "Reset", "既定" } },
            { "unconfigured_group", new[] { "无配置 / 状态异常模组", "無設定 / 狀態異常模組", "No Config / Inactive Mods", "設定なし / 異常 Mod" } },
            { "section_general", new[] { "常规设置", "一般設定", "General", "一般設定" } },
            { "badge_restart", new[] { "需重启", "需重啟", "Restart", "要再起動" } },
            { "badge_readonly", new[] { "只读", "只讀", "Read-only", "読取専用" } },
            { "badge_modified", new[] { "已改", "已改", "Edited", "変更済" } },
            { "legacy_notice", new[] { "此模组未订阅热重载事件，修改将保存至文件，部分选项可能需重启生效。", "此模組未訂閱熱重載事件，修改將儲存至檔案，部分選項可能需重啟生效。", "This mod has no live-reload listener; edits are saved and may require restart.", "この Mod は動的再読込に未対応のため、一部変更は再起動後に反映されます。" } },
            { "no_mods", new[] { "暂无可配置的已加载模组。", "暫無可設定的已載入模組。", "No configurable loaded mods found.", "設定可能な読み込み済み Mod がありません。" } },
            { "no_fields_match", new[] { "没有匹配的配置项。", "沒有符合的設定項。", "No matching fields.", "一致する項目がありません。" } },
            { "on", new[] { "开", "開", "ON", "ON" } },
            { "off", new[] { "关", "關", "OFF", "OFF" } },
            { "apply", new[] { "应用", "套用", "Apply", "適用" } },
            { "cancel", new[] { "取消", "取消", "Cancel", "キャンセル" } },
            { "edit", new[] { "编辑", "編輯", "Edit", "編集" } },
            { "clear", new[] { "清空", "清空", "Clear", "クリア" } },
            { "complex_array", new[] { "数组（{0} 项）", "陣列（{0} 項）", "Array ({0} items)", "配列（{0} 件）" } },
            { "complex_object", new[] { "对象（{0} 键）", "物件（{0} 鍵）", "Object ({0} keys)", "オブジェクト（{0} キー）" } },
            { "complex_null", new[] { "空值 (null)", "空值 (null)", "null", "null" } },
            { "complex_expand", new[] { "展开 JSON", "展開 JSON", "View JSON", "JSON 表示" } },
            { "complex_collapse", new[] { "收起 JSON", "收合 JSON", "Hide JSON", "JSON 閉じる" } },
            { "complex_hint", new[] { "请在 AstralParty.Toys 中编辑此复杂项", "請在 AstralParty.Toys 中編輯此複雜項", "Edit this complex value in AstralParty.Toys", "複雑な項目は AstralParty.Toys で編集してください" } },
            { "key_capture_title", new[] { "按下新的快捷键", "按下新的快捷鍵", "Press a new hotkey", "新しいホットキーを押してください" } },
            { "key_capture_hint", new[] { "支持键盘按键与鼠标侧键（Mouse3–6）· Esc 取消 · Backspace / Delete 清空为 None", "支援鍵盤按鍵與滑鼠側鍵（Mouse3–6）· Esc 取消 · Backspace / Delete 清空為 None", "Supports keyboard & side mouse buttons (Mouse3–6) · Esc cancel · Backspace/Delete clear to None", "キーボード・マウス側ボタン対応 · Esc キャンセル · Backspace/Delete で None" } },
            { "key_android_hint", new[] { "点选预设按键或清空（屏幕虚拟按键请在悬浮窗「按键」页放置）", "點選預設按鍵或清空（螢幕虛擬按鍵請在懸浮窗「按鍵」頁放置）", "Pick a preset key or clear (place on-screen keys via Overlay)", "プリセットキーを選択またはクリア" } },
            { "key_conflict", new[] { "按键 {0} 已被占用：{1}", "按鍵 {0} 已被佔用：{1}", "Key {0} is also used by: {1}", "キー {0} は既に使用中: {1}" } },
            { "status_applied_saved", new[] { "{0} 已实时生效并保存", "{0} 已即時生效並儲存", "{0} applied & saved", "{0} を反映・保存しました" } },
            { "status_applied_pending", new[] { "{0} = {1}（已实时生效）", "{0} = {1}（已即時生效）", "{0} = {1} (live preview)", "{0} = {1}（即時反映）" } },
            { "status_applied_memory", new[] { "{0} 已在本局生效（配置文件只读，未落盘）", "{0} 已在本局生效（設定檔只讀，未寫入磁碟）", "{0} applied in memory only (config file is read-only)", "{0} はメモリのみ反映（読取専用のため未保存）" } },
            { "status_undone", new[] { "已撤销本次会话对 {0} 的修改", "已復原本次會話對 {0} 的修改", "Reverted session edits for {0}", "{0} の変更を元に戻しました" } },
            { "status_reset_all", new[] { "已将 {0} 恢复为默认值", "已將 {0} 恢復為預設值", "Restored defaults for {0}", "{0} を既定値に戻しました" } },
            { "status_reset_one", new[] { "已将 {0} 恢复为默认值", "已將 {0} 恢復為預設值", "Restored default for {0}", "{0} を既定値に戻しました" } },
            { "status_reloaded", new[] { "已从磁盘重新加载 {0} 的配置", "已從磁碟重新載入 {0} 的設定", "Reloaded {0} from disk", "{0} をディスクから再読込しました" } },
            { "status_reload_failed", new[] { "磁盘配置文件不存在或格式有误，保留当前内存值", "磁碟設定檔不存在或格式有誤，保留目前記憶體值", "Disk config missing or invalid; kept current values", "設定ファイルが見つからないか不正なため現在の値を維持" } },
            { "status_invalid_number", new[] { "请输入有效数字", "請輸入有效數字", "Enter a valid number", "有効な数値を入力してください" } },
            { "mod_state_running", new[] { "运行中", "運行中", "Running", "稼働中" } },
            { "mod_state_failed", new[] { "异常", "異常", "Failed", "エラー" } },
            { "mod_state_loading", new[] { "加载中", "載入中", "Loading", "読込中" } },
            { "mod_state_stopped", new[] { "已停止", "已停止", "Stopped", "停止" } },
            { "mod_field_count", new[] { "{0} 项配置", "{0} 項設定", "{0} fields", "{0} 項目" } },
            { "mod_no_fields_status", new[] { "无 config.json", "無 config.json", "No config.json", "config.json なし" } },
            { "version_label", new[] { "版本 {0}", "版本 {0}", "v{0}", "v{0}" } },
            { "author_label", new[] { "作者：{0}", "作者：{0}", "Author: {0}", "作者: {0}" } },
            { "mod_disabled_note", new[] { "当前总开关已关闭", "目前總開關已關閉", "Master switch OFF", "全体スイッチ OFF" } }
        };

        public SettingsLocalization(string language = ConfigDoc.SimplifiedChinese)
        {
            Language = ConfigDoc.NormalizeLanguage(language);
        }

        public string Language { get; }

        public string Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return string.Empty;
            if (!Table.TryGetValue(key, out string[] row) || row == null || row.Length < 4)
                return key;

            int idx = 0;
            if (Language == ConfigDoc.TraditionalChinese) idx = 1;
            else if (Language == ConfigDoc.English) idx = 2;
            else if (Language == ConfigDoc.Japanese) idx = 3;

            string val = row[idx];
            return string.IsNullOrEmpty(val) ? row[0] : val;
        }

        public string Format(string key, params object[] args)
        {
            string pattern = Get(key);
            try { return string.Format(pattern, args); }
            catch { return pattern; }
        }
    }
}
