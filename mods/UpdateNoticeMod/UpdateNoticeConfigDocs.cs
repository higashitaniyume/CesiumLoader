using CesiumLoader.SDK.Configuration;

namespace UpdateNoticeMod
{
    /// <summary>config.json 里各字段的多语言说明（Toys 配置弹窗按界面语言展示，缺失回退简中）。</summary>
    internal static class UpdateNoticeConfigDocs
    {
        internal static bool Apply(ModConfig config)
        {
            if (config == null) return false;

            var changed = false;
            changed |= config.Describe("enabled", D(
                "总开关：关闭后本模组完全不介入，不读检查结果也不弹面板（改了立即生效）。",
                "總開關：關閉後本模組完全不介入，不讀檢查結果也不彈面板（改了立即生效）。",
                "Master switch: when off the mod does nothing — it neither reads the check result nor shows the panel (takes effect immediately).",
                "全体スイッチ：オフにすると本Modは一切介入せず、チェック結果の読み取りもパネル表示も行いません（即時反映）。"));

            changed |= config.Describe("autoShow", D(
                "自动提示：发现新版本时在左上角弹出提示条，5 秒后自动收回；点提示条打开详情面板。关闭后只在按快捷键时显示面板。",
                "自動提示：發現新版本時在左上角彈出提示條，5 秒後自動收回；點提示條開啟詳情面板。關閉後只在按快捷鍵時顯示面板。",
                "Auto notice: when a new version is found, a toast slides in at the top-left and retracts after 5 seconds; click it to open the details panel. When off, the panel only appears on the hotkey.",
                "自動通知：新しいバージョンが見つかると左上に通知が表示され、5 秒後に自動で引っ込みます。クリックで詳細パネルを開きます。オフにするとホットキーでのみパネルを表示します。"));

            changed |= config.Describe("showReleaseNotes", D(
                "显示更新说明：面板里显示发布清单里的 releaseNotes（一般留空）。关闭后只显示版本号和发布页地址。",
                "顯示更新說明：面板裡顯示發佈清單裡的 releaseNotes（通常留空）。關閉後只顯示版本號和發佈頁地址。",
                "Show release notes: display releaseNotes from the release manifest (usually empty). When off, only the version numbers and the release page are shown.",
                "リリースノートを表示：リリース情報の releaseNotes（通常は空）を表示します。オフにするとバージョンとリリースページのみ表示します。"));

            changed |= config.Describe("toggleKey", D(
                "打开/关闭提示面板的快捷键，默认 F8；填 None 关掉快捷键。名字以 Key 结尾，Toys 配置页会显示「按下按键」捕获控件。",
                "開啟/關閉提示面板的快捷鍵，預設 F8；填 None 關掉快捷鍵。名字以 Key 結尾，Toys 設定頁會顯示「按下按鍵」擷取控件。",
                "Hotkey that toggles the notice panel, default F8; set None to disable. The name ends with Key, so the Toys config page shows a press-a-key capture control.",
                "パネル表示を切り替えるホットキー（既定 F8、None で無効）。名前が Key で終わるため、Toys の設定画面ではキー入力のキャプチャになります。"));

            changed |= config.Describe("ignoredVersion", D(
                "被「忽略此版本」写进来的版本号。该版本不再自动弹面板；清空或换成别的版本号即可恢复提示。",
                "被「忽略此版本」寫進來的版本號。該版本不再自動彈面板；清空或換成別的版本號即可恢復提示。",
                "Version number recorded by the panel's \"ignore this version\" action. That version never auto-prompts again; clear it (or change it) to restore prompting.",
                "パネルの「このバージョンを無視」で記録されるバージョン。このバージョンは自動表示されなくなります。空にするか別の値にすると再び表示されます。"));

            changed |= config.SetDefault("testToast", false, D(
                "测试模式：打开后不用等真实更新，用一个假的新版本（当前版本末位 +1）演示左上角提示条；打开开关时立刻弹一次，开着时按快捷键可重播，点提示条可看详情面板。此时「忽略此版本」不会写配置。测完记得关掉。",
                "測試模式：開啟後不用等真實更新，用一個假的新版本（目前版本末位 +1）演示左上角提示條；開啟開關時立刻彈一次，開著時按快捷鍵可重播，點提示條可看詳情面板。此時「忽略此版本」不會寫設定。測完記得關掉。",
                "Test mode: shows the top-left toast with a fake new version (current version with the last number +1) without waiting for a real update. It pops once when switched on; while on, the hotkey replays it and clicking the toast opens the details panel. \"Ignore this version\" does not write the config in this mode. Turn it off when done.",
                "テストモード：実際の更新を待たずに、架空の新バージョン（現在のバージョンの末尾 +1）で左上の通知を表示します。オンにした時点で一度表示し、オンの間はホットキーで再表示、通知クリックで詳細パネルを開けます。このモードでは「このバージョンを無視」は設定に書き込みません。確認後はオフにしてください。"));

            var secNotice = D("更新提醒", "更新提醒", "Update Notice", "更新通知");
            var secDebug = D("测试与忽略", "測試與忽略", "Testing & Ignore", "テストと無視");
            config.DescribeMeta("enabled", ConfigFieldMeta.SectionOf(secNotice, order: 1));
            config.DescribeMeta("autoShow", ConfigFieldMeta.SectionOf(secNotice, order: 2));
            config.DescribeMeta("showReleaseNotes", ConfigFieldMeta.SectionOf(secNotice, order: 3));
            config.DescribeMeta("toggleKey", ConfigFieldMeta.SectionOf(secNotice, kindHint: ConfigFieldKindHint.KeyBinding, order: 4));
            config.DescribeMeta("ignoredVersion", ConfigFieldMeta.SectionOf(secDebug, order: 10));
            config.DescribeMeta("testToast", ConfigFieldMeta.SectionOf(secDebug, order: 11));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
        {
            return ConfigDoc.Of(zhHans, zhHant, en, ja);
        }
    }
}
