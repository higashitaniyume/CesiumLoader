using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using Core.Net;
using Core.Scene;
using GameLogic;
using GameLogic.Replay;
using party.model;
using party.protocol;
using Tools;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    public static class ModEntry
    {
        public static void Main()
        {
            ModBase.Run(new PlayerBehaviorModMain());
        }
    }

    public sealed class PlayerBehaviorModMain : ModBase
    {
        private readonly PlayerBehaviorConfig _config = new PlayerBehaviorConfig();
        private readonly CardPlayHistoryStore _cardStore = new CardPlayHistoryStore();
        private readonly MatchPlayerStatsStore _statsStore = new MatchPlayerStatsStore();
        private readonly EscBehaviorStatsUi _escUi = new EscBehaviorStatsUi();
        private readonly TabStatsOverlay _tabOverlay = new TabStatsOverlay();

        private IDisposable _effectCardSub;
        private IDisposable _quickCardSub;
        private IDisposable _battleCardSub;
        private IDisposable _moveSub;
        private IDisposable _moveEffectSub;
        private IDisposable _monsterRefreshSub;
        private IDisposable _replayDieSub;
        private IDisposable _syncRoomSub;
        private IDisposable _runningGameSub;
        private IDisposable _watchRefreshSub;
        private KeyCode _statsHoldKey = KeyCode.Tab;
        private bool _listening;
        private volatile bool _isReplayActive;
        private volatile bool _needEnsureHooks;

        private string _activeMatchKey;
        private RoomInfo _activeRoomInfo;
        private bool _activeMatchCanCache;
        private volatile bool _matchSettled;
        private volatile int _currentRound;
        private long _nextWarnTicks;
        private long _nextEntitySyncTicks;

        // BuildMatchKey 标量缓存：避免高帧率下每帧拼接 RoomId:StartTime 字符串
        private RoomInfo _cachedKeyRoom;
        private long _cachedKeyRoomId;
        private long _cachedKeyProtoStart;
        private long _cachedKeyFallbackStart;
        private long _cachedKeyChoiceStart;
        private string _cachedMatchKey;
        private bool _cachedHasReliableStartTime;

        // 回放帧级精确同步状态（支持任意前进/后退跳回合精准重建 + 单帧时间片防卡顿）
        private const long ReplayScanBudgetTicks = 10 * TimeSpan.TicksPerMillisecond;
        private ReplayPackage _replayPkg;
        private ReplayPlayer _replayPlayer;
        private int _replayAppliedFrame = -1;
        private int _replayRound;
        private readonly Dictionary<long, Dictionary<int, int>> _replayHandGuids = new Dictionary<long, Dictionary<int, int>>(8);

        // 本地断点缓存节流状态（防崩溃重启后重连丢失数据）
        private long _lastSavedStatsVersion = -1;
        private long _nextCacheSaveTicks;

        public override string Name => "玩家行为统计";
        public override string Version => "1.3.0";
        public override string Author => "CesiumLoader";
        public override string Description => "在局内 Esc 菜单旁停靠玩家行为统计看板（支持 rewriteEscMenu / 面板按钮一键切换原生漫画风统一对局菜单，默认关闭），融合「本局数据」（有效/原始伤害占比条与 MVP、星币、转账、击怪、倒地、出牌数、步数）与「出牌记录」主从原生卡牌预览，并支持长按 Tab 悬浮窗，兼容正常对局、观战与回放。";

        public override void OnInitialize()
        {
            var config = Config;
            if (config != null)
            {
                PlayerBehaviorConfigDocs.Populate(config);
                config.SaveIfDirty();
            }

            ReadConfig();
            _escUi.ResetSessionState(_config);

            if (_config.Enabled)
            {
                StartListening();
            }

            Log.Info("玩家行为统计已初始化：enabled=" + _config.Enabled +
                ", rewriteEscMenu=" + _config.RewriteEscMenu +
                ", defaultIncludeSelf=" + _config.DefaultIncludeSelf +
                ", includeSkills=" + _config.IncludeSkills +
                ", newestFirst=" + _config.NewestFirst +
                ", maxRecords=" + _config.MaxRecords +
                ", enableStatsOverlay=" + _config.EnableStatsOverlay +
                ", statsHoldKey=" + _config.StatsHoldKeyName);
        }

        public override void OnConfigChanged()
        {
            ReadConfig();
            _cardStore.SetMaxRecords(_config.MaxRecords);
            _escUi.ApplyConfigDefaults(_config);

            if (_config.Enabled)
            {
                StartListening();
                if (!_config.EnableStatsOverlay)
                {
                    _tabOverlay.Hide();
                }
            }
            else
            {
                StopListening();
                _escUi.Reset();
                _tabOverlay.Reset();
            }

            Log.Info("玩家行为统计配置已热重载：enabled=" + _config.Enabled +
                ", rewriteEscMenu=" + _config.RewriteEscMenu +
                ", defaultIncludeSelf=" + _config.DefaultIncludeSelf +
                ", includeSkills=" + _config.IncludeSkills +
                ", newestFirst=" + _config.NewestFirst +
                ", maxRecords=" + _config.MaxRecords +
                ", enableStatsOverlay=" + _config.EnableStatsOverlay +
                ", statsHoldKey=" + _config.StatsHoldKeyName);
        }

        public override void OnUpdate()
        {
            if (!_config.Enabled) return;

            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance ||
                    !SimpleSingletonProvider<SceneManager>.hasInstance ||
                    !SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    return;
                }

                GameLogicManager gm = SimpleSingletonProvider<GameLogicManager>.inst;
                SceneManager sceneMgr = SimpleSingletonProvider<SceneManager>.inst;
                UIManager uiMgr = SimpleSingletonProvider<UIManager>.inst;

                bool inBattleScene = sceneMgr?.currentType != null && sceneMgr.currentType.Value == SceneType.Battle;
                RoomInfo roomInfo = gm?.room?.curRoomInfo;
                RoomStateType roomState = gm?.room?.roomController != null
                    ? gm.room.roomController.roomStateType
                    : RoomStateType.WAIT;

                // 只要房间处于 RUNNING（含刚切场/断线重连预加载阶段），或处于战斗场景内的 SETTLEMENT，
                // 即视为有效对局会话，避免开局/重连缓存 RPC 落地后在 clientFinishReady 变 true 时被误重置。
                bool hasActiveSession = roomInfo != null &&
                    (roomState == RoomStateType.RUNNING || (inBattleScene && roomState == RoomStateType.SETTLEMENT));

                if (!hasActiveSession)
                {
                    if (_activeMatchKey != null)
                    {
                        if (_matchSettled)
                        {
                            ClearMatchCache();
                        }
                        else
                        {
                            FlushMatchCacheIfNeeded(force: true);
                        }
                        ResetMatchSession();
                    }
                    _isReplayActive = false;
                    _escUi.Reset();
                    _tabOverlay.Reset();
                    return;
                }

                ReplaySession replaySession = gm.replay?.Session;
                bool isReplay = replaySession != null && replaySession.IsReplay;
                _isReplayActive = isReplay;
                bool isWatcher = !isReplay && gm.watch != null && gm.watch.PlayerIsWatcher();

                string matchKey = BuildMatchKey(roomInfo, out bool hasReliableStartTime);
                EnsureMatchSession(matchKey, hasReliableStartTime, canCache: hasReliableStartTime && !isReplay && !isWatcher, isReplay, roomInfo);

                if (roomState == RoomStateType.SETTLEMENT && !_matchSettled)
                {
                    _matchSettled = true;
                    ClearMatchCache();
                }

                // 实时对局切场/重连重建期间（非战斗场景或 clientFinishReady == false）仅避让 UI 与 Battle.PlayerDatas 访问
                if (!inBattleScene || (!isReplay && roomState == RoomStateType.RUNNING && (gm.battle == null || !gm.battle.clientFinishReady)))
                {
                    _tabOverlay.HideImmediate();
                    return;
                }

                if (_needEnsureHooks && !isReplay)
                {
                    _needEnsureHooks = false;
                    try { RpcCallbackHub.EnsureAllHooked(); } catch { }
                    _nextEntitySyncTicks = 0;
                }

                _currentRound = roomInfo.Round;
                if (isReplay)
                {
                    SyncReplayFrames(replaySession);
                }

                long nowTicks = DateTime.UtcNow.Ticks;
                if (nowTicks >= _nextEntitySyncTicks)
                {
                    _nextEntitySyncTicks = nowTicks + TimeSpan.FromMilliseconds(500).Ticks;
                    SyncEntityNamesAndStats(gm, seedCondOnly: !isReplay);
                }
                if (!isReplay && !_matchSettled)
                {
                    FlushMatchCacheIfNeeded(force: false);
                }

                long selfPlayerId = SafeGetSelfAccountId(gm);
                if (_escUi.IsShowing || _escUi.IsFriendOverlayOpen || _escUi.IsEscWindowShowing(uiMgr))
                {
                    _escUi.Tick(gm, uiMgr, selfPlayerId, _currentRound, _cardStore, _statsStore, _config, msg => Log.Info(msg), SetRewriteEscMenu);
                }
                _tabOverlay.Tick(gm, uiMgr, selfPlayerId, _currentRound, _statsStore, _config, _statsHoldKey);
            }
            catch (Exception e)
            {
                long now = DateTime.UtcNow.Ticks;
                if (now >= _nextWarnTicks)
                {
                    _nextWarnTicks = now + TimeSpan.FromSeconds(10).Ticks;
                    Log.Warn("玩家行为统计更新失败：" + e.Message);
                }
            }
        }

        private void SetRewriteEscMenu(bool rewrite)
        {
            if (_config.RewriteEscMenu == rewrite) return;
            _config.RewriteEscMenu = rewrite;
            try
            {
                if (Config != null)
                {
                    Config.Set("rewriteEscMenu", rewrite);
                    Config.SaveIfDirty();
                }
            }
            catch { }
            Log.Info("已切换局内 Esc 菜单模式：" + (rewrite ? "新版统一菜单" : "原版界面 + 侧边看板"));
        }

        public override void OnUnload()
        {
            if (_matchSettled)
            {
                ClearMatchCache();
            }
            else
            {
                FlushMatchCacheIfNeeded(force: true);
            }
            StopListening();
            _escUi.Reset();
            _tabOverlay.Reset();
            _cardStore.Reset();
            _statsStore.Reset();
            ResetReplaySyncState();
            _activeMatchKey = null;
            _activeRoomInfo = null;
            _activeMatchCanCache = false;
            _matchSettled = false;
            _isReplayActive = false;
        }

        // =====================================================================
        // 事件与下行 RPC 订阅
        // =====================================================================

        private void StartListening()
        {
            if (_listening) return;
            _listening = true;

            _effectCardSub = RpcCallbackHub.Subscribe<UseEffectCardS2CRPC, UseEffectCardS2C>(
                OnUseEffectCardS2C, label: "PlayerBehaviorMod");
            _quickCardSub = RpcCallbackHub.Subscribe<UseQuickCardS2CRPC, UseQuickCardS2C>(
                OnUseQuickCardS2C, label: "PlayerBehaviorMod");
            _battleCardSub = RpcCallbackHub.Subscribe<BattleUseCardS2CRPC, BattleUseCardS2C>(
                OnBattleUseCardS2C, label: "PlayerBehaviorMod");
            _moveSub = RpcCallbackHub.Subscribe<MoveS2CRPC, MoveS2C>(
                OnMoveS2C, label: "PlayerBehaviorMod");
            _moveEffectSub = RpcCallbackHub.Subscribe<HeroSkillMoveEffectS2CRPC, HeroSkillMoveEffectS2C>(
                OnHeroSkillMoveEffectS2C, label: "PlayerBehaviorMod");
            _monsterRefreshSub = RpcCallbackHub.Subscribe<MonsterRefreshS2CRPC, MonsterRefreshS2C>(
                OnMonsterRefreshS2C, label: "PlayerBehaviorMod");
            _replayDieSub = RpcCallbackHub.Subscribe<ReplayDieS2CRPC, ReplayDieS2C>(
                OnReplayDieS2C, label: "PlayerBehaviorMod");
            _syncRoomSub = RpcCallbackHub.Subscribe<SyncRoomS2CRPC, SyncRoomS2C>(
                OnSyncRoomS2C, label: "PlayerBehaviorMod");
            _runningGameSub = RpcCallbackHub.Subscribe<RunningGameS2CRPC, RunningGameS2C>(
                OnRunningGameS2C, label: "PlayerBehaviorMod");
            _watchRefreshSub = RpcCallbackHub.Subscribe<WatchRefreshRoomStateS2CRPC, WatchRefreshRoomStateS2C>(
                OnWatchRefreshRoomStateS2C, label: "PlayerBehaviorMod");

            GameEvents.BattleUpdate += OnBattleUpdate;
            GameEvents.HandChanged += OnHandChanged;
            GameEvents.HeroAttrUpdated += OnHeroAttrUpdated;
            GameEvents.PlayerKilled += OnPlayerKilled;
            GameEvents.MatchSettled += OnMatchSettled;
            GameEvents.StartAutoHook();
        }

        private void StopListening()
        {
            if (!_listening) return;
            _listening = false;

            DisposeSub(ref _effectCardSub);
            DisposeSub(ref _quickCardSub);
            DisposeSub(ref _battleCardSub);
            DisposeSub(ref _moveSub);
            DisposeSub(ref _moveEffectSub);
            DisposeSub(ref _monsterRefreshSub);
            DisposeSub(ref _replayDieSub);
            DisposeSub(ref _syncRoomSub);
            DisposeSub(ref _runningGameSub);
            DisposeSub(ref _watchRefreshSub);

            GameEvents.BattleUpdate -= OnBattleUpdate;
            GameEvents.HandChanged -= OnHandChanged;
            GameEvents.HeroAttrUpdated -= OnHeroAttrUpdated;
            GameEvents.PlayerKilled -= OnPlayerKilled;
            GameEvents.MatchSettled -= OnMatchSettled;
        }

        private void OnUseEffectCardS2C(UseEffectCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent()) return;
            RecordUseEffectCard(model, _currentRound);
        }

        private void OnUseQuickCardS2C(UseQuickCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent()) return;
            RecordUseQuickCard(model, _currentRound);
        }

        private void OnBattleUseCardS2C(BattleUseCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent()) return;
            if (model.NoCard || model.CardId <= 0) return;

            int rawGuid = model.CardId;
            int resolved = 0;
            try
            {
                int candidate = Players.ResolveCardGuid(model.PlayerId, rawGuid);
                if (candidate > 0 && candidate != rawGuid)
                {
                    resolved = candidate;
                }
            }
            catch { }

            _cardStore.RecordBattleCardUse(_currentRound, model.PlayerId, rawGuid, resolved, DateTime.UtcNow.Ticks);
            _statsStore.RecordCardPlayed(model.PlayerId);
        }

        private void OnMoveS2C(MoveS2C model, int errId, bool isDispatch)
        {
            // 与原版 BattleLogic.OnMoveS2CServerCallBack 一致：仅统计服务器广播的真实移动（isDispatch == true）
            if (model == null || errId != 0 || !isDispatch || !ShouldAcceptLiveMatchEvent()) return;
            if (model.NodeIds == null || model.NodeIds.Count == 0) return;
            _statsStore.RecordStepsWalked(model.PlayerId, model.NodeIds.Count);
        }

        private void OnBattleUpdate(Battle battle)
        {
            if (battle == null || !ShouldAcceptLiveMatchEvent()) return;
            ApplyBattleSnapshot(battle);
        }

        private void OnHeroAttrUpdated(UpdateHeroAttrS2C model)
        {
            if (model == null || !ShouldAcceptLiveMatchEvent()) return;
            ProcessUpdateHeroAttr(model, updateReplayHands: false);
        }

        private void OnHeroSkillMoveEffectS2C(HeroSkillMoveEffectS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent() || model.EffectData == null) return;
            ProcessHeroSkillMoveEffect(model, updateReplayHands: false);
        }

        private void OnMonsterRefreshS2C(MonsterRefreshS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent()) return;
            ProcessMonsterRefresh(model);
        }

        private void OnPlayerKilled(long victimId, long attackerId)
        {
            if (!ShouldAcceptLiveMatchEvent()) return;
            _statsStore.RecordKillMessage(attackerId, victimId);
        }

        private void OnReplayDieS2C(ReplayDieS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !ShouldAcceptLiveMatchEvent()) return;
            _statsStore.RecordKillMessage(model.KillerId, model.PlayerId);
        }

        private void OnRunningGameS2C(RunningGameS2C model, int errId, bool isDispatch)
        {
            if (model?.Room == null || errId != 0 || !_config.Enabled || IsReplaySessionActive()) return;
            if (model.Room.State != Room.Types.State.Running) return;

            string matchKey = MatchStatsSnapshotCache.BuildMatchKey(
                model.Room.Id,
                model.Room.StartTime,
                fallbackStartTime: 0,
                model.Room.ChoiceStartTime,
                out bool hasReliableStartTime);
            bool isWatcher = IsSelfWatcherInRoom(model.Room);
            EnsureMatchSession(
                matchKey,
                hasReliableStartTime,
                canCache: hasReliableStartTime && !isWatcher,
                isReplay: false,
                roomInfo: null,
                forceResetIfUnreliableKey: !hasReliableStartTime);
            _currentRound = Math.Max(1, model.Room.Round);
            ReconcileRoomSnapshot(model.Room, forceHeroAlive: true, updateReplayHands: false);
            _needEnsureHooks = true;
        }

        private void OnWatchRefreshRoomStateS2C(WatchRefreshRoomStateS2C model, int errId, bool isDispatch)
        {
            if (model?.Room == null || errId != 0 || !_config.Enabled || IsReplaySessionActive()) return;

            string matchKey = MatchStatsSnapshotCache.BuildMatchKey(
                model.Room.Id,
                model.Room.StartTime,
                fallbackStartTime: SafeGetRoomFallbackStartTime(),
                model.Room.ChoiceStartTime,
                out bool hasReliableStartTime);
            EnsureMatchSession(
                matchKey,
                hasReliableStartTime,
                canCache: false,
                isReplay: false,
                roomInfo: null,
                forceResetIfUnreliableKey: !hasReliableStartTime);
            _currentRound = Math.Max(1, model.Room.Round);
            ReconcileRoomSnapshot(model.Room, forceHeroAlive: true, updateReplayHands: false);
            _needEnsureHooks = true;
        }

        private void OnSyncRoomS2C(SyncRoomS2C model, int errId, bool isDispatch)
        {
            // 不能用 _isReplayActive / IsReplaySessionActive() 短路：原版 RoomLogic.OnSyncRoomS2CServerCallBack 会在本观察者之后才 ExitReplay()
            if (model?.Room == null || errId != 0 || !_config.Enabled) return;
            if (model.Room.State != Room.Types.State.Running) return;

            _isReplayActive = false;
            bool isWatcher = IsSelfWatcherInRoom(model.Room);
            string syncKey = MatchStatsSnapshotCache.BuildMatchKey(
                model.Room.Id,
                model.Room.StartTime,
                fallbackStartTime: isWatcher ? SafeGetRoomFallbackStartTime() : 0,
                model.Room.ChoiceStartTime,
                out bool hasReliableStartTime);
            EnsureMatchSession(syncKey, hasReliableStartTime, canCache: hasReliableStartTime && !isWatcher, isReplay: false, roomInfo: null);
            _currentRound = Math.Max(1, model.Room.Round);

            ReconcileRoomSnapshot(model.Room, forceHeroAlive: true, updateReplayHands: false);
            _needEnsureHooks = true;
            Log.Info("检测到断线重连房间同步，已按服务端 Hero.Cond 对账本局统计。");
        }

        private void OnMatchSettled(IReadOnlyList<PlayerFinalStats> stats)
        {
            if (stats == null || !_config.Enabled || IsReplaySessionActive()) return;
            for (int i = 0; i < stats.Count; i++)
            {
                PlayerFinalStats s = stats[i];
                if (s == null || s.PlayerId == 0) continue;
                _statsStore.ReconcileFromServerStats(
                    s.PlayerId,
                    (int)Math.Min(int.MaxValue, s.TotalDamage),
                    0,
                    (int)Math.Min(int.MaxValue, s.PveTransferGold),
                    (int)Math.Min(int.MaxValue, s.KillCount),
                    (int)Math.Min(int.MaxValue, s.TotalDie),
                    serverCardsPlayed: 0,
                    serverStepsWalked: (int)Math.Min(int.MaxValue, Math.Max(0L, s.MovePoint)));
            }
            // 对局已结算，不可再断线重连：立即清理本地断点缓存，避免同房间下一把误继承本局终值
            _matchSettled = true;
            ClearMatchCache();
        }

        private void OnHandChanged(long playerId, IReadOnlyList<CardInfo> cards)
        {
            if (cards == null || !ShouldAcceptLiveMatchEvent()) return;
            for (int i = 0; i < cards.Count; i++)
            {
                CardInfo info = cards[i];
                if (info == null) continue;
                if (info.UniqueId > 0 && info.CardId > 0)
                {
                    _cardStore.RegisterHandCard(playerId, info.UniqueId, info.CardId);
                }
            }
        }

        // =====================================================================
        // 回放帧级精确同步（支持任意向前/向后跳回合精准重建）
        // =====================================================================

        private void SyncReplayFrames(ReplaySession session)
        {
            ReplayPackage pkg = session?.CurrentPackage;
            if (pkg?.Frames == null || pkg.Frames.Count == 0) return;

            ReplayPlayer rp = session.CurrentPlayer;
            // 跳回合重建场景期间 CurrentPlayer 会短暂为 null 或首帧 CurrentFrameIndex 为 -1，保持当前视图避免闪烁归零
            if (ReferenceEquals(pkg, _replayPkg) && (rp == null || rp.CurrentFrameIndex < 0))
            {
                return;
            }

            int targetFrame = rp != null && rp.CurrentFrameIndex >= 0
                ? rp.CurrentFrameIndex
                : (session.PlaybackStartFrameIndex >= 0 ? session.PlaybackStartFrameIndex : 0);
            if (targetFrame < 0) targetFrame = 0;
            if (targetFrame >= pkg.Frames.Count) targetFrame = pkg.Frames.Count - 1;

            bool needRebuild = !ReferenceEquals(pkg, _replayPkg)
                || !ReferenceEquals(rp, _replayPlayer)
                || targetFrame < _replayAppliedFrame;

            if (needRebuild)
            {
                _cardStore.Reset();
                _statsStore.Reset();
                _replayHandGuids.Clear();
                _replayPkg = pkg;
                _replayPlayer = rp;
                _replayAppliedFrame = -1;
                _replayRound = 0;
            }

            if (targetFrame <= _replayAppliedFrame) return;

            long deadline = DateTime.UtcNow.Ticks + ReplayScanBudgetTicks;
            int i = _replayAppliedFrame + 1;
            int processedInBatch = 0;

            for (; i <= targetFrame; i++)
            {
                ReplayFrame f = pkg.Frames[i];
                if (f.CmdId == 1113)
                {
                    // 优先复用 ReplayPackage.TurnNodes 预解析快照，并严格按帧序即时应用，避免旧快照覆盖后续倒地状态
                    ReplayTurnNode node = pkg.FindTurnNodeByFrameIndex(f.Index);
                    if (node != null)
                    {
                        if (node.Round > 0) _replayRound = node.Round;
                        if (node.Snapshot?.Room != null)
                        {
                            ReconcileRoomSnapshot(node.Snapshot.Room, forceHeroAlive: true, updateReplayHands: true);
                        }
                    }
                }
                else
                {
                    ApplyReplayFrame(f);
                }

                processedInBatch++;
                if ((processedInBatch & 63) == 0 && i < targetFrame && DateTime.UtcNow.Ticks >= deadline)
                {
                    break;
                }
            }

            _replayAppliedFrame = Math.Min(i, targetFrame);
        }

        private void ApplyReplayFrame(ReplayFrame frame)
        {
            if (!frame.HasPayload) return;
            try
            {
                switch (frame.CmdId)
                {
                    case 1003: // RunningGameS2C
                    {
                        RunningGameS2C msg = ByteBuf.ReadObject<RunningGameS2C>(frame.Payload);
                        if (msg?.Room != null)
                        {
                            _replayRound = msg.Room.Round;
                            ReconcileRoomSnapshot(msg.Room, forceHeroAlive: true, updateReplayHands: true);
                        }
                        break;
                    }
                    case 1015: // RoundStartS2C
                    {
                        RoundStartS2C msg = ByteBuf.ReadObject<RoundStartS2C>(frame.Payload);
                        if (msg != null && msg.Round > 0) _replayRound = msg.Round;
                        break;
                    }
                    case 1007: // BattleS2C
                    {
                        BattleS2C msg = ByteBuf.ReadObject<BattleS2C>(frame.Payload);
                        if (msg?.Battle != null) ApplyBattleSnapshot(msg.Battle);
                        break;
                    }
                    case 1018: // MonsterRefreshS2C
                    {
                        MonsterRefreshS2C msg = ByteBuf.ReadObject<MonsterRefreshS2C>(frame.Payload);
                        ProcessMonsterRefresh(msg);
                        break;
                    }
                    case 1040: // UpdateHeroAttrS2C
                    {
                        UpdateHeroAttrS2C msg = ByteBuf.ReadObject<UpdateHeroAttrS2C>(frame.Payload);
                        ProcessUpdateHeroAttr(msg, updateReplayHands: true);
                        break;
                    }
                    case 1077: // KillMessageS2C
                    {
                        KillMessageS2C msg = ByteBuf.ReadObject<KillMessageS2C>(frame.Payload);
                        if (msg != null) _statsStore.RecordKillMessage(msg.AttackerId, msg.DefenderId);
                        break;
                    }
                    case 1096: // HeroSkillMoveEffectS2C
                    {
                        HeroSkillMoveEffectS2C msg = ByteBuf.ReadObject<HeroSkillMoveEffectS2C>(frame.Payload);
                        ProcessHeroSkillMoveEffect(msg, updateReplayHands: true);
                        break;
                    }
                    case 1115: // ReplayDieS2C
                    {
                        ReplayDieS2C msg = ByteBuf.ReadObject<ReplayDieS2C>(frame.Payload);
                        if (msg != null) _statsStore.RecordKillMessage(msg.KillerId, msg.PlayerId);
                        break;
                    }
                    case 5028: // MoveS2C
                    {
                        MoveS2C msg = ByteBuf.ReadObject<MoveS2C>(frame.Payload);
                        if (msg?.NodeIds != null && msg.NodeIds.Count > 0)
                        {
                            _statsStore.RecordStepsWalked(msg.PlayerId, msg.NodeIds.Count);
                        }
                        break;
                    }
                    case 5036: // BattleUseCardS2C
                    {
                        BattleUseCardS2C msg = ByteBuf.ReadObject<BattleUseCardS2C>(frame.Payload);
                        if (msg != null && !msg.NoCard && msg.CardId > 0)
                        {
                            int resolved = 0;
                            if (_replayHandGuids.TryGetValue(msg.PlayerId, out Dictionary<int, int> map) &&
                                map.TryGetValue(msg.CardId, out int cid) && cid > 0)
                            {
                                resolved = cid;
                            }
                            _cardStore.RecordBattleCardUse(_replayRound, msg.PlayerId, msg.CardId, resolved, 0);
                            _statsStore.RecordCardPlayed(msg.PlayerId);
                        }
                        break;
                    }
                    case 5056: // UseEffectCardS2C
                    {
                        UseEffectCardS2C msg = ByteBuf.ReadObject<UseEffectCardS2C>(frame.Payload);
                        RecordUseEffectCard(msg, _replayRound);
                        break;
                    }
                    case 5074: // UseQuickCardS2C
                    {
                        UseQuickCardS2C msg = ByteBuf.ReadObject<UseQuickCardS2C>(frame.Payload);
                        RecordUseQuickCard(msg, _replayRound);
                        break;
                    }
                    case 1016: // GameFinishS2C
                    {
                        GameFinishS2C msg = ByteBuf.ReadObject<GameFinishS2C>(frame.Payload);
                        if (msg?.NewAchieve != null)
                        {
                            foreach (KeyValuePair<long, PlayerFinishAchieve> kv in msg.NewAchieve)
                            {
                                PlayerFinishAchieve a = kv.Value;
                                if (kv.Key == 0 || a == null) continue;
                                _statsStore.ReconcileFromServerStats(
                                    kv.Key,
                                    a.TotalDamage,
                                    0,
                                    a.PveTransferGold,
                                    a.KillCount,
                                    a.TotalDie,
                                    serverCardsPlayed: 0,
                                    serverStepsWalked: Math.Max(0, a.MovePoint));
                            }
                        }
                        break;
                    }
                }
            }
            catch { }
        }

        private void RecordUseEffectCard(UseEffectCardS2C model, int round)
        {
            if (model == null) return;
            long now = DateTime.UtcNow.Ticks;
            if (model.UseSkill)
            {
                if (model.SkillId > 0)
                {
                    _cardStore.RecordSkillUse(round, model.PlayerId, model.SkillId, model.TargetIds, now);
                }
                return;
            }
            if (model.CardId > 0)
            {
                _cardStore.RecordEffectCard(round, model.PlayerId, model.CardId, model.TargetIds, now);
                _statsStore.RecordCardPlayed(model.PlayerId);
            }
        }

        private void RecordUseQuickCard(UseQuickCardS2C model, int round)
        {
            if (model == null || model.CardId <= 0) return;
            _cardStore.RecordQuickCard(
                round,
                model.PlayerId,
                model.CardId,
                model.OriginalCardId,
                model.TargetId,
                DateTime.UtcNow.Ticks);
            _statsStore.RecordCardPlayed(model.PlayerId);
        }

        private void ApplyBattleSnapshot(Battle battle)
        {
            if (battle == null) return;
            BattleRole atk = battle.Attacker;
            BattleRole def = battle.Defender;
            long atkId = atk != null ? atk.PlayerId : 0;
            long defId = def != null ? def.PlayerId : 0;

            RegisterBattleRoleNameFallback(atk);
            RegisterBattleRoleNameFallback(def);

            List<int> atkBonusIds = ExtractCombatBonusCardIds(atk);
            List<int> defBonusIds = ExtractCombatBonusCardIds(def);

            _cardStore.RegisterBattleSnapshot(
                atkId,
                defId,
                atk != null ? atk.UseCards : null,
                atkBonusIds,
                def != null ? def.UseCards : null,
                defBonusIds,
                battle.IsEnd);

            _statsStore.RecordBattleSnapshot(
                battle.BattleId,
                atkId,
                defId,
                atk != null ? atk.ChainAttacker : 0,
                atk != null ? atk.ChainAttackDamage : 0,
                def != null ? def.ChainAttacker : 0,
                def != null ? def.ChainAttackDamage : 0,
                battle.IsEnd);
        }

        private void ProcessHeroSkillMoveEffect(HeroSkillMoveEffectS2C model, bool updateReplayHands)
        {
            if (model?.EffectData == null) return;
            foreach (HeroSkillMoveEffect moveEffect in model.EffectData.Values)
            {
                if (moveEffect?.Effects == null) continue;
                for (int i = 0; i < moveEffect.Effects.Count; i++)
                {
                    ProcessUpdateHeroAttr(moveEffect.Effects[i], updateReplayHands);
                }
            }
        }

        private void ProcessMonsterRefresh(MonsterRefreshS2C model)
        {
            Player monster = model?.Monster;
            if (monster == null || monster.Id == 0) return;
            _statsStore.RegisterMonster(monster.Id);
            RegisterHeroBuffs(monster.Hero);
        }

        private void ReconcileRoomSnapshot(Room room, bool forceHeroAlive, bool updateReplayHands)
        {
            if (room == null) return;
            if (room.Players != null)
            {
                for (int i = 0; i < room.Players.Count; i++)
                {
                    Player p = room.Players[i];
                    if (p == null || p.Id == 0) continue;
                    string nick = EscPanelLayout.NormalizeDisplayNick(p.Nick);
                    if (!string.IsNullOrEmpty(nick)) _cardStore.RegisterEntityName(p.Id, nick);

                    Hero hero = p.Hero;
                    bool isAlive = hero == null || hero.Hp > 0;
                    _statsStore.RegisterHero(p.Id, isAlive, forceAliveState: forceHeroAlive);
                    RegisterHeroBuffs(hero);

                    if (updateReplayHands && hero?.Cards != null)
                    {
                        RegisterReplayHandCards(p.Id, hero.Cards);
                    }

                    ConditionalInfo cond = hero?.Cond;
                    if (cond != null)
                    {
                        int condMonsterKills = cond.KillPveMonster + cond.KillPvpMonster + cond.KillThief;
                        int condDeaths = Math.Max(cond.TotalDie, cond.SelfDie);
                        _statsStore.ReconcileFromServerStats(
                            p.Id,
                            cond.TotalDamage,
                            cond.Gold,
                            cond.TransferGold,
                            condMonsterKills,
                            condDeaths,
                            cond.UseCard,
                            cond.MovePoint);
                    }
                }
            }

            if (room.Monsters != null)
            {
                for (int i = 0; i < room.Monsters.Count; i++)
                {
                    Player m = room.Monsters[i];
                    if (m == null || m.Id == 0) continue;
                    _statsStore.RegisterMonster(m.Id);
                    RegisterHeroBuffs(m.Hero);
                }
            }
        }

        private void RegisterReplayHandCards(long playerId, IList<CardInfo> cards)
        {
            if (playerId == 0 || cards == null || cards.Count == 0) return;
            if (!_replayHandGuids.TryGetValue(playerId, out Dictionary<int, int> map))
            {
                map = new Dictionary<int, int>(16);
                _replayHandGuids[playerId] = map;
            }
            for (int i = 0; i < cards.Count; i++)
            {
                CardInfo c = cards[i];
                if (c != null && c.UniqueId > 0 && c.CardId > 0)
                {
                    map[c.UniqueId] = c.CardId;
                    _cardStore.RegisterHandCard(playerId, c.UniqueId, c.CardId);
                }
            }
        }

        private void ProcessUpdateHeroAttr(UpdateHeroAttrS2C model, bool updateReplayHands)
        {
            if (model == null || model.EffectDatas == null || model.EffectDatas.Count == 0) return;

            long actorId = model.PlayerId;
            int causeSource = model.Cause != null ? (int)model.Cause.S : MatchPlayerStatsStore.CauseUnknown;
            long causeId = model.Cause != null ? model.Cause.Id : 0;

            // 先登记本包内的 Buff 映射，避免同包内随后出现的共享血量镜像伤害漏判
            for (int i = 0; i < model.EffectDatas.Count; i++)
            {
                HeroAttrEffect eff = model.EffectDatas[i];
                if (eff?.Buff == null) continue;
                RegisterBuffChange(eff.Buff);
            }

            for (int i = 0; i < model.EffectDatas.Count; i++)
            {
                HeroAttrEffect eff = model.EffectDatas[i];
                if (eff == null) continue;

                if (updateReplayHands && eff.Card?.Cards != null && eff.PlayerId != 0)
                {
                    RegisterReplayHandCards(eff.PlayerId, eff.Card.Cards);
                }

                if (eff.Gold != null && eff.Gold.ChangeGold != 0)
                {
                    long goldTarget = eff.Gold.PlayerId != 0 ? eff.Gold.PlayerId : eff.PlayerId;
                    _statsStore.RecordGoldChange(actorId, causeSource, causeId, goldTarget, eff.Gold.ChangeGold);
                }

                if (eff.Hp != null)
                {
                    long hpTarget = eff.Hp.PlayerId != 0 ? eff.Hp.PlayerId : eff.PlayerId;
                    _statsStore.RecordHpChange(
                        actorId,
                        causeSource,
                        causeId,
                        hpTarget,
                        eff.Hp.OriHp,
                        eff.Hp.CurrHp,
                        eff.Hp.RealHp,
                        eff.Hp.RealChangeHp,
                        eff.Hp.Killer);
                }
            }
        }

        // =====================================================================
        // 配置与会话辅助
        // =====================================================================

        private void ReadConfig()
        {
            var c = Config;
            if (c == null) return;
            _config.Enabled = c.GetBool("enabled", PlayerBehaviorConfig.DefaultEnabled);
            _config.DefaultIncludeSelf = c.GetBool("defaultIncludeSelf", PlayerBehaviorConfig.DefaultIncludeSelfValue);
            _config.IncludeSkills = c.GetBool("includeSkills", PlayerBehaviorConfig.DefaultIncludeSkillsValue);
            _config.NewestFirst = c.GetBool("newestFirst", PlayerBehaviorConfig.DefaultNewestFirstValue);
            _config.MaxRecords = PlayerBehaviorConfig.ClampMaxRecords(
                c.GetInt("maxRecords", PlayerBehaviorConfig.DefaultMaxRecordsValue));
            _config.EnableStatsOverlay = c.GetBool("enableStatsOverlay", PlayerBehaviorConfig.DefaultEnableStatsOverlayValue);
            _config.StatsHoldKeyName = PlayerBehaviorConfig.NormalizeKeyName(
                c.GetString("statsHoldKey", PlayerBehaviorConfig.DefaultStatsHoldKeyName));
            _config.RewriteEscMenu = c.GetBool("rewriteEscMenu", PlayerBehaviorConfig.DefaultRewriteEscMenuValue);
            _statsHoldKey = ParseKey(_config.StatsHoldKeyName, KeyCode.Tab);
            _cardStore.SetMaxRecords(_config.MaxRecords);
        }

        private KeyCode ParseKey(string raw, KeyCode fallback)
        {
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            string trimmed = raw.Trim();
            if (string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase)) return KeyCode.None;
            try
            {
                return (KeyCode)Enum.Parse(typeof(KeyCode), trimmed, ignoreCase: true);
            }
            catch
            {
                Log.Warn("无法识别 statsHoldKey=\"" + trimmed + "\"，回退默认按键 " + fallback);
                return fallback;
            }
        }

        private void EnsureMatchSession(
            string matchKey,
            bool hasReliableStartTime,
            bool canCache,
            bool isReplay,
            RoomInfo roomInfo,
            bool forceResetIfUnreliableKey = false)
        {
            if (string.IsNullOrEmpty(matchKey)) return;
            if (string.Equals(_activeMatchKey, matchKey, StringComparison.Ordinal) && !forceResetIfUnreliableKey)
            {
                bool unreliableRoomSwapped = !isReplay && !hasReliableStartTime && roomInfo != null &&
                    _activeRoomInfo != null && !ReferenceEquals(roomInfo, _activeRoomInfo);
                if (!unreliableRoomSwapped)
                {
                    if (roomInfo != null && _activeRoomInfo == null) _activeRoomInfo = roomInfo;
                    if (!canCache) _activeMatchCanCache = false;
                    return;
                }
            }

            ResetMatchSession();
            _activeMatchKey = matchKey;
            _activeRoomInfo = roomInfo;
            _activeMatchCanCache = canCache;
            _matchSettled = false;

            // 顺序约束：先登记英雄/怪物 ID 与 Buff，再恢复本地断点缓存（保留有效伤害差额与收到转账），
            // 最后在非回放态立即按服务端 Hero.Cond 对账，防止实时 RPC 抢先置 HasLiveEvent 导致中途观战/重连漏计。
            if (roomInfo != null)
            {
                SeedEntitiesFromRoomInfo(roomInfo);
            }

            if (canCache)
            {
                TryRestoreMatchCache(matchKey);
            }

            if (!isReplay && roomInfo != null)
            {
                ReconcileCondFromRoomInfo(roomInfo);
            }

            if (!isReplay)
            {
                _needEnsureHooks = true;
            }
            Log.Info("进入新对局，重置玩家行为统计会话：" + matchKey + (isReplay ? " (回放)" : string.Empty));
        }

        private void ReconcileCondFromRoomInfo(RoomInfo roomInfo)
        {
            if (roomInfo == null) return;
            try
            {
                var players = roomInfo.Players;
                if (players == null) return;
                for (int i = 0; i < players.Count; i++)
                {
                    RoomPlayer rp = players[i];
                    if (rp == null || rp.Id == 0) continue;
                    ConditionalInfo cond = rp.Hero?.Cond;
                    if (cond == null) continue;
                    int condMonsterKills = cond.KillPveMonster + cond.KillPvpMonster + cond.KillThief;
                    int condDeaths = Math.Max(cond.TotalDie, cond.SelfDie);
                    _statsStore.ReconcileFromServerStats(
                        rp.Id,
                        cond.TotalDamage,
                        cond.Gold,
                        cond.TransferGold,
                        condMonsterKills,
                        condDeaths,
                        cond.UseCard,
                        cond.MovePoint);
                }
            }
            catch { }
        }

        private bool IsReplaySessionActive()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return _isReplayActive;
                ReplaySession session = SimpleSingletonProvider<GameLogicManager>.inst?.replay?.Session;
                return session != null && session.IsReplay;
            }
            catch
            {
                return _isReplayActive;
            }
        }

        private bool ShouldAcceptLiveMatchEvent()
        {
            if (!_config.Enabled || IsReplaySessionActive()) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                GameLogicManager gm = SimpleSingletonProvider<GameLogicManager>.inst;
                RoomController rc = gm?.room?.roomController;
                if (rc == null || rc.roomStateType != RoomStateType.RUNNING) return false;
                RoomInfo info = gm.room?.curRoomInfo;
                if (info == null || info.IsNovice()) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsSelfWatcherInRoom(Room room)
        {
            if (room?.WatchPlayers == null || room.WatchPlayers.Count == 0) return false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                long selfId = SimpleSingletonProvider<GameLogicManager>.inst?.account != null
                    ? SimpleSingletonProvider<GameLogicManager>.inst.account.GetPlayerID()
                    : 0;
                if (selfId == 0) return false;
                for (int i = 0; i < room.WatchPlayers.Count; i++)
                {
                    Player wp = room.WatchPlayers[i];
                    if (wp != null && wp.Id == selfId) return true;
                }
            }
            catch { }
            return false;
        }

        private static long SafeGetRoomFallbackStartTime()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return 0;
                return SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.StartTime ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        private void SeedEntitiesFromRoomInfo(RoomInfo roomInfo)
        {
            if (roomInfo == null) return;
            try
            {
                var players = roomInfo.Players;
                if (players != null)
                {
                    for (int i = 0; i < players.Count; i++)
                    {
                        RoomPlayer rp = players[i];
                        if (rp == null || rp.Id == 0) continue;
                        string name = ResolveRoomPlayerName(rp);
                        if (!string.IsNullOrEmpty(name)) _cardStore.RegisterEntityName(rp.Id, name);
                        bool isAlive = rp.Hero == null || rp.Hero.Hp > 0;
                        _statsStore.RegisterHero(rp.Id, isAlive);
                        RegisterHeroBuffs(rp.Hero);
                    }
                }
                var monsters = roomInfo.Monsters;
                if (monsters != null)
                {
                    for (int i = 0; i < monsters.Count; i++)
                    {
                        RoomPlayer m = monsters[i];
                        if (m == null || m.Id == 0) continue;
                        _statsStore.RegisterMonster(m.Id);
                        RegisterHeroBuffs(m.Hero);
                    }
                }
            }
            catch { }
        }

        private void ResetMatchSession()
        {
            _activeMatchKey = null;
            _activeRoomInfo = null;
            _activeMatchCanCache = false;
            _matchSettled = false;
            _currentRound = 0;
            _nextEntitySyncTicks = 0;
            _needEnsureHooks = false;
            _cardStore.Reset();
            _statsStore.Reset();
            ResetReplaySyncState();
            _lastSavedStatsVersion = -1;
            _nextCacheSaveTicks = 0;
            _escUi.ResetSessionState(_config);
            _tabOverlay.ResetSession();
        }

        private void ResetReplaySyncState()
        {
            _replayPkg = null;
            _replayPlayer = null;
            _replayAppliedFrame = -1;
            _replayRound = 0;
            _replayHandGuids.Clear();
        }

        private string GetMatchCachePath()
        {
            string dir = Context?.Directory;
            if (string.IsNullOrEmpty(dir)) return null;
            return Path.Combine(dir, "data", "match-stats-cache.txt");
        }

        private void TryRestoreMatchCache(string matchKey)
        {
            string path = GetMatchCachePath();
            if (string.IsNullOrEmpty(path)) return;
            if (MatchStatsSnapshotCache.TryLoad(path, matchKey, out List<PlayerMatchStats> restored) &&
                restored != null && restored.Count > 0)
            {
                _statsStore.RestoreSnapshot(restored);
                _lastSavedStatsVersion = _statsStore.Version;
                Log.Info("已从本地断点缓存恢复同局统计基线：" + matchKey + "，玩家数=" + restored.Count);
            }
        }

        private void FlushMatchCacheIfNeeded(bool force)
        {
            if (_isReplayActive || _matchSettled || !_activeMatchCanCache || string.IsNullOrEmpty(_activeMatchKey)) return;
            long version = _statsStore.Version;
            if (version == _lastSavedStatsVersion) return;

            long now = DateTime.UtcNow.Ticks;
            if (!force && now < _nextCacheSaveTicks) return;

            if (!Permissions.Require(ModPermission.FileWrite, "PlayerBehaviorMod.SaveMatchCache")) return;
            string path = GetMatchCachePath();
            if (string.IsNullOrEmpty(path)) return;

            MatchStatsSnapshotCache.TrySave(path, _activeMatchKey, _statsStore.ExportAllStats());
            _lastSavedStatsVersion = version;
            _nextCacheSaveTicks = now + TimeSpan.FromSeconds(3).Ticks;
        }

        private void ClearMatchCache()
        {
            _lastSavedStatsVersion = -1;
            if (!Permissions.Require(ModPermission.FileWrite, "PlayerBehaviorMod.ClearMatchCache")) return;
            string path = GetMatchCachePath();
            if (string.IsNullOrEmpty(path)) return;
            MatchStatsSnapshotCache.TryDelete(path);
        }

        private void RegisterBuffChange(HeroBuffChangeS2C buffChange)
        {
            if (buffChange == null) return;
            if (buffChange.Buff != null && buffChange.Buff.UniqueId > 0 && buffChange.Buff.BuffId > 0)
            {
                _statsStore.RegisterBuff(buffChange.Buff.UniqueId, buffChange.Buff.BuffId);
            }
            if (buffChange.Buffs != null)
            {
                foreach (KeyValuePair<long, party.model.Buff> kv in buffChange.Buffs)
                {
                    party.model.Buff b = kv.Value;
                    if (b == null) continue;
                    long uid = b.UniqueId > 0 ? b.UniqueId : kv.Key;
                    if (uid > 0 && b.BuffId > 0)
                    {
                        _statsStore.RegisterBuff(uid, b.BuffId);
                    }
                }
            }
        }

        private void RegisterHeroBuffs(Hero hero)
        {
            if (hero?.Buffs == null) return;
            foreach (KeyValuePair<long, party.model.Buff> kv in hero.Buffs)
            {
                party.model.Buff b = kv.Value;
                if (b == null) continue;
                long uid = b.UniqueId > 0 ? b.UniqueId : kv.Key;
                if (uid > 0 && b.BuffId > 0)
                {
                    _statsStore.RegisterBuff(uid, b.BuffId);
                }
            }
        }

        private string BuildMatchKey(RoomInfo room, out bool hasReliableStartTime)
        {
            hasReliableStartTime = false;
            if (room == null) return string.Empty;
            try
            {
                long id = room.Id;
                long protoStart = room.info != null ? room.info.StartTime : 0;
                long fallbackStart = room.StartTime;
                long choiceStart = room.info != null ? room.info.ChoiceStartTime : 0;

                if (ReferenceEquals(room, _cachedKeyRoom) &&
                    id == _cachedKeyRoomId &&
                    protoStart == _cachedKeyProtoStart &&
                    fallbackStart == _cachedKeyFallbackStart &&
                    choiceStart == _cachedKeyChoiceStart &&
                    _cachedMatchKey != null)
                {
                    hasReliableStartTime = _cachedHasReliableStartTime;
                    return _cachedMatchKey;
                }

                string key = MatchStatsSnapshotCache.BuildMatchKey(id, protoStart, fallbackStart, choiceStart, out hasReliableStartTime);
                _cachedKeyRoom = room;
                _cachedKeyRoomId = id;
                _cachedKeyProtoStart = protoStart;
                _cachedKeyFallbackStart = fallbackStart;
                _cachedKeyChoiceStart = choiceStart;
                _cachedMatchKey = key;
                _cachedHasReliableStartTime = hasReliableStartTime;
                return key;
            }
            catch
            {
                return room.GetHashCode().ToString();
            }
        }

        private static long SafeGetSelfAccountId(GameLogicManager gm)
        {
            try
            {
                if (gm?.watch != null && gm.watch.PlayerIsWatcher()) return 0;
                return gm?.account != null ? gm.account.GetPlayerID() : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static List<int> ExtractCombatBonusCardIds(BattleRole role)
        {
            var bonuses = role?.CardCombatBonus;
            if (bonuses == null || bonuses.Count == 0) return null;
            var ids = new List<int>(bonuses.Count);
            for (int i = 0; i < bonuses.Count; i++)
            {
                cardCombat item = bonuses[i];
                ids.Add(item != null ? item.CardId : 0);
            }
            return ids;
        }

        private static void DisposeSub(ref IDisposable sub)
        {
            if (sub == null) return;
            try { sub.Dispose(); } catch { }
            sub = null;
        }

        private void SyncEntityNamesAndStats(GameLogicManager gm, bool seedCondOnly)
        {
            List<BattlePlayerData> list = gm?.battle?.PlayerDatas;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    BattlePlayerData pd = list[i];
                    long id = pd?.player != null ? pd.player.Id : 0;
                    if (id == 0) continue;

                    string name = ResolveBattleEntityName(pd);
                    if (!string.IsNullOrEmpty(name))
                    {
                        _cardStore.RegisterEntityName(id, name);
                    }

                    if (pd.characterType == CharacterType.Hero)
                    {
                        bool isAlive = pd.Property?.HP == null || pd.Property.HP.Value > 0;
                        _statsStore.RegisterHero(id, isAlive);
                        Hero hero = pd.player.Hero;
                        RegisterHeroBuffs(hero);
                        if (seedCondOnly)
                        {
                            ConditionalInfo cond = hero?.Cond;
                            if (cond != null)
                            {
                                int condMonsterKills = cond.KillPveMonster + cond.KillPvpMonster + cond.KillThief;
                                int condDeaths = Math.Max(cond.TotalDie, cond.SelfDie);
                                _statsStore.TrySeedFromCond(
                                    id,
                                    cond.TotalDamage,
                                    cond.Gold,
                                    cond.TransferGold,
                                    condMonsterKills,
                                    condDeaths,
                                    cond.UseCard,
                                    cond.MovePoint);
                            }
                        }
                    }
                    else if (pd.characterType == CharacterType.Monster)
                    {
                        _statsStore.RegisterMonster(id);
                        RegisterHeroBuffs(pd.player.Hero);
                    }
                }
            }

            var roomPlayers = gm?.room?.curRoomInfo?.Players;
            if (roomPlayers != null)
            {
                for (int i = 0; i < roomPlayers.Count; i++)
                {
                    RoomPlayer rp = roomPlayers[i];
                    if (rp == null || rp.Id == 0) continue;
                    string name = ResolveRoomPlayerName(rp);
                    if (!string.IsNullOrEmpty(name))
                    {
                        _cardStore.RegisterEntityName(rp.Id, name);
                    }
                }
            }
        }

        private void RegisterBattleRoleNameFallback(BattleRole role)
        {
            if (role == null || role.PlayerId == 0) return;
            if (_cardStore.TryGetEntityName(role.PlayerId, out _)) return;
            if (role.HeroId <= 0) return;

            try
            {
                string name = CharacterHandle.GetCharacterName(role.HeroId, CharacterType.Monster);
                if (string.IsNullOrEmpty(name)) name = CharacterHandle.GetCharacterName(role.HeroId);
                if (!string.IsNullOrEmpty(name))
                {
                    _cardStore.RegisterEntityName(role.PlayerId, name);
                }
            }
            catch { }
        }

        internal static string ResolveBattleEntityName(BattlePlayerData pd)
        {
            RoomPlayer player = pd?.player;
            if (player == null) return null;

            if (pd.characterType == CharacterType.Hero)
            {
                string nick = ResolveRoomPlayerName(player);
                if (!string.IsNullOrEmpty(nick)) return nick;
            }

            try
            {
                if (player.characterConfig != null && player.characterConfig.Id > 0)
                {
                    string cn = CharacterHandle.GetCharacterName(player.characterConfig.Id, pd.characterType);
                    if (!string.IsNullOrEmpty(cn)) return cn;
                }
            }
            catch { }

            try
            {
                int heroId = player.Hero != null ? player.Hero.HeroId : 0;
                if (heroId > 0)
                {
                    string cn = CharacterHandle.GetCharacterName(heroId, pd.characterType);
                    if (string.IsNullOrEmpty(cn)) cn = CharacterHandle.GetCharacterName(heroId);
                    if (!string.IsNullOrEmpty(cn)) return cn;
                }
            }
            catch { }

            return ResolveRoomPlayerName(player);
        }

        internal static string ResolveRoomPlayerName(RoomPlayer player)
        {
            if (player == null) return null;
            try
            {
                string nick = EscPanelLayout.NormalizeDisplayNick(player.GetNick(true));
                if (!string.IsNullOrEmpty(nick)) return nick;
            }
            catch { }

            try
            {
                if (player.characterConfig != null && player.characterConfig.Id > 0)
                {
                    string cn = CharacterHandle.GetCharacterName(player.characterConfig.Id, player.characterConfig.CharacterType);
                    if (!string.IsNullOrEmpty(cn)) return cn;
                }
            }
            catch { }

            return null;
        }
    }
}
