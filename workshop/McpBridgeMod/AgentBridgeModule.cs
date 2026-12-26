using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AstralParty.Toys.MCP.Mod.Bridge;
using AstralParty.Toys.MCP.Mod.Mcp;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using CesiumLoader.SDK.Scenes;
using Core.Net;
using party.protocol;
using UnityEngine.SceneManagement;

namespace McpBridgeMod
{
    /// <summary>入口。原生加载器调用 <c>McpBridgeMod.ModEntry.Main()</c>。</summary>
    public static class ModEntry
    {
        public static void Main()
        {
            SdkManifest.ExportSidecar();
            ModBase.Run(new AgentBridgeModule());
        }
    }

    /// <summary>
    /// 游戏内直出 Streamable HTTP MCP 服务端模组（零外部进程、零高频写盘）。
    ///
    /// 默认工作模式（<c>httpEnabled=true, enableLegacyFileBridge=false</c>）：
    ///   1. 在 <c>127.0.0.1:&lt;httpPort&gt;</c>（默认 24810，多开占用自动顺延）直接暴露标准 MCP Streamable HTTP 端点 <c>/mcp</c> 与 <c>/health</c>；
    ///   2. 由 <see cref="OnUpdate"/> 每帧非阻塞驱动 <see cref="LocalHttpServer.Tick"/> —— 零后台线程，彻底免疫 IL2CPP 关机卡死；
    ///   3. 状态快照按需在主线程采集；事件/原始动作走内存环形缓冲；<c>aptmcp_pending(waitMs)</c> 走事件驱动长轮询；
    ///   4. 仅在启动时写一次轻量发现文件 <c>endpoints/&lt;pid&gt;.json</c>（卸载时清理），运行期间零周期性磁盘写入；
    ///   5. 如需兼容旧版外部 stdio 进程，可在 <c>config.json</c> 中开启 <c>enableLegacyFileBridge=true</c>。
    /// </summary>
    public sealed class AgentBridgeModule : ModBase, IMcpToolRuntime
    {
        private const string ModVersion = "2.2.1";

        private BridgeSettings _settings;
        private BridgeJournal _journal;
        private PendingTracker _tracker;
        private StateProbe _probe;
        private RawActionObserver _observer;
        private CommandRunner _runner;
        private McpProtocolHandler _mcpHandler;
        private LocalHttpServer _httpServer;

        private string _root;
        private string _endpointFile;
        private long _startedAtMs;
        private long _stateSeq;
        private long _ticks;
        private long _commandsExecuted;
        private long _commandsRejected;
        private long _stateWrites;
        private bool _wasInRoom;
        private bool _lastInBattle;

        private long _nextStateAt;
        private long _nextPollAt;
        private long _nextHeartbeatAt;
        private long _nextControlAt;

        private Action<party.model.Battle> _onBattleUpdate;
        private Action<long, IReadOnlyList<party.model.CardInfo>> _onHandChanged;
        private IDisposable _syncRoomSub;
        private bool _eventsSubscribed;

        public override string Name { get { return "AstralParty.Toys MCP 服务"; } }
        public override string Version { get { return ModVersion; } }

        public override void OnInitialize()
        {
            _settings = BridgeSettings.FromConfig(Config);
            _root = string.IsNullOrEmpty(_settings.AgentDir) ? AgentBridgeLayout.ResolveRoot() : _settings.AgentDir;
            BridgeSettings.WriteDefaults(Config, null);

            _startedAtMs = AgentBridgeLayout.NowMs();
            _tracker = new PendingTracker();
            _journal = new BridgeJournal(_settings.RecentActionLimit, _settings.EnableLegacyFileBridge);
            _probe = new StateProbe(_tracker);
            _runner = new CommandRunner(_settings, _tracker, SelfIdReader);
            _observer = new RawActionObserver(_journal, _tracker, SelfIdReader, _settings.LogActions);

            _observer.Subscribe();
            SubscribeEvents();

            if (_settings.HttpEnabled)
            {
                StartHttpServer();
            }

            if (_settings.EnableLegacyFileBridge)
            {
                try { AgentBridgeLayout.EnsureDirectories(_root); }
                catch (Exception e) { Log.ReportCrash("AgentBridge/EnsureDirectories", e); }

                _settings.ApplyControl(_root);
                WriteState(true);
                WriteHeartbeat();
            }

            Log.Info("开关: enableActions=" + _settings.EnableActions +
                     ", pauseActions=" + _settings.PauseActions +
                     ", dryRun=" + _settings.DryRun +
                     ", httpEnabled=" + _settings.HttpEnabled +
                     ", legacyFileBridge=" + _settings.EnableLegacyFileBridge);
        }

