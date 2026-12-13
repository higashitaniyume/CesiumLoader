using System;
using System.Collections.Generic;
using Core.Net;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using GameLogic;
using party.protocol;
using Tools;

namespace CombatOddsMod
{
    /// <summary>
    /// 主动技能冷却的数据源: 只有<b>服务器查询</b>。
    ///
    ///   1. 每当有角色出牌/释放技能/新回合开始或观战同步房间状态, 就向服务器查询一次<b>所有人</b>的当前冷却
    ///      (<c>GetHeroInfoC2S</c> → <c>GetHeroInfoS2C.Cd</c>, 与游戏自己的玩家信息面板同一条请求);
    ///   2. 释放技能帧顺手记下本次生效的冷却上限, 作为分式分母(没释放过时用配表值);
    ///   3. 实时观战支持查询与显示（刚进观战时支持回退 <c>RoomInfo.Players</c>、空表限次补查，并通过
    ///      <c>WatchRefreshRoomStateS2C</c> / <c>RoundStartS2C</c> 协同触发刷新）；
    ///      本地回放与单机教学局（MapType=2/10）不发 C2S、不显示数字（见 <see cref="IsReplay"/>）。
    ///
    /// 不做任何本地推算: 不做轮次递减、不读回合帧数值、不猜队友的值; 新回合只当触发时机。
    /// 查询是只读的(只返回击杀/承伤/治疗与当前冷却), 不改对局状态。
    ///
    /// 线程: 回包在网络线程只拷贝数值入队, 覆盖层刷新(主线程)时再写进会话。
    /// </summary>
    internal sealed class SkillCooldownTracker : IDisposable
    {
        private readonly SkillCooldownSession _session = new SkillCooldownSession();
        private readonly object _gate = new object();
        private readonly List<KeyValuePair<long, int>> _pendingServerCd = new List<KeyValuePair<long, int>>();
        private readonly List<KeyValuePair<long, int>> _pendingCasts = new List<KeyValuePair<long, int>>();
        private readonly List<string> _pendingLogs = new List<string>();

        /// <summary>把每条数据与最终显示值写进日志(排查显示问题用)。</summary>
        internal bool LogDetail;

        private bool _enabled = true;
        private bool _queryRequested = true;
        private long _lastQueryBatchUtcMs;
        private BattleLogic _battle;
        private RoomInfo _roomInfo;
        private long _lastRoomId;
        private bool _wasRunningRoom;
        private int _lastRound;
        private int _lastNotifiedRound;
        private int _emptyRetryCount;
        private bool _warned;
        private bool _disposed;

        // 挂钩通过 SDK 的 RpcCallbackHub 统一管理，避免与其它模组抢占槽位。
        private static SkillCooldownTracker _active;
        private IDisposable _heroInfoSub;
        private IDisposable _watchStateSub;
        private IDisposable _roundStartSub;

