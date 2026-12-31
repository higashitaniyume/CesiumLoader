using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using Core;
using Core.Scene;
using Core.Unit;
using GameLogic;
using Tools;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 VfxTexture:&lt;OriginalTextureName&gt; 的 3D 粒子/Mesh/Trail 与战斗特效 SpriteRenderer 贴图替换：
    /// 1) ParticleSystemRenderer / MeshRenderer / SkinnedMeshRenderer / TrailRenderer / LineRenderer：
    ///    自动检索材质全部纹理属性（_MainTex / _BaseMap / _EmissionMap / 自定义贴图槽），命中原贴图名后
    ///    通过 MaterialPropertyBlock 按 materialIndex 无损覆写，绝不修改共享材质；
    /// 2) SpriteRenderer（如 CustomTrack01Behaviour 创建的 BattleQuadTexture：307-Fight-bg*）：
    ///    替换并缓存与原版 bounds 高度及锚点一致的 Sprite（绕开 Unity 2022 URP SpriteRenderer 覆写 _MainTex 的限制）；
    /// 3) 支持 Hide: true（免自备透明图，内部复用 1x1 透明贴图/精灵直接隐藏原特效）；
    /// 4) 直扫 EffectManager 对象池、BattleShowDirector 战斗台子树（含 BattleEffect.battleElements）与活跃 GameEffect，
    ///    并严格排除 CharacterAnimApplier / BornLandApplier / CRI 视频 Quad 节点，切场或卸载时完整还原并释放自建资源。
    /// </summary>
    internal sealed class VfxTextureApplier : IDisposable
    {
        private sealed class VfxRule
        {
            public PlannedPatch Patch;
            public string NormalizedTargetName;
            public bool Hide;
            public string CacheKey;
            public string PropertyNameFilter;
            public int PropertyIdFilter;
            public Dictionary<string, string> RuntimeWhen;
            public Texture2D CachedTexture;
            public bool LoadFailed;
        }

        private sealed class AppliedMaterialBlock
        {
            public Renderer Renderer;
            public int MaterialIndex;
            public bool Indexed;
            public VfxRule Rule;
        }

        private sealed class AppliedSprite
        {
            public SpriteRenderer Renderer;
            public Sprite OriginalSprite;
            public Sprite ReplacementSprite;
            public VfxRule Rule;
        }

        private readonly struct SpriteCacheKey : IEquatable<SpriteCacheKey>
        {
            public readonly int TextureId;
            public readonly int PpuMilli;
            public readonly int PivotXMilli;
            public readonly int PivotYMilli;

            public SpriteCacheKey(int textureId, float ppu, float pivotX, float pivotY)
            {
                TextureId = textureId;
                PpuMilli = (int)Math.Round(ppu * 1000f);
                PivotXMilli = (int)Math.Round(pivotX * 1000f);
                PivotYMilli = (int)Math.Round(pivotY * 1000f);
            }

            public bool Equals(SpriteCacheKey other)
            {
                return TextureId == other.TextureId
                    && PpuMilli == other.PpuMilli
                    && PivotXMilli == other.PivotXMilli
                    && PivotYMilli == other.PivotYMilli;
            }

            public override bool Equals(object obj) => obj is SpriteCacheKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    int h = TextureId;
                    h = (h * 397) ^ PpuMilli;
                    h = (h * 397) ^ PivotXMilli;
                    h = (h * 397) ^ PivotYMilli;
                    return h;
                }
            }
        }

        private static readonly FieldInfo EffectPoolCacheField =
            typeof(EffectManager).GetField("_EffectPoolCache", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo BasePoolCacheField =
            typeof(BasePool<GameObject>).GetField("Cache", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo BattlePlatformTimelineEffectsField =
            typeof(BattlePlatform).GetField("_timelineEffects", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private readonly Dictionary<string, List<VfxRule>> _rulesByTexName = new Dictionary<string, List<VfxRule>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<SpriteCacheKey, Sprite> _spriteCache = new Dictionary<SpriteCacheKey, Sprite>();
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly Dictionary<int, string> _texNameCache = new Dictionary<int, string>(256);

        private readonly Dictionary<long, AppliedMaterialBlock> _appliedMaterialBlocks = new Dictionary<long, AppliedMaterialBlock>();
        private readonly Dictionary<int, AppliedSprite> _appliedSprites = new Dictionary<int, AppliedSprite>();
        private readonly HashSet<int> _unmatchedRenderers = new HashSet<int>();
        private readonly HashSet<int> _excludedRenderers = new HashSet<int>();

        // 零每帧分配复用缓存
        private readonly List<Renderer> _renderersScratch = new List<Renderer>(64);
        private readonly List<Material> _materialsScratch = new List<Material>(4);
        private readonly List<int> _propIdsScratch = new List<int>(8);
        private readonly List<KeyValuePair<int, Texture2D>> _matchedPropsScratch = new List<KeyValuePair<int, Texture2D>>(4);

        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;
        private readonly Func<int, bool> _isOwnedByVfxAnim;
        private BattleRuntimeContext _lastBattleContext = BattleRuntimeContext.Inactive;
        private int _totalRuleCount;

        private MaterialPropertyBlock _mpb;
        private Texture2D _transparentTex;
        private int _mainTexId;
        private int _baseMapId;
        private int _emissionMapId;
        private bool _shaderIdsResolved;

        private bool _hasEnteredBattle;
        private long _nextPoolScanTicks;
        private long _nextRootEffectScanTicks;
        private long _nextPruneTicks;

        private const long PoolScanIntervalBattleTicks = TimeSpan.TicksPerMillisecond * 50;
        private const long RootEffectScanIntervalTicks = TimeSpan.TicksPerMillisecond * 100;
        private const long PruneIntervalTicks = TimeSpan.TicksPerSecond * 5;

        public VfxTextureApplier(
            ModLogger log,
            Func<BattleRuntimeContext> battleContextProvider = null,
            Func<int, bool> isOwnedByVfxAnim = null)
        {
            _log = log;
            _battleContextProvider = battleContextProvider;
            _isOwnedByVfxAnim = isOwnedByVfxAnim;
        }

        public bool HasRules => _totalRuleCount > 0;

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (!VfxTextureLogic.TryParseTarget(p.Target, out string normTexName)) continue;

                bool hide = p.Entry != null && p.Entry.Hide;
                string cacheKey = "";
                if (!hide)
                {
                    if (string.IsNullOrEmpty(p.FromFile))
                    {
                        _log.Warn($"VfxTexture 规则缺少 FromFile 且未设 Hide: true，已跳过 ({p.Target})");
                        continue;
                    }
                    string normRel;
                    try { normRel = ContentPackRules.NormalizeRelativePath(p.FromFile); }
                    catch { continue; }
                    string packId = p.Pack?.Manifest?.Id ?? "";
                    cacheKey = packId + "\n" + normRel;
                }

                bool hasAnimatedOrVideo = (p.Entry != null && (p.Entry.Frames != null && p.Entry.Frames.Count > 0 || !string.IsNullOrEmpty(p.Entry.AtlasFile) || BattleStageLogic.IsUsmPath(p.FromFile)));
                if (hasAnimatedOrVideo)
                {
                    // 带序列帧/图集/视频的 VfxTexture（如 FightBG）由 BattleStageApplier 接管动态背景渲染
                    continue;
                }

                string propFilter = VfxTextureLogic.NormalizePropertyName(p.Entry?.TextureProperty);
                var rule = new VfxRule
                {
                    Patch = p,
                    NormalizedTargetName = normTexName,
                    Hide = hide,
                    CacheKey = cacheKey,
                    PropertyNameFilter = propFilter,
                    RuntimeWhen = p.RuntimeWhen
                };
                if (!_rulesByTexName.TryGetValue(normTexName, out var list))
                {
                    list = new List<VfxRule>();
                    _rulesByTexName[normTexName] = list;
                }
                list.Add(rule);
                _totalRuleCount++;
            }

            if (!HasRules) return;

            if (IsInBattleScene())
                _hasEnteredBattle = true;

            _log.Info($"VfxTextureApplier 就绪: {_totalRuleCount} 项 3D/特效贴图规则");
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (!HasRules) return;

            PruneDeadApplied();
            _unmatchedRenderers.Clear();
            _excludedRenderers.Clear();
            _texNameCache.Clear();
            _nextPoolScanTicks = 0;
            _nextRootEffectScanTicks = 0;

            bool inBattle = IsInBattleScene();
            if (inBattle)
            {
                _hasEnteredBattle = true;
            }
            else if (_hasEnteredBattle && unloaded)
            {
                ReleaseGraphicsAndRestore();
                _hasEnteredBattle = false;
            }
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            long nowTicks = DateTime.UtcNow.Ticks;
            var curBattle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;
            if (!curBattle.SameParticipants(_lastBattleContext))
            {
                _lastBattleContext = curBattle;
                RestoreUnmatchedConditionalApplied(curBattle);
                _unmatchedRenderers.Clear();
            }

            if (nowTicks >= _nextPruneTicks)
            {
                _nextPruneTicks = nowTicks + PruneIntervalTicks;
                PruneDeadApplied();
            }

            bool inBattle = IsInBattleScene();
            if (inBattle && !_hasEnteredBattle)
                _hasEnteredBattle = true;

            bool directorActive = TryGetActiveBattleDirector(out var director);

            // 1. 战斗台激活期间每帧直扫 battlePlatform / BattleEffect.battleElements / 角色特效挂点，
            //    保证 BattleQuadTexture（307-Fight-bg*）与战斗 Timeline 特效在第 0 帧即完成替换。
            if (directorActive)
            {
                ScanBattleDirector(director);
                if (nowTicks >= _nextRootEffectScanTicks)
                {
                    _nextRootEffectScanTicks = nowTicks + RootEffectScanIntervalTicks;
                    ScanActiveGameEffects();
                }
            }

            // 2. EffectManager 对象池（含 3D 粒子 T_MagicCircle_122 等）：战斗台激活时每帧扫描，棋盘期间 50ms 节流
            if (directorActive || (inBattle && nowTicks >= _nextPoolScanTicks))
            {
                _nextPoolScanTicks = nowTicks + PoolScanIntervalBattleTicks;
                ScanEffectManagerPools();
            }
        }

        private void ScanBattleDirector(BattleShowDirector director)
        {
            try
            {
                if (IsUnityObjectAlive(director.battlePlatform))
                {
                    ScanGameObjectTree(GetGameObjectSafe(director.battlePlatform));
                    ScanBattlePlatformTimelineEffects(director.battlePlatform);
                }

                if (IsUnityObjectAlive(director.BattleEffect))
                {
                    var elems = director.BattleEffect.battleElements;
                    if (elems != null)
                    {
                        for (int i = 0; i < elems.Count; i++)
                        {
                            var go = elems[i];
                            if (IsUnityObjectAlive(go) && IsGameObjectActiveSafe(go))
                                ScanGameObjectTree(go);
                        }
                    }
                }

                ScanBattleActorEffects(director.attacker);
                ScanBattleActorEffects(director.victim);
                ScanBattleActorEffects(director.ChainAttacker);
            }
            catch { }
        }

        private void ScanBattleActorEffects(BattleActor actor)
        {
            if (!IsUnityObjectAlive(actor)) return;
            ScanGameObjectTree(GetGameObjectSafe(actor));
            if (IsUnityObjectAlive(actor.effectParent))
                ScanGameObjectTree(GetGameObjectSafe(actor.effectParent));
        }

        private void ScanBattlePlatformTimelineEffects(BattlePlatform platform)
        {
            if (BattlePlatformTimelineEffectsField == null) return;
            try
            {
                if (!(BattlePlatformTimelineEffectsField.GetValue(platform) is IDictionary dict) || dict.Count == 0)
                    return;
                foreach (DictionaryEntry de in dict)
                {
                    if (de.Value is Effect eff && IsUnityObjectAlive(eff))
                    {
                        var go = GetGameObjectSafe(eff);
                        if (IsUnityObjectAlive(go) && IsGameObjectActiveSafe(go))
                            ScanGameObjectTree(go);
                    }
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
                        if (!kv.Value) continue; // 仅扫描当前活跃出池实例
                        var go = kv.Key;
                        if (IsUnityObjectAlive(go) && IsGameObjectActiveSafe(go))
                            ScanGameObjectTree(go);
                    }
                }
            }
            catch { }
        }

        private void ScanActiveGameEffects()
        {
            try
            {
                var effects = FindActiveGameEffectsSafe();
                if (effects == null) return;
                for (int i = 0; i < effects.Length; i++)
                {
                    var eff = effects[i];
                    if (!IsUnityObjectAlive(eff)) continue;
                    var go = GetGameObjectSafe(eff);
                    if (IsUnityObjectAlive(go) && IsGameObjectActiveSafe(go))
                        ScanGameObjectTree(go);
                }
            }
            catch { }
        }

        private void ScanGameObjectTree(GameObject root)
        {
            if (!IsUnityObjectAlive(root)) return;
            _renderersScratch.Clear();
            GetComponentsInChildrenRenderersSafe(root, _renderersScratch);
            for (int i = 0; i < _renderersScratch.Count; i++)
            {
                var r = _renderersScratch[i];
                if (!IsUnityObjectAlive(r)) continue;
                ProcessRenderer(r);
            }
        }

        private void ProcessRenderer(Renderer renderer)
        {
            int rendererId = GetInstanceIdSafe(renderer);
            if (rendererId == 0) return;
            if (_excludedRenderers.Contains(rendererId)) return;

            if (_isOwnedByVfxAnim != null && _isOwnedByVfxAnim(rendererId))
            {
                RestoreAppliedForRenderer(rendererId);
                return;
            }

            if (renderer is SpriteRenderer sr)
            {
                ProcessSpriteRenderer(sr, rendererId);
                return;
            }

            if (_unmatchedRenderers.Contains(rendererId)) return;
            if (ShouldExcludeRenderer(renderer))
            {
                _excludedRenderers.Add(rendererId);
                return;
            }

            EnsureShaderIds();
            if (_mpb == null) return;

            _materialsScratch.Clear();
            GetSharedMaterialsSafe(renderer, _materialsScratch);
            if (_materialsScratch.Count == 0) return;

            bool useIndexed = _materialsScratch.Count > 1;
            bool matchedAnyMaterial = false;
            bool allMaterialsReady = true;

            for (int matIndex = 0; matIndex < _materialsScratch.Count; matIndex++)
            {
                var mat = _materialsScratch[matIndex];
                if (!IsUnityObjectAlive(mat))
                {
                    allMaterialsReady = false;
                    continue;
                }

                long slotKey = MakeRendererSlotKey(rendererId, matIndex);
                if (_appliedMaterialBlocks.ContainsKey(slotKey))
                {
                    matchedAnyMaterial = true;
                    continue;
                }

                _matchedPropsScratch.Clear();
                VfxRule matchedRule = null;
                CollectMatchedMaterialTextures(mat, _matchedPropsScratch, ref matchedRule);
                if (_matchedPropsScratch.Count == 0) continue;

                matchedAnyMaterial = true;
                if (ApplyMaterialBlockSafe(renderer, matIndex, useIndexed, _matchedPropsScratch))
                {
                    _appliedMaterialBlocks[slotKey] = new AppliedMaterialBlock
                    {
                        Renderer = renderer,
                        MaterialIndex = matIndex,
                        Indexed = useIndexed,
                        Rule = matchedRule
                    };
                }
            }

            if (!matchedAnyMaterial && allMaterialsReady)
            {
                _unmatchedRenderers.Add(rendererId);
            }
        }

        private VfxRule FindMatchingRule(string normName, int propId)
        {
            if (!_rulesByTexName.TryGetValue(normName, out var list) || list == null || list.Count == 0)
                return null;
            var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var rule = list[i];
                if (rule.LoadFailed) continue;
                if (!RuntimeConditionLogic.MatchesBattleContext(rule.RuntimeWhen, battle)) continue;
                if (propId != 0 && !string.IsNullOrEmpty(rule.PropertyNameFilter))
                {
                    if (rule.PropertyIdFilter == 0)
                        rule.PropertyIdFilter = PropertyToIdSafe(rule.PropertyNameFilter);
                    if (rule.PropertyIdFilter != 0 && rule.PropertyIdFilter != propId)
                        continue;
                }
                return rule;
            }
            return null;
        }

        private void CollectMatchedMaterialTextures(Material mat, List<KeyValuePair<int, Texture2D>> matchesOut, ref VfxRule firstMatchedRule)
        {
            _propIdsScratch.Clear();
            GetTexturePropertyNameIdsSafe(mat, _propIdsScratch);
            if (_propIdsScratch.Count == 0)
            {
                if (_mainTexId != 0) _propIdsScratch.Add(_mainTexId);
                if (_baseMapId != 0) _propIdsScratch.Add(_baseMapId);
                if (_emissionMapId != 0) _propIdsScratch.Add(_emissionMapId);
            }

            for (int i = 0; i < _propIdsScratch.Count; i++)
            {
                int propId = _propIdsScratch[i];
                if (propId == 0) continue;

                Texture bound = GetMaterialTextureSafe(mat, propId);
                if (!IsUnityObjectAlive(bound)) continue;

                string normName = GetNormalizedTextureNameCached(bound);
                if (string.IsNullOrEmpty(normName)) continue;

                var rule = FindMatchingRule(normName, propId);
                if (rule == null) continue;

                var repTex = ResolveRuleTexture(rule);
                if (!IsUnityObjectAlive(repTex)) continue;

                if (firstMatchedRule == null) firstMatchedRule = rule;
                matchesOut.Add(new KeyValuePair<int, Texture2D>(propId, repTex));
            }
        }

        private void ProcessSpriteRenderer(SpriteRenderer sr, int rendererId)
        {
            if (ShouldExcludeSpriteRenderer(sr))
            {
                _excludedRenderers.Add(rendererId);
                return;
            }

            Sprite current = GetSpriteSafe(sr);
            if (!IsUnityObjectAlive(current)) return;

            if (_appliedSprites.TryGetValue(rendererId, out var existing)
                && ReferenceEquals(existing.Renderer, sr)
                && ReferenceEquals(existing.ReplacementSprite, current))
            {
                return;
            }

            Texture2D tex = GetSpriteTextureSafe(current);
            if (!IsUnityObjectAlive(tex)) return;

            string normName = GetNormalizedTextureNameCached(tex);
            if (string.IsNullOrEmpty(normName)) return;

            var rule = FindMatchingRule(normName, 0);
            if (rule == null) return;

            Texture2D repTex = ResolveRuleTexture(rule);
            if (!IsUnityObjectAlive(repTex)) return;

            Sprite repSprite = GetOrCreateReplacementSprite(repTex, current);
            if (!IsUnityObjectAlive(repSprite)) return;

            SetSpriteSafe(sr, repSprite);
            _appliedSprites[rendererId] = new AppliedSprite
            {
                Renderer = sr,
                OriginalSprite = current,
                ReplacementSprite = repSprite,
                Rule = rule
            };
        }

        private Sprite GetOrCreateReplacementSprite(Texture2D repTex, Sprite originalSprite)
        {
            int texId = GetInstanceIdSafe(repTex);
            int repH = GetTextureHeightSafe(repTex);
            int repW = GetTextureWidthSafe(repTex);
            if (repW <= 0 || repH <= 0) return null;

            float origBoundsH = GetSpriteBoundsHeightSafe(originalSprite);
            Rect origRect = GetSpriteRectSafe(originalSprite);
            Vector2 origPivot = GetSpritePivotSafe(originalSprite);

            float ppu = VfxTextureLogic.ComputeSpritePixelsPerUnit(origBoundsH, repH, 100f);
            VfxTextureLogic.ComputeNormalizedPivot(origRect.width, origRect.height, origPivot.x, origPivot.y, out float px, out float py);

            var key = new SpriteCacheKey(texId, ppu, px, py);
            if (_spriteCache.TryGetValue(key, out var cached) && IsUnityObjectAlive(cached))
                return cached;

            Sprite created = CreateSpriteSafe(repTex, repW, repH, px, py, ppu);
            if (!IsUnityObjectAlive(created)) return null;

            _spriteCache[key] = created;
            _ownedSprites.Add(created);
            return created;
        }

        private Texture2D ResolveRuleTexture(VfxRule rule)
        {
            if (rule.Hide)
                return GetOrCreateTransparentTexture();

            if (IsUnityObjectAlive(rule.CachedTexture))
                return rule.CachedTexture;
            if (rule.LoadFailed) return null;

            if (_sharedTextures.TryGetValue(rule.CacheKey, out var shared) && IsUnityObjectAlive(shared))
            {
                rule.CachedTexture = shared;
                return shared;
            }

            try
            {
                var p = rule.Patch;
                byte[] bytes = p.Pack.Source.ReadBytes(p.FromFile);
                var nTex = AssetGateway.CreateNTexture(bytes, "vfx_" + rule.NormalizedTargetName, readable: false);
                if (!(nTex?.nativeTexture is Texture2D tex) || !IsUnityObjectAlive(tex))
                {
                    rule.LoadFailed = true;
                    return null;
                }

                nTex.destroyMethod = FairyGUI.DestroyMethod.None;
                nTex.Dispose();

                _sharedTextures[rule.CacheKey] = tex;
                _ownedTextures.Add(tex);
                rule.CachedTexture = tex;
                return tex;
            }
            catch (Exception ex)
            {
                rule.LoadFailed = true;
                _log.Warn($"读取 VfxTexture 贴图失败 ({rule.Patch.Pack.Manifest.Id} -> {rule.Patch.FromFile}): {ex.Message}");
                return null;
            }
        }

        private Texture2D GetOrCreateTransparentTexture()
        {
            if (IsUnityObjectAlive(_transparentTex))
                return _transparentTex;

            try
            {
                var tex = CreateTransparentTextureRaw();
                if (IsUnityObjectAlive(tex))
                {
                    _transparentTex = tex;
                    _ownedTextures.Add(tex);
                    return tex;
                }
            }
            catch { }
            return null;
        }

        private string GetNormalizedTextureNameCached(Texture tex)
        {
            int id = GetInstanceIdSafe(tex);
            if (id != 0 && _texNameCache.TryGetValue(id, out string cached))
                return cached;

            string norm = VfxTextureLogic.NormalizeTextureName(GetUnityNameSafe(tex));
            if (id != 0) _texNameCache[id] = norm;
            return norm;
        }

        private static bool ShouldExcludeRenderer(Renderer renderer)
        {
            try
            {
                var go = GetGameObjectSafe(renderer);
                if (!IsUnityObjectAlive(go)) return true;

                // 排除 CRI 视频 Quad、出生格（BornLandApplier）与角色动画节点（CharacterAnimApplier）
                if (HasComponentSafe<BattleFullScreenQuad>(go)) return true;
                if (HasComponentSafe<BattleCustomVideoQuad>(go)) return true;
                if (HasComponentInParentSafe<PlatformFrame>(go)) return true;
                if (HasComponentInParentSafe<CharacterAnimator>(go)) return true;

                var battleActor = GetComponentInParentSafe<BattleActor>(go);
                if (IsUnityObjectAlive(battleActor) && IsUnityObjectAlive(battleActor.actorRenderer)
                    && (ReferenceEquals(go, battleActor.actorRenderer) || IsChildOfSafe(go, battleActor.actorRenderer)))
                    return true;

                return false;
            }
            catch
            {
                return false;
            }
        }

        private static bool ShouldExcludeSpriteRenderer(SpriteRenderer sr)
        {
            return ShouldExcludeRenderer(sr);
        }

        private void EnsureShaderIds()
        {
            if (!_shaderIdsResolved)
            {
                _shaderIdsResolved = true;
                _mainTexId = PropertyToIdSafe("_MainTex");
                _baseMapId = PropertyToIdSafe("_BaseMap");
                _emissionMapId = PropertyToIdSafe("_EmissionMap");
            }
            if (_mpb == null)
            {
                try { _mpb = CreatePropertyBlockRaw(); }
                catch { }
            }
        }

        private bool ApplyMaterialBlockSafe(
            Renderer renderer,
            int materialIndex,
            bool indexed,
            List<KeyValuePair<int, Texture2D>> overrides)
        {
            try
            {
                if (indexed) GetPropertyBlockIndexedRaw(renderer, _mpb, materialIndex);
                else GetPropertyBlockRaw(renderer, _mpb);

                for (int i = 0; i < overrides.Count; i++)
                    SetPropertyBlockTextureRaw(_mpb, overrides[i].Key, overrides[i].Value);

                if (indexed) SetPropertyBlockIndexedRaw(renderer, _mpb, materialIndex);
                else SetPropertyBlockRaw(renderer, _mpb);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void PruneDeadApplied()
        {
            if (_appliedMaterialBlocks.Count > 0)
            {
                List<long> dead = null;
                foreach (var kv in _appliedMaterialBlocks)
                {
                    if (!IsUnityObjectAlive(kv.Value.Renderer))
                    {
                        if (dead == null) dead = new List<long>();
                        dead.Add(kv.Key);
                    }
                }
                if (dead != null)
                {
                    for (int i = 0; i < dead.Count; i++)
                        _appliedMaterialBlocks.Remove(dead[i]);
                }
            }

            if (_appliedSprites.Count > 0)
            {
                List<int> dead = null;
                foreach (var kv in _appliedSprites)
                {
                    if (!IsUnityObjectAlive(kv.Value.Renderer))
                    {
                        if (dead == null) dead = new List<int>();
                        dead.Add(kv.Key);
                    }
                }
                if (dead != null)
                {
                    for (int i = 0; i < dead.Count; i++)
                        _appliedSprites.Remove(dead[i]);
                }
            }
        }

        private void RestoreUnmatchedConditionalApplied(BattleRuntimeContext battle)
        {
            if (_appliedMaterialBlocks.Count > 0)
            {
                List<long> toRemove = null;
                foreach (var kv in _appliedMaterialBlocks)
                {
                    var item = kv.Value;
                    if (item.Rule?.RuntimeWhen == null) continue;
                    if (!RuntimeConditionLogic.MatchesBattleContext(item.Rule.RuntimeWhen, battle))
                    {
                        if (IsUnityObjectAlive(item.Renderer))
                        {
                            try
                            {
                                if (item.Indexed) SetPropertyBlockIndexedRaw(item.Renderer, null, item.MaterialIndex);
                                else SetPropertyBlockRaw(item.Renderer, null);
                            }
                            catch { }
                        }
                        if (toRemove == null) toRemove = new List<long>();
                        toRemove.Add(kv.Key);
                    }
                }
                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                        _appliedMaterialBlocks.Remove(toRemove[i]);
                }
            }

            if (_appliedSprites.Count > 0)
            {
                List<int> toRemove = null;
                foreach (var kv in _appliedSprites)
                {
                    var item = kv.Value;
                    if (item.Rule?.RuntimeWhen == null) continue;
                    if (!RuntimeConditionLogic.MatchesBattleContext(item.Rule.RuntimeWhen, battle))
                    {
                        if (IsUnityObjectAlive(item.Renderer)
                            && ReferenceEquals(GetSpriteSafe(item.Renderer), item.ReplacementSprite)
                            && IsUnityObjectAlive(item.OriginalSprite))
                        {
                            SetSpriteSafe(item.Renderer, item.OriginalSprite);
                        }
                        if (toRemove == null) toRemove = new List<int>();
                        toRemove.Add(kv.Key);
                    }
                }
                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                        _appliedSprites.Remove(toRemove[i]);
                }
            }
        }

        private void RestoreAppliedForRenderer(int rendererId)
        {
            if (_appliedSprites.TryGetValue(rendererId, out var spItem))
            {
                if (IsUnityObjectAlive(spItem.Renderer)
                    && ReferenceEquals(GetSpriteSafe(spItem.Renderer), spItem.ReplacementSprite)
                    && IsUnityObjectAlive(spItem.OriginalSprite))
                {
                    SetSpriteSafe(spItem.Renderer, spItem.OriginalSprite);
                }
                _appliedSprites.Remove(rendererId);
            }
        }

        private void ReleaseGraphicsAndRestore()
        {
            foreach (var kv in _appliedMaterialBlocks)
            {
                var item = kv.Value;
                if (IsUnityObjectAlive(item.Renderer))
                {
                    try
                    {
                        if (item.Indexed) SetPropertyBlockIndexedRaw(item.Renderer, null, item.MaterialIndex);
                        else SetPropertyBlockRaw(item.Renderer, null);
                    }
                    catch { }
                }
            }
            _appliedMaterialBlocks.Clear();

            foreach (var kv in _appliedSprites)
            {
                var item = kv.Value;
                if (IsUnityObjectAlive(item.Renderer)
                    && ReferenceEquals(GetSpriteSafe(item.Renderer), item.ReplacementSprite)
                    && IsUnityObjectAlive(item.OriginalSprite))
                {
                    SetSpriteSafe(item.Renderer, item.OriginalSprite);
                }
            }
            _appliedSprites.Clear();
            _unmatchedRenderers.Clear();
            _excludedRenderers.Clear();
            _texNameCache.Clear();

            foreach (var list in _rulesByTexName.Values)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].CachedTexture = null;
                    list[i].LoadFailed = false;
                }
            }

            for (int i = 0; i < _ownedSprites.Count; i++)
            {
                var s = _ownedSprites[i];
                if (IsUnityObjectAlive(s))
                {
                    try { DestroyUnityObjectRaw(s); } catch { }
                }
            }
            _ownedSprites.Clear();
            _spriteCache.Clear();

            for (int i = 0; i < _ownedTextures.Count; i++)
            {
                var t = _ownedTextures[i];
                if (IsUnityObjectAlive(t))
                {
                    try { DestroyUnityObjectRaw(t); } catch { }
                }
            }
            _ownedTextures.Clear();
            _sharedTextures.Clear();
            _transparentTex = null;
        }

        public void Dispose()
        {
            ReleaseGraphicsAndRestore();
            _rulesByTexName.Clear();
            _totalRuleCount = 0;
            _lastBattleContext = BattleRuntimeContext.Inactive;
            _hasEnteredBattle = false;
            _nextPoolScanTicks = 0;
            _nextRootEffectScanTicks = 0;
            _nextPruneTicks = 0;
        }

        private static long MakeRendererSlotKey(int rendererId, int materialIndex)
        {
            return ((long)rendererId << 16) | (uint)(materialIndex & 0xFFFF);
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

        private static bool TryGetActiveBattleDirector(out BattleShowDirector director)
        {
            director = null;
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return false;
                var dir = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(dir)) return false;
                var dirGo = GetGameObjectSafe(dir);
                if (!IsUnityObjectAlive(dirGo) || !IsGameObjectActiveSafe(dirGo)) return false;
                director = dir;
                return true;
            }
            catch
            {
                return false;
            }
        }

        // =====================================================================
        // Unity ECall 隔离辅助（遵循 CESIUM004，NoInlining 不含 try/catch）
        // =====================================================================

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        private static GameObject GetGameObjectSafe(Component c)
        {
            try { return GetGameObjectRaw(c); }
            catch { return null; }
        }

        private static int GetInstanceIdSafe(UnityEngine.Object obj)
        {
            try { return GetInstanceIdRaw(obj); }
            catch { return 0; }
        }

        private static string GetUnityNameSafe(UnityEngine.Object obj)
        {
            try { return GetUnityNameRaw(obj) ?? ""; }
            catch { return ""; }
        }

        private static int PropertyToIdSafe(string name)
        {
            try { return PropertyToIdRaw(name); }
            catch { return 0; }
        }

        private static void GetComponentsInChildrenRenderersSafe(GameObject root, List<Renderer> output)
        {
            try { GetComponentsInChildrenRenderersRaw(root, output); }
            catch { }
        }

        private static void ScanGameEffectsCopy(UnityEngine.Object[] raw, List<GameEffect> outList)
        {
            for (int i = 0; i < raw.Length; i++)
                if (raw[i] is GameEffect ge) outList.Add(ge);
        }

        private static GameEffect[] FindActiveGameEffectsSafe()
        {
            try
            {
                var raw = FindActiveGameEffectsRaw();
                if (raw == null || raw.Length == 0) return null;
                var list = new List<GameEffect>(raw.Length);
                ScanGameEffectsCopy(raw, list);
                return list.ToArray();
            }
            catch { return null; }
        }

        private static void GetSharedMaterialsSafe(Renderer r, List<Material> output)
        {
            try { GetSharedMaterialsRaw(r, output); }
            catch { }
        }

        private static void GetTexturePropertyNameIdsSafe(Material m, List<int> output)
        {
            try { GetTexturePropertyNameIdsRaw(m, output); }
            catch { }
        }

        private static Texture GetMaterialTextureSafe(Material m, int propId)
        {
            try { return GetMaterialTextureRaw(m, propId); }
            catch { return null; }
        }

        private static Sprite GetSpriteSafe(SpriteRenderer sr)
        {
            try { return GetSpriteRaw(sr); }
            catch { return null; }
        }

        private static void SetSpriteSafe(SpriteRenderer sr, Sprite s)
        {
            try { SetSpriteRaw(sr, s); }
            catch { }
        }

        private static Texture2D GetSpriteTextureSafe(Sprite s)
        {
            try { return GetSpriteTextureRaw(s); }
            catch { return null; }
        }

        private static float GetSpriteBoundsHeightSafe(Sprite s)
        {
            try { return GetSpriteBoundsHeightRaw(s); }
            catch { return 0f; }
        }

        private static Rect GetSpriteRectSafe(Sprite s)
        {
            try { return GetSpriteRectRaw(s); }
            catch { return default(Rect); }
        }

        private static Vector2 GetSpritePivotSafe(Sprite s)
        {
            try { return GetSpritePivotRaw(s); }
            catch { return Vector2.zero; }
        }

        private static int GetTextureWidthSafe(Texture t)
        {
            try { return GetTextureWidthRaw(t); }
            catch { return 0; }
        }

        private static int GetTextureHeightSafe(Texture t)
        {
            try { return GetTextureHeightRaw(t); }
            catch { return 0; }
        }

        private static Sprite CreateSpriteSafe(Texture2D tex, int w, int h, float pivotX, float pivotY, float ppu)
        {
            try { return CreateSpriteRaw(tex, w, h, pivotX, pivotY, ppu); }
            catch { return null; }
        }

        private static bool HasComponentSafe<T>(GameObject go) where T : Component
        {
            try { return HasComponentRaw<T>(go); }
            catch { return false; }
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
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject GetGameObjectRaw(Component c) => c.gameObject;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetUnityNameRaw(UnityEngine.Object obj) => obj.name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int PropertyToIdRaw(string name) => Shader.PropertyToID(name);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MaterialPropertyBlock CreatePropertyBlockRaw() => new MaterialPropertyBlock();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetPropertyBlockRaw(Renderer r, MaterialPropertyBlock mpb) => r.GetPropertyBlock(mpb);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetPropertyBlockIndexedRaw(Renderer r, MaterialPropertyBlock mpb, int index) => r.GetPropertyBlock(mpb, index);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetPropertyBlockTextureRaw(MaterialPropertyBlock mpb, int id, Texture tex) => mpb.SetTexture(id, tex);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetPropertyBlockRaw(Renderer r, MaterialPropertyBlock mpb) => r.SetPropertyBlock(mpb);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetPropertyBlockIndexedRaw(Renderer r, MaterialPropertyBlock mpb, int index) => r.SetPropertyBlock(mpb, index);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetComponentsInChildrenRenderersRaw(GameObject root, List<Renderer> output)
        {
            var comps = root.GetComponentsInChildren(typeof(Renderer), false);
            if (comps == null) return;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] is Renderer r)
                    output.Add(r);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object[] FindActiveGameEffectsRaw() => UnityEngine.Object.FindObjectsOfType(typeof(GameEffect), false);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetSharedMaterialsRaw(Renderer r, List<Material> output)
        {
            var mats = r.sharedMaterials;
            if (mats == null) return;
            for (int i = 0; i < mats.Length; i++)
                output.Add(mats[i]);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetTexturePropertyNameIdsRaw(Material m, List<int> output)
        {
            var ids = m.GetTexturePropertyNameIDs();
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
                output.Add(ids[i]);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsChildOfRaw(GameObject go, GameObject parent) => go.transform.IsChildOf(parent.transform);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture GetMaterialTextureRaw(Material m, int propId) => m.GetTexture(propId);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite GetSpriteRaw(SpriteRenderer sr) => sr.sprite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSpriteRaw(SpriteRenderer sr, Sprite s) => sr.sprite = s;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D GetSpriteTextureRaw(Sprite s) => s.texture;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetSpriteBoundsHeightRaw(Sprite s) => s.bounds.size.y;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Rect GetSpriteRectRaw(Sprite s) => s.rect;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector2 GetSpritePivotRaw(Sprite s) => s.pivot;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureWidthRaw(Texture t) => t.width;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetTextureHeightRaw(Texture t) => t.height;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite CreateSpriteRaw(Texture2D tex, int w, int h, float pivotX, float pivotY, float ppu)
        {
            return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(pivotX, pivotY), ppu, 0u, SpriteMeshType.FullRect);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D CreateTransparentTextureRaw()
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            tex.name = "cp_vfx_transparent_1x1";
            tex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
            tex.Apply(false, true);
            return tex;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HasComponentRaw<T>(GameObject go) where T : Component => go.GetComponent<T>() != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HasComponentInParentRaw<T>(GameObject go) where T : Component => go.GetComponentInParent<T>() != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static T GetComponentInParentRaw<T>(GameObject go) where T : Component => go.GetComponentInParent<T>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);
    }
}
