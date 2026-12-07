using System;
using System.Collections.Generic;

namespace GameStallDetectorMod
{
    /// <summary>
    /// 纯逻辑游戏软卡死检测引擎（不依赖 Unity/游戏对象，便于离线单测）。
    /// 所有计时严格基于传入的 <see cref="GameRuntimeSnapshot.UtcNow"/>（真实时间，不受 timeScale 缩放）。
    /// </summary>
    public sealed class StallDetectorEngine
    {
        private const int MaxRecentExceptions = 20;
        private const int CorrelatedExceptionWindowSeconds = 15;

        private readonly object _sync = new object();
        private readonly Queue<RecordedGameEvent> _recentEvents = new Queue<RecordedGameEvent>();
        private readonly Queue<CapturedExceptionRecord> _recentExceptions = new Queue<CapturedExceptionRecord>();

        private readonly Dictionary<long, DateTime> _pendingFirstSeenUtc = new Dictionary<long, DateTime>();
        private readonly Dictionary<StallKind, DateTime> _lastAlertUtc = new Dictionary<StallKind, DateTime>();
        private readonly Dictionary<StallKind, DateTime> _activeStallsStartUtc = new Dictionary<StallKind, DateTime>();

        private StallDetectorOptions _options;

        // 推送队列队首追踪
        private PushQueueEntrySnapshot _lastPushHead;
        private DateTime _pushHeadSinceUtc;

        // 对局推进追踪
        private long _trackedRoomId;
        private DateTime _lastMatchProgressUtc;
        private string _lastMatchFingerprint;

        // 自己回合僵尸态追踪
        private DateTime? _selfTurnZombieSinceUtc;

        // 战斗状态滞留追踪（例如 FightStatus=true 但推送队列与活跃计时器均为空）
        private DateTime? _fightStuckSinceUtc;

        // 最近一次游戏层事件推进时间（来自 GameEvents）
        private DateTime _lastExternalActivityUtc;
        private int _lastSeenPushHeadCmdId;
        private int _lastSeenPushQueueCount;

        public StallDetectorEngine(StallDetectorOptions options = null)
        {
            _options = options ?? new StallDetectorOptions();
        }

        public void UpdateOptions(StallDetectorOptions options)
        {
            if (options == null) return;
            lock (_sync)
            {
                _options = options;
                int limit = Math.Max(10, _options.MaxRecentEvents);
                while (_recentEvents.Count > limit)
                    _recentEvents.Dequeue();
            }
        }

        /// <summary>记录一条来自 GameEvents 的对局事件（线程安全，可从网络线程调用）。</summary>
        public void RecordGameEvent(DateTime utcNow, string kind, string detail)
        {
            lock (_sync)
            {
                _lastExternalActivityUtc = utcNow;
                if (_trackedRoomId > 0)
                    _lastMatchProgressUtc = utcNow;

                _recentEvents.Enqueue(new RecordedGameEvent
                {
                    UtcTime = utcNow,
                    Kind = kind ?? "",
                    Detail = detail ?? "",
                });
                int limit = Math.Max(10, _options.MaxRecentEvents);
                while (_recentEvents.Count > limit)
                    _recentEvents.Dequeue();
            }
        }

        /// <summary>记录一条 Unity/UniTask 未捕获异常（线程安全）。</summary>
        public CapturedExceptionRecord RecordException(
            DateTime utcNow,
            string source,
            string message,
            string stackTrace,
            int? livePushHeadCmdId = null,
            int? livePushQueueCount = null)
        {
            var rec = new CapturedExceptionRecord
            {
                UtcTime = utcNow,
                Source = source ?? "",
                Message = message ?? "",
                StackTrace = stackTrace ?? "",
                SuspectOrigin = StackSuspectClassifier.Classify(stackTrace, message),
            };

            lock (_sync)
            {
                rec.ActivePushHeadCmdId = livePushHeadCmdId ?? _lastSeenPushHeadCmdId;
                rec.ActivePushQueueCount = livePushQueueCount ?? _lastSeenPushQueueCount;
                _recentExceptions.Enqueue(rec);
                while (_recentExceptions.Count > MaxRecentExceptions)
                    _recentExceptions.Dequeue();
            }

            return rec;
        }

