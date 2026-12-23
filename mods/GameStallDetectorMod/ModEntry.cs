using System;
using CesiumLoader.SDK;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using UnityEngine;

namespace GameStallDetectorMod
{
    /// <summary>入口。原生加载器调用 <c>GameStallDetectorMod.ModEntry.Main()</c>。</summary>
    public static class ModEntry
    {
        public static void Main()
        {
            ModBase.Run(new GameStallDetectorModule(), delayMs: 0);
        }
    }

    /// <summary>
    /// 游戏层软卡死监测模组（只读无副作用）：
    ///   1. 监测 Core.Net.RPCMsgManager._OnPushRPCMsg 单消费者推送队列是否阻塞；
    ///   2. 监测上行 C2S 请求 callBackList 是否超时悬空；
    ///   3. 监测局内对局状态停滞、战斗状态滞留及“轮到自己但无操作入口”的僵尸态；
    ///   4. 捕获 Unity / UniTask 未处理异常并写入按进程/多开档案隔离的独立日志文件；
    ///   5. 支持快捷键（默认 F9）手动立即导出一份完整诊断快照。
    /// </summary>
    public sealed class GameStallDetectorModule : ModBase
    {
        private readonly GameStateProbe _probe = new GameStateProbe();
        private readonly StallDetectorEngine _engine = new StallDetectorEngine();

        private ModConfig _config;
        private string _reportPath;
        private AsyncReportLogSink _logSink;
        private bool _enabled = GameStallConfigDocs.DefaultEnabled;
        private int _pollIntervalMs = GameStallConfigDocs.DefaultPollIntervalMs;
        private int _maxRecentEvents = GameStallConfigDocs.DefaultMaxRecentEvents;
        private bool _captureUnityExceptions = GameStallConfigDocs.DefaultCaptureUnityExceptions;
        private bool _captureUnityAllLogs = GameStallConfigDocs.DefaultCaptureUnityAllLogs;
        private bool _notifyInGame = GameStallConfigDocs.DefaultNotifyInGame;
        private KeyCode _dumpKey = KeyCode.F9;
        private bool _dumpKeyEnabled = true;

        private DateTime _lastPollUtc = DateTime.MinValue;
        private DateTime _lastExceptionWriteUtc = DateTime.MinValue;
        private string _lastExceptionSignature = "";
        private int _alertCount;
        private int _manualDumpCount;
        private bool _eventsSubscribed;

        public override string Name => "游戏卡死监测";

        public override string Version => "1.0.2";

        public override void OnInitialize()
        {
            _config = Config;
            _reportPath = StallReportWriter.ResolveReportPath();
            _logSink = new AsyncReportLogSink(_reportPath);
            _logSink.Start();
            LoadConfig(isInitial: true);

            SubscribeGameEvents();
            ApplyExceptionCaptureSetting();

            Log.Info(string.Format(
                "游戏卡死监测已就绪: enabled={0}, poll={1}ms, dumpKey={2}, captureAllLogs={3}, report={4}",
                _enabled, _pollIntervalMs,
                !_dumpKeyEnabled ? "(disabled)" : (MobilePlatform.IsMobile ? _dumpKey + "(mobile-skipped)" : _dumpKey.ToString()),
                _captureUnityAllLogs, _reportPath));
        }

        public override void OnConfigChanged()
        {
            LoadConfig(isInitial: false);
            ApplyExceptionCaptureSetting();
            Log.Info(string.Format(
                "游戏卡死监测配置已热重载: enabled={0}, poll={1}ms, dumpKey={2}, captureEx={3}",
                _enabled, _pollIntervalMs, _dumpKeyEnabled ? _dumpKey.ToString() : "(disabled)", _captureUnityExceptions));
        }

