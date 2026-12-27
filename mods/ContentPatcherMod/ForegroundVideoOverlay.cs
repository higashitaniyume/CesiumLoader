using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责 Video:VFight_* 开启 Foreground: true 时的 FairyGUI 顶层独立全屏播放。
    ///
    /// 设计要点：
    /// 1) 使用独立 DontDestroyOnLoad 的 CriManaMovieController 解码 + GRoot.inst 顶层非交互 GGraph 呈现，
    ///    完全脱离 PlayBGVideoBehaviour.OnBehaviourPause / SyncWithTimeline / BattleEffect.DestroyBattleElement，
    ///    确保自定义 .usm 从第 0 帧完整播到自然结束（status == PlayEnd），绝不被较短的原版 Timeline 截断；
    /// 2) 渲染在 FairyGUI StageCamera 上（高于 PKMainCamera 3D 小人与粒子特效），支持双流透明 .usm 与自定义 SortingOrder；
    /// 3) 仅在解码桥 isMaterialAvailable 就绪且进入 Playing 态后显示 GGraph，支持首尾缩放淡入淡出（默认 50ms / 100ms，真实墙钟计时）；
    /// 4) 进入淡出尾声或播放结束时触发 OnVideoCompleted(videoKey) 回调，供 CharacterAnimApplier 立即衔接收刀等收尾动作；
    /// 5) 切场、再次触发或卸载时立即释放所有自建 GameObject / Material / GGraph，零泄漏。
    /// </summary>
    internal sealed class ForegroundVideoOverlay : IDisposable
    {
        public const int DefaultSortingOrder = 1000;
        private const long MaxPendingStartTicks = TimeSpan.TicksPerSecond * 6;
        private const long MaxPlaybackDurationTicks = TimeSpan.TicksPerSecond * 60;
        private const float DefaultVideoAspect = 16f / 9f;

        private static bool _criResolved;
        private static Type _criControllerForGGraphType;
        private static Type _criFileControllerType;
        private static PropertyInfo _criControllerPlayerProp;
        private static PropertyInfo _criControllerMaterialProp;
        private static PropertyInfo _criControllerIsMaterialAvailableProp;
        private static MethodInfo _criControllerStopMethod;
        private static MethodInfo _criControllerFinalizeMethod;
        private static FieldInfo _criMovieMaterialField;
        private static PropertyInfo _criPlayerStatusProp;
        private static PropertyInfo _criPlayerMovieInfoProp;
        private static PropertyInfo _criPlayerFrameInfoProp;
        private static MethodInfo _criPlayerSetSpeedMethod;
        private static FieldInfo _movieInfoDispWidthField;
        private static FieldInfo _movieInfoDispHeightField;
        private static PropertyInfo _movieInfoDispWidthProp;
        private static PropertyInfo _movieInfoDispHeightProp;
        private static FieldInfo _movieInfoTotalFramesField;
        private static PropertyInfo _movieInfoTotalFramesProp;
        private static FieldInfo _movieInfoFrameRateNField;
        private static PropertyInfo _movieInfoFrameRateNProp;
        private static FieldInfo _movieInfoFrameRateDField;
        private static PropertyInfo _movieInfoFrameRateDProp;
        private static FieldInfo _frameInfoFrameNoField;
        private static PropertyInfo _frameInfoFrameNoProp;

        private readonly ModLogger _log;

        private GameObject _decoderHost;
        private MeshRenderer _decoderRenderer;
        private Component _controller;
        private Material _controllerOwnedMaterial;
        private object _cachedPlayer;

        private GGraph _graph;
        private Material _graphOwnedMaterial;
        private string _activeVideoKey = "";
        private bool _respectBattleSpeed;
        private int _fadeInMs;
        private int _fadeOutMs;
        private float _fadeInScale;
        private float _fadeOutScale;
        private float _appliedSpeed = -1f;
        private bool _sawPlaying;
        private bool _isActive;
        private bool _inFadeOut;
        private bool _notifiedCompleted;
        private long _startedUtcTicks;
        private long _firstVisibleUtcTicks;
        private long _fadeOutStartUtcTicks;
        private float _lastRootW;
        private float _lastRootH;
        private float _lastAspect;

        public Action<string> OnVideoCompleted;

        public bool IsActive => _isActive;
        public string ActiveVideoKey => _activeVideoKey;

        public ForegroundVideoOverlay(ModLogger log)
        {
            _log = log;
        }

        public bool Play(
            string videoKey,
            string usmPath,
            int sortingOrder,
            bool respectBattleSpeed,
            int fadeInMs = ForegroundVideoTransition.DefaultFadeInMs,
            int fadeOutMs = ForegroundVideoTransition.DefaultFadeOutMs,
            float fadeInScale = ForegroundVideoTransition.DefaultFadeInScale,
            float fadeOutScale = ForegroundVideoTransition.DefaultFadeOutScale)
        {
            StopAndCleanup();
            if (string.IsNullOrEmpty(usmPath)) return false;

            EnsureCriReflection();
            if (_criFileControllerType == null)
            {
                _log?.Warn("ForegroundVideoOverlay: 未找到 CriWare.CriManaMovieController 类型，回退普通播放");
                return false;
            }

            try
            {
                var root = GRoot.inst;
                if (root == null) return false;

                var host = CreateDecoderHostRaw("CesiumFgVideo_" + System.IO.Path.GetFileNameWithoutExtension(usmPath));
                var renderer = AddMeshRendererRaw(host);
                SetRendererEnabledRaw(renderer, false);

                var controller = AddComponentRaw(host, _criFileControllerType);
                if (controller == null)
                {
                    DestroyUnityObjectSafe(host);
                    return false;
                }

                var criMat = _criMovieMaterialField?.GetValue(null) as Material;
                Material ctrlMat = criMat != null ? CreateMaterialCopySafe(criMat) : null;
                if (ctrlMat != null)
                {
                    _criControllerMaterialProp?.SetValue(controller, ctrlMat, null);
                    SetRendererSharedMaterialRaw(renderer, ctrlMat);
                }

                SetMemberValue(controller, "target", renderer);
                SetMemberValue(controller, "useOriginalMaterial", false);
                SetMemberValue(controller, "uiRenderMode", true);
                SetMemberValue(controller, "playOnStart", true);
                SetMemberValue(controller, "loop", false);
                SetMemberValue(controller, "renderMode", 0); // RenderMode.Always
                SetMemberValue(controller, "maxFrameDrop", 2); // MaxFrameDrop.Two
                SetMemberValue(controller, "moviePath", usmPath);

                float rw = root.width > 1f ? root.width : 1920f;
                float rh = root.height > 1f ? root.height : 1080f;

                int clampedInMs = fadeInMs < 0 ? 0 : fadeInMs;
                int clampedOutMs = fadeOutMs < 0 ? 0 : fadeOutMs;
                float clampedInScale = fadeInScale > 0.1f && !float.IsNaN(fadeInScale) ? fadeInScale : 1f;
                float clampedOutScale = fadeOutScale > 0.1f && !float.IsNaN(fadeOutScale) ? fadeOutScale : 1f;

                var graph = new GGraph
                {
                    touchable = false,
                    visible = false,
                    sortingOrder = sortingOrder
                };
                graph.DrawRect(rw, rh, 0, Color.clear, Color.white);
                graph.color = Color.white;
                graph.SetPivot(0.5f, 0.5f, false);
                graph.alpha = clampedInMs > 0 ? 0f : 1f;
                float initScale = clampedInMs > 0 ? clampedInScale : 1f;
                graph.SetScale(initScale, initScale);
                root.AddChild(graph);

                _decoderHost = host;
                _decoderRenderer = renderer;
                _controller = controller;
                _controllerOwnedMaterial = ctrlMat;
                _cachedPlayer = null;
                _graph = graph;
                _graphOwnedMaterial = null;
                _activeVideoKey = videoKey ?? "";
                _respectBattleSpeed = respectBattleSpeed;
                _fadeInMs = clampedInMs;
                _fadeOutMs = clampedOutMs;
                _fadeInScale = clampedInScale;
                _fadeOutScale = clampedOutScale;
                _appliedSpeed = -1f;
                _sawPlaying = false;
                _isActive = true;
                _inFadeOut = false;
                _notifiedCompleted = false;
                _startedUtcTicks = DateTime.UtcNow.Ticks;
                _firstVisibleUtcTicks = 0;
                _fadeOutStartUtcTicks = 0;
                _lastRootW = 0f;
                _lastRootH = 0f;
                _lastAspect = 0f;

                SuppressEmptyVanillaFightShowGraph();
                return true;
            }
            catch (Exception ex)
            {
                _log?.Warn($"ForegroundVideoOverlay 启动失败 ({usmPath}): {ex.Message}");
                StopAndCleanup();
                return false;
            }
        }

        public void Update()
        {
            if (!_isActive) return;

            try
            {
                var root = GRoot.inst;
                if (root == null || _graph == null || _graph.isDisposed || !IsUnityObjectAlive(_decoderHost) || !IsUnityObjectAlive(_controller))
                {
                    StopAndCleanup();
                    return;
                }

                long nowTicks = DateTime.UtcNow.Ticks;
                long elapsedTicks = nowTicks - _startedUtcTicks;
                if (elapsedTicks > MaxPlaybackDurationTicks)
                {
                    NotifyCompletedOnce();
                    StopAndCleanup();
                    return;
                }

                SuppressEmptyVanillaFightShowGraph();

                if (_cachedPlayer == null)
                    _cachedPlayer = _criControllerPlayerProp?.GetValue(_controller, null);

                int status = ReadPlayerStatus(_cachedPlayer);

                if (_inFadeOut)
                {
                    if (status == 5)
                    {
                        Material liveMat = GetReadyBridgeMaterial();
                        if (liveMat != null && IsUnityObjectAlive(_graphOwnedMaterial))
                            CopyMatchingPropertiesSafe(_graphOwnedMaterial, liveMat);
                    }

                    double fadeOutElapsedMs = (nowTicks - _fadeOutStartUtcTicks) / (double)TimeSpan.TicksPerMillisecond;
                    bool done = ForegroundVideoTransition.ComputeFadeOut(
                        fadeOutElapsedMs,
                        _fadeOutMs,
                        _fadeOutScale,
                        out float fadeAlpha,
                        out float fadeScale);
                    _graph.alpha = fadeAlpha;
                    _graph.SetScale(fadeScale, fadeScale);

                    if (done)
                        StopAndCleanup();
                    return;
                }

                if (status == 6) // PlayEnd
                {
                    NotifyCompletedOnce();
                    if (_fadeOutMs > 0 && _firstVisibleUtcTicks > 0 && IsUnityObjectAlive(_graphOwnedMaterial))
                    {
                        _inFadeOut = true;
                        _fadeOutStartUtcTicks = nowTicks;
                        return;
                    }
                    StopAndCleanup();
                    return;
                }

                if (status == 7) // Error
                {
                    if (_sawPlaying) NotifyCompletedOnce();
                    StopAndCleanup();
                    return;
                }

                if (_sawPlaying && (status == 0 || status == 8)) // Stop / StopProcessing
                {
                    NotifyCompletedOnce();
                    StopAndCleanup();
                    return;
                }

                if (!_sawPlaying && elapsedTicks > MaxPendingStartTicks)
                {
                    StopAndCleanup();
                    return;
                }

                if (status == 5) // Playing
                {
                    _sawPlaying = true;
                    SyncSpeed();

                    Material bridgeMat = GetReadyBridgeMaterial();
                    if (bridgeMat == null) return;

                    var graphics = _graph.shape?.graphics;
                    var meshRenderer = graphics?.meshRenderer;
                    if (graphics == null || meshRenderer == null)
                    {
                        StopAndCleanup();
                        return;
                    }

                    if (!IsUnityObjectAlive(_graphOwnedMaterial) || GetMaterialShaderSafe(_graphOwnedMaterial) != GetMaterialShaderSafe(bridgeMat))
                    {
                        DestroyUnityObjectSafe(_graphOwnedMaterial);
                        _graphOwnedMaterial = CreateMaterialCopySafe(bridgeMat);
                        if (_graphOwnedMaterial == null) return;
                        graphics.material = _graphOwnedMaterial;
                    }
                    else
                    {
                        CopyMatchingPropertiesSafe(_graphOwnedMaterial, bridgeMat);
                    }

                    UpdateGraphCoverLayout(root);
                    SetRendererEnabledSafe(meshRenderer, true);

                    if (_firstVisibleUtcTicks == 0)
                        _firstVisibleUtcTicks = nowTicks;

                    double visibleMs = (nowTicks - _firstVisibleUtcTicks) / (double)TimeSpan.TicksPerMillisecond;
                    ForegroundVideoTransition.ComputeFadeIn(visibleMs, _fadeInMs, _fadeInScale, out float inAlpha, out float inScale);
                    _graph.alpha = inAlpha;
                    _graph.SetScale(inScale, inScale);

                    if (!_graph.visible)
                        _graph.visible = true;

                    // 剩余时长落入 FadeOutMs 窗口时提前启动平滑淡出并触发收刀动作，避免硬切
                    if (_fadeOutMs > 0 && visibleMs >= _fadeInMs)
                    {
                        float effSpeed = _appliedSpeed > 0.05f ? _appliedSpeed : 1f;
                        double remainingMs = ReadRemainingMs(_cachedPlayer, effSpeed);
                        if (remainingMs >= 0.0 && remainingMs <= _fadeOutMs)
                        {
                            _inFadeOut = true;
                            _fadeOutStartUtcTicks = nowTicks;
                            NotifyCompletedOnce();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log?.Warn("ForegroundVideoOverlay 更新异常: " + ex.Message);
                StopAndCleanup();
            }
        }

        private void NotifyCompletedOnce()
        {
            if (_notifiedCompleted) return;
            _notifiedCompleted = true;
            string key = _activeVideoKey;
            try { OnVideoCompleted?.Invoke(key); }
            catch { }
        }

        public void StopAndCleanup()
        {
            _isActive = false;
            _sawPlaying = false;
            _inFadeOut = false;
            _notifiedCompleted = false;
            _activeVideoKey = "";
            _cachedPlayer = null;
            _appliedSpeed = -1f;
            _firstVisibleUtcTicks = 0;
            _fadeOutStartUtcTicks = 0;
            _lastRootW = 0f;
            _lastRootH = 0f;
            _lastAspect = 0f;

            var graph = _graph;
            _graph = null;
            if (graph != null && !graph.isDisposed)
            {
                try
                {
                    if (graph.shape?.graphics != null)
                        graph.shape.graphics.material = null;
                    graph.RemoveFromParent();
                    graph.Dispose();
                }
                catch { }
            }

            DestroyUnityObjectSafe(_graphOwnedMaterial);
            _graphOwnedMaterial = null;

            var ctrl = _controller;
            _controller = null;
            if (IsUnityObjectAlive(ctrl))
            {
                try { _criControllerStopMethod?.Invoke(ctrl, null); } catch { }
                try { _criControllerFinalizeMethod?.Invoke(ctrl, null); } catch { }
            }

            DestroyUnityObjectSafe(_controllerOwnedMaterial);
            _controllerOwnedMaterial = null;

            DestroyUnityObjectSafe(_decoderHost);
            _decoderHost = null;
            _decoderRenderer = null;
        }

        public void Dispose()
        {
            StopAndCleanup();
        }

        private void SyncSpeed()
        {
            if (_cachedPlayer == null || _criPlayerSetSpeedMethod == null) return;
            float desired = 1f;
            if (_respectBattleSpeed)
            {
                try
                {
                    float roleSpeed = BattleConfig.RoleAnimatorSpeed;
                    if (roleSpeed > 0.05f && !float.IsNaN(roleSpeed) && !float.IsInfinity(roleSpeed))
                        desired = roleSpeed;
                }
                catch { }
            }

            if (Math.Abs(desired - _appliedSpeed) < 0.01f) return;
            try
            {
                _criPlayerSetSpeedMethod.Invoke(_cachedPlayer, new object[] { desired });
                _appliedSpeed = desired;
            }
            catch { }
        }

        private void UpdateGraphCoverLayout(GRoot root)
        {
            float rw = root.width;
            float rh = root.height;
            if (rw <= 0f || rh <= 0f) return;

            float aspect = ReadVideoAspect(_cachedPlayer);
            if (Math.Abs(rw - _lastRootW) < 0.5f
                && Math.Abs(rh - _lastRootH) < 0.5f
                && Math.Abs(aspect - _lastAspect) < 0.002f)
            {
                return;
            }

            SkillVideoFit.CoverAspect(rw, rh, aspect, out float w, out float h);
            if (w <= 0f || h <= 0f) return;

            _graph.SetSize(w, h, true);
            _graph.SetXY((rw - w) * 0.5f, (rh - h) * 0.5f);
            _lastRootW = rw;
            _lastRootH = rh;
            _lastAspect = aspect;
        }

        private Material GetReadyBridgeMaterial()
        {
            if (!IsUnityObjectAlive(_controller)) return null;
            if (_criControllerIsMaterialAvailableProp != null)
            {
                object avail = _criControllerIsMaterialAvailableProp.GetValue(_controller, null);
                if (avail is bool b && !b) return null;
            }
            var mat = _criControllerMaterialProp?.GetValue(_controller, null) as Material;
            if (mat == null && IsUnityObjectAlive(_decoderRenderer))
                mat = GetRendererSharedMaterialSafe(_decoderRenderer);
            return IsUnityObjectAlive(mat) ? mat : null;
        }

        private static void SuppressEmptyVanillaFightShowGraph()
        {
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
                var fightWin = SimpleSingletonProvider<UIManager>.inst?.Fight;
                if (fightWin == null || !fightWin.isShowing) return;
                if (!(fightWin.contentPane is UIFightWindow uiFight)) return;
                var loader = uiFight.loader_FightShow;
                if (loader == null || loader.isDisposed || !loader.visible) return;
                var go = loader.shape?.gameObject;
                if (!IsUnityObjectAlive(go)) return;
                EnsureCriReflection();
                var ctrl = GetComponentByTypeSafe(go, _criControllerForGGraphType);
                if (!IsUnityObjectAlive(ctrl)) return;
                object player = _criControllerPlayerProp?.GetValue(ctrl, null);
                if (ReadPlayerStatus(player) == 0)
                    loader.visible = false;
            }
            catch { }
        }

        // =====================================================================
        // CRIWARE 反射辅助（全量缓存，零热路径查找）
        // =====================================================================

        private static void EnsureCriReflection()
        {
            if (_criResolved) return;
            _criResolved = true;
            try
            {
                _criControllerForGGraphType = typeof(CriManaMovieControllerForGGraph);
                _criFileControllerType = RuntimeAssemblyService.FindType("CriWare.CriManaMovieController");
                Type matBase = RuntimeAssemblyService.FindType("CriWare.CriManaMovieMaterialBase");
                Type ctrlBase = _criFileControllerType ?? matBase;
                _criControllerPlayerProp = ctrlBase?.GetProperty("player", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("player");
                _criControllerMaterialProp = ctrlBase?.GetProperty("material", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("material");
                _criControllerIsMaterialAvailableProp = ctrlBase?.GetProperty("isMaterialAvailable", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("isMaterialAvailable");
                _criControllerStopMethod = ctrlBase?.GetMethod("Stop", Type.EmptyTypes)
                    ?? matBase?.GetMethod("Stop", Type.EmptyTypes);
                _criControllerFinalizeMethod = ctrlBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes)
                    ?? matBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes);
                _criMovieMaterialField = typeof(CriMovieManager).GetField("CriMaterial", BindingFlags.Public | BindingFlags.Static);

                Type playerType = RuntimeAssemblyService.FindType("CriWare.CriMana.Player");
                if (playerType != null)
                {
                    _criPlayerStatusProp = playerType.GetProperty("status", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerMovieInfoProp = playerType.GetProperty("movieInfo", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerFrameInfoProp = playerType.GetProperty("frameInfo", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerSetSpeedMethod = playerType.GetMethod("SetSpeed", new[] { typeof(float) });

                    Type infoType = _criPlayerMovieInfoProp?.PropertyType;
                    if (infoType != null)
                    {
                        _movieInfoDispWidthField = infoType.GetField("dispWidth", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispHeightField = infoType.GetField("dispHeight", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispWidthProp = infoType.GetProperty("dispWidth", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoDispHeightProp = infoType.GetProperty("dispHeight", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoTotalFramesField = infoType.GetField("totalFrames", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoTotalFramesProp = infoType.GetProperty("totalFrames", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoFrameRateNField = infoType.GetField("framerateN", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoFrameRateNProp = infoType.GetProperty("framerateN", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoFrameRateDField = infoType.GetField("framerateD", BindingFlags.Public | BindingFlags.Instance);
                        _movieInfoFrameRateDProp = infoType.GetProperty("framerateD", BindingFlags.Public | BindingFlags.Instance);
                    }

                    Type frameInfoType = _criPlayerFrameInfoProp?.PropertyType;
                    if (frameInfoType != null)
                    {
                        _frameInfoFrameNoField = frameInfoType.GetField("frameNo", BindingFlags.Public | BindingFlags.Instance);
                        _frameInfoFrameNoProp = frameInfoType.GetProperty("frameNo", BindingFlags.Public | BindingFlags.Instance);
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

        private static double ReadRemainingMs(object player, float speed)
        {
            if (player == null || _criPlayerMovieInfoProp == null || _criPlayerFrameInfoProp == null) return -1.0;
            try
            {
                object info = _criPlayerMovieInfoProp.GetValue(player, null);
                object frameInfo = _criPlayerFrameInfoProp.GetValue(player, null);
                if (info == null || frameInfo == null) return -1.0;

                object totalObj = _movieInfoTotalFramesField != null ? _movieInfoTotalFramesField.GetValue(info) : _movieInfoTotalFramesProp?.GetValue(info, null);
                object fnObj = _movieInfoFrameRateNField != null ? _movieInfoFrameRateNField.GetValue(info) : _movieInfoFrameRateNProp?.GetValue(info, null);
                object fdObj = _movieInfoFrameRateDField != null ? _movieInfoFrameRateDField.GetValue(info) : _movieInfoFrameRateDProp?.GetValue(info, null);
                object curObj = _frameInfoFrameNoField != null ? _frameInfoFrameNoField.GetValue(frameInfo) : _frameInfoFrameNoProp?.GetValue(frameInfo, null);
                if (totalObj == null || fnObj == null || fdObj == null || curObj == null) return -1.0;

                uint totalFrames = Convert.ToUInt32(totalObj);
                uint fn = Convert.ToUInt32(fnObj);
                uint fd = Convert.ToUInt32(fdObj);
                int frameNo = Convert.ToInt32(curObj);
                return ForegroundVideoTransition.EstimateRemainingMs(frameNo, totalFrames, fn, fd, speed);
            }
            catch { return -1.0; }
        }

        private static float ReadVideoAspect(object player)
        {
            if (player == null || _criPlayerMovieInfoProp == null) return DefaultVideoAspect;
            try
            {
                object info = _criPlayerMovieInfoProp.GetValue(player, null);
                if (info == null) return DefaultVideoAspect;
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
            return DefaultVideoAspect;
        }

        private static void SetMemberValue(object instance, string name, object value)
        {
            if (instance == null) return;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            for (Type t = instance.GetType(); t != null; t = t.BaseType)
            {
                var prop = t.GetProperty(name, flags | BindingFlags.DeclaredOnly);
                if (prop != null && prop.CanWrite)
                {
                    object converted = ConvertMemberValue(prop.PropertyType, value);
                    prop.SetValue(instance, converted, null);
                    return;
                }
                var field = t.GetField(name, flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    object converted = ConvertMemberValue(field.FieldType, value);
                    field.SetValue(instance, converted);
                    return;
                }
            }
        }

        private static object ConvertMemberValue(Type targetType, object value)
        {
            if (value == null) return null;
            if (targetType.IsInstanceOfType(value)) return value;
            if (targetType.IsEnum) return Enum.ToObject(targetType, value);
            return value;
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

        private static void DestroyUnityObjectSafe(UnityEngine.Object obj)
        {
            if (!IsUnityObjectAlive(obj)) return;
            try { DestroyUnityObjectRaw(obj); }
            catch { }
        }

        private static Material CreateMaterialCopySafe(Material source)
        {
            if (!IsUnityObjectAlive(source)) return null;
            try { return CreateMaterialCopyRaw(source); }
            catch { return null; }
        }

        private static Shader GetMaterialShaderSafe(Material mat)
        {
            if (!IsUnityObjectAlive(mat)) return null;
            try { return GetMaterialShaderRaw(mat); }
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

        private static void SetRendererEnabledSafe(Renderer r, bool enabled)
        {
            try { SetRendererEnabledRaw(r, enabled); }
            catch { }
        }

        private static Component GetComponentByTypeSafe(GameObject go, Type componentType)
        {
            if (componentType == null) return null;
            try { return GetComponentByTypeRaw(go, componentType); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void DestroyUnityObjectRaw(UnityEngine.Object obj) => UnityEngine.Object.Destroy(obj);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject CreateDecoderHostRaw(string name)
        {
            var go = new GameObject(name);
            UnityEngine.Object.DontDestroyOnLoad(go);
            return go;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static MeshRenderer AddMeshRendererRaw(GameObject go) => go.AddComponent<MeshRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Component AddComponentRaw(GameObject go, Type type) => go.AddComponent(type);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Material CreateMaterialCopyRaw(Material src) => new Material(src);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Shader GetMaterialShaderRaw(Material mat) => mat.shader;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CopyMatchingPropertiesRaw(Material dst, Material src) => dst.CopyMatchingPropertiesFromMaterial(src);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererSharedMaterialRaw(Renderer r, Material mat) => r.sharedMaterial = mat;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Material GetRendererSharedMaterialRaw(Renderer r) => r.sharedMaterial;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetRendererEnabledRaw(Renderer r, bool enabled) => r.enabled = enabled;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Component GetComponentByTypeRaw(GameObject go, Type componentType) => go.GetComponent(componentType);
    }
}
