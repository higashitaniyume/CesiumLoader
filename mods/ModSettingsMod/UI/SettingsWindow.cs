using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using FairyGUI;
using ModSettingsMod.Core;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>
    /// 独立 FairyGUI 双态工作台窗口（星趴原生视觉语言 + 持久分层树，保持搜索/筛选 IME 输入不断开）：
    ///   - 普通模式：带柔暗背景遮罩拦截对局误触，居中双栏；
    ///   - 透视停靠模式：无遮罩且释放模态输入拦截，靠左/靠右半透明单栏停靠，便于对局中实时观察并操作游戏画面。
    /// </summary>
    internal sealed class SettingsWindow : IDisposable
    {
        private const string UiWindowId = "mod-settings";
        private const int WindowSortingOrder = 50000;

        private readonly ModContext _ownerContext;
        private readonly SessionEditTracker _tracker;
        private readonly Action<string> _onToggleTheme;
        private readonly EventCallback1 _stageKeyCaptureCb;

        private GComponent _root;
        private GGraph _scrim;
        private GComponent _windowCard;
        private GComponent _chromeHost;
        private GComponent _leftHost;
        private GComponent _rightHost;
        private GComponent _dropdownOverlay;
        private GGraph _dropdownDismiss;
        private GComponent _dropdownCard;
        private ModListPane _leftPane;
        private FieldEditorPane _rightPane;
        private KeyCaptureOverlay _keyCapture;

        private bool _built;
        private bool _disposed;
        private bool _isOpen;
        private bool _isPeekMode;
        private bool _peekListView;
        private string _selectedModId;
        private string _statusText = string.Empty;
        private bool _statusIsWarning;
        private bool _hasCustomPos;
        private Vector2 _customPos;

        private float _lastRootW;
        private float _lastRootH;
        private bool _lastDark;
        private float _lastOpacity = 0.92f;
        private float _lastPeekOpacity = 0.78f;
        private float _lastFontScale = 1.0f;
        private string _lastPeekSide = "right";
        private bool _isTouchDevice;
        private string _chromeSig;

        private bool _isSliderDragging;
        private bool _pendingAppearanceRefresh;
        private bool _inApplyFieldEdit;
        private bool _sawSyncRefreshInEdit;
        private bool _stageKeyHooked;

        // Header drag state (all coordinates in _root local space)
        private Vector2 _dragStartPointer;
        private Vector2 _dragStartCardPos;
        private bool _dragging;

        internal bool IsOpen => _isOpen && _built && _root != null && !_root.isDisposed && _root.visible;
        internal bool IsPeekMode => _isPeekMode;
        internal bool IsKeyCaptureOpen => _keyCapture != null && _keyCapture.IsOpen;
        internal bool IsDropdownOpen => _dropdownOverlay != null && !_dropdownOverlay.isDisposed && _dropdownOverlay.visible;

        internal SettingsWindow(
            ModContext ownerContext,
            SessionEditTracker tracker,
            Action<string> onToggleTheme)
        {
            _ownerContext = ownerContext;
            _tracker = tracker;
            _onToggleTheme = onToggleTheme;
            _stageKeyCaptureCb = OnStageKeyDownCapture;
        }

        internal void Open(
            string targetModId,
            bool isDark,
            float opacity,
            float peekOpacity,
            float fontScale,
            string peekSide,
            bool isTouchDevice,
            SettingsLocalization loc)
        {
            if (_disposed) return;

            SyncSettings(isDark, opacity, peekOpacity, fontScale, peekSide, isTouchDevice);

            if (!EnsureBuilt()) return;

            if (!string.IsNullOrWhiteSpace(targetModId))
            {
                _selectedModId = targetModId;
                _peekListView = false;
            }
            else if (string.IsNullOrEmpty(_selectedModId))
            {
                _selectedModId = PickInitialModId();
            }

            _statusText = string.Empty;
            _statusIsWarning = false;
            _chromeSig = null;
            _isOpen = true;
            _root.visible = true;
            BringToFront();
            HookStageKey();
            UpdateUiModalRegistration();
            RenderAll(loc, resetPos: !_hasCustomPos);
        }

        internal void Close()
        {
            UnhookStageKey();
            if (!_isOpen && (_root == null || _root.isDisposed)) return;
            CloseDropdownPopup();
            _keyCapture?.Close();
            _tracker.FlushAll();
            _tracker.ClearSession();
            _leftPane?.ClearSearch();
            _rightPane?.ClearTransient();
            _isOpen = false;
            _isSliderDragging = false;
            _pendingAppearanceRefresh = false;
            _dragging = false;
            _chromeSig = null;
            if (_root != null && !_root.isDisposed)
                _root.visible = false;
            UiService.CloseWindow(UiWindowId, _ownerContext);
        }

        internal void CloseDropdownPopup()
        {
            try { CloseDropdownPopupRaw(); }
            catch { }
        }

        internal void RefreshAppearance(
            bool isDark,
            float opacity,
            float peekOpacity,
            float fontScale,
            string peekSide,
            bool isTouchDevice,
            SettingsLocalization loc)
        {
            bool sideChanged = !string.Equals(_lastPeekSide, peekSide, StringComparison.OrdinalIgnoreCase);
            SyncSettings(isDark, opacity, peekOpacity, fontScale, peekSide, isTouchDevice);
            if (!IsOpen) return;

            if (_isSliderDragging)
            {
                _pendingAppearanceRefresh = true;
                return;
            }

            if (_inApplyFieldEdit)
                _sawSyncRefreshInEdit = true;

            RenderAll(loc, resetPos: _isPeekMode && sideChanged);
        }

        internal bool TickKeyCapture()
        {
            if (!IsOpen || _keyCapture == null || !_keyCapture.IsOpen) return false;
            return _keyCapture.TickInput(_isTouchDevice);
        }

        internal void CancelKeyCapture()
        {
            _keyCapture?.Close();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Close();
            DisposeRaw();
        }

        private void SyncSettings(
            bool isDark,
            float opacity,
            float peekOpacity,
            float fontScale,
            string peekSide,
            bool isTouchDevice)
        {
            _lastDark = isDark;
            _lastOpacity = opacity;
            _lastPeekOpacity = peekOpacity;
            _lastFontScale = fontScale;
            _lastPeekSide = string.Equals(peekSide, "left", StringComparison.OrdinalIgnoreCase) ? "left" : "right";
            _isTouchDevice = isTouchDevice;
        }

        private bool NeedsRebuild()
        {
            try { return NeedsRebuildRaw(); }
            catch { return true; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool NeedsRebuildRaw()
        {
            return !_built || _root == null || _root.isDisposed || _root.parent == null || GRoot.inst == null;
        }

        private bool EnsureBuilt()
        {
            if (_disposed) return false;
            if (!NeedsRebuild()) return true;

            DisposeRaw();
            try
            {
                return BuildRaw();
            }
            catch (Exception e)
            {
                SdkLog.Warn("ModSettingsMod", "构建设置面板失败: " + e.Message);
                DisposeRaw();
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool BuildRaw()
        {
            var groot = GRoot.inst;
            if (groot == null) return false;

            _lastRootW = Math.Max(640f, groot.width);
            _lastRootH = Math.Max(360f, groot.height);

            _root = new GComponent
            {
                name = "ModSettingsMod.Root",
                sortingOrder = WindowSortingOrder,
                opaque = false,
                visible = false
            };
            _root.SetSize(_lastRootW, _lastRootH);
            groot.AddChild(_root);

            _scrim = new GGraph { name = "modsettings.scrim", touchable = true };
            _scrim.SetSize(_lastRootW, _lastRootH);
            _scrim.onClick.Add((EventContext ctx) =>
            {
                ctx.StopPropagation();
                if (!_isPeekMode) Close();
            });
            _root.AddChild(_scrim);

            _windowCard = new GComponent { name = "modsettings.window", opaque = true, touchable = true };
            _root.AddChild(_windowCard);

            _chromeHost = new GComponent { name = "modsettings.chrome", opaque = false };
            _leftHost = new GComponent { name = "modsettings.left", opaque = false };
            _rightHost = new GComponent { name = "modsettings.right", opaque = false };
            _windowCard.AddChild(_chromeHost);
            _windowCard.AddChild(_leftHost);
            _windowCard.AddChild(_rightHost);

            _leftPane = new ModListPane(_leftHost);
            _rightPane = new FieldEditorPane(_rightHost);

            _dropdownOverlay = new GComponent
            {
                name = "modsettings.dropdown",
                visible = false,
                opaque = false,
                touchable = true
            };
            _dropdownOverlay.SetSize(_lastRootW, _lastRootH);
            _dropdownDismiss = new GGraph { touchable = true };
            _dropdownDismiss.SetSize(_lastRootW, _lastRootH);
            _dropdownDismiss.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
            _dropdownDismiss.onClick.Add((EventContext ctx) =>
            {
                ctx.StopPropagation();
                CloseDropdownPopup();
            });
            _dropdownOverlay.AddChild(_dropdownDismiss);

            _dropdownCard = new GComponent { opaque = true, touchable = true };
            _dropdownCard.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
            _dropdownOverlay.AddChild(_dropdownCard);
            _root.AddChild(_dropdownOverlay);

            _keyCapture = new KeyCaptureOverlay(_root);

            _built = true;
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void BringToFront()
        {
            if (GRoot.inst == null || _root == null || _root.isDisposed) return;
            if (!ReferenceEquals(_root.parent, GRoot.inst))
                GRoot.inst.AddChild(_root);
            if (_root.sortingOrder != WindowSortingOrder)
                _root.sortingOrder = WindowSortingOrder;
            _lastRootW = Math.Max(640f, GRoot.inst.width);
            _lastRootH = Math.Max(360f, GRoot.inst.height);
            _root.SetSize(_lastRootW, _lastRootH);
        }

        private void HookStageKey()
        {
            if (_stageKeyHooked) return;
            try
            {
                if (HookStageKeyRaw())
                    _stageKeyHooked = true;
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool HookStageKeyRaw()
        {
            Stage stage = Stage.inst;
            if (stage == null) return false;
            stage.onKeyDown.AddCapture(_stageKeyCaptureCb);
            return true;
        }

        private void UnhookStageKey()
        {
            if (!_stageKeyHooked) return;
            _stageKeyHooked = false;
            try { UnhookStageKeyRaw(); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void UnhookStageKeyRaw()
        {
            Stage stage = Stage.inst;
            if (stage != null)
                stage.onKeyDown.RemoveCapture(_stageKeyCaptureCb);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OnStageKeyDownCapture(EventContext ctx)
        {
            if (!IsOpen || ctx == null || ctx.inputEvent == null) return;
            if (IsKeyCaptureOpen)
            {
                ctx.StopPropagation();
                ctx.PreventDefault();
                return;
            }
            if (ctx.inputEvent.keyCode == KeyCode.Escape && (!_isPeekMode || IsDropdownOpen))
            {
                ctx.StopPropagation();
                ctx.PreventDefault();
            }
        }

        private void UpdateUiModalRegistration()
        {
            if (!IsOpen || _isPeekMode)
                UiService.CloseWindow(UiWindowId, _ownerContext);
            else
                UiService.OpenWindow(UiWindowId, "Mod Settings", _ownerContext);
        }

        private void RenderAll(SettingsLocalization loc, bool resetPos = false)
        {
            if (!IsOpen) return;
            try { RenderAllRaw(loc, resetPos, updateChrome: true, updateLeft: true, updateRight: true); }
            catch (Exception e) { SdkLog.Warn("ModSettingsMod", "渲染设置面板失败: " + e.Message); }
        }

        private void RefreshModListOnly(SettingsLocalization loc)
        {
            if (!IsOpen) return;
            try { RenderAllRaw(loc, resetPos: false, updateChrome: false, updateLeft: true, updateRight: false); }
            catch (Exception e) { SdkLog.Warn("ModSettingsMod", "刷新模组列表失败: " + e.Message); }
        }

        private void RefreshRightOnly(SettingsLocalization loc)
        {
            if (!IsOpen) return;
            try { RenderAllRaw(loc, resetPos: false, updateChrome: false, updateLeft: false, updateRight: true); }
            catch (Exception e) { SdkLog.Warn("ModSettingsMod", "刷新配置面板失败: " + e.Message); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RenderAllRaw(SettingsLocalization loc, bool resetPos, bool updateChrome, bool updateLeft, bool updateRight)
        {
            if (_root == null || _root.isDisposed) return;
            if (_root.sortingOrder != WindowSortingOrder)
                _root.sortingOrder = WindowSortingOrder;
            if (GRoot.inst != null)
            {
                _lastRootW = Math.Max(640f, GRoot.inst.width);
                _lastRootH = Math.Max(360f, GRoot.inst.height);
                _root.SetSize(_lastRootW, _lastRootH);
            }

            if (updateRight)
                CloseDropdownPopupRaw();

            var theme = new SettingsTheme(_lastDark, _lastOpacity, _lastPeekOpacity, _lastFontScale, _lastRootW, _lastRootH, _isTouchDevice);

            float winW, winH;
            if (_isPeekMode)
            {
                winW = Mathf.Clamp(_lastRootW * (_isTouchDevice ? 0.46f : 0.36f), theme.Px(400f), theme.Px(600f));
                winH = Mathf.Clamp(_lastRootH * 0.88f, theme.Px(400f), _lastRootH - theme.Px(28f));
            }
            else
            {
                winW = Mathf.Clamp(_lastRootW * (_isTouchDevice ? 0.90f : 0.84f), theme.Px(820f), _lastRootW - theme.Px(32f));
                winH = Mathf.Clamp(_lastRootH * (_isTouchDevice ? 0.90f : 0.86f), theme.Px(520f), _lastRootH - theme.Px(32f));
            }

            if (resetPos || !_hasCustomPos)
            {
                if (_isPeekMode)
                {
                    float margin = theme.Px(16f);
                    float x = _lastPeekSide == "left" ? margin : (_lastRootW - winW - margin);
                    float y = (_lastRootH - winH) * 0.5f;
                    _customPos = new Vector2(x, y);
                }
                else
                {
                    _customPos = new Vector2((_lastRootW - winW) * 0.5f, (_lastRootH - winH) * 0.5f);
                }
                _hasCustomPos = false;
            }
            else
            {
                _customPos.x = Mathf.Clamp(_customPos.x, 0f, Math.Max(0f, _lastRootW - winW));
                _customPos.y = Mathf.Clamp(_customPos.y, 0f, Math.Max(0f, _lastRootH - winH));
            }

            _windowCard.SetXY(_customPos.x, _customPos.y);
            _windowCard.SetSize(winW, winH);

            float headerH = theme.MinControlHeight(58f);

            string chromeSig = _lastRootW.ToString("F0") + "|" + _lastRootH.ToString("F0") + "|"
                + winW.ToString("F0") + "|" + winH.ToString("F0") + "|"
                + (_isPeekMode ? "P" : "F") + "|" + (_lastDark ? "D" : "L") + "|"
                + _lastOpacity.ToString("F2") + "|" + _lastPeekOpacity.ToString("F2") + "|"
                + _lastFontScale.ToString("F2") + "|" + loc.Language;

            if (updateChrome && !string.Equals(_chromeSig, chromeSig, StringComparison.Ordinal))
            {
                _chromeSig = chromeSig;

                _scrim.SetSize(_lastRootW, _lastRootH);
                if (_isPeekMode)
                {
                    _scrim.visible = false;
                    _scrim.touchable = false;
                }
                else
                {
                    _scrim.visible = true;
                    _scrim.touchable = true;
                    _scrim.DrawRect(_lastRootW, _lastRootH, 0, Color.clear, theme.Scrim);
                }

                _chromeHost.SetSize(winW, winH);
                _chromeHost.RemoveChildren(0, -1, true);

                float winR = theme.Px(14f);
                UiWidgets.DrawRoundBox(_chromeHost, 0f, 0f, winW, winH,
                    theme.ActivePanelBg(_isPeekMode), winR, theme.WindowBorder, touchable: true);

                UiWidgets.DrawRoundBox(_chromeHost, 1f, 1f, winW - 2f, headerH - 1f, theme.HeaderBg, theme.Px(13f), touchable: true);
                UiWidgets.DrawAccentStripe(_chromeHost, 1f, 1f, winW - 2f, theme.Px(4f), theme, winR);

                float closeSize = theme.TextPx(36f);
                float btnH = theme.TextPx(36f);
                float btnGap = theme.Px(8f);
                float rightCursor = winW - theme.Px(14f) - closeSize;

                float dragW = rightCursor;
                float peekBtnW = theme.TextPx(112f);
                float themeBtnW = theme.TextPx(116f);
                float buttonsLeft = rightCursor - (peekBtnW + btnGap) - (themeBtnW + btnGap);
                dragW = Math.Max(40f, buttonsLeft - theme.Px(8f));

                // Dedicated drag surface covering only title area (never header buttons)
                var dragArea = new GGraph { touchable = true };
                dragArea.SetXY(0f, 0f);
                dragArea.SetSize(dragW, headerH);
                dragArea.DrawRect(dragW, headerH, 0, Color.clear, Color.clear);
                _chromeHost.AddChild(dragArea);

                dragArea.onTouchBegin.Add((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    ctx.CaptureTouch();
                    CloseDropdownPopup();
                    _dragging = true;
                    _dragStartPointer = _root.GlobalToLocal(ctx.inputEvent.position);
                    _dragStartCardPos = new Vector2(_windowCard.x, _windowCard.y);
                });
                dragArea.onTouchMove.Add((EventContext ctx) =>
                {
                    if (!_dragging) return;
                    ctx.StopPropagation();
                    Vector2 cur = _root.GlobalToLocal(ctx.inputEvent.position);
                    Vector2 delta = cur - _dragStartPointer;
                    float nx = Mathf.Clamp(_dragStartCardPos.x + delta.x, 0f, Math.Max(0f, _lastRootW - winW));
                    float ny = Mathf.Clamp(_dragStartCardPos.y + delta.y, 0f, Math.Max(0f, _lastRootH - winH));
                    _customPos = new Vector2(nx, ny);
                    _hasCustomPos = true;
                    _windowCard.SetXY(nx, ny);
                });
                dragArea.onTouchEnd.Add((EventContext _) => _dragging = false);

                UiWidgets.Button(_chromeHost, "×", rightCursor, (headerH - closeSize) * 0.5f, closeSize, closeSize,
                    theme.Font(22), theme.Primary, theme.OnPrimary, closeSize * 0.5f, Close,
                    theme.Primary, bold: true, stopTouchBegin: true);

                rightCursor -= (peekBtnW + btnGap);
                UiWidgets.Button(_chromeHost, _isPeekMode ? loc.Get("peek_exit") : loc.Get("peek_enter"),
                    rightCursor, (headerH - btnH) * 0.5f, peekBtnW, btnH, theme.Font(15),
                    _isPeekMode ? theme.Gold : theme.HeaderBtnBg,
                    _isPeekMode ? theme.GoldText : theme.HeaderBtnText,
                    btnH * 0.48f,
                    () =>
                    {
                        _isPeekMode = !_isPeekMode;
                        _peekListView = false;
                        _hasCustomPos = false;
                        UpdateUiModalRegistration();
                        RenderAll(loc, resetPos: true);
                    },
                    _isPeekMode ? (Color?)theme.Gold : theme.HeaderBtnBorder,
                    bold: _isPeekMode, stopTouchBegin: true);

                rightCursor -= (themeBtnW + btnGap);
                UiWidgets.Button(_chromeHost, _lastDark ? loc.Get("theme_dark") : loc.Get("theme_light"),
                    rightCursor, (headerH - btnH) * 0.5f, themeBtnW, btnH, theme.Font(15),
                    theme.HeaderBtnBg, theme.HeaderBtnText, btnH * 0.48f,
                    () => _onToggleTheme?.Invoke(_lastDark ? "light" : "dark"),
                    theme.HeaderBtnBorder, stopTouchBegin: true);

                float badgeH = theme.TextPx(28f);
                float badgeW = theme.TextPx(60f);
                float badgeX = theme.Px(14f);
                UiWidgets.DrawRoundBox(_chromeHost, badgeX, (headerH - badgeH) * 0.5f, badgeW, badgeH,
                    theme.Primary, badgeH * 0.48f);
                UiWidgets.Label(_chromeHost, "MOD", theme.Font(15), badgeX, (headerH - badgeH) * 0.5f, badgeW, badgeH,
                    theme.OnPrimary, AlignType.Center, VertAlignType.Middle, bold: true);

                float titleX = badgeX + badgeW + theme.Px(10f);
                float titleW = Math.Max(40f, rightCursor - titleX - theme.Px(10f));
                UiWidgets.Label(_chromeHost, loc.Get("title") + (_isPeekMode ? "" : "  ·  " + loc.Get("subtitle")),
                    theme.Font(20), titleX, theme.Px(2f), titleW, headerH - theme.Px(2f), theme.HeaderText, bold: true);
            }

            string prevSelectedId = _selectedModId;
            CollectMods(loc, out var configurable, out var inactive, out var selectedSchema);
            bool selectionChanged = !string.Equals(prevSelectedId, _selectedModId, StringComparison.OrdinalIgnoreCase);

            float bodyPad = theme.Px(12f);
            float bodyY = headerH + bodyPad;
            float bodyH = Math.Max(80f, winH - bodyY - bodyPad);

            if (_isPeekMode)
            {
                if (_peekListView)
                {
                    _leftHost.visible = true;
                    _rightHost.visible = false;
                    if (updateLeft)
                    {
                        _leftPane.Render(bodyPad, bodyY, winW - bodyPad * 2f, bodyH,
                            configurable, inactive, _selectedModId, theme, loc, _tracker,
                            _ => RefreshModListOnly(loc),
                            id =>
                            {
                                SwitchSelectedMod(id);
                                _peekListView = false;
                                RenderAll(loc);
                            },
                            (ctx, key, next) => ApplyFieldEdit(ctx, key, next, deferDiskSave: false, skipUiRebuild: false, loc));
                    }
                }
                else
                {
                    _leftHost.visible = false;
                    _rightHost.visible = true;
                    if (updateRight || selectionChanged)
                        RenderRightPane(bodyPad, bodyY, winW - bodyPad * 2f, bodyH, selectedSchema, theme, loc);
                }
            }
            else
            {
                _leftHost.visible = true;
                _rightHost.visible = true;
                float leftW = Mathf.Clamp(winW * 0.30f, theme.TextPx(260f), theme.TextPx(360f));
                float splitGap = theme.Px(10f);
                float rightX = bodyPad + leftW + splitGap;
                float rightW = Math.Max(220f, winW - rightX - bodyPad);

                if (updateLeft)
                {
                    _leftPane.Render(bodyPad, bodyY, leftW, bodyH,
                        configurable, inactive, _selectedModId, theme, loc, _tracker,
                        _ => RefreshModListOnly(loc),
                        id =>
                        {
                            if (SwitchSelectedMod(id))
                                RenderAll(loc);
                        },
                        (ctx, key, next) => ApplyFieldEdit(ctx, key, next, deferDiskSave: false, skipUiRebuild: false, loc));
                }

                if (updateRight || selectionChanged)
                    RenderRightPane(rightX, bodyY, rightW, bodyH, selectedSchema, theme, loc);
            }
        }

        private void RenderRightPane(
            float x, float y, float w, float h,
            ResolvedModSchema schema,
            SettingsTheme theme,
            SettingsLocalization loc)
        {
            _rightPane.Render(x, y, w, h, schema, _isPeekMode, theme, loc, _tracker,
                _statusText, _statusIsWarning,
                () =>
                {
                    _peekListView = true;
                    RenderAll(loc);
                },
                (key, val, defer, skipUiRebuild) =>
                {
                    if (schema != null)
                        ApplyFieldEdit(schema.Context, key, val, defer, skipUiRebuild, loc);
                },
                dragging =>
                {
                    _isSliderDragging = dragging;
                    if (!dragging && _pendingAppearanceRefresh)
                    {
                        _pendingAppearanceRefresh = false;
                        RenderAll(loc);
                    }
                },
                (anchor, field) =>
                {
                    if (schema != null)
                        OpenDropdownPopup(schema.Context, anchor, field, theme, loc);
                },
                () =>
                {
                    if (schema == null) return;
                    var outcome = _tracker.UndoSession(schema.Context);
                    _statusIsWarning = outcome == ConfigApplyOutcome.AppliedMemoryOnly;
                    _statusText = loc.Format("status_undone", schema.DisplayName);
                    RenderAll(loc);
                },
                () =>
                {
                    if (schema == null) return;
                    var outcome = _tracker.ResetAllToDefaults(schema.Context);
                    _statusIsWarning = outcome == ConfigApplyOutcome.AppliedMemoryOnly;
                    _statusText = loc.Format("status_reset_all", schema.DisplayName);
                    RenderAll(loc);
                },
                fieldKey =>
                {
                    if (schema == null) return;
                    var outcome = _tracker.ResetFieldToDefault(schema.Context, fieldKey);
                    _statusIsWarning = outcome == ConfigApplyOutcome.AppliedMemoryOnly;
                    _statusText = loc.Format("status_reset_one", fieldKey);
                    RenderAll(loc);
                },
                () =>
                {
                    if (schema == null) return;
                    _tracker.FlushMod(schema.Context.ModId);
                    bool ok = ModHost.ReloadModConfig(schema.Context);
                    _statusIsWarning = !ok;
                    _statusText = ok
                        ? loc.Format("status_reloaded", schema.DisplayName)
                        : loc.Get("status_reload_failed");
                    RenderAll(loc);
                },
                field =>
                {
                    if (schema == null) return;
                    CloseDropdownPopup();
                    _keyCapture.Open(
                        schema.Context.ModId,
                        field.Key,
                        field.DisplayName,
                        Convert.ToString(field.Value),
                        theme, loc, _lastRootW, _lastRootH,
                        picked =>
                        {
                            ApplyFieldEdit(schema.Context, field.Key, picked, deferDiskSave: false, skipUiRebuild: false, loc);
                        },
                        () => RefreshRightOnly(loc));
                },
                () => RefreshRightOnly(loc),
                () => RefreshRightOnly(loc),
                errMsg =>
                {
                    _statusIsWarning = true;
                    _statusText = errMsg;
                    RefreshRightOnly(loc);
                });
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void OpenDropdownPopup(
            ModContext ctx,
            GObject anchor,
            ResolvedField field,
            SettingsTheme theme,
            SettingsLocalization loc)
        {
            if (_root == null || _root.isDisposed || _dropdownOverlay == null || _dropdownOverlay.isDisposed) return;
            if (anchor == null || anchor.isDisposed || field == null || field.Choices == null || field.Choices.Length == 0) return;

            var choices = field.Choices;
            string current = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty;

            Vector2 topLeft = _root.GlobalToLocal(anchor.LocalToGlobal(Vector2.zero));
            float popW = Math.Max(theme.TextPx(200f), anchor.actualWidth);
            float rowH = theme.MinControlHeight(40f);
            float pad = theme.Px(4f);
            int visibleCount = Math.Min(choices.Length, 6);
            float popH = visibleCount * rowH + pad * 2f;

            float popX = Mathf.Clamp(topLeft.x, theme.Px(12f), Math.Max(theme.Px(12f), _lastRootW - popW - theme.Px(12f)));
            float belowY = topLeft.y + anchor.actualHeight + theme.Px(4f);
            float aboveY = topLeft.y - popH - theme.Px(4f);
            float popY = (belowY + popH <= _lastRootH - theme.Px(12f)) ? belowY : Math.Max(theme.Px(12f), aboveY);

            _dropdownOverlay.SetSize(_lastRootW, _lastRootH);
            _dropdownDismiss.SetSize(_lastRootW, _lastRootH);
            _dropdownDismiss.DrawRect(_lastRootW, _lastRootH, 0, Color.clear, new Color(0f, 0f, 0f, 0.01f));

            _dropdownCard.SetXY(popX, popY);
            _dropdownCard.SetSize(popW, popH);
            _dropdownCard.RemoveChildren(0, -1, true);

            UiWidgets.DrawRoundBox(_dropdownCard, 0f, 0f, popW, popH, theme.PillBg, theme.Px(12f), theme.Primary, touchable: true);

            var scroll = new UiWidgets.VerticalScrollView(popW - pad * 2f, popH - pad * 2f);
            scroll.SetXY(pad, pad);
            _dropdownCard.AddChild(scroll);

            for (int i = 0; i < choices.Length; i++)
            {
                var opt = choices[i];
                bool active = string.Equals(opt.Value, current, StringComparison.OrdinalIgnoreCase);
                UiWidgets.Button(scroll, opt.Label, 0f, i * rowH, scroll.width, rowH - 2f, theme.Font(16),
                    active ? theme.Primary : Color.clear,
                    active ? theme.OnPrimary : theme.PillText,
                    theme.Px(8f),
                    () =>
                    {
                        CloseDropdownPopup();
                        object commitVal = FieldControls.CoerceChoiceValue(field, opt.Value);
                        ApplyFieldEdit(ctx, field.Key, commitVal, deferDiskSave: false, skipUiRebuild: false, loc);
                    },
                    bold: active, stopTouchBegin: true);
            }
            scroll.EnsureBoundsCorrect();

            _dropdownOverlay.visible = true;
            int targetIdx = (_keyCapture != null && _keyCapture.IsOpen)
                ? Math.Max(0, _root.numChildren - 2)
                : _root.numChildren - 1;
            if (targetIdx >= 0)
                _root.SetChildIndex(_dropdownOverlay, targetIdx);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void CloseDropdownPopupRaw()
        {
            if (_dropdownOverlay == null || _dropdownOverlay.isDisposed) return;
            _dropdownOverlay.visible = false;
            if (_dropdownCard != null && !_dropdownCard.isDisposed)
                _dropdownCard.RemoveChildren(0, -1, true);
        }

        private void ApplyFieldEdit(
            ModContext ctx,
            string key,
            object value,
            bool deferDiskSave,
            bool skipUiRebuild,
            SettingsLocalization loc)
        {
            if (ctx == null) return;

            ConfigApplyOutcome outcome;
            _inApplyFieldEdit = true;
            _sawSyncRefreshInEdit = false;
            try
            {
                outcome = _tracker.ApplyEdit(ctx, key, value, deferDiskSave);
            }
            finally
            {
                _inApplyFieldEdit = false;
            }

            if (outcome == ConfigApplyOutcome.AppliedMemoryOnly)
            {
                _statusIsWarning = true;
                _statusText = loc.Format("status_applied_memory", key);
            }
            else if (deferDiskSave)
            {
                _statusIsWarning = false;
                string token = JsonScalarPatcher.FormatScalarToken(value) ?? Convert.ToString(value);
                _statusText = loc.Format("status_applied_pending", key, token);
                if (skipUiRebuild) return;
            }
            else
            {
                _statusIsWarning = false;
                _statusText = loc.Format("status_applied_saved", key);
            }

            if (!_sawSyncRefreshInEdit)
            {
                RefreshModListOnly(loc);
                RefreshRightOnly(loc);
            }
        }

        private bool SwitchSelectedMod(string modId)
        {
            if (string.Equals(_selectedModId, modId, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.IsNullOrEmpty(_selectedModId))
                _tracker.FlushMod(_selectedModId);
            _selectedModId = modId;
            _statusText = string.Empty;
            _statusIsWarning = false;
            return true;
        }

        private void CollectMods(
            SettingsLocalization loc,
            out List<ResolvedModSchema> configurable,
            out List<ResolvedModSchema> inactive,
            out ResolvedModSchema selected)
        {
            configurable = new List<ResolvedModSchema>();
            inactive = new List<ResolvedModSchema>();
            selected = null;

            string query = _leftPane?.SearchText;
            var all = ModRegistry.All;
            var resolvedAll = new List<ResolvedModSchema>(all.Count);

            for (int i = 0; i < all.Count; i++)
            {
                var ctx = all[i];
                if (ctx == null) continue;
                var schema = ConfigSchemaResolver.ResolveMod(ctx, loc);
                if (schema == null) continue;
                resolvedAll.Add(schema);
            }

            resolvedAll.Sort((a, b) =>
            {
                bool aSelf = string.Equals(a.Context.ModId, "ModSettingsMod", StringComparison.OrdinalIgnoreCase);
                bool bSelf = string.Equals(b.Context.ModId, "ModSettingsMod", StringComparison.OrdinalIgnoreCase);
                if (aSelf != bSelf) return aSelf ? 1 : -1;
                return string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            });

            for (int i = 0; i < resolvedAll.Count; i++)
            {
                var s = resolvedAll[i];
                if (string.Equals(s.Context.ModId, _selectedModId, StringComparison.OrdinalIgnoreCase))
                    selected = s;

                if (!ConfigSchemaResolver.MatchesMod(s, query)) continue;

                if (s.HasConfig && s.Context.State != ModLifecycleState.Failed)
                    configurable.Add(s);
                else
                    inactive.Add(s);
            }

            if (selected == null)
            {
                if (configurable.Count > 0) selected = configurable[0];
                else if (inactive.Count > 0) selected = inactive[0];
                if (selected != null) _selectedModId = selected.Context.ModId;
            }
        }

        private static string PickInitialModId()
        {
            var all = ModRegistry.All;
            for (int i = 0; i < all.Count; i++)
            {
                var ctx = all[i];
                if (ctx == null || ctx.Config == null || ctx.Config.Count == 0) continue;
                if (!string.Equals(ctx.ModId, "ModSettingsMod", StringComparison.OrdinalIgnoreCase))
                    return ctx.ModId;
            }
            return all.Count > 0 ? all[0].ModId : "ModSettingsMod";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DisposeRaw()
        {
            UnhookStageKey();
            try { _root?.Dispose(); } catch { }
            _root = null;
            _scrim = null;
            _windowCard = null;
            _chromeHost = null;
            _leftHost = null;
            _rightHost = null;
            _dropdownOverlay = null;
            _dropdownDismiss = null;
            _dropdownCard = null;
            _leftPane = null;
            _rightPane = null;
            _keyCapture = null;
            _built = false;
            _isOpen = false;
            _chromeSig = null;
        }
    }
}