        internal void Start()
        {
            _active = this;
            try
            {
                GameEvents.SkillUsed += OnSkillUsed;
                GameEvents.StartAutoHook();
                _heroInfoSub?.Dispose();
                _heroInfoSub = RpcCallbackHub.Subscribe<GetHeroInfoS2CRPC, GetHeroInfoS2C>(
                    (model, errId, isDispatch) =>
                    {
                        if (errId == 0 && model != null) EnqueueServerCd(model.PlayerId, model.Cd);
                    },
                    "CombatOdds/技能CD");
                _watchStateSub?.Dispose();
                _watchStateSub = RpcCallbackHub.Subscribe<WatchRefreshRoomStateS2CRPC, WatchRefreshRoomStateS2C>(
                    OnWatchRefreshRoomState,
                    "CombatOdds/观战技能");
                _roundStartSub?.Dispose();
                _roundStartSub = RpcCallbackHub.Subscribe<RoundStartS2CRPC, RoundStartS2C>(
                    OnRoundStartS2C,
                    "CombatOdds/回合CD刷新");
                RequestQueryAll();
            }
            catch (Exception e)
            {
                WarnOnce("技能 CD 事件订阅失败: " + e.Message);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { GameEvents.SkillUsed -= OnSkillUsed; } catch { }
            if (ReferenceEquals(_active, this)) _active = null;
            try { _heroInfoSub?.Dispose(); } catch { }
            _heroInfoSub = null;
            try { _watchStateSub?.Dispose(); } catch { }
            _watchStateSub = null;
            try { _roundStartSub?.Dispose(); } catch { }
            _roundStartSub = null;
            lock (_gate)
            {
                _session.Reset();
                _pendingServerCd.Clear();
                _pendingCasts.Clear();
                _queryRequested = false;
                _lastNotifiedRound = 0;
                _emptyRetryCount = 0;
            }
            _battle = null;
            _roomInfo = null;
            _lastRoomId = 0;
            _wasRunningRoom = false;
            _lastRound = 0;
            _lastQueryBatchUtcMs = 0;
        }

        /// <summary>开关控制：关闭时停止外发 GetHeroInfoC2S；重新开启时立即补查一次。</summary>
        internal void SetEnabled(bool enabled)
        {
            bool turnedOn = false;
            lock (_gate)
            {
                if (_enabled == enabled) return;
                _enabled = enabled;
                if (enabled)
                {
                    _emptyRetryCount = 0;
                    _queryRequested = true;
                    turnedOn = true;
                }
                else
                {
                    _queryRequested = false;
                }
            }
            if (turnedOn) _lastQueryBatchUtcMs = 0;
        }

        /// <summary>下一次刷新时向服务器查询所有人的冷却。</summary>
        internal void RequestQueryAll()
        {
            lock (_gate)
            {
                if (!_enabled) return;
                _queryRequested = true;
            }
        }

        /// <summary>该玩家当前的剩余冷却; 还没有查询结果时返回 false。</summary>
        internal bool TryGetRemaining(long playerId, out int remaining)
        {
            lock (_gate) return _session.TryGetRemaining(playerId, out remaining);
        }

        /// <summary>该玩家这个主动技能最近一次释放时的生效上限; 没有时返回 false。</summary>
        internal bool TryGetCap(long playerId, int skillId, out int cap)
        {
            lock (_gate) return _session.TryGetCap(playerId, skillId, out cap);
        }

        /// <summary>随覆盖层刷新调用(主线程, 0.1 s 一次): 挂钩、查询、写回。</summary>
        internal void Poll()
        {
            SyncBattle();
            TrackRound();
            RpcCallbackHub.EnsureAllHooked();
            ResolveCasts();
            QueryAllIfRequested();
            RetryQueryIfEmpty();
            DrainServerCd();
            FlushLogs();
        }

        /// <summary>本地回放判定: 回放时本地无联机房间，不可发 C2S。</summary>
        internal static bool IsReplay()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                return gm?.replay != null && gm.replay.Session != null && gm.replay.Session.IsReplay;
            }
            catch { return false; }
        }

        /// <summary>实时观战判定: 处于联机观战且非本地回放（回放也会把本机加入 WatchPlayers）。</summary>
        internal static bool IsLiveWatcher()
        {
            try
            {
                if (IsReplay()) return false;
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                return gm?.watch != null && gm.watch.PlayerIsWatcher();
            }
            catch { return false; }
        }

        /// <summary>观战或回放判定（供离线队友等非本人视角 UI 共用）。</summary>
        internal static bool IsReplayOrWatcher()
        {
            return IsReplay() || IsLiveWatcher();
        }

        internal void Log(string message)
        {
            if (!LogDetail || string.IsNullOrEmpty(message)) return;
            lock (_gate) _pendingLogs.Add(message);
        }

        // ---------- 查询 ----------

        /// <summary>
        /// 主线程: 给所有玩家发一次查询。出牌/释放技能/新回合开始/观战进房后调用 RequestQueryAll 触发;
        /// 连续触发时按 <see cref="SkillCooldownRules.QueryBatchIntervalMs"/> 合并成一批。
        /// 仅在联机进行中房间（含实时观战）发送；本地回放与教学局直接丢弃请求。
        /// </summary>
        private void QueryAllIfRequested()
        {
            bool requested;
            lock (_gate) requested = _enabled && _queryRequested;
            if (!requested) return;

            TryReadQueryContext(out bool hasRoom, out bool isReplay, out bool isRunningRoom, out int mapType);
            if (!hasRoom || isReplay || SkillCooldownRules.IsOfflineTutorialMap(mapType))
            {
                lock (_gate) _queryRequested = false;
                return;
            }
            if (!SkillCooldownRules.CanQueryServer(isReplay, isRunningRoom, mapType))
            {
                // 房间仍在切换至 RUNNING 途中，保留请求等待下一轮 Poll。
                return;
            }

            List<long> playerIds = CollectQueryPlayerIds();
            if (playerIds.Count == 0)
            {
                // 观战刚进时玩家列表可能尚未同步，保留请求，下次 Poll 再试。
                lock (_gate) _queryRequested = true;
                return;
            }

            if (!MonoSingletonProvider<NetManager>.hasInstance) return;
            var rpc = MonoSingletonProvider<NetManager>.inst?.RPC?.GetHeroInfoC2S;
            if (rpc == null) return;

            long nowMs = UtcNowMs();
            if (_lastQueryBatchUtcMs > 0 && nowMs - _lastQueryBatchUtcMs < SkillCooldownRules.QueryBatchIntervalMs) return;   // 留在 pending, 下一帧再来
            _lastQueryBatchUtcMs = nowMs;
            lock (_gate) _queryRequested = false;

            for (int i = 0; i < playerIds.Count; i++)
            {
                long playerId = playerIds[i];
                try { rpc.GetHeroInfoC2SCall(new GetHeroInfoC2S { PlayerId = playerId }); } catch { }
                Log("CD查询 player=" + playerId);
            }
        }