        public override void OnUpdate()
        {
            try
            {
                long now = AgentBridgeLayout.NowMs();
                _ticks++;

                if (_httpServer != null && _httpServer.IsRunning)
                {
                    _httpServer.Tick(now);
                }

                if (!_settings.EnableLegacyFileBridge) return;

                if (now >= _nextControlAt)
                {
                    _nextControlAt = now + _settings.ControlPollMs;
                    _settings.ApplyControl(_root);
                }

                if (now >= _nextPollAt)
                {
                    _nextPollAt = now + _settings.PollIntervalMs;
                    PollCommands(now);
                }

                if (now >= _nextStateAt)
                {
                    _nextStateAt = now + _settings.StateIntervalMs;
                    WriteState(false);
                }

                if (now >= _nextHeartbeatAt)
                {
                    _nextHeartbeatAt = now + _settings.HeartbeatMs;
                    WriteHeartbeat();
                    Maintain(now);
                }

                _journal.Flush(_root, _settings.MaxJournalBytes);
            }
            catch (Exception e)
            {
                Log.ReportCrash("AgentBridge/OnUpdate", e);
            }
        }

        /// <summary>切场景时补一条事件(便于外部把局面变化和动作流对上)。</summary>
        public override void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            try
            {
                if (_settings != null && _settings.LogEvents)
                {
                    var extra = new Dictionary<string, object>();
                    string sceneName = SafeSceneName();
                    if (!string.IsNullOrEmpty(sceneName)) extra["Scene"] = sceneName;
                    _journal.AddEvent("SceneLoaded", 0, extra);
                }
                if (_settings != null && _settings.EnableLegacyFileBridge)
                {
                    WriteState(false);
                }
            }
            catch { }
        }

        public override void OnConfigChanged()
        {
            try
            {
                var next = BridgeSettings.FromConfig(Config);
                if (next == null) return;

                bool httpToggleChanged = _settings == null || next.HttpEnabled != _settings.HttpEnabled;
                bool portChanged = _settings == null || next.HttpPort != _settings.HttpPort;
                bool legacyChanged = _settings == null || next.EnableLegacyFileBridge != _settings.EnableLegacyFileBridge;

                _settings = next;
                _root = string.IsNullOrEmpty(_settings.AgentDir) ? AgentBridgeLayout.ResolveRoot() : _settings.AgentDir;
                if (_settings.EnableLegacyFileBridge)
                {
                    try { AgentBridgeLayout.EnsureDirectories(_root); } catch { }
                    _settings.ApplyControl(_root);
                }
                _runner = new CommandRunner(_settings, _tracker, SelfIdReader);

                if (httpToggleChanged || portChanged)
                {
                    StopHttpServer();
                    if (_settings.HttpEnabled) StartHttpServer();
                }
                else if (_httpServer != null)
                {
                    _httpServer.SetAuthToken(_settings.AuthToken);
                    WriteEndpointDiscoveryFile();
                }

                if (legacyChanged && _settings.EnableLegacyFileBridge)
                {
                    WriteState(true);
                    WriteHeartbeat();
                }

                Log.Info("MCP 配置已热重载: enableActions=" + _settings.EnableActions +
                         ", pauseActions=" + _settings.PauseActions +
                         ", dryRun=" + _settings.DryRun +
                         ", http=" + (_httpServer != null && _httpServer.IsRunning ? _httpServer.McpUrl : "off"));
            }
            catch (Exception e)
            {
                Log.ReportCrash("AgentBridge/OnConfigChanged", e);
            }
        }

        public override void OnUnload()
        {
            try
            {
                StopHttpServer();
                UnsubscribeEvents();
                if (_observer != null) _observer.Unsubscribe();
                if (_settings != null && _settings.EnableLegacyFileBridge)
                {
                    if (_journal != null) _journal.Flush(_root, _settings.MaxJournalBytes);
                    WriteState(true);
                    WriteHeartbeat();
                }
                Log.Info("AstralParty MCP 服务已卸载 (执行 " + _commandsExecuted + " 条命令, 拒绝 " +
                         _commandsRejected + " 条)");
            }
            catch { }
        }

        // ============================== 本机 Streamable HTTP 生命周期 ==============================

        private void StartHttpServer()
        {
            try
            {
                _mcpHandler = new McpProtocolHandler(this, ModVersion);
                _httpServer = new LocalHttpServer(_mcpHandler.Handle, _settings.AuthToken);

                string err;
                if (_httpServer.Start(_settings.HttpPort, out err))
                {
                    WriteEndpointDiscoveryFile();
                    Log.Info("MCP Streamable HTTP 已就绪: " + _httpServer.McpUrl +
                             " (健康检查: " + _httpServer.HealthUrl +
                             (string.IsNullOrEmpty(_settings.AuthToken) ? "" : ", Bearer 鉴权已开启") + ")");
                }
                else
                {
                    Log.Warn("MCP Streamable HTTP 启动失败: " + err);
                    _httpServer = null;
                }
            }
            catch (Exception e)
            {
                Log.ReportCrash("AgentBridge/StartHttpServer", e);
                _httpServer = null;
            }
        }

        private void StopHttpServer()
        {
            try
            {
                if (_httpServer != null)
                {
                    _httpServer.Stop();
                    _httpServer = null;
                }
            }
            catch { }

            DeleteEndpointDiscoveryFile();
        }

