using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Runtime;
using Core.Scene;
using Core.Unit;
using FairyGUI;
using UI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 统一处理 Video 规则的 FullScreen: true 布局适配：
    /// 1) VSkill_* -> UISkillWindow.loader_Character（FairyGUI GGraph，16:9 Cover 铺满并离场还原）；
    /// 2) VFight_* 通道 1（PlayVideoBehaviour -> FightWindow.ShowFightVideo -> UIFightWindow.loader_FightShow）；
    /// 3) VFight_* 通道 2（PlayBGVideoBehaviour -> BattleFullScreenQuad 3D Quad，覆写 _fullScreen/scaleRatio 并居中到 PKMainCamera）；
    /// 4) VFight_* 通道 3（BattleCustomVideoQuad 3D Prefab Quad，按 PKMainCamera 正交视口 Cover 铺满并离场还原）。
    /// 不强改 3D Quad 的 SortingOrder，保持原版前景/背景层级关系。
    /// </summary>
    internal sealed class SkillVideoLayout
    {
        private const long PendingWindowTicks = TimeSpan.TicksPerMillisecond * 1000;

        // 静态反射缓存（绝不在每帧重复 GetField/GetProperty）
        private static readonly FieldInfo FullQuadControllerField =
            typeof(BattleFullScreenQuad).GetField("controller", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo FullQuadFlagField =
            typeof(BattleFullScreenQuad).GetField("_fullScreen", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo FullQuadScaleRatioField =
            typeof(BattleFullScreenQuad).GetField("scaleRatio", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo FullQuadCameraField =
            typeof(BattleFullScreenQuad).GetField("pkMainCamera", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly FieldInfo CustomQuadControllerField =
            typeof(BattleCustomVideoQuad).GetField("controller", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo CustomQuadCameraField =
            typeof(BattleCustomVideoQuad).GetField("_pkMainCamera", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        private static bool _criReflectionResolved;
        private static Type _criControllerForGGraphType;
        private static PropertyInfo _criControllerPlayerProp;
        private static PropertyInfo _criControllerMaxFrameDropProp;
        private static PropertyInfo _criPlayerStatusProp;
        private static PropertyInfo _criPlayerMovieInfoProp;
        private static MethodInfo _criPlayerSetSpeedMethod;
        private static FieldInfo _movieInfoDispWidthField;
        private static FieldInfo _movieInfoDispHeightField;
        private static PropertyInfo _movieInfoDispWidthProp;
        private static PropertyInfo _movieInfoDispHeightProp;

        // FairyGUI (UISkillWindow.loader_Character / UIFightWindow.loader_FightShow) 状态
        private GGraph _graph;
        private bool _targetIsFight;
        private bool _applyFullscreen;
        private bool _lockSpeedToOne;
        private int? _maxFrameDropOverride;
        private object _lockedPlayer;
        private Component _lockedController;
        private bool _sawGraphVisible;
        private float _width, _height, _x, _y;
        private float _parentWidth, _parentHeight;
        private long _pendingUntilUtcTicks;

        // 3D BattleFullScreenQuad 状态
        private BattleFullScreenQuad _fullQuad;
        private object _fullQuadPlayer;
        private bool _fullQuadOrigFlag;
        private float _fullQuadOrigScaleRatio;
        private Vector3 _fullQuadOrigPos;
        private bool _fullQuadSawPlaying;

        // 3D BattleCustomVideoQuad 状态
        private BattleCustomVideoQuad _customQuad;
        private object _customQuadPlayer;
        private Vector3 _customQuadOrigLocalPos;
        private Vector3 _customQuadOrigLocalScale;
        private bool _customQuadSawPlaying;

        internal void Begin(bool fullscreen)
        {
            Begin(fullscreen, isFight: false, criPlayer: null, lockSpeedToOne: false, maxFrameDrop: null);
        }

        internal void Begin(bool fullscreen, bool isFight, object criPlayer)
        {
            Begin(fullscreen, isFight, criPlayer, lockSpeedToOne: false, maxFrameDrop: null);
        }

        internal void Begin(bool fullscreen, bool isFight, object criPlayer, bool lockSpeedToOne, int? maxFrameDrop)
        {
            Reset();
            if (!fullscreen && !lockSpeedToOne && !maxFrameDrop.HasValue) return;

            _lockSpeedToOne = lockSpeedToOne;
            _maxFrameDropOverride = maxFrameDrop;
            _lockedPlayer = criPlayer;

            if (isFight && criPlayer != null && fullscreen && TryAttachBattleQuad(criPlayer))
                return;

            _applyFullscreen = fullscreen;
            _targetIsFight = isFight;
            _sawGraphVisible = false;
            _pendingUntilUtcTicks = DateTime.UtcNow.Ticks + PendingWindowTicks;
        }

        internal void Reset()
        {
            _pendingUntilUtcTicks = 0;
            _sawGraphVisible = false;
            ResetFairyGraph();
            ResetFullQuad();
            ResetCustomQuad();
            _applyFullscreen = false;
            _lockSpeedToOne = false;
            _maxFrameDropOverride = null;
            _lockedPlayer = null;
            _lockedController = null;
            _targetIsFight = false;
        }

        private void ResetFairyGraph()
        {
            var graph = _graph;
            _graph = null;
            if (graph == null || graph.isDisposed || !_applyFullscreen) return;

            float w = _width, h = _height, x = _x, y = _y;
            var parent = graph.parent;
            if (parent != null && _parentWidth > 0f && _parentHeight > 0f)
            {
                if (_targetIsFight)
                {
                    if (Math.Abs(parent.width - _parentWidth) >= 0.5f || Math.Abs(parent.height - _parentHeight) >= 0.5f)
                    {
                        SkillVideoFit.Cover(parent.width, parent.height, out w, out h);
                        graph.SetSize(w, h, true);
                        graph.Center();
                        return;
                    }
                }
                else
                {
                    SkillVideoFit.ComputeRestoredRect(
                        _width, _height, _x, _y,
                        _parentWidth, _parentHeight,
                        parent.width, parent.height,
                        out w, out h, out x, out y);
                }
            }
            graph.SetSize(w, h, true);
            graph.SetXY(x, y);
        }

        private void ResetFullQuad()
        {
            var quad = _fullQuad;
            _fullQuad = null;
            _fullQuadPlayer = null;
            _fullQuadSawPlaying = false;
            if (!IsUnityObjectAlive(quad)) return;

            try
            {
                FullQuadFlagField?.SetValue(quad, _fullQuadOrigFlag);
                FullQuadScaleRatioField?.SetValue(quad, _fullQuadOrigScaleRatio);
                SetTransformPositionSafe(quad, _fullQuadOrigPos);
            }
            catch { }
        }

        private void ResetCustomQuad()
        {
            var quad = _customQuad;
            _customQuad = null;
            _customQuadPlayer = null;
            _customQuadSawPlaying = false;
            if (!IsUnityObjectAlive(quad)) return;

            try
            {
                SetTransformLocalPosScaleSafe(quad, _customQuadOrigLocalPos, _customQuadOrigLocalScale);
            }
            catch { }
        }

        private bool TryAttachBattleQuad(object criPlayer)
        {
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return false;
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director)) return false;

                var fullQuads = GetFullQuadsSafe(director);
                if (fullQuads != null)
                {
                    for (int i = 0; i < fullQuads.Length; i++)
                    {
                        var q = fullQuads[i];
                        if (!IsUnityObjectAlive(q)) continue;
                        object ctrl = FullQuadControllerField?.GetValue(q);
                        object player = ReadControllerPlayer(ctrl);
                        if (!ReferenceEquals(player, criPlayer)) continue;

                        _fullQuad = q;
                        _fullQuadPlayer = player;
                        _fullQuadSawPlaying = false;
                        _fullQuadOrigFlag = FullQuadFlagField?.GetValue(q) is bool b && b;
                        _fullQuadOrigScaleRatio = FullQuadScaleRatioField?.GetValue(q) is float sr ? sr : 1f;
                        _fullQuadOrigPos = GetTransformPositionSafe(q);

                        FullQuadFlagField?.SetValue(q, true);
                        FullQuadScaleRatioField?.SetValue(q, 1f);
                        CenterQuadOnPkCamera(q, director, _fullQuadOrigPos.z);
                        return true;
                    }
                }

                var customQuads = GetCustomQuadsSafe(director);
                if (customQuads != null)
                {
                    for (int i = 0; i < customQuads.Length; i++)
                    {
                        var q = customQuads[i];
                        if (!IsUnityObjectAlive(q)) continue;
                        object ctrl = CustomQuadControllerField?.GetValue(q);
                        object player = ReadControllerPlayer(ctrl);
                        if (!ReferenceEquals(player, criPlayer)) continue;

                        _customQuad = q;
                        _customQuadPlayer = player;
                        _customQuadSawPlaying = false;
                        GetTransformLocalPosScaleSafe(q, out _customQuadOrigLocalPos, out _customQuadOrigLocalScale);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static GGraph Find(GObject obj, bool isFight, int depth)
        {
            if (obj == null || obj.isDisposed || !obj.visible || depth > 10) return null;
            if (!isFight && obj is UISkillWindow skillWindow) return skillWindow.loader_Character;
            if (isFight && obj is UIFightWindow fightWindow) return fightWindow.loader_FightShow;
            if (obj is GComponent group)
            {
                for (int i = group.numChildren - 1; i >= 0; i--)
                {
                    var graph = Find(group.GetChildAt(i), isFight, depth + 1);
                    if (graph != null) return graph;
                }
            }
            return null;
        }

        internal void Update()
        {
            if (_fullQuad != null)
            {
                UpdateFullQuad();
                return;
            }
            if (_customQuad != null)
            {
                UpdateCustomQuad();
                return;
            }
            if (_graph == null && _pendingUntilUtcTicks == 0) return;

            var root = GRoot.inst;
            if (root == null)
            {
                if (_graph != null) Reset();
                else if (DateTime.UtcNow.Ticks >= _pendingUntilUtcTicks) _pendingUntilUtcTicks = 0;
                return;
            }

            if (_graph == null)
            {
                if (DateTime.UtcNow.Ticks >= _pendingUntilUtcTicks)
                {
                    _pendingUntilUtcTicks = 0;
                    return;
                }
                var graph = Find(root, _targetIsFight, 0);
                if (graph == null || !graph.onStage || graph.parent == null) return;
                _width = graph.width;
                _height = graph.height;
                _x = graph.x;
                _y = graph.y;
                _parentWidth = graph.parent.width;
                _parentHeight = graph.parent.height;
                _graph = graph;
                _sawGraphVisible = graph.visible;
                _pendingUntilUtcTicks = 0;
            }

            if (_graph.isDisposed || !_graph.onStage || _graph.parent == null)
            {
                Reset();
                return;
            }

            if (_targetIsFight)
            {
                if (_graph.visible) _sawGraphVisible = true;
                else if (_sawGraphVisible)
                {
                    Reset();
                    return;
                }
            }

            if (_lockSpeedToOne || _maxFrameDropOverride.HasValue)
            {
                EnforceProtectedGraphPlayback(_graph);
            }

            if (!_applyFullscreen) return;

            var parent = _graph.parent;
            Vector2 start = root.TransformPoint(new Vector2(0, 0), parent);
            Vector2 end = root.TransformPoint(new Vector2(root.width, root.height), parent);
            float sx = _graph.scaleX, sy = _graph.scaleY;
            if (sx <= 0 || sy <= 0 || end.x <= start.x || end.y <= start.y) return;
            SkillVideoFit.Cover(end.x - start.x, end.y - start.y, out float w, out float h);
            _graph.SetSize(w / sx, h / sy, true);
            _graph.xMin = start.x + (end.x - start.x - w) / 2 + _graph.pivotX * (w - w / sx);
            _graph.yMin = start.y + (end.y - start.y - h) / 2 + _graph.pivotY * (h - h / sy);
        }

        private void UpdateFullQuad()
        {
            if (!IsUnityObjectAlive(_fullQuad) || !IsComponentActiveSafe(_fullQuad))
            {
                ResetFullQuad();
                return;
            }

            int status = ReadPlayerStatus(_fullQuadPlayer);
            if (status == 5) _fullQuadSawPlaying = true;
            else if (_fullQuadSawPlaying && (status == 0 || status == 6 || status == 7 || status == 8))
            {
                ResetFullQuad();
                return;
            }

            try
            {
                FullQuadFlagField?.SetValue(_fullQuad, true);
                FullQuadScaleRatioField?.SetValue(_fullQuad, 1f);
                var cam = FullQuadCameraField?.GetValue(_fullQuad) as Camera ?? ResolvePkMainCamera();
                if (IsUnityObjectAlive(cam))
                {
                    Vector3 camPos = GetTransformPositionSafe(cam);
                    Vector3 curPos = GetTransformPositionSafe(_fullQuad);
                    SetTransformPositionSafe(_fullQuad, new Vector3(camPos.x, camPos.y, curPos.z));
                }
            }
            catch { }
        }

        private void UpdateCustomQuad()
        {
            if (!IsUnityObjectAlive(_customQuad) || !IsComponentActiveSafe(_customQuad))
            {
                ResetCustomQuad();
                return;
            }

            int status = ReadPlayerStatus(_customQuadPlayer);
            if (status == 5)
            {
                _customQuadSawPlaying = true;
            }
            else
            {
                if (_customQuadSawPlaying && (status == 0 || status == 6 || status == 7 || status == 8))
                    ResetCustomQuad();
                return;
            }

            try
            {
                var cam = CustomQuadCameraField?.GetValue(_customQuad) as Camera ?? ResolvePkMainCamera();
                if (!IsUnityObjectAlive(cam)) return;

                if (!TryReadCameraOrthoSafe(cam, out float camH, out float camW, out Vector3 camPos))
                    return;

                float aspect = ReadVideoAspect(_customQuadPlayer);
                SkillVideoFit.CoverAspect(camW, camH, aspect, out float worldW, out float worldH);
                if (worldW <= 0f || worldH <= 0f) return;

                ApplyWorldCoverToQuadSafe(_customQuad, camPos.x, camPos.y, worldW, worldH);
            }
            catch { }
        }

        private static Camera ResolvePkMainCamera()
        {
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return null;
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director)) return null;
                return director.PKCamera?.PKMainCamera;
            }
            catch
            {
                return null;
            }
        }

        private static void CenterQuadOnPkCamera(Component quad, BattleShowDirector director, float keepZ)
        {
            try
            {
                Camera cam = director?.PKCamera?.PKMainCamera;
                if (!IsUnityObjectAlive(cam)) return;
                Vector3 camPos = GetTransformPositionSafe(cam);
                SetTransformPositionSafe(quad, new Vector3(camPos.x, camPos.y, keepZ));
            }
            catch { }
        }

        // =====================================================================
        // CRIWARE 反射辅助（全量缓存，零热路径查找）
        // =====================================================================

        private static void EnsureCriReflection(object controllerOrPlayer)
        {
            if (_criReflectionResolved) return;
            _criReflectionResolved = true;
            try
            {
                _criControllerForGGraphType = typeof(CriManaMovieControllerForGGraph);
                Type matBase = RuntimeAssemblyService.FindType("CriWare.CriManaMovieMaterialBase");
                _criControllerPlayerProp = matBase?.GetProperty("player", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                _criControllerMaxFrameDropProp = matBase?.GetProperty("maxFrameDrop", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy);

                Type playerType = RuntimeAssemblyService.FindType("CriWare.CriMana.Player")
                    ?? (controllerOrPlayer != null && controllerOrPlayer.GetType().Name == "Player" ? controllerOrPlayer.GetType() : null);
                if (playerType != null)
                {
                    _criPlayerStatusProp = playerType.GetProperty("status", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerMovieInfoProp = playerType.GetProperty("movieInfo", BindingFlags.Public | BindingFlags.Instance);
                    _criPlayerSetSpeedMethod = playerType.GetMethod("SetSpeed", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(float) }, null);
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

        private void EnforceProtectedGraphPlayback(GGraph graph)
        {
            try
            {
                EnsureCriReflection(_lockedPlayer);

                if (!IsUnityObjectAlive(_lockedController) && _criControllerForGGraphType != null)
                {
                    var go = graph.shape?.gameObject;
                    if (IsUnityObjectAlive(go))
                        _lockedController = GetComponentByTypeSafe(go, _criControllerForGGraphType);
                }

                object player = _lockedPlayer;
                if (player == null && IsUnityObjectAlive(_lockedController))
                {
                    player = ReadControllerPlayer(_lockedController);
                    _lockedPlayer = player;
                }

                if (_lockSpeedToOne && player != null && _criPlayerSetSpeedMethod != null)
                {
                    int st = ReadPlayerStatus(player);
                    if (st == 5 || st == 4 || st == 9) // Playing / Ready / ReadyForRendering
                        _criPlayerSetSpeedMethod.Invoke(player, new object[] { 1f });
                }

                if (IsUnityObjectAlive(_lockedController) && _criControllerMaxFrameDropProp != null && _criControllerMaxFrameDropProp.CanWrite)
                {
                    object curVal = _criControllerMaxFrameDropProp.GetValue(_lockedController, null);
                    int curInt = curVal != null ? Convert.ToInt32(curVal) : 2;
                    int desiredInt = _maxFrameDropOverride.HasValue ? _maxFrameDropOverride.Value : 2;
                    bool shouldClamp = _maxFrameDropOverride.HasValue
                        ? (curInt != desiredInt)
                        : (curInt > 2 || curInt < 0);
                    if (shouldClamp)
                    {
                        Type enumType = _criControllerMaxFrameDropProp.PropertyType;
                        object boxed = enumType.IsEnum ? Enum.ToObject(enumType, desiredInt) : (object)desiredInt;
                        if (!enumType.IsEnum || Enum.IsDefined(enumType, boxed))
                            _criControllerMaxFrameDropProp.SetValue(_lockedController, boxed, null);
                    }
                }
            }
            catch { }
        }

        private static Component GetComponentByTypeSafe(GameObject go, Type type)
        {
            try { return GetComponentByTypeRaw(go, type); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Component GetComponentByTypeRaw(GameObject go, Type type) => go.GetComponent(type);

        private static object ReadControllerPlayer(object controller)
        {
            if (controller == null) return null;
            EnsureCriReflection(controller);
            try
            {
                if (_criControllerPlayerProp != null)
                    return _criControllerPlayerProp.GetValue(controller, null);
                return controller.GetType().GetProperty("player", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)?.GetValue(controller, null);
            }
            catch
            {
                return null;
            }
        }

        private static int ReadPlayerStatus(object player)
        {
            if (player == null) return -1;
            EnsureCriReflection(player);
            try
            {
                object raw = _criPlayerStatusProp?.GetValue(player, null);
                return raw != null ? Convert.ToInt32(raw) : -1;
            }
            catch
            {
                return -1;
            }
        }

        private static float ReadVideoAspect(object player)
        {
            if (player == null) return 16f / 9f;
            EnsureCriReflection(player);
            try
            {
                object info = _criPlayerMovieInfoProp?.GetValue(player, null);
                if (info == null) return 16f / 9f;
                object rawW = _movieInfoDispWidthField != null ? _movieInfoDispWidthField.GetValue(info) : _movieInfoDispWidthProp?.GetValue(info, null);
                object rawH = _movieInfoDispHeightField != null ? _movieInfoDispHeightField.GetValue(info) : _movieInfoDispHeightProp?.GetValue(info, null);
                if (rawW != null && rawH != null)
                {
                    float w = Convert.ToSingle(rawW);
                    float h = Convert.ToSingle(rawH);
                    if (w > 0f && h > 0f) return w / h;
                }
            }
            catch { }
            return 16f / 9f;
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

        private static bool IsComponentActiveSafe(Component comp)
        {
            try { return IsComponentActiveRaw(comp); }
            catch { return false; }
        }

        private static BattleFullScreenQuad[] GetFullQuadsSafe(Component root)
        {
            try { return GetFullQuadsRaw(root); }
            catch { return null; }
        }

        private static BattleCustomVideoQuad[] GetCustomQuadsSafe(Component root)
        {
            try { return GetCustomQuadsRaw(root); }
            catch { return null; }
        }

        private static Vector3 GetTransformPositionSafe(Component comp)
        {
            try { return GetTransformPositionRaw(comp); }
            catch { return Vector3.zero; }
        }

        private static void SetTransformPositionSafe(Component comp, Vector3 pos)
        {
            try { SetTransformPositionRaw(comp, pos); }
            catch { }
        }

        private static void GetTransformLocalPosScaleSafe(Component comp, out Vector3 localPos, out Vector3 localScale)
        {
            localPos = Vector3.zero;
            localScale = Vector3.one;
            try { GetTransformLocalPosScaleRaw(comp, out localPos, out localScale); }
            catch { }
        }

        private static void SetTransformLocalPosScaleSafe(Component comp, Vector3 localPos, Vector3 localScale)
        {
            try { SetTransformLocalPosScaleRaw(comp, localPos, localScale); }
            catch { }
        }

        private static bool TryReadCameraOrthoSafe(Camera cam, out float camH, out float camW, out Vector3 camPos)
        {
            camH = 0f;
            camW = 0f;
            camPos = Vector3.zero;
            try { return TryReadCameraOrthoRaw(cam, out camH, out camW, out camPos); }
            catch { return false; }
        }

        private static void ApplyWorldCoverToQuadSafe(Component quad, float targetX, float targetY, float worldW, float worldH)
        {
            try { ApplyWorldCoverToQuadRaw(quad, targetX, targetY, worldW, worldH); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsComponentActiveRaw(Component comp) => comp.gameObject.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static BattleFullScreenQuad[] GetFullQuadsRaw(Component root) => root.GetComponentsInChildren<BattleFullScreenQuad>(true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static BattleCustomVideoQuad[] GetCustomQuadsRaw(Component root) => root.GetComponentsInChildren<BattleCustomVideoQuad>(true);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector3 GetTransformPositionRaw(Component comp) => comp.transform.position;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetTransformPositionRaw(Component comp, Vector3 pos) => comp.transform.position = pos;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetTransformLocalPosScaleRaw(Component comp, out Vector3 localPos, out Vector3 localScale)
        {
            Transform t = comp.transform;
            localPos = t.localPosition;
            localScale = t.localScale;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetTransformLocalPosScaleRaw(Component comp, Vector3 localPos, Vector3 localScale)
        {
            Transform t = comp.transform;
            t.localPosition = localPos;
            t.localScale = localScale;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryReadCameraOrthoRaw(Camera cam, out float camH, out float camW, out Vector3 camPos)
        {
            camH = cam.orthographicSize * 2f;
            camW = camH * cam.aspect;
            camPos = cam.transform.position;
            return camH > 0f && camW > 0f;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyWorldCoverToQuadRaw(Component quad, float targetX, float targetY, float worldW, float worldH)
        {
            Transform t = quad.transform;
            Vector3 curPos = t.position;
            t.position = new Vector3(targetX, targetY, curPos.z);

            Transform parent = t.parent;
            if (parent != null)
            {
                Vector3 ps = parent.lossyScale;
                float sx = Math.Abs(ps.x) > 1e-5f ? worldW / Math.Abs(ps.x) : worldW;
                float sy = Math.Abs(ps.y) > 1e-5f ? worldH / Math.Abs(ps.y) : worldH;
                t.localScale = new Vector3(sx, sy, 1f);
            }
            else
            {
                t.localScale = new Vector3(worldW, worldH, 1f);
            }
        }
    }
}
