using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Configuration;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// MCP 服务设置：静态默认值来自 mod 的 <c>config.json</c>；
    /// 运行时安全开关可通过 MCP 工具（<c>aptmcp_control</c> / <c>aptmcp_emergency_stop</c> / <c>aptmcp_resume</c>）即时生效，
    /// 启用旧版文件通道时也会兼容读取 <c>control.json</c>。
    /// </summary>
    internal sealed class BridgeSettings
    {
        public const int DefaultHttpPort = 24810;

        /// <summary>是否启用游戏内直出 Streamable HTTP MCP 服务端（默认 true）。</summary>
        public bool HttpEnabled = true;
        /// <summary>本机回环 HTTP 监听首选端口（默认 24810；0 = 系统随机分配；被占用时自动顺延）。</summary>
        public int HttpPort = DefaultHttpPort;
        /// <summary>可选 Bearer 鉴权令牌；留空表示仅限本机 127.0.0.1 免令牌直连。</summary>
        public string AuthToken = string.Empty;
        /// <summary>是否兼容开启旧版文件通道（state.json / commands/ / results/；默认 false 零高频刷盘）。</summary>
        public bool EnableLegacyFileBridge = false;

        /// <summary>桥接目录覆盖(用于端点发现文件与可选旧版文件通道；空 = 用 <see cref="AgentBridgeLayout.ResolveRoot"/>)。</summary>
        public string AgentDir;

        /// <summary>旧版文件通道写 state.json 的间隔。</summary>
        public int StateIntervalMs = 250;
        /// <summary>旧版文件通道轮询 commands/ 的间隔。</summary>
        public int PollIntervalMs = 120;
        /// <summary>旧版文件通道写 bridge.json 心跳 + 维护(轮转/清理)的间隔。</summary>
        public int HeartbeatMs = 1000;
        /// <summary>旧版文件通道重新读 control.json 的间隔。</summary>
        public int ControlPollMs = 500;
        /// <summary>超过这个年龄的命令视为过期(防止上次会话残留的命令在重启后突然执行)。</summary>
        public int CommandTtlMs = 10000;
        /// <summary>state 快照里回带多少条原始动作。</summary>
        public int RecentActionLimit = 24;
        /// <summary>jsonl 超过这个大小就轮转成 .1。</summary>
        public long MaxJournalBytes = 8L * 1024 * 1024;
        /// <summary>单 tick 最多执行几条命令(避免一帧里连发一堆操作)。</summary>
        public int MaxCommandsPerTick = 8;
        /// <summary>结果文件保留时长(超过就删, 防止目录无限增长)。</summary>
        public int ResultRetentionMs = 10 * 60 * 1000;

        /// <summary>总开关: false = 只读(所有动作命令返回 rejected)。默认 false —— 要动手必须显式打开。</summary>
        public bool EnableActions = false;
        /// <summary>急停: 只记录不执行。</summary>
        public bool PauseActions;
        /// <summary>演练: 走完整流程但不真的发 C2S。</summary>
        public bool DryRun;

        /// <summary>是否记录事件流 / 原始动作流。</summary>
        public bool LogEvents = true;
        public bool LogActions = true;

        /// <summary>运行时开关是否已被外部控制（MCP HTTP 或 control.json）覆盖。</summary>
        public bool ControlFileApplied;
        public long ControlReadAtMs;
        public string ControlSource = "config.json";
        public string ControlNote = string.Empty;

        public static BridgeSettings FromConfig(ModConfig config)
        {
            var s = new BridgeSettings();
            if (config == null) return s;
            try
            {
                s.HttpEnabled = config.GetBool("httpEnabled", s.HttpEnabled);
                s.HttpPort = ClampInt(config.GetInt("httpPort", s.HttpPort), 0, 65535);
                s.AuthToken = config.GetString("authToken", string.Empty) ?? string.Empty;
                s.EnableLegacyFileBridge = config.GetBool("enableLegacyFileBridge", s.EnableLegacyFileBridge);
                s.AgentDir = config.GetString("agentDir", null);
                s.StateIntervalMs = ClampInt(config.GetInt("stateIntervalMs", s.StateIntervalMs), 50, 5000);
                s.PollIntervalMs = ClampInt(config.GetInt("pollIntervalMs", s.PollIntervalMs), 20, 2000);
                s.HeartbeatMs = ClampInt(config.GetInt("heartbeatMs", s.HeartbeatMs), 200, 10000);
                s.ControlPollMs = ClampInt(config.GetInt("controlPollMs", s.ControlPollMs), 100, 10000);
                s.CommandTtlMs = ClampInt(config.GetInt("commandTtlMs", s.CommandTtlMs), 500, 120000);
                s.RecentActionLimit = ClampInt(config.GetInt("recentActionLimit", s.RecentActionLimit), 0, 200);
                s.MaxCommandsPerTick = ClampInt(config.GetInt("maxCommandsPerTick", s.MaxCommandsPerTick), 1, 64);
                s.EnableActions = config.GetBool("enableActions", s.EnableActions);
                s.PauseActions = config.GetBool("pauseActions", s.PauseActions);
                s.DryRun = config.GetBool("dryRun", s.DryRun);
                s.LogEvents = config.GetBool("logEvents", s.LogEvents);
                s.LogActions = config.GetBool("logActions", s.LogActions);
            }
            catch { }
            return s;
        }

        /// <summary>供 apcsm sync 离线调用及模组初始化调用：补全默认配置与四语言说明。</summary>
        [ModConfigDefaults]
        public static bool PopulateDefaults(ModConfig config)
        {
            return WriteDefaults(config, null);
        }

        /// <summary>把默认值与四语言说明补进 config.json（保留已有键的用户值）。</summary>
        public static bool WriteDefaults(ModConfig config, string agentDir)
        {
            if (config == null) return false;
            bool changed = false;
            try
            {
                changed |= config.SetDefault("httpEnabled", true, ConfigDoc.Of(
                    "是否在游戏进程内启用本机 Streamable HTTP MCP 服务（默认 true，无需外部 MCP 进程，端点为 http://127.0.0.1:<httpPort>/mcp）。",
                    "是否在遊戲進程內啟用本機 Streamable HTTP MCP 服務（預設 true，無需外部 MCP 進程，端點為 http://127.0.0.1:<httpPort>/mcp）。",
                    "Enable the embedded local Streamable HTTP MCP server inside the game process (default true; endpoint http://127.0.0.1:<httpPort>/mcp, no external process required).",
                    "ゲームプロセス内でローカル Streamable HTTP MCP サーバーを有効にします（既定 true、外部プロセス不要、エンドポイント http://127.0.0.1:<httpPort>/mcp）。"));
                changed |= config.SetDefault("httpPort", DefaultHttpPort, ConfigDoc.Of(
                    "本机回环 HTTP MCP 监听首选端口（默认 24810；填 0 由系统分配随机端口；多开占用时自动顺延）。",
                    "本機回環 HTTP MCP 監聽首選埠（預設 24810；填 0 由系統分配隨機埠；多開佔用時自動順延）。",
                    "Preferred loopback port for the embedded HTTP MCP server (default 24810; 0 for ephemeral; auto-probes next ports when multi-boxing).",
                    "組み込み HTTP MCP サーバーの優先ループバックポート（既定 24810、0 で自動割当、多重起動時は自動的に次ポートを使用）。"));
                changed |= config.SetDefault("authToken", string.Empty, ConfigDoc.Of(
                    "可选 Bearer 鉴权令牌；留空时仅限本机 127.0.0.1 免令牌直连，填写后客户端须携带 Authorization: Bearer <token>。",
                    "可選 Bearer 驗證權杖；留空時僅限本機 127.0.0.1 免權杖直連，填寫後用戶端須攜帶 Authorization: Bearer <token>。",
                    "Optional Bearer token; leave empty for loopback-only access without auth, or set a secret requiring Authorization: Bearer <token>.",
                    "任意の Bearer トークン；空欄時は 127.0.0.1 ローカル接続のみ許可、設定時は Authorization: Bearer <token> が必要になります。"));
                changed |= config.SetDefault("enableLegacyFileBridge", false, ConfigDoc.Of(
                    "是否启用旧版文件通道（周期性写 state.json / bridge.json 与轮询 commands/，供旧版 stdio 进程兼容；默认 false 零高频刷盘）。",
                    "是否啟用舊版檔案通道（週期性寫 state.json / bridge.json 與輪詢 commands/，供舊版 stdio 進程相容；預設 false 零高頻寫入）。",
                    "Enable the legacy file-based bridge (periodic state.json/bridge.json writes and commands/ polling for legacy stdio hosts; default false for zero disk polling).",
                    "従来のファイルブリッジを有効化します（旧 stdio ホスト互換用；既定 false で高頻度ディスク書き込みなし）。"));
                changed |= config.SetDefault("agentDir", agentDir ?? string.Empty, ConfigDoc.Of(
                    "可选自定义桥接目录（存放端点发现文件及可选旧版文件通道）；留空时自动使用 CESIUM_AGENT_DIR 或 %LocalAppData%\\AstralParty_ModLoader\\agent。",
                    "可選自訂橋接目錄（存放端點發現檔案及可選舊版檔案通道）；留空時自動使用 CESIUM_AGENT_DIR 或 %LocalAppData%\\AstralParty_ModLoader\\agent。",
                    "Optional custom bridge directory (for endpoint discovery and optional legacy file bridge); leave empty to use CESIUM_AGENT_DIR or %LocalAppData%\\AstralParty_ModLoader\\agent.",
                    "任意のブリッジディレクトリ（エンドポイント検出・旧ファイルブリッジ用）；空の場合は CESIUM_AGENT_DIR または %LocalAppData%\\AstralParty_ModLoader\\agent を使用します。"));
                changed |= config.SetDefault("enableActions", false, ConfigDoc.Of(
                    "动作总开关（默认 false 只读）：false 时拒绝一切对局操作仅保留状态与诊断读取；设为 true 才允许外部 MCP 发送合法操作。",
                    "動作總開關（預設 false 只讀）：false 時拒絕一切對局操作僅保留狀態與診斷讀取；設為 true 才允許外部 MCP 發送合法操作。",
                    "Master action switch (default false = read-only): rejects gameplay actions until explicitly set to true.",
                    "操作マスタースイッチ（既定 false = 読み取り専用）：true に変更するまでゲーム内操作を拒否します。"));
                changed |= config.SetDefault("pauseActions", false, ConfigDoc.Of(
                    "急停开关：为 true 时暂停执行动作命令（可由 aptmcp_emergency_stop / aptmcp_resume 控制）。",
                    "急停開關：為 true 時暫停執行動作命令（可由 aptmcp_emergency_stop / aptmcp_resume 控制）。",
                    "Emergency pause switch: when true, pauses action execution without disabling read-only inspection.",
                    "緊急停止スイッチ：true の間は読み取りを維持したままアクション実行を一時停止します。"));
                changed |= config.SetDefault("dryRun", false, ConfigDoc.Of(
                    "演练模式：为 true 时解析并校验命令但不实际向服务器发送 C2S 请求。",
                    "演練模式：為 true 時解析並校驗命令但不實際向伺服器發送 C2S 請求。",
                    "Dry-run mode: validates commands without sending C2S requests to the game server.",
                    "ドライランモード：コマンド検証のみを行い、サーバーへ C2S リクエストを送信しません。"));
                changed |= config.SetDefault("stateIntervalMs", 250, ConfigDoc.Of(
                    "旧版文件通道写入 state.json 局面快照的间隔（毫秒，范围 50–5000，默认 250；直出 HTTP 模式按需现抓不定时写盘）。",
                    "舊版檔案通道寫入 state.json 局面快照的間隔（毫秒，範圍 50–5000，預設 250；直出 HTTP 模式按需現抓不定時寫入）。",
                    "Interval in milliseconds for legacy file bridge state.json writes (50–5000, default 250; unused in HTTP-only mode).",
                    "旧ファイルブリッジで state.json を書き出す間隔（ミリ秒、50～5000、既定 250；HTTP 単独モードでは未使用）。"));
                changed |= config.SetDefault("pollIntervalMs", 120, ConfigDoc.Of(
                    "旧版文件通道主线程轮询 commands 目录的间隔（毫秒，范围 20–2000，默认 120）。",
                    "舊版檔案通道主執行緒輪詢 commands 目錄的間隔（毫秒，範圍 20–2000，預設 120）。",
                    "Main-thread polling interval for legacy file bridge commands directory in milliseconds (20–2000, default 120).",
                    "旧ファイルブリッジで commands ディレクトリをポーリングする間隔（ミリ秒、20～2000、既定 120）。"));
                changed |= config.SetDefault("logEvents", true, ConfigDoc.Of(
                    "是否记录 SDK 强类型对局事件到内存环形缓冲（开启旧版文件通道时同时写入 events.jsonl）。",
                    "是否記錄 SDK 強型別對局事件到記憶體環形緩衝（開啟舊版檔案通道時同時寫入 events.jsonl）。",
                    "Whether to record strongly-typed SDK gameplay events in the in-memory ring buffer (and events.jsonl when legacy file bridge is enabled).",
                    "SDK の型付きゲームイベントをメモリリングバッファに記録するかどうか。"));
                changed |= config.SetDefault("logActions", true, ConfigDoc.Of(
                    "是否记录服务器 1002 原始动作流到内存环形缓冲与状态快照（开启旧版文件通道时同时写入 actions.jsonl）。",
                    "是否記錄伺服器 1002 原始動作流到記憶體環形緩衝與狀態快照（開啟舊版檔案通道時同時寫入 actions.jsonl）。",
                    "Whether to record raw server 1002 actions in the in-memory ring buffer and snapshots.",
                    "サーバー 1002 の生アクションストリームをメモリリングバッファとスナップショットに記録するかどうか。"));
                if (changed) config.Save();
            }
            catch { }
            return changed;
        }

        /// <summary>即时在内存中应用控制开关修改（供直出 HTTP MCP 的 aptmcp_control / 急停 / 恢复直接调用）。</summary>
        public void ApplyRuntimeControl(bool? enableActions, bool? pauseActions, bool? dryRun, string note, long nowMs, string source = "mcp-http")
        {
            if (enableActions.HasValue) EnableActions = enableActions.Value;
            if (pauseActions.HasValue) PauseActions = pauseActions.Value;
            if (dryRun.HasValue) DryRun = dryRun.Value;
            ControlReadAtMs = nowMs;
            ControlFileApplied = true;
            ControlSource = string.IsNullOrEmpty(source) ? "mcp-http" : source;
            ControlNote = note ?? string.Empty;
        }

        /// <summary>读 control.json(存在就覆盖运行时开关)。</summary>
        public void ApplyControl(string root)
        {
            string text = AgentBridgeLayout.ReadAllTextOrNull(AgentBridgeLayout.ControlPath(root));
            if (string.IsNullOrEmpty(text))
            {
                ControlFileApplied = false;
                ControlSource = "config.json";
                return;
            }
            try
            {
                var map = CesiumJson.Deserialize(text) as IDictionary<string, object>;
                if (map == null) return;

                // 大小写容错: MCP 侧写的是 PascalCase(EnableActions), 而隔壁 config.json 用的是
                // camelCase(enableActions) —— 用户手改 control.json 时很容易照着 config.json 写。
                // CesiumJson 解出来的字典是 Ordinal 比较, 不兜这一层就会"改了没反应"。
                map = CaseInsensitive(map);

                EnableActions = CesiumJson.GetBool(map, AgentBridgeLayout.ControlField.EnableActions, EnableActions);
                PauseActions = CesiumJson.GetBool(map, AgentBridgeLayout.ControlField.PauseActions, PauseActions);
                DryRun = CesiumJson.GetBool(map, AgentBridgeLayout.ControlField.DryRun, DryRun);
                ControlReadAtMs = CesiumJson.GetDouble(map, AgentBridgeLayout.ControlField.UpdatedAtMs, 0) > 0
                    ? (long)CesiumJson.GetDouble(map, AgentBridgeLayout.ControlField.UpdatedAtMs, 0) : 0;
                ControlFileApplied = true;
                ControlSource = "control.json";
            }
            catch { }
        }

        /// <summary>把字典重建成忽略大小写的键表(仅在读 control.json 时用, 文件很小)。</summary>
        private static IDictionary<string, object> CaseInsensitive(IDictionary<string, object> map)
        {
            if (map == null) return null;
            var copy = new Dictionary<string, object>(map.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in map) copy[kv.Key] = kv.Value;
            return copy;
        }

        private static int ClampInt(int v, int min, int max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