        /// <summary>
        /// 观战刚进房时首轮查询可能早于服务端就绪或只拿到部分玩家数据；
        /// 在还没集齐全部英雄的服务器 CD 前每 0.5 秒补一次请求（带最大次数上限），集齐后立即停止。
        /// </summary>
        private void RetryQueryIfEmpty()
        {
            try
            {
                bool enabled;
                int sessionCount;
                int retryCount;
                bool pending;
                lock (_gate)
                {
                    enabled = _enabled;
                    sessionCount = _session.Count;
                    retryCount = _emptyRetryCount;
                    pending = _queryRequested;
                }
                if (!enabled || pending) return;
                if (!IsLiveWatcher()) return;

                TryReadQueryContext(out bool hasRoom, out bool isReplay, out bool isRunningRoom, out int mapType);
                bool canQuery = hasRoom && SkillCooldownRules.CanQueryServer(isReplay, isRunningRoom, mapType);
                int expectedHeroes = canQuery ? CollectQueryPlayerIds().Count : 0;
                long elapsedMs = _lastQueryBatchUtcMs > 0 ? UtcNowMs() - _lastQueryBatchUtcMs : SkillCooldownRules.EmptyWatchRetryIntervalMs;
                if (!SkillCooldownRules.ShouldRetryWatchQuery(true, canQuery, sessionCount, expectedHeroes, retryCount, elapsedMs))
                {
                    return;
                }
                lock (_gate)
                {
                    _emptyRetryCount++;
                    _queryRequested = true;
                }
            }
            catch { }
        }

        private List<long> CollectQueryPlayerIds()
        {
            var battleHeroIds = new List<long>(4);
            var roomPlayerIds = new List<long>(4);
            try
            {
                var battle = _battle;
                if (battle?.PlayerDatas != null)
                {
                    for (int i = 0; i < battle.PlayerDatas.Count; i++)
                    {
                        var data = battle.PlayerDatas[i];
                        var player = data?.player;
                        if (player == null) continue;
                        try { if (data.characterType != CharacterType.Hero) continue; } catch { continue; }
                        if (player.Id != 0) battleHeroIds.Add(player.Id);
                    }
                }
            }
            catch { }

            if (battleHeroIds.Count == 0)
            {
                try
                {
                    if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                    {
                        var info = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
                        if (info?.Players != null)
                        {
                            for (int i = 0; i < info.Players.Count; i++)
                            {
                                var p = info.Players[i];
                                if (p != null && p.Id != 0) roomPlayerIds.Add(p.Id);
                            }
                        }
                    }
                }
                catch { }
            }

            return SkillCooldownRules.ResolveQueryPlayerIds(battleHeroIds, roomPlayerIds);
        }

        /// <summary>网络线程: 只拷贝回包里的玩家与冷却值。</summary>
        private static void EnqueueServerCd(long playerId, int cd)
        {
            var tracker = _active;
            if (tracker == null || tracker._disposed || playerId == 0) return;
            lock (tracker._gate) tracker._pendingServerCd.Add(new KeyValuePair<long, int>(playerId, cd));
        }

        /// <summary>主线程: 把回包写入会话。</summary>
        private void DrainServerCd()
        {
            KeyValuePair<long, int>[] items;
            lock (_gate)
            {
                if (_pendingServerCd.Count == 0) return;
                items = _pendingServerCd.ToArray();
                _pendingServerCd.Clear();
            }
            for (int i = 0; i < items.Length; i++)
            {
                lock (_gate)
                {
                    int before = _session.Count;
                    _session.ApplyQuery(items[i].Key, items[i].Value);
                    if (_session.Count > before) _emptyRetryCount = 0;
                }
                Log("CD回包 player=" + items[i].Key + " cd=" + items[i].Value);
            }
        }

