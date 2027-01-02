using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Logging;
using Core;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace ModSettingsMod.Integration
{
    /// <summary>
    /// 在游戏原生 <see cref="SettingWindow"/> 打开时无损注入「模组设置」入口按钮。
    /// 样式与层级对齐底栏 <see cref="UISettingWindow.btn_UID"/> / <see cref="UISettingWindow.btn_Exit"/>，
    /// 不修改原生 tabList 的项数与 tab 控制器索引。
    /// </summary>
    internal sealed class NativeSettingsHook
    {
        private const string InjectedName = "__CesiumModSettings_EntryBtn";

        private static readonly Color PinkNormal = new Color(1f, 0.1686f, 0.5686f, 1f);
        private static readonly Color PinkHover = new Color(1f, 0.30f, 0.65f, 1f);
        private static readonly Color PinkPressed = new Color(0.86f, 0.12f, 0.47f, 1f);
        private static readonly Color ShadowColor = new Color(0.08f, 0.04f, 0.16f, 0.24f);

        private static readonly FieldInfo CachedSettingWindowField =
            typeof(UIManager).GetField("_cachedSettingWindow", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CachedSettingInBattleField =
            typeof(UIManager).GetField("_cachedSettingInBattle", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CachedSinglePlayerSettingInBattleField =
            typeof(UIManager).GetField("_cachedSinglePlayerSettingInBattleWindow", BindingFlags.Instance | BindingFlags.NonPublic);

        private readonly ModLogger _log;
        private readonly Action _onOpenRequested;

        private UISettingWindow _attachedUi;
        private GComponent _entryBtn;
        private GGraph _shadowGraph;
        private GGraph _bodyGraph;
        private GGraph _capGraph;
        private GTextField _badgeLabel;
        private GTextField _titleLabel;
        private string _lastLabel;
        private bool _hovered;
        private bool _pressed;
        private float _lastW;
        private float _lastH;
        private bool _lastBottomMode;
        private int _lastTintState = -1;
        private bool _typographySynced;
        private bool _handlingClick;
        private bool _warnedOnce;

        internal NativeSettingsHook(ModLogger log, Action onOpenRequested)
        {
            _log = log;
            _onOpenRequested = onOpenRequested;
        }

        internal void Tick(bool enabled, string buttonLabel)
        {
            if (!enabled)
            {
                RemoveInjected();
                return;
            }

            try
            {
                TickRaw(buttonLabel);
            }
            catch (Exception e)
            {
                if (!_warnedOnce)
                {
                    _warnedOnce = true;
                    _log?.Warn("原生设置入口同步失败（已忽略，不影响快捷键打开）: " + e.Message);
                }
            }
        }

        internal void Release()
        {
            try { RemoveInjectedRaw(); }
            catch { }
        }

        private void RemoveInjected()
        {
            try { RemoveInjectedRaw(); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void TickRaw(string buttonLabel)
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance)
            {
                RemoveInjectedRaw();
                return;
            }

            if (CachedSettingWindowField == null) return;
            var uiMgr = SimpleSingletonProvider<UIManager>.inst;
            if (uiMgr == null) return;

            var window = CachedSettingWindowField.GetValue(uiMgr) as SettingWindow;
            if (window == null || window.isDisposed || !window.isShowing)
            {
                RemoveInjectedRaw();
                return;
            }

            var ui = window.contentPane as UISettingWindow;
            if (ui == null || ui.isDisposed)
            {
                RemoveInjectedRaw();
                return;
            }

            if (!ReferenceEquals(_attachedUi, ui) || !HasAliveButton())
            {
                RemoveInjectedRaw();
                AttachToWindow(ui, window, buttonLabel);
            }
            else if (!string.Equals(_lastLabel, buttonLabel, StringComparison.Ordinal))
            {
                UpdateButtonLabel(buttonLabel);
            }

            PositionButton(ui);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool HasAliveButton()
        {
            return _entryBtn != null && !_entryBtn.isDisposed && _entryBtn.parent != null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void AttachToWindow(UISettingWindow ui, SettingWindow window, string buttonLabel)
        {
            _attachedUi = ui;
            _lastLabel = buttonLabel;
            _hovered = false;
            _pressed = false;
            _lastW = 0f;
            _lastH = 0f;
            _lastBottomMode = false;
            _lastTintState = -1;
            _typographySynced = false;
            _handlingClick = false;

            var btn = new GComponent { name = InjectedName, opaque = true, touchable = true };
            var shadow = new GGraph { touchable = false };
            var body = new GGraph { touchable = true };
            var cap = new GGraph { touchable = false };

            var badge = new GTextField
            {
                touchable = false,
                text = "MOD",
                autoSize = AutoSizeType.Shrink,
                singleLine = true,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle
            };
            var badgeFmt = badge.textFormat;
            badgeFmt.size = 24;
            badgeFmt.bold = true;
            badgeFmt.color = PinkNormal;
            badgeFmt.outline = 0f;
            badgeFmt.shadowOffset = Vector2.zero;
            badge.textFormat = badgeFmt;

            var title = new GTextField
            {
                touchable = false,
                text = buttonLabel ?? string.Empty,
                autoSize = AutoSizeType.Shrink,
                singleLine = true,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle
            };
            var titleFmt = title.textFormat;
            titleFmt.size = 28;
            titleFmt.bold = true;
            titleFmt.color = Color.white;
            titleFmt.outline = 0f;
            titleFmt.shadowOffset = Vector2.zero;
            title.textFormat = titleFmt;

            btn.AddChild(shadow);
            btn.AddChild(body);
            btn.AddChild(cap);
            btn.AddChild(badge);
            btn.AddChild(title);

            btn.onRollOver.Add((EventContext _) =>
            {
                _hovered = true;
                RefreshButtonVisualState();
            });
            btn.onRollOut.Add((EventContext _) =>
            {
                _hovered = false;
                _pressed = false;
                RefreshButtonVisualState();
            });
            btn.onTouchBegin.Add((EventContext ctx) =>
            {
                ctx.StopPropagation();
                _pressed = true;
                RefreshButtonVisualState();
            });
            btn.onTouchEnd.Add((EventContext _) =>
            {
                _pressed = false;
                RefreshButtonVisualState();
            });
            btn.onClick.Set((EventContext ctx) =>
            {
                ctx.StopPropagation();
                HandleEntryClick(window);
            });

            ui.AddChild(btn);
            _entryBtn = btn;
            _shadowGraph = shadow;
            _bodyGraph = body;
            _capGraph = cap;
            _badgeLabel = badge;
            _titleLabel = title;

            PositionButton(ui);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RefreshButtonVisualState()
        {
            if (_entryBtn == null || _entryBtn.isDisposed || _attachedUi == null || _attachedUi.isDisposed)
                return;
            PositionButton(_attachedUi);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void UpdateButtonLabel(string label)
        {
            _lastLabel = label;
            if (_titleLabel != null && !_titleLabel.isDisposed)
                _titleLabel.text = label ?? string.Empty;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void GetVisualRect(GObject obj, out float x, out float y, out float w, out float h)
        {
            w = obj.actualWidth;
            h = obj.actualHeight;
            x = obj.x - (obj.pivotAsAnchor ? obj.pivotX * w : 0f);
            y = obj.y - (obj.pivotAsAnchor ? obj.pivotY * h : 0f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PositionButton(UISettingWindow ui)
        {
            if (_entryBtn == null || _entryBtn.isDisposed) return;

            bool hasUid = ui.btn_UID != null && !ui.btn_UID.isDisposed && ui.btn_UID.visible;
            bool hasExit = ui.btn_Exit != null && !ui.btn_Exit.isDisposed && ui.btn_Exit.visible;
            bool hasReturn = ui.btn_Return != null && !ui.btn_Return.isDisposed && ui.btn_Return.visible;

            float uidX = 0f, uidY = 0f, uidW = 0f, uidH = 0f;
            float exitX = 0f, exitY = 0f, exitW = 0f, exitH = 0f;
            if (hasUid) GetVisualRect(ui.btn_UID, out uidX, out uidY, out uidW, out uidH);
            if (hasExit) GetVisualRect(ui.btn_Exit, out exitX, out exitY, out exitW, out exitH);

            bool isBottomTab = false;
            GObject refBtn = null;
            float targetX = 300f;
            float targetY = 20f;
            float targetW = 220f;
            float targetH = 52f;
            bool placed = false;

            if (hasUid && hasExit)
            {
                float uidRight = uidX + uidW;
                float gap = exitX - uidRight;
                if (gap >= 170f)
                {
                    isBottomTab = true;
                    refBtn = ui.btn_Exit;
                    targetH = exitH;
                    targetY = exitY;
                    float refW = Math.Min(exitW, uidW) * 0.92f;
                    float maxFitW = gap >= 220f ? gap - 44f : gap - 24f;
                    targetW = Math.Min(Math.Max(210f, Math.Min(300f, refW)), maxFitW);
                    targetW = Math.Max(150f, targetW);
                    targetX = uidRight + (gap - targetW) * 0.5f;
                    placed = true;
                }
            }

            if (!placed && hasUid && !hasExit)
            {
                isBottomTab = true;
                refBtn = ui.btn_UID;
                targetH = uidH;
                targetY = uidY;
                targetW = Math.Min(290f, Math.Max(210f, uidW * 0.90f));
                targetX = uidX + uidW + 24f;
                placed = true;
            }

            if (!placed && hasExit && !hasUid)
            {
                isBottomTab = true;
                refBtn = ui.btn_Exit;
                targetH = exitH;
                targetY = exitY;
                targetW = Math.Min(290f, Math.Max(210f, exitW * 0.90f));
                targetX = Math.Max(20f, exitX - targetW - 24f);
                placed = true;
            }

            if (!placed)
            {
                isBottomTab = false;
                refBtn = null;
                if (hasReturn)
                {
                    GetVisualRect(ui.btn_Return, out float retX, out float retY, out float retW, out float retH);
                    targetW = 220f;
                    targetH = Math.Max(46f, Math.Min(60f, retH));
                    targetX = retX + retW + 16f;
                    targetY = retY + (retH - targetH) * 0.5f;
                }
            }

            float hoverOffsetY = isBottomTab ? (_pressed ? 3f : (_hovered ? 2f : 0f)) : 0f;
            _entryBtn.SetXY(targetX, targetY + hoverOffsetY);
            _entryBtn.SetSize(targetW, targetH);
            _entryBtn.visible = true;
            if (isBottomTab && refBtn != null)
            {
                _entryBtn.alpha = Math.Max(0.25f, refBtn.alpha);
                _entryBtn.touchable = true;
            }
            else
            {
                _entryBtn.alpha = 1f;
                _entryBtn.touchable = true;
            }

            GTextField exitTf = (ui.btn_Exit != null && !ui.btn_Exit.isDisposed) ? ui.btn_Exit.GetTextField() : null;
            GTextField uidValTf = (ui.btn_UID != null && !ui.btn_UID.isDisposed) ? ui.btn_UID.txt_Uid : null;
            GTextField uidTagTf = (ui.btn_UID != null && !ui.btn_UID.isDisposed) ? ui.btn_UID.uid : null;
            GTextField mainRefTf = exitTf ?? uidValTf;
            GTextField badgeRefTf = uidTagTf ?? mainRefTf;

            if (!_typographySynced && (mainRefTf != null || badgeRefTf != null))
            {
                if (mainRefTf != null && _titleLabel != null && !_titleLabel.isDisposed)
                {
                    var srcFmt = mainRefTf.textFormat;
                    var dstFmt = _titleLabel.textFormat;
                    dstFmt.font = srcFmt.font;
                    if (srcFmt.size > 0) dstFmt.size = srcFmt.size;
                    dstFmt.bold = srcFmt.bold;
                    dstFmt.color = Color.white;
                    dstFmt.outline = 0f;
                    dstFmt.shadowOffset = Vector2.zero;
                    _titleLabel.textFormat = dstFmt;
                    _titleLabel.verticalAlign = mainRefTf.verticalAlign;
                }

                if (badgeRefTf != null && _badgeLabel != null && !_badgeLabel.isDisposed)
                {
                    var srcFmt = badgeRefTf.textFormat;
                    var dstFmt = _badgeLabel.textFormat;
                    dstFmt.font = srcFmt.font;
                    if (srcFmt.size > 0)
                    {
                        dstFmt.size = ReferenceEquals(badgeRefTf, mainRefTf)
                            ? (int)Math.Max(18f, Math.Round(srcFmt.size * 0.85f))
                            : srcFmt.size;
                    }
                    dstFmt.bold = srcFmt.bold;
                    dstFmt.color = PinkNormal;
                    dstFmt.outline = 0f;
                    dstFmt.shadowOffset = Vector2.zero;
                    _badgeLabel.textFormat = dstFmt;
                    _badgeLabel.verticalAlign = badgeRefTf.verticalAlign;
                }

                _typographySynced = mainRefTf != null;
            }

            int tintState = _pressed ? 2 : (_hovered ? 1 : 0);
            bool needsRedraw =
                Math.Abs(_lastW - targetW) > 0.5f ||
                Math.Abs(_lastH - targetH) > 0.5f ||
                _lastBottomMode != isBottomTab ||
                _lastTintState != tintState;

            if (needsRedraw)
            {
                _lastW = targetW;
                _lastH = targetH;
                _lastBottomMode = isBottomTab;
                _lastTintState = tintState;

                const float shadowOff = 4f;
                float bodyH = Math.Max(32f, targetH - shadowOff);
                float botR = Math.Min(24f, Math.Max(14f, bodyH * 0.36f));
                float topR = isBottomTab ? 0f : Math.Min(16f, bodyH * 0.35f);
                float capW = (float)Math.Round(Math.Max(60f, Math.Min(86f, targetW * 0.27f)));
                Color pink = _pressed ? PinkPressed : (_hovered ? PinkHover : PinkNormal);

                if (_shadowGraph != null && !_shadowGraph.isDisposed)
                {
                    _shadowGraph.SetXY(0f, shadowOff);
                    _shadowGraph.DrawRoundRect(targetW, bodyH, ShadowColor, new[] { topR, topR, botR, botR });
                }

                if (_bodyGraph != null && !_bodyGraph.isDisposed)
                {
                    _bodyGraph.SetXY(0f, 0f);
                    _bodyGraph.DrawRoundRect(targetW, bodyH, pink, new[] { topR, topR, botR, botR });
                }

                if (_capGraph != null && !_capGraph.isDisposed)
                {
                    _capGraph.SetXY(0f, 0f);
                    _capGraph.DrawRoundRect(capW, bodyH, Color.white, new[] { topR, 0f, botR, 0f });
                }

                float titleY = 0f;
                float titleH = bodyH;
                if (isBottomTab && mainRefTf != null && mainRefTf.height > 10f && mainRefTf.y >= -4f && mainRefTf.y + mainRefTf.height <= targetH + 8f)
                {
                    titleY = mainRefTf.y;
                    titleH = mainRefTf.height;
                }

                float badgeY = titleY;
                float badgeH = titleH;
                if (isBottomTab && uidTagTf != null && uidTagTf.height > 10f && uidTagTf.y >= -4f && uidTagTf.y + uidTagTf.height <= targetH + 8f)
                {
                    badgeY = uidTagTf.y;
                    badgeH = uidTagTf.height;
                }

                if (_badgeLabel != null && !_badgeLabel.isDisposed)
                {
                    var bf = _badgeLabel.textFormat;
                    bf.color = pink;
                    _badgeLabel.textFormat = bf;
                    _badgeLabel.SetXY(4f, badgeY);
                    _badgeLabel.SetSize(Math.Max(20f, capW - 8f), badgeH);
                }

                if (_titleLabel != null && !_titleLabel.isDisposed)
                {
                    _titleLabel.SetXY(capW + 10f, titleY);
                    _titleLabel.SetSize(Math.Max(40f, targetW - capW - 20f), titleH);
                }
            }

            if (isBottomTab)
            {
                int anchorIdx = -1;
                if (ui.btn_UID != null && !ui.btn_UID.isDisposed && ui.btn_UID.parent == ui)
                    anchorIdx = Math.Max(anchorIdx, ui.GetChildIndex(ui.btn_UID));
                if (ui.btn_Exit != null && !ui.btn_Exit.isDisposed && ui.btn_Exit.parent == ui)
                    anchorIdx = Math.Max(anchorIdx, ui.GetChildIndex(ui.btn_Exit));

                if (anchorIdx >= 0)
                {
                    int curIdx = ui.GetChildIndex(_entryBtn);
                    int targetIdx = curIdx > anchorIdx ? anchorIdx + 1 : anchorIdx;
                    if (curIdx != targetIdx)
                        ui.SetChildIndex(_entryBtn, targetIdx);
                }
            }
            else
            {
                int minOverlayIdx = -1;
                GObject[] overlays = new GObject[] { ui.loader_bg_detail, ui.com_Detail, ui.com_ButtonBinding_Win };
                for (int i = 0; i < overlays.Length; i++)
                {
                    GObject ov = overlays[i];
                    if (ov == null || ov.isDisposed || ov.parent != ui) continue;
                    int idx = ui.GetChildIndex(ov);
                    if (idx >= 0 && (minOverlayIdx < 0 || idx < minOverlayIdx))
                        minOverlayIdx = idx;
                }

                int curIdx = ui.GetChildIndex(_entryBtn);
                if (minOverlayIdx >= 0)
                {
                    if (curIdx > minOverlayIdx)
                        ui.SetChildIndex(_entryBtn, minOverlayIdx);
                }
                else
                {
                    int topIdx = ui.numChildren - 1;
                    if (topIdx >= 0 && curIdx != topIdx)
                        ui.SetChildIndex(_entryBtn, topIdx);
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleEntryClick(SettingWindow window)
        {
            if (_handlingClick) return;
            _handlingClick = true;
            try
            {
                _hovered = false;
                _pressed = false;
                ModSettingsMod.UI.UiWidgets.PlayClickSound();
                try
                {
                    if (_attachedUi != null && !_attachedUi.isDisposed)
                        _attachedUi.SetCut_in?.Stop();
                }
                catch { }
                TryHideWindowSafe(window);
                TryHideInBattleSettingsSafe();
                _onOpenRequested?.Invoke();
            }
            finally
            {
                _handlingClick = false;
            }
        }

        private static void TryHideWindowSafe(BaseWindow window)
        {
            if (window == null) return;
            try
            {
                TryHideWindowRaw(window);
            }
            catch
            {
                try { TryHideFallbackRaw(window); } catch { }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TryHideWindowRaw(BaseWindow window)
        {
            if (!window.isDisposed && window.isShowing)
                window.HideImmediately();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TryHideFallbackRaw(BaseWindow window)
        {
            if (!window.isDisposed && window.isShowing)
                window.Hide();
        }

        private static void TryHideInBattleSettingsSafe()
        {
            try
            {
                TryHideInBattleSettingsRaw();
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TryHideInBattleSettingsRaw()
        {
            if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
            var uiMgr = SimpleSingletonProvider<UIManager>.inst;
            if (uiMgr == null) return;

            if (CachedSettingInBattleField != null)
                TryHideWindowSafe(CachedSettingInBattleField.GetValue(uiMgr) as BaseWindow);
            if (CachedSinglePlayerSettingInBattleField != null)
                TryHideWindowSafe(CachedSinglePlayerSettingInBattleField.GetValue(uiMgr) as BaseWindow);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RemoveInjectedRaw()
        {
            if (_entryBtn != null)
            {
                if (!_entryBtn.isDisposed) _entryBtn.Dispose();
                _entryBtn = null;
            }
            _shadowGraph = null;
            _bodyGraph = null;
            _capGraph = null;
            _badgeLabel = null;
            _titleLabel = null;
            _attachedUi = null;
            _lastLabel = null;
            _hovered = false;
            _pressed = false;
            _lastW = 0f;
            _lastH = 0f;
            _lastBottomMode = false;
            _lastTintState = -1;
            _typographySynced = false;
            _handlingClick = false;
        }
    }
}
