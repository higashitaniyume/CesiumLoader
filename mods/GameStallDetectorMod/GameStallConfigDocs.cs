using CesiumLoader.SDK.Configuration;

namespace GameStallDetectorMod
{
    /// <summary>GameStallDetectorMod 配置默认值与四语说明。</summary>
    public static class GameStallConfigDocs
    {
        public const bool DefaultEnabled = true;
        public const int DefaultPollIntervalMs = 500;
        public const int DefaultPushQueueStallSeconds = 5;
        public const int DefaultPendingRpcTimeoutSeconds = 18;
        public const int DefaultMatchSilenceSeconds = 25;
        public const int DefaultSelfTurnZombieSeconds = 12;
        public const int DefaultAlertCooldownSeconds = 30;
        public const int DefaultMaxRecentEvents = 100;
        public const bool DefaultCaptureUnityExceptions = true;
        public const bool DefaultCaptureUnityAllLogs = true;
        public const bool DefaultNotifyInGame = true;
        public const string DefaultDumpKey = "F9";

        [ModConfigDefaults]
        public static bool Populate(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.SetDefault("enabled", DefaultEnabled);
            changed |= config.SetDefault("pollIntervalMs", DefaultPollIntervalMs);
            changed |= config.SetDefault("pushQueueStallSeconds", DefaultPushQueueStallSeconds);
            changed |= config.SetDefault("pendingRpcTimeoutSeconds", DefaultPendingRpcTimeoutSeconds);
            changed |= config.SetDefault("matchSilenceSeconds", DefaultMatchSilenceSeconds);
            changed |= config.SetDefault("selfTurnZombieSeconds", DefaultSelfTurnZombieSeconds);
            changed |= config.SetDefault("alertCooldownSeconds", DefaultAlertCooldownSeconds);
            changed |= config.SetDefault("maxRecentEvents", DefaultMaxRecentEvents);
            changed |= config.SetDefault("captureUnityExceptions", DefaultCaptureUnityExceptions);
            changed |= config.SetDefault("captureUnityAllLogs", DefaultCaptureUnityAllLogs);
            changed |= config.SetDefault("notifyInGame", DefaultNotifyInGame);
            changed |= config.SetDefault("dumpKey", DefaultDumpKey);

            changed |= Apply(config);
            return changed;
        }