        public List<RecordedGameEvent> GetRecentEvents()
        {
            lock (_sync)
            {
                return new List<RecordedGameEvent>(_recentEvents);
            }
        }

        public List<CapturedExceptionRecord> GetRecentExceptions()
        {
            lock (_sync)
            {
                return new List<CapturedExceptionRecord>(_recentExceptions);
            }
        }

        public StallEvaluationResult Evaluate(GameRuntimeSnapshot snapshot)
        {
            var result = new StallEvaluationResult();
            if (snapshot == null) return result;

            lock (_sync)
            {
                DateTime now = snapshot.UtcNow;
                _lastSeenPushHeadCmdId = snapshot.PushQueueHead != null ? snapshot.PushQueueHead.CmdId : 0;
                _lastSeenPushQueueCount = snapshot.PushQueueCount;

                EvaluatePushQueue(snapshot, now, result);
                EvaluatePendingRpcs(snapshot, now, result);
                EvaluateMatchProgress(snapshot, now, result);
            }

            return result;
        }

        private void EvaluatePushQueue(GameRuntimeSnapshot s, DateTime now, StallEvaluationResult result)
        {
            if (s.PushQueueCount <= 0 || s.PushQueueHead == null)
            {
                _lastPushHead = null;
                _pushHeadSinceUtc = default;
                TryResolveStall(StallKind.PushQueueBlocked, now, result);
                TryResolveStall(StallKind.PushQueueHeadSlow, now, result);
                return;
            }

            if (_lastPushHead == null || !_lastPushHead.SameHeadAs(s.PushQueueHead))
            {
                _lastPushHead = new PushQueueEntrySnapshot
                {
                    CmdId = s.PushQueueHead.CmdId,
                    DownSn = s.PushQueueHead.DownSn,
                    UpSn = s.PushQueueHead.UpSn,
                    ErrId = s.PushQueueHead.ErrId,
                };
                _pushHeadSinceUtc = now;
                if (s.InMatch) _lastMatchProgressUtc = now;
                TryResolveStall(StallKind.PushQueueBlocked, now, result);
                TryResolveStall(StallKind.PushQueueHeadSlow, now, result);
                return;
            }

            double stalledSec = (now - _pushHeadSinceUtc).TotalSeconds;
            int threshold = Math.Max(3, _options.PushQueueStallSeconds);

            if (s.PushQueueCount >= 2 && stalledSec >= threshold)
            {
                TryResolveStall(StallKind.PushQueueHeadSlow, now, result);
                var corr = FindCorrelatedException(now, s.PushQueueHead.CmdId);
                string title = "推送队列阻塞";
                string summary = string.Format(
                    "队首 CMDID={0} (DownSn={1}) 已停滞 {2:F1}s，队列积压 {3} 条消息（后续推送已全部排队卡死）",
                    s.PushQueueHead.CmdId, s.PushQueueHead.DownSn, stalledSec, s.PushQueueCount);
                if (corr != null)
                    summary += "；关联异常=" + corr.SuspectOrigin + ": " + ShortText(corr.Message, 80);

                EmitOrUpdateStall(StallKind.PushQueueBlocked, title, summary, stalledSec, _pushHeadSinceUtc, now, s, corr, result);
            }
            else if (s.PushQueueCount == 1 && stalledSec >= threshold)
            {
                var corr = FindCorrelatedException(now, s.PushQueueHead.CmdId);
                // 单条队首在没有积压时，放宽到 1.5 倍阈值（或有关联异常立即报），降低长过场误报
                double singleThreshold = corr != null ? threshold : threshold * 1.5;
                if (stalledSec >= singleThreshold)
                {
                    string title = "推送队首长时间未完成";
                    string summary = string.Format(
                        "单条推送 CMDID={0} (DownSn={1}) 已持续 {2:F1}s 未完成消费",
                        s.PushQueueHead.CmdId, s.PushQueueHead.DownSn, stalledSec);
                    if (corr != null)
                        summary += "；关联异常=" + corr.SuspectOrigin + ": " + ShortText(corr.Message, 80);

                    EmitOrUpdateStall(StallKind.PushQueueHeadSlow, title, summary, stalledSec, _pushHeadSinceUtc, now, s, corr, result);
                }
            }
        }

