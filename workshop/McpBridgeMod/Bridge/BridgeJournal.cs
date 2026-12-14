using System;
using System.Collections.Generic;
using System.Text;
using AstralParty.Toys.MCP.Shared;
using CesiumLoader.SDK.Configuration;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 事件流 / 原始动作流的收集：维护有界内存环形缓冲（供直出 HTTP MCP 零写盘读取），
    /// 并可选在启用旧版文件通道时批量追加落盘。
    ///
    /// 线程模型(重要): 事件回调可能在**网络线程**触发, 所以全部入队操作均加锁。
    /// </summary>
    internal sealed class BridgeJournal
    {
        private const int HistoryCapacity = 500;

        private readonly object _lock = new object();
        private readonly Queue<string> _eventLines = new Queue<string>();
        private readonly Queue<string> _actionLines = new Queue<string>();
        private readonly List<string> _eventHistory = new List<string>(64);
        private readonly List<string> _actionHistory = new List<string>(64);
        private readonly List<AgentActionRecord> _recentActions = new List<AgentActionRecord>();
        private readonly int _recentLimit;
        private readonly bool _trackFileQueue;

        private long _eventsLogged;
        private long _actionsLogged;
        private long _droppedEvents;

        public BridgeJournal(int recentLimit, bool trackFileQueue = false)
        {
            _recentLimit = recentLimit < 1 ? 1 : recentLimit;
            _trackFileQueue = trackFileQueue;
        }

        public long EventsLogged { get { lock (_lock) { return _eventsLogged; } } }
        public long ActionsLogged { get { lock (_lock) { return _actionsLogged; } } }
        public long DroppedEvents { get { lock (_lock) { return _droppedEvents; } } }

        /// <summary>记一条事件(任何线程可调)。extra 里的键值会平铺进 JSON 对象。</summary>
        public void AddEvent(string type, long playerId, IDictionary<string, object> extra)
        {
            try
            {
                var dict = new Dictionary<string, object>(8);
                dict["AtMs"] = AgentBridgeLayout.NowMs();
                dict["Type"] = type;
                if (playerId != 0) dict["PlayerId"] = playerId;
                if (extra != null)
                {
                    foreach (var kv in extra) dict[kv.Key] = kv.Value;
                }

                string line = CesiumJson.Serialize(dict);
                lock (_lock)
                {
                    _eventsLogged++;
                    _eventHistory.Add(line);
                    if (_eventHistory.Count > HistoryCapacity)
                        _eventHistory.RemoveRange(0, _eventHistory.Count - HistoryCapacity);

                    if (_trackFileQueue)
                    {
                        if (_eventLines.Count > 20000) { _droppedEvents++; return; }
                        _eventLines.Enqueue(line);
                    }
                }
            }
            catch { }
        }

        /// <summary>记一条原始动作(任何线程可调)。</summary>
        public void AddAction(AgentActionRecord record)
        {
            if (record == null) return;
            try
            {
                var dict = new Dictionary<string, object>(8);
                dict["AtMs"] = record.AtMs;
                dict["Id"] = record.Id;
                dict["Sn"] = record.Sn;
                dict["PlayerId"] = record.PlayerId;
                if (record.IsSelf) dict["IsSelf"] = true;
                dict["Len"] = record.Len;
                if (!string.IsNullOrEmpty(record.Decoded)) dict["Decoded"] = record.Decoded;
                string line = CesiumJson.Serialize(dict);

                lock (_lock)
                {
                    _actionsLogged++;
                    _actionHistory.Add(line);
                    if (_actionHistory.Count > HistoryCapacity)
                        _actionHistory.RemoveRange(0, _actionHistory.Count - HistoryCapacity);

                    if (_trackFileQueue && _actionLines.Count <= 40000)
                    {
                        _actionLines.Enqueue(line);
                    }

                    _recentActions.Add(record);
                    if (_recentActions.Count > _recentLimit)
                        _recentActions.RemoveRange(0, _recentActions.Count - _recentLimit);
                }
            }
            catch { }
        }

        /// <summary>读取最近 N 条事件 JSON 行（纯内存，零磁盘 I/O）。</summary>
        public List<string> RecentEventLines(int limit)
        {
            if (limit < 1) limit = 1;
            if (limit > HistoryCapacity) limit = HistoryCapacity;
            lock (_lock)
            {
                int count = _eventHistory.Count;
                int start = count > limit ? count - limit : 0;
                return _eventHistory.GetRange(start, count - start);
            }
        }

        /// <summary>读取最近 N 条原始动作 JSON 行（纯内存，零磁盘 I/O）。</summary>
        public List<string> RecentActionLines(int limit)
        {
            if (limit < 1) limit = 1;
            if (limit > HistoryCapacity) limit = HistoryCapacity;
            lock (_lock)
            {
                int count = _actionHistory.Count;
                int start = count > limit ? count - limit : 0;
                return _actionHistory.GetRange(start, count - start);
            }
        }

        /// <summary>最近动作的快照(拷贝, 供 state.json 用)。</summary>
        public List<AgentActionRecord> RecentSnapshot()
        {
            lock (_lock) { return new List<AgentActionRecord>(_recentActions); }
        }

        /// <summary>把队列里的行批量追加到两个 jsonl(主线程调用)。返回写出的行数。</summary>
        public int Flush(string root, long rotateBytes)
        {
            int written = 0;
            written += FlushQueue(_eventLines, AgentBridgeLayout.EventsPath(root), rotateBytes);
            written += FlushQueue(_actionLines, AgentBridgeLayout.ActionsPath(root), rotateBytes);
            return written;
        }

        private int FlushQueue(Queue<string> queue, string path, long rotateBytes)
        {
            string block = null;
            int count = 0;
            lock (_lock)
            {
                if (queue.Count == 0) return 0;
                var sb = new StringBuilder(queue.Count * 96);
                while (queue.Count > 0) { sb.Append(queue.Dequeue()).Append('\n'); count++; }
                block = sb.ToString();
            }

            AgentBridgeLayout.RotateIfLarge(path, rotateBytes);
            if (!AgentBridgeLayout.AppendText(path, block))
            {
                // 写失败就把行放回队列头部(下一 tick 重试), 不丢事件
                lock (_lock)
                {
                    var lines = block.Split('\n');
                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        if (lines[i].Length > 0) queue.Enqueue(lines[i]);
                    }
                }
                return 0;
            }
            return count;
        }
    }
}
