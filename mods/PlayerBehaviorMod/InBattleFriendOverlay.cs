using System;
using System.Reflection;
using Core;
using Cysharp.Threading.Tasks;
using FairyGUI;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 局内「好友」原生浮层控制器：在战斗 / 观战 / 回放的 ESC 菜单内按独立浮层托管原生 <see cref="FriendPanel"/>，
    /// 避开 <see cref="UIManager.OpenPanel"/> 对 <c>_panelStack</c> 与 <c>BattleInfoPanel</c> 的破坏及大厅 BGM 切换，
    /// 并自动抬升联动打开的好友资料卡（<see cref="AccountInfoWindow"/>）、私聊窗口（<see cref="ChatWindow"/>）等子弹窗层级。
    /// </summary>
    internal sealed class InBattleFriendOverlay
    {
        private sealed class BattleFriendPanel : FriendPanel
        {
            private readonly EventCallback0 _closeButtonCb;
            private GGraph _backdrop;
            private int _targetSortingOrder;
            private bool _sizeHooked;
            private float _lastBackdropW = -1f;
            private float _lastBackdropH = -1f;

            internal BattleFriendPanel(UIPanelConfigure config, Action onCloseRequested)
                : base(config)
            {
                _closeButtonCb = () => onCloseRequested?.Invoke();
            }

            protected override void Create()
            {
                base.Create();
                EnsureBackdrop();
            }

            public override void PlayBGM()
            {
                // 局内打开好友列表保持对局 BGM，不触发大厅配乐。
            }

            public override void Show(params object[] objs)
            {
                base.Show(objs);
                ApplyPresentation(_targetSortingOrder);
                if (ui != null && !ui.isDisposed && ui.btn_Return != null && !ui.btn_Return.isDisposed)
                {
                    ui.btn_Return.onClick.Set(_closeButtonCb);
                }
            }

            internal void ApplyPresentation(int sortingOrder)
            {
                _targetSortingOrder = sortingOrder;
                if (ui == null || ui.isDisposed) return;

                EnsureBackdrop();
                RedrawBackdrop();
                if (ui.sortingOrder != sortingOrder)
                {
                    ui.sortingOrder = sortingOrder;
                }
            }

            private void EnsureBackdrop()
            {
                if (ui == null || ui.isDisposed) return;

                if (_backdrop == null || _backdrop.isDisposed)
                {
                    _backdrop = new GGraph
                    {
                        name = "__CesiumPlayerBehavior_FriendBackdrop",
                        touchable = true
                    };
                }

                if (!ReferenceEquals(_backdrop.parent, ui))
                {
                    ui.AddChildAt(_backdrop, 0);
                    _backdrop.AddRelation(ui, RelationType.Size);
                }
                else if (ui.GetChildIndex(_backdrop) != 0)
                {
                    ui.SetChildIndex(_backdrop, 0);
                }

                if (!_sizeHooked)
                {
                    _sizeHooked = true;
                    ui.onSizeChanged.Add(RedrawBackdrop);
                }
            }

            private void RedrawBackdrop()
            {
                if (_backdrop == null || _backdrop.isDisposed || ui == null || ui.isDisposed) return;
                float w = Math.Max(1f, ui.width > 1f ? ui.width : GRoot.inst.width);
                float h = Math.Max(1f, ui.height > 1f ? ui.height : GRoot.inst.height);
                if (Math.Abs(w - _lastBackdropW) <= 0.5f && Math.Abs(h - _lastBackdropH) <= 0.5f) return;
                _lastBackdropW = w;
                _lastBackdropH = h;
                _backdrop.SetXY(0f, 0f);
                _backdrop.SetSize(w, h);
                _backdrop.DrawRect(w, h, 0, Color.clear, new Color(0.03f, 0.05f, 0.09f, 0.86f));
            }
        }

        private sealed class ModalWindowTrack
        {
            internal readonly FieldInfo Field;
            internal readonly int OrderOffset;
            internal BaseWindow Window;
            internal int SavedOrder;
            internal bool Elevated;

            internal ModalWindowTrack(string fieldName, int orderOffset)
            {
                Field = typeof(UIManager).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
                OrderOffset = orderOffset;
            }
        }

        private readonly ModalWindowTrack[] _modalTracks =
        {
            new ModalWindowTrack("_cachedAccountInfoWindow", 2),
            new ModalWindowTrack("_cachedChatWindow", 4),
            new ModalWindowTrack("_cachedInfoWindow", 5),
            new ModalWindowTrack("_cachedMessageBoxWindow", 6),
            new ModalWindowTrack("_cachedInputWindow", 7),
            new ModalWindowTrack("_playerRenameWindow", 7),
            new ModalWindowTrack("_cachedLoadingTipWindow", 8)
        };

        private BattleFriendPanel _panel;
        private bool _opening;
        private bool _pendingResumeFocus;
        private int _sessionEpoch;
        private UIManager _lastUiManager;
        private SettingInBattleWindow _lastSettingWin;
        private bool _stageKeyHooked;
        private readonly EventCallback1 _stageKeyDownCb;

        internal InBattleFriendOverlay()
        {
            _stageKeyDownCb = OnStageKeyDown;
        }

        internal bool IsOpen
        {
            get { return _opening || _pendingResumeFocus || (_panel != null && _panel.IsOpen()); }
        }

        internal void Open(UIManager uiManager, SettingInBattleWindow settingWin, Action<string> onInfo)
        {
            if (_opening) return;
            if (_panel != null && _panel.IsOpen())
            {
                ApplyOverlayState(uiManager, settingWin);
                return;
            }

            if (uiManager == null || settingWin == null || !settingWin.isShowing)
            {
                return;
            }

            _lastUiManager = uiManager;
            _lastSettingWin = settingWin;
            int epoch = _sessionEpoch;
            OpenAsync(uiManager, settingWin, epoch, onInfo).Forget();
        }

        private async UniTaskVoid OpenAsync(
            UIManager uiManager,
            SettingInBattleWindow settingWin,
            int epoch,
            Action<string> onInfo)
        {
            _opening = true;
            try
            {
                UIPanelConfigure cfg = UIHelper.GetPanelConfig(UIPanelType.Friend);
                if (cfg == null)
                {
                    onInfo?.Invoke("Open in-battle FriendPanel skipped: UIPanelConfigure(Friend) missing.");
                    return;
                }

                if (UIPackage.GetByName("Common_External") == null)
                {
                    await UIPackage.AddPackageAsync("Common_External", string.Empty);
                }
                if (UIPackage.GetByName(cfg.PackageName) == null)
                {
                    await UIPackage.AddPackageAsync(cfg.PackageName, string.Empty);
                }

                if (epoch != _sessionEpoch || settingWin == null || !settingWin.isShowing)
                {
                    return;
                }

                if (_panel == null)
                {
                    _panel = new BattleFriendPanel(cfg, Close);
                }

                int baseOrder = ResolveOverlaySortingOrder(settingWin, cfg);
                _panel.ApplyPresentation(baseOrder);
                _panel.Show();
                ApplyOverlayState(uiManager, settingWin);
            }
            catch (Exception ex)
            {
                onInfo?.Invoke($"Failed to open in-battle FriendPanel: {ex.Message}");
                Close();
            }
            finally
            {
                _opening = false;
            }
        }

        internal void Tick(UIManager uiManager, SettingInBattleWindow settingWin)
        {
            _lastUiManager = uiManager;
            _lastSettingWin = settingWin;

            bool settingShowing = settingWin != null && settingWin.isShowing;
            if (settingShowing)
            {
                try
                {
                    if (uiManager?.currentPanel is BattleInfoPanel battlePanel)
                    {
                        battlePanel.LoseFocus();
                    }
                }
                catch { }
            }

            if (_panel == null || !_panel.IsOpen())
            {
                if (!_opening)
                {
                    UnhookStageKey();
                    if (settingShowing)
                    {
                        ElevateVisibleModals(uiManager, settingWin.sortingOrder);
                    }
                    else
                    {
                        RestoreElevatedModals();
                    }

                    if (_pendingResumeFocus)
                    {
                        _pendingResumeFocus = false;
                        if (settingShowing && !HasAnyChildModalShowing(uiManager))
                        {
                            try { settingWin.ResumeFocus(); } catch { }
                        }
                    }
                }
                return;
            }

            if (!settingShowing)
            {
                Close();
                return;
            }

            ApplyOverlayState(uiManager, settingWin);
        }

        internal void Close()
        {
            _pendingResumeFocus = false;
            CloseInternal(deferResumeFocus: false, allowResumeFocus: true);
        }

        internal void Reset()
        {
            _sessionEpoch++;
            _opening = false;
            _pendingResumeFocus = false;
            CloseInternal(deferResumeFocus: false, allowResumeFocus: false);
            _lastUiManager = null;
            _lastSettingWin = null;
        }

        private void CloseInternal(bool deferResumeFocus, bool allowResumeFocus)
        {
            UnhookStageKey();

            if (_panel != null && _panel.IsOpen())
            {
                try
                {
                    _panel.Close();
                }
                catch { }
            }

            RestoreElevatedModals();

            if (deferResumeFocus)
            {
                _pendingResumeFocus = true;
                return;
            }

            if (allowResumeFocus && _lastSettingWin != null && _lastSettingWin.isShowing && !HasAnyChildModalShowing(_lastUiManager))
            {
                try
                {
                    _lastSettingWin.ResumeFocus();
                }
                catch { }
            }
        }

        private void ApplyOverlayState(UIManager uiManager, SettingInBattleWindow settingWin)
        {
            if (_panel == null || !_panel.IsOpen()) return;

            int baseOrder = ResolveOverlaySortingOrder(settingWin, _panel.config);
            _panel.ApplyPresentation(baseOrder);
            ElevateVisibleModals(uiManager, baseOrder);

            if (!HasAnyChildModalShowing(uiManager))
            {
                try
                {
                    settingWin.LoseFocus();
                }
                catch { }
            }

            HookStageKey();
        }

        private static int ResolveOverlaySortingOrder(SettingInBattleWindow settingWin, UIPanelConfigure cfg)
        {
            int settingOrder = settingWin != null ? settingWin.sortingOrder : 0;
            int cfgOrder = cfg != null ? cfg.Layer : 0;
            return Math.Max(cfgOrder, settingOrder + 2);
        }

        private void ElevateVisibleModals(UIManager uiManager, int baseOrder)
        {
            if (uiManager == null) return;

            for (int i = 0; i < _modalTracks.Length; i++)
            {
                ModalWindowTrack track = _modalTracks[i];
                BaseWindow win = null;
                if (track.Field != null)
                {
                    try { win = track.Field.GetValue(uiManager) as BaseWindow; } catch { win = null; }
                }

                if (win != null && !win.isDisposed && win.isShowing)
                {
                    if (!track.Elevated || !ReferenceEquals(track.Window, win))
                    {
                        RestoreSlot(track);
                        track.Window = win;
                        track.SavedOrder = win.sortingOrder;
                        track.Elevated = true;
                    }

                    int minOrder = baseOrder + track.OrderOffset;
                    if (win.sortingOrder < minOrder)
                    {
                        win.sortingOrder = minOrder;
                    }
                }
                else if (track.Elevated)
                {
                    RestoreSlot(track);
                }
            }
        }

        private void RestoreElevatedModals()
        {
            for (int i = 0; i < _modalTracks.Length; i++)
            {
                RestoreSlot(_modalTracks[i]);
            }
        }

        private static void RestoreSlot(ModalWindowTrack track)
        {
            if (!track.Elevated) return;
            if (track.Window != null && !track.Window.isDisposed)
            {
                try
                {
                    track.Window.sortingOrder = track.SavedOrder;
                }
                catch { }
            }
            track.Window = null;
            track.SavedOrder = 0;
            track.Elevated = false;
        }

        private bool HasAnyChildModalShowing(UIManager uiManager)
        {
            if (uiManager == null) return false;
            for (int i = 0; i < _modalTracks.Length; i++)
            {
                ModalWindowTrack track = _modalTracks[i];
                if (track.Field == null) continue;
                try
                {
                    BaseWindow win = track.Field.GetValue(uiManager) as BaseWindow;
                    if (win != null && !win.isDisposed && win.isShowing)
                    {
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        private void HookStageKey()
        {
            if (_stageKeyHooked) return;
            Stage stage = Stage.inst;
            if (stage == null) return;
            stage.onKeyDown.Add(_stageKeyDownCb);
            _stageKeyHooked = true;
        }

        private void UnhookStageKey()
        {
            if (!_stageKeyHooked) return;
            Stage stage = Stage.inst;
            if (stage != null)
            {
                stage.onKeyDown.Remove(_stageKeyDownCb);
            }
            _stageKeyHooked = false;
        }

        private void OnStageKeyDown(EventContext context)
        {
            if (context == null || context.inputEvent == null) return;
            if (context.inputEvent.keyCode != KeyCode.Escape) return;
            if (_panel == null || !_panel.IsOpen()) return;
            if (HasAnyChildModalShowing(_lastUiManager)) return;

            context.StopPropagation();
            CloseInternal(deferResumeFocus: true, allowResumeFocus: true);
        }
    }
}
