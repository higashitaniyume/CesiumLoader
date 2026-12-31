using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using Core;
using Core.Unit;
using FairyGUI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责按参战英雄限定的「动态战斗舞台背景」+ 自动隐藏原版地板圆台与模糊底图：
    /// 1) BattleStage:&lt;HeroId&gt;[:&lt;SkinId&gt;]（支持通配 BattleStage:*）：静态图、序列帧/图集动画、循环 .usm 视频背景；
    /// 2) 兼容 VfxTexture:&lt;TexName&gt; 携带序列帧/图集/.usm 或 HidePlatform / HideBlurBg（配合 RuntimeWhen: BattleHero 等按英雄限定）；
    /// 3) 切换英雄、退出战斗、切场或卸载时完整恢复原版地板与 blur_bg 可见性并销毁自建纹理/精灵/视频控制器。
    /// </summary>
    internal sealed class BattleStageApplier : IDisposable
    {
        private sealed class StageRule
        {
            public PlannedPatch Patch;
            public bool IsFromVfxTexture;
            public int HeroId;
            public int SkinId;
            public bool IsWildcard;
            public BattleAnimRole Role;
            public Dictionary<string, string> RuntimeWhen;
            public bool HidePlatform;
            public bool HideBlurBg;
            public bool HasVideo;
            public string VideoPath;
            public float Fps;
            public bool Loop;
            public CharacterAnimSpeedMode SpeedMode;
            public float? MaxSpeedMultiplier;
            public int SortingOrder;
            public int Specificity;
            public bool Loaded;
            public bool LoadFailed;
            public List<Sprite> Sprites;
            public bool UseIncrementalFrames;
            public string[] FramePaths;
            public byte[][] PrefetchedBytes;
            public int[] PrefetchedState; // 0=pending, 1=ready, -1=failed
            public int NextUploadIndex;
            public int LastUploadedIndex = -1;
            public int TotalFrameCount;
        }

        private static readonly FieldInfo CurrentPlatformField =
            typeof(BattlePlatform).GetField("CurrentPlatform", BindingFlags.NonPublic | BindingFlags.Instance);

        private static bool _criResolved;
        private static Type _criFileControllerType;
        private static PropertyInfo _criControllerPlayerProp;
        private static PropertyInfo _criControllerMaterialProp;
        private static PropertyInfo _criControllerIsMaterialAvailableProp;
        private static MethodInfo _criControllerStopMethod;
        private static MethodInfo _criControllerFinalizeMethod;
        private static FieldInfo _criMovieMaterialField;
        private static PropertyInfo _criPlayerStatusProp;
        private static PropertyInfo _criPlayerMovieInfoProp;
        private static MethodInfo _criPlayerSetSpeedMethod;
        private static FieldInfo _movieInfoDispWidthField;
        private static FieldInfo _movieInfoDispHeightField;
        private static PropertyInfo _movieInfoDispWidthProp;
        private static PropertyInfo _movieInfoDispHeightProp;

        private readonly List<StageRule> _rules = new List<StageRule>();
        private readonly Dictionary<string, Texture2D> _sharedTextures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Texture2D> _ownedTextures = new List<Texture2D>();
        private readonly List<Sprite> _ownedSprites = new List<Sprite>();
        private readonly Dictionary<int, KeyValuePair<Renderer, bool>> _hiddenRenderers = new Dictionary<int, KeyValuePair<Renderer, bool>>();
        private readonly List<Renderer> _renderersScratch = new List<Renderer>(32);

        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;

        private StageRule _activeRule;
        private BattleRuntimeContext _lastBattleContext = BattleRuntimeContext.Inactive;
        private double _elapsedSec;
        private double _lastWallSec;
        private float _lastUnityTime;
        private float _appliedVideoSpeed = -1f;

        // 动态背景精灵对象
        private GameObject _bgSpriteGo;
        private SpriteRenderer _bgSpriteRenderer;

        // 动态循环 .usm 视频背景对象
        private GameObject _videoDecoderHost;
        private MeshRenderer _videoDecoderRenderer;
        private Component _videoController;
        private Material _videoCtrlMaterial;
        private object _videoPlayer;
        private GameObject _videoQuadGo;
        private Mesh _videoQuadMesh;
        private MeshRenderer _videoQuadRenderer;
        private Material _videoQuadMaterial;

        private const float DefaultBgDepthOffset = 16.0f;
        private const int DefaultBgSortingOrder = -200;
        private const int DefaultStageLayer = 6;
        private const int MaxFrameUploadsPerTick = 4;
        private int _prefetchEpoch;

        public BattleStageApplier(ModLogger log, Func<BattleRuntimeContext> battleContextProvider)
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
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(p.Target)) continue;

                bool isBattleStage = BattleStageLogic.TryParseTarget(p.Target, out int heroId, out int skinId, out bool isWildcard);
                bool isVfxStage = false;
                if (!isBattleStage)
                {
                    if (!VfxTextureLogic.TryParseTarget(p.Target, out _)) continue;
                    bool hasAnimOrVideo = p.Entry != null && ((p.Entry.Frames != null && p.Entry.Frames.Count > 0)
                        || !string.IsNullOrEmpty(p.Entry.AtlasFile)
                        || BattleStageLogic.IsUsmPath(p.FromFile));
                    bool hasStageFlags = p.Entry != null && (p.Entry.HidePlatform || p.Entry.HideBlurBg);
                    if (!hasAnimOrVideo && !hasStageFlags) continue;
                    isVfxStage = true;
                    isWildcard = true;
                }

                bool hasVideo = BattleStageLogic.IsUsmPath(p.FromFile);
                string videoPath = "";
                if (hasVideo)
                {
                    videoPath = p.Pack?.Source?.TryGetPhysicalPath(p.FromFile) ?? "";
                    if (string.IsNullOrEmpty(videoPath))
                    {
                        _log.Warn($"BattleStage 视频无法解析物理路径，已跳过 ({p.Target}): {p.FromFile}");
                        continue;
                    }
                }
                else if (isBattleStage && !SpriteSequenceLoader.HasValidSource(p) && !(p.Entry != null && (p.Entry.HidePlatform || p.Entry.HideBlurBg)))
                {
                    continue;
                }

                BattleAnimRole role = BattleAnimRole.Auto;
                if (!string.IsNullOrWhiteSpace(p.Entry?.BattleRole))
                    BattleAnimTriggerLogic.TryParseBattleRole(p.Entry.BattleRole, out role);

                float? maxSpeed = p.Entry?.MaxSpeedMultiplier.HasValue == true && p.Entry.MaxSpeedMultiplier.Value > 0f
                    ? p.Entry.MaxSpeedMultiplier
                    : null;

                bool isFramesSequence = !hasVideo
                    && p.Entry != null
                    && string.IsNullOrEmpty(p.Entry.AtlasFile)
                    && p.Entry.Frames != null
                    && p.Entry.Frames.Count > 1;
                string[] normFramePaths = null;
                if (isFramesSequence)
                {
                    var paths = new List<string>(p.Entry.Frames.Count);
                    for (int fi = 0; fi < p.Entry.Frames.Count; fi++)
                    {
                        try { paths.Add(ContentPackRules.NormalizeRelativePath(p.Entry.Frames[fi])); }
                        catch { }
                    }
                    if (paths.Count > 1)
                        normFramePaths = paths.ToArray();
                    else
                        isFramesSequence = false;
                }

                _rules.Add(new StageRule
                {
                    Patch = p,
                    IsFromVfxTexture = isVfxStage,
                    HeroId = heroId,
                    SkinId = skinId,
                    IsWildcard = isWildcard,
                    Role = role,
                    RuntimeWhen = p.RuntimeWhen,
                    HidePlatform = p.Entry != null && p.Entry.HidePlatform,
                    HideBlurBg = p.Entry != null && p.Entry.HideBlurBg,
                    HasVideo = hasVideo,
                    VideoPath = videoPath,
                    Fps = p.Entry != null && p.Entry.Fps > 0f ? p.Entry.Fps : 30f,
                    Loop = p.Entry == null || p.Entry.Loop,
                    SpeedMode = CharacterAnimLogic.ResolveSpeedMode(
                        p.Entry?.SpeedMode,
                        p.Entry?.UseUnscaledTime,
                        p.Entry?.RespectTimeScale,
                        p.Entry?.RespectBattleSpeed,
                        CharacterAnimSpeedMode.LinearTimeScale),
                    MaxSpeedMultiplier = maxSpeed,
                    SortingOrder = p.Entry?.SortingOrder ?? DefaultBgSortingOrder,
                    Specificity = (isVfxStage ? 0 : 20) + BattleStageLogic.ComputeSpecificity(heroId, skinId, isWildcard, role)
                        + (p.RuntimeWhen != null && p.RuntimeWhen.Count > 0 ? 4 : 0),
                    UseIncrementalFrames = isFramesSequence,
                    FramePaths = normFramePaths,
                    TotalFrameCount = normFramePaths?.Length ?? 0
                });
            }

            if (HasRules)
            {
                int epoch = Interlocked.CompareExchange(ref _prefetchEpoch, 0, 0);
                for (int i = 0; i < _rules.Count; i++)
                {
                    if (_rules[i].UseIncrementalFrames)
                        StartFramesPrefetch(_rules[i], epoch);
                }
                _log.Info($"BattleStageApplier 就绪: {_rules.Count} 项动态战斗舞台/背景规则");
            }
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (!HasRules) return;
            DeactivateStageAndRestore();
            if (unloaded)
                ReleaseGraphics();
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            if (!BattleContextTracker.TryGetActiveBattleDirector(out var director))
            {
                if (_activeRule != null || _hiddenRenderers.Count > 0)
                    DeactivateStageAndRestore();
                _lastBattleContext = BattleRuntimeContext.Inactive;
                return;
            }

            var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;
            if (!battle.Active)
            {
                if (_activeRule != null || _hiddenRenderers.Count > 0)
                    DeactivateStageAndRestore();
                return;
            }

            var matched = SelectRule(battle);
            if (!ReferenceEquals(matched, _activeRule) || !battle.SameParticipants(_lastBattleContext))
            {
                DeactivateStageAndRestore();
                _activeRule = matched;
                _lastBattleContext = battle;
                _elapsedSec = 0.0;
                _lastWallSec = GetWallSeconds();
                _lastUnityTime = GetUnityTimeSafe();
            }

            if (_activeRule == null) return;

            // 1) 自动隐藏原版地板圆台与/或模糊底图
            if (_activeRule.HidePlatform || _activeRule.HideBlurBg)
                ApplyPlatformVisibility(director.battlePlatform, _activeRule.HidePlatform, _activeRule.HideBlurBg);

            Camera pkCam = null;
            try { pkCam = director.PKCamera?.PKMainCamera; } catch { }
            if (!SpriteSequenceLoader.IsUnityObjectAlive(pkCam)) return;

            // 2) 动态背景渲染（.usm 循环视频 或 序列帧/图集/静态 Sprite）
            if (_activeRule.HasVideo)
            {
                StepVideoStage(_activeRule, pkCam);
            }
            else if (!_activeRule.IsFromVfxTexture || HasAnimatedSpriteSource(_activeRule.Patch))
            {
                StepSpriteStage(_activeRule, pkCam);
            }
        }

        private StageRule SelectRule(BattleRuntimeContext battle)
        {
            StageRule best = null;
            int bestSpec = -1;
            for (int i = 0; i < _rules.Count; i++)
            {
                var r = _rules[i];
                if (r.LoadFailed) continue;
                if (!r.IsFromVfxTexture && !BattleStageLogic.MatchesBattle(r.HeroId, r.SkinId, r.IsWildcard, r.Role, battle))
                    continue;
                if (!RuntimeConditionLogic.MatchesBattleContext(r.RuntimeWhen, battle))
                    continue;
                if (r.Specificity >= bestSpec)
                {
                    bestSpec = r.Specificity;
                    best = r;
                }
            }
            return best;
        }

        private static bool HasAnimatedSpriteSource(PlannedPatch p)
        {
            var e = p?.Entry;
            if (e == null) return false;
            return (e.Frames != null && e.Frames.Count > 0)
                || !string.IsNullOrEmpty(e.AtlasFile);
        }

        private void StartFramesPrefetch(StageRule rule, int epoch)
        {
            if (rule?.FramePaths == null || rule.FramePaths.Length == 0 || rule.Patch?.Pack?.Source == null) return;
            int count = rule.FramePaths.Length;
            var bytes = new byte[count][];
            var states = new int[count];
            rule.PrefetchedBytes = bytes;
            rule.PrefetchedState = states;
            var src = rule.Patch.Pack.Source;
            var paths = rule.FramePaths;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                for (int i = 0; i < count; i++)
                {
                    if (Interlocked.CompareExchange(ref _prefetchEpoch, 0, 0) != epoch) return;
                    try
                    {
                        byte[] data = src.ReadBytes(paths[i]);
                        if (Interlocked.CompareExchange(ref _prefetchEpoch, 0, 0) != epoch) return;
                        if (data != null && data.Length > 0)
                        {
                            bytes[i] = data;
                            Interlocked.Exchange(ref states[i], 1);
                        }
                        else
                        {
                            Interlocked.Exchange(ref states[i], -1);
                        }
                    }
                    catch
                    {
                        Interlocked.Exchange(ref states[i], -1);
                    }
                }
            });
        }

        private void PumpIncrementalFrames(StageRule rule, int maxCount)
        {
            if (!rule.UseIncrementalFrames || rule.FramePaths == null || rule.Sprites == null) return;
            var source = rule.Patch?.Pack?.Source;
            if (source == null) return;
            var entry = rule.Patch.Entry;
            float ppu = (entry != null && entry.PixelsPerUnit > 0f ? entry.PixelsPerUnit : 100f)
                / (entry != null && entry.Scale > 0f ? entry.Scale : 1f);
            string packId = rule.Patch.Pack.Manifest?.Id ?? "";

            int uploaded = 0;
            while (uploaded < maxCount && rule.NextUploadIndex < rule.TotalFrameCount)
            {
                int i = rule.NextUploadIndex++;
                uploaded++;
                byte[] data = null;
                if (rule.PrefetchedState != null && rule.PrefetchedBytes != null && i < rule.PrefetchedState.Length)
                {
                    int st = Interlocked.CompareExchange(ref rule.PrefetchedState[i], 0, 0);
                    if (st == 1)
                    {
                        data = rule.PrefetchedBytes[i];
                        rule.PrefetchedBytes[i] = null;
                    }
                    else if (st == -1)
                    {
                        continue;
                    }
                }

                if (data == null)
                {
                    try { data = source.ReadBytes(rule.FramePaths[i]); }
                    catch { continue; }
                }

                Sprite sp = DecodeFrameSpriteSafe(data, packId, rule.FramePaths[i], "stage_f" + i, ppu);
                if (SpriteSequenceLoader.IsUnityObjectAlive(sp))
                {
                    rule.Sprites[i] = sp;
                    rule.LastUploadedIndex = i;
                }
            }
        }

        private Sprite DecodeFrameSpriteSafe(byte[] bytes, string packId, string normRel, string debugName, float ppu)
        {
            if (bytes == null || bytes.Length == 0) return null;
            try
            {
                string cacheKey = packId + "\n" + normRel;
                if (!_sharedTextures.TryGetValue(cacheKey, out var tex) || !SpriteSequenceLoader.IsUnityObjectAlive(tex))
                {
                    var nTex = AssetGateway.CreateNTexture(bytes, debugName, readable: false);
                    if (!(nTex?.nativeTexture is Texture2D created) || !SpriteSequenceLoader.IsUnityObjectAlive(created))
                        return null;
                    nTex.destroyMethod = DestroyMethod.None;
                    nTex.Dispose();
                    tex = created;
                    _sharedTextures[cacheKey] = tex;
                    _ownedTextures.Add(tex);
                }
                var sp = CreateCenteredSpriteRaw(tex, ppu);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(sp)) return null;
                _ownedSprites.Add(sp);
                return sp;
            }
            catch (Exception ex)
            {
                _log?.Warn($"BattleStage 帧上传失败 ({normRel}): {ex.Message}");
                return null;
            }
        }

        private void StepSpriteStage(StageRule rule, Camera pkCam)
        {
            int stageLayer = ResolveStageLayerSafe(pkCam);
            if (!rule.Loaded)
            {
                rule.Loaded = true;
                if (rule.UseIncrementalFrames && rule.TotalFrameCount > 0)
                {
                    rule.Sprites = new List<Sprite>(rule.TotalFrameCount);
                    for (int i = 0; i < rule.TotalFrameCount; i++) rule.Sprites.Add(null);
                    rule.NextUploadIndex = 0;
                    rule.LastUploadedIndex = -1;
                    // 首帧立即可见：进战当帧先上传前 4 帧（含第 0 帧）
                    PumpIncrementalFrames(rule, MaxFrameUploadsPerTick);
                    if (rule.LastUploadedIndex < 0 && rule.NextUploadIndex >= rule.TotalFrameCount)
                    {
                        rule.LoadFailed = true;
                        return;
                    }
                }
                else
                {
                    rule.Sprites = SpriteSequenceLoader.LoadSprites(
                        rule.Patch, "stage", _log, _sharedTextures, _ownedTextures, _ownedSprites, 0.5f, 0.5f);
                    if (rule.Sprites == null || rule.Sprites.Count == 0)
                    {
                        rule.LoadFailed = true;
                        return;
                    }
                }
            }
            else if (rule.UseIncrementalFrames && rule.NextUploadIndex < rule.TotalFrameCount)
            {
                PumpIncrementalFrames(rule, MaxFrameUploadsPerTick);
            }

            if (rule.Sprites == null || rule.Sprites.Count == 0) return;

            double wallNow = GetWallSeconds();
            float unityNow = GetUnityTimeSafe();
            float ts = GetTimeScaleSafe();
            double dt = CharacterAnimLogic.ComputeDeltaSec(
                rule.SpeedMode,
                wallNow - _lastWallSec,
                unityNow - _lastUnityTime,
                ts,
                ts,
                isPaused: false,
                rule.MaxSpeedMultiplier);
            _lastWallSec = wallNow;
            _lastUnityTime = unityNow;
            if (dt > 0.0) _elapsedSec += dt;

            int idx = CharacterAnimLogic.ComputeFrameIndex(
                rule.Sprites.Count,
                rule.Fps,
                rule.Loop,
                fixFlicker: true,
                origIdx: -1,
                elapsedSec: _elapsedSec);
            if (idx < 0 || idx >= rule.Sprites.Count) return;

            Sprite sp = rule.Sprites[idx];
            if (!SpriteSequenceLoader.IsUnityObjectAlive(sp) && rule.UseIncrementalFrames)
            {
                // 分帧上传尚未到达该索引时回退到最近已就绪帧，避免空白闪断
                int fallback = Math.Min(idx, rule.LastUploadedIndex);
                while (fallback >= 0 && !SpriteSequenceLoader.IsUnityObjectAlive(rule.Sprites[fallback]))
                    fallback--;
                if (fallback < 0) return;
                sp = rule.Sprites[fallback];
            }
            if (!SpriteSequenceLoader.IsUnityObjectAlive(sp)) return;

            if (!SpriteSequenceLoader.IsUnityObjectAlive(_bgSpriteGo) || !SpriteSequenceLoader.IsUnityObjectAlive(_bgSpriteRenderer))
            {
                _bgSpriteGo = CreateStageObjectRaw("CesiumBattleStageBg", stageLayer);
                _bgSpriteRenderer = AddSpriteRendererRaw(_bgSpriteGo);
            }
            else
            {
                SetGameObjectLayerSafe(_bgSpriteGo, stageLayer);
            }

            SetSpriteSafe(_bgSpriteRenderer, sp, rule.SortingOrder);
            FitSpriteCoverCameraSafe(_bgSpriteGo, pkCam, sp, DefaultBgDepthOffset);
        }

        private void StepVideoStage(StageRule rule, Camera pkCam)
        {
            EnsureCriReflection();
            if (_criFileControllerType == null) return;
            int stageLayer = ResolveStageLayerSafe(pkCam);

            if (!SpriteSequenceLoader.IsUnityObjectAlive(_videoDecoderHost) || !SpriteSequenceLoader.IsUnityObjectAlive(_videoController))
            {
                if (!StartVideoStage(rule, stageLayer))
                {
                    rule.LoadFailed = true;
                    return;
                }
            }

            if (_videoPlayer == null)
                _videoPlayer = _criControllerPlayerProp?.GetValue(_videoController, null);

            SyncVideoSpeed(rule);

            if (ReadPlayerStatus(_videoPlayer) != 5) return; // Playing

            Material liveMat = GetReadyBridgeMaterial();
            if (!SpriteSequenceLoader.IsUnityObjectAlive(liveMat)) return;

            if (!SpriteSequenceLoader.IsUnityObjectAlive(_videoQuadGo) || !SpriteSequenceLoader.IsUnityObjectAlive(_videoQuadRenderer))
            {
                _videoQuadGo = CreateStageObjectRaw("CesiumBattleStageVideoQuad", stageLayer);
                var mf = AddMeshFilterRaw(_videoQuadGo);
                _videoQuadMesh = CreateUnitQuadMeshRaw();
                SetMeshRaw(mf, _videoQuadMesh);
                _videoQuadRenderer = AddMeshRendererRaw(_videoQuadGo);
                SetRendererSortingOrderRaw(_videoQuadRenderer, rule.SortingOrder);
            }
            else
            {
                SetGameObjectLayerSafe(_videoQuadGo, stageLayer);
            }

            if (!SpriteSequenceLoader.IsUnityObjectAlive(_videoQuadMaterial) || GetMaterialShaderSafe(_videoQuadMaterial) != GetMaterialShaderSafe(liveMat))
            {
                SpriteSequenceLoader.DestroyUnityObjectSafe(_videoQuadMaterial);
                _videoQuadMaterial = CreateMaterialCopySafe(liveMat);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(_videoQuadMaterial)) return;
                SetRendererSharedMaterialSafe(_videoQuadRenderer, _videoQuadMaterial);
            }
            else
            {
                CopyMatchingPropertiesSafe(_videoQuadMaterial, liveMat);
            }

            float aspect = ReadVideoAspect(_videoPlayer);
            FitQuadCoverCameraSafe(_videoQuadGo, pkCam, aspect, DefaultBgDepthOffset);
        }

        private bool StartVideoStage(StageRule rule, int stageLayer)
        {
            try
            {
                var host = CreateStageObjectRaw("CesiumBattleStageVideoDecoder", stageLayer);
                var renderer = AddMeshRendererRaw(host);
                SetRendererEnabledSafe(renderer, false);

                var ctrl = AddComponentRaw(host, _criFileControllerType);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(ctrl))
                {
                    SpriteSequenceLoader.DestroyUnityObjectSafe(host);
                    return false;
                }

                var criMat = _criMovieMaterialField?.GetValue(null) as Material;
                Material ctrlMat = SpriteSequenceLoader.IsUnityObjectAlive(criMat) ? CreateMaterialCopySafe(criMat) : null;
                if (SpriteSequenceLoader.IsUnityObjectAlive(ctrlMat))
                {
                    _criControllerMaterialProp?.SetValue(ctrl, ctrlMat, null);
                    SetRendererSharedMaterialSafe(renderer, ctrlMat);
                }

                SetMemberValue(ctrl, "target", renderer);
                SetMemberValue(ctrl, "useOriginalMaterial", false);
                SetMemberValue(ctrl, "uiRenderMode", true);
                SetMemberValue(ctrl, "playOnStart", true);
                SetMemberValue(ctrl, "loop", rule.Loop);
                SetMemberValue(ctrl, "renderMode", 0);
                SetMemberValue(ctrl, "maxFrameDrop", 2);
                SetMemberValue(ctrl, "moviePath", rule.VideoPath);

                _videoDecoderHost = host;
                _videoDecoderRenderer = renderer;
                _videoController = ctrl;
                _videoCtrlMaterial = ctrlMat;
                _videoPlayer = null;
                _appliedVideoSpeed = -1f;
                return true;
            }
            catch (Exception ex)
            {
                _log?.Warn($"BattleStage 启动视频背景失败 ({rule.VideoPath}): {ex.Message}");
                DestroyVideoStage();
                return false;
            }
        }

        private void SyncVideoSpeed(StageRule rule)
        {
            if (_videoPlayer == null || _criPlayerSetSpeedMethod == null) return;
            float desired = 1f;
            if (rule.SpeedMode != CharacterAnimSpeedMode.WallClock)
            {
                float ts = GetTimeScaleSafe();
                if (ts >= 0f && !float.IsNaN(ts) && !float.IsInfinity(ts))
                    desired = ts;
                if (rule.MaxSpeedMultiplier.HasValue && rule.MaxSpeedMultiplier.Value > 0f && desired > rule.MaxSpeedMultiplier.Value)
                    desired = rule.MaxSpeedMultiplier.Value;
            }
            if (Math.Abs(desired - _appliedVideoSpeed) < 0.01f) return;
            try
            {
                _criPlayerSetSpeedMethod.Invoke(_videoPlayer, new object[] { desired });
                _appliedVideoSpeed = desired;
            }
            catch { }
        }

        private void ApplyPlatformVisibility(BattlePlatform platform, bool hidePlatform, bool hideBlurBg)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(platform) || CurrentPlatformField == null) return;
            try
            {
                var currentPlatform = CurrentPlatformField.GetValue(platform) as GameObject;
                if (!SpriteSequenceLoader.IsUnityObjectAlive(currentPlatform)) return;

                _renderersScratch.Clear();
                GetChildRenderersSafe(currentPlatform, _renderersScratch);
                for (int i = 0; i < _renderersScratch.Count; i++)
                {
                    var r = _renderersScratch[i];
                    if (!SpriteSequenceLoader.IsUnityObjectAlive(r)) continue;
                    string name = GetUnityNameSafe(GetGameObjectSafe(r));
                    bool isBlurBg = string.Equals(name, "blur_bg", StringComparison.OrdinalIgnoreCase);

                    if ((isBlurBg && !hideBlurBg) || (!isBlurBg && !hidePlatform))
                        continue;

                    int id = GetInstanceIdSafe(r);
                    if (id == 0) continue;
                    if (!_hiddenRenderers.ContainsKey(id))
                        _hiddenRenderers[id] = new KeyValuePair<Renderer, bool>(r, GetRendererEnabledSafe(r));

                    if (GetRendererEnabledSafe(r))
                        SetRendererEnabledSafe(r, false);
                }
            }
            catch { }
        }

        private void RestoreHiddenRenderers()
        {
            foreach (var kv in _hiddenRenderers)
            {
                var r = kv.Value.Key;
                if (SpriteSequenceLoader.IsUnityObjectAlive(r))
                    SetRendererEnabledSafe(r, kv.Value.Value);
            }
            _hiddenRenderers.Clear();
        }

        private void DeactivateStageAndRestore()
        {
            RestoreHiddenRenderers();
            DestroySpriteStage();
            DestroyVideoStage();
            _activeRule = null;
            _elapsedSec = 0.0;
            _appliedVideoSpeed = -1f;
        }

        private void DestroySpriteStage()
        {
            SpriteSequenceLoader.DestroyUnityObjectSafe(_bgSpriteGo);
            _bgSpriteGo = null;
            _bgSpriteRenderer = null;
        }

        private void DestroyVideoStage()
        {
            var ctrl = _videoController;
            _videoController = null;
            if (SpriteSequenceLoader.IsUnityObjectAlive(ctrl))
            {
                try { _criControllerStopMethod?.Invoke(ctrl, null); } catch { }
                try { _criControllerFinalizeMethod?.Invoke(ctrl, null); } catch { }
            }
            SpriteSequenceLoader.DestroyUnityObjectSafe(_videoQuadMaterial);
            _videoQuadMaterial = null;
            SpriteSequenceLoader.DestroyUnityObjectSafe(_videoQuadMesh);
            _videoQuadMesh = null;
            SpriteSequenceLoader.DestroyUnityObjectSafe(_videoQuadGo);
            _videoQuadGo = null;
            _videoQuadRenderer = null;
            SpriteSequenceLoader.DestroyUnityObjectSafe(_videoCtrlMaterial);
            _videoCtrlMaterial = null;
            SpriteSequenceLoader.DestroyUnityObjectSafe(_videoDecoderHost);
            _videoDecoderHost = null;
            _videoDecoderRenderer = null;
            _videoPlayer = null;
        }

        private void ReleaseGraphics()
        {
            Interlocked.Increment(ref _prefetchEpoch);
            for (int i = 0; i < _rules.Count; i++)
            {
                _rules[i].Loaded = false;
                _rules[i].LoadFailed = false;
                _rules[i].Sprites = null;
                _rules[i].PrefetchedBytes = null;
                _rules[i].PrefetchedState = null;
                _rules[i].NextUploadIndex = 0;
                _rules[i].LastUploadedIndex = -1;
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
            DeactivateStageAndRestore();
            ReleaseGraphics();
            _rules.Clear();
            _lastBattleContext = BattleRuntimeContext.Inactive;
        }

        private Material GetReadyBridgeMaterial()
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(_videoController)) return null;
            if (_criControllerIsMaterialAvailableProp != null)
            {
                object avail = _criControllerIsMaterialAvailableProp.GetValue(_videoController, null);
                if (avail is bool b && !b) return null;
            }
            var mat = _criControllerMaterialProp?.GetValue(_videoController, null) as Material;
            if (!SpriteSequenceLoader.IsUnityObjectAlive(mat) && SpriteSequenceLoader.IsUnityObjectAlive(_videoDecoderRenderer))
                mat = GetRendererSharedMaterialSafe(_videoDecoderRenderer);
            return SpriteSequenceLoader.IsUnityObjectAlive(mat) ? mat : null;
        }

        private static void EnsureCriReflection()
        {
            if (_criResolved) return;
            _criResolved = true;
            try
            {
                _criFileControllerType = RuntimeAssemblyService.FindType("CriWare.CriManaMovieController");
                Type matBase = RuntimeAssemblyService.FindType("CriWare.CriManaMovieMaterialBase");
                Type ctrlBase = _criFileControllerType ?? matBase;
                _criControllerPlayerProp = ctrlBase?.GetProperty("player", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("player");
                _criControllerMaterialProp = ctrlBase?.GetProperty("material", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("material");
                _criControllerIsMaterialAvailableProp = ctrlBase?.GetProperty("isMaterialAvailable", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("isMaterialAvailable");
                _criControllerStopMethod = ctrlBase?.GetMethod("Stop", Type.EmptyTypes) ?? matBase?.GetMethod("Stop", Type.EmptyTypes);
                _criControllerFinalizeMethod = ctrlBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes) ?? matBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes);
                _criMovieMaterialField = typeof(UI.CriMovieManager).GetField("CriMaterial", BindingFlags.Public | BindingFlags.Static);

                Type playerType = RuntimeAssemblyService.FindType("CriWare.CriMana.Player");
                if (playerType != null)
                {
                    _criPlayerStatusProp = playerType.GetProperty("status", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerMovieInfoProp = playerType.GetProperty("movieInfo", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerSetSpeedMethod = playerType.GetMethod("SetSpeed", new[] { typeof(float) });
                    Type infoType = _criPlayerMovieInfoProp?.PropertyType;
                    if (infoType != null)
                    {
                        _movieInfoDispWidthField = infoType.GetField("dispWidth", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispHeightField = infoType.GetField("dispHeight", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispWidthProp = infoType.GetProperty("dispWidth", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispHeightProp = infoType.GetProperty("dispHeight", BindingFlags.Public | BindingFlags.Instance);
                    }
                }
            }
            catch { }
        }

        private static int ReadPlayerStatus(object player)
        {
            if (player == null || _criPlayerStatusProp == null) return 0;
            try
            {
                object val = _criPlayerStatusProp.GetValue(player, null);
                return val != null ? Convert.ToInt32(val) : 0;
            }
            catch { return 0; }
        }

        private static float ReadVideoAspect(object player)
        {
            if (player == null || _criPlayerMovieInfoProp == null) return 16f / 9f;
            try
            {
                object info = _criPlayerMovieInfoProp.GetValue(player, null);
                if (info == null) return 16f / 9f;
                object wObj = _movieInfoDispWidthField != null ? _movieInfoDispWidthField.GetValue(info) : _movieInfoDispWidthProp?.GetValue(info, null);
                object hObj = _movieInfoDispHeightField != null ? _movieInfoDispHeightField.GetValue(info) : _movieInfoDispHeightProp?.GetValue(info, null);
                if (wObj != null && hObj != null)
                {
                    float w = Convert.ToSingle(wObj);
                    float h = Convert.ToSingle(hObj);
                    if (w > 0f && h > 0f) return w / h;
                }
            }
            catch { }
            return 16f / 9f;
        }

        private static void SetMemberValue(object instance, string name, object value)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            for (Type t = instance.GetType(); t != null; t = t.BaseType)
            {
                var prop = t.GetProperty(name, flags | BindingFlags.DeclaredOnly);
                if (prop != null && prop.CanWrite)
                {
                    object conv = prop.PropertyType.IsEnum ? Enum.ToObject(prop.PropertyType, value) : value;
                    prop.SetValue(instance, conv, null);
                    return;
                }
                var field = t.GetField(name, flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    object conv = field.FieldType.IsEnum ? Enum.ToObject(field.FieldType, value) : value;
                    field.SetValue(instance, conv);
                    return;
                }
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

        private static void SetSpriteSafe(SpriteRenderer sr, Sprite sp, int sortingOrder)
        {
            try { SetSpriteRaw(sr, sp, sortingOrder); }
            catch { }
        }

        private static int ResolveStageLayerSafe(Camera cam)
        {
            try { return ResolveStageLayerRaw(cam); }
            catch { return DefaultStageLayer; }
        }

        private static void SetGameObjectLayerSafe(GameObject go, int layer)
        {
            if (!SpriteSequenceLoader.IsUnityObjectAlive(go)) return;
            try { SetGameObjectLayerRaw(go, layer); }
            catch { }
        }

        private static void FitSpriteCoverCameraSafe(GameObject go, Camera cam, Sprite sp, float depthOffset)
        {
            try { FitSpriteCoverCameraRaw(go, cam, sp, depthOffset); }
            catch { }
        }

        private static void FitQuadCoverCameraSafe(GameObject go, Camera cam, float aspect, float depthOffset)
        {
            try { FitQuadCoverCameraRaw(go, cam, aspect, depthOffset); }
            catch { }
        }

        private static void GetChildRenderersSafe(GameObject root, List<Renderer> output)
        {
            try { GetChildRenderersRaw(root, output); }
            catch { }
        }

        private static GameObject GetGameObjectSafe(Component c)
        {
            try { return GetGameObjectRaw(c); }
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

        private static Material CreateMaterialCopySafe(Material src)
        {
            try { return CreateMaterialCopyRaw(src); }
            catch { return null; }
        }

        private static Shader GetMaterialShaderSafe(Material m)
        {
            try { return GetMaterialShaderRaw(m); }
            catch { return null; }
        }

        private static void CopyMatchingPropertiesSafe(Material dst, Material src)
        {
            try { CopyMatchingPropertiesRaw(dst, src); }
            catch { }
        }

        private static Material GetRendererSharedMaterialSafe(Renderer r)
        {
            try { return GetRendererSharedMaterialRaw(r); }
            catch { return null; }
        }

        private static void SetRendererSharedMaterialSafe(Renderer r, Material m)
        {
            try { SetRendererSharedMaterialRaw(r, m); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetUnityTimeRaw() => Time.time;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float GetTimeScaleRaw() => Time.timeScale;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ResolveStageLayerRaw(Camera cam) =>
            BattleStageLogic.ResolveLayerFromMask(cam.cullingMask, DefaultStageLayer);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetGameObjectLayerRaw(GameObject go, int layer)
        {
            if (go.layer != layer) go.layer = layer;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject CreateStageObjectRaw(string name, int layer)
        {
            var go = new GameObject(name);
            go.layer = layer;
            UnityEngine.Object.DontDestroyOnLoad(go);
            return go;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite CreateCenteredSpriteRaw(Texture2D tex, float ppu) =>
            Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu, 0, SpriteMeshType.FullRect);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer AddSpriteRendererRaw(GameObject go) => go.AddComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MeshFilter AddMeshFilterRaw(GameObject go) => go.AddComponent<MeshFilter>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MeshRenderer AddMeshRendererRaw(GameObject go) => go.AddComponent<MeshRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Component AddComponentRaw(GameObject go, Type t) => go.AddComponent(t);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetMeshRaw(MeshFilter mf, Mesh m) => mf.sharedMesh = m;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererSortingOrderRaw(Renderer r, int order) => r.sortingOrder = order;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Mesh CreateUnitQuadMeshRaw()
        {
            var mesh = new Mesh { name = "CesiumBattleStageQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSpriteRaw(SpriteRenderer sr, Sprite sp, int sortingOrder)
        {
            sr.sprite = sp;
            sr.sortingOrder = sortingOrder;
            sr.enabled = true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FitSpriteCoverCameraRaw(GameObject go, Camera cam, Sprite sp, float depthOffset)
        {
            Vector3 boundsSize = sp.bounds.size;
            if (boundsSize.x <= 0.001f || boundsSize.y <= 0.001f) return;
            float dist = cam.farClipPlane > 1f ? Mathf.Min(depthOffset, cam.farClipPlane - 1f) : depthOffset;
            if (dist < 0.1f) dist = 0.1f;
            BattleStageLogic.ComputeCameraViewportSize(
                cam.orthographic,
                cam.orthographicSize,
                cam.fieldOfView,
                dist,
                cam.aspect,
                out float camW,
                out float camH);
            float aspect = boundsSize.x / boundsSize.y;
            SkillVideoFit.CoverAspect(camW, camH, aspect, out float worldW, out float worldH);
            Vector3 camPos = cam.transform.position;
            go.transform.position = new Vector3(camPos.x, camPos.y, camPos.z + dist);
            go.transform.localScale = new Vector3(worldW / boundsSize.x, worldH / boundsSize.y, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void FitQuadCoverCameraRaw(GameObject go, Camera cam, float aspect, float depthOffset)
        {
            float dist = cam.farClipPlane > 1f ? Mathf.Min(depthOffset, cam.farClipPlane - 1f) : depthOffset;
            if (dist < 0.1f) dist = 0.1f;
            BattleStageLogic.ComputeCameraViewportSize(
                cam.orthographic,
                cam.orthographicSize,
                cam.fieldOfView,
                dist,
                cam.aspect,
                out float camW,
                out float camH);
            SkillVideoFit.CoverAspect(camW, camH, aspect, out float worldW, out float worldH);
            Vector3 camPos = cam.transform.position;
            go.transform.position = new Vector3(camPos.x, camPos.y, camPos.z + dist);
            go.transform.localScale = new Vector3(worldW, worldH, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetChildRenderersRaw(GameObject root, List<Renderer> output)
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
        private static GameObject GetGameObjectRaw(Component c) => c.gameObject;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetUnityNameRaw(UnityEngine.Object obj) => obj.name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int GetInstanceIdRaw(UnityEngine.Object obj) => obj.GetInstanceID();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GetRendererEnabledRaw(Renderer r) => r.enabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererEnabledRaw(Renderer r, bool enabled) => r.enabled = enabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Material CreateMaterialCopyRaw(Material src) => new Material(src);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Shader GetMaterialShaderRaw(Material m) => m.shader;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CopyMatchingPropertiesRaw(Material dst, Material src) => dst.CopyMatchingPropertiesFromMaterial(src);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Material GetRendererSharedMaterialRaw(Renderer r) => r.sharedMaterial;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererSharedMaterialRaw(Renderer r, Material m) => r.sharedMaterial = m;
    }
}
