using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using Core.Net;
using Core.Scene;
using GameLogic;
using party.model;
using party.protocol;
using Tools;
using UI;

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
        private readonly EscBehaviorStatsUi _escUi = new EscBehaviorStatsUi();

        private IDisposable _effectCardSub;
        private IDisposable _quickCardSub;
        private IDisposable _battleCardSub;
        private bool _listening;

        private string _activeMatchKey;
        private volatile int _currentRound;
        private long _nextWarnTicks;

        public override string Name => "玩家行为统计";
        public override string Version => "1.0.0";
        public override string Author => "CesiumLoader";
        public override string Description => "在局内 Esc 界面提供玩家行为统计面板，当前内置出牌记录（支持效果牌、战斗攻防牌、快速跟牌及对手战斗牌自动解析，支持按玩家筛选与卡牌效果预览），支持正常对局、观战与回放。";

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
                ", defaultIncludeSelf=" + _config.DefaultIncludeSelf +
                ", includeSkills=" + _config.IncludeSkills +
                ", newestFirst=" + _config.NewestFirst +
                ", maxRecords=" + _config.MaxRecords);
        }

        public override void OnConfigChanged()
        {
            ReadConfig();
            _cardStore.SetMaxRecords(_config.MaxRecords);
            _escUi.ApplyConfigDefaults(_config);

            if (_config.Enabled)
            {
                StartListening();
            }
            else
            {
                StopListening();
                _escUi.Reset();
            }

            Log.Info("玩家行为统计配置已热重载：enabled=" + _config.Enabled +
                ", defaultIncludeSelf=" + _config.DefaultIncludeSelf +
                ", includeSkills=" + _config.IncludeSkills +
                ", newestFirst=" + _config.NewestFirst +
                ", maxRecords=" + _config.MaxRecords);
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

                bool inActiveMatch = inBattleScene && roomInfo != null &&
                    (roomState == RoomStateType.RUNNING || roomState == RoomStateType.SETTLEMENT);

                if (!inActiveMatch)
                {
                    if (_activeMatchKey != null)
                    {
                        ResetMatchSession();
                    }
                    _escUi.Reset();
                    return;
                }

                string matchKey = BuildMatchKey(roomInfo);
                if (!string.Equals(_activeMatchKey, matchKey, StringComparison.Ordinal))
                {
                    ResetMatchSession();
                    _activeMatchKey = matchKey;
                    Log.Info("进入新对局，重置玩家行为统计会话：" + matchKey);
                }

                _currentRound = roomInfo.Round;
                SyncEntityNames(gm);
                long selfPlayerId = SafeGetSelfAccountId(gm);
                _escUi.Tick(gm, uiMgr, selfPlayerId, _cardStore, _config, msg => Log.Info(msg));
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

        public override void OnUnload()
        {
            StopListening();
            _escUi.Reset();
            _cardStore.Reset();
            _activeMatchKey = null;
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

            GameEvents.BattleUpdate += OnBattleUpdate;
            GameEvents.HandChanged += OnHandChanged;
            GameEvents.StartAutoHook();
        }

        private void StopListening()
        {
            if (!_listening) return;
            _listening = false;

            DisposeSub(ref _effectCardSub);
            DisposeSub(ref _quickCardSub);
            DisposeSub(ref _battleCardSub);

            GameEvents.BattleUpdate -= OnBattleUpdate;
            GameEvents.HandChanged -= OnHandChanged;
        }

        private void OnUseEffectCardS2C(UseEffectCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !_config.Enabled) return;
            int round = _currentRound;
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
            }
        }

        private void OnUseQuickCardS2C(UseQuickCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !_config.Enabled) return;
            if (model.CardId <= 0) return;

            int round = _currentRound;
            _cardStore.RecordQuickCard(
                round,
                model.PlayerId,
                model.CardId,
                model.OriginalCardId,
                model.TargetId,
                DateTime.UtcNow.Ticks);
        }

        private void OnBattleUseCardS2C(BattleUseCardS2C model, int errId, bool isDispatch)
        {
            if (model == null || errId != 0 || !_config.Enabled) return;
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

            int round = _currentRound;
            _cardStore.RecordBattleCardUse(round, model.PlayerId, rawGuid, resolved, DateTime.UtcNow.Ticks);
        }

        private void OnBattleUpdate(Battle battle)
        {
            if (battle == null || !_config.Enabled) return;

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
        }

        private void OnHandChanged(long playerId, IReadOnlyList<CardInfo> cards)
        {
            if (cards == null || !_config.Enabled) return;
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
            _cardStore.SetMaxRecords(_config.MaxRecords);
        }

        private void ResetMatchSession()
        {
            _activeMatchKey = null;
            _currentRound = 0;
            _cardStore.Reset();
            _escUi.ResetSessionState(_config);
        }

        private static string BuildMatchKey(RoomInfo room)
        {
            if (room == null) return string.Empty;
            try
            {
                string id = room.Id.ToString();
                string start = room.StartTime.ToString();
                return id + ":" + start;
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

        private void SyncEntityNames(GameLogicManager gm)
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
                string nick = player.GetNick(true);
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