        private void WriteEndpointDiscoveryFile()
        {
            if (_httpServer == null || !_httpServer.IsRunning) return;
            try
            {
                int pid = CurrentProcessId();
                if (pid <= 0) return;

                string path = AgentBridgeLayout.EndpointPath(_root, pid);
                var info = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    { "schema", 2 },
                    { "transport", "streamable-http" },
                    { "pid", pid },
                    { "port", _httpServer.BoundPort },
                    { "url", _httpServer.McpUrl },
                    { "healthUrl", _httpServer.HealthUrl },
                    { "authRequired", !string.IsNullOrEmpty(_settings.AuthToken) },
                    { "modVersion", ModVersion },
                    { "sdkVersion", SdkVersionText() },
                    { "startedAtMs", _startedAtMs }
                };
                if (AgentBridgeLayout.WriteAtomic(path, CesiumJson.SerializePretty(info)))
                {
                    _endpointFile = path;
                }
            }
            catch { }
        }

        private void DeleteEndpointDiscoveryFile()
        {
            if (string.IsNullOrEmpty(_endpointFile)) return;
            TryDelete(_endpointFile);
            _endpointFile = null;
        }

        // ============================== IMcpToolRuntime 实现 ==============================

        Dictionary<string, object> IMcpToolRuntime.BuildHealthInfo(long nowMs)
        {
            var st = CaptureState(nowMs);
            return new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { "ok", true },
                { "transport", "streamable-http" },
                { "url", _httpServer != null ? _httpServer.McpUrl : null },
                { "port", _httpServer != null ? _httpServer.BoundPort : 0 },
                { "pid", CurrentProcessId() },
                { "modVersion", ModVersion },
                { "sdkVersion", SdkVersionText() },
                { "uptimeMs", Math.Max(0, nowMs - _startedAtMs) },
                { "scene", st.Scene },
                { "inRoom", st.InRoom },
                { "inBattle", st.InBattle },
                { "isMyTurn", st.IsMyTurn },
                { "playerAction", st.PlayerAction },
                { "hasDialog", st.Dialog != null },
                { "stateSeq", st.StateSeq },
                { "pendingKind", st.Pending != null ? st.Pending.Kind : AgentPendingKind.None },
                { "enableActions", _settings.EnableActions },
                { "pauseActions", _settings.PauseActions },
                { "dryRun", _settings.DryRun },
                { "commandsExecuted", _commandsExecuted },
                { "commandsRejected", _commandsRejected },
                { "tools", McpToolCatalog.Count }
            };
        }

        McpToolOutput IMcpToolRuntime.BuildStatusText(long nowMs)
        {
            var st = CaptureState(nowMs);
            var sb = new StringBuilder();
            sb.AppendLine("✅ 游戏内 MCP 直连服务运行中 (PID " + CurrentProcessId() +
                          ", 运行时长 " + McpProtocolHandler.FormatAge(Math.Max(0, nowMs - _startedAtMs)) + ")");
            if (_httpServer != null && _httpServer.IsRunning)
                sb.AppendLine("端点: " + _httpServer.McpUrl + " (Streamable HTTP)");
            sb.AppendLine("mod: McpBridgeMod " + ModVersion + " (SDK " + SdkVersionText() + ")");
            sb.AppendLine("场景: " + (st.Scene ?? "?") +
                          "   房间: " + (st.InRoom ? "是" : "否") +
                          "   战斗: " + (st.InBattle ? "是" : "否") +
                          "   轮到我: " + (st.IsMyTurn ? "是" : "否") +
                          (!string.IsNullOrEmpty(st.PlayerAction) ? " (阶段=" + st.PlayerAction + ")" : ""));
            if (st.Dialog != null)
            {
                sb.AppendLine("⚠ 阻塞弹窗: [" + (st.Dialog.Title ?? "提示") + "] " +
                              (st.Dialog.Content ?? string.Empty).Replace("\r", "").Replace("\n", " / "));
            }
            sb.AppendLine("状态版本: " + st.StateSeq +
                          "   命令: 成功 " + _commandsExecuted + " / 拒绝 " + _commandsRejected);
            sb.AppendLine("开关: 发送操作=" + (_settings.EnableActions ? "允许" : "只读") +
                          "  急停=" + (_settings.PauseActions ? "开" : "关") +
                          "  演练=" + (_settings.DryRun ? "开" : "关") +
                          "  (来源 " + (_settings.ControlSource ?? "config.json") + ")");
            sb.AppendLine(McpProtocolHandler.FormatPendingSummary(st.Pending));
            return McpToolOutput.Ok(sb.ToString().TrimEnd());
        }

        McpToolOutput IMcpToolRuntime.CaptureStateJson(long nowMs)
        {
            var st = CaptureState(nowMs);
            return McpToolOutput.Ok(CesiumJson.SerializePretty(st));
        }

        PendingSnapshotSignature IMcpToolRuntime.CapturePendingSignature(long nowMs)
        {
            var st = CaptureState(nowMs);
            var p = st.Pending;
            string detailKey = null;
            if (p != null)
            {
                if (p.Dialog != null)
                {
                    detailKey = "dlg:" + (p.Dialog.Mode ?? "") + "|" + (p.Dialog.Title ?? "") + "|" + (p.Dialog.Content ?? "");
                }
                else if (string.Equals(p.Kind, AgentPendingKind.CardChoice, StringComparison.OrdinalIgnoreCase))
                {
                    string quotaKey = p.EffectCardQuota != null
                        ? "|" + p.EffectCardQuota.Used + "/" + p.EffectCardQuota.Max
                        : string.Empty;
                    detailKey = "cc:" + (p.CanMove ? "1" : "0") + "|" + (p.Skill != null && p.Skill.Usable ? "1" : "0") + "|" + (p.Candidates != null ? p.Candidates.Count : 0) + quotaKey;
                }
            }
            return new PendingSnapshotSignature(
                p != null ? p.Kind : AgentPendingKind.None,
                p != null ? p.Sn : 0,
                p != null && p.Actionable,
                detailKey);
        }

        McpToolOutput IMcpToolRuntime.BuildPendingText(long nowMs)
        {
            var st = CaptureState(nowMs);
            return McpToolOutput.Ok(McpProtocolHandler.FormatPendingDetail(st.Pending, nowMs));
        }

        McpToolOutput IMcpToolRuntime.FormatEvents(int limit)
        {
            var lines = _journal.RecentEventLines(limit);
            if (lines.Count == 0)
                return McpToolOutput.Ok("事件流还没有内容(对局还没开始, 或 logEvents 已关闭)。");

            var sb = new StringBuilder();
            sb.AppendLine("事件 最后 " + lines.Count + " 条:");
            for (int i = 0; i < lines.Count; i++) sb.AppendLine(lines[i]);
            return McpToolOutput.Ok(sb.ToString().TrimEnd());
        }

        McpToolOutput IMcpToolRuntime.FormatActions(int limit)
        {
            var lines = _journal.RecentActionLines(limit);
            if (lines.Count == 0)
                return McpToolOutput.Ok("原始动作流还没有内容(对局还没开始, 或 logActions 已关闭)。");

            var sb = new StringBuilder();
            sb.AppendLine("原始动作 最后 " + lines.Count + " 条:");
            for (int i = 0; i < lines.Count; i++) sb.AppendLine(lines[i]);
            return McpToolOutput.Ok(sb.ToString().TrimEnd());
        }

        McpToolOutput IMcpToolRuntime.UpdateControl(bool? enableActions, bool? pauseActions, bool? dryRun, string reason, long nowMs)
        {
            _settings.ApplyRuntimeControl(enableActions, pauseActions, dryRun, reason, nowMs, "mcp-http");

            var payload = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                { AgentBridgeLayout.ControlField.EnableActions, _settings.EnableActions },
                { AgentBridgeLayout.ControlField.PauseActions, _settings.PauseActions },
                { AgentBridgeLayout.ControlField.DryRun, _settings.DryRun },
                { AgentBridgeLayout.ControlField.UpdatedAtMs, nowMs },
                { AgentBridgeLayout.ControlField.UpdatedBy, "mcp-http" },
                { AgentBridgeLayout.ControlField.Note, reason ?? string.Empty }
            };
            string json = CesiumJson.Serialize(payload);

            if (_settings.EnableLegacyFileBridge)
            {
                AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.ControlPath(_root), json);
            }

            var sb = new StringBuilder();
            sb.AppendLine("✅ 开关已即时生效:");
            sb.AppendLine(json);
            if (_settings.PauseActions) sb.AppendLine("⚠ 急停已开: 所有动作命令都会被拒绝, 只读工具仍可用(用 aptmcp_resume 恢复)。");
            if (!_settings.EnableActions) sb.AppendLine("⚠ 只读模式: 桥接不会再发送任何 C2S。");
            return McpToolOutput.Ok(sb.ToString().TrimEnd());
        }

        McpToolOutput IMcpToolRuntime.ReadLoaderLogs(string gameDir, string modFilter, bool errorsOnly, int limit)
        {
            string logsDir = ResolveLogsDir(gameDir);
            if (string.IsNullOrEmpty(logsDir) || !Directory.Exists(logsDir))
                return McpToolOutput.Error("找不到加载器日志目录（请传入 gameDir 或确认 CESIUM_LOG_DIR 已设置）");

            string[] prefixes = errorsOnly
                ? new[] { "mod-errors-", "cesium-loader-", "activity-mod-" }
                : new[] { "cesium-loader-", "bootstrap-", "activity-mod-", "mod-errors-" };

            var sb = new StringBuilder();
            sb.AppendLine("日志目录: " + logsDir);
            int matchedFiles = 0;

            for (int p = 0; p < prefixes.Length; p++)
            {
                string prefix = prefixes[p];
                string newest = null;
                DateTime newestTime = DateTime.MinValue;
                string[] files;
                try { files = Directory.GetFiles(logsDir, prefix + "*.log"); }
                catch { continue; }

                for (int i = 0; i < files.Length; i++)
                {
                    try
                    {
                        DateTime t = File.GetLastWriteTimeUtc(files[i]);
                        if (t > newestTime) { newestTime = t; newest = files[i]; }
                    }
                    catch { }
                }

                if (newest == null) continue;
                matchedFiles++;

                var lines = ReadLogTailSafe(newest, limit, errorsOnly && prefix != "mod-errors-", modFilter);
                sb.AppendLine();
                sb.AppendLine("=== " + Path.GetFileName(newest) + " (" + lines.Count + " 行) ===");
                for (int i = 0; i < lines.Count; i++) sb.AppendLine(lines[i]);
            }

            if (matchedFiles == 0) sb.AppendLine("(目录中没有日志文件)");
            return McpToolOutput.Ok(sb.ToString().TrimEnd());
        }

        BridgeResult IMcpToolRuntime.ExecuteCommand(BridgeCommand command)
        {
            var result = _runner.Execute(command);
            if (result != null)
            {
                if (result.Ok) _commandsExecuted++; else _commandsRejected++;
            }
            return result;
        }

        private static string ResolveLogsDir(string gameDir)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrEmpty(gameDir)) candidates.Add(gameDir.Trim());
            try
            {
                string envLog = Environment.GetEnvironmentVariable("CESIUM_LOG_DIR");
                if (!string.IsNullOrEmpty(envLog)) candidates.Add(envLog.Trim());
            }
            catch { }
            try
            {
                string loaderDir = CesiumLoader.SDK.IO.Path.LoaderDirectory;
                if (!string.IsNullOrEmpty(loaderDir)) candidates.Add(Path.Combine(loaderDir, "logs"));
            }
            catch { }
            try
            {
                string envGame = Environment.GetEnvironmentVariable("CESIUM_GAME_DIR");
                if (!string.IsNullOrEmpty(envGame)) candidates.Add(envGame.Trim());
            }
            catch { }

            for (int i = 0; i < candidates.Count; i++)
            {
                string cand = candidates[i];
                if (string.IsNullOrEmpty(cand) || !Directory.Exists(cand)) continue;
                if (string.Equals(Path.GetFileName(cand.TrimEnd('\\', '/')), "logs", StringComparison.OrdinalIgnoreCase))
                    return cand;
                string direct = Path.Combine(cand, "logs");
                if (Directory.Exists(direct)) return direct;
                string nested = Path.Combine(cand, AgentBridgeLayout.LoaderFolderName, "logs");
                if (Directory.Exists(nested)) return nested;
            }
            return null;
        }

        /// <summary>HybridCLR 安全日志尾部读取（仅使用单参数 File.ReadAllText，不碰 FileStream/StreamReader）。</summary>
        private static List<string> ReadLogTailSafe(string path, int limit, bool onlyErrWarn, string modFilter)
        {
            var lines = new List<string>();
            string raw = AgentBridgeLayout.ReadAllTextOrNull(path, 1);
            if (string.IsNullOrEmpty(raw)) return lines;

            string[] all = raw.Split('\n');
            for (int i = 0; i < all.Length; i++)
            {
                string line = all[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                if (onlyErrWarn && line.IndexOf("[ERR]", StringComparison.OrdinalIgnoreCase) < 0
                                && line.IndexOf("[WRN]", StringComparison.OrdinalIgnoreCase) < 0
                                && line.IndexOf("error", StringComparison.OrdinalIgnoreCase) < 0
                                && line.IndexOf("failed", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                if (!string.IsNullOrEmpty(modFilter)
                    && line.IndexOf(modFilter, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                lines.Add(line);
            }

            if (lines.Count <= limit) return lines;
            return lines.GetRange(lines.Count - limit, limit);
        }

        // ============================== 事件订阅 ==============================

        private void SubscribeEvents()
        {
            if (_eventsSubscribed) return;
            try
            {
                GameEvents.CardUsed += OnCardUsed;
                GameEvents.NoCard += OnNoCard;
                GameEvents.EffectCardUsed += OnEffectCardUsed;
                GameEvents.SkillUsed += OnSkillUsed;
                GameEvents.QuickCardUsed += OnQuickCardUsed;
                GameEvents.DiceResult += OnDiceResult;
                GameEvents.Move += OnMove;
                GameEvents.BattleDice += OnBattleDice;
                GameEvents.RewardCardSelected += OnRewardCardSelected;
                GameEvents.ShopCandidates += OnShopCandidates;
                GameEvents.RelicCandidates += OnRelicCandidates;
                GameEvents.RelicSelected += OnRelicSelected;
                GameEvents.RelicsSynced += OnRelicsSynced;

                _onBattleUpdate = b => RecordEvent("BattleUpdate", 0, null);
                _onHandChanged = (pid, cards) =>
                {
                    var extra = new Dictionary<string, object>();
                    try { extra["Count"] = cards == null ? 0 : cards.Count; } catch { }
                    RecordEvent("HandChanged", pid, extra);
                };
                GameEvents.BattleUpdate += _onBattleUpdate;
                GameEvents.HandChanged += _onHandChanged;

                // 订阅 SyncRoomS2C（先于游戏原回调 DealReconnectCache 触发）：
                // 断线重连后服务端会重推之前因报错未消费的同一个 sn，必须立刻清空 _answeredSn 避免吞窗。
                try
                {
                    _syncRoomSub = RpcCallbackHub.Subscribe<SyncRoomS2CRPC, SyncRoomS2C>(
                        OnSyncRoomS2C,
                        "McpBridgeMod");
                }
                catch { }

                GameEvents.StartAutoHook();
                _eventsSubscribed = true;
            }
            catch (Exception e)
            {
                Log.ReportCrash("AgentBridge/SubscribeEvents", e);
            }
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed) return;
            try { GameEvents.CardUsed -= OnCardUsed; } catch { }
            try { GameEvents.NoCard -= OnNoCard; } catch { }
            try { GameEvents.EffectCardUsed -= OnEffectCardUsed; } catch { }
            try { GameEvents.SkillUsed -= OnSkillUsed; } catch { }
            try { GameEvents.QuickCardUsed -= OnQuickCardUsed; } catch { }
            try { GameEvents.DiceResult -= OnDiceResult; } catch { }
            try { GameEvents.Move -= OnMove; } catch { }
            try { GameEvents.BattleDice -= OnBattleDice; } catch { }
            try { GameEvents.RewardCardSelected -= OnRewardCardSelected; } catch { }
            try { GameEvents.ShopCandidates -= OnShopCandidates; } catch { }
            try { GameEvents.RelicCandidates -= OnRelicCandidates; } catch { }
            try { GameEvents.RelicSelected -= OnRelicSelected; } catch { }
            try { GameEvents.RelicsSynced -= OnRelicsSynced; } catch { }
            if (_onBattleUpdate != null) { try { GameEvents.BattleUpdate -= _onBattleUpdate; } catch { } _onBattleUpdate = null; }
            if (_onHandChanged != null) { try { GameEvents.HandChanged -= _onHandChanged; } catch { } _onHandChanged = null; }
            if (_syncRoomSub != null) { try { _syncRoomSub.Dispose(); } catch { } _syncRoomSub = null; }
            _eventsSubscribed = false;
        }

        private void OnSyncRoomS2C(SyncRoomS2C model, int errId, bool isDispatch)
        {
            if (errId != 0 || model == null || model.Room == null) return;
            try
            {
                _tracker.ResetForReconnect();
                RecordEvent("SyncRoomReconnect", 0, Pack("RoomId", model.Room.Id, "State", model.Room.State.ToString()));
            }
            catch { }
        }

        private void RecordEvent(string type, long pid, IDictionary<string, object> extra)
        {
            if (_settings != null && !_settings.LogEvents) return;
            _journal.AddEvent(type, pid, extra);
        }

        private void OnCardUsed(long pid, int cardId, int remain) { RecordEvent("CardUsed", pid, Pack("CardId", cardId, "RemainHand", remain)); }
        private void OnNoCard(long pid) { RecordEvent("NoCard", pid, null); }
        private void OnEffectCardUsed(long pid, int cardId, int remain) { RecordEvent("EffectCardUsed", pid, Pack("CardId", cardId, "RemainHand", remain)); }
        private void OnSkillUsed(long pid, int skillId) { RecordEvent("SkillUsed", pid, Pack("SkillId", skillId)); }
        private void OnQuickCardUsed(long pid, int cardId, int origin) { RecordEvent("QuickCardUsed", pid, Pack("CardId", cardId, "OriginCardId", origin)); }
        private void OnDiceResult(long pid, int point, int max) { RecordEvent("DiceResult", pid, Pack("Point", point, "MaxPoint", max)); }
        private void OnMove(long pid, int steps, bool arrived)
        {
            RecordEvent("Move", pid, Pack("Steps", steps, "Arrived", arrived));
            // 仅在移动最终落位(arrived=true)时用 sn=0 清理 Move 窗口；
            // 中途单步/过怪后的 MoveS2C(arrived=false) 不得无条件清窗，否则若与下一处分叉的 5027 MoveOffer 竞态会误杀新窗口。
            // 单步已完成的旧 sn 会由 NoteAnswered / 5027 同 sn 回声 / PruneFinishedWindow(_finishSn) 精确清理。
            if (arrived)
                _tracker.OnMoved(pid, AgentBridgeLayout.NowMs());
        }
        private void OnBattleDice(long pid, int point) { RecordEvent("BattleDice", pid, Pack("Point", point)); }
        private void OnRewardCardSelected(long pid, int cardId)
        {
            RecordEvent("RewardCardSelected", pid, Pack("CardId", cardId));
            _tracker.OnRewardSelected(pid, cardId, AgentBridgeLayout.NowMs());
        }

        private void OnShopCandidates(long pid, IReadOnlyList<int> ids)
        {
            RecordEvent("ShopCandidates", pid, Pack("Candidates", Join(ids)));
        }

        private void OnRelicCandidates(long pid, IReadOnlyList<int> ids)
        {
            RecordEvent("RelicCandidates", pid, Pack("Candidates", Join(ids)));
        }

        private void OnRelicSelected(long pid, int relicId)
        {
            RecordEvent("RelicSelected", pid, Pack("RelicId", relicId));
            _tracker.OnRelicSelected(pid, relicId, AgentBridgeLayout.NowMs());
        }

        private void OnRelicsSynced(long pid, IReadOnlyList<int> ids)
        {
            RecordEvent("RelicsSynced", pid, Pack("Relics", Join(ids)));
        }

        private static Dictionary<string, object> Pack(string k1, object v1)
        {
            var d = new Dictionary<string, object>(2);
            d[k1] = v1;
            return d;
        }

        private static Dictionary<string, object> Pack(string k1, object v1, string k2, object v2)
        {
            var d = new Dictionary<string, object>(4);
            d[k1] = v1;
            d[k2] = v2;
            return d;
        }

        private static string Join(IReadOnlyList<int> ids)
        {
            if (ids == null) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(ids[i]);
            }
            return sb.ToString();
        }

        private long SelfIdReader()
        {
            try { return _probe != null ? _probe.SelfId : 0; }
            catch { return 0; }
        }

        // ============================== 状态采集（HTTP 按需 / 文件通道共用） ==============================

        private AgentState CaptureState(long now)
        {
            _stateSeq++;
            var st = _probe.Capture(ModVersion, _stateSeq, now);

            if (_wasInRoom && st.Units.Count == 0) _tracker.Reset();
            _wasInRoom = st.Units.Count > 0;
            _lastInBattle = st.InBattle;

            st.Counters.CommandsExecuted = _commandsExecuted;
            st.Counters.CommandsRejected = _commandsRejected;
            st.Counters.EventsLogged = _journal.EventsLogged;
            st.Counters.ActionsLogged = _journal.ActionsLogged;
            st.Counters.Ticks = _ticks;
            st.Counters.StateWrites = _stateWrites;

            st.Control = new AgentControl
            {
                EnableActions = _settings.EnableActions,
                PauseActions = _settings.PauseActions,
                DryRun = _settings.DryRun,
                ControlReadAtMs = _settings.ControlReadAtMs,
                ControlSource = _settings.ControlSource ?? (_settings.ControlFileApplied ? "control.json" : "config.json")
            };

            st.RecentActions = _journal.RecentSnapshot();
            return st;
        }

        // ============================== 旧版文件通道（默认关闭，仅按需兼容） ==============================

        private void PollCommands(long now)
        {
            string dir = AgentBridgeLayout.CommandsDir(_root);
            string[] files;
            try
            {
                if (!Directory.Exists(dir)) return;
                files = Directory.GetFiles(dir, "*.json");
            }
            catch { return; }
            if (files == null || files.Length == 0) return;

            Array.Sort(files, StringComparer.Ordinal);

            int handled = 0;
            for (int i = 0; i < files.Length; i++)
            {
                if (handled >= _settings.MaxCommandsPerTick) break;

                string file = files[i];
                long seq;
                string id;
                if (!AgentBridgeLayout.TryParseCommandFileName(Path.GetFileName(file), out seq, out id))
                {
                    TryDelete(file);
                    continue;
                }

                string json = AgentBridgeLayout.ReadAllTextOrNull(file);
                if (json == null) continue;

                BridgeCommand cmd;
                string error;
                BridgeResult result;
                if (!BridgeCommandParser.TryParse(json, out cmd, out error))
                {
                    result = BridgeResult.Failure(id, null, AgentBridgeLayout.Code.BadArgs, error);
                }
                else if (cmd.IssuedAtMs > 0 && now - cmd.IssuedAtMs > _settings.CommandTtlMs)
                {
                    result = BridgeResult.Failure(id, cmd.Tool, AgentBridgeLayout.Code.Expired,
                        "命令已过期(" + (now - cmd.IssuedAtMs) + "ms > TTL " + _settings.CommandTtlMs + "ms), 未执行");
                }
                else
                {
                    result = _runner.Execute(cmd);
                }

                if (result.Ok) _commandsExecuted++; else _commandsRejected++;
                WriteResult(result);
                TryDelete(file);
                handled++;
            }
        }

        private void WriteResult(BridgeResult result)
        {
            try
            {
                string path = AgentBridgeLayout.ResultPath(_root, result.Id);
                AgentBridgeLayout.WriteAtomic(path, result.ToJson());
            }
            catch { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private void WriteState(bool force)
        {
            try
            {
                var st = CaptureState(AgentBridgeLayout.NowMs());
                st.Counters.StateWrites = _stateWrites + 1;
                AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.StatePath(_root), CesiumJson.SerializePretty(st));
                _stateWrites++;
            }
            catch (Exception e)
            {
                if (force) Log.ReportCrash("AgentBridge/WriteState", e);
            }
        }

        private void WriteHeartbeat()
        {
            try
            {
                var d = new Dictionary<string, object>(16);
                d[AgentBridgeLayout.BridgeField.Schema] = AgentBridgeLayout.SchemaVersion;
                d[AgentBridgeLayout.BridgeField.ModVersion] = ModVersion;
                d[AgentBridgeLayout.BridgeField.SdkVersion] = SdkVersionText();
                d[AgentBridgeLayout.BridgeField.ProcessId] = CurrentProcessId();
                d[AgentBridgeLayout.BridgeField.StartedAtMs] = _startedAtMs;
                d[AgentBridgeLayout.BridgeField.LastTickMs] = AgentBridgeLayout.NowMs();
                d[AgentBridgeLayout.BridgeField.TickCount] = _ticks;
                d[AgentBridgeLayout.BridgeField.StateSeq] = _stateSeq;
                d[AgentBridgeLayout.BridgeField.AgentDir] = _root;
                d[AgentBridgeLayout.BridgeField.Scene] = SafeSceneName();
                d[AgentBridgeLayout.BridgeField.InRoom] = _wasInRoom;
                d[AgentBridgeLayout.BridgeField.InBattle] = _lastInBattle;
                d[AgentBridgeLayout.BridgeField.CommandsExecuted] = _commandsExecuted;
                d[AgentBridgeLayout.BridgeField.CommandsRejected] = _commandsRejected;

                AgentBridgeLayout.WriteAtomic(AgentBridgeLayout.BridgePath(_root), CesiumJson.Serialize(d));
            }
            catch { }
        }

        private string SafeSceneName()
        {
            try { return SceneService.GetActiveSceneName(); } catch { return null; }
        }

        private static string SdkVersionText()
        {
            try { return typeof(GameActions).Assembly.GetName().Version.ToString(); }
            catch { return "unknown"; }
        }

        private static int _cachedPid = -1;

        private static int CurrentProcessId()
        {
            if (_cachedPid >= 0) return _cachedPid;
            int pid = TryParsePidFromEnv();
            if (pid <= 0) pid = TryReadPidViaReflection();
            _cachedPid = pid > 0 ? pid : 0;
            return _cachedPid;
        }

        private static int TryParsePidFromEnv()
        {
            try
            {
                string direct = Environment.GetEnvironmentVariable("CESIUM_PID");
                if (int.TryParse(direct, out int directPid) && directPid > 0) return directPid;

                // 原生加载器会在启动时写入 CESIUM_SHELL_PIPE=\\.\pipe\cesium-shell-<pid>
                string pipe = Environment.GetEnvironmentVariable("CESIUM_SHELL_PIPE");
                if (!string.IsNullOrEmpty(pipe))
                {
                    int dash = pipe.LastIndexOf('-');
                    if (dash >= 0 && dash + 1 < pipe.Length
                        && int.TryParse(pipe.Substring(dash + 1), out int pipePid) && pipePid > 0)
                        return pipePid;
                }

                // 兜底从 CESIUM_LOG_FILE（cesium-loader-<date>-<time>-<pid>.log）解析 PID
                string logFile = Environment.GetEnvironmentVariable("CESIUM_LOG_FILE");
                if (!string.IsNullOrEmpty(logFile))
                {
                    string stem = Path.GetFileNameWithoutExtension(logFile);
                    if (!string.IsNullOrEmpty(stem))
                    {
                        int dash = stem.LastIndexOf('-');
                        if (dash >= 0 && dash + 1 < stem.Length
                            && int.TryParse(stem.Substring(dash + 1), out int logPid) && logPid > 0)
                            return logPid;
                    }
                }
            }
            catch { }
            return 0;
        }

        private static int TryReadPidViaReflection()
        {
            try
            {
                // System.Diagnostics.Process 在国际服已被 AOT 裁剪，禁止静态直接引用；
                // 仅在环境变量缺失（如本地离线测试）时通过反射尽力读取。
                var procType = CesiumLoader.SDK.Runtime.RuntimeAssemblyService.FindType("System.Diagnostics.Process")
                    ?? Type.GetType("System.Diagnostics.Process, System");
                var getCurrent = procType?.GetMethod("GetCurrentProcess", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                var current = getCurrent?.Invoke(null, null);
                var idProp = procType?.GetProperty("Id", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (current != null && idProp != null && idProp.GetValue(current, null) is int id && id > 0)
                    return id;
            }
            catch { }
            return 0;
        }

        private void Maintain(long now)
        {
            try
            {
                string results = AgentBridgeLayout.ResultsDir(_root);
                if (Directory.Exists(results))
                {
                    foreach (var f in Directory.GetFiles(results, "*.json"))
                    {
                        try
                        {
                            long written = File.GetLastWriteTimeUtc(f).Ticks / TimeSpan.TicksPerMillisecond;
                            if (now - written > _settings.ResultRetentionMs) File.Delete(f);
                        }
                        catch { }
                    }
                }

                string commands = AgentBridgeLayout.CommandsDir(_root);
                if (Directory.Exists(commands))
                {
                    foreach (var f in Directory.GetFiles(commands, "*.tmp"))
                    {
                        try
                        {
                            long written = File.GetLastWriteTimeUtc(f).Ticks / TimeSpan.TicksPerMillisecond;
                            if (now - written > 60000) File.Delete(f);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
    }
}