        private void EvaluatePendingRpcs(GameRuntimeSnapshot s, DateTime now, StallEvaluationResult result)
        {
            var seenNow = new HashSet<long>();
            PendingRpcSnapshot worst = null;
            double worstSec = 0;

            if (s.PendingCalls != null)
            {
                for (int i = 0; i < s.PendingCalls.Count; i++)
                {
                    var item = s.PendingCalls[i];
                    if (item == null || item.IsCompleted) continue;

                    seenNow.Add(item.UpSn);
                    DateTime firstSeen;
                    if (!_pendingFirstSeenUtc.TryGetValue(item.UpSn, out firstSeen))
                    {
                        firstSeen = now;
                        _pendingFirstSeenUtc[item.UpSn] = firstSeen;
                    }

                    double sec = (now - firstSeen).TotalSeconds;
                    item.TrackedSeconds = sec;
                    if (sec > worstSec)
                    {
                        worstSec = sec;
                        worst = item;
                    }
                }
            }

            // 清理已完成的 UPSN
            if (_pendingFirstSeenUtc.Count > seenNow.Count)
            {
                var staleKeys = new List<long>();
                foreach (var kv in _pendingFirstSeenUtc)
                {
                    if (!seenNow.Contains(kv.Key)) staleKeys.Add(kv.Key);
                }
                for (int i = 0; i < staleKeys.Count; i++)
                    _pendingFirstSeenUtc.Remove(staleKeys[i]);
            }

            int timeoutSec = Math.Max(5, _options.PendingRpcTimeoutSeconds);
            if (worst != null && (worstSec >= timeoutSec || worst.IsTimeOut))
            {
                DateTime startUtc = _pendingFirstSeenUtc.TryGetValue(worst.UpSn, out var fs) ? fs : now;
                string title = "上行 RPC 响应超时";
                string summary = string.Format(
                    "上行请求 CMDID={0} (UpSn={1}) 已悬空 {2:F1}s（IsTimeOut={3}，当前未完成请求总数={4}，网络连通={5}）",
                    worst.CmdId, worst.UpSn, worstSec, worst.IsTimeOut, s.PendingCallCount, s.IsConnected);
                EmitOrUpdateStall(StallKind.PendingRpcTimeout, title, summary, worstSec, startUtc, now, s, null, result);
            }
            else
            {
                TryResolveStall(StallKind.PendingRpcTimeout, now, result);
            }
        }

