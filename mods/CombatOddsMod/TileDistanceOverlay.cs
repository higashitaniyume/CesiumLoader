using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Events;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.UserInterface;
using Core;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 以自己为中心常显所有地块的步数距离（方案 A：零焦点栈侵入）。
    ///
    /// 设计要点：
    ///   1. 测距算法 100% 调用游戏原生 <c>LandManager.inst.GetMinimumStepsFromSelf()</c>（自动支持动态禁用格与观战视角）；
    ///   2. 视觉组件优先复用原生 <c>MapDistanceTips</c> 包的 <c>MapDistanceTips_Com_StepNum</c>（<c>ui://vy04t6m0l38o2</c>），
    ///      按需幂等调用 <c>UIPackage.AddPackageAsync</c>（绝不调用 <c>MapDistanceTipsWindow.Show()</c>，避免干扰 <c>propUpWindows</c> 焦点栈）；
    ///      包加载完成前临时回退为轻量描边 <c>GTextField</c>，加载完成后自动无缝切回原生组件；
    ///   3. 绝不调用 <c>UIPackage.RemovePackage</c>；若检测到原版退出对局卸载了包，立即丢弃自有池对象并重置状态；
    ///   4. 通过只读反射探测原版 <c>_cachedMapDistanceTipsWindow._isMapStepVisible</c>（绝不访问懒创建属性），
    ///      当玩家拖放大镜看别格或游戏选牌点数触发原生距离时自动避让，结束后自动恢复；
    ///   5. PC 热键在每帧 <c>LateUpdate</c> 检测（不在每秒一次的 <c>OnTick</c> 中检测），并前置 <c>!FairyGuiHelper.IsAnyTextInputFocused()</c>。
    /// </summary>
    internal sealed class TileDistanceOverlay : IDisposable
    {
        private const string LayerName = "CesiumTileDistanceLayer";
        private const float DisablePollInterval = 0.25f;
        private const int FallbackFontSize = 26;
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private sealed class StepBinding
        {
            public Transform Target;
            public GObject View;
            public GTextField NumText;
            public bool IsNative;
        }

        private readonly Action<bool> _onToggleRequested;
        private readonly List<StepBinding> _bindings = new List<StepBinding>();
        private readonly Stack<StepBinding> _nativePool = new Stack<StepBinding>();
        private readonly Stack<StepBinding> _fallbackPool = new Stack<StepBinding>();

        private GComponent _layer;
        private GComponent _layerParent;
        private UIBattleInfoPanel _panel;

        private bool _started;
        private bool _enabled = false;
        private KeyCode _toggleKey = KeyCode.F6;
        private bool _toggleKeyWarned;

        // 缓存的状态指纹（仅变化时重调原生 GetMinimumStepsFromSelf）
        private bool _hasCache;
        private object _cachedDictRef;
        private int _cachedCount;
        private int _cachedSelfLandId;
        private ulong _cachedDisableHash;
        private bool _cachedNativeView;
        private float _nextDisablePollAt;

        // 原生 UI 包加载状态（幂等；绝不 RemovePackage）
        private bool _packageLoadInFlight;
        private bool _packageLoadFailed;
        private bool _nativeViewWarned;
        private bool _usingNativeView;
        private bool _runtimeWarned;

        // 原生 MapDistanceTipsWindow 只读反射缓存（避让放大镜/选点）
        private static bool _nativeReflectProbed;
        private static FieldInfo _cachedWindowField;
        private static FieldInfo _isStepVisibleField;
        private static bool _reflectWarned;

        public TileDistanceOverlay(Action<bool> onToggleRequested = null)
        {
            _onToggleRequested = onToggleRequested;
        }

        public void Start()
        {
            if (_started) return;
            UpdateEvents.LateUpdate += OnLateUpdate;
            _started = true;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled)
            {
                HideLayer();
            }
        }

        public void SetToggleKey(string rawKey)
        {
            string normalized = TileDistancePolicy.NormalizeToggleKey(rawKey);
            if (string.Equals(normalized, TileDistancePolicy.DisabledKeyName, StringComparison.OrdinalIgnoreCase))
            {
                _toggleKey = KeyCode.None;
                return;
            }
            if (Enum.TryParse(normalized, true, out KeyCode parsed) && parsed != KeyCode.None)
            {
                _toggleKey = parsed;
                _toggleKeyWarned = false;
                return;
            }
            _toggleKey = KeyCode.F6;
            if (!_toggleKeyWarned)
            {
                _toggleKeyWarned = true;
                SdkLog.Warn("CombatOdds", "无法识别地块距离热键 \"" + rawKey + "\"，已回退为 " + TileDistancePolicy.DefaultToggleKey);
            }
        }

        public void Dispose()
        {
            if (_started)
            {
                UpdateEvents.LateUpdate -= OnLateUpdate;
                _started = false;
            }
            ClearBindingsAndPools();
            DisposeLayer();
            _panel = null;
            _hasCache = false;
            _cachedDictRef = null;
            _cachedDisableHash = 0UL;
            _usingNativeView = false;
            _packageLoadFailed = false;
        }

        private void OnLateUpdate()
        {
            HandleHotkey();

            if (!_enabled)
            {
                HideLayer();
                return;
            }

            try { RefreshCore(); }
            catch (Exception e)
            {
                if (!_runtimeWarned)
                {
                    _runtimeWarned = true;
                    SdkLog.Warn("CombatOdds", "地块距离常显刷新失败: " + e.Message);
                }
                HideLayer();
            }
        }

        private void HandleHotkey()
        {
            if (_toggleKey == KeyCode.None || _onToggleRequested == null) return;
            try
            {
                if (!InputService.IsKeyPressed(_toggleKey)) return;
                if (FairyGuiHelper.IsAnyTextInputFocused()) return;
                _onToggleRequested(TileDistancePolicy.NextToggleState(_enabled));
            }
            catch { }
        }

        private void RefreshCore()
        {
            // 若原版已卸载 MapDistanceTips 包，立即丢弃自有原生视图，避免访问悬空纹理。
            bool nativePkgLoaded = IsNativePackageLoaded();
            if (_usingNativeView && !nativePkgLoaded)
            {
                ClearBindingsAndPools();
                _hasCache = false;
                _usingNativeView = false;
                _packageLoadFailed = false;
            }

            var panel = SharedPanelLocator.Get();
            if (panel == null || !panel.visible || panel.parent == null || panel.com_PlayerAttrInfos == null)
            {
                HideLayer();
                if (!ReferenceEquals(panel, _panel))
                {
                    ClearBindingsAndPools();
                    DisposeLayer();
                    _panel = null;
                    _hasCache = false;
                    _cachedDictRef = null;
                    _packageLoadFailed = false;
                }
                return;
            }

            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance ||
                !SimpleSingletonProvider<LandManager>.hasInstance)
            {
                ClearBindingsAndPools();
                HideLayer();
                _hasCache = false;
                _cachedDictRef = null;
                return;
            }

            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var battle = gm?.battle;
            var landManager = SimpleSingletonProvider<LandManager>.inst;
            var nodeDict = landManager?.NodeDict;
            if (battle == null || landManager == null || nodeDict == null || nodeDict.Count == 0)
            {
                ClearBindingsAndPools();
                HideLayer();
                _hasCache = false;
                _cachedDictRef = null;
                return;
            }

            // 战斗窗口开启或结算界面显示时隐藏常显层，避免背景杂乱。
            var fight = gm.fight;
            if ((fight != null && fight.fightStatus) || IsSettlementPanelActive())
            {
                HideLayer();
                return;
            }

            // 原版 MapDistanceTipsWindow 正在显示（玩家拖放大镜看别格或选牌点数触发）时自动避让。
            if (IsNativeWindowShowingSteps())
            {
                HideLayer();
                return;
            }

            var selfData = battle.GetSelfPlayerData();
            var standLand = selfData?.CharacterInst?.standLand;
            if (standLand == null || !nodeDict.ContainsKey(standLand.Id))
            {
                HideLayer();
                _hasCache = false;
                return;
            }

            EnsureLayer(panel);
            if (_layer == null) return;

            if (!nativePkgLoaded && !_packageLoadInFlight && !_packageLoadFailed)
                BeginLoadNativePackage();

            bool useNativeView = nativePkgLoaded;
            float now = CesiumLoader.SDK.Engine.UnityTime.RealtimeSinceStartup;
            ulong disableHash = _cachedDisableHash;
            if (!_hasCache || !ReferenceEquals(_cachedDictRef, nodeDict) || _cachedCount != nodeDict.Count || now >= _nextDisablePollAt)
            {
                disableHash = ComputeDisableHash(nodeDict);
                _nextDisablePollAt = now + DisablePollInterval;
            }

            if (TileDistancePolicy.NeedsRecompute(
                _hasCache, _cachedDictRef, _cachedCount, _cachedSelfLandId, _cachedDisableHash, _cachedNativeView,
                nodeDict, nodeDict.Count, standLand.Id, disableHash, useNativeView))
            {
                if (useNativeView != _usingNativeView)
                {
                    ReturnAllBindings();
                    _usingNativeView = useNativeView;
                }
                RebuildBindings(landManager, standLand.Id, useNativeView);
                _hasCache = true;
                _cachedDictRef = nodeDict;
                _cachedCount = nodeDict.Count;
                _cachedSelfLandId = standLand.Id;
                _cachedDisableHash = disableHash;
                _cachedNativeView = _usingNativeView;
            }

            if (_bindings.Count == 0)
            {
                HideLayer();
                return;
            }

            Camera camera = BattleSceneController.inst?.mainCamera;
            if (camera == null)
            {
                HideLayer();
                return;
            }

            // 保持低层位置在 com_PlayerAttrInfos 最底层（index 0），不遮挡角色头顶攻防标签。
            if (_layerParent != null && _layerParent.numChildren > 0 && !ReferenceEquals(_layerParent.GetChildAt(0), _layer))
            {
                _layerParent.SetChildIndex(_layer, 0);
            }

            _layer.visible = true;
            ProjectBindings(camera);
        }

        private void RebuildBindings(LandManager landManager, int selfLandId, bool useNativeView)
        {
            ReturnAllBindings();

            Dictionary<int, int> minimumSteps = landManager.GetMinimumStepsFromSelf();
            if (minimumSteps == null || minimumSteps.Count == 0) return;

            foreach (KeyValuePair<int, int> kv in minimumSteps)
            {
                if (!TileDistancePolicy.ShouldDisplayStep(kv.Key, selfLandId, kv.Value, hideZeroOnSelf: true))
                    continue;

                UnitLand land = landManager.GetLandById(kv.Key);
                if (land == null) continue;

                Transform target = TryGetLandTarget(land);
                if (target == null) continue;

                StepBinding binding = AcquireBinding(useNativeView);
                if (binding == null) continue;

                binding.Target = target;
                binding.NumText.text = TileDistancePolicy.FormatStepText(kv.Value);
                binding.View.visible = true;
                _layer.AddChild(binding.View);
                _bindings.Add(binding);
            }
        }

        private StepBinding AcquireBinding(bool preferNative)
        {
            if (preferNative)
            {
                while (_nativePool.Count > 0)
                {
                    var pooled = _nativePool.Pop();
                    if (pooled.View != null && !pooled.View.isDisposed) return pooled;
                }
                var native = CreateNativeStepView();
                if (native != null) return native;
                // 原生创建异常时退回自绘，避免功能整体失效。
                _usingNativeView = false;
            }

            while (_fallbackPool.Count > 0)
            {
                var pooled = _fallbackPool.Pop();
                if (pooled.View != null && !pooled.View.isDisposed) return pooled;
            }
            return CreateFallbackStepView();
        }

        private StepBinding CreateNativeStepView()
        {
            try
            {
                var obj = UIPackage.CreateObjectFromURL(TileDistancePolicy.NativeStepNumUrl) as GComponent;
                if (obj == null) return null;
                GTextField num = obj.GetChild("num") as GTextField;
                if (num == null && obj.numChildren > 0) num = obj.GetChildAt(0) as GTextField;
                if (num == null)
                {
                    obj.Dispose();
                    return null;
                }
                obj.touchable = false;
                obj.touchableChildes = false;
                obj.SetPivot(0.5f, 0.5f, asAnchor: true);
                return new StepBinding
                {
                    View = obj,
                    NumText = num,
                    IsNative = true
                };
            }
            catch (Exception e)
            {
                if (!_nativeViewWarned)
                {
                    _nativeViewWarned = true;
                    SdkLog.Warn("CombatOdds", "创建原生距离组件失败，已回退自绘数字: " + e.Message);
                }
                return null;
            }
        }

        private static StepBinding CreateFallbackStepView()
        {
            var text = new GTextField
            {
                autoSize = AutoSizeType.Both,
                touchable = false
            };
            text.textFormat = new TextFormat
            {
                size = FallbackFontSize,
                bold = true,
                color = Color.white,
                outline = 2f,
                outlineColor = Color.black,
                align = AlignType.Center
            };
            text.SetPivot(0.5f, 0.5f, asAnchor: true);
            return new StepBinding
            {
                View = text,
                NumText = text,
                IsNative = false
            };
        }

        private void ReturnAllBindings()
        {
            for (int i = _bindings.Count - 1; i >= 0; i--)
            {
                var b = _bindings[i];
                if (b?.View != null && !b.View.isDisposed)
                {
                    if (_layer != null && b.View.parent == _layer)
                        _layer.RemoveChild(b.View);
                    b.View.visible = false;
                    b.Target = null;
                    if (b.IsNative) _nativePool.Push(b);
                    else _fallbackPool.Push(b);
                }
            }
            _bindings.Clear();
        }

        private void ClearBindingsAndPools()
        {
            ReturnAllBindings();
            DisposePool(_nativePool);
            DisposePool(_fallbackPool);
            _usingNativeView = false;
        }

        private static void DisposePool(Stack<StepBinding> pool)
        {
            while (pool.Count > 0)
            {
                var b = pool.Pop();
                try
                {
                    if (b?.View != null && !b.View.isDisposed)
                        b.View.Dispose();
                }
                catch { }
            }
        }

        private void EnsureLayer(UIBattleInfoPanel panel)
        {
            var container = panel.com_PlayerAttrInfos;
            if (_layer != null && !_layer.isDisposed && ReferenceEquals(_panel, panel) && ReferenceEquals(_layerParent, container) && _layer.parent == container)
                return;

            ClearBindingsAndPools();
            DisposeLayer();
            _hasCache = false;

            var layer = new GComponent
            {
                name = LayerName,
                touchable = false,
                visible = false
            };
            layer.touchableChildes = false;
            layer.SetXY(0f, 0f);
            container.AddChildAt(layer, 0);
            _panel = panel;
            _layerParent = container;
            _layer = layer;
        }

        private void DisposeLayer()
        {
            try
            {
                if (_layer != null && !_layer.isDisposed)
                {
                    if (_layer.parent != null) _layer.parent.RemoveChild(_layer);
                    _layer.Dispose();
                }
            }
            catch { }
            _layer = null;
            _layerParent = null;
        }

        private void HideLayer()
        {
            if (_layer != null && !_layer.isDisposed)
                _layer.visible = false;
        }

        private void ProjectBindings(Camera camera)
        {
            for (int i = 0; i < _bindings.Count; i++)
            {
                var binding = _bindings[i];
                if (binding?.View == null || binding.View.isDisposed) continue;
                if (!TryProjectWorldPoint(binding.Target, camera, out Vector3 screen, out float screenW, out float screenH))
                {
                    binding.View.visible = false;
                    continue;
                }
                bool visible = TileDistancePolicy.IsWithinViewport(screen.x, screen.y, screen.z, screenW, screenH);
                binding.View.visible = visible;
                if (visible)
                {
                    var globalPt = new Vector2(screen.x, screenH - screen.y);
                    binding.View.xy = _layer.GlobalToLocal(globalPt);
                }
            }
        }

        private static bool IsNativePackageLoaded()
        {
            try { return UIPackage.GetByName(TileDistancePolicy.NativePackageName) != null; }
            catch { return false; }
        }

        private void BeginLoadNativePackage()
        {
            _packageLoadInFlight = true;
            LoadNativePackageAsync().Forget();
        }

        private async UniTaskVoid LoadNativePackageAsync()
        {
            try
            {
                var pkg = await UIPackage.AddPackageAsync(TileDistancePolicy.NativePackageName, string.Empty);
                if (pkg == null) _packageLoadFailed = true;
            }
            catch (Exception e)
            {
                _packageLoadFailed = true;
                if (!_nativeViewWarned)
                {
                    _nativeViewWarned = true;
                    SdkLog.Warn("CombatOdds", "加载原生 MapDistanceTips UI 包失败，继续使用自绘数字: " + e.Message);
                }
            }
            finally
            {
                _packageLoadInFlight = false;
            }
        }

        private static bool IsSettlementPanelActive()
        {
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
                return SimpleSingletonProvider<UIManager>.inst?.currentPanel is BattleSettlementPanel;
            }
            catch { return false; }
        }

        private static bool IsNativeWindowShowingSteps()
        {
            try
            {
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return false;
                var ui = SimpleSingletonProvider<UIManager>.inst;
                if (ui == null) return false;

                if (!_nativeReflectProbed)
                {
                    _nativeReflectProbed = true;
                    _cachedWindowField = typeof(UIManager).GetField("_cachedMapDistanceTipsWindow", PrivateInstance);
                    _isStepVisibleField = typeof(MapDistanceTipsWindow).GetField("_isMapStepVisible", PrivateInstance);
                    if ((_cachedWindowField == null || _isStepVisibleField == null) && !_reflectWarned)
                    {
                        _reflectWarned = true;
                        SdkLog.Warn("CombatOdds", "未能定位原版 MapDistanceTipsWindow 状态字段，放大镜避让已降级关闭。");
                    }
                }
                if (_cachedWindowField == null || _isStepVisibleField == null) return false;

                var cachedWindow = _cachedWindowField.GetValue(ui) as MapDistanceTipsWindow;
                if (cachedWindow == null) return false;
                bool showing = cachedWindow.isShowing;
                if (!showing) return false;
                bool stepVisible = (bool)_isStepVisibleField.GetValue(cachedWindow);
                return TileDistancePolicy.ShouldYieldToNative(showing, stepVisible);
            }
            catch { return false; }
        }

        private static ulong ComputeDisableHash(Dictionary<int, UnitLand> nodeDict)
        {
            ulong hash = 0UL;
            foreach (KeyValuePair<int, UnitLand> pair in nodeDict)
            {
                bool disabled = false;
                if (pair.Value != null)
                {
                    try { disabled = pair.Value.Disable; } catch { }
                }
                hash ^= TileDistancePolicy.MixLandState(pair.Key, disabled);
            }
            return hash;
        }

        private static Transform TryGetLandTarget(UnitLand land)
        {
            try { return GetLandTarget(land); }
            catch { return null; }
        }

        private static bool TryProjectWorldPoint(Transform target, Camera camera, out Vector3 screen, out float screenW, out float screenH)
        {
            screen = Vector3.zero;
            screenW = 0f;
            screenH = 0f;
            if (target == null || camera == null) return false;
            try { return ProjectWorldPoint(target, camera, out screen, out screenW, out screenH); }
            catch { return false; }
        }

        // 以下 Unity 引擎原生调用必须隔离在独立 NoInlining 方法中，外层 try/catch 才可捕获 HybridCLR JIT 异常（CESIUM004）。
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform GetLandTarget(UnitLand land)
        {
            var frame = land.GetComponentInChildren<PlatformFrame>();
            return frame != null ? frame.transform : land.transform;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ProjectWorldPoint(Transform target, Camera camera, out Vector3 screen, out float screenW, out float screenH)
        {
            screen = camera.WorldToScreenPoint(target.position);
            screenW = Screen.width;
            screenH = Screen.height;
            return true;
        }
    }
}
