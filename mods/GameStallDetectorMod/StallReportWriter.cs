using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using SdkPath = CesiumLoader.SDK.IO.Path;

namespace GameStallDetectorMod
{
    /// <summary>
    /// 按进程/多开档案隔离的诊断报告落盘器。
    /// 只使用单参数/标准 File.AppendAllText（严守 HybridCLR AOT 白名单），
    /// 并对齐 AstralParty.Toys 日志导出器的命名约定（stall-detector-YYYYMMDD-HHMMSS-PID[-Profile].log）。
    /// </summary>
    public static class StallReportWriter
    {
        private static readonly object FileLock = new object();

        /// <summary>
        /// 从 CESIUM_ACTIVITY_LOG_FILE 派生同会话、同多开档案后缀的独立日志路径；
        /// 脱离加载器运行时回退到 LogsDirectory/stall-detector.log。
        /// </summary>
        public static string ResolveReportPath(string activityLogFileOverride = null, string logsDirOverride = null)
        {
            string activityPath = activityLogFileOverride;
            if (string.IsNullOrEmpty(activityPath))
            {
                try { activityPath = Environment.GetEnvironmentVariable("CESIUM_ACTIVITY_LOG_FILE"); }
                catch { activityPath = null; }
            }

            if (!string.IsNullOrEmpty(activityPath))
            {
                string dir = Path.GetDirectoryName(activityPath);
                string fileName = Path.GetFileName(activityPath);
                if (!string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(fileName))
                {
                    string targetName;
                    if (fileName.StartsWith("activity-mod-", StringComparison.OrdinalIgnoreCase))
                        targetName = "stall-detector-" + fileName.Substring("activity-mod-".Length);
                    else
                        targetName = "stall-detector-" + fileName;
                    return Path.Combine(dir, targetName);
                }
            }

            string logsDir = logsDirOverride;
            if (string.IsNullOrEmpty(logsDir))
            {
                try { logsDir = SdkPath.LogsDirectory; }
                catch { logsDir = "."; }
            }
            return Path.Combine(logsDir, "stall-detector.log");
        }

        public static string FormatSnapshotReport(
            string reasonTitle,
            string summary,
            GameRuntimeSnapshot snapshot,
            IReadOnlyList<RecordedGameEvent> recentEvents,
            IReadOnlyList<CapturedExceptionRecord> recentExceptions,
            CapturedExceptionRecord correlatedException = null,
            int maxRecentEvents = GameStallConfigDocs.DefaultMaxRecentEvents)
        {
            var sb = new StringBuilder(4096);
            DateTime localNow = DateTime.Now;

            sb.AppendLine("============================================================");
            sb.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss.fff}] {1}", localNow, reasonTitle ?? "游戏层状态快照").AppendLine();
            if (!string.IsNullOrEmpty(summary))
                sb.AppendLine("摘要: " + summary);

            if (correlatedException != null)
            {
                sb.AppendFormat("关联异常: [{0}] {1}", correlatedException.SuspectOrigin, correlatedException.Message).AppendLine();
            }

            if (snapshot != null)
            {
                sb.AppendLine("--- 对局上下文 ---");
                sb.AppendFormat("InMatch={0} | RoomId={1} | MapType={2} | IsPve={3} | TimeScale={4:F2}x",
                    snapshot.InMatch, snapshot.RoomId, snapshot.MapType, snapshot.IsPve, snapshot.TimeScale).AppendLine();
                sb.AppendFormat("Self={0}({1}) | CurPlayer={2}({3}) | IsSelfTurn={4}",
                    snapshot.SelfPlayerNick, snapshot.SelfPlayerId,
                    snapshot.CurPlayerNick, snapshot.CurPlayerId,
                    snapshot.IsSelfTurn).AppendLine();

                sb.AppendLine("--- 网络与推送队列 (Core.Net.RPCMsgManager) ---");
                sb.AppendFormat("NetAvailable={0} | IsConnected={1} | IsReconnecting={2} | PingState={3} | ReconnectCache={4}",
                    snapshot.NetAvailable, snapshot.IsConnected, snapshot.IsReconnecting,
                    snapshot.PingState, snapshot.ReconnectCacheCount).AppendLine();
                sb.AppendFormat("PushQueueCount={0} | LockContended={1} | PendingCallCount={2}",
                    snapshot.PushQueueCount, snapshot.PushQueueLockContended, snapshot.PendingCallCount).AppendLine();

                if (snapshot.PushQueuePreview != null && snapshot.PushQueuePreview.Count > 0)
                {
                    for (int i = 0; i < snapshot.PushQueuePreview.Count; i++)
                    {
                        var item = snapshot.PushQueuePreview[i];
                        sb.AppendFormat("  [Push #{0}] CMDID={1} DownSn={2} UpSn={3} ErrId={4}",
                            i, item.CmdId, item.DownSn, item.UpSn, item.ErrId).AppendLine();
                    }
                }

                if (snapshot.PendingCalls != null && snapshot.PendingCalls.Count > 0)
                {
                    for (int i = 0; i < snapshot.PendingCalls.Count; i++)
                    {
                        var p = snapshot.PendingCalls[i];
                        sb.AppendFormat("  [Pending #{0}] CMDID={1} UpSn={2} Tracked={3:F1}s Completed={4} TimeOut={5}",
                            i, p.CmdId, p.UpSn, p.TrackedSeconds, p.IsCompleted, p.IsTimeOut).AppendLine();
                    }
                }

                sb.AppendLine("--- 行动 / 战斗 / 操作计时器 ---");
                sb.AppendFormat("PlayerAction={0} | ThrowDiceSn={1} | CardSn={2}",
                    string.IsNullOrEmpty(snapshot.PlayerAction) ? "(none)" : snapshot.PlayerAction,
                    snapshot.ThrowDiceSn, snapshot.CardSn).AppendLine();
                sb.AppendFormat("FightStatus={0} | FightType={1} | BattlePhase={2}",
                    snapshot.FightStatus, snapshot.FightType, snapshot.BattlePhase).AppendLine();
                sb.AppendFormat("OperationTimers={0} {1}",
                    snapshot.ActiveTimerCount, snapshot.ActiveTimerSummary ?? "").AppendLine();

                if (!string.IsNullOrEmpty(snapshot.TopUiSummary))
                    sb.AppendLine("顶层界面: " + snapshot.TopUiSummary);
            }

