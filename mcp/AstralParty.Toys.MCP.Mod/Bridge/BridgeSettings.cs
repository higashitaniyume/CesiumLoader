using System;
using System.Collections.Generic;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Configuration;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 桥接设置: 静态部分来自 mod 自己的 <c>config.json</c>, 运行时开关来自桥接目录的
    /// <c>control.json</c>(外部 MCP server 写, 优先级更高 —— 急停必须随时生效)。
    /// </summary>
    internal sealed class BridgeSettings
    {
        /// <summary>桥接目录覆盖(空 = 用 <see cref="AgentBridgeLayout.ResolveRoot"/>)。</summary>
        public string AgentDir;

        /// <summary>写 state.json 的间隔。</summary>
        public int StateIntervalMs = 250;
        /// <summary>轮询 commands/ 的间隔。</summary>
        public int PollIntervalMs = 120;
        /// <summary>写 bridge.json 心跳 + 维护(轮转/清理)的间隔。</summary>
        public int HeartbeatMs = 1000;
        /// <summary>重新读 control.json 的间隔。</summary>
        public int ControlPollMs = 500;
        /// <summary>超过这个年龄的命令视为过期(防止上次会话残留的命令在重启后突然执行)。</summary>
        public int CommandTtlMs = 10000;
        /// <summary>state.json 里回带多少条原始动作。</summary>
        public int RecentActionLimit = 24;
        /// <summary>jsonl 超过这个大小就轮转成 .1。</summary>
        public long MaxJournalBytes = 8L * 1024 * 1024;
        /// <summary>单 tick 最多执行几条命令(避免一帧里连发一堆操作)。</summary>
        public int MaxCommandsPerTick = 8;
        /// <summary>结果文件保留时长(超过就删, 防止目录无限增长)。</summary>
        public int ResultRetentionMs = 10 * 60 * 1000;

        /// <summary>总开关: false = 桥接只读(所有动作命令返回 rejected)。默认 false —— 这是实验性功能, 要动手得显式打开。</summary>
        public bool EnableActions = false;
        /// <summary>急停: 只记录不执行。</summary>
        public bool PauseActions;
        /// <summary>演练: 走完整流程但不真的发 C2S。</summary>
        public bool DryRun;

        /// <summary>是否记录事件流 / 原始动作流。</summary>
        public bool LogEvents = true;
        public bool LogActions = true;

        /// <summary>control.json 是否生效过(用于在 state.json 里说明开关来源)。</summary>
        public bool ControlFileApplied;
        public long ControlReadAtMs;

        public static BridgeSettings FromConfig(ModConfig config)
        {
            var s = new BridgeSettings();
            if (config == null) return s;
            try
            {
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
                changed |= config.SetDefault("agentDir", agentDir ?? string.Empty, ConfigDoc.Of(
                    "可选自定义桥接目录；留空时自动使用 CESIUM_AGENT_DIR 或 %LocalAppData%\\AstralParty_ModLoader\\agent。",
                    "可選自訂橋接目錄；留空時自動使用 CESIUM_AGENT_DIR 或 %LocalAppData%\\AstralParty_ModLoader\\agent。",
                    "Optional custom bridge directory; leave empty to use CESIUM_AGENT_DIR or %LocalAppData%\\AstralParty_ModLoader\\agent.",
                    "任意のブリッジディレクトリ；空の場合は CESIUM_AGENT_DIR または %LocalAppData%\\AstralParty_ModLoader\\agent を使用します。"));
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
                    "写入 state.json 局面快照的间隔（毫秒，范围 50–5000，默认 250）。",
                    "寫入 state.json 局面快照的間隔（毫秒，範圍 50–5000，預設 250）。",
                    "Interval in milliseconds for writing state.json snapshots (50–5000, default 250).",
                    "state.json スナップショットの書き出し間隔（ミリ秒、50～5000、既定 250）。"));
                changed |= config.SetDefault("pollIntervalMs", 120, ConfigDoc.Of(
                    "主线程轮询 commands 目录的间隔（毫秒，范围 20–2000，默认 120）。",
                    "主執行緒輪詢 commands 目錄的間隔（毫秒，範圍 20–2000，預設 120）。",
                    "Main-thread polling interval for incoming commands in milliseconds (20–2000, default 120).",
                    "メインスレッドで commands ディレクトリをポーリングする間隔（ミリ秒、20～2000、既定 120）。"));
                changed |= config.SetDefault("logEvents", true, ConfigDoc.Of(
                    "是否记录 SDK 强类型对局事件到 events.jsonl。",
                    "是否記錄 SDK 強型別對局事件到 events.jsonl。",
                    "Whether to append strongly-typed SDK gameplay events to events.jsonl.",
                    "SDK の型付きゲームイベントを events.jsonl に記録するかどうか。"));
                changed |= config.SetDefault("logActions", true, ConfigDoc.Of(
                    "是否记录服务器 1002 原始动作流到 actions.jsonl 与 state.json。",
                    "是否記錄伺服器 1002 原始動作流到 actions.jsonl 與 state.json。",
                    "Whether to record raw server 1002 actions to actions.jsonl and recent snapshots.",
                    "サーバー 1002 の生アクションストリームを actions.jsonl と state.json に記録するかどうか。"));
                if (changed) config.Save();
            }
            catch { }
            return changed;
        }

        /// <summary>读 control.json(存在就覆盖运行时开关)。</summary>
        public void ApplyControl(string root)
        {
            string text = AgentBridgeLayout.ReadAllTextOrNull(AgentBridgeLayout.ControlPath(root));
            if (string.IsNullOrEmpty(text))
            {
                ControlFileApplied = false;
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
