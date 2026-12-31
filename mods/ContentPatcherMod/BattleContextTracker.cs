using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Gameplay;
using Core.Scene;
using Core.Unit;
using GameLogic;
using party.model;
using Tools;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 维护全局只读不可变的战斗上下文快照（BattleRuntimeContext），供 Audio / VfxTexture / VfxAnim / BattleStage / KoVfx
    /// 在主线程与音频回调线程之间无锁、零 ECall 共享当前参战双方英雄与皮肤 ID。
    /// </summary>
    internal sealed class BattleContextTracker : IDisposable
    {
        private static readonly FieldInfo BattleActorPlayerDataField =
            typeof(BattleActor).GetField("playerData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo PkShowProcessField =
            typeof(BattleShowDirector).GetField("_pkShowProcess", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private static bool _defenderDeadEnumResolved;
        private static int _defenderDeadEnumValue = 3; // fallback matching PKShowProcess.DefenderDead

        private volatile BattleRuntimeContext _current = BattleRuntimeContext.Inactive;
        private bool _subscribed;
        private long _lastBattleId;

        public BattleRuntimeContext Current => _current;

        public void Start()
        {
            if (_subscribed) return;
            _subscribed = true;
            GameEvents.BattleUpdate += OnBattleUpdate;
            GameEvents.StartAutoHook();
        }

        public void Reset()
        {
            _lastBattleId = 0;
            _current = BattleRuntimeContext.Inactive;
        }

        /// <summary>主线程每帧同步 BattleShowDirector 的活跃参战双方（零反射热路径开销，仅在有活跃战斗台时读取）。</summary>
        public BattleRuntimeContext RefreshFromMainThread()
        {
            try
            {
                if (!TryGetActiveBattleDirector(out var director))
                {
                    if (_current.Active)
                    {
                        _lastBattleId = 0;
                        _current = BattleRuntimeContext.Inactive;
                    }
                    return _current;
                }

                long atkPlayerId = director.attackerId;
                long defPlayerId = director.defendeId;

                int atkHero = 0, atkSkin = 0;
                int defHero = 0, defSkin = 0;
                ReadActorHeroSkin(director.attacker, atkPlayerId, out atkHero, out atkSkin);
                if (atkHero == 0)
                    ReadActorHeroSkin(director.ChainAttacker, 0, out atkHero, out atkSkin);
                ReadActorHeroSkin(director.victim, defPlayerId, out defHero, out defSkin);

                long battleId = _lastBattleId;
                if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var fd = SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData;
                    if (fd != null && fd.battleId != 0)
                        battleId = fd.battleId;
                }

                var cur = _current;
                if (!cur.Active
                    || cur.BattleId != battleId
                    || cur.AttackerPlayerId != atkPlayerId
                    || cur.AttackerHeroId != atkHero
                    || cur.AttackerSkinId != atkSkin
                    || cur.DefenderPlayerId != defPlayerId
                    || cur.DefenderHeroId != defHero
                    || cur.DefenderSkinId != defSkin)
                {
                    _lastBattleId = battleId;
                    _current = new BattleRuntimeContext(
                        active: true,
                        battleId: battleId,
                        attackerPlayerId: atkPlayerId,
                        attackerHeroId: atkHero,
                        attackerSkinId: atkSkin,
                        defenderPlayerId: defPlayerId,
                        defenderHeroId: defHero,
                        defenderSkinId: defSkin);
                }
            }
            catch { }
            return _current;
        }

        private void OnBattleUpdate(Battle b)
        {
            if (b == null || b.Attacker == null || b.Defender == null) return;
            try
            {
                // 服务端在守方刚选完防御/闪避瞬间即会下发 BattleS2C(IsEnd = true)，但客户端演出仍持续 3~6 秒。
                // 这里不再清空 _current，统一由 RefreshFromMainThread() 在战斗台真正关闭或切场 Reset() 时清空。
                if (b.IsEnd) return;

                long atkId = b.Attacker.PlayerId;
                long defId = b.Defender.PlayerId;
                ReadPlayerHeroSkinNoUnity(atkId, out int atkHero, out int atkSkin);
                ReadPlayerHeroSkinNoUnity(defId, out int defHero, out int defSkin);

                _lastBattleId = b.BattleId;
                _current = new BattleRuntimeContext(
                    active: true,
                    battleId: b.BattleId,
                    attackerPlayerId: atkId,
                    attackerHeroId: atkHero,
                    attackerSkinId: atkSkin,
                    defenderPlayerId: defId,
                    defenderHeroId: defHero,
                    defenderSkinId: defSkin);
            }
            catch { }
        }

        private static void ReadActorHeroSkin(BattleActor actor, long fallbackPlayerId, out int heroId, out int skinId)
        {
            heroId = 0;
            skinId = 0;
            try
            {
                if (IsUnityObjectAlive(actor) && BattleActorPlayerDataField != null)
                {
                    if (BattleActorPlayerDataField.GetValue(actor) is BattlePlayerData pd && pd.player != null)
                    {
                        heroId = pd.player.Hero?.HeroId ?? 0;
                        skinId = pd.player.standingPainting?.ItemID ?? 0;
                        if (heroId > 0) return;
                    }
                }
            }
            catch { }
            if (fallbackPlayerId != 0)
                ReadPlayerHeroSkinNoUnity(fallbackPlayerId, out heroId, out skinId);
        }

        private static void ReadPlayerHeroSkinNoUnity(long playerId, out int heroId, out int skinId)
        {
            heroId = 0;
            skinId = 0;
            if (playerId == 0) return;
            try
            {
                var pd = Players.Get(playerId);
                if (pd?.player != null)
                {
                    heroId = pd.player.Hero?.HeroId ?? 0;
                    skinId = pd.player.standingPainting?.ItemID ?? 0;
                }
            }
            catch { }
        }

        public static bool TryGetActiveBattleDirector(out BattleShowDirector director)
        {
            director = null;
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return false;
                var dir = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(dir)) return false;
                var go = GetGameObjectSafe(dir);
                if (!IsUnityObjectAlive(go) || !IsGameObjectActiveSafe(go)) return false;
                director = dir;
                return true;
            }
            catch { return false; }
        }

        public static bool IsInDefenderDeadProcess(BattleShowDirector director)
        {
            if (!IsUnityObjectAlive(director) || PkShowProcessField == null) return false;
            try
            {
                object raw = PkShowProcessField.GetValue(director);
                if (raw == null) return false;
                if (!_defenderDeadEnumResolved)
                {
                    _defenderDeadEnumResolved = true;
                    Type et = raw.GetType();
                    if (et.IsEnum && Enum.IsDefined(et, "DefenderDead"))
                        _defenderDeadEnumValue = Convert.ToInt32(Enum.Parse(et, "DefenderDead"));
                }
                return Convert.ToInt32(raw) == _defenderDeadEnumValue;
            }
            catch { return false; }
        }

        public static bool IsInBattleScene()
        {
            try
            {
                if (IsUnityObjectAlive(BattleSceneController.inst)) return true;
                if (SimpleSingletonProvider<SceneManager>.hasInstance)
                    return SimpleSingletonProvider<SceneManager>.inst.currentType.Value == SceneType.Battle;
            }
            catch { }
            return false;
        }

        public void Dispose()
        {
            if (_subscribed)
            {
                GameEvents.BattleUpdate -= OnBattleUpdate;
                _subscribed = false;
            }
            Reset();
        }

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static GameObject GetGameObjectSafe(Component c)
        {
            try { return GetGameObjectRaw(c); }
            catch { return null; }
        }

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject GetGameObjectRaw(Component c) => c.gameObject;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;
    }
}
