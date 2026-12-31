using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using Core;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using GameLogic;
using party.model;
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
            public CharacterAnimSpeedMode SpeedMode = CharacterAnimSpeedMode.LinearTimeScale;
            public float? MaxSpeedMultiplier;
            public BattleAnimTriggerPhase TriggerPhase;
            public BattleAnimRole BattleRole;
            public string TriggerVideoKey;
            public string NextLoopAction;
            public bool HoldAfter;
            public bool CompleteBeforeYield;
            public int? MinDice;
            public int? MaxDice;
            public List<CompiledAnimHitCue> HitCues;
            public PlannedPatch Patch;
            public List<Sprite> Sprites;
            public bool Loaded;
            public bool MetadataPrepared;
            public bool IsAtlasMode;
            public string PrimaryAtlasNorm;
            public List<AtlasFrame> ParsedAtlasFrames;
            public List<string> PageImages;
            public List<string> RequiredTextureRelPaths;
        }

        private struct PendingBattleTrigger
        {
            public BattleAnimTriggerPhase Phase;
            public long SourcePlayerId;
            public int Dice;
            public int BattleSerial;
            public string TriggerVideoKey;
        }

        private sealed class PrewarmPageTask
        {
            public IContentPackSource Source;
            public string PackId;
            public string NormalizedRelPath;
            public string DebugName;
            public string CacheKey;
        }

        private sealed class HeroAnimBundle
        {
            public int HeroId;
            public int SkinItemId; // 0 = 通配全部皮肤
            public Dictionary<string, ActionClip> Actions = new Dictionary<string, ActionClip>(StringComparer.OrdinalIgnoreCase);
            public List<ActionClip> PhaseTriggers;
            public ActionClip FallbackIdle;
            public bool PrewarmQueued;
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
            public BattleAnimRole CampRole;
            public long BattlePlayerId;
            public object CachedAnimator;
            public object CachedDirector;
            public Sprite Original;
            public Sprite LastParsedOriginal;
            public string LastParsedAction = "";
            public int LastParsedOrigIdx = -1;
            public ActionClip LastResolvedClip;
            public ActionClip PhaseOverrideClip;
            public bool PhaseOverrideInHoldLoop;
            public BattleAnimTriggerPhase PhaseOverrideOriginPhase;
            public bool PhaseOverrideCompleteBeforeYield;
            public double PhaseOverrideElapsedSec;
            public float PhaseOverrideLastTime;
            public double PhaseOverrideLastWallSec;
            public double PhaseOverrideLastCueSec = -1.0;
            public Sprite Applied;
            public string CurrentAction = "";
            public double ElapsedSec;
            public float LastTime;
            public double LastWallSec;
            public double LastCueSec = -1.0;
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
        private readonly BattleHitCueFeedback _hitCueFeedback;
        private readonly List<CompiledAnimHitCue> _triggeredCuesBuffer = new List<CompiledAnimHitCue>(8);
        private bool _hasHitCues;

        // 后台异步读盘 + 主线程分帧预热（每帧最多上传 1 页图集，彻底消除首帧同步解码卡顿）
        private const long MaxPrefetchBufferBytes = 64L * 1024L * 1024L;
        private readonly object _prefetchLock = new object();
        private readonly Queue<PrewarmPageTask> _prefetchQueue = new Queue<PrewarmPageTask>();
        private readonly Dictionary<string, byte[]> _prefetchedBytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        private long _prefetchedTotalBytes;
        private bool _prefetchWorkerRunning;
        private volatile bool _disposed;
        private int _generation;

        private readonly Queue<PrewarmPageTask> _prewarmUploadQueue = new Queue<PrewarmPageTask>();
        private readonly HashSet<string> _prewarmQueuedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<ActionClip> _prewarmClips = new List<ActionClip>();
        private bool _loadedTextureSynchronouslyThisFrame;
        private bool _hasEnteredBattle;
        private bool _awaitingInitialMapActors;
        private long _awaitingMapActorsDeadlineTicks;
        private const long InitialMapCaptureBurstTicks = TimeSpan.TicksPerSecond * 15;

        private bool _fixFlicker = true;
        private bool _prewarmAnims = true;
        private bool _compressAtlases = false;
        private bool _beforeRenderHooked;
        private long _nextMapDiscoverTicks;
        private long _nextUiDiscoverTicks;

        // 战斗阶段动作覆写状态（跨线程事件入队，主线程 StepFrame 消费）
        private readonly object _battleTriggerLock = new object();
        private readonly Queue<PendingBattleTrigger> _pendingTriggers = new Queue<PendingBattleTrigger>();
        private bool _hasPhaseTriggers;
        private bool _subscribedBattleEvents;
        private bool _clearBattleOverridesPending;
        private int _battleSerial;
        private long _activeBattleId;
        private long _activeAttackerId;
        private long _activeDefenderId;
        private bool _firedAttackerRolled;
        private bool _firedDefenderChoice;
        private bool _firedBattleEntered;
        private bool _firedDefenderDead;
        private bool _directorWasActive;
        private long _directorAttackerId;
        private long _directorDefenderId;

        public CharacterAnimApplier(ModLogger log)
        {
            _log = log;
            _hitCueFeedback = new BattleHitCueFeedback(log);
        }

        public void Install(
            IList<PlannedPatch> plan,
            bool fixCharacterFlicker,
            bool prewarmCharacterAnims = true,
            bool compressCharacterAtlases = false)
        {
            Dispose();
            _disposed = false;
            _fixFlicker = fixCharacterFlicker;
            _prewarmAnims = prewarmCharacterAnims;
            _compressAtlases = compressCharacterAtlases;

            int clipCount = 0;
            int phaseTriggerCount = 0;
            int hitCueCount = 0;
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!TryParseTarget(p.Target, out int heroId, out int skinId, out string actionName)) continue;
                if (!HasValidAnimationSource(p)) continue;

                BattleAnimTriggerPhase triggerPhase = BattleAnimTriggerPhase.None;
                BattleAnimRole battleRole = BattleAnimRole.Auto;
                bool hasTriggerPhase = !string.IsNullOrWhiteSpace(p.Entry.TriggerPhase);
                if (hasTriggerPhase)
                {
                    if (!BattleAnimTriggerLogic.TryParseTriggerPhase(p.Entry.TriggerPhase, out triggerPhase))
                    {
                        _log.Warn($"CharacterAnim 规则 TriggerPhase 无法识别，已跳过 ({p.Target}): {p.Entry.TriggerPhase}");
                        continue;
                    }
                    if (!BattleAnimTriggerLogic.TryParseBattleRole(p.Entry.BattleRole, out battleRole))
                    {
                        _log.Warn($"CharacterAnim 规则 BattleRole 无法识别，已按自动阵营处理 ({p.Target}): {p.Entry.BattleRole}");
                        battleRole = BattleAnimRole.Auto;
                    }
                    if (!BattleAnimTriggerLogic.IsValidDiceRange(p.Entry.MinDice, p.Entry.MaxDice))
                    {
                        _log.Warn($"CharacterAnim 规则 MinDice/MaxDice 非法，已跳过 ({p.Target}): MinDice={p.Entry.MinDice}, MaxDice={p.Entry.MaxDice}");
                        continue;
                    }
                }

                long key = MakeKey(heroId, skinId);
                if (!_bundles.TryGetValue(key, out var bundle))
                {
                    bundle = new HeroAnimBundle { HeroId = heroId, SkinItemId = skinId };
                    _bundles[key] = bundle;
                }

                float clipFps = p.Entry.Fps > 0f ? p.Entry.Fps : 30f;
                var compiledCues = AnimHitCueLogic.CompileCues(
                    p.ResolvedHitCues ?? p.Entry.HitCues,
                    p.ResolvedHitCues != null ? null : p.Entry.FrameEvents,
                    clipFps,
                    warn => _log.Warn($"CharacterAnim ({p.Target}): {warn}"));
                if (compiledCues != null && compiledCues.Count > 0)
                {
                    _hasHitCues = true;
                    hitCueCount += compiledCues.Count;
                }

                float? maxSpeedMult = p.Entry.MaxSpeedMultiplier.HasValue && p.Entry.MaxSpeedMultiplier.Value > 0f
                    && !float.IsNaN(p.Entry.MaxSpeedMultiplier.Value) && !float.IsInfinity(p.Entry.MaxSpeedMultiplier.Value)
                    ? p.Entry.MaxSpeedMultiplier
                    : null;
                string nextLoop = !string.IsNullOrWhiteSpace(p.Entry.NextLoopAction)
                    ? p.Entry.NextLoopAction.Trim()
                    : (p.Entry.HoldAction ?? "").Trim();

                var clip = new ActionClip
                {
                    ActionName = actionName,
                    Fps = clipFps,
                    Loop = p.Entry.Loop,
                    SpeedMode = CharacterAnimLogic.ResolveSpeedMode(
                        p.Entry.SpeedMode,
                        p.Entry.UseUnscaledTime,
                        p.Entry.RespectTimeScale,
                        p.Entry.RespectBattleSpeed,
                        CharacterAnimSpeedMode.LinearTimeScale),
                    MaxSpeedMultiplier = maxSpeedMult,
                    TriggerPhase = triggerPhase,
                    BattleRole = battleRole,
                    TriggerVideoKey = (p.Entry.TriggerVideoKey ?? "").Trim(),
                    NextLoopAction = nextLoop,
                    HoldAfter = p.Entry.HoldAfter,
                    CompleteBeforeYield = p.Entry.CompleteBeforeYield,
                    MinDice = p.Entry.MinDice,
                    MaxDice = p.Entry.MaxDice,
                    HitCues = compiledCues,
                    Patch = p
                };

                if (triggerPhase != BattleAnimTriggerPhase.None)
                {
                    if (bundle.PhaseTriggers == null)
                        bundle.PhaseTriggers = new List<ActionClip>();
                    bundle.PhaseTriggers.Add(clip);
                    _hasPhaseTriggers = true;
                    phaseTriggerCount++;
                }
                else
                {
                    bundle.Actions[actionName] = clip;
                    clipCount++;
                    if (string.Equals(actionName, "Idle", StringComparison.OrdinalIgnoreCase))
                        bundle.FallbackIdle = clip;
                }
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
                if (b.PhaseTriggers != null)
                {
                    for (int i = 0; i < b.PhaseTriggers.Count; i++)
                    {
                        var pt = b.PhaseTriggers[i];
                        if (!string.IsNullOrEmpty(pt.NextLoopAction) && ResolveNamedClipInBundle(b, pt.NextLoopAction) == null)
                        {
                            _log.Warn($"CharacterAnim ({pt.Patch?.Target}): NextLoopAction '{pt.NextLoopAction}' 未在角色 {b.HeroId} 动作包中找到，将回退普通结束行为");
                        }
                    }
                }
            }

            if ((_fixFlicker || _hasHitCues) && !_beforeRenderHooked)
            {
                HookBeforeRenderSafe();
            }

            if (_hasPhaseTriggers)
            {
                GameEvents.BattleUpdate += OnBattleUpdate;
                GameEvents.BattlePhaseChanged += OnBattlePhaseChanged;
                GameEvents.BattleDice += OnBattleDice;
                GameEvents.BattleChoice += OnBattleChoice;
                _subscribedBattleEvents = true;
                GameEvents.StartAutoHook();
            }

            if (IsInBattleScene())
            {
                _hasEnteredBattle = true;
                BeginInitialMapActorBurst();
            }

            string cueInfo = hitCueCount > 0 ? $", {hitCueCount} 个打击节点" : "";
            _log.Info($"CharacterAnimApplier 就绪: {_bundles.Count} 套角色动作包 ({clipCount} 个动作, {phaseTriggerCount} 条战斗阶段覆写{cueInfo}，分帧预热={_prewarmAnims}，DXT5压缩={_compressAtlases}，防闪烁={_fixFlicker})");
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (_bundles.Count == 0) return;

            PruneDeadActors();
            _unmatchedUiRenderers.Clear();
            _nextMapDiscoverTicks = 0;
            _nextUiDiscoverTicks = 0;

            bool inBattle = IsInBattleScene();
            if (!inBattle && _hasHitCues)
            {
                _hitCueFeedback.ResetAllFeedback();
            }
            if (inBattle)
            {
                _hasEnteredBattle = true;
                BeginInitialMapActorBurst();
            }
            else if (CharacterAnimLogic.ShouldReleaseGraphicsOnSceneChange(unloaded, inBattle: false, _hasEnteredBattle, _actors.Count))
            {
                // 仅在结束对局退回大厅/登录界面后释放动作显存，选人加载页 -> 进地图期间保留预热贴图实现零卡顿进图
                ReleaseLoadedGraphics();
                _hasEnteredBattle = false;
                _awaitingInitialMapActors = false;
            }
        }

        private void BeginInitialMapActorBurst()
        {
            _awaitingInitialMapActors = true;
            _awaitingMapActorsDeadlineTicks = DateTime.UtcNow.Ticks + InitialMapCaptureBurstTicks;
            _nextMapDiscoverTicks = 0;
        }

        /// <summary>在每帧 OnUpdate 顶部还原上一帧渲染前施加的 HitCues 增量位移与受击闪色，避免与 Cinemachine/Timeline 冲突。</summary>
        public void OnUpdateFrame()
        {
            if (_hasHitCues)
                _hitCueFeedback.RestoreBeforeUpdate();
        }

        public void StepFrame()
        {
            if (_bundles.Count == 0) return;
            _loadedTextureSynchronouslyThisFrame = false;

            // 1. PK 战斗小人直读 BattleShowDirector（零 FindObjectsOfType，且进战斗第 0 帧即接管）
            SyncBattleDirectorActors();
            if (_hasPhaseTriggers)
                ProcessPendingBattleTriggers();

            long nowTicks = DateTime.UtcNow.Ticks;
            if (_awaitingInitialMapActors)
            {
                bool allCaptured = SyncMapActors();
                if (allCaptured || nowTicks >= _awaitingMapActorsDeadlineTicks)
                {
                    _awaitingInitialMapActors = false;
                    _nextMapDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * 400;
                }
            }
            else if (nowTicks >= _nextMapDiscoverTicks)
            {
                _nextMapDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * 400;
                SyncMapActors();
                SyncCharacterAssetUiActors();
            }

            if (nowTicks >= _nextUiDiscoverTicks)
            {
                bool inBattle = IsInBattleScene();
                if (inBattle && !_hasEnteredBattle)
                {
                    _hasEnteredBattle = true;
                    BeginInitialMapActorBurst();
                }
                _nextUiDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * (inBattle ? 500 : 200);
                SyncDirectUiPanels();
                if (inBattle && _awaitingInitialMapActors)
                {
                    SyncCharacterAssetUiActors();
                }
                if (!inBattle)
                {
                    SyncLobbyExternalUiActors();
                }
            }

            ApplyAllActors(advanceClock: true);

            if (_hasHitCues)
            {
                _hitCueFeedback.StepFrame(GetWallSeconds());
            }

            // 2. 本帧未发生紧急同步解码时，按优先级每帧最多上传 1 页预热图集（选人加载期与开局前几帧无缝铺满）
            if (_prewarmAnims && !_loadedTextureSynchronouslyThisFrame)
            {
                StepPrewarmBudget();
            }
        }

        private void OnBeforeRender()
        {
            if (_bundles.Count == 0) return;
            if (_fixFlicker)
            {
                // 进局首帧若有尚未就位的自定义棋盘小人，在 GPU 渲染前立刻捕获并应用首帧，消除开局第 1 帧闪原皮
                if (_awaitingInitialMapActors)
                {
                    bool allCaptured = SyncMapActors();
                    if (allCaptured || DateTime.UtcNow.Ticks >= _awaitingMapActorsDeadlineTicks)
                        _awaitingInitialMapActors = false;
                }
                if (_actors.Count > 0)
                {
                    // 在 GPU 渲染前最后一微秒再强刷一次，防止游戏晚于 PostLateUpdate 的组件覆写回原皮
                    ApplyAllActors(advanceClock: false);
                }
            }
            if (_hasHitCues)
            {
                _hitCueFeedback.ApplyPreRenderEffects();
            }
        }

        private void ApplyAllActors(bool advanceClock)
        {
            if (_actors.Count == 0) return;
            float now = advanceClock ? GetUnityTimeSafe() : -1f;
            float timeScale = advanceClock ? GetTimeScaleSafe() : 1f;
            double wallNow = advanceClock ? GetWallSeconds() : -1.0;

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

                if (!advanceClock && a.Applied != null)
                {
                    if (_fixFlicker && !ReferenceEquals(current, a.Applied))
                        SetRendererSpriteSafe(a.Renderer, a.Applied);
                    continue;
                }
                if (now < 0f) now = GetUnityTimeSafe();
                if (wallNow < 0.0) wallNow = GetWallSeconds();
                if (advanceClock && timeScale < 0f) timeScale = GetTimeScaleSafe();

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

                // 战斗阶段覆写优先于普通待机动作：
                // 默认 LinearTimeScale 按 wallDt * Time.timeScale 严格 1.0x 线性推进，彻底消除 SpeedHack 2x 叠乘成 4x 的鬼畜现象。
                var phaseClip = a.PhaseOverrideClip;
                if (phaseClip != null)
                {
                    if (!phaseClip.Loaded)
                        LoadActionClip(phaseClip);

                    bool phaseLoop = a.PhaseOverrideInHoldLoop || phaseClip.Loop;
                    BattleAnimTriggerPhase effectiveOriginPhase = a.PhaseOverrideInHoldLoop ? a.PhaseOverrideOriginPhase : phaseClip.TriggerPhase;
                    bool effectiveCompleteBeforeYield = a.PhaseOverrideInHoldLoop ? a.PhaseOverrideCompleteBeforeYield : phaseClip.CompleteBeforeYield;

                    if (advanceClock)
                    {
                        double stepDt = ComputeActorDeltaSec(a, phaseClip.SpeedMode, wallNow - a.PhaseOverrideLastWallSec, now - a.PhaseOverrideLastTime, timeScale, phaseClip.MaxSpeedMultiplier);
                        if (stepDt > 0.0)
                            a.PhaseOverrideElapsedSec += stepDt;
                        a.PhaseOverrideLastTime = now;
                        a.PhaseOverrideLastWallSec = wallNow;
                    }

                    int ovCount = phaseClip.Sprites?.Count ?? 0;
                    if (advanceClock && phaseClip.HitCues != null && phaseClip.HitCues.Count > 0
                        && !a.IsUiActor && (effectiveOriginPhase == BattleAnimTriggerPhase.DefenderDead || !BattleAnimTriggerLogic.IsBattleDeadAction(action)))
                    {
                        double ovDur = ovCount > 0 && phaseClip.Fps > 0f ? ovCount / (double)phaseClip.Fps : 0.0;
                        DispatchClipHitCues(a, phaseClip, ref a.PhaseOverrideLastCueSec, a.PhaseOverrideElapsedSec, phaseLoop, ovDur);
                    }

                    // 非循环阶段覆写播完时，若配置了 NextLoopAction/HoldAction 且仍处于合法保持窗口，则零毫秒无缝衔接活循环
                    if (!a.PhaseOverrideInHoldLoop && BattleAnimTriggerLogic.ShouldChainToNextLoop(
                            a.IsBattleActor,
                            action,
                            effectiveOriginPhase,
                            phaseClip.Loop,
                            effectiveCompleteBeforeYield,
                            phaseClip.NextLoopAction,
                            ovCount,
                            phaseClip.Fps,
                            a.PhaseOverrideElapsedSec,
                            out double overflowSec))
                    {
                        var chainedClip = ResolveNamedClipInBundle(a.Bundle, phaseClip.NextLoopAction);
                        if (chainedClip != null)
                        {
                            a.PhaseOverrideClip = chainedClip;
                            a.PhaseOverrideInHoldLoop = true;
                            a.PhaseOverrideOriginPhase = effectiveOriginPhase;
                            a.PhaseOverrideCompleteBeforeYield = effectiveCompleteBeforeYield;
                            a.PhaseOverrideElapsedSec = overflowSec;
                            a.PhaseOverrideLastTime = now;
                            a.PhaseOverrideLastWallSec = wallNow;
                            a.PhaseOverrideLastCueSec = -1.0;
                            a.Applied = null;

                            phaseClip = chainedClip;
                            phaseLoop = true;
                            if (!phaseClip.Loaded)
                                LoadActionClip(phaseClip);
                            ovCount = phaseClip.Sprites?.Count ?? 0;
                        }
                    }

                    if (BattleAnimTriggerLogic.ShouldEndPhaseOverride(
                            a.IsBattleActor,
                            action,
                            effectiveOriginPhase,
                            phaseLoop,
                            a.PhaseOverrideInHoldLoop ? false : phaseClip.HoldAfter,
                            effectiveCompleteBeforeYield,
                            ovCount,
                            phaseClip.Fps,
                            a.PhaseOverrideElapsedSec))
                    {
                        ClearPhaseOverride(a);
                    }
                    else
                    {
                        int ovIdx = CharacterAnimLogic.ComputeFrameIndex(
                            ovCount,
                            phaseClip.Fps,
                            phaseLoop,
                            fixFlicker: true,
                            origIdx: -1,
                            elapsedSec: a.PhaseOverrideElapsedSec);
                        if (ovIdx >= 0 && ovIdx < ovCount)
                        {
                            Sprite chosenOv = phaseClip.Sprites[ovIdx];
                            if (chosenOv != null)
                            {
                                a.Applied = chosenOv;
                                if (!ReferenceEquals(current, chosenOv))
                                    SetRendererSpriteSafe(a.Renderer, chosenOv);
                            }
                        }
                        a.LastOrigIndex = origIdx;
                        continue;
                    }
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
                    if (a.Bundle == null || a.Bundle.Actions.Count == 0)
                    {
                        // 仅配置了战斗阶段覆写而未覆盖常驻动作时，覆写结束应还原回原版精灵
                        RestoreActor(a);
                        a.Applied = null;
                    }
                    else if (_fixFlicker && a.Applied != null && !ReferenceEquals(current, a.Applied))
                    {
                        SetRendererSpriteSafe(a.Renderer, a.Applied);
                    }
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
                    a.LastWallSec = wallNow;
                    a.LastCueSec = -1.0;
                }
                else if (advanceClock)
                {
                    double stepDt = ComputeActorDeltaSec(a, clip.SpeedMode, wallNow - a.LastWallSec, now - a.LastTime, timeScale, clip.MaxSpeedMultiplier);
                    if (stepDt > 0.0)
                        a.ElapsedSec += stepDt;
                    a.LastTime = now;
                    a.LastWallSec = wallNow;
                }
                a.LastOrigIndex = origIdx;

                if (advanceClock && clip.HitCues != null && clip.HitCues.Count > 0 && !a.IsUiActor)
                {
                    double clipDur = clip.Sprites.Count / (double)(clip.Fps > 0f ? clip.Fps : 30f);
                    DispatchClipHitCues(a, clip, ref a.LastCueSec, a.ElapsedSec, effectiveLoop, clipDur);
                }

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
                if (!IsUnityObjectAlive(sceneCtrl))
                {
                    OnBattleDirectorInactive();
                    return;
                }
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director) || !IsGameObjectActiveSafe(director.gameObject))
                {
                    OnBattleDirectorInactive();
                    return;
                }

                long dirAtk = director.attackerId;
                long dirDef = director.defendeId;
                if (!_directorWasActive || dirAtk != _directorAttackerId || dirDef != _directorDefenderId)
                {
                    _directorWasActive = true;
                    _directorAttackerId = dirAtk;
                    _directorDefenderId = dirDef;
                    _firedDefenderDead = false;
                    ClearAllBattlePhaseOverrides();
                    if (_hasHitCues)
                        _hitCueFeedback.ResetAllFeedback();
                    lock (_battleTriggerLock)
                    {
                        if (dirAtk != _activeAttackerId || dirDef != _activeDefenderId)
                        {
                            _activeAttackerId = dirAtk;
                            _activeDefenderId = dirDef;
                            _firedAttackerRolled = false;
                            _firedDefenderChoice = false;
                            _firedBattleEntered = false;
                            _battleSerial++;
                        }
                    }
                }

                // 侦测 BattleShowDirector._pkShowProcess == DefenderDead（斩杀 KO 触发点，每场战斗严格一次）
                if (_hasPhaseTriggers && !_firedDefenderDead && BattleContextTracker.IsInDefenderDeadProcess(director))
                {
                    _firedDefenderDead = true;
                    lock (_battleTriggerLock)
                    {
                        _pendingTriggers.Enqueue(new PendingBattleTrigger
                        {
                            Phase = BattleAnimTriggerPhase.DefenderDead,
                            SourcePlayerId = dirAtk,
                            Dice = GameEvents.AttackerPoint,
                            BattleSerial = _battleSerial
                        });
                    }
                }

                // 先追踪战斗角色，确保 BattleEntered 入队前已有活跃战斗角色可消费，避免首帧尚未激活时丢弃机会。
                bool trackedAny = false;
                trackedAny |= TrackBattleActor(director.attacker, BattleAnimRole.Attacker);
                trackedAny |= TrackBattleActor(director.victim, BattleAnimRole.Defender);
                trackedAny |= TrackBattleActor(director.ChainAttacker, BattleAnimRole.Auto);

                if (_hasPhaseTriggers && !_firedBattleEntered && trackedAny && (dirAtk != 0 || dirDef != 0))
                {
                    lock (_battleTriggerLock)
                    {
                        if (!_firedBattleEntered)
                        {
                            _firedBattleEntered = true;
                            _pendingTriggers.Enqueue(new PendingBattleTrigger
                            {
                                Phase = BattleAnimTriggerPhase.BattleEntered,
                                SourcePlayerId = dirAtk,
                                Dice = -1,
                                BattleSerial = _battleSerial
                            });
                        }
                    }
                }
            }
            catch { }
        }

        private void OnBattleDirectorInactive()
        {
            if (!_directorWasActive)
            {
                if (_hasHitCues && _hitCueFeedback.HasPendingVisualState)
                    _hitCueFeedback.ResetAllFeedback();
                return;
            }
            _directorWasActive = false;
            _directorAttackerId = 0;
            _directorDefenderId = 0;
            _firedDefenderDead = false;
            ClearAllBattlePhaseOverrides();
            if (_hasHitCues)
                _hitCueFeedback.ResetAllFeedback();
            lock (_battleTriggerLock)
            {
                _activeBattleId = 0;
                _activeAttackerId = 0;
                _activeDefenderId = 0;
                _firedAttackerRolled = false;
                _firedDefenderChoice = false;
                _firedBattleEntered = false;
                _pendingTriggers.Clear();
                _battleSerial++;
            }
        }

        private void ClearAllBattlePhaseOverrides()
        {
            for (int i = 0; i < _actors.Count; i++)
            {
                var a = _actors[i];
                if (a.IsBattleActor && a.PhaseOverrideClip != null)
                    ClearPhaseOverride(a);
            }
        }

        private static void ClearPhaseOverride(TrackedActor a)
        {
            a.PhaseOverrideClip = null;
            a.PhaseOverrideInHoldLoop = false;
            a.PhaseOverrideOriginPhase = BattleAnimTriggerPhase.None;
            a.PhaseOverrideCompleteBeforeYield = false;
            a.PhaseOverrideElapsedSec = 0;
            a.PhaseOverrideLastCueSec = -1.0;
            a.CurrentAction = "";
            a.LastResolvedClip = null;
        }

        private static ActionClip ResolveNamedClipInBundle(HeroAnimBundle bundle, string actionName)
        {
            if (bundle == null || string.IsNullOrWhiteSpace(actionName)) return null;
            var hit = CharacterAnimLogic.ResolveAction(bundle.Actions, actionName.Trim(), null);
            if (hit != null) return hit;
            if (bundle.PhaseTriggers != null)
            {
                for (int i = bundle.PhaseTriggers.Count - 1; i >= 0; i--)
                {
                    var pt = bundle.PhaseTriggers[i];
                    if (pt != null && string.Equals(pt.ActionName, actionName.Trim(), StringComparison.OrdinalIgnoreCase))
                        return pt;
                }
            }
            return null;
        }

        private void DispatchClipHitCues(
            TrackedActor actor,
            ActionClip clip,
            ref double lastCueSec,
            double currentElapsedSec,
            bool loop,
            double clipDurationSec)
        {
            _triggeredCuesBuffer.Clear();
            AnimHitCueLogic.CollectTriggeredCues(
                clip.HitCues,
                lastCueSec,
                currentElapsedSec,
                loop,
                clipDurationSec,
                _triggeredCuesBuffer);
            lastCueSec = currentElapsedSec;

            if (_triggeredCuesBuffer.Count == 0) return;

            var pack = clip.Patch?.Pack;
            for (int i = 0; i < _triggeredCuesBuffer.Count; i++)
            {
                _hitCueFeedback.TriggerCue(
                    _triggeredCuesBuffer[i],
                    pack,
                    actor.Component,
                    actor.CampRole,
                    actor.IsBattleActor);
            }
            _triggeredCuesBuffer.Clear();
        }

        private static BattleAnimTriggerSpec GetClipTriggerSpec(ActionClip clip)
        {
            return new BattleAnimTriggerSpec(clip.TriggerPhase, clip.BattleRole, clip.MinDice, clip.MaxDice, clip.TriggerVideoKey);
        }

        /// <summary>当前战斗小人是否有尚未播完首遍的 CompleteBeforeYield 阶段覆写动作（供顶层战斗闪图等待拔刀起手播完）。</summary>
        internal bool HasActiveIncompletePhaseOverride()
        {
            if (!_hasPhaseTriggers || _actors.Count == 0) return false;
            for (int i = 0; i < _actors.Count; i++)
            {
                var a = _actors[i];
                if (!a.IsBattleActor || a.PhaseOverrideClip == null || a.PhaseOverrideInHoldLoop) continue;
                var clip = a.PhaseOverrideClip;
                if (!clip.CompleteBeforeYield || clip.Loop) continue;
                if (clip.TriggerPhase == BattleAnimTriggerPhase.None
                    || clip.TriggerPhase == BattleAnimTriggerPhase.ForegroundVideoEnded
                    || clip.TriggerPhase == BattleAnimTriggerPhase.DefenderDead)
                    continue;

                if (!clip.Loaded)
                    LoadActionClip(clip);

                int count = clip.Sprites?.Count ?? 0;
                if (BattleAnimTriggerLogic.IsIncompleteBlockingPhaseOverride(
                        clip.TriggerPhase,
                        clip.Loop,
                        clip.CompleteBeforeYield,
                        count,
                        clip.Fps,
                        a.PhaseOverrideElapsedSec))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>战斗顶层闪图（Foreground: true）结束/开始淡出时触发收刀等收尾阶段动作。</summary>
        internal void NotifyForegroundVideoEnded(string videoKey)
        {
            if (!_hasPhaseTriggers) return;

            int dice = GameEvents.AttackerPoint;
            if (dice < 0)
            {
                try
                {
                    var fightData = SimpleSingletonProvider<GameLogicManager>.hasInstance
                        ? SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData
                        : null;
                    if (fightData?.attackerInfo != null && (fightData.attackerInfo.Point > 0 || fightData.isEnd))
                        dice = fightData.attackerInfo.Point;
                }
                catch { }
            }

            lock (_battleTriggerLock)
            {
                _pendingTriggers.Enqueue(new PendingBattleTrigger
                {
                    Phase = BattleAnimTriggerPhase.ForegroundVideoEnded,
                    SourcePlayerId = _activeAttackerId,
                    Dice = dice,
                    BattleSerial = _battleSerial,
                    TriggerVideoKey = videoKey ?? ""
                });
            }

            // 同帧立刻消费并切换第一帧，避免 100ms 淡出底层短暂闪回原版动作
            ProcessPendingBattleTriggers();
            ApplyAllActors(advanceClock: false);
        }

        private void OnBattleUpdate(Battle b)
        {
            if (b == null || b.Attacker == null || b.Defender == null) return;
            lock (_battleTriggerLock)
            {
                bool sameBattle = b.BattleId == _activeBattleId
                    && b.Attacker.PlayerId == _activeAttackerId
                    && b.Defender.PlayerId == _activeDefenderId;
                if (!b.IsEnd && !sameBattle)
                {
                    _activeBattleId = b.BattleId;
                    _activeAttackerId = b.Attacker.PlayerId;
                    _activeDefenderId = b.Defender.PlayerId;
                    _firedAttackerRolled = false;
                    _firedDefenderChoice = false;
                    _firedBattleEntered = false;
                    _battleSerial++;
                    _pendingTriggers.Clear();
                    _clearBattleOverridesPending = true;
                }
            }
        }

        private void OnBattlePhaseChanged(Battle b, BattlePhase phase)
        {
            if (phase == BattlePhase.AttackerRolled)
            {
                int dice = GameEvents.AttackerPoint;
                long atkId = b?.Attacker?.PlayerId ?? 0;
                lock (_battleTriggerLock)
                {
                    if (_firedAttackerRolled) return;
                    if (atkId != 0 && _activeAttackerId != 0 && atkId != _activeAttackerId) return;
                    _firedAttackerRolled = true;
                    _pendingTriggers.Enqueue(new PendingBattleTrigger
                    {
                        Phase = BattleAnimTriggerPhase.AttackerRolled,
                        SourcePlayerId = atkId,
                        Dice = dice,
                        BattleSerial = _battleSerial
                    });
                }
                return;
            }

            // 部分 PVE 怪物战斗跳过 BattleChoiceS2C 直接下发 BattleS2C(IsEnd = true)，在此兜底补发守方选择阶段。
            if (phase == BattlePhase.Ended && b?.Defender != null)
            {
                long defId = b.Defender.PlayerId;
                lock (_battleTriggerLock)
                {
                    if (_firedDefenderChoice) return;
                    if (defId != 0 && _activeDefenderId != 0 && defId != _activeDefenderId) return;
                    _firedDefenderChoice = true;
                    _pendingTriggers.Enqueue(new PendingBattleTrigger
                    {
                        Phase = b.Defender.Dodge ? BattleAnimTriggerPhase.DefenderDodge : BattleAnimTriggerPhase.DefenderDefend,
                        SourcePlayerId = defId,
                        Dice = b.Defender.Point,
                        BattleSerial = _battleSerial
                    });
                }
            }
        }

        private void OnBattleDice(long playerId, int point)
        {
            lock (_battleTriggerLock)
            {
                if (_activeAttackerId != 0 && playerId != _activeAttackerId) return;
                if (_firedAttackerRolled) return;
                _firedAttackerRolled = true;
                _pendingTriggers.Enqueue(new PendingBattleTrigger
                {
                    Phase = BattleAnimTriggerPhase.AttackerRolled,
                    SourcePlayerId = playerId,
                    Dice = point,
                    BattleSerial = _battleSerial
                });
            }
        }

        private void OnBattleChoice(long playerId, int point, bool dodge, bool existFightBack)
        {
            lock (_battleTriggerLock)
            {
                if (_activeDefenderId != 0 && playerId != _activeDefenderId) return;
                if (_firedDefenderChoice) return;
                _firedDefenderChoice = true;
                _pendingTriggers.Enqueue(new PendingBattleTrigger
                {
                    Phase = dodge ? BattleAnimTriggerPhase.DefenderDodge : BattleAnimTriggerPhase.DefenderDefend,
                    SourcePlayerId = playerId,
                    Dice = point,
                    BattleSerial = _battleSerial
                });
            }
        }

        private void ProcessPendingBattleTriggers()
        {
            bool clearPending;
            List<PendingBattleTrigger> batch = null;
            int currentSerial;
            lock (_battleTriggerLock)
            {
                clearPending = _clearBattleOverridesPending;
                _clearBattleOverridesPending = false;
                currentSerial = _battleSerial;
                if (_pendingTriggers.Count > 0)
                {
                    batch = new List<PendingBattleTrigger>(_pendingTriggers.Count);
                    while (_pendingTriggers.Count > 0)
                        batch.Add(_pendingTriggers.Dequeue());
                }
            }

            if (clearPending)
                ClearAllBattlePhaseOverrides();

            if (batch == null || batch.Count == 0) return;

            float now = GetUnityTimeSafe();
            double wallNow = GetWallSeconds();
            for (int t = 0; t < batch.Count; t++)
            {
                var trig = batch[t];
                if (trig.BattleSerial != currentSerial) continue;

                for (int i = 0; i < _actors.Count; i++)
                {
                    var a = _actors[i];
                    if (!a.IsBattleActor) continue;
                    if (a.CampRole != BattleAnimRole.Attacker && a.CampRole != BattleAnimRole.Defender) continue;
                    var triggers = a.Bundle?.PhaseTriggers;
                    if (triggers == null || triggers.Count == 0) continue;

                    var matched = BattleAnimTriggerLogic.SelectPhaseTrigger(
                        triggers,
                        GetClipTriggerSpec,
                        trig.Phase,
                        a.CampRole,
                        trig.Dice,
                        trig.TriggerVideoKey);
                    if (matched == null)
                    {
                        // 骰点 / 守方选择 / 斩杀事件到达时，自动打断未配后续触发器的 BattleEntered 入场演出
                        if (a.PhaseOverrideClip != null
                            && (a.PhaseOverrideInHoldLoop ? a.PhaseOverrideOriginPhase : a.PhaseOverrideClip.TriggerPhase) == BattleAnimTriggerPhase.BattleEntered
                            && (trig.Phase == BattleAnimTriggerPhase.AttackerRolled
                                || trig.Phase == BattleAnimTriggerPhase.DefenderChosen
                                || trig.Phase == BattleAnimTriggerPhase.DefenderDefend
                                || trig.Phase == BattleAnimTriggerPhase.DefenderDodge
                                || trig.Phase == BattleAnimTriggerPhase.DefenderDead))
                        {
                            ClearPhaseOverride(a);
                        }
                        continue;
                    }

                    a.PhaseOverrideClip = matched;
                    a.PhaseOverrideInHoldLoop = false;
                    a.PhaseOverrideOriginPhase = matched.TriggerPhase;
                    a.PhaseOverrideCompleteBeforeYield = matched.CompleteBeforeYield;
                    a.PhaseOverrideElapsedSec = 0;
                    a.PhaseOverrideLastTime = now;
                    a.PhaseOverrideLastWallSec = wallNow;
                    a.PhaseOverrideLastCueSec = -1.0;
                    a.Applied = null;
                }
            }
        }

        private bool TrackBattleActor(BattleActor battle, BattleAnimRole campRole)
        {
            if (!IsUnityObjectAlive(battle) || !IsUnityObjectAlive(battle.actorRenderer)) return false;
            if (!IsGameObjectActiveSafe(battle.gameObject)) return false;

            var data = BattleActorPlayerDataField?.GetValue(battle) as BattlePlayerData;
            var player = data?.player;
            if (player?.Hero == null || player.standingPainting == null) return false;

            var bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
            var renderer = GetSpriteRendererSafe(battle.actorRenderer);
            if (!IsUnityObjectAlive(renderer)) return false;

            int id = GetInstanceIdSafe(renderer);
            if (bundle == null)
            {
                if (_actorByRendererId.TryGetValue(id, out var existing))
                {
                    RestoreActor(existing);
                    RemoveActorById(id);
                }
                return false;
            }

            var actor = RegisterOrUpdateActor(id, battle, renderer, bundle, isBattleActor: true, isUiActor: false, prewarmBundle: true);
            if (actor != null)
            {
                if (actor.CampRole != campRole || actor.BattlePlayerId != player.Id)
                {
                    actor.CampRole = campRole;
                    actor.BattlePlayerId = player.Id;
                    if (actor.PhaseOverrideClip != null)
                        ClearPhaseOverride(actor);
                }
                return true;
            }
            return false;
        }

        private bool SyncMapActors()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var battleLogic = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var players = battleLogic?.PlayerDatas;
                if (players == null || players.Count == 0) return false;

                _hasEnteredBattle = true;
                bool allMatchedCaptured = true;
                for (int i = 0; i < players.Count; i++)
                {
                    var pd = players[i];
                    var player = pd?.player;
                    if (player?.Hero == null || player.standingPainting == null) continue;

                    var bundle = FindBundle(player.Hero.HeroId, player.standingPainting.ItemID);
                    if (bundle == null) continue;

                    var comp = pd.CharacterInst?.characterAnimator;
                    if (!IsUnityObjectAlive(comp))
                    {
                        allMatchedCaptured = false;
                        continue;
                    }

                    var renderer = GetSpriteRendererSafe(comp);
                    if (!IsUnityObjectAlive(renderer))
                    {
                        allMatchedCaptured = false;
                        continue;
                    }

                    int id = GetInstanceIdSafe(renderer);
                    RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: false, prewarmBundle: true);
                }
                return allMatchedCaptured;
            }
            catch
            {
                return false;
            }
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

            RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true, prewarmBundle: true);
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

            RegisterOrUpdateActor(id, comp, renderer, bundle, isBattleActor: false, isUiActor: true, prewarmBundle: true);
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
            bool isUiActor,
            bool prewarmBundle = false)
        {
            if (prewarmBundle && _prewarmAnims && bundle != null && !bundle.PrewarmQueued)
            {
                ScheduleBundlePrewarm(bundle);
            }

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
                    existing.PhaseOverrideClip = null;
                    existing.PhaseOverrideElapsedSec = 0;
                    existing.PhaseOverrideLastCueSec = -1.0;
                    existing.CurrentAction = "";
                    existing.ElapsedSec = 0;
                    existing.LastCueSec = -1.0;
                    existing.LastOrigIndex = -1;
                    existing.LastTime = GetUnityTimeSafe();
                    existing.LastWallSec = GetWallSeconds();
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
                LastTime = GetUnityTimeSafe(),
                LastWallSec = GetWallSeconds()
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
            clip.Sprites = LoadActionSprites(clip, allowSyncRead: true);
        }

        private void ScheduleBundlePrewarm(HeroAnimBundle bundle)
        {
            bundle.PrewarmQueued = true;
            int capacity = bundle.Actions.Count + (bundle.PhaseTriggers?.Count ?? 0);
            var ordered = new List<ActionClip>(capacity);
            foreach (var clip in bundle.Actions.Values)
            {
                if (!clip.Loaded)
                    ordered.Add(clip);
            }
            if (bundle.PhaseTriggers != null)
            {
                for (int i = 0; i < bundle.PhaseTriggers.Count; i++)
                {
                    var clip = bundle.PhaseTriggers[i];
                    if (clip != null && !clip.Loaded)
                        ordered.Add(clip);
                }
            }
            if (ordered.Count == 0) return;

            ordered.Sort((a, b) =>
            {
                int pa = a.TriggerPhase != BattleAnimTriggerPhase.None ? 1 : CharacterAnimLogic.GetActionPrewarmPriority(a.ActionName);
                int pb = b.TriggerPhase != BattleAnimTriggerPhase.None ? 1 : CharacterAnimLogic.GetActionPrewarmPriority(b.ActionName);
                if (pa != pb) return pa.CompareTo(pb);
                return string.Compare(a.ActionName, b.ActionName, StringComparison.OrdinalIgnoreCase);
            });

            int queuedPages = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                var clip = ordered[i];
                EnsureClipMetadata(clip);
                if (clip.RequiredTextureRelPaths == null || clip.RequiredTextureRelPaths.Count == 0) continue;

                var source = clip.Patch?.Pack?.Source;
                if (source == null) continue;
                string packId = clip.Patch.Pack.Manifest?.Id ?? "";

                _prewarmClips.Add(clip);
                for (int j = 0; j < clip.RequiredTextureRelPaths.Count; j++)
                {
                    string relNorm = clip.RequiredTextureRelPaths[j];
                    string cacheKey = packId + "\n" + relNorm;
                    if (_sharedTextures.ContainsKey(cacheKey) || !_prewarmQueuedKeys.Add(cacheKey))
                        continue;

                    var task = new PrewarmPageTask
                    {
                        Source = source,
                        PackId = packId,
                        NormalizedRelPath = relNorm,
                        DebugName = "atlas_" + clip.Patch.Target + (j > 0 ? "_p" + j : ""),
                        CacheKey = cacheKey
                    };
                    _prewarmUploadQueue.Enqueue(task);
                    EnqueueBackgroundPrefetch(task);
                    queuedPages++;
                }
            }

            if (queuedPages > 0)
            {
                _log.Info($"开始分帧预热角色动作: Hero={bundle.HeroId} Skin={bundle.SkinItemId} ({ordered.Count} 个动作, {queuedPages} 页图集)");
            }
        }

        private void EnqueueBackgroundPrefetch(PrewarmPageTask task)
        {
            int genToRun = -1;
            lock (_prefetchLock)
            {
                if (_disposed) return;
                if (_prefetchedBytes.ContainsKey(task.CacheKey)) return;
                _prefetchQueue.Enqueue(task);
                if (!_prefetchWorkerRunning)
                {
                    _prefetchWorkerRunning = true;
                    genToRun = _generation;
                }
            }

            if (genToRun >= 0)
            {
                try
                {
                    var worker = new Thread(() => PrefetchWorkerLoop(genToRun))
                    {
                        IsBackground = true,
                        Name = "CPAnimPrefetch"
                    };
                    worker.Start();
                }
                catch
                {
                    lock (_prefetchLock) { _prefetchWorkerRunning = false; }
                }
            }
        }

        private void PrefetchWorkerLoop(int gen)
        {
            while (true)
            {
                PrewarmPageTask task = null;
                bool waitForBudget = false;
                lock (_prefetchLock)
                {
                    if (_disposed || gen != _generation || _prefetchQueue.Count == 0)
                    {
                        _prefetchWorkerRunning = false;
                        return;
                    }

                    if (_prefetchedTotalBytes >= MaxPrefetchBufferBytes)
                    {
                        waitForBudget = true;
                    }
                    else
                    {
                        task = _prefetchQueue.Dequeue();
                        if (_prefetchedBytes.ContainsKey(task.CacheKey))
                            task = null;
                    }
                }

                if (waitForBudget)
                {
                    Thread.Sleep(25);
                    continue;
                }

                if (task == null) continue;

                byte[] bytes = null;
                try
                {
                    bytes = task.Source.ReadBytes(task.NormalizedRelPath);
                }
                catch { }

                if (bytes != null && bytes.Length > 0)
                {
                    lock (_prefetchLock)
                    {
                        if (!_disposed && gen == _generation && !_prefetchedBytes.ContainsKey(task.CacheKey))
                        {
                            _prefetchedBytes[task.CacheKey] = bytes;
                            _prefetchedTotalBytes += bytes.Length;
                        }
                    }
                }
            }
        }

        private bool TryTakePrefetchedBytes(string cacheKey, out byte[] bytes)
        {
            lock (_prefetchLock)
            {
                if (_prefetchedBytes.TryGetValue(cacheKey, out bytes))
                {
                    _prefetchedBytes.Remove(cacheKey);
                    if (bytes != null)
                    {
                        _prefetchedTotalBytes -= bytes.Length;
                        if (_prefetchedTotalBytes < 0) _prefetchedTotalBytes = 0;
                    }
                    return bytes != null && bytes.Length > 0;
                }
            }
            bytes = null;
            return false;
        }

        private void StepPrewarmBudget()
        {
            // 每帧最多上传 1 页图集到 GPU，彻底消除帧尖刺
            int skipLimit = 8;
            while (_prewarmUploadQueue.Count > 0 && skipLimit-- > 0)
            {
                var task = _prewarmUploadQueue.Peek();
                if (_sharedTextures.TryGetValue(task.CacheKey, out var existing) && IsUnityObjectAlive(existing))
                {
                    _prewarmUploadQueue.Dequeue();
                    continue;
                }

                if (TryTakePrefetchedBytes(task.CacheKey, out byte[] prefetched))
                {
                    _prewarmUploadQueue.Dequeue();
                    CreateAndCacheSharedAtlasTexture(task.CacheKey, prefetched, task.DebugName);
                    break;
                }

                bool workerActive;
                lock (_prefetchLock) { workerActive = _prefetchWorkerRunning; }
                if (workerActive)
                {
                    // 后台读盘尚未完成这一页，让出本帧等待下帧，绝不在主线程阻塞读盘
                    break;
                }

                // 后台读盘已结束但该页未命中缓存，同步兜底 1 页
                _prewarmUploadQueue.Dequeue();
                GetOrLoadSharedAtlasTexture(task.Source, task.PackId, task.NormalizedRelPath, task.DebugName, countSyncLoad: false);
                break;
            }

            // 把所需纹理页全部就绪的预热动作直接切片为 Sprite（纯元数据计算，耗时 < 0.1ms）
            for (int i = _prewarmClips.Count - 1; i >= 0; i--)
            {
                var clip = _prewarmClips[i];
                if (clip.Loaded)
                {
                    _prewarmClips.RemoveAt(i);
                    continue;
                }

                if (AreClipTexturesReady(clip))
                {
                    clip.Loaded = true;
                    clip.Sprites = LoadActionSprites(clip, allowSyncRead: false);
                    _prewarmClips.RemoveAt(i);
                }
            }
        }

        private bool AreClipTexturesReady(ActionClip clip)
        {
            if (clip?.RequiredTextureRelPaths == null || clip.RequiredTextureRelPaths.Count == 0) return false;
            string packId = clip.Patch?.Pack?.Manifest?.Id ?? "";
            for (int i = 0; i < clip.RequiredTextureRelPaths.Count; i++)
            {
                string key = packId + "\n" + clip.RequiredTextureRelPaths[i];
                if (!_sharedTextures.TryGetValue(key, out var tex) || !IsUnityObjectAlive(tex))
                    return false;
            }
            return true;
        }

        private void EnsureClipMetadata(ActionClip clip)
        {
            if (clip == null || clip.MetadataPrepared) return;
            clip.MetadataPrepared = true;

            var p = clip.Patch;
            var e = p?.Entry;
            var source = p?.Pack?.Source;
            if (e == null || source == null) return;

            var required = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string atlasRel = !string.IsNullOrEmpty(e.AtlasFile)
                ? e.AtlasFile
                : (!string.IsNullOrEmpty(p.FromFile) && (e.Cols > 0 || !string.IsNullOrEmpty(e.AtlasData)) ? p.FromFile : "");

            if (!string.IsNullOrEmpty(atlasRel))
            {
                clip.IsAtlasMode = true;
                try
                {
                    string primaryNorm = ContentPackRules.NormalizeRelativePath(atlasRel);
                    clip.PrimaryAtlasNorm = primaryNorm;
                    if (seen.Add(primaryNorm)) required.Add(primaryNorm);

                    if (!string.IsNullOrEmpty(e.AtlasData))
                    {
                        string jsonText = source.ReadText(ContentPackRules.NormalizeRelativePath(e.AtlasData));
                        if (CesiumJson.TryDeserialize(jsonText, out object node) && node is IDictionary<string, object> dict)
                        {
                            clip.ParsedAtlasFrames = AtlasParser.ParseFromJsonObject(dict, out var pageImages);
                            clip.PageImages = pageImages;
                            if (pageImages != null)
                            {
                                for (int i = 0; i < pageImages.Count; i++)
                                {
                                    string pageNorm = CharacterAnimLogic.ResolveAtlasPagePath(primaryNorm, pageImages, i);
                                    if (!string.IsNullOrEmpty(pageNorm) && seen.Add(pageNorm))
                                        required.Add(pageNorm);
                                }
                            }
                            if (clip.ParsedAtlasFrames != null)
                            {
                                for (int i = 0; i < clip.ParsedAtlasFrames.Count; i++)
                                {
                                    var f = clip.ParsedAtlasFrames[i];
                                    if (f.Page > 0 || !string.IsNullOrEmpty(f.Image))
                                    {
                                        string pageNorm = CharacterAnimLogic.ResolveAtlasPagePath(primaryNorm, pageImages, f.Page, f.Image);
                                        if (!string.IsNullOrEmpty(pageNorm) && seen.Add(pageNorm))
                                            required.Add(pageNorm);
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _log.Warn($"解析动作图集元数据失败 ({atlasRel}): {ex.Message}");
                }
            }
            else if (e.Frames != null && e.Frames.Count > 0)
            {
                clip.IsAtlasMode = false;
                for (int i = 0; i < e.Frames.Count; i++)
                {
                    try
                    {
                        string relNorm = ContentPackRules.NormalizeRelativePath(e.Frames[i]);
                        if (seen.Add(relNorm)) required.Add(relNorm);
                    }
                    catch { }
                }
            }

            clip.RequiredTextureRelPaths = required;
        }

        private Texture2D CreateAndCacheSharedAtlasTexture(string cacheKey, byte[] imgBytes, string debugName)
        {
            if (imgBytes == null || imgBytes.Length == 0) return null;
            NTexture nTex = AssetGateway.CreateNTexture(imgBytes, debugName, readable: false, compress: _compressAtlases);
            if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                return null;

            nTex.destroyMethod = DestroyMethod.None;
            _sharedTextures[cacheKey] = tex;
            _ownedTextures.Add(tex);
            return tex;
        }

        private Texture2D GetOrLoadSharedAtlasTexture(
            IContentPackSource source,
            string packId,
            string normalizedRelPath,
            string debugName,
            bool countSyncLoad = true)
        {
            string cacheKey = packId + "\n" + normalizedRelPath;
            if (_sharedTextures.TryGetValue(cacheKey, out var cached) && IsUnityObjectAlive(cached))
                return cached;

            if (countSyncLoad)
                _loadedTextureSynchronouslyThisFrame = true;

            if (!TryTakePrefetchedBytes(cacheKey, out byte[] imgBytes))
            {
                imgBytes = source.ReadBytes(normalizedRelPath);
            }
            return CreateAndCacheSharedAtlasTexture(cacheKey, imgBytes, debugName);
        }

        private List<Sprite> LoadActionSprites(ActionClip clip, bool allowSyncRead)
        {
            var result = new List<Sprite>();
            var p = clip?.Patch;
            if (p?.Entry == null || p.Pack?.Source == null) return result;

            EnsureClipMetadata(clip);
            var e = p.Entry;
            var source = p.Pack.Source;
            string packId = p.Pack.Manifest?.Id ?? "";

            // 1) 图集模式（AtlasFile + AtlasData JSON [支持单页与多页] 或 Cols/Rows 网格切片）
            if (clip.IsAtlasMode && !string.IsNullOrEmpty(clip.PrimaryAtlasNorm))
            {
                try
                {
                    string primaryNorm = clip.PrimaryAtlasNorm;
                    List<AtlasFrame> frames = clip.ParsedAtlasFrames;
                    List<string> pageImages = clip.PageImages;

                    Texture2D primaryTex = allowSyncRead
                        ? GetOrLoadSharedAtlasTexture(source, packId, primaryNorm, "atlas_" + p.Target)
                        : (_sharedTextures.TryGetValue(packId + "\n" + primaryNorm, out var pt) ? pt : null);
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
                        clip.ParsedAtlasFrames = frames;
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
                                tex = allowSyncRead
                                    ? GetOrLoadSharedAtlasTexture(source, packId, pageNorm, "atlas_" + p.Target + "_p" + f.Page)
                                    : (_sharedTextures.TryGetValue(packId + "\n" + pageNorm, out var pt2) ? pt2 : null);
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
                    _log.Warn($"加载动画图集失败 ({clip.PrimaryAtlasNorm}): {ex.Message}");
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
                        Texture2D tex = allowSyncRead
                            ? GetOrLoadSharedAtlasTexture(source, packId, rel, "frame_" + i)
                            : (_sharedTextures.TryGetValue(packId + "\n" + rel, out var ft) ? ft : null);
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

        private void ClearPrewarmQueues()
        {
            lock (_prefetchLock)
            {
                _generation++;
                _prefetchQueue.Clear();
                _prefetchedBytes.Clear();
                _prefetchedTotalBytes = 0;
            }
            _prewarmUploadQueue.Clear();
            _prewarmQueuedKeys.Clear();
            _prewarmClips.Clear();
        }

        private void ReleaseLoadedGraphics()
        {
            ClearPrewarmQueues();

            foreach (var b in _bundles.Values)
            {
                b.PrewarmQueued = false;
                foreach (var clip in b.Actions.Values)
                {
                    clip.Sprites = null;
                    clip.Loaded = false;
                }
                if (b.PhaseTriggers != null)
                {
                    for (int i = 0; i < b.PhaseTriggers.Count; i++)
                    {
                        b.PhaseTriggers[i].Sprites = null;
                        b.PhaseTriggers[i].Loaded = false;
                    }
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

        private static double ComputeActorDeltaSec(
            TrackedActor a,
            CharacterAnimSpeedMode speedMode,
            double wallDt,
            double unityDt,
            float timeScale,
            float? maxSpeedMultiplier)
        {
            bool isPaused = false;
            float actorRate = 1f;
            if (speedMode == CharacterAnimSpeedMode.LinearTimeScale)
            {
                isPaused = IsBattleActorPaused(a);
            }
            else if (speedMode == CharacterAnimSpeedMode.ActorRate)
            {
                actorRate = ReadActorRate(a);
                isPaused = actorRate <= 0f;
            }
            return CharacterAnimLogic.ComputeDeltaSec(
                speedMode,
                wallDt,
                unityDt,
                timeScale,
                actorRate,
                isPaused,
                maxSpeedMultiplier);
        }

        private static bool IsBattleActorPaused(TrackedActor a)
        {
            if (a == null || !a.IsBattleActor) return false;
            try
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
                    if (_directorStateProp != null && _directorStateProp.GetValue(director, null) is PlayState state)
                        return state == PlayState.Paused;
                }
            }
            catch { }
            return false;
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
            _disposed = true;
            _hasEnteredBattle = false;
            _awaitingInitialMapActors = false;
            if (_subscribedBattleEvents)
            {
                GameEvents.BattleUpdate -= OnBattleUpdate;
                GameEvents.BattlePhaseChanged -= OnBattlePhaseChanged;
                GameEvents.BattleDice -= OnBattleDice;
                GameEvents.BattleChoice -= OnBattleChoice;
                _subscribedBattleEvents = false;
            }
            _hasPhaseTriggers = false;
            _hasHitCues = false;
            _hitCueFeedback.Dispose();
            _directorWasActive = false;
            _directorAttackerId = 0;
            _directorDefenderId = 0;
            _firedDefenderDead = false;
            lock (_battleTriggerLock)
            {
                _pendingTriggers.Clear();
                _clearBattleOverridesPending = false;
                _activeBattleId = 0;
                _activeAttackerId = 0;
                _activeDefenderId = 0;
                _firedAttackerRolled = false;
                _firedDefenderChoice = false;
                _firedBattleEntered = false;
                _battleSerial++;
            }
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

        private static double GetWallSeconds() => DateTime.UtcNow.Ticks / (double)TimeSpan.TicksPerSecond;

        private static float GetUnityTimeSafe()
        {
            try { return GetUnityTimeRaw(); }
            catch { return 0f; }
        }

        private static float GetTimeScaleSafe()
        {
            try { return GetTimeScaleRaw(); }
            catch { return 1f; }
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
        private static float GetTimeScaleRaw() => Time.timeScale;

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