        public static bool Apply(ModConfig config)
        {
            if (config == null) return false;
            bool changed = false;

            changed |= config.Describe("enabled", D(
                "是否启用游戏层软卡死监测。关闭后停止自动轮询与手动热键。",
                "是否啟用遊戲層軟卡死監測。關閉後停止自動輪詢與手動熱鍵。",
                "Enable game-layer soft-stall detection. Disabling stops polling and manual hotkeys.",
                "ゲーム層のソフトフリーズ監視を有効にします。無効にすると自動監視とホットキーを停止します。"));

            changed |= config.Describe("pollIntervalMs", D(
                "状态探测轮询间隔（毫秒，范围 200–5000，默认 500）。使用真实时间计时，不受变速倍率影响。",
                "狀態探測輪詢間隔（毫秒，範圍 200–5000，預設 500）。使用真實時間計時，不受變速倍率影響。",
                "Polling interval in real milliseconds (200–5000, default 500), unaffected by timeScale.",
                "状態監視のポーリング間隔（ミリ秒、200–5000、既定 500）。倍速の影響を受けない実時間で計測します。"));

            changed |= config.Describe("pushQueueStallSeconds", D(
                "RPC 推送队列队首停留超过该秒数视为阻塞（范围 3–120，默认 5）。",
                "RPC 推送佇列隊首停留超過該秒數視為阻塞（範圍 3–120，預設 5）。",
                "Seconds the RPC push queue head may stay unchanged before flagging a stall (3–120, default 5).",
                "RPC プッシュキュー先頭が変化しない場合に詰まりと判定する秒数（3–120、既定 5）。"));

            changed |= config.Describe("pendingRpcTimeoutSeconds", D(
                "上行 C2S 请求在回调表中悬空超过该秒数视为超时卡死（范围 5–120，默认 18）。",
                "上行 C2S 請求在回調表中懸空超過該秒數視為逾時卡死（範圍 5–120，預設 18）。",
                "Seconds an outgoing C2S RPC may remain pending before flagging a timeout stall (5–120, default 18).",
                "送信 C2S RPC が未完了のまま残った場合にタイムアウトと判定する秒数（5–120、既定 18）。"));

            changed |= config.Describe("matchSilenceSeconds", D(
                "局内联网状态下连续无任何对局推进超过该秒数触发停滞告警（范围 10–300，默认 25）。",
                "局內聯網狀態下連續無任何對局推進超過該秒數觸發停滯告警（範圍 10–300，預設 25）。",
                "Seconds of complete in-match inactivity while connected before alerting (10–300, default 25).",
                "対局中かつ接続中で進行イベントが止まった場合に警告する秒数（10–300、既定 25）。"));

            changed |= config.Describe("selfTurnZombieSeconds", D(
                "轮到自己行动但既无活跃倒计时也无可用动作状态超过该秒数触发告警（范围 5–120，默认 12）。",
                "輪到自己行動但既無活躍倒計時也無可用動作狀態超過該秒數觸發告警（範圍 5–120，預設 12）。",
                "Seconds on your own turn with no active operation timer and no action state before alerting (5–120, default 12).",
                "自分のターン中に操作タイマーも行動状態も無い状態が続いた場合に警告する秒数（5–120、既定 12）。"));

            changed |= config.Describe("alertCooldownSeconds", D(
                "同类卡死告警的最小重复间隔（秒，范围 5–300，默认 30），防止日志刷屏。",
                "同類卡死告警的最小重複間隔（秒，範圍 5–300，預設 30），防止日誌刷屏。",
                "Minimum seconds between repeated alerts of the same stall kind (5–300, default 30).",
                "同種フリーズ警告の再通知クールダウン秒数（5–300、既定 30）。"));

            changed |= config.Describe("maxRecentEvents", D(
                "诊断快照中保留并输出的最近对局事件条数（范围 10–500，默认 100）。",
                "診斷快照中保留並輸出的最近對局事件條數（範圍 10–500，預設 100）。",
                "Number of recent in-match events retained and included in stall snapshots (10–500, default 100).",
                "診断スナップショットに保持・出力する直近の対局イベント件数（10–500、既定 100）。"));

            changed |= config.Describe("captureUnityExceptions", D(
                "捕获 Unity 异常/错误日志与 UniTask 未观察异常，写入按进程/多开档案隔离的独立日志文件，避免多开覆盖 Player.log。",
                "捕獲 Unity 異常/錯誤日誌與 UniTask 未觀察異常，寫入按進程/多開檔案隔離的獨立日誌檔案，避免多開覆蓋 Player.log。",
                "Capture Unity errors/exceptions and unobserved UniTask exceptions into a per-process/profile log file.",
                "Unity エラー・例外と未処理 UniTask 例外をプロセス・プロファイル別の独立ログへ記録します。"));

            changed |= config.Describe("captureUnityAllLogs", D(
                "将游戏的普通 Debug.Log 与 Warning 输出也经由后台批量队列镜像写入本进程独立日志（完整保留多开 Player.log 信息，单会话普通日志上限 8 MB，默认开启）。",
                "將遊戲的普通 Debug.Log 與 Warning 輸出也經由背景批次佇列鏡像寫入本進程獨立日誌（完整保留多開 Player.log 資訊，單工作階段普通日誌上限 8 MB，預設開啟）。",
                "Mirror regular Unity Debug.Log and Warning messages via an async background batch writer into this process's isolated log file (8 MB cap per session, default true).",
                "通常の Unity Debug.Log / Warning もバックグラウンドの一括書き出しでこのプロセス専用ログへミラー出力します（1セッション上限 8 MB、既定 true）。"));

            changed |= config.Describe("notifyInGame", D(
                "检测到软卡死或手动导出快照时，在游戏内右上角弹出简短提示。",
                "偵測到軟卡死或手動匯出快照時，在遊戲內右上角彈出簡短提示。",
                "Show a brief in-game notification when a stall is detected or a manual snapshot is saved.",
                "ソフトフリーズ検知や手動スナップショット保存時にゲーム内通知を表示します。"));

            changed |= config.Describe("dumpKey", D(
                "手动立即导出一份游戏层卡死诊断快照的快捷键，默认 F9（留空禁用）。",
                "手動立即匯出一份遊戲層卡死診斷快照的快捷鍵，預設 F9（留空停用）。",
                "Hotkey to dump a game-layer stall snapshot immediately (default F9; empty to disable).",
                "ゲーム層フリーズ診断スナップショットを手動出力するキー（既定 F9、空欄で無効）。"));

            return changed;
        }

        private static ConfigDoc D(string zhHans, string zhHant, string en, string ja)
            => ConfigDoc.Of(zhHans, zhHant, en, ja);
    }
}