        private void EvaluateMatchProgress(GameRuntimeSnapshot s, DateTime now, StallEvaluationResult result)
        {
            // 不在对局中、或明确处于断网/重连阶段：重置局内状态机监控，避免误报
            if (!s.InMatch || (s.NetAvailable && (!s.IsConnected || s.IsReconnecting)))
            {
                _trackedRoomId = 0;
                _lastMatchFingerprint = null;
                _selfTurnZombieSinceUtc = null;
                _fightStuckSinceUtc = null;
                TryResolveStall(StallKind.SelfTurnZombie, now, result);
                TryResolveStall(StallKind.MatchSilence, now, result);
                TryResolveStall(StallKind.FightStateStuck, now, result);
                return;
            }

            if (_trackedRoomId != s.RoomId)
            {
                _trackedRoomId = s.RoomId;
                _lastMatchProgressUtc = now;
                _lastMatchFingerprint = BuildMatchFingerprint(s);
                _selfTurnZombieSinceUtc = null;
                _fightStuckSinceUtc = null;
                TryResolveStall(StallKind.SelfTurnZombie, now, result);
                TryResolveStall(StallKind.MatchSilence, now, result);
                TryResolveStall(StallKind.FightStateStuck, now, result);
                return;
            }

            if (_lastExternalActivityUtc > _lastMatchProgressUtc)
                _lastMatchProgressUtc = _lastExternalActivityUtc;

            string fp = BuildMatchFingerprint(s);
            if (!string.Equals(fp, _lastMatchFingerprint, StringComparison.Ordinal))
            {
                _lastMatchFingerprint = fp;
                _lastMatchProgressUtc = now;
            }

            // 1) 轮到自己但既没有活跃 OperationTimer 也没有可交互 PlayerAction，且推送队列为空
            bool isNoAction = string.IsNullOrEmpty(s.PlayerAction) ||
                              string.Equals(s.PlayerAction, "NONE", StringComparison.OrdinalIgnoreCase);
            bool looksLikeSelfZombie = s.IsSelfTurn && s.ActiveTimerCount == 0 && isNoAction && s.PushQueueCount == 0;
            if (looksLikeSelfZombie)
            {
                if (_selfTurnZombieSinceUtc == null) _selfTurnZombieSinceUtc = now;
                double zombieSec = (now - _selfTurnZombieSinceUtc.Value).TotalSeconds;
                if (zombieSec >= Math.Max(5, _options.SelfTurnZombieSeconds))
                {
                    var corr = FindCorrelatedException(now, 0);
                    string title = "轮到自己但无操作入口";
                    string summary = string.Format(
                        "当前回合归属自己（{0}），但已连续 {1:F1}s 无活跃操作计时器且 PlayerAction={2}、推送队列=0（疑似卡回合/卡操作弹窗）",
                        FormatPlayer(s.CurPlayerNick, s.CurPlayerId), zombieSec, string.IsNullOrEmpty(s.PlayerAction) ? "NONE" : s.PlayerAction);
                    if (corr != null)
                        summary += "；关联异常=" + corr.SuspectOrigin + ": " + ShortText(corr.Message, 80);

                    EmitOrUpdateStall(StallKind.SelfTurnZombie, title, summary, zombieSec, _selfTurnZombieSinceUtc.Value, now, s, corr, result);
                }
            }
            else
            {
                _selfTurnZombieSinceUtc = null;
                TryResolveStall(StallKind.SelfTurnZombie, now, result);
            }

            // 2) 战斗标志滞留：FightStatus=true 且推送队列为空、无活跃倒计时，持续超阈值
            bool looksLikeFightStuck = s.FightStatus && s.PushQueueCount == 0 && s.ActiveTimerCount == 0;
            if (looksLikeFightStuck)
            {
                if (_fightStuckSinceUtc == null) _fightStuckSinceUtc = now;
                double fightSec = (now - _fightStuckSinceUtc.Value).TotalSeconds;
                int fightThreshold = Math.Max(8, _options.SelfTurnZombieSeconds);
                if (fightSec >= fightThreshold)
                {
                    var corr = FindCorrelatedException(now, 0);
                    string title = "战斗状态滞留";
                    string summary = string.Format(
                        "FightStatus 持续为 true 已 {0:F1}s（FightType={1}，BattlePhase={2}），但推送队列与操作计时器均为空",
                        fightSec, s.FightType, s.BattlePhase);
                    EmitOrUpdateStall(StallKind.FightStateStuck, title, summary, fightSec, _fightStuckSinceUtc.Value, now, s, corr, result);
                }
            }
            else
            {
                _fightStuckSinceUtc = null;
                TryResolveStall(StallKind.FightStateStuck, now, result);
            }

            // 3) 局内长时间零推进（非阻塞型软卡死，例如卡 1P 拖到服务端超时）
            // 如果已经在报告更具体的 PushQueueBlocked 或 SelfTurnZombie，就不叠加重复的 MatchSilence 告警
            bool hasSpecificStall = _activeStallsStartUtc.ContainsKey(StallKind.PushQueueBlocked) ||
                                    _activeStallsStartUtc.ContainsKey(StallKind.SelfTurnZombie) ||
                                    _activeStallsStartUtc.ContainsKey(StallKind.FightStateStuck);

            double silenceSec = (now - _lastMatchProgressUtc).TotalSeconds;
            int silenceThreshold = Math.Max(10, _options.MatchSilenceSeconds);
            if (!hasSpecificStall && silenceSec >= silenceThreshold)
            {
                var corr = FindCorrelatedException(now, 0);
                string title = "局内状态长时间无推进";
                string summary = string.Format(
                    "对局中（Room={0}，当前行动={1}）已连续 {2:F1}s 无任何对局事件或状态变化（计时器={3}，推送队列={4}，timeScale={5:F1}x）",
                    s.RoomId, FormatPlayer(s.CurPlayerNick, s.CurPlayerId), silenceSec, s.ActiveTimerCount, s.PushQueueCount, s.TimeScale);
                if (corr != null)
                    summary += "；近期异常=" + corr.SuspectOrigin + ": " + ShortText(corr.Message, 80);

                EmitOrUpdateStall(StallKind.MatchSilence, title, summary, silenceSec, _lastMatchProgressUtc, now, s, corr, result);
            }
            else if (silenceSec < silenceThreshold)
            {
                TryResolveStall(StallKind.MatchSilence, now, result);
            }
        }