        public override void OnUpdate()
        {
            if (!_enabled) return;

            try
            {
                if (_dumpKeyEnabled &&
                    !MobilePlatform.IsMobile &&
                    InputService.IsKeyPressed(_dumpKey) &&
                    !UiService.ShouldBlockGameInput &&
                    !FairyGuiHelper.IsAnyTextInputFocused())
                {
                    DumpManualSnapshot();
                }

                DateTime now = DateTime.UtcNow;
                if ((now - _lastPollUtc).TotalMilliseconds < _pollIntervalMs)
                    return;
                _lastPollUtc = now;

                var snap = _probe.Capture(includeTopUi: false);
                var eval = _engine.Evaluate(snap);

                for (int i = 0; i < eval.Alerts.Count; i++)
                    HandleStallAlert(eval.Alerts[i]);

                for (int i = 0; i < eval.Recoveries.Count; i++)
                    HandleStallRecovery(eval.Recoveries[i]);
            }
            catch (Exception e)
            {
                Log.ReportCrash("OnUpdate", e);
            }
        }

        public override void OnUnload()
        {
            _probe.UninstallExceptionHooks();
            UnsubscribeGameEvents();
            try { _logSink?.StopAndFlush(); }
            catch { }
            Log.Info(string.Format(
                "游戏卡死监测已卸载（累计告警 {0} 次，手动快照 {1} 次）",
                _alertCount, _manualDumpCount));
        }

        private void LoadConfig(bool isInitial)
        {
            if (_config == null) return;

            if (isInitial)
            {
                GameStallConfigDocs.Populate(_config);
                _config.SaveIfDirty();
            }

            _enabled = _config.GetBool("enabled", GameStallConfigDocs.DefaultEnabled);
            _pollIntervalMs = Clamp(_config.GetInt("pollIntervalMs", GameStallConfigDocs.DefaultPollIntervalMs), 200, 5000);
            _maxRecentEvents = Clamp(_config.GetInt("maxRecentEvents", GameStallConfigDocs.DefaultMaxRecentEvents), 10, 500);
            _captureUnityExceptions = _config.GetBool("captureUnityExceptions", GameStallConfigDocs.DefaultCaptureUnityExceptions);
            _captureUnityAllLogs = _config.GetBool("captureUnityAllLogs", GameStallConfigDocs.DefaultCaptureUnityAllLogs);
            _notifyInGame = _config.GetBool("notifyInGame", GameStallConfigDocs.DefaultNotifyInGame);

            string rawKey = (_config.GetString("dumpKey", GameStallConfigDocs.DefaultDumpKey) ?? "").Trim();
            if (rawKey.Length == 0)
            {
                _dumpKeyEnabled = false;
            }
            else
            {
                _dumpKey = ParseKey(rawKey, KeyCode.F9);
                _dumpKeyEnabled = _dumpKey != KeyCode.None;
            }

            _engine.UpdateOptions(new StallDetectorOptions
            {
                PushQueueStallSeconds = Clamp(_config.GetInt("pushQueueStallSeconds", GameStallConfigDocs.DefaultPushQueueStallSeconds), 3, 120),
                PendingRpcTimeoutSeconds = Clamp(_config.GetInt("pendingRpcTimeoutSeconds", GameStallConfigDocs.DefaultPendingRpcTimeoutSeconds), 5, 120),
                MatchSilenceSeconds = Clamp(_config.GetInt("matchSilenceSeconds", GameStallConfigDocs.DefaultMatchSilenceSeconds), 10, 300),
                SelfTurnZombieSeconds = Clamp(_config.GetInt("selfTurnZombieSeconds", GameStallConfigDocs.DefaultSelfTurnZombieSeconds), 5, 120),
                AlertCooldownSeconds = Clamp(_config.GetInt("alertCooldownSeconds", GameStallConfigDocs.DefaultAlertCooldownSeconds), 5, 300),
                MaxRecentEvents = _maxRecentEvents,
            });
        }

