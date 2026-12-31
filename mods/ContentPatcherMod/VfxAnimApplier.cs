using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Logging;
using Core;
using Core.Unit;
using Tools;
using UnityEngine;
using UnityEngine.Rendering;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 VfxAnim:&lt;PrefabName&gt;[/&lt;ChildName&gt;] 的多帧图集战斗特效替换（如 120_fight_vfx(Clone)）：
    /// 1) 支持图集（含每帧独立 pivot 与多页图集）、网格切片与散帧列表；
    /// 2) 扫描 BattleEffect.battleElements、BattlePlatform._timelineEffects、BattleActor.effectParent 与 EffectManager 活跃对象池；
    /// 3) 在 Application.onBeforeRender（URP 渲染前最后一刻）覆盖 SpriteRenderer.sprite，杜绝 Timeline 写回原帧闪烁；
    /// 4) 对象池回收再激活时自动重置动画时钟，切场或卸载时完整还原并销毁自建纹理与精灵。
    /// </summary>
    internal sealed class VfxAnimApplier : IDisposable
    {
        private sealed class VfxAnimRule
        {
            public PlannedPatch Patch;
            public string NormalizedPrefabName;
            public string ChildFilter;
            public Dictionary<string, string> RuntimeWhen;
            public float Fps;
            public bool Loop;
            public CharacterAnimSpeedMode SpeedMode;
            public float? MaxSpeedMultiplier;
            public int? SortingOrderOverride;
            public bool Loaded;
            public bool LoadFailed;
            public List<Sprite> Sprites;
        }

        private sealed class TrackedVfxRenderer
        {
            public int RendererId;
            public SpriteRenderer Renderer;
            public VfxAnimRule Rule;
            public Sprite OriginalSprite;
            public int OriginalSortingOrder;
            public Sprite AppliedSprite;
            public double ElapsedSec;
            public double LastWallSec;
            public float LastUnityTime;
            public bool WasActive;
        }

        private static readonly FieldInfo EffectPoolCacheField =
            typeof(EffectManager).GetField("_EffectPoolCache", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo BasePoolCacheField =
            typeof(BasePool<GameObject>).GetField("Cache", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo BattlePlatformTimelineEffectsField =
            typeof(BattlePlatform).GetField("_timelineEffects", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private readonly Dictionary<string, List<VfxAnimRule>> _rulesByPrefab = new Dictionary<string, List<VfxAnimRule>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly List<TrackedVfxRenderer> _tracked = new List<TrackedVfxRenderer>();
        private readonly Dictionary<int, TrackedVfxRenderer> _trackedById = new Dictionary<int, TrackedVfxRenderer>();
        private readonly List<SpriteRenderer> _srScratch = new List<SpriteRenderer>(16);

        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;
        private bool _beforeRenderHooked;
        private bool _beginCameraRenderHooked;
        private bool _preCullHooked;
        private long _nextGlobalEffectScanTicks;
        private const long GlobalEffectScanIntervalTicks = TimeSpan.TicksPerMillisecond * 100;
        private int _totalRuleCount;

        public VfxAnimApplier(ModLogger log, Func<BattleRuntimeContext> battleContextProvider = null)
        {
            _log = log;
            _battleContextProvider = battleContextProvider;
        }

        public bool HasRules => _totalRuleCount > 0;

        public bool IsRendererOwned(int rendererId)
        {
            return _trackedById.ContainsKey(rendererId);
        }

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!VfxAnimLogic.TryParseTarget(p.Target, out string prefabName, out string childFilter)) continue;
                if (!SpriteSequenceLoader.HasValidSource(p)) continue;

                float? maxSpeed = p.Entry?.MaxSpeedMultiplier.HasValue == true && p.Entry.MaxSpeedMultiplier.Value > 0f
                    ? p.Entry.MaxSpeedMultiplier
                    : null;

                var rule = new VfxAnimRule
                {
                    Patch = p,
                    NormalizedPrefabName = prefabName,
                    ChildFilter = childFilter,
                    RuntimeWhen = p.RuntimeWhen,
                    Fps = p.Entry != null && p.Entry.Fps > 0f ? p.Entry.Fps : 30f,
                    Loop = p.Entry != null && p.Entry.Loop,
                    SpeedMode = CharacterAnimLogic.ResolveSpeedMode(
                        p.Entry?.SpeedMode,
                        p.Entry?.UseUnscaledTime,
                        p.Entry?.RespectTimeScale,
                        p.Entry?.RespectBattleSpeed,
                        CharacterAnimSpeedMode.LinearTimeScale),
                    MaxSpeedMultiplier = maxSpeed,
                    SortingOrderOverride = p.Entry?.SortingOrder
                };

                if (!_rulesByPrefab.TryGetValue(prefabName, out var list))
                {
                    list = new List<VfxAnimRule>();
                    _rulesByPrefab[prefabName] = list;
                }
                list.Add(rule);
                _totalRuleCount++;
            }

            if (!HasRules) return;
            HookBeforeRenderSafe();
            _log.Info($"VfxAnimApplier 就绪: {_totalRuleCount} 项战斗特效图集动画规则");
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (!HasRules) return;
            PruneAndRestoreDeadOrAll(restoreAll: unloaded);
            if (unloaded)
                ReleaseGraphics();
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            bool directorActive = BattleContextTracker.TryGetActiveBattleDirector(out var director);
            if (directorActive)
            {
                ScanDirectorSources(director);
                ScanEffectManagerPools();
                long nowTicks = DateTime.UtcNow.Ticks;
                if (nowTicks >= _nextGlobalEffectScanTicks)
                {
                    _nextGlobalEffectScanTicks = nowTicks + GlobalEffectScanIntervalTicks;
                    ScanActiveEffects();
                }
            }

            ApplyTracked(advanceClock: true);
        }

        private void OnBeforeRender()
        {
            if (!HasRules || _tracked.Count == 0) return;
            ApplyTracked(advanceClock: false);
        }

        private void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (!HasRules || _tracked.Count == 0) return;
            ApplyTracked(advanceClock: false);
        }

        private void OnCameraPreCull(Camera cam)
        {
            if (!HasRules || _tracked.Count == 0) return;
            ApplyTracked(advanceClock: false);
        }

        private void ScanDirectorSources(BattleShowDirector director)
        {
            try
            {
                ScanCandidateTree(GetGameObjectSafe(director));
                if (SpriteSequenceLoader.IsUnityObjectAlive(director.BattleEffect))
                {
                    var elems = director.BattleEffect.battleElements;
                    if (elems != null)
                    {
                        for (int i = 0; i < elems.Count; i++)
                            ScanCandidateTree(elems[i]);
                    }
                }
                if (SpriteSequenceLoader.IsUnityObjectAlive(director.battlePlatform))
                {
                    ScanCandidateTree(GetGameObjectSafe(director.battlePlatform));
                    ScanPlatformTimelineEffects(director.battlePlatform);
                }
                ScanActorEffects(director.attacker);
                ScanActorEffects(director.victim);
                ScanActorEffects(director.ChainAttacker);
            }
            catch { }
        }

        private void ScanActorEffects(BattleActor actor)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(actor)) return;
            ScanCandidateTree(GetGameObjectSafe(actor));
            if (SpriteSequenceLoader.IsUnityObjectAlive(actor.effectParent))
                ScanCandidateTree(GetGameObjectSafe(actor.effectParent));
        }

        private void ScanActiveEffects()
        {
            try
            {
                var effects = FindActiveEffectsSafe();
                if (effects == null) return;
                for (int i = 0; i < effects.Length; i++)
                {
                    if (effects[i] is Effect eff && SpriteSequenceLoader.IsUnityObjectAlive(eff))
                        ScanCandidateTree(GetGameObjectSafe(eff));
                }
            }
            catch { }
        }

        private void ScanPlatformTimelineEffects(BattlePlatform platform)
        {
            if (BattlePlatformTimelineEffectsField == null) return;
            try
            {
                if (!(BattlePlatformTimelineEffectsField.GetValue(platform) is IDictionary dict) || dict.Count == 0)
                    return;
                foreach (DictionaryEntry de in dict)
                {
                    if (de.Value is Effect eff && SpriteSequenceLoader.IsUnityObjectAlive(eff))
                        ScanCandidateTree(GetGameObjectSafe(eff));
                }
            }
            catch { }
        }

        private void ScanEffectManagerPools()
        {
            if (EffectPoolCacheField == null || BasePoolCacheField == null) return;
            try
            {
                if (!SimpleSingletonProvider<EffectManager>.hasInstance) return;
                var mgr = SimpleSingletonProvider<EffectManager>.inst;
                if (mgr == null) return;
                if (!(EffectPoolCacheField.GetValue(mgr) is IDictionary poolDict) || poolDict.Count == 0)
                    return;

                foreach (DictionaryEntry poolEntry in poolDict)
                {
                    var pool = poolEntry.Value;
                    if (pool == null) continue;
                    if (!(BasePoolCacheField.GetValue(pool) is Dictionary<GameObject, bool> cache) || cache.Count == 0)
                        continue;

                    foreach (var kv in cache)
                    {
                        if (!kv.Value) continue;
                        ScanCandidateTree(kv.Key);
                    }
                }
            }
            catch { }
        }

        private void ScanCandidateTree(GameObject root)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(root) || !IsGameObjectActiveSafe(root))
                return;

            var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;

            // 先检查自身根节点是否命中 Prefab 名；若未命中，向下检查子节点的 SpriteRenderer 及其父链
            string rootNorm = VfxAnimLogic.NormalizePrefabName(GetUnityNameSafe(root));
            if (!string.IsNullOrEmpty(rootNorm) && _rulesByPrefab.TryGetValue(rootNorm, out var rootRules))
            {
                RegisterMatchingChildren(root, rootRules, battle);
                return;
            }

            _srScratch.Clear();
            GetSpriteRenderersInChildrenSafe(root, _srScratch);
            for (int i = 0; i < _srScratch.Count; i++)
            {
                var sr = _srScratch[i];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(sr)) continue;
                int id = GetInstanceIdSafe(sr);
                if (id == 0 || _trackedById.ContainsKey(id)) continue;
                if (ShouldExcludeSpriteRenderer(sr)) continue;

                // 向上最多 6 层查找匹配 Prefab 名（覆盖如 120_fight_vfx(Clone)/.../AnimationPrefab 的嵌套结构）
                Transform cur = GetTransformSafe(sr);
                for (int depth = 0; depth < 6 && SpriteSequenceLoader.IsUnityObjectAlive(cur); depth++)
                {
                    string norm = VfxAnimLogic.NormalizePrefabName(GetUnityNameSafe(cur));
                    if (_rulesByPrefab.TryGetValue(norm, out var rules))
                    {
                        var matched = PickRule(rules, GetUnityNameSafe(sr), battle);
                        if (matched != null)
                        {
                            TrackRenderer(id, sr, matched);
                            break;
                        }
                    }
                    cur = GetParentSafe(cur);
                }
            }
        }

        private void RegisterMatchingChildren(GameObject root, List<VfxAnimRule> rules, BattleRuntimeContext battle)
        {
            _srScratch.Clear();
            GetSpriteRenderersInChildrenSafe(root, _srScratch);
            for (int i = 0; i < _srScratch.Count; i++)
            {
                var sr = _srScratch[i];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(sr)) continue;
                int id = GetInstanceIdSafe(sr);
                if (id == 0 || _trackedById.ContainsKey(id)) continue;
                if (ShouldExcludeSpriteRenderer(sr)) continue;

                var matched = PickRule(rules, GetUnityNameSafe(sr), battle);
                if (matched != null)
                    TrackRenderer(id, sr, matched);
            }
        }

        private static VfxAnimRule PickRule(List<VfxAnimRule> rules, string childName, BattleRuntimeContext battle)
        {
            for (int i = rules.Count - 1; i >= 0; i--)
            {
                var r = rules[i];
                if (r.LoadFailed) continue;
                if (!string.IsNullOrEmpty(r.ChildFilter)
                    && !string.Equals(r.ChildFilter, childName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!RuntimeConditionLogic.MatchesBattleContext(r.RuntimeWhen, battle))
                    continue;
                return r;
            }
            return null;
        }

        private void TrackRenderer(int id, SpriteRenderer sr, VfxAnimRule rule)
        {
            var entry = new TrackedVfxRenderer
            {
                RendererId = id,
                Renderer = sr,
                Rule = rule,
                OriginalSprite = GetSpriteSafe(sr),
                OriginalSortingOrder = GetSortingOrderSafe(sr),
                ElapsedSec = 0.0,
                LastWallSec = GetWallSeconds(),
                LastUnityTime = GetUnityTimeSafe(),
                WasActive = IsActiveInHierarchySafe(sr)
            };
            _tracked.Add(entry);
            _trackedById[id] = entry;
        }

        private void ApplyTracked(bool advanceClock)
        {
            if (_tracked.Count == 0) return;
            double wallNow = advanceClock ? GetWallSeconds() : 0.0;
            float unityNow = advanceClock ? GetUnityTimeSafe() : 0f;
            float ts = advanceClock ? GetTimeScaleSafe() : 1f;
            var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;

            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                var item = _tracked[i];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(item.Renderer))
                {
                    _trackedById.Remove(item.RendererId);
                    _tracked.RemoveAt(i);
                    continue;
                }

                bool active = IsActiveInHierarchySafe(item.Renderer);
                if (!active)
                {
                    item.WasActive = false;
                    continue;
                }

                if (!RuntimeConditionLogic.MatchesBattleContext(item.Rule.RuntimeWhen, battle))
                {
                    RestoreRenderer(item);
                    _trackedById.Remove(item.RendererId);
                    _tracked.RemoveAt(i);
                    continue;
                }

                if (!item.WasActive)
                {
                    // 对象池复用的特效再次激活：时钟归零重播
                    item.WasActive = true;
                    item.ElapsedSec = 0.0;
                    item.LastWallSec = advanceClock ? wallNow : GetWallSeconds();
                    item.LastUnityTime = advanceClock ? unityNow : GetUnityTimeSafe();
                }

                if (!item.Rule.Loaded)
                {
                    item.Rule.Loaded = true;
                    item.Rule.Sprites = SpriteSequenceLoader.LoadSprites(
                        item.Rule.Patch, "vfxanim", _log, _sharedTextures, _ownedTextures, _ownedSprites, 0.5f, 0.5f);
                    if (item.Rule.Sprites == null || item.Rule.Sprites.Count == 0)
                        item.Rule.LoadFailed = true;
                }

                var sprites = item.Rule.Sprites;
                if (sprites == null || sprites.Count == 0) continue;

                if (advanceClock)
                {
                    double dt = CharacterAnimLogic.ComputeDeltaSec(
                        item.Rule.SpeedMode,
                        wallNow - item.LastWallSec,
                        unityNow - item.LastUnityTime,
                        ts,
                        ts,
                        isPaused: false,
                        item.Rule.MaxSpeedMultiplier);
                    if (dt > 0.0) item.ElapsedSec += dt;
                    item.LastWallSec = wallNow;
                    item.LastUnityTime = unityNow;
                }

                int idx = CharacterAnimLogic.ComputeFrameIndex(
                    sprites.Count,
                    item.Rule.Fps,
                    item.Rule.Loop,
                    fixFlicker: true,
                    origIdx: -1,
                    elapsedSec: item.ElapsedSec);
                if (idx < 0 || idx >= sprites.Count) continue;

                Sprite chosen = sprites[idx];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(chosen)) continue;

                Sprite cur = GetSpriteSafe(item.Renderer);
                if (!ReferenceEquals(cur, chosen))
                {
                    if (!ReferenceEquals(cur, item.AppliedSprite) && SpriteSequenceLoader.IsUnityObjectAlive(cur))
                        item.OriginalSprite = cur;
                    SetSpriteSafe(item.Renderer, chosen);
                    item.AppliedSprite = chosen;
                }
                if (item.Rule.SortingOrderOverride.HasValue)
                    SetSortingOrderSafe(item.Renderer, item.Rule.SortingOrderOverride.Value);
            }
        }

        private static void RestoreRenderer(TrackedVfxRenderer item)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(item.Renderer)) return;
            if (item.AppliedSprite != null && ReferenceEquals(GetSpriteSafe(item.Renderer), item.AppliedSprite)
                && SpriteSequenceLoader.IsUnityObjectAlive(item.OriginalSprite))
            {
                SetSpriteSafe(item.Renderer, item.OriginalSprite);
            }
            if (item.Rule.SortingOrderOverride.HasValue)
                SetSortingOrderSafe(item.Renderer, item.OriginalSortingOrder);
        }

        private void PruneAndRestoreDeadOrAll(bool restoreAll)
        {
            for (int i = _tracked.Count - 1; i >= 0; i--)
            {
                var item = _tracked[i];
                if (restoreAll || !SpriteSequenceLoader.IsUnityObjectAlive(item.Renderer))
                {
                    if (restoreAll) RestoreRenderer(item);
                    _trackedById.Remove(item.RendererId);
                    _tracked.RemoveAt(i);
                }
            }
        }

        private void ReleaseGraphics()
        {
            foreach (var list in _rulesByPrefab.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].Loaded = false;
                    list[i].LoadFailed = false;
                    list[i].Sprites = null;
                }
            }
            for (int i = 0; i < _ownedSprites.Count; i++)
                SpriteSequenceLoader.DestroyUnityObjectSafe(_ownedSprites[i]);
            _ownedSprites.Clear();
            for (int i = 0; i < _ownedTextures.Count; i++)
                SpriteSequenceLoader.DestroyUnityObjectSafe(_ownedTextures[i]);
            _ownedTextures.Clear();
            _sharedTextures.Clear();
        }

        public void Dispose()
        {
            UnhookBeforeRenderSafe();
            PruneAndRestoreDeadOrAll(restoreAll: true);
            ReleaseGraphics();
            _rulesByPrefab.Clear();
            _totalRuleCount = 0;
            _nextGlobalEffectScanTicks = 0;
        }

        private static bool ShouldExcludeSpriteRenderer(SpriteRenderer sr)
        {
            try
            {
                var go = GetGameObjectSafe(sr);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(go)) return true;
                if (HasComponentInParentSafe<CharacterAnimator>(go)) return true;
                var ba = GetComponentInParentSafe<BattleActor>(go);
                if (SpriteSequenceLoader.IsUnityObjectAlive(ba) && SpriteSequenceLoader.IsUnityObjectAlive(ba.actorRenderer))
                {
                    if (ReferenceEquals(go, ba.actorRenderer) || IsChildOfSafe(go, ba.actorRenderer))
                        return true;
                }
                return false;
            }
            catch { return false; }
        }

        private void HookBeforeRenderSafe()
        {
            try
            {
                AddBeforeRenderRaw(OnBeforeRender);
                _beforeRenderHooked = true;
            }
            catch { }
            try
            {
                AddBeginCameraRenderingRaw(OnBeginCameraRendering);
                _beginCameraRenderHooked = true;
            }
            catch { }
            try
            {
                AddCameraPreCullRaw(OnCameraPreCull);
                _preCullHooked = true;
            }
            catch { }
        }

        private void UnhookBeforeRenderSafe()
        {
            if (_beforeRenderHooked)
            {
                try { RemoveBeforeRenderRaw(OnBeforeRender); } catch { }
                _beforeRenderHooked = false;
            }
            if (_beginCameraRenderHooked)
            {
                try { RemoveBeginCameraRenderingRaw(OnBeginCameraRendering); } catch { }
                _beginCameraRenderHooked = false;
            }
            if (_preCullHooked)
            {
                try { RemoveCameraPreCullRaw(OnCameraPreCull); } catch { }
                _preCullHooked = false;
            }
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

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        private static bool IsActiveInHierarchySafe(Component c)
        {
            try { return IsActiveInHierarchyRaw(c); }
            catch { return false; }
        }

        private static GameObject GetGameObjectSafe(Component c)
        {
            try { return GetGameObjectRaw(c); }
            catch { return null; }
        }

        private static Transform GetTransformSafe(Component c)
        {
            try { return GetTransformRaw(c); }
            catch { return null; }
        }

        private static Transform GetParentSafe(Transform t)
        {
            try { return GetParentRaw(t); }
            catch { return null; }
        }

        private static string GetUnityNameSafe(UnityEngine.Object obj)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(obj)) return "";
            try { return GetUnityNameRaw(obj) ?? ""; }
            catch { return ""; }
        }

        private static int GetInstanceIdSafe(UnityEngine.Object obj)
        {
            try { return GetInstanceIdRaw(obj); }
            catch { return 0; }
        }

        private static void GetSpriteRenderersInChildrenSafe(GameObject root, List<SpriteRenderer> output)
        {
            try { GetSpriteRenderersInChildrenRaw(root, output); }
            catch { }
        }

        private static Sprite GetSpriteSafe(SpriteRenderer sr)
        {
            try { return GetSpriteRaw(sr); }
            catch { return null; }
        }

        private static void SetSpriteSafe(SpriteRenderer sr, Sprite sp)
        {
            try { SetSpriteRaw(sr, sp); }
            catch { }
        }

        private static int GetSortingOrderSafe(SpriteRenderer sr)
        {
            try { return GetSortingOrderRaw(sr); }
            catch { return 0; }
        }

        private static void SetSortingOrderSafe(SpriteRenderer sr, int order)
        {
            try { SetSortingOrderRaw(sr, order); }
            catch { }
        }

        private static UnityEngine.Object[] FindActiveEffectsSafe()
        {
            try { return FindActiveEffectsRaw(); }
            catch { return null; }
        }

        private static bool HasComponentInParentSafe<T>(GameObject go) where T : Component
        {
            try { return HasComponentInParentRaw<T>(go); }
            catch { return false; }
        }

        private static T GetComponentInParentSafe<T>(GameObject go) where T : Component
        {
            try { return GetComponentInParentRaw<T>(go); }
            catch { return null; }
        }

        private static bool IsChildOfSafe(GameObject go, GameObject parent)
        {
            try { return IsChildOfRaw(go, parent); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddBeforeRenderRaw(UnityEngine.Events.UnityAction handler) => Application.onBeforeRender += handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveBeforeRenderRaw(UnityEngine.Events.UnityAction handler) => Application.onBeforeRender -= handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddBeginCameraRenderingRaw(Action<ScriptableRenderContext, Camera> handler) => RenderPipelineManager.beginCameraRendering += handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveBeginCameraRenderingRaw(Action<ScriptableRenderContext, Camera> handler) => RenderPipelineManager.beginCameraRendering -= handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddCameraPreCullRaw(Camera.CameraCallback handler) => Camera.onPreCull += handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RemoveCameraPreCullRaw(Camera.CameraCallback handler) => Camera.onPreCull -= handler;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object[] FindActiveEffectsRaw() => UnityEngine.Object.FindObjectsOfType(typeof(Effect), false);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HasComponentInParentRaw<T>(GameObject go) where T : Component => go.GetComponentInParent<T>(true) != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T GetComponentInParentRaw<T>(GameObject go) where T : Component => go.GetComponentInParent<T>(true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsChildOfRaw(GameObject go, GameObject parent) => go.transform.IsChildOf(parent.transform);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetUnityTimeRaw() => Time.time;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetTimeScaleRaw() => Time.timeScale;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsActiveInHierarchyRaw(Component c) => c.gameObject.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject GetGameObjectRaw(Component c) => c.gameObject;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform GetTransformRaw(Component c) => c.transform;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform GetParentRaw(Transform t) => t.parent;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetUnityNameRaw(UnityEngine.Object obj) => obj.name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetSpriteRenderersInChildrenRaw(GameObject root, List<SpriteRenderer> output)
        {
            var comps = root.GetComponentsInChildren(typeof(SpriteRenderer), false);
            if (comps == null) return;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] is SpriteRenderer sr)
                    output.Add(sr);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite GetSpriteRaw(SpriteRenderer sr) => sr.sprite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSpriteRaw(SpriteRenderer sr, Sprite sp) => sr.sprite = sp;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetSortingOrderRaw(SpriteRenderer sr) => sr.sortingOrder;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSortingOrderRaw(SpriteRenderer sr, int order) => sr.sortingOrder = order;
    }
}