            if (recentEvents != null && recentEvents.Count > 0)
            {
                int limit = Math.Max(1, maxRecentEvents);
                int start = Math.Max(0, recentEvents.Count - limit);
                int shown = recentEvents.Count - start;
                sb.AppendFormat("--- 最近对局事件 ({0} 条) ---", shown).AppendLine();
                for (int i = start; i < recentEvents.Count; i++)
                {
                    var ev = recentEvents[i];
                    sb.AppendFormat("  [{0:HH:mm:ss.fff}] [{1}] {2}", ev.UtcTime.ToLocalTime(), ev.Kind, ev.Detail).AppendLine();
                }
            }

            if (recentExceptions != null && recentExceptions.Count > 0)
            {
                sb.AppendFormat("--- 最近捕获异常 ({0} 条，完整原文见上方 [EXCEPTION/*] 记录) ---", recentExceptions.Count).AppendLine();
                int start = Math.Max(0, recentExceptions.Count - 8);
                for (int i = start; i < recentExceptions.Count; i++)
                {
                    var ex = recentExceptions[i];
                    sb.AppendFormat("  [{0:HH:mm:ss.fff}] [{1}] [{2}] (PushHead={3}, Q={4}) {5}",
                        ex.UtcTime.ToLocalTime(), ex.Source, ex.SuspectOrigin,
                        ex.ActivePushHeadCmdId, ex.ActivePushQueueCount, FirstLineSummary(ex.Message, 180)).AppendLine();
                    if (!string.IsNullOrEmpty(ex.StackTrace))
                    {
                        var lines = ex.StackTrace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        int limit = Math.Min(lines.Length, 8);
                        for (int j = 0; j < limit; j++)
                            sb.AppendLine("      " + lines[j].Trim());
                    }
                }
            }