        private void ApplyExceptionCaptureSetting()
        {
            if (_enabled && (_captureUnityExceptions || _captureUnityAllLogs))
            {
                _probe.InstallExceptionHooks(
                    _captureUnityExceptions ? (Action<string, string, string>)OnRuntimeExceptionCaptured : null,
                    _captureUnityAllLogs ? (Action<string, string>)OnRuntimeDebugLogCaptured : null,
                    _captureUnityAllLogs);
            }
            else
            {
                _probe.UninstallExceptionHooks();
            }
        }

        private void OnRuntimeDebugLogCaptured(string source, string message)
        {
            try
            {
                string line = StallReportWriter.FormatDebugLogLine(DateTime.UtcNow, source, message);
                _logSink?.EnqueueDebug(line);
            }
            catch { }
        }

        private void OnRuntimeExceptionCaptured(string source, string message, string stackTrace)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                string sig = source + "|" + message;
                // 2 秒内完全相同的异常消息去重，防止每帧报错把磁盘写爆
                if (string.Equals(sig, _lastExceptionSignature, StringComparison.Ordinal) &&
                    (now - _lastExceptionWriteUtc).TotalSeconds < 2.0)
                    return;

                _lastExceptionSignature = sig;
                _lastExceptionWriteUtc = now;

                // 绝不在此回调里获取游戏内部锁（防 AB-BA 死锁）；直接复用引擎最近一次轮询记录的队首上下文
                var rec = _engine.RecordException(now, source, message, stackTrace);
                string block = StallReportWriter.FormatExceptionLine(rec);
                _logSink?.EnqueuePriority(block);
            }
            catch { }
        }

        private void HandleStallAlert(StallAlert alert)
        {
            _alertCount++;
            // 触发告警时再采一次含顶层 UI 的完整快照（避免常态每 500ms 遍历 UI 树）
            var fullSnap = _probe.Capture(includeTopUi: true);
            CopyTrackedPendingDurations(alert.Snapshot, fullSnap);
            string report = StallReportWriter.FormatSnapshotReport(
                "软卡死告警: " + alert.Title,
                alert.Summary,
                fullSnap,
                _engine.GetRecentEvents(),
                _engine.GetRecentExceptions(),
                alert.CorrelatedException,
                _maxRecentEvents);

            _logSink?.EnqueuePriority(report);
            Log.Warn("[软卡死] " + alert.Title + " — " + alert.Summary);

            if (_notifyInGame)
                UiService.Notify("疑似卡死: " + alert.Title + "（已写入诊断日志）", UiNotificationLevel.Warning, 4f, Context);
        }

        private static void CopyTrackedPendingDurations(GameRuntimeSnapshot source, GameRuntimeSnapshot target)
        {
            if (source == null || target == null || source.PendingCalls == null || target.PendingCalls == null)
                return;

            for (int i = 0; i < target.PendingCalls.Count; i++)
            {
                var dst = target.PendingCalls[i];
                for (int j = 0; j < source.PendingCalls.Count; j++)
                {
                    var src = source.PendingCalls[j];
                    if (src.UpSn == dst.UpSn && src.CmdId == dst.CmdId)
                    {
                        dst.TrackedSeconds = src.TrackedSeconds;
                        break;
                    }
                }
            }
        }

        private void HandleStallRecovery(StallRecovery recovery)
        {
            string msg = string.Format("卡死已恢复: {0}（累计停滞 {1:F1}s）", recovery.PreviousKind, recovery.TotalStalledSeconds);
            Log.Info("[软卡死] " + msg);
            _logSink?.EnqueuePriority(string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [RECOVERED] {1}\r\n\r\n", DateTime.Now, msg));
        }

        private void DumpManualSnapshot()
        {
            _manualDumpCount++;
            var fullSnap = _probe.Capture(includeTopUi: true);
            string report = StallReportWriter.FormatSnapshotReport(
                "手动快照 (" + _dumpKey + ")",
                "玩家手动触发游戏层状态抓拍",
                fullSnap,
                _engine.GetRecentEvents(),
                _engine.GetRecentExceptions(),
                null,
                _maxRecentEvents);

            _logSink?.EnqueuePriority(report);
            int written = _logSink != null ? _logSink.FlushOnce() : 0;
            bool ok = written > 0;
            Log.Info("已写入手动软卡死快照 (" + (ok ? _reportPath : "已排队等待写入") + ")");
            if (_notifyInGame)
                UiService.Notify("已导出卡死状态快照", UiNotificationLevel.Success, 2.5f, Context);
        }

        private void SubscribeGameEvents()
        {
            if (_eventsSubscribed) return;
            _eventsSubscribed = true;

            GameEvents.RawAction += OnRawAction;
            GameEvents.Move += OnMove;
            GameEvents.BattlePhaseChanged += OnBattlePhaseChanged;
            GameEvents.DiceResult += OnDiceResult;
            GameEvents.CardUsed += OnCardUsed;
            GameEvents.EffectCardUsed += OnEffectCardUsed;
            GameEvents.SkillUsed += OnSkillUsed;
            GameEvents.StartAutoHook();
        }

        private void UnsubscribeGameEvents()
        {
            if (!_eventsSubscribed) return;
            _eventsSubscribed = false;

            GameEvents.RawAction -= OnRawAction;
            GameEvents.Move -= OnMove;
            GameEvents.BattlePhaseChanged -= OnBattlePhaseChanged;
            GameEvents.DiceResult -= OnDiceResult;
            GameEvents.CardUsed -= OnCardUsed;
            GameEvents.EffectCardUsed -= OnEffectCardUsed;
            GameEvents.SkillUsed -= OnSkillUsed;
        }

        private void OnRawAction(RawActionEvent ev)
        {
            // RawAction 在网络线程触发：绝不碰 Unity API，只做线程安全记录
            _engine.RecordGameEvent(DateTime.UtcNow, "RawAction",
                string.Format("cmd={0} pid={1} sn={2}", ev.Id, ev.PlayerId, ev.Sn));
        }

        private void OnMove(long playerId, int steps, bool arrived)
        {
            _engine.RecordGameEvent(DateTime.UtcNow, "Move",
                string.Format("pid={0} steps={1} arrived={2}", playerId, steps, arrived));
        }

        private void OnBattlePhaseChanged(party.model.Battle battle, BattlePhase phase)
        {
            long bid = battle != null ? battle.BattleId : 0;
            _engine.RecordGameEvent(DateTime.UtcNow, "BattlePhase",
                string.Format("battle={0} phase={1}", bid, phase));
        }

        private void OnDiceResult(long playerId, int dice, int total)
        {
            _engine.RecordGameEvent(DateTime.UtcNow, "Dice",
                string.Format("pid={0} dice={1} total={2}", playerId, dice, total));
        }

        private void OnCardUsed(long playerId, int cardId, int remain)
        {
            _engine.RecordGameEvent(DateTime.UtcNow, "BattleCard",
                string.Format("pid={0} card={1} remain={2}", playerId, cardId, remain));
        }

        private void OnEffectCardUsed(long playerId, int cardId, int remain)
        {
            _engine.RecordGameEvent(DateTime.UtcNow, "EffectCard",
                string.Format("pid={0} card={1} remain={2}", playerId, cardId, remain));
        }

        private void OnSkillUsed(long playerId, int skillId)
        {
            _engine.RecordGameEvent(DateTime.UtcNow, "Skill",
                string.Format("pid={0} skill={1}", playerId, skillId));
        }

        private static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static KeyCode ParseKey(string name, KeyCode fallback)
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            try
            {
                KeyCode parsed;
                return Enum.TryParse(name, true, out parsed) ? parsed : fallback;
            }
            catch
            {
                return fallback;
            }
        }
    }
}
