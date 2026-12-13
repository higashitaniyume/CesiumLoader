using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 CharacterAnim:&lt;HeroId&gt;[:&lt;SkinId&gt;]/&lt;ActionName&gt;：
    /// 1) 懒加载 + 纹理路径去重 + 桌面端 DXT5 压缩 + 切场显存释放：启动期零贴图解码、仅在角色/动作真正出场时解码对应图集（兼容多页图集）；
    /// 2) 零每帧反射/零热路径字符串分配：全反射成员静态缓存、原版 Sprite 按 InstanceID 缓存动作/帧号、战斗与地图角色直读游戏容器（对局中零 FindObjectsOfType）；
    /// 3) 精准同步战斗速率与循环：BattleActor 直读 PlayableGraph 根速率（含房间倍速/回放倍速/受击顿帧/暂停）与 DirectorWrapMode.Loop，彻底解决战斗小人慢放/定格/拼写错配；
    /// 4) 全覆盖 UI 小人（含进地图前加载界面 RoomHeroPanel、观战加载 WatchPanel、局内弹窗与商店/抽卡预览）。
    /// </summary>
    internal sealed class CharacterAnimApplier : IDisposable
    {
        private sealed class ActionClip
        {
            public string ActionName;
            public float Fps;
            public bool Loop;
            public PlannedPatch Patch;
            public List<Sprite> Sprites;
            public bool Loaded;
        }

        private sealed class HeroAnimBundle
        {
            public int HeroId;
            public int SkinItemId; // 0 = 通配全部皮肤
            public Dictionary<string, ActionClip> Actions = new Dictionary<string, ActionClip>(StringComparer.OrdinalIgnoreCase);
            public ActionClip FallbackIdle;
        }

        private struct ParsedSpriteInfo
        {
            public string Action;
            public int FrameIndex;
        }

        private sealed class TrackedActor
        {
            public int RendererId;
            public Component Component;
            public SpriteRenderer Renderer;
            public HeroAnimBundle Bundle;
            public bool IsBattleActor;
            public bool IsUiActor;
            public object CachedAnimator;
            public object CachedDirector;
            public Sprite Original;
            public Sprite LastParsedOriginal;
            public string LastParsedAction = "";
            public int LastParsedOrigIdx = -1;
            public ActionClip LastResolvedClip;
            public Sprite Applied;
            public string CurrentAction = "";
            public double ElapsedSec;
            public float LastTime;
            public int LastOrigIndex = -1;
            public int LastControllerId;
        }

        // 静态反射缓存（绝不在每帧或轮询循环里重复 GetField/GetProperty）
        private static readonly FieldInfo BattleActorPlayerDataField =
            typeof(BattleActor).GetField("playerData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo BattleActorWrapModeField =
            typeof(BattleActor).GetField("directorWrapMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly PropertyInfo BattleActorPlayerProp =
            typeof(BattleActor).GetProperty("player", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CharacterAnimatorField =
            typeof(CharacterAnimator).GetField("animator", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CharacterAnimatorPlayableGraphField =
            typeof(CharacterAnimator).GetField("playableGraph", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo RoomHeroPlayerDataField =
            typeof(UIRoomHero_Com_Player).GetField("playerData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo WatchPlayerDataField =
            typeof(UIWatch_Com_Player).GetField("playerData", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo ExternalAssetAnimDictField =
            typeof(ExternalAssetManager).GetField("animationAssetDict", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CharAssetAnimInstancesField =
            typeof(CharacterAssetManager).GetField("_cacheAnimationInstances", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        // 运行时按需解析一次的 Unity 跨模块成员（AnimationModule / DirectorModule 未在 refs/game 直接引用）
        private static bool _animatorReflectionResolved;
        private static PropertyInfo _animatorSpeedProp;
        private static PropertyInfo _animatorControllerProp;

        private static bool _directorReflectionResolved;
        private static PropertyInfo _directorStateProp;
        private static PropertyInfo _directorGraphProp;

        private static bool _animClipPlayableResolved;
        private static MethodInfo _animClipPlayableExplicitOp;
        private static MethodInfo _animClipPlayableGetClip;

        private readonly Dictionary<long, HeroAnimBundle> _bundles = new Dictionary<long, HeroAnimBundle>();
        private readonly Dictionary<string, HeroAnimBundle> _labelToBundle = new Dictionary<string, HeroAnimBundle>(StringComparer.OrdinalIgnoreCase);
        private bool _labelMapBuilt;

        private readonly List<TrackedActor> _actors = new List<TrackedActor>();
        private readonly Dictionary<int, TrackedActor> _actorByRendererId = new Dictionary<int, TrackedActor>();
        private readonly HashSet<int> _unmatchedUiRenderers = new HashSet<int>();
        private readonly Dictionary<int, ParsedSpriteInfo> _spriteNameCache = new Dictionary<int, ParsedSpriteInfo>(256);

        // ExternalAssetManager.animationAssetDict 的 Clip -> CharacterLabel 反向索引缓存
        private readonly Dictionary<int, string> _externalClipIdToLabel = new Dictionary<int, string>();
        private int _lastExternalAnimDictCount = -1;

        // 显存与精灵资源追踪（按 packId + 归一化图集路径去重）
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly ModLogger _log;

        private bool _fixFlicker = true;
        private bool _beforeRenderHooked;
        private long _nextMapDiscoverTicks;
        private long _nextUiDiscoverTicks;

        public CharacterAnimApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan, bool fixCharacterFlicker)
        {
            Dispose();
            _fixFlicker = fixCharacterFlicker;

            int clipCount = 0;
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!TryParseTarget(p.Target, out int heroId, out int skinId, out string actionName)) continue;
                if (!HasValidAnimationSource(p)) continue;

                long key = MakeKey(heroId, skinId);
                if (!_bundles.TryGetValue(key, out var bundle))
                {
                    bundle = new HeroAnimBundle { HeroId = heroId, SkinItemId = skinId };
                    _bundles[key] = bundle;
                }

                var clip = new ActionClip
                {
                    ActionName = actionName,
                    Fps = p.Entry.Fps > 0f ? p.Entry.Fps : 30f,
                    Loop = p.Entry.Loop,
                    Patch = p
                };
                bundle.Actions[actionName] = clip;
                clipCount++;
                if (string.Equals(actionName, "Idle", StringComparison.OrdinalIgnoreCase))
                    bundle.FallbackIdle = clip;
            }

            if (_bundles.Count == 0) return;

            foreach (var b in _bundles.Values)
            {
                if (b.FallbackIdle == null)
                {
                    foreach (var clip in b.Actions.Values)
                    {
                        b.FallbackIdle = clip;
                        break;
                    }
                }
            }

            if (_fixFlicker && !_beforeRenderHooked)
            {
                HookBeforeRenderSafe();
            }

            _log.Info($"CharacterAnimApplier 就绪: {_bundles.Count} 套角色动作包 ({clipCount} 个动作，按需懒加载，防闪烁={_fixFlicker})");
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (_bundles.Count == 0) return;

            PruneDeadActors();
            _unmatchedUiRenderers.Clear();
            _nextMapDiscoverTicks = 0;
            _nextUiDiscoverTicks = 0;

            // 切出对局或已无存活追踪角色时，释放已加载的动作纹理与精灵，避免显存跨局累积
            if (unloaded && !IsInBattleScene() && _actors.Count == 0)
            {
                ReleaseLoadedGraphics();
            }
        }

        public void StepFrame()
        {
            if (_bundles.Count == 0) return;

            // 1. PK 战斗小人直读 BattleShowDirector（零 FindObjectsOfType，且进战斗第 0 帧即接管）
            SyncBattleDirectorActors();

            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks >= _nextMapDiscoverTicks)
            {
                _nextMapDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * 400;
                SyncMapActors();
                SyncCharacterAssetUiActors();
            }

            if (nowTicks >= _nextUiDiscoverTicks)
            {
                bool inBattle = IsInBattleScene();
                _nextUiDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * (inBattle ? 500 : 200);
                SyncDirectUiPanels();
                if (!inBattle)
                {
                    SyncLobbyExternalUiActors();
                }
            }

            ApplyAllActors(advanceClock: true);
        }

        private void OnBeforeRender()
        {
            if (_bundles.Count == 0 || !_fixFlicker || _actors.Count == 0) return;
            // 在 GPU 渲染前最后一微秒再强刷一次，防止游戏晚于 PostLateUpdate 的组件覆写回原皮
            ApplyAllActors(advanceClock: false);
        }

        private void ApplyAllActors(bool advanceClock)
        {
            if (_actors.Count == 0) return;
            float now = advanceClock ? GetUnityTimeSafe() : 0f;

            for (int i = _actors.Count - 1; i >= 0; i--)
            {
                var a = _actors[i];
                if (!IsUnityObjectAlive(a.Renderer) || !IsUnityObjectAlive(a.Component))
                {
                    RemoveActorAt(i);
                    continue;
                }
                if (!IsActiveInHierarchySafe(a.Renderer)) continue;

                Sprite current = GetRendererSpriteSafe(a.Renderer);
                if (ReferenceEquals(current, null) || !IsUnityObjectAlive(current)) continue;

                if (!ReferenceEquals(current, a.Applied))
                    a.Original = current;

                if (!advanceClock)
                {
                    if (_fixFlicker && a.Applied != null && !ReferenceEquals(current, a.Applied))
                        SetRendererSpriteSafe(a.Renderer, a.Applied);
                    continue;
                }

                // 同一原版 Sprite 对象帧间复用解析结果，避免每帧 ECall 读 Sprite.name 分配字符串
                string action;
                int origIdx;
                if (ReferenceEquals(a.Original, a.LastParsedOriginal))
                {
                    action = a.LastParsedAction;
                    origIdx = a.LastParsedOrigIdx;
                }
                else
                {
                    GetOrParseSpriteInfo(a.Original, out action, out origIdx);
                    a.LastParsedOriginal = a.Original;
                    a.LastParsedAction = action;
                    a.LastParsedOrigIdx = origIdx;
                }

                bool sameAction = string.Equals(a.CurrentAction, action, StringComparison.OrdinalIgnoreCase);
                ActionClip clip;
                if (sameAction && a.LastResolvedClip != null)
                {
                    clip = a.LastResolvedClip;
                }
                else
                {
                    clip = CharacterAnimLogic.ResolveAction(a.Bundle?.Actions, action, a.Bundle?.FallbackIdle);
                    a.LastResolvedClip = clip;
                }

                if (clip == null)
                {
                    if (_fixFlicker && a.Applied != null && !ReferenceEquals(current, a.Applied))
                        SetRendererSpriteSafe(a.Renderer, a.Applied);
                    continue;
                }

                if (!clip.Loaded)
                    LoadActionClip(clip);

                if (clip.Sprites == null || clip.Sprites.Count == 0)
                {
                    // 绝对防露原皮兜底：只要身上已经贴了自定义帧就保持住，绝不退回 a.Original
                    if (_fixFlicker && a.Applied != null && !ReferenceEquals(current, a.Applied))
                        SetRendererSpriteSafe(a.Renderer, a.Applied);
                    continue;
                }

                bool isDirectorLooping = a.IsBattleActor && IsBattleDirectorLooping(a.Component as BattleActor);
                bool effectiveLoop = CharacterAnimLogic.ResolveEffectiveLoop(clip.Loop, a.IsBattleActor, isDirectorLooping, action);

                if (CharacterAnimLogic.ShouldResetClock(sameAction, effectiveLoop, origIdx, a.LastOrigIndex))
                {
                    a.CurrentAction = action;
                    a.ElapsedSec = 0;
                    a.LastTime = now;
                }
                else
                {
                    float dt = now - a.LastTime;
                    if (dt < 0f) dt = 0f;
                    else if (dt > 0.5f) dt = 0.5f;
                    if (dt > 0f)
                        a.ElapsedSec += dt * ReadActorRate(a);
                    a.LastTime = now;
                }
                a.LastOrigIndex = origIdx;

                int frameIdx = CharacterAnimLogic.ComputeFrameIndex(
                    clip.Sprites.Count,
                    clip.Fps,
                    effectiveLoop,
                    _fixFlicker,
                    origIdx,
                    a.ElapsedSec);

                if (frameIdx >= 0 && frameIdx < clip.Sprites.Count)
                {
                    Sprite chosen = clip.Sprites[frameIdx];
                    if (chosen != null)
                    {
                        a.Applied = chosen;
                        if (!ReferenceEquals(current, chosen))
                            SetRendererSpriteSafe(a.Renderer, chosen);
                    }
                }
            }
        }

        // =====================================================================
        // 角色与 UI 小人发现（零对局全场景 FindObjectsOfType + 完整 UI 覆盖）
        // =====================================================================

        private void SyncBattleDirectorActors()
        {
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return;
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director) || !IsGameObjectActiveSafe(director.gameObject)) return;

                TrackBattleActor(director.attacker);
                TrackBattleActor(director.victim);
                TrackBattleActor(director.ChainAttacker);
            }
            catch { }
        }

        private void TrackBattleActor(BattleActor battle)
        {
            if (!IsUnityObjectAlive(battle) || !IsUnityObjectAlive(battle.actorRenderer)) return;
            if (!IsGameObjectActiveSafe(battle.gameObject)) return;

            var data = BattleActorPlayerDataField?.GetValue(battle) as BattlePlayerData;
            var player = data?.player;
            if (player?.Hero == null || player.standingPainting == null) return;

            var bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
            var renderer = GetSpriteRendererSafe(battle.actorRenderer);
            if (!IsUnityObjectAlive(renderer)) return;

            int id = GetInstanceIdSafe(renderer);
            if (bundle == null)
            {
                if (_actorByRendererId.TryGetValue(id, out var existing))
                {
                    RestoreActor(existing);
                    RemoveActorById(id);
                }
                return;
            }

            RegisterOrUpdateActor(id, battle, renderer, bundle, isBattleActor: true, isUiActor: false);
        }

        private void SyncMapActors()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var battleLogic = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var players = battleLogic?.PlayerDatas;
                if (players == null || players.Count == 0) return;

                for (int i = 0; i < players.Count; i++)
                {
                    var pd = players[i];
                    var comp = pd?.CharacterInst?.characterAnimator;
                    var player = pd?.player;
                    if (!IsUnityObjectAlive(comp) || player?.Hero == null || player.standingPainting == null) continue;

                    var bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
                    if (bundle == null) continue;

                    var renderer = GetSpriteRendererSafe(comp);
                    if (!IsUnityObjectAlive(renderer)) continue;

                    int id = GetInstanceIdSafe(renderer);
                    RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: false);
                }
            }
            catch { }
        }

        /// <summary>
        /// 识别进地图前的选人/加载进度界面（UIRoomHeroPanel）与观战加载界面（UIWatchPanel）中的 4 名行走小人。
        /// 直接从 GRoot.inst 顶层面板读取 com_player_1..4 的 playerData 与 loader_Animation(GoWrapper)，零深度遍历且 100% 精准。
        /// </summary>
        private void SyncDirectUiPanels()
        {
            try
            {
                var root = GRoot.inst;
                if (root == null) return;
                int count = root.numChildren;
                for (int i = 0; i < count; i++)
                {
                    GObject child = root.GetChildAt(i);
                    if (child == null || child.isDisposed || !child.visible) continue;

                    if (child is UIRoomHeroPanel roomHero)
                    {
                        TrackRoomHeroSlot(roomHero.com_player_1);
                        TrackRoomHeroSlot(roomHero.com_player_2);
                        TrackRoomHeroSlot(roomHero.com_player_3);
                        TrackRoomHeroSlot(roomHero.com_player_4);
                    }
                    else if (child is UIWatchPanel watchPanel)
                    {
                        TrackWatchSlot(watchPanel.com_player_1);
                        TrackWatchSlot(watchPanel.com_player_2);
                        TrackWatchSlot(watchPanel.com_player_3);
                        TrackWatchSlot(watchPanel.com_player_4);
                    }
                }
            }
            catch { }
        }

        private void TrackRoomHeroSlot(UIRoomHero_Com_Player slot)
        {
            if (slot == null || slot.isDisposed || !slot.visible) return;
            var graph = slot.loader_Animation;
            if (graph == null || graph.isDisposed) return;
            if (!(graph.displayObject is GoWrapper wrapper)) return;
            var wrapGo = wrapper.wrapTarget;
            if (!IsUnityObjectAlive(wrapGo)) return;

            var player = RoomHeroPlayerDataField?.GetValue(slot) as RoomPlayer;
            int heroId = player?.Hero?.HeroId ?? slot.selectHero?.HeroId ?? 0;
            int skinId = player?.standingPainting?.ItemID ?? slot.selectHero?.standingPainting?.ItemID ?? 0;
            if (heroId <= 0) return;

            var bundle = FindBundle(heroId, skinId);
            var comp = GetCharacterAnimatorSafe(wrapGo);
            var renderer = GetSpriteRendererSafe(wrapGo);
            if (!IsUnityObjectAlive(comp) || !IsUnityObjectAlive(renderer)) return;

            int id = GetInstanceIdSafe(renderer);
            if (bundle == null)
            {
                if (_actorByRendererId.TryGetValue(id, out var existing))
                {
                    RestoreActor(existing);
                    RemoveActorById(id);
                }
                return;
            }

            RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true);
        }

        private void TrackWatchSlot(UIWatch_Com_Player slot)
        {
            if (slot == null || slot.isDisposed || !slot.visible) return;
            var graph = slot.loader_Animation;
            if (graph == null || graph.isDisposed) return;
            if (!(graph.displayObject is GoWrapper wrapper)) return;
            var wrapGo = wrapper.wrapTarget;
            if (!IsUnityObjectAlive(wrapGo)) return;

            var player = WatchPlayerDataField?.GetValue(slot) as RoomPlayer;
            int heroId = player?.Hero?.HeroId ?? 0;
            int skinId = player?.standingPainting?.ItemID ?? 0;
            if (heroId <= 0) return;

            var bundle = FindBundle(heroId, skinId);
            var comp = GetCharacterAnimatorSafe(wrapGo);
            var renderer = GetSpriteRendererSafe(wrapGo);
            if (!IsUnityObjectAlive(comp) || !IsUnityObjectAlive(renderer)) return;

            int id = GetInstanceIdSafe(renderer);
            if (bundle == null)
            {
                if (_actorByRendererId.TryGetValue(id, out var existing))
                {
                    RestoreActor(existing);
                    RemoveActorById(id);
                }
                return;
            }

            RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true);
        }

        /// <summary>
        /// 识别局内 UI 弹窗（UpgradeWindow / LandLotteryWindow / LandGambleWindow / LandEventWindow）里
        /// 由 CharacterAssetManager.PlayAnimation 生成的无 owner 小人：直接遍历 _cacheAnimationInstances 并按 Controller 名反查。
        /// </summary>
        private void SyncCharacterAssetUiActors()
        {
            try
            {
                if (!SimpleSingletonProvider<CharacterAssetManager>.hasInstance) return;
                var mgr = SimpleSingletonProvider<CharacterAssetManager>.inst;
                if (mgr == null) return;
                if (!(CharAssetAnimInstancesField?.GetValue(mgr) is HashSet<GameObject> instances) || instances.Count == 0)
                    return;

                EnsureLabelMap();
                if (_labelToBundle.Count == 0) return;

                foreach (var go in instances)
                {
                    if (!IsUnityObjectAlive(go)) continue;
                    var renderer = GetSpriteRendererSafe(go);
                    if (!IsUnityObjectAlive(renderer)) continue;

                    int id = GetInstanceIdSafe(renderer);
                    if (_actorByRendererId.ContainsKey(id)) continue;

                    var comp = GetCharacterAnimatorSafe(go);
                    if (!IsUnityObjectAlive(comp)) continue;

                    var bundle = ResolveUiBundleFromController(comp, out int ctrlId);
                    if (bundle != null)
                    {
                        var actor = RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true);
                        if (actor != null) actor.LastControllerId = ctrlId;
                    }
                }
            }
            catch { }
        }

        /// <summary>
        /// 大厅/商店/抽卡/通行证等非战斗 UI 场景中，通用识别所有通过 ExternalAssetManager.PlayAnimationInUI 创建的小人
        /// （通过 PlayableGraph 根 Playable 的 AnimationClip 引用反查 animationAssetDict 键名）。
        /// 仅在非对局场景运行，避免对局内触发全场景 FindObjectsOfType。
        /// </summary>
        private void SyncLobbyExternalUiActors()
        {
            try
            {
                if (!SimpleSingletonProvider<ExternalAssetManager>.hasInstance) return;
                var extMgr = SimpleSingletonProvider<ExternalAssetManager>.inst;
                if (extMgr == null) return;
                if (!(ExternalAssetAnimDictField?.GetValue(extMgr) is IDictionary animDict) || animDict.Count == 0)
                    return;

                EnsureLabelMap();
                if (_labelToBundle.Count == 0) return;

                var all = FindCharacterAnimatorsSafe();
                if (all == null || all.Length == 0) return;

                for (int i = 0; i < all.Length; i++)
                {
                    var comp = all[i];
                    if (!IsUnityObjectAlive(comp)) continue;

                    var renderer = GetSpriteRendererSafe(comp);
                    if (!IsUnityObjectAlive(renderer)) continue;

                    int id = GetInstanceIdSafe(renderer);
                    if (_actorByRendererId.ContainsKey(id) || _unmatchedUiRenderers.Contains(id))
                        continue;

                    if (comp.owner?.player != null) continue;

                    HeroAnimBundle bundle = ResolveUiBundleFromController(comp, out int ctrlId);
                    bool resolvedStateReady = ctrlId != 0;

                    if (bundle == null)
                    {
                        bundle = ResolveUiBundleFromPlayableGraph(comp, animDict, out bool graphValid);
                        resolvedStateReady |= graphValid;
                    }

                    if (bundle != null)
                    {
                        var actor = RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true);
                        if (actor != null) actor.LastControllerId = ctrlId;
                    }
                    else if (resolvedStateReady)
                    {
                        // 已加载出明确的原版控制器/Clip 但不属于任何自定义皮肤，缓存跳过，避免后续周期重复检测
                        _unmatchedUiRenderers.Add(id);
                    }
                }
            }
            catch { }
        }

        private TrackedActor RegisterOrUpdateActor(
            int rendererId,
            Component comp,
            SpriteRenderer renderer,
            HeroAnimBundle bundle,
            bool isBattleActor,
            bool isUiActor)
        {
            if (_actorByRendererId.TryGetValue(rendererId, out var existing))
            {
                existing.Component = comp;
                existing.Renderer = renderer;
                existing.IsBattleActor = isBattleActor;
                existing.IsUiActor = isUiActor;
                if (existing.Bundle != bundle)
                {
                    RestoreActor(existing);
                    existing.Bundle = bundle;
                    existing.Applied = null;
                    existing.LastResolvedClip = null;
                    existing.CurrentAction = "";
                    existing.ElapsedSec = 0;
                    existing.LastOrigIndex = -1;
                    existing.LastTime = GetUnityTimeSafe();
                }
                return existing;
            }

            var actor = new TrackedActor
            {
                RendererId = rendererId,
                Component = comp,
                Renderer = renderer,
                Bundle = bundle,
                IsBattleActor = isBattleActor,
                IsUiActor = isUiActor,
                LastTime = GetUnityTimeSafe()
            };
            if (comp is CharacterAnimator)
            {
                try { actor.CachedAnimator = CharacterAnimatorField?.GetValue(comp); } catch { }
            }
            else if (isBattleActor)
            {
                try { actor.CachedDirector = BattleActorPlayerProp?.GetValue(comp, null); } catch { }
            }

            _actors.Add(actor);
            _actorByRendererId[rendererId] = actor;
            _unmatchedUiRenderers.Remove(rendererId);
            return actor;
        }

        private void RemoveActorAt(int index)
        {
            var a = _actors[index];
            _actors.RemoveAt(index);
            _actorByRendererId.Remove(a.RendererId);
        }

        private void RemoveActorById(int rendererId)
        {
            if (!_actorByRendererId.Remove(rendererId)) return;
            for (int i = _actors.Count - 1; i >= 0; i--)
            {
                if (_actors[i].RendererId == rendererId)
                {
                    _actors.RemoveAt(i);
                    break;
                }
            }
        }

        private void PruneDeadActors()
        {
            for (int i = _actors.Count - 1; i >= 0; i--)
            {
                var a = _actors[i];
                if (!IsUnityObjectAlive(a.Renderer) || !IsUnityObjectAlive(a.Component))
                    RemoveActorAt(i);
            }
        }

        // =====================================================================
        // UI CharacterLabel 反查（Controller 名 + ExternalAssetManager PlayableGraph）
        // =====================================================================

        private void EnsureLabelMap()
        {
            if (_labelMapBuilt) return;
            try
            {
                if (StaticConfigure.Character?.InfoDict == null || StaticConfigure.Skin?.StandingPaintingDict == null)
                    return;

                _labelToBundle.Clear();
                var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                // 先放精确皮肤匹配，再放通配皮肤（SkinItemId == 0），精确皮肤优先
                foreach (var bundle in _bundles.Values)
                {
                    if (bundle.SkinItemId == 0) continue;
                    RegisterBundleLabels(bundle, ambiguous, overwriteWildcard: true);
                }
                foreach (var bundle in _bundles.Values)
                {
                    if (bundle.SkinItemId != 0) continue;
                    RegisterBundleLabels(bundle, ambiguous, overwriteWildcard: false);
                }

                foreach (string dup in ambiguous)
                    _labelToBundle.Remove(dup);

                _labelMapBuilt = true;
            }
            catch { }
        }

        private void RegisterBundleLabels(HeroAnimBundle bundle, HashSet<string> ambiguous, bool overwriteWildcard)
        {
            if (!StaticConfigure.Character.InfoDict.TryGetValue(bundle.HeroId, out var hero)) return;
            if (!StaticConfigure.Skin.StandingPaintingDict.TryGetValue(hero.StandingPainting, out var group)) return;
            var items = group.SkinStandingPaintingConfigureItems;
            if (items == null) return;

            for (int i = 0; i < items.Count; i++)
            {
                var skin = items[i];
                if (bundle.SkinItemId != 0 && skin.ItemID != bundle.SkinItemId) continue;
                string label = skin.GetCharacterLabel();
                if (string.IsNullOrEmpty(label)) continue;

                if (_labelToBundle.TryGetValue(label, out var existing))
                {
                    if (existing != bundle)
                    {
                        if (overwriteWildcard && existing.SkinItemId == 0)
                            _labelToBundle[label] = bundle;
                        else if (existing.SkinItemId != 0 && bundle.SkinItemId == 0)
                            continue;
                        else
                            ambiguous.Add(label);
                    }
                }
                else
                {
                    _labelToBundle[label] = bundle;
                }
            }
        }

        private HeroAnimBundle ResolveUiBundleFromController(CharacterAnimator comp, out int controllerId)
        {
            controllerId = 0;
            try
            {
                object anim = CharacterAnimatorField?.GetValue(comp);
                if (anim == null) return null;
                EnsureAnimatorReflection(anim);
                if (_animatorControllerProp == null) return null;

                var ctrl = _animatorControllerProp.GetValue(anim, null) as UnityEngine.Object;
                if (!IsUnityObjectAlive(ctrl)) return null;

                controllerId = GetInstanceIdSafe(ctrl);
                string ctrlName = GetObjectNameSafe(ctrl);
                if (CharacterAnimLogic.TryExtractLabelFromControllerName(ctrlName, out string label)
                    && _labelToBundle.TryGetValue(label, out var bundle))
                {
                    return bundle;
                }
            }
            catch { }
            return null;
        }

        private HeroAnimBundle ResolveUiBundleFromPlayableGraph(CharacterAnimator comp, IDictionary animDict, out bool graphValid)
        {
            graphValid = false;
            try
            {
                if (CharacterAnimatorPlayableGraphField == null) return null;
                object rawGraph = CharacterAnimatorPlayableGraphField.GetValue(comp);
                if (!(rawGraph is PlayableGraph graph)) return null;

                if (!TryGetRootPlayableSafe(graph, out Playable root))
                    return null;
                graphValid = true;

                UnityEngine.Object clip = ExtractAnimationClipFromPlayable(root);
                if (!IsUnityObjectAlive(clip)) return null;

                RebuildExternalClipLookupIfNeeded(animDict);
                int clipId = GetInstanceIdSafe(clip);
                if (_externalClipIdToLabel.TryGetValue(clipId, out string label)
                    && _labelToBundle.TryGetValue(label, out var bundle))
                {
                    return bundle;
                }
            }
            catch { }
            return null;
        }

        private void RebuildExternalClipLookupIfNeeded(IDictionary animDict)
        {
            int count = animDict.Count;
            if (count == _lastExternalAnimDictCount) return;

            _externalClipIdToLabel.Clear();
            int validCount = 0;
            foreach (DictionaryEntry de in animDict)
            {
                if (!(de.Key is string key)) continue;
                if (!CharacterAnimLogic.TryExtractLabelFromExternalAnimKey(key, out string label)) continue;

                UnityEngine.Object clipObj = null;
                if (de.Value is AsyncOperationHandle<UnityEngine.Object> handle)
                {
                    if (handle.IsValid() && handle.IsDone)
                        clipObj = handle.Result;
                }
                if (IsUnityObjectAlive(clipObj))
                {
                    _externalClipIdToLabel[GetInstanceIdSafe(clipObj)] = label;
                    validCount++;
                }
            }
            // 仅当全部已加载完成时才固定缓存计数，防止异步加载中的条目被永久错过
            if (validCount >= count)
                _lastExternalAnimDictCount = count;
        }

        private static UnityEngine.Object ExtractAnimationClipFromPlayable(Playable root)
        {
            EnsureAnimClipPlayableReflection();
            if (_animClipPlayableExplicitOp == null || _animClipPlayableGetClip == null) return null;
            try
            {
                object acp = _animClipPlayableExplicitOp.Invoke(null, new object[] { root });
                if (acp == null) return null;
                return _animClipPlayableGetClip.Invoke(acp, null) as UnityEngine.Object;
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureAnimClipPlayableReflection()
        {
            if (_animClipPlayableResolved) return;
            _animClipPlayableResolved = true;
            try
            {
                Type acpType = RuntimeAssemblyService.FindType("UnityEngine.Animations.AnimationClipPlayable");
                if (acpType == null) return;
                _animClipPlayableGetClip = acpType.GetMethod("GetAnimationClip", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                var methods = acpType.GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int i = 0; i < methods.Length; i++)
                {
                    var m = methods[i];
                    if (m.Name != "op_Explicit" || m.ReturnType != acpType) continue;
                    var ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(Playable))
                    {
                        _animClipPlayableExplicitOp = m;
                        break;
                    }
                }
            }
            catch { }
        }

        private HeroAnimBundle FindBundle(int heroId, int skinId)
        {
            if (_bundles.TryGetValue(MakeKey(heroId, skinId), out var exact)) return exact;
            if (_bundles.TryGetValue(MakeKey(heroId, 0), out var wildcard)) return wildcard;
            return null;
        }

        // =====================================================================
        // 按需懒加载 + 纹理去重 + 多页图集支持 + 切场释放
        // =====================================================================

        private static bool HasValidAnimationSource(PlannedPatch p)
        {
            var e = p?.Entry;
            if (e == null) return false;
            if (!string.IsNullOrEmpty(e.AtlasFile)) return true;
            if (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || !string.IsNullOrEmpty(e.AtlasData))) return true;
            return e.Frames != null && e.Frames.Count > 0;
        }

        private void LoadActionClip(ActionClip clip)
        {
            clip.Loaded = true;
            clip.Sprites = LoadActionSprites(clip.Patch);
        }

        private Texture2D GetOrLoadSharedAtlasTexture(IContentPackSource source, string packId, string normalizedRelPath, string debugName)
        {
            string cacheKey = packId + "\n" + normalizedRelPath;
            if (_sharedTextures.TryGetValue(cacheKey, out var cached) && IsUnityObjectAlive(cached))
                return cached;

            byte[] imgBytes = source.ReadBytes(normalizedRelPath);
            NTexture nTex = AssetGateway.CreateNTexture(imgBytes, debugName, readable: false, compress: true);
            if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                return null;

            nTex.destroyMethod = DestroyMethod.None;
            _sharedTextures[cacheKey] = tex;
            _ownedTextures.Add(tex);
            return tex;
        }

        private List<Sprite> LoadActionSprites(PlannedPatch p)
        {
            var result = new List<Sprite>();
            if (p?.Entry == null || p.Pack?.Source == null) return result;

            var e = p.Entry;
            var source = p.Pack.Source;
            string packId = p.Pack.Manifest?.Id ?? "";

            // 1) 图集模式（AtlasFile + AtlasData JSON [支持单页与多页] 或 Cols/Rows 网格切片）
            string atlasRel = !string.IsNullOrEmpty(e.AtlasFile)
                ? e.AtlasFile
                : (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || !string.IsNullOrEmpty(e.AtlasData)) ? p.FromFile : "");
            if (!string.IsNullOrEmpty(atlasRel))
            {
                try
                {
                    string primaryNorm = ContentPackRules.NormalizeRelativePath(atlasRel);
                    List<AtlasFrame> frames = null;
                    List<string> pageImages = null;

                    if (!string.IsNullOrEmpty(e.AtlasData))
                    {
                        string jsonText = source.ReadText(ContentPackRules.NormalizeRelativePath(e.AtlasData));
                        if (CesiumJson.TryDeserialize(jsonText, out object node) && node is IDictionary<string, object> dict)
                            frames = AtlasParser.ParseFromJsonObject(dict, out pageImages);
                    }

                    Texture2D primaryTex = GetOrLoadSharedAtlasTexture(source, packId, primaryNorm, "atlas_" + p.Target);
                    if (primaryTex == null) return result;

                    if (frames == null && (e.Cols > 0 || e.Rows > 0 || e.CellWidth > 0))
                    {
                        frames = AtlasParser.BuildGridFrames(
                            GetTextureWidthSafe(primaryTex),
                            GetTextureHeightSafe(primaryTex),
                            e.Cols,
                            e.Rows,
                            e.CellWidth,
                            e.CellHeight,
                            e.FrameCount,
                            e.PivotX,
                            e.PivotY);
                    }

                    if (frames != null)
                    {
                        float ppu = (e.PixelsPerUnit > 0f ? e.PixelsPerUnit : 100f) / (e.Scale > 0f ? e.Scale : 1f);
                        var pageTexCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase)
                        {
                            [primaryNorm] = primaryTex
                        };

                        for (int i = 0; i < frames.Count; i++)
                        {
                            var f = frames[i];
                            string pageNorm = (f.Page > 0 || !string.IsNullOrEmpty(f.Image))
                                ? CharacterAnimLogic.ResolveAtlasPagePath(primaryNorm, pageImages, f.Page, f.Image)
                                : primaryNorm;

                            if (!pageTexCache.TryGetValue(pageNorm, out var tex))
                            {
                                tex = GetOrLoadSharedAtlasTexture(source, packId, pageNorm, "atlas_" + p.Target + "_p" + f.Page);
                                pageTexCache[pageNorm] = tex;
                            }
                            if (tex == null) continue;

                            int tw = GetTextureWidthSafe(tex);
                            int th = GetTextureHeightSafe(tex);
                            // 图集 JSON 原点在左上角，Unity Sprite rect 原点在左下角
                            int unityY = th - f.Y - f.Height;
                            if (f.X < 0 || unityY < 0 || f.X + f.Width > tw || unityY + f.Height > th) continue;

                            float px = f.HasPivot ? f.PivotX : e.PivotX;
                            float py = f.HasPivot ? f.PivotY : e.PivotY;
                            var sp = CreateSpriteSafe(tex, new Rect(f.X, unityY, f.Width, f.Height), new Vector2(px, py), ppu);
                            if (sp == null) continue;
                            SetObjectNameRaw(sp, "CP_" + packId + "_" + f.Name);
                            _ownedSprites.Add(sp);
                            result.Add(sp);
                        }
                    }
                    return result;
                }
                catch (Exception ex)
                {
                    _log.Warn($"加载动画图集失败 ({atlasRel}): {ex.Message}");
                    return result;
                }
            }

            // 2) 散帧列表模式（Frames）
            if (e.Frames != null && e.Frames.Count > 0)
            {
                float ppu = (e.PixelsPerUnit > 0f ? e.PixelsPerUnit : 100f) / (e.Scale > 0f ? e.Scale : 1f);
                var pivot = new Vector2(e.PivotX, e.PivotY);
                for (int i = 0; i < e.Frames.Count; i++)
                {
                    try
                    {
                        string rel = ContentPackRules.NormalizeRelativePath(e.Frames[i]);
                        Texture2D tex = GetOrLoadSharedAtlasTexture(source, packId, rel, "frame_" + i);
                        if (tex == null) continue;
                        var sp = CreateSpriteSafe(tex, new Rect(0, 0, GetTextureWidthSafe(tex), GetTextureHeightSafe(tex)), pivot, ppu);
                        if (sp == null) continue;
                        SetObjectNameRaw(sp, "CP_Frame_" + i);
                        _ownedSprites.Add(sp);
                        result.Add(sp);
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"加载散帧失败 ({e.Frames[i]}): {ex.Message}");
                    }
                }
            }
            return result;
        }

        private void ReleaseLoadedGraphics()
        {
            foreach (var b in _bundles.Values)
            {
                foreach (var clip in b.Actions.Values)
                {
                    clip.Sprites = null;
                    clip.Loaded = false;
                }
            }

            for (int i = 0; i < _ownedSprites.Count; i++)
            {
                try { if (IsUnityObjectAlive(_ownedSprites[i])) DestroyUnityObjectRaw(_ownedSprites[i]); } catch { }
            }
            _ownedSprites.Clear();

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                try { if (IsUnityObjectAlive(_ownedTextures[i])) DestroyUnityObjectRaw(_ownedTextures[i]); } catch { }
            }
            _ownedTextures.Clear();
            _sharedTextures.Clear();
            _spriteNameCache.Clear();
        }

        // =====================================================================
        // 速率读取、循环读取与缓存工具（零每帧 GetField/GetProperty）
        // =====================================================================

        private void GetOrParseSpriteInfo(Sprite sprite, out string action, out int origIdx)
        {
            if (ReferenceEquals(sprite, null) || !IsUnityObjectAlive(sprite))
            {
                action = "";
                origIdx = -1;
                return;
            }

            int id = GetInstanceIdSafe(sprite);
            if (_spriteNameCache.TryGetValue(id, out var cached))
            {
                action = cached.Action;
                origIdx = cached.FrameIndex;
                return;
            }

            string origName = GetObjectNameSafe(sprite);
            CharacterAnimLogic.ParseSpriteName(origName, out action, out origIdx);

            if (_spriteNameCache.Count >= 4096)
                _spriteNameCache.Clear();
            _spriteNameCache[id] = new ParsedSpriteInfo { Action = action, FrameIndex = origIdx };
        }

        private static float ReadActorRate(TrackedActor a)
        {
            try
            {
                if (a.IsBattleActor)
                {
                    object director = a.CachedDirector;
                    if (director == null && a.Component is BattleActor ba)
                    {
                        director = BattleActorPlayerProp?.GetValue(ba, null);
                        a.CachedDirector = director;
                    }
                    if (director != null)
                    {
                        EnsureDirectorReflection(director);
                        if (_directorStateProp != null && _directorStateProp.GetValue(director, null) is PlayState state && state == PlayState.Paused)
                            return 0f;
                        if (_directorGraphProp != null && _directorGraphProp.GetValue(director, null) is PlayableGraph graph)
                        {
                            if (TryReadPlayableGraphSpeedSafe(graph, out float graphSpeed))
                                return graphSpeed;
                        }
                    }
                    return ReadBattleRoleSpeedFallback();
                }

                if (a.IsUiActor && a.Component is CharacterAnimator uiCa && CharacterAnimatorPlayableGraphField != null)
                {
                    if (CharacterAnimatorPlayableGraphField.GetValue(uiCa) is PlayableGraph uiGraph
                        && TryReadPlayableGraphSpeedSafe(uiGraph, out float uiSpeed))
                    {
                        return uiSpeed;
                    }
                }

                if (a.Component is CharacterAnimator ca)
                {
                    object anim = a.CachedAnimator;
                    if (anim == null)
                    {
                        anim = CharacterAnimatorField?.GetValue(ca);
                        a.CachedAnimator = anim;
                    }
                    if (anim != null)
                    {
                        EnsureAnimatorReflection(anim);
                        if (_animatorSpeedProp != null && _animatorSpeedProp.GetValue(anim, null) is float sp)
                            return sp < 0f ? 0f : sp;
                    }
                }
            }
            catch { }
            return 1f;
        }

        private static bool IsBattleDirectorLooping(BattleActor battle)
        {
            if (battle == null || BattleActorWrapModeField == null) return false;
            try
            {
                object raw = BattleActorWrapModeField.GetValue(battle);
                // UnityEngine.Playables.DirectorWrapMode: Hold = 0, Loop = 1, None = 2
                return raw != null && Convert.ToInt32(raw, CultureInfo.InvariantCulture) == 1;
            }
            catch
            {
                return false;
            }
        }

        private static float ReadBattleRoleSpeedFallback()
        {
            try
            {
                if (SimpleSingletonProvider<SceneManager>.hasInstance)
                {
                    float speed = BattleConfig.RoleAnimatorSpeed;
                    return speed < 0f ? 0f : speed;
                }
            }
            catch { }
            return 1f;
        }

        private static bool IsInBattleScene()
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

        private static void EnsureAnimatorReflection(object anim)
        {
            if (_animatorReflectionResolved || anim == null) return;
            _animatorReflectionResolved = true;
            try
            {
                Type t = anim.GetType();
                _animatorSpeedProp = t.GetProperty("speed", BindingFlags.Public | BindingFlags.Instance);
                _animatorControllerProp = t.GetProperty("runtimeAnimatorController", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
        }

        private static void EnsureDirectorReflection(object director)
        {
            if (_directorReflectionResolved || director == null) return;
            _directorReflectionResolved = true;
            try
            {
                Type t = director.GetType();
                _directorStateProp = t.GetProperty("state", BindingFlags.Public | BindingFlags.Instance);
                _directorGraphProp = t.GetProperty("playableGraph", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
        }

        private static void RestoreActor(TrackedActor actor)
        {
            try
            {
                if (IsUnityObjectAlive(actor.Renderer)
                    && actor.Applied != null
                    && ReferenceEquals(GetRendererSpriteSafe(actor.Renderer), actor.Applied)
                    && IsUnityObjectAlive(actor.Original))
                {
                    SetRendererSpriteSafe(actor.Renderer, actor.Original);
                }
            }
            catch { }
        }

        private static bool TryParseTarget(string target, out int heroId, out int skinId, out string actionName)
        {
            heroId = 0;
            skinId = 0;
            actionName = "";
            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith("CharacterAnim:", StringComparison.OrdinalIgnoreCase))
                return false;

            string spec = target.Substring("CharacterAnim:".Length).Trim();
            int slash = spec.IndexOf('/');
            if (slash <= 0 || slash == spec.Length - 1) return false;

            string left = spec.Substring(0, slash).Trim();
            actionName = spec.Substring(slash + 1).Trim();
            int colon = left.IndexOf(':');
            if (colon > 0)
            {
                if (!int.TryParse(left.Substring(0, colon), NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId)) return false;
                int.TryParse(left.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out skinId);
            }
            else
            {
                if (!int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId)) return false;
            }
            return heroId > 0 && actionName.Length > 0;
        }

        private static long MakeKey(int heroId, int skinId) => ((long)heroId << 32) | (uint)skinId;

        public void Dispose()
        {
            if (_beforeRenderHooked)
            {
                UnhookBeforeRenderSafe();
            }
            for (int i = 0; i < _actors.Count; i++)
                RestoreActor(_actors[i]);
            _actors.Clear();
            _actorByRendererId.Clear();
            _unmatchedUiRenderers.Clear();
            _externalClipIdToLabel.Clear();
            _lastExternalAnimDictCount = -1;
            _labelToBundle.Clear();
            _labelMapBuilt = false;

            ReleaseLoadedGraphics();
            _bundles.Clear();
        }

        // =====================================================================
        // Unity ECall 隔离辅助（遵循 CESIUM004，NoInlining 不含 try/catch）
        // =====================================================================

        private void HookBeforeRenderSafe()
        {
            try
            {
                AddBeforeRenderRaw(OnBeforeRender);
                _beforeRenderHooked = true;
            }
            catch { }
        }

        private void UnhookBeforeRenderSafe()
        {
            try { RemoveBeforeRenderRaw(OnBeforeRender); } catch { }
            _beforeRenderHooked = false;
        }

        private static bool TryReadPlayableGraphSpeedSafe(PlayableGraph graph, out float speed)
        {
            speed = 1f;
            try { return TryReadPlayableGraphSpeedRaw(graph, out speed); }
            catch { return false; }
        }

        private static bool TryGetRootPlayableSafe(PlayableGraph graph, out Playable root)
        {
            root = default(Playable);
            try { return TryGetRootPlayableRaw(graph, out root); }
            catch { return false; }
        }

        private static float GetUnityTimeSafe()
        {
            try { return GetUnityTimeRaw(); }
            catch { return 0f; }
        }

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static bool IsActiveInHierarchySafe(Component comp)
        {
            try { return IsActiveInHierarchyRaw(comp); }
            catch { return false; }
        }

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        private static Sprite GetRendererSpriteSafe(SpriteRenderer r)
        {
            try { return GetRendererSpriteRaw(r); }
            catch { return null; }
        }

        private static void SetRendererSpriteSafe(SpriteRenderer r, Sprite s)
        {
            try { SetRendererSpriteRaw(r, s); }
            catch { }
        }

        private static int GetInstanceIdSafe(UnityEngine.Object obj)
        {
            try { return GetInstanceIdRaw(obj); }
            catch { return 0; }
        }

        private static string GetObjectNameSafe(UnityEngine.Object obj)
        {
            try { return GetObjectNameRaw(obj) ?? ""; }
            catch { return ""; }
        }

        private static SpriteRenderer GetSpriteRendererSafe(Component comp)
        {
            try { return GetSpriteRendererFromCompRaw(comp); }
            catch { return null; }
        }

        private static SpriteRenderer GetSpriteRendererSafe(GameObject go)
        {
            try { return GetSpriteRendererFromGoRaw(go); }
            catch { return null; }
        }

        private static CharacterAnimator GetCharacterAnimatorSafe(GameObject go)
        {
            try { return GetCharacterAnimatorFromGoRaw(go); }
            catch { return null; }
        }

        private static CharacterAnimator[] FindCharacterAnimatorsSafe()
        {
            try { return FindCharacterAnimatorsRaw(); }
            catch { return null; }
        }

        private static int GetTextureWidthSafe(Texture2D tex)
        {
            try { return GetTextureWidthRaw(tex); }
            catch { return 0; }
        }

        private static int GetTextureHeightSafe(Texture2D tex)
        {
            try { return GetTextureHeightRaw(tex); }
            catch { return 0; }
        }

        private static Sprite CreateSpriteSafe(Texture2D tex, Rect rect, Vector2 pivot, float ppu)
        {
            try { return CreateSpriteRaw(tex, rect, pivot, ppu); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddBeforeRenderRaw(UnityEngine.Events.UnityAction handler) => Application.onBeforeRender += handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveBeforeRenderRaw(UnityEngine.Events.UnityAction handler) => Application.onBeforeRender -= handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadPlayableGraphSpeedRaw(PlayableGraph graph, out float speed)
        {
            speed = 1f;
            if (!graph.IsValid() || graph.GetRootPlayableCount() <= 0) return false;
            Playable root = graph.GetRootPlayable(0);
            if (!root.IsValid()) return false;
            float sp = (float)root.GetSpeed();
            speed = sp < 0f ? 0f : sp;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryGetRootPlayableRaw(PlayableGraph graph, out Playable root)
        {
            root = default(Playable);
            if (!graph.IsValid() || graph.GetRootPlayableCount() <= 0) return false;
            root = graph.GetRootPlayable(0);
            return root.IsValid();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetUnityTimeRaw() => Time.time;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsActiveInHierarchyRaw(Component comp) => comp.gameObject.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite GetRendererSpriteRaw(SpriteRenderer r) => r.sprite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererSpriteRaw(SpriteRenderer r, Sprite s) => r.sprite = s;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetObjectNameRaw(UnityEngine.Object obj) => obj.name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer GetSpriteRendererFromCompRaw(Component comp) => comp.GetComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer GetSpriteRendererFromGoRaw(GameObject go) => go.GetComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CharacterAnimator GetCharacterAnimatorFromGoRaw(GameObject go) => go.GetComponent<CharacterAnimator>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CharacterAnimator[] FindCharacterAnimatorsRaw() => UnityEngine.Object.FindObjectsOfType<CharacterAnimator>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureWidthRaw(Texture2D tex) => tex.width;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureHeightRaw(Texture2D tex) => tex.height;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite CreateSpriteRaw(Texture2D tex, Rect rect, Vector2 pivot, float ppu) =>
            Sprite.Create(tex, rect, pivot, ppu, 0, SpriteMeshType.FullRect);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetObjectNameRaw(UnityEngine.Object obj, string name) => obj.name = name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);
    }
}