            sb.AppendLine();
            return sb.ToString();
        }

        public static string FormatExceptionLine(CapturedExceptionRecord rec)
        {
            if (rec == null) return "";
            var sb = new StringBuilder(512);
            sb.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss.fff}] [EXCEPTION/{1}] 来源={2} | PushHead={3} (Q={4})",
                rec.UtcTime.ToLocalTime(), rec.Source, rec.SuspectOrigin,
                rec.ActivePushHeadCmdId, rec.ActivePushQueueCount).AppendLine();
            sb.AppendLine("  Message: " + rec.Message);
            if (!string.IsNullOrEmpty(rec.StackTrace))
            {
                var lines = rec.StackTrace.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int limit = Math.Min(lines.Length, 20);
                for (int i = 0; i < limit; i++)
                    sb.AppendLine("    " + lines[i].Trim());
            }
            sb.AppendLine();
            return sb.ToString();
        }

        public static string FormatDebugLogLine(DateTime utcTime, string source, string message)
        {
            return string.Format("[{0:yyyy-MM-dd HH:mm:ss.fff}] [{1}] {2}\r\n",
                utcTime.ToLocalTime(), source ?? "Unity.Log", message ?? "");
        }

        private static string FirstLineSummary(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int nl = text.IndexOfAny(new[] { '\r', '\n' });
            string first = nl >= 0 ? text.Substring(0, nl).Trim() : text.Trim();
            if (first.Length > maxLen) first = first.Substring(0, maxLen) + "...";
            if (nl >= 0) first += " (多行详情见原记录)";
            return first;
        }

        public static bool TryAppend(string filePath, string content)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(content)) return false;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                lock (FileLock)
                {
                    File.AppendAllText(filePath, content, Encoding.UTF8);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// 后台批量异步日志落盘器：
    ///   - 所有调用方（主线程 / Unity 日志线程 / 网络线程）只做微秒级内存入队，零磁盘 I/O 阻塞；
    ///   - 独立后台线程每 300ms 合并批量写盘一次；
    ///   - 区分高优先通道（告警/异常/手动快照）与低优先通道（普通 Debug.Log/Warning），
    ///     普通日志有内存上限（2048 条）与单会话体积软上限（8 MB），绝不会因游戏刷屏拖垮帧率或撑爆磁盘，
    ///     且永远不会挤掉真正的卡死告警与异常。
    /// </summary>
    public sealed class AsyncReportLogSink
    {
        private const int MaxDebugQueueItems = 2048;
        private const int MaxPriorityQueueItems = 256;
        private const int FlushIntervalMs = 300;
        private const long DefaultDebugByteCap = 8L * 1024L * 1024L;
        private const long DefaultTotalByteCap = 16L * 1024L * 1024L;

        private readonly object _queueLock = new object();
        private readonly Queue<string> _priorityQueue = new Queue<string>();
        private readonly Queue<string> _debugQueue = new Queue<string>();
        private readonly string _filePath;
        private readonly long _debugByteCap;
        private readonly long _totalByteCap;

        private Thread _worker;
        private volatile bool _stopRequested;
        private long _debugBytesWritten;
        private long _totalBytesWritten;
        private bool _debugCapNotified;
        private int _droppedDebugCount;

        public AsyncReportLogSink(
            string filePath,
            long debugByteCap = DefaultDebugByteCap,
            long totalByteCap = DefaultTotalByteCap)
        {
            _filePath = filePath;
            _debugByteCap = debugByteCap > 0 ? debugByteCap : DefaultDebugByteCap;
            _totalByteCap = totalByteCap > 0 ? totalByteCap : DefaultTotalByteCap;
        }

        public void Start()
        {
            lock (_queueLock)
            {
                if (_worker != null) return;
                _stopRequested = false;
                _worker = new Thread(WorkerLoop)
                {
                    IsBackground = true,
                    Name = "GameStallDetector.LogSink",
                };
                _worker.Start();
            }
        }

        public void EnqueuePriority(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (_queueLock)
            {
                if (_totalBytesWritten >= _totalByteCap) return;
                if (_priorityQueue.Count >= MaxPriorityQueueItems)
                    _priorityQueue.Dequeue();
                _priorityQueue.Enqueue(text);
            }
        }

        public void EnqueueDebug(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            lock (_queueLock)
            {
                if (_debugBytesWritten >= _debugByteCap || _totalBytesWritten >= _totalByteCap)
                    return;

                if (_debugQueue.Count >= MaxDebugQueueItems)
                {
                    _debugQueue.Dequeue();
                    _droppedDebugCount++;
                }
                _debugQueue.Enqueue(text);
            }
        }

        public void StopAndFlush()
        {
            _stopRequested = true;
            FlushOnce();
        }

        public int FlushOnce()
        {
            string batch = DrainBatch();
            if (string.IsNullOrEmpty(batch)) return 0;

            if (StallReportWriter.TryAppend(_filePath, batch))
                return batch.Length;
            return 0;
        }

        private void WorkerLoop()
        {
            while (!_stopRequested)
            {
                try
                {
                    FlushOnce();
                }
                catch { }

                try
                {
                    Thread.Sleep(FlushIntervalMs);
                }
                catch { }
            }

            try { FlushOnce(); }
            catch { }
        }

        private string DrainBatch()
        {
            StringBuilder sb = null;
            lock (_queueLock)
            {
                if (_priorityQueue.Count == 0 && _debugQueue.Count == 0)
                    return null;

                sb = new StringBuilder(1024);

                if (_droppedDebugCount > 0)
                {
                    sb.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss.fff}] [StallDetector] 普通 Debug 日志瞬时过密，已丢弃 {1} 条旧普通日志（告警与异常不受影响）\r\n",
                        DateTime.Now, _droppedDebugCount);
                    _droppedDebugCount = 0;
                }

                while (_priorityQueue.Count > 0)
                {
                    string item = _priorityQueue.Dequeue();
                    long bytes = Encoding.UTF8.GetByteCount(item);
                    if (_totalBytesWritten + bytes <= _totalByteCap)
                    {
                        sb.Append(item);
                        _totalBytesWritten += bytes;
                    }
                }

                while (_debugQueue.Count > 0)
                {
                    string item = _debugQueue.Dequeue();
                    long bytes = Encoding.UTF8.GetByteCount(item);
                    if (_debugBytesWritten + bytes > _debugByteCap || _totalBytesWritten + bytes > _totalByteCap)
                    {
                        _debugQueue.Clear();
                        if (!_debugCapNotified)
                        {
                            _debugCapNotified = true;
                            sb.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss.fff}] [StallDetector] 本会话普通 Unity Debug 日志已达上限，后续仅保留软卡死告警、异常与手动快照\r\n",
                                DateTime.Now);
                        }
                        break;
                    }
                    sb.Append(item);
                    _debugBytesWritten += bytes;
                    _totalBytesWritten += bytes;
                }
            }

            return sb.Length > 0 ? sb.ToString() : null;
        }
    }
}