        // ---------- 观战与新回合事件 ----------

        /// <summary>
        /// 网络线程: 观战进房/刷新房间状态时，立即触发一次全员 CD 查询；
        /// 若 <c>Room.Predicts</c> 中带有技能释放动作（Action.Id = UseEffectCardHandle / 5055），同步走释放记录。
        /// </summary>
        private static void OnWatchRefreshRoomState(WatchRefreshRoomStateS2C model, int errId, bool isDispatch)
        {
            var tracker = _active;
            if (tracker == null || tracker._disposed) return;
            if (errId != 0 || model?.Room == null) return;

            lock (tracker._gate)
            {
                tracker._emptyRetryCount = 0;
                if (tracker._enabled) tracker._queryRequested = true;
            }

            var predicts = model.Room.Predicts;
            if (predicts == null || predicts.Count == 0) return;
            for (int i = 0; i < predicts.Count; i++)
            {
                party.model.Action action = predicts[i];
                if (action == null || action.Id != party.protocol.protocol.UseEffectCardHandleFieldNumber) continue;
                if (action.Data == null || action.Data.Length == 0) continue;
                try
                {
                    var req = ByteBuf.ReadObject<UseEffectCardC2S>(action.Data.ToByteArray());
                    if (req != null && req.UseSkill && req.SkillId != 0)
                    {
                        OnSkillUsed(action.PlayerId, req.SkillId);
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// 网络线程: 收到 <c>RoundStartS2C</c> 时按轮次去重后立即请求刷新 CD，
        /// 避免游戏等待 2 秒提示动画或观战非跟随视角提前返回导致轮次刷新滞后。
        /// </summary>
        private static void OnRoundStartS2C(RoundStartS2C model, int errId, bool isDispatch)
        {
            var tracker = _active;
            if (tracker == null || tracker._disposed) return;
            if (errId != 0 || model == null || model.Round <= 0) return;

            lock (tracker._gate)
            {
                if (model.Round == tracker._lastNotifiedRound) return;
                tracker._lastNotifiedRound = model.Round;
                tracker._emptyRetryCount = 0;
                if (tracker._enabled) tracker._queryRequested = true;
            }
        }

        // ---------- 上限(分母) ----------

        /// <summary>网络线程: 记下释放者与其技能, 主线程刷新时读游戏刚写入的本次生效上限。</summary>
        private static void OnSkillUsed(long playerId, int skillId)
        {
            var tracker = _active;
            if (tracker == null || tracker._disposed) return;
            var key = new KeyValuePair<long, int>(playerId, skillId);
            lock (tracker._gate)
            {
                if (!tracker._pendingCasts.Contains(key)) tracker._pendingCasts.Add(key);
            }
            tracker.RequestQueryAll();
        }

        /// <summary>主线程: 释放技能后游戏把该次上限写进了 <c>Property.activeSkillCD</c>。</summary>
        private void ResolveCasts()
        {
            KeyValuePair<long, int>[] casts;
            lock (_gate)
            {
                if (_pendingCasts.Count == 0) return;
                casts = _pendingCasts.ToArray();
                _pendingCasts.Clear();
            }
            for (int i = 0; i < casts.Length; i++)
            {
                long playerId = casts[i].Key;
                int skillId = casts[i].Value;
                var data = GetPlayerData(playerId);
                var property = data?.Property;
                if (property == null) continue;
                try { if (data.characterType != CharacterType.Hero) continue; } catch { continue; }
                int applied;
                try { applied = property.activeSkillCD.Value; } catch { continue; }
                Log("CD释放 player=" + playerId + " skill=" + skillId + " applied=" + applied);
                if (applied <= 0 || !SkillCooldownRules.IsPlausible(applied)) continue;
                lock (_gate) _session.ApplyCast(playerId, skillId, applied);
            }
        }

        // ---------- 辅助 ----------

        private void SyncBattle()
        {
            BattleLogic battle = null;
            RoomInfo roomInfo = null;
            long roomId = 0;
            bool isRunningRoom = false;
            try
            {
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                    battle = gm?.battle;
                    var room = gm?.room;
                    roomInfo = room?.curRoomInfo;
                    roomId = roomInfo != null ? roomInfo.Id : 0;
                    var ctrl = room?.roomController;
                    if (ctrl != null) isRunningRoom = ctrl.roomStateType == RoomStateType.RUNNING;
                }
            }
            catch { }

            bool containerChanged = !ReferenceEquals(battle, _battle)
                || !ReferenceEquals(roomInfo, _roomInfo)
                || roomId != _lastRoomId;
            bool runningChanged = isRunningRoom != _wasRunningRoom;
            if (!containerChanged && !runningChanged) return;

            bool leftRunning = _wasRunningRoom && !isRunningRoom;
            bool enteredRunning = !_wasRunningRoom && isRunningRoom;

            _battle = battle;
            _roomInfo = roomInfo;
            _lastRoomId = roomId;
            _wasRunningRoom = isRunningRoom;

            if (containerChanged || leftRunning)
            {
                _lastQueryBatchUtcMs = 0;
                _lastRound = 0;
                lock (_gate)
                {
                    _session.Reset();
                    _pendingServerCd.Clear();
                    _pendingCasts.Clear();
                    _lastNotifiedRound = 0;
                    _emptyRetryCount = 0;
                    _queryRequested = _enabled && isRunningRoom;   // 仅进入 RUNNING 挂起初始查询；离局/结算清空
                }
                return;
            }

            if (enteredRunning)
            {
                // 同房间再战或观战从 WAIT 进入 RUNNING：保留刚随切换包入队的释放事件，重置轮次与重试预算并立即查一次。
                _lastQueryBatchUtcMs = 0;
                _lastRound = 0;
                lock (_gate)
                {
                    _lastNotifiedRound = 0;
                    _emptyRetryCount = 0;
                    if (_enabled) _queryRequested = true;
                }
            }
        }

        /// <summary>
        /// 新回合触发: 轮询 <c>room.curRoomInfo.Round</c>，变大时查一次 CD。
        /// 同一个 BattleLogic 复用时轮次变小视为新局，清表重查。
        /// 若 <see cref="OnRoundStartS2C"/> 已针对同一轮触发过查询，不重复补发。
        /// 取不到轮次(0) 时不触发、不更新基线。
        /// </summary>
        private void TrackRound()
        {
            int round = CurrentRound();
            if (round <= 0) return;
            if (_lastRound > 0 && round < _lastRound)
            {
                lock (_gate)
                {
                    _session.Reset();
                    _pendingServerCd.Clear();
                    _pendingCasts.Clear();
                    _lastNotifiedRound = round;
                    _emptyRetryCount = 0;
                }
                _lastRound = round;
                RequestQueryAll();
                return;
            }
            if (_lastRound > 0 && round > _lastRound)
            {
                _lastRound = round;
                bool alreadyNotified;
                lock (_gate)
                {
                    alreadyNotified = _lastNotifiedRound >= round;
                    if (!alreadyNotified)
                    {
                        _lastNotifiedRound = round;
                        _emptyRetryCount = 0;
                    }
                }
                if (!alreadyNotified) RequestQueryAll();
                return;
            }
            if (_lastRound == 0) _lastRound = round;
        }

        private static void TryReadQueryContext(out bool hasRoom, out bool isReplay, out bool isRunningRoom, out int mapType)
        {
            hasRoom = false;
            isReplay = false;
            isRunningRoom = false;
            mapType = 0;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null) return;
                try { isReplay = gm.replay != null && gm.replay.Session != null && gm.replay.Session.IsReplay; }
                catch { }
                try
                {
                    var room = gm.room;
                    var info = room != null ? room.curRoomInfo : null;
                    if (info != null)
                    {
                        hasRoom = true;
                        mapType = info.MapType;
                    }
                    var ctrl = room != null ? room.roomController : null;
                    if (ctrl != null)
                    {
                        isRunningRoom = ctrl.roomStateType == RoomStateType.RUNNING;
                    }
                }
                catch { }
            }
            catch { }
        }

        private static int CurrentRound()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return 0;
                var room = SimpleSingletonProvider<GameLogicManager>.inst?.room;
                var info = room != null ? room.curRoomInfo : null;
                return info != null ? info.Round : 0;
            }
            catch { return 0; }
        }

        private static BattlePlayerData GetPlayerData(long playerId)
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                return battle?.GetPlayerDataById(playerId);
            }
            catch { return null; }
        }

        private static long UtcNowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", message);
        }

        private void FlushLogs()
        {
            string[] logs;
            lock (_gate)
            {
                if (_pendingLogs.Count == 0) return;
                logs = _pendingLogs.ToArray();
                _pendingLogs.Clear();
            }
            for (int i = 0; i < logs.Length; i++) SdkLog.Info("CombatOdds", logs[i]);
        }
    }
}