        private void EmitOrUpdateStall(
            StallKind kind,
            string title,
            string summary,
            double stalledSeconds,
            DateTime stallStartedUtc,
            DateTime now,
            GameRuntimeSnapshot snapshot,
            CapturedExceptionRecord correlatedException,
            StallEvaluationResult result)
        {
            if (!_activeStallsStartUtc.ContainsKey(kind))
                _activeStallsStartUtc[kind] = stallStartedUtc;

            int cooldown = Math.Max(5, _options.AlertCooldownSeconds);
            if (_lastAlertUtc.TryGetValue(kind, out var last) && (now - last).TotalSeconds < cooldown)
                return;

            _lastAlertUtc[kind] = now;
            result.Alerts.Add(new StallAlert
            {
                Kind = kind,
                Title = title,
                Summary = summary,
                StalledSeconds = stalledSeconds,
                UtcTime = now,
                Snapshot = snapshot,
                CorrelatedException = correlatedException,
            });
        }

        private void TryResolveStall(StallKind kind, DateTime now, StallEvaluationResult result)
        {
            DateTime started;
            if (!_activeStallsStartUtc.TryGetValue(kind, out started)) return;
            _activeStallsStartUtc.Remove(kind);
            result.Recoveries.Add(new StallRecovery
            {
                PreviousKind = kind,
                TotalStalledSeconds = Math.Max(0, (now - started).TotalSeconds),
                UtcTime = now,
            });
        }

        private CapturedExceptionRecord FindCorrelatedException(DateTime now, int cmdId)
        {
            CapturedExceptionRecord fallback = null;
            foreach (var ex in _recentExceptions)
            {
                if ((now - ex.UtcTime).TotalSeconds > CorrelatedExceptionWindowSeconds)
                    continue;
                if (cmdId > 0 && ex.ActivePushHeadCmdId == cmdId)
                    return ex;
                fallback = ex;
            }
            return fallback;
        }

        private static string BuildMatchFingerprint(GameRuntimeSnapshot s)
        {
            return string.Concat(
                s.CurPlayerId.ToString(), "|",
                s.PlayerAction ?? "", "|",
                s.ThrowDiceSn.ToString(), "|",
                s.CardSn.ToString(), "|",
                s.FightStatus ? "1" : "0", "|",
                s.FightType ?? "", "|",
                s.BattlePhase ?? "", "|",
                s.ActiveTimerCount.ToString(), "|",
                s.PushQueueCount.ToString(), "|",
                s.PushQueueHead != null ? s.PushQueueHead.CmdId + ":" + s.PushQueueHead.DownSn : "none");
        }

        private static string FormatPlayer(string nick, long id)
        {
            if (!string.IsNullOrEmpty(nick))
                return nick + "(" + id + ")";
            return id > 0 ? "P" + id : "(未知)";
        }

        private static string ShortText(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string clean = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen) + "...";
        }
    }
}
