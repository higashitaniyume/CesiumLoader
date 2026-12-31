using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理斩杀 KO 击飞自定义 2D 特效与延时音效（KoVfx:&lt;HeroId&gt;[:&lt;SkinId&gt;|*]）：
    /// 1) 侦测 BattleShowDirector._pkShowProcess == DefenderDead（每次战斗严格一次）；
    /// 2) 绝不修改敌方 BattleActor 自身 Transform/Scale，仅在触发瞬间读取其世界坐标快照，生成独立轻量 2D 对象；
    /// 3) 支持 BurstRing（起爆环）/ CometTrail（彗星轨迹+拖尾残影）/ SkyFlash（天际星闪）/ Sprite（自定义 PNG）及延时双声效。
    /// </summary>
    internal sealed class KoVfxApplier : IDisposable
    {
        private sealed class KoRule
        {
            public PlannedPatch Patch;
            public int HeroId;
            public int SkinId;
            public bool IsWildcard;
            public BattleAnimRole Role;
            public Dictionary<string, string> RuntimeWhen;
            public CharacterAnimSpeedMode SpeedMode;
            public float? MaxSpeedMultiplier;
            public List<CompiledKoVfxElement> Elements;
            public List<CompiledKoSfxCue> SfxCues;
        }

        private sealed class SpawnedNode
        {
            public CompiledKoVfxElement Spec;
            public GameObject Go;
            public SpriteRenderer Renderer;
            public GameObject[] TrailGos;
            public SpriteRenderer[] TrailRenderers;
        }

        private sealed class ActiveKoInstance
        {
            public KoRule Rule;
            public Vector3 OriginWorldPos;
            public float DirectionSign;
            public double ElapsedSec;
            public double LastCueSec = -1.0;
            public double TotalDurationSec;
            public double LastWallSec;
            public float LastUnityTime;
            public List<SpawnedNode> Nodes = new List<SpawnedNode>();
        }

        private readonly List<KoRule> _rules = new List<KoRule>();
        private readonly List<ActiveKoInstance> _active = new List<ActiveKoInstance>();
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Sprite> _spriteByTexId = new Dictionary<int, Sprite>();
        private readonly Dictionary<string, object> _sfxCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedSfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;

        private GameObject _rootGo;
        private Sprite _procRingSprite;
        private Sprite _procCometSprite;
        private Sprite _procStarSprite;
        private bool _directorWasActive;
        private long _lastAtkId;
        private long _lastDefId;
        private bool _firedThisBattle;
        private bool _sawNonDefenderDeadProcess;
        private bool _hasCachedPositions;
        private Vector3 _cachedVictimPos;
        private Vector3 _cachedAttackerPos;
        private bool _hideKillVfxActive;
        private readonly Dictionary<int, KeyValuePair<Renderer, bool>> _hiddenKillVfxRenderers = new Dictionary<int, KeyValuePair<Renderer, bool>>();
        private readonly List<Renderer> _killVfxScratch = new List<Renderer>(16);
        private const int DefaultStageLayer = 6;
        private const float MaxArenaCoordX = 12f;

        public KoVfxApplier(ModLogger log, Func<BattleRuntimeContext> battleContextProvider)
        {
            _log = log;
            _battleContextProvider = battleContextProvider;
        }

        public bool HasRules => _rules.Count > 0;

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(p.Action, "Trigger", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!KoVfxLogic.TryParseTarget(p.Target, out int heroId, out int skinId, out bool isWildcard))
                    continue;

                var elems = KoVfxLogic.CompileElements(
                    p.ResolvedKoEffects ?? p.Entry?.KoEffects ?? p.Entry?.Effects,
                    warn => _log.Warn($"KoVfx ({p.Target}): {warn}"));
                var sfx = KoVfxLogic.CompileSfxCues(
                    p.ResolvedKoSfx ?? p.Entry?.KoSfx,
                    p.ResolvedHitCues ?? p.Entry?.HitCues,
                    warn => _log.Warn($"KoVfx ({p.Target}): {warn}"));

                if ((elems == null || elems.Count == 0) && (sfx == null || sfx.Count == 0))
                    continue;

                BattleAnimRole role = BattleAnimRole.Attacker;
                if (!string.IsNullOrWhiteSpace(p.Entry?.BattleRole)
                    && BattleAnimTriggerLogic.TryParseBattleRole(p.Entry.BattleRole, out var parsedRole)
                    && parsedRole != BattleAnimRole.Auto)
                {
                    role = parsedRole;
                }

                float? maxSpeed = p.Entry?.MaxSpeedMultiplier.HasValue == true && p.Entry.MaxSpeedMultiplier.Value > 0f
                    ? p.Entry.MaxSpeedMultiplier
                    : null;

                _rules.Add(new KoRule
                {
                    Patch = p,
                    HeroId = heroId,
                    SkinId = skinId,
                    IsWildcard = isWildcard,
                    Role = role,
                    RuntimeWhen = p.RuntimeWhen,
                    SpeedMode = CharacterAnimLogic.ResolveSpeedMode(
                        p.Entry?.SpeedMode,
                        p.Entry?.UseUnscaledTime,
                        p.Entry?.RespectTimeScale,
                        p.Entry?.RespectBattleSpeed,
                        CharacterAnimSpeedMode.WallClock),
                    MaxSpeedMultiplier = maxSpeed,
                    Elements = elems,
                    SfxCues = sfx
                });
            }

            if (HasRules)
                _log.Info($"KoVfxApplier 就绪: {_rules.Count} 条斩杀 KO 特效规则");
        }

        public void OnSceneChanged(bool unloaded)
        {
            RestoreKillVfxRenderers();
            ClearActiveInstances();
            _directorWasActive = false;
            _firedThisBattle = false;
            _sawNonDefenderDeadProcess = false;
            _hasCachedPositions = false;
            _hideKillVfxActive = false;
            if (unloaded)
                ReleaseGraphics();
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            bool directorActive = BattleContextTracker.TryGetActiveBattleDirector(out var director);
            if (!directorActive)
            {
                if (_hideKillVfxActive || _hiddenKillVfxRenderers.Count > 0)
                    RestoreKillVfxRenderers();
                _directorWasActive = false;
                _firedThisBattle = false;
                _sawNonDefenderDeadProcess = false;
                _hasCachedPositions = false;
                _hideKillVfxActive = false;
                _lastAtkId = 0;
                _lastDefId = 0;
                if (_active.Count > 0)
                    StepActiveInstances();
                return;
            }

            long atkId = director.attackerId;
            long defId = director.defendeId;
            if (!_directorWasActive || atkId != _lastAtkId || defId != _lastDefId)
            {
                RestoreKillVfxRenderers();
                _directorWasActive = true;
                _lastAtkId = atkId;
                _lastDefId = defId;
                _firedThisBattle = false;
                _sawNonDefenderDeadProcess = false;
                _hasCachedPositions = false;
                _hideKillVfxActive = false;
            }

            bool inDead = BattleContextTracker.IsInDefenderDeadProcess(director);
            if (!inDead)
            {
                _sawNonDefenderDeadProcess = true;
                // 持续在场内站位阶段缓存快照，避免进入 DefenderDead 当帧敌方已被击飞至场外
                if (SpriteSequenceLoader.IsUnityObjectAlive(director.victim) && SpriteSequenceLoader.IsUnityObjectAlive(director.attacker))
                {
                    Vector3 vp = GetPositionSafe(director.victim);
                    Vector3 ap = GetPositionSafe(director.attacker);
                    if (IsFiniteArenaCoord(vp) && IsFiniteArenaCoord(ap)
                        && Math.Abs(vp.x) < MaxArenaCoordX && Math.Abs(ap.x) < MaxArenaCoordX)
                    {
                        _cachedVictimPos = vp;
                        _cachedAttackerPos = ap;
                        _hasCachedPositions = true;
                    }
                }
            }
            else if (!_firedThisBattle && _sawNonDefenderDeadProcess)
            {
                _firedThisBattle = true;
                var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;
                var rule = SelectRule(battle);
                if (rule != null)
                {
                    SpawnKoInstance(rule, director);
                    if (rule.Elements != null && rule.Elements.Count > 0)
                    {
                        _hideKillVfxActive = true;
                        HideKillVfxRenderers(director.BattleEffect);
                    }
                }
            }

            if (_hideKillVfxActive)
                HideKillVfxRenderers(director.BattleEffect);

            if (_active.Count > 0)
                StepActiveInstances();
        }

        private KoRule SelectRule(BattleRuntimeContext battle)
        {
            if (!battle.Active) return null;
            KoRule best = null;
            int bestSpec = -1;
            for (int i = 0; i < _rules.Count; i++)
            {
                var r = _rules[i];
                if (!r.IsWildcard && !battle.MatchesHeroAndSkin(r.HeroId, r.SkinId, r.Role))
                    continue;
                if (!RuntimeConditionLogic.MatchesBattleContext(r.RuntimeWhen, battle))
                    continue;
                int spec = (r.IsWildcard ? 0 : 10) + (r.SkinId > 0 ? 5 : 0);
                if (spec >= bestSpec)
                {
                    bestSpec = spec;
                    best = r;
                }
            }
            return best;
        }

        private void SpawnKoInstance(KoRule rule, BattleShowDirector director)
        {
            // 仅只读读取敌方位置快照，绝对不修改敌方 BattleActor 的 Transform / Scale；优先使用击飞前的场内站位缓存
            Vector3 victimPos = Vector3.zero;
            Vector3 attackerPos = Vector3.zero;
            if (_hasCachedPositions)
            {
                victimPos = _cachedVictimPos;
                attackerPos = _cachedAttackerPos;
            }
            else
            {
                if (SpriteSequenceLoader.IsUnityObjectAlive(director.victim))
                    victimPos = GetPositionSafe(director.victim);
                if (SpriteSequenceLoader.IsUnityObjectAlive(director.attacker))
                    attackerPos = GetPositionSafe(director.attacker);
            }

            int stageLayer = ResolveStageLayerSafe(director);
            float dir = AnimHitCueLogic.ResolveKnockbackDirection(victimPos.x, attackerPos.x);
            double totalDur = 0.0;

            var inst = new ActiveKoInstance
            {
                Rule = rule,
                OriginWorldPos = victimPos,
                DirectionSign = dir,
                ElapsedSec = 0.0,
                LastCueSec = -1.0,
                LastWallSec = GetWallSeconds(),
                LastUnityTime = GetUnityTimeSafe()
            };

            if (rule.Elements != null && rule.Elements.Count > 0)
            {
                EnsureRoot(stageLayer);
                for (int i = 0; i < rule.Elements.Count; i++)
                {
                    var el = rule.Elements[i];
                    double end = el.DelaySec + el.DurationSec;
                    if (end > totalDur) totalDur = end;

                    Sprite sp = ResolveElementSprite(rule.Patch, el);
                    if (!SpriteSequenceLoader.IsUnityObjectAlive(sp)) continue;

                    var go = CreateChildObjectRaw(_rootGo, "KoElem_" + el.Kind + "_" + i, stageLayer);
                    var sr = AddSpriteRendererRaw(go);
                    SetSpriteInitRaw(sr, sp, el.SortingOrder);
                    SetGameObjectActiveRaw(go, false);

                    var node = new SpawnedNode { Spec = el, Go = go, Renderer = sr };
                    if (el.Kind == KoVfxElementKind.CometTrail && el.TrailCount > 0)
                    {
                        node.TrailGos = new GameObject[el.TrailCount];
                        node.TrailRenderers = new SpriteRenderer[el.TrailCount];
                        for (int j = 0; j < el.TrailCount; j++)
                        {
                            var tgo = CreateChildObjectRaw(_rootGo, "KoTrail_" + i + "_" + j, stageLayer);
                            var tsr = AddSpriteRendererRaw(tgo);
                            SetSpriteInitRaw(tsr, sp, el.SortingOrder - 1 - j);
                            SetGameObjectActiveRaw(tgo, false);
                            node.TrailGos[j] = tgo;
                            node.TrailRenderers[j] = tsr;
                        }
                    }
                    inst.Nodes.Add(node);
                }
            }

            if (rule.SfxCues != null)
            {
                for (int i = 0; i < rule.SfxCues.Count; i++)
                {
                    double t = rule.SfxCues[i].TimeSec + 0.05;
                    if (t > totalDur) totalDur = t;
                }
            }

            inst.TotalDurationSec = totalDur;
            _active.Add(inst);
            // 触发首帧 0.0s 节点与起爆音效
            UpdateKoInstance(inst, dt: 0.0);
        }

        private void StepActiveInstances()
        {
            double wallNow = GetWallSeconds();
            float unityNow = GetUnityTimeSafe();
            float ts = GetTimeScaleSafe();

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var inst = _active[i];
                double dt = CharacterAnimLogic.ComputeDeltaSec(
                    inst.Rule.SpeedMode,
                    wallNow - inst.LastWallSec,
                    unityNow - inst.LastUnityTime,
                    ts,
                    ts,
                    isPaused: false,
                    inst.Rule.MaxSpeedMultiplier);
                inst.LastWallSec = wallNow;
                inst.LastUnityTime = unityNow;

                UpdateKoInstance(inst, dt);
                if (inst.ElapsedSec >= inst.TotalDurationSec)
                {
                    DestroyKoInstance(inst);
                    _active.RemoveAt(i);
                }
            }
        }

        private void UpdateKoInstance(ActiveKoInstance inst, double dt)
        {
            if (dt > 0.0) inst.ElapsedSec += dt;
            double nowSec = inst.ElapsedSec;

            // 1) 延时音效节点派发（仅触发 (LastCueSec, nowSec] 窗口内未播放过的节点）
            var sfx = inst.Rule.SfxCues;
            if (sfx != null)
            {
                for (int i = 0; i < sfx.Count; i++)
                {
                    var cue = sfx[i];
                    if (cue.TimeSec > nowSec) break;
                    if (cue.TimeSec > inst.LastCueSec)
                        PlaySfx(inst.Rule.Patch.Pack, cue.SfxPath, cue.Volume, cue.IsVoice);
                }
                inst.LastCueSec = nowSec;
            }

            // 2) 更新独立 2D 特效节点与彗星残影
            for (int i = 0; i < inst.Nodes.Count; i++)
            {
                var node = inst.Nodes[i];
                var el = node.Spec;
                double localSec = nowSec - el.DelaySec;
                if (localSec < 0.0 || localSec >= el.DurationSec)
                {
                    SetGameObjectActiveSafe(node.Go, false);
                    HideTrails(node);
                    continue;
                }

                float t = (float)(localSec / el.DurationSec);
                KoVfxLogic.EvaluateElement(el, t, inst.DirectionSign, out float ox, out float oy, out float scale, out float rot, out float alpha);
                ApplyTransformAndColorSafe(node.Go, node.Renderer, inst.OriginWorldPos, ox, oy, scale, rot, el.R, el.G, el.B, alpha);

                if (node.TrailGos != null && node.TrailRenderers != null)
                {
                    for (int j = 0; j < node.TrailGos.Length; j++)
                    {
                        float trailT = t - (j + 1) * 0.055f;
                        if (trailT <= 0f)
                        {
                            SetGameObjectActiveSafe(node.TrailGos[j], false);
                            continue;
                        }
                        KoVfxLogic.EvaluateElement(el, trailT, inst.DirectionSign, out float tox, out float toy, out float tScale, out float tRot, out float tAlpha);
                        float fade = 1f - (j + 1f) / (node.TrailGos.Length + 1f);
                        ApplyTransformAndColorSafe(node.TrailGos[j], node.TrailRenderers[j], inst.OriginWorldPos, tox, toy, tScale * (0.85f * fade + 0.15f), tRot, el.R, el.G, el.B, tAlpha * fade * 0.65f);
                    }
                }
            }
        }

        private static void HideTrails(SpawnedNode node)
        {
            if (node.TrailGos == null) return;
            for (int j = 0; j < node.TrailGos.Length; j++)
                SetGameObjectActiveSafe(node.TrailGos[j], false);
        }

        private Sprite ResolveElementSprite(PlannedPatch patch, in CompiledKoVfxElement el)
        {
            if (!string.IsNullOrEmpty(el.ImagePath) && patch?.Pack?.Source != null)
            {
                string packId = patch.Pack.Manifest?.Id ?? "";
                var tex = SpriteSequenceLoader.GetOrLoadTexture(patch.Pack.Source, packId, el.ImagePath, "ko_" + el.Kind, _sharedTextures, _ownedTextures);
                if (SpriteSequenceLoader.IsUnityObjectAlive(tex))
                {
                    int id = GetInstanceIdSafe(tex);
                    if (_spriteByTexId.TryGetValue(id, out var cached) && SpriteSequenceLoader.IsUnityObjectAlive(cached))
                        return cached;
                    var sp = CreateCenteredSpriteSafe(tex, 100f);
                    if (SpriteSequenceLoader.IsUnityObjectAlive(sp))
                    {
                        _spriteByTexId[id] = sp;
                        _ownedSprites.Add(sp);
                        return sp;
                    }
                }
            }

            if (el.Kind == KoVfxElementKind.BurstRing)
            {
                if (!SpriteSequenceLoader.IsUnityObjectAlive(_procRingSprite))
                {
                    var t = BuildRingTextureRaw(64);
                    _ownedTextures.Add(t);
                    _procRingSprite = CreateCenteredSpriteRaw(t, 32f);
                    _ownedSprites.Add(_procRingSprite);
                }
                return _procRingSprite;
            }
            if (el.Kind == KoVfxElementKind.SkyFlash)
            {
                if (!SpriteSequenceLoader.IsUnityObjectAlive(_procStarSprite))
                {
                    var t = BuildStarTextureRaw(128);
                    _ownedTextures.Add(t);
                    _procStarSprite = CreateCenteredSpriteRaw(t, 48f);
                    _ownedSprites.Add(_procStarSprite);
                }
                return _procStarSprite;
            }
            if (!SpriteSequenceLoader.IsUnityObjectAlive(_procCometSprite))
            {
                var t = BuildOrbTextureRaw(64);
                _ownedTextures.Add(t);
                _procCometSprite = CreateCenteredSpriteRaw(t, 64f);
                _ownedSprites.Add(_procCometSprite);
            }
            return _procCometSprite;
        }

        private void PlaySfx(LoadedContentPack pack, string sfxPath, float volume, bool isVoice)
        {
            if (pack?.Source == null || string.IsNullOrEmpty(sfxPath)) return;
            var channel = isVoice ? AudioChannel.Voice : AudioChannel.Sfx;
            string key = (pack.Manifest?.Id ?? "") + "\n" + (isVoice ? "V\n" : "S\n") + sfxPath;
            if (_failedSfx.Contains(key)) return;

            if (!_sfxCache.TryGetValue(key, out object clip))
            {
                try
                {
                    if (!pack.Source.Exists(sfxPath))
                    {
                        _failedSfx.Add(key);
                        _log.Warn($"KoVfx 音效不存在: {sfxPath}");
                        return;
                    }
                    string phys = pack.Source.TryGetPhysicalPath(sfxPath);
                    if (!string.IsNullOrEmpty(phys))
                        clip = AudioService.LoadAudioFile(phys, channel);
                    else if (sfxPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                        clip = AudioService.LoadWav(pack.Source.ReadBytes(sfxPath), "ko_" + sfxPath);
                    if (clip == null) { _failedSfx.Add(key); return; }
                    _sfxCache[key] = clip;
                }
                catch
                {
                    _failedSfx.Add(key);
                    return;
                }
            }

            try
            {
                if (isVoice) AudioService.PlayVoice(clip, volume);
                else AudioService.PlayOneShot(clip, volume, AudioChannel.Sfx);
            }
            catch { }
        }

        private void HideKillVfxRenderers(Core.Unit.BattleEffectManager effectMgr)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(effectMgr)) return;
            var root = effectMgr.KillVFXRoot;
            if (!SpriteSequenceLoader.IsUnityObjectAlive(root)) return;

            _killVfxScratch.Clear();
            GetChildRenderersSafe(root, _killVfxScratch);
            for (int i = 0; i < _killVfxScratch.Count; i++)
            {
                var r = _killVfxScratch[i];
                if (!SpriteSequenceLoader.IsUnityObjectAlive(r)) continue;
                int id = GetInstanceIdSafe(r);
                if (id == 0) continue;
                if (!_hiddenKillVfxRenderers.ContainsKey(id))
                    _hiddenKillVfxRenderers[id] = new KeyValuePair<Renderer, bool>(r, GetRendererEnabledSafe(r));
                if (GetRendererEnabledSafe(r))
                    SetRendererEnabledSafe(r, false);
            }
        }

        private void RestoreKillVfxRenderers()
        {
            foreach (var kv in _hiddenKillVfxRenderers)
            {
                var r = kv.Value.Key;
                if (SpriteSequenceLoader.IsUnityObjectAlive(r))
                    SetRendererEnabledSafe(r, kv.Value.Value);
            }
            _hiddenKillVfxRenderers.Clear();
            _hideKillVfxActive = false;
        }

        private static bool IsFiniteArenaCoord(Vector3 p)
        {
            return !float.IsNaN(p.x) && !float.IsInfinity(p.x)
                && !float.IsNaN(p.y) && !float.IsInfinity(p.y)
                && !float.IsNaN(p.z) && !float.IsInfinity(p.z);
        }

        private void EnsureRoot(int stageLayer)
        {
            if (SpriteSequenceLoader.IsUnityObjectAlive(_rootGo))
            {
                SetGameObjectLayerSafe(_rootGo, stageLayer);
                return;
            }
            _rootGo = CreateRootRaw("CesiumKoVfxRoot", stageLayer);
        }

        private static void DestroyKoInstance(ActiveKoInstance inst)
        {
            for (int i = 0; i < inst.Nodes.Count; i++)
            {
                var n = inst.Nodes[i];
                SpriteSequenceLoader.DestroyUnityObjectSafe(n.Go);
                if (n.TrailGos != null)
                {
                    for (int j = 0; j < n.TrailGos.Length; j++)
                        SpriteSequenceLoader.DestroyUnityObjectSafe(n.TrailGos[j]);
                }
            }
            inst.Nodes.Clear();
        }

        private void ClearActiveInstances()
        {
            for (int i = 0; i < _active.Count; i++)
                DestroyKoInstance(_active[i]);
            _active.Clear();
        }

        private void ReleaseGraphics()
        {
            SpriteSequenceLoader.DestroyUnityObjectSafe(_rootGo);
            _rootGo = null;
            _procRingSprite = null;
            _procCometSprite = null;
            _procStarSprite = null;
            _spriteByTexId.Clear();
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
            RestoreKillVfxRenderers();
            ClearActiveInstances();
            ReleaseGraphics();
            _sfxCache.Clear();
            _failedSfx.Clear();
            _rules.Clear();
            _directorWasActive = false;
            _firedThisBattle = false;
            _sawNonDefenderDeadProcess = false;
            _hasCachedPositions = false;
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

        private static Vector3 GetPositionSafe(Component c)
        {
            try { return GetPositionRaw(c); }
            catch { return Vector3.zero; }
        }

        private static int GetInstanceIdSafe(UnityEngine.Object obj)
        {
            try { return GetInstanceIdRaw(obj); }
            catch { return 0; }
        }

        private static Sprite CreateCenteredSpriteSafe(Texture2D tex, float ppu)
        {
            try { return CreateCenteredSpriteRaw(tex, ppu); }
            catch { return null; }
        }

        private static void SetGameObjectActiveSafe(GameObject go, bool active)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(go)) return;
            try { SetGameObjectActiveRaw(go, active); }
            catch { }
        }

        private static void ApplyTransformAndColorSafe(
            GameObject go,
            SpriteRenderer sr,
            Vector3 origin,
            float ox,
            float oy,
            float scale,
            float rotDeg,
            float r,
            float g,
            float b,
            float a)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(go) || !SpriteSequenceLoader.IsUnityObjectAlive(sr)) return;
            try { ApplyTransformAndColorRaw(go, sr, origin, ox, oy, scale, rotDeg, r, g, b, a); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetUnityTimeRaw() => Time.time;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetTimeScaleRaw() => Time.timeScale;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector3 GetPositionRaw(Component c) => c.transform.position;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        private static int ResolveStageLayerSafe(BattleShowDirector director)
        {
            try
            {
                var cam = director?.PKCamera?.PKMainCamera;
                if (!SpriteSequenceLoader.IsUnityObjectAlive(cam)) return DefaultStageLayer;
                return ResolveStageLayerRaw(cam);
            }
            catch { return DefaultStageLayer; }
        }

        private static void SetGameObjectLayerSafe(GameObject go, int layer)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(go)) return;
            try { SetGameObjectLayerRaw(go, layer); }
            catch { }
        }

        private static void GetChildRenderersSafe(Transform root, List<Renderer> output)
        {
            try { GetChildRenderersRaw(root, output); }
            catch { }
        }

        private static bool GetRendererEnabledSafe(Renderer r)
        {
            try { return GetRendererEnabledRaw(r); }
            catch { return false; }
        }

        private static void SetRendererEnabledSafe(Renderer r, bool enabled)
        {
            try { SetRendererEnabledRaw(r, enabled); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ResolveStageLayerRaw(Camera cam) =>
            BattleStageLogic.ResolveLayerFromMask(cam.cullingMask, DefaultStageLayer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetGameObjectLayerRaw(GameObject go, int layer)
        {
            if (go.layer != layer) go.layer = layer;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetChildRenderersRaw(Transform root, List<Renderer> output)
        {
            var comps = root.GetComponentsInChildren(typeof(Renderer), true);
            if (comps == null) return;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] is Renderer r)
                    output.Add(r);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GetRendererEnabledRaw(Renderer r) => r.enabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererEnabledRaw(Renderer r, bool enabled) => r.enabled = enabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject CreateRootRaw(string name, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            UnityEngine.Object.DontDestroyOnLoad(go);
            return go;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject CreateChildObjectRaw(GameObject parent, string name, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            if (parent != null) go.transform.SetParent(parent.transform, false);
            return go;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer AddSpriteRendererRaw(GameObject go) => go.AddComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSpriteInitRaw(SpriteRenderer sr, Sprite sp, int order)
        {
            sr.sprite = sp;
            sr.sortingOrder = order;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetGameObjectActiveRaw(GameObject go, bool active)
        {
            if (go.activeSelf != active) go.SetActive(active);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyTransformAndColorRaw(
            GameObject go,
            SpriteRenderer sr,
            Vector3 origin,
            float ox,
            float oy,
            float scale,
            float rotDeg,
            float r,
            float g,
            float b,
            float a)
        {
            if (!go.activeSelf) go.SetActive(true);
            var tr = go.transform;
            tr.position = new Vector3(origin.x + ox, origin.y + oy, origin.z - 0.1f);
            tr.localScale = new Vector3(scale, scale, 1f);
            tr.localRotation = Quaternion.Euler(0f, 0f, rotDeg);
            sr.color = new Color(r, g, b, a);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite CreateCenteredSpriteRaw(Texture2D tex, float ppu) =>
            Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D BuildRingTextureRaw(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "cp_ko_ring" };
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(dist - 0.78f) / 0.16f);
                    float a = ring * ring;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D BuildOrbTextureRaw(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "cp_ko_orb" };
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - dist);
                    a = a * a;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Texture2D BuildStarTextureRaw(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "cp_ko_star" };
            var pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs((x - half) / half);
                    float dy = Mathf.Abs((y - half) / half);
                    float spikeH = Mathf.Clamp01(1f - dx) * Mathf.Clamp01(1f - dy * 7.5f);
                    float spikeV = Mathf.Clamp01(1f - dy) * Mathf.Clamp01(1f - dx * 7.5f);
                    float core = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2.8f);
                    float a = Mathf.Clamp01(Mathf.Max(core * core, Mathf.Max(spikeH, spikeV)));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }
    }
}
