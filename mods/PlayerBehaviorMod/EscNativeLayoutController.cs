using System;
using System.Collections.Generic;
using FairyGUI;
using UI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 在不替换 <c>SettingInBattleWindow.contentPane</c>、不拆解 <c>GGroup</c>、不改动原版按钮事件与可见性的前提下，
    /// 原地重写局内 ESC 界面布局与高对比度漫画风外框，并在停用/卸载时完整无损还原所有原版控件状态。
    /// </summary>
    internal sealed class EscNativeLayoutController
    {
        private const string ChromeName = "__CesiumPlayerBehavior_EscChrome";

        // 午夜钴蓝三阶光感色板（与原版品红/深蓝按钮及亮绿/金色强调呼应）
        private static readonly Color HubShellFill = new Color(0.095f, 0.125f, 0.200f, 0.97f);   // #182033
        private static readonly Color HubOuterBorder = new Color(0.24f, 0.52f, 0.96f, 0.85f);   // #3D85F5
        private static readonly Color HubInnerRim = new Color(0.03f, 0.04f, 0.07f, 0.98f);
        private static readonly Color HeaderBgFill = new Color(0.12f, 0.165f, 0.27f, 0.98f);    // #1F2A45
        private static readonly Color HeaderStripePink = new Color(1.00f, 0.17f, 0.57f, 0.98f); // #FF2B91
        private static readonly Color HeaderStripeBlue = new Color(0.20f, 0.40f, 1.00f, 0.98f); // #3265FF
        private static readonly Color HeaderStripeLime = new Color(0.64f, 0.98f, 0.23f, 0.98f); // #A4FB3B

        private static readonly Color RailFill = new Color(0.115f, 0.155f, 0.245f, 0.98f);      // #1D273E
        private static readonly Color RailBorder = new Color(0.04f, 0.055f, 0.09f, 0.98f);
        private static readonly Color MuteCardFill = new Color(0.155f, 0.21f, 0.33f, 0.98f);    // #273654
        private static readonly Color MuteCardBorder = new Color(0.05f, 0.07f, 0.11f, 0.98f);
        private static readonly Color WatchBgFill = new Color(0.16f, 0.24f, 0.39f, 0.98f);
        private static readonly Color WatchBgBorder = new Color(0.36f, 0.64f, 0.98f, 0.90f);

        private static readonly Color SummaryCardFill = new Color(0.085f, 0.115f, 0.19f, 0.96f);
        private static readonly Color SummaryCardBorder = new Color(0.22f, 0.36f, 0.58f, 0.78f);
        private static readonly Color SummaryTopAccent = new Color(0.26f, 0.56f, 0.98f, 0.95f);
        private static readonly Color HotkeyPillBg = new Color(0.15f, 0.21f, 0.34f, 0.96f);

        private static readonly Color RoundBadgeFill = new Color(1.00f, 0.72f, 0.18f, 1.00f);  // 暖金
        private static readonly Color RoundTextColor = new Color(0.07f, 0.09f, 0.14f, 1.00f);
        private static readonly Color BadgeBorder = new Color(0.04f, 0.055f, 0.09f, 0.98f);
        private static readonly Color ModePveFill = new Color(0.09f, 0.64f, 0.42f, 1.00f);
        private static readonly Color ModePvpFill = new Color(0.91f, 0.24f, 0.46f, 1.00f);
        private static readonly Color ModeWatchFill = new Color(0.19f, 0.42f, 1.00f, 1.00f);
        private static readonly Color ModeReplayFill = new Color(0.49f, 0.30f, 1.00f, 1.00f);

        private static readonly Color HeaderTitleColor = new Color(0.96f, 0.98f, 1.00f, 1.00f);
        private static readonly Color SectionCaptionColor = new Color(0.75f, 0.84f, 0.97f, 0.98f);
        private static readonly Color SectionAccentColor = new Color(0.32f, 0.64f, 1.00f, 0.98f);
        private static readonly Color SummaryBodyColor = new Color(0.84f, 0.90f, 0.98f, 0.96f);
        private static readonly Color MutedTextColor = new Color(0.68f, 0.76f, 0.88f, 0.95f);
        private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.12f);
        private static readonly Color ModeToggleBtnBg = new Color(0.165f, 0.235f, 0.365f, 0.98f);

        private sealed class NativeTransformSnapshot
        {
            internal float X;
            internal float Y;
            internal float Width;
            internal float Height;
            internal float ScaleX;
            internal float ScaleY;
            internal float Alpha;
        }

        private UISettingInBattleWindow _targetUi;
        private readonly Dictionary<GObject, NativeTransformSnapshot> _snapshots = new Dictionary<GObject, NativeTransformSnapshot>(20);
        private bool _hasListSnapshot;
        private ListLayoutType _origListLayout;
        private int _origListColGap;
        private int _origListLineGap;
        private int _origListColCount;
        private AlignType _origListAlign;
        private VertAlignType _origListVertAlign;
        private bool _origListAutoResizeItem;
        private bool _hasTipFormat;
        private TextFormat _origTipFormat;
        private AlignType _origTipAlign;
        private VertAlignType _origTipVertAlign;
        private AutoSizeType _origTipAutoSize;
        private bool _hasCodeFormat;
        private TextFormat _origCodeFormat;
        private AlignType _origCodeAlign;
        private VertAlignType _origCodeVertAlign;
        private AutoSizeType _origCodeAutoSize;
        private bool _origCodeSingleLine;

        private GObject _legacyMuteBg;
        private GObject _legacyCodeBg;

        private GComponent _chrome;
        private GImage _shadowImg;
        private GGraph _hubRim;
        private NativeUiKit.ComicBox _hubShell;
        private GGraph _headerBg;
        private GGraph _headerStripePink;
        private GGraph _headerStripeBlue;
        private GGraph _headerStripeLime;
        private GTextField _headerTitle;
        private NativeUiKit.ComicBox _roundBadge;
        private GTextField _roundText;
        private NativeUiKit.ComicBox _modeBadge;
        private GTextField _modeText;
        private NativeUiKit.ComicBox _watchCodeBg;
        private NativeUiKit.ComicBox _railBg;
        private NativeUiKit.ComicBox _muteCardBg;
        private GGraph _railDivider;
        private GGraph _railCaptionAccent;
        private GTextField _railCaption;

        private NativeUiKit.ComicBox _railSummaryCard;
        private GGraph _railSummaryAccent;
        private GTextField _railSummaryTitle;
        private GTextField _railSummaryBody;
        private GGraph _railHotkeyBg;
        private GTextField _railHotkeyText;
        private GButton _friendsBtn;
        private NativeUiKit.NativePillButton _friendsFallbackPill;
        private Action _onFriendsClick;
        private string _friendsLabel;
        private NativeUiKit.NativePillButton _modeToggleBtn;
        private Action _onToggleClassicClick;

        private string _appliedLayoutSig;
        private bool _wasHidden = true;

        internal bool IsApplied
        {
            get { return _targetUi != null && _chrome != null && !_chrome.isDisposed; }
        }

        internal void OnWindowHidden()
        {
            _wasHidden = true;
        }

        internal void Apply(
            UISettingInBattleWindow ui,
            EscHubLayout layout,
            bool isWatcher,
            bool isReplay,
            int currentRound,
            string modeBadgeLabel,
            string modeKind,
            string headerTitle,
            string railCaption,
            string friendsBtnLabel,
            Action onFriendsClick,
            string modeToggleLabel,
            Action onToggleClassicClick,
            string quickSummaryTitle,
            string quickSummaryBody,
            string hotkeyHintText,
            string fontName)
        {
            if (ui == null || ui.isDisposed) return;

            if (!ReferenceEquals(_targetUi, ui))
            {
                Restore();
                CaptureSnapshot(ui);
                EnsureChrome(ui);
            }

            if (_chrome == null || _chrome.isDisposed) return;

            EnsureFriendsButton(ui, friendsBtnLabel, onFriendsClick, fontName);
            EnsureModeToggleButton(ui, onToggleClassicClick);

            // CutIn 会在每次打开时重播并重置子控件位移/透明度，必须在放置前停止到终态。
            bool cutInWasPlaying = false;
            try
            {
                if (ui.CutIn != null && ui.CutIn.playing)
                {
                    ui.CutIn.Stop(setToComplete: true, processCallback: false);
                    cutInWasPlaying = true;
                }
            }
            catch { }

            bool justOpened = _wasHidden;
            _wasHidden = false;

            bool showWatchCode = ui.showWatchCode != null && ui.showWatchCode.selectedIndex == 1;
            int lockCount = ui.list_lockExpression != null ? ui.list_lockExpression.numItems : 0;
            bool hasLockItems = ui.list_lockExpression != null && ui.list_lockExpression.visible && lockCount > 0;
            bool dockMuteInRail = !isReplay && hasLockItems;
            int actionMask = ComputeVisibleActionMask(ui, isWatcher);
            string sig = BuildLayoutSignature(
                layout,
                isWatcher,
                isReplay,
                showWatchCode,
                dockMuteInRail,
                lockCount,
                actionMask,
                currentRound,
                modeKind,
                headerTitle,
                modeToggleLabel);

            // 仅在首次打开、CutIn 重播、或布局/显隐签名变化时重排原生控件位置与缩放，
            // 避免空闲帧覆盖 GButton 按压缩放动画 (_downEffect == 2)。
            if (justOpened || cutInWasPlaying || !string.Equals(_appliedLayoutSig, sig, StringComparison.Ordinal))
            {
                _appliedLayoutSig = sig;
                ResolveLockItemSize(ui.list_lockExpression, out float muteItemW, out float muteItemH);
                ApplyChromeGeometry(
                    layout,
                    showWatchCode,
                    dockMuteInRail,
                    lockCount,
                    muteItemW,
                    muteItemH,
                    currentRound,
                    modeBadgeLabel,
                    modeKind,
                    headerTitle,
                    railCaption,
                    modeToggleLabel,
                    onToggleClassicClick != null,
                    fontName);
                float buttonsBottomY = ApplyNativeControlsLayout(
                    ui,
                    layout,
                    isWatcher,
                    isReplay,
                    showWatchCode,
                    dockMuteInRail,
                    lockCount,
                    muteItemW,
                    muteItemH,
                    fontName);
                LayoutRailSummaryCard(layout, buttonsBottomY);
            }

            // 实时更新左侧速览文本（不触碰原生按钮坐标/缩放）
            UpdateRailSummaryText(quickSummaryTitle, quickSummaryBody, hotkeyHintText, fontName);

            // 关键修复：BaseWindow.BgLoader 会插入到 index 0，使原版 n37 蒙版位于 index 1。
            // 必须将 _chrome 放到 n37 的正上方（n37Index + 1），才能避免 Hub 被全屏黑幕整体压暗，
            // 同时依然严格位于 n62 / list_lockExpression / txt_Tip / 所有按钮下方。
            EnsureChromeZOrder(ui);
            SyncInteractiveTouchability(ui, dockMuteInRail);

            _chrome.visible = true;
        }

        internal void Restore()
        {
            if (_targetUi != null && !_targetUi.isDisposed)
            {
                foreach (KeyValuePair<GObject, NativeTransformSnapshot> kv in _snapshots)
                {
                    GObject obj = kv.Key;
                    NativeTransformSnapshot snap = kv.Value;
                    if (obj == null || obj.isDisposed) continue;
                    try
                    {
                        obj.SetScale(snap.ScaleX, snap.ScaleY);
                        if (snap.Width > 0f && snap.Height > 0f)
                        {
                            obj.SetSize(snap.Width, snap.Height);
                        }
                        obj.SetXY(snap.X, snap.Y);
                        obj.alpha = snap.Alpha;
                    }
                    catch { }
                }

                // 不回写快照时的 touchable：若切换/开启发生在 GeneralFadeIn 0.3s 锁输入期间，
                // snap.Touchable 会被记成 false，导致按钮在还原后永久失灵。改为始终跟随当前窗口交互状态。
                try
                {
                    bool interactive = _targetUi.touchableChildes;
                    SetTouchableSafe(_legacyMuteBg, false);
                    SetTouchableSafe(_legacyCodeBg, false);
                    SetTouchableSafe(_targetUi.list_lockExpression, interactive);
                    SetTouchableSafe(_targetUi.btn_Continue, interactive);
                    SetTouchableSafe(_targetUi.btn_Copy, interactive);
                    SetTouchableSafe(_targetUi.btn_MonsterLibrary, interactive);
                    SetTouchableSafe(_targetUi.btn_OpenSetting, interactive);
                    SetTouchableSafe(_targetUi.btn_LeaveRoom, interactive);
                    SetTouchableSafe(_targetUi.btn_QuitGame, interactive);
                    SetTouchableSafe(_targetUi.btn_AudienceMonsterLibrary, interactive);
                    SetTouchableSafe(_targetUi.btn_AudienceOpenSetting, interactive);
                    SetTouchableSafe(_targetUi.btn_AudienceLeaveRoom, interactive);
                    SetTouchableSafe(_targetUi.btn_AudienceQuitGame, interactive);
                }
                catch { }

                if (_hasListSnapshot && _targetUi.list_lockExpression != null && !_targetUi.list_lockExpression.isDisposed)
                {
                    try
                    {
                        GList list = _targetUi.list_lockExpression;
                        list.autoResizeItem = _origListAutoResizeItem;
                        ResetListChildren(list);
                        list.layout = _origListLayout;
                        list.columnGap = _origListColGap;
                        list.lineGap = _origListLineGap;
                        list.columnCount = _origListColCount;
                        list.align = _origListAlign;
                        list.verticalAlign = _origListVertAlign;
                        if (list.scrollPane != null)
                        {
                            list.scrollPane.SetPosX(0f, false);
                            list.scrollPane.SetPosY(0f, false);
                        }
                        list.EnsureBoundsCorrect();
                    }
                    catch { }
                }

                if (_hasTipFormat && _targetUi.txt_Tip != null && !_targetUi.txt_Tip.isDisposed)
                {
                    try
                    {
                        _targetUi.txt_Tip.textFormat = _origTipFormat;
                        _targetUi.txt_Tip.align = _origTipAlign;
                        _targetUi.txt_Tip.verticalAlign = _origTipVertAlign;
                        _targetUi.txt_Tip.autoSize = _origTipAutoSize;
                    }
                    catch { }
                }

                if (_hasCodeFormat && _targetUi.txt_Code != null && !_targetUi.txt_Code.isDisposed)
                {
                    try
                    {
                        _targetUi.txt_Code.textFormat = _origCodeFormat;
                        _targetUi.txt_Code.align = _origCodeAlign;
                        _targetUi.txt_Code.verticalAlign = _origCodeVertAlign;
                        _targetUi.txt_Code.autoSize = _origCodeAutoSize;
                        _targetUi.txt_Code.singleLine = _origCodeSingleLine;
                    }
                    catch { }
                }
            }

            DisposeChrome();
            _snapshots.Clear();
            _legacyMuteBg = null;
            _legacyCodeBg = null;
            _hasListSnapshot = false;
            _hasTipFormat = false;
            _hasCodeFormat = false;
            _targetUi = null;
            _appliedLayoutSig = null;
            _wasHidden = true;
        }

        private void CaptureSnapshot(UISettingInBattleWindow ui)
        {
            _targetUi = ui;
            _snapshots.Clear();

            try
            {
                if (ui.CutIn != null && ui.CutIn.playing)
                {
                    ui.CutIn.Stop(setToComplete: true, processCallback: false);
                }
            }
            catch { }

            if (ui.list_lockExpression != null)
            {
                int lockIdx = -1;
                try { lockIdx = ui.GetChildIndex(ui.list_lockExpression); } catch { }
                if (lockIdx > 0)
                {
                    try { _legacyMuteBg = ui.GetChildAt(lockIdx - 1); } catch { }
                }
                SnapshotObject(_legacyMuteBg);

                GList list = ui.list_lockExpression;
                _hasListSnapshot = true;
                _origListLayout = list.layout;
                _origListColGap = list.columnGap;
                _origListLineGap = list.lineGap;
                _origListColCount = list.columnCount;
                _origListAlign = list.align;
                _origListVertAlign = list.verticalAlign;
                _origListAutoResizeItem = list.autoResizeItem;
            }

            try { _legacyCodeBg = ui.GetChild("n67"); } catch { }
            SnapshotObject(_legacyCodeBg);

            if (ui.txt_Tip != null)
            {
                _hasTipFormat = true;
                _origTipFormat = CloneFormat(ui.txt_Tip.textFormat);
                _origTipAlign = ui.txt_Tip.align;
                _origTipVertAlign = ui.txt_Tip.verticalAlign;
                _origTipAutoSize = ui.txt_Tip.autoSize;
            }
            if (ui.txt_Code != null)
            {
                _hasCodeFormat = true;
                _origCodeFormat = CloneFormat(ui.txt_Code.textFormat);
                _origCodeAlign = ui.txt_Code.align;
                _origCodeVertAlign = ui.txt_Code.verticalAlign;
                _origCodeAutoSize = ui.txt_Code.autoSize;
                _origCodeSingleLine = ui.txt_Code.singleLine;
            }

            SnapshotObject(ui.list_lockExpression);
            SnapshotObject(ui.txt_Tip);
            SnapshotObject(ui.btn_MonsterLibrary, clampButtonDefaults: true);
            SnapshotObject(ui.btn_OpenSetting, clampButtonDefaults: true);
            SnapshotObject(ui.btn_LeaveRoom, clampButtonDefaults: true);
            SnapshotObject(ui.btn_QuitGame, clampButtonDefaults: true);
            SnapshotObject(ui.btn_AudienceMonsterLibrary, clampButtonDefaults: true);
            SnapshotObject(ui.btn_AudienceOpenSetting, clampButtonDefaults: true);
            SnapshotObject(ui.btn_AudienceLeaveRoom, clampButtonDefaults: true);
            SnapshotObject(ui.btn_AudienceQuitGame, clampButtonDefaults: true);
            SnapshotObject(ui.btn_Continue, clampButtonDefaults: true);
            SnapshotObject(ui.btn_Copy, clampButtonDefaults: true);
            SnapshotObject(ui.txt_Code);
        }

        private void SnapshotObject(GObject obj, bool clampButtonDefaults = false)
        {
            if (obj == null || obj.isDisposed || _snapshots.ContainsKey(obj)) return;
            _snapshots[obj] = new NativeTransformSnapshot
            {
                X = obj.x,
                Y = obj.y,
                Width = obj.width,
                Height = obj.height,
                ScaleX = (clampButtonDefaults && Math.Abs(obj.scaleX) <= 0.01f) ? 1f : obj.scaleX,
                ScaleY = (clampButtonDefaults && Math.Abs(obj.scaleY) <= 0.01f) ? 1f : obj.scaleY,
                Alpha = (clampButtonDefaults && obj.alpha <= 0.01f) ? 1f : obj.alpha
            };
        }

        private void EnsureChrome(UISettingInBattleWindow ui)
        {
            GObject stale = ui.GetChild(ChromeName);
            if (stale != null)
            {
                ui.RemoveChild(stale, true);
            }

            _chrome = new GComponent { name = ChromeName, touchable = false, visible = false };

            _shadowImg = NativeUiKit.TryCreateImage(NativeUiKit.UrlWindowShadow);
            if (_shadowImg != null)
            {
                _shadowImg.touchable = false;
                _shadowImg.alpha = 0.88f;
                _chrome.AddChild(_shadowImg);
            }

            _hubRim = new GGraph { touchable = false };
            _chrome.AddChild(_hubRim);

            _hubShell = new NativeUiKit.ComicBox(touchable: false, useAccentBorder: true);
            _hubShell.SetRadius(new[] { 12f, 12f, 12f, 12f });
            _chrome.AddChild(_hubShell.Root);

            _headerBg = new GGraph { touchable = false };
            _chrome.AddChild(_headerBg);

            _headerStripePink = new GGraph { touchable = false };
            _headerStripeBlue = new GGraph { touchable = false };
            _headerStripeLime = new GGraph { touchable = false };
            _chrome.AddChild(_headerStripePink);
            _chrome.AddChild(_headerStripeBlue);
            _chrome.AddChild(_headerStripeLime);

            _headerTitle = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _chrome.AddChild(_headerTitle);

            _roundBadge = new NativeUiKit.ComicBox(touchable: false);
            _roundBadge.SetRadius(new[] { 7f, 7f, 7f, 7f });
            _roundText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _roundBadge.Root.AddChild(_roundText);
            _chrome.AddChild(_roundBadge.Root);

            _modeBadge = new NativeUiKit.ComicBox(touchable: false);
            _modeBadge.SetRadius(new[] { 7f, 7f, 7f, 7f });
            _modeText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _modeBadge.Root.AddChild(_modeText);
            _chrome.AddChild(_modeBadge.Root);

            _watchCodeBg = new NativeUiKit.ComicBox(touchable: false);
            _watchCodeBg.SetRadius(new[] { 8f, 8f, 8f, 8f });
            _chrome.AddChild(_watchCodeBg.Root);

            _railBg = new NativeUiKit.ComicBox(touchable: false);
            _railBg.SetRadius(new[] { 10f, 10f, 10f, 10f });
            _chrome.AddChild(_railBg.Root);

            _muteCardBg = new NativeUiKit.ComicBox(touchable: false);
            _muteCardBg.SetRadius(new[] { 8f, 8f, 8f, 8f });
            _chrome.AddChild(_muteCardBg.Root);

            _railDivider = new GGraph { touchable = false };
            _chrome.AddChild(_railDivider);

            _railCaptionAccent = new GGraph { touchable = false };
            _chrome.AddChild(_railCaptionAccent);

            _railCaption = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _chrome.AddChild(_railCaption);

            _railSummaryCard = new NativeUiKit.ComicBox(touchable: false);
            _railSummaryCard.SetRadius(new[] { 8f, 8f, 8f, 8f });
            _railSummaryAccent = new GGraph { touchable = false };
            _railSummaryTitle = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _railSummaryBody = new GTextField { autoSize = AutoSizeType.None, touchable = false };
            _railHotkeyBg = new GGraph { touchable = false };
            _railHotkeyText = new GTextField { autoSize = AutoSizeType.Shrink, singleLine = true, touchable = false };
            _railSummaryCard.Root.AddChild(_railSummaryAccent);
            _railSummaryCard.Root.AddChild(_railSummaryTitle);
            _railSummaryCard.Root.AddChild(_railSummaryBody);
            _railSummaryCard.Root.AddChild(_railHotkeyBg);
            _railSummaryCard.Root.AddChild(_railHotkeyText);
            _railSummaryCard.Root.visible = false;
            _chrome.AddChild(_railSummaryCard.Root);

            int insertIdx = ResolveChromeInsertIndex(ui);
            ui.AddChildAt(_chrome, insertIdx);
        }

        private static int ResolveChromeInsertIndex(UISettingInBattleWindow ui)
        {
            if (ui == null || ui.numChildren <= 0) return 0;
            try
            {
                GObject scrim = ui.GetChild("n37");
                if (scrim != null && ReferenceEquals(scrim.parent, ui))
                {
                    int target = ui.GetChildIndex(scrim) + 1;
                    return Math.Min(target, ui.numChildren);
                }
            }
            catch { }

            try
            {
                if (ui.list_lockExpression != null && ReferenceEquals(ui.list_lockExpression.parent, ui))
                {
                    int lockIdx = ui.GetChildIndex(ui.list_lockExpression);
                    return Math.Max(0, Math.Min(lockIdx - 1, ui.numChildren));
                }
            }
            catch { }

            return Math.Min(2, ui.numChildren);
        }

        private void EnsureChromeZOrder(UISettingInBattleWindow ui)
        {
            if (_chrome == null || _chrome.isDisposed || !ReferenceEquals(_chrome.parent, ui)) return;
            try
            {
                GObject scrim = ui.GetChild("n37");
                if (scrim == null || !ReferenceEquals(scrim.parent, ui)) return;
                int scrimIdx = ui.GetChildIndex(scrim);
                int chromeIdx = ui.GetChildIndex(_chrome);
                int desiredIdx = scrimIdx + 1;
                if (chromeIdx != desiredIdx)
                {
                    // 注意 SetChildIndex 时若 chrome 原先在 scrim 前面，目标索引为 scrimIdx
                    int setIdx = chromeIdx < scrimIdx ? scrimIdx : Math.Min(desiredIdx, ui.numChildren - 1);
                    ui.SetChildIndex(_chrome, setIdx);
                }

                int afterChromeIdx = ui.GetChildIndex(_chrome);
                EnsureAboveChrome(ui, _friendsBtn, afterChromeIdx);
                EnsureAboveChrome(ui, _modeToggleBtn?.Root, afterChromeIdx);
            }
            catch { }
        }

        private static void EnsureAboveChrome(UISettingInBattleWindow ui, GObject obj, int chromeIdx)
        {
            if (obj == null || obj.isDisposed || !ReferenceEquals(obj.parent, ui)) return;
            int idx = ui.GetChildIndex(obj);
            if (idx <= chromeIdx)
            {
                ui.SetChildIndex(obj, Math.Min(chromeIdx, ui.numChildren - 1));
            }
        }

        private void SyncInteractiveTouchability(UISettingInBattleWindow ui, bool dockMuteInRail)
        {
            if (ui == null || ui.isDisposed) return;

            bool interactive = ui.touchableChildes;
            SetTouchableSafe(_chrome, false);
            SetTouchableSafe(_legacyMuteBg, false);
            SetTouchableSafe(_legacyCodeBg, false);

            if (ui.list_lockExpression != null && !ui.list_lockExpression.isDisposed)
            {
                if (!dockMuteInRail) ui.list_lockExpression.alpha = 0f;
                SetTouchableSafe(ui.list_lockExpression, dockMuteInRail && interactive);
            }

            SetTouchableSafe(ui.btn_Continue, interactive);
            SetTouchableSafe(ui.btn_Copy, interactive);
            SetTouchableSafe(ui.btn_MonsterLibrary, interactive);
            SetTouchableSafe(ui.btn_OpenSetting, interactive);
            SetTouchableSafe(ui.btn_LeaveRoom, interactive);
            SetTouchableSafe(ui.btn_QuitGame, interactive);
            SetTouchableSafe(ui.btn_AudienceMonsterLibrary, interactive);
            SetTouchableSafe(ui.btn_AudienceOpenSetting, interactive);
            SetTouchableSafe(ui.btn_AudienceLeaveRoom, interactive);
            SetTouchableSafe(ui.btn_AudienceQuitGame, interactive);
            SetTouchableSafe(_friendsBtn, interactive);
            SetTouchableSafe(_modeToggleBtn?.Root, interactive);
        }

        private static void SetTouchableSafe(GObject obj, bool value)
        {
            if (obj == null || obj.isDisposed || obj.touchable == value) return;
            obj.touchable = value;
        }

        private void ApplyChromeGeometry(
            EscHubLayout layout,
            bool showWatchCode,
            bool dockMuteInRail,
            int lockCount,
            float muteItemW,
            float muteItemH,
            int currentRound,
            string modeBadgeLabel,
            string modeKind,
            string headerTitle,
            string railCaption,
            string modeToggleLabel,
            bool showModeToggle,
            string fontName)
        {
            PanelRect hub = layout.Hub;
            PanelRect hdr = layout.Header;
            PanelRect rail = layout.LeftRail;

            if (_shadowImg != null)
            {
                _shadowImg.SetXY(hub.X - 30f, hub.Y - 20f);
                _shadowImg.SetSize(hub.Width + 60f, hub.Height + 48f);
            }

            _hubRim.SetXY(hub.X - 3f, hub.Y - 3f);
            _hubRim.SetSize(hub.Width + 6f, hub.Height + 6f);
            _hubRim.DrawRoundRect(hub.Width + 6f, hub.Height + 6f, HubInnerRim, new[] { 14f, 14f, 14f, 14f });

            _hubShell.SetRect(hub.X, hub.Y, hub.Width, hub.Height);
            _hubShell.SetColors(HubShellFill, HubOuterBorder);

            _headerBg.SetXY(hdr.X, hdr.Y);
            _headerBg.SetSize(hdr.Width, hdr.Height);
            _headerBg.DrawRoundRect(hdr.Width, hdr.Height, HeaderBgFill, new[] { 10f, 10f, 10f, 10f });

            // 三色吉星派对霓虹底边（品红 -> 钴蓝 -> 霓虹绿）
            float stripeY = hdr.Y + hdr.Height - 3f;
            float usableW = Math.Max(30f, hdr.Width - 12f);
            float w1 = usableW * 0.34f;
            float w2 = usableW * 0.38f;
            float w3 = Math.Max(10f, usableW - w1 - w2);
            _headerStripePink.SetXY(hdr.X + 6f, stripeY);
            _headerStripePink.SetSize(w1, 3f);
            _headerStripePink.DrawRect(w1, 3f, 0, Color.clear, HeaderStripePink);
            _headerStripeBlue.SetXY(hdr.X + 6f + w1, stripeY);
            _headerStripeBlue.SetSize(w2, 3f);
            _headerStripeBlue.DrawRect(w2, 3f, 0, Color.clear, HeaderStripeBlue);
            _headerStripeLime.SetXY(hdr.X + 6f + w1 + w2, stripeY);
            _headerStripeLime.SetSize(w3, 3f);
            _headerStripeLime.DrawRect(w3, 3f, 0, Color.clear, HeaderStripeLime);

            float contVisualW = EscPanelLayout.NativeContinueWidth * layout.ContinueScale;
            float titleLeft = hdr.X + 10f + contVisualW + 16f;
            float watchReserved = showWatchCode ? Math.Min(340f, hdr.Width * 0.34f) : 0f;

            // 暖金回合徽章 & 高饱和语义模式徽章
            float badgeH = 32f;
            float badgeY = hdr.Y + (hdr.Height - badgeH) * 0.5f;
            string roundStr = currentRound > 0 ? ("R" + currentRound) : "R-";
            float roundW = Math.Max(56f, EscPanelLayout.EstimateTextWidth(roundStr, 15, bold: true, extraPadding: 22f));
            float modeW = Math.Max(64f, EscPanelLayout.EstimateTextWidth(modeBadgeLabel, 14, bold: true, extraPadding: 24f));

            float badgesRight = hdr.X + hdr.Width - 14f - (showWatchCode ? watchReserved + 12f : 0f);
            float modeX = badgesRight - modeW;
            float roundX = modeX - 8f - roundW;

            _roundBadge.Root.visible = true;
            _roundBadge.SetRect(roundX, badgeY, roundW, badgeH);
            _roundBadge.SetColors(RoundBadgeFill, BadgeBorder);
            ApplyText(_roundText, fontName, 15, RoundTextColor, AlignType.Center, bold: true);
            _roundText.SetXY(2f, 0f);
            _roundText.SetSize(roundW - 4f, badgeH);
            _roundText.text = roundStr;

            Color modeFill = ModePvpFill;
            if (modeKind == "PVE") modeFill = ModePveFill;
            else if (modeKind == "WATCH") modeFill = ModeWatchFill;
            else if (modeKind == "REPLAY") modeFill = ModeReplayFill;
            _modeBadge.Root.visible = true;
            _modeBadge.SetRect(modeX, badgeY, modeW, badgeH);
            _modeBadge.SetColors(modeFill, BadgeBorder);
            ApplyText(_modeText, fontName, 14, Color.white, AlignType.Center, bold: true);
            _modeText.SetXY(2f, 0f);
            _modeText.SetSize(modeW - 4f, badgeH);
            _modeText.text = modeBadgeLabel ?? string.Empty;

            float titleRightLimit = roundX;
            if (_modeToggleBtn != null && !_modeToggleBtn.Root.isDisposed)
            {
                if (showModeToggle && !string.IsNullOrEmpty(modeToggleLabel))
                {
                    float toggleW = Math.Max(76f, EscPanelLayout.EstimateTextWidth(modeToggleLabel, 13, bold: true, extraPadding: 22f));
                    float toggleX = roundX - 10f - toggleW;
                    _modeToggleBtn.Root.visible = true;
                    _modeToggleBtn.Root.SetXY(toggleX, badgeY);
                    _modeToggleBtn.Update(
                        fontName,
                        toggleW,
                        badgeH,
                        501,
                        NativeUiKit.NativeButtonSkin.ComicTint,
                        ModeToggleBtnBg,
                        BadgeBorder,
                        HeaderTitleColor,
                        modeToggleLabel,
                        13);
                    titleRightLimit = toggleX;
                }
                else
                {
                    _modeToggleBtn.Root.visible = false;
                }
            }

            float titleW = Math.Max(80f, titleRightLimit - titleLeft - 14f);
            ApplyText(_headerTitle, fontName, hdr.Height >= 74f ? 22 : 19, HeaderTitleColor, AlignType.Left, bold: true);
            _headerTitle.SetXY(titleLeft, hdr.Y + 4f);
            _headerTitle.SetSize(titleW, hdr.Height - 10f);
            _headerTitle.text = headerTitle ?? string.Empty;

            _watchCodeBg.Root.visible = showWatchCode;
            if (showWatchCode)
            {
                float wcH = Math.Min(48f, hdr.Height - 16f);
                float wcY = hdr.Y + (hdr.Height - wcH) * 0.5f;
                float wcX = hdr.X + hdr.Width - 10f - watchReserved;
                _watchCodeBg.SetRect(wcX, wcY, watchReserved, wcH);
                _watchCodeBg.SetColors(WatchBgFill, WatchBgBorder);
            }

            // 左侧操作栏底框
            _railBg.SetRect(rail.X, rail.Y, rail.Width, rail.Height);
            _railBg.SetColors(RailFill, RailBorder);

            float muteCardH = 0f;
            _muteCardBg.Root.visible = dockMuteInRail;
            if (dockMuteInRail)
            {
                ComputeMuteListMetrics(layout, lockCount, muteItemW, muteItemH, out _, out _, out _, out muteCardH);
                _muteCardBg.SetRect(rail.X + 10f, rail.Y + 10f, rail.Width - 20f, muteCardH);
                _muteCardBg.SetColors(MuteCardFill, MuteCardBorder);
            }

            float dividerY = dockMuteInRail ? (rail.Y + 10f + muteCardH + 10f) : (rail.Y + 12f);
            _railDivider.visible = dockMuteInRail;
            if (dockMuteInRail)
            {
                _railDivider.SetXY(rail.X + 18f, dividerY);
                _railDivider.SetSize(rail.Width - 36f, 1f);
                _railDivider.DrawRect(rail.Width - 36f, 1f, 0, Color.clear, DividerColor);
            }

            float captionY = dockMuteInRail ? (dividerY + 10f) : (rail.Y + 16f);
            _railCaptionAccent.SetXY(rail.X + 16f, captionY + 4f);
            _railCaptionAccent.SetSize(4f, 14f);
            _railCaptionAccent.DrawRoundRect(4f, 14f, SectionAccentColor, new[] { 2f, 2f, 2f, 2f });

            ApplyText(_railCaption, fontName, 14, SectionCaptionColor, AlignType.Left, bold: true);
            _railCaption.SetXY(rail.X + 26f, captionY);
            _railCaption.SetSize(rail.Width - 40f, 22f);
            _railCaption.text = railCaption ?? string.Empty;
        }

        private float ApplyNativeControlsLayout(
            UISettingInBattleWindow ui,
            EscHubLayout layout,
            bool isWatcher,
            bool isReplay,
            bool showWatchCode,
            bool dockMuteInRail,
            int lockCount,
            float muteItemW,
            float muteItemH,
            string fontName)
        {
            PanelRect hdr = layout.Header;
            PanelRect rail = layout.LeftRail;

            if (_legacyMuteBg != null && !_legacyMuteBg.isDisposed) _legacyMuteBg.alpha = 0f;
            if (_legacyCodeBg != null && !_legacyCodeBg.isDisposed) _legacyCodeBg.alpha = 0f;

            // 1. 顶部左上：返回/继续按钮（真实原版 btn_Continue）
            if (ui.btn_Continue != null && !ui.btn_Continue.isDisposed)
            {
                float cScale = layout.ContinueScale;
                float cVisualH = EscPanelLayout.NativeContinueHeight * cScale;
                float cLeft = hdr.X + 10f;
                float cTop = hdr.Y + (hdr.Height - cVisualH) * 0.5f;
                PlaceScaledControl(ui.btn_Continue, cLeft, cTop, cScale, cScale);
            }

            // 2. 顶部右上：观战码 + 复制按钮（真实原版 txt_Code & btn_Copy）
            if (showWatchCode && ui.txt_Code != null && ui.btn_Copy != null)
            {
                float watchReserved = Math.Min(340f, hdr.Width * 0.34f);
                float wcH = Math.Min(48f, hdr.Height - 16f);
                float wcY = hdr.Y + (hdr.Height - wcH) * 0.5f;
                float wcX = hdr.X + hdr.Width - 10f - watchReserved;

                float copyScale = Math.Max(0.36f, Math.Min(0.46f, (wcH - 6f) / 107f));
                float copyVisualW = 180f * copyScale;
                float copyVisualH = 107f * copyScale;
                float copyLeft = wcX + watchReserved - copyVisualW - 6f;
                float copyTop = wcY + (wcH - copyVisualH) * 0.5f;
                PlaceScaledControl(ui.btn_Copy, copyLeft, copyTop, copyScale, copyScale);

                float codeW = Math.Max(80f, copyLeft - (wcX + 10f) - 8f);
                ui.txt_Code.SetScale(1f, 1f);
                ui.txt_Code.SetSize(codeW, wcH);
                ui.txt_Code.SetXY(wcX + 10f, wcY);
                ApplyText(ui.txt_Code, fontName, wcH >= 40f ? 17 : 15, HeaderTitleColor, AlignType.Right, bold: true);
                ui.txt_Code.autoSize = AutoSizeType.Shrink;
                ui.txt_Code.singleLine = true;
            }

            // 3. 静音表情列表与提示：回放模式/空人数隐藏避免漏到画面最右边缘；实时对局/观战收入左侧栏上部
            float muteCardH = 0f;
            if (dockMuteInRail && ui.list_lockExpression != null)
            {
                ComputeMuteListMetrics(layout, lockCount, muteItemW, muteItemH, out int cols, out int rows, out float avatarScale, out muteCardH);

                if (ui.txt_Tip != null)
                {
                    ui.txt_Tip.alpha = 1f;
                    ui.txt_Tip.SetScale(1f, 1f);
                    ui.txt_Tip.SetXY(rail.X + 14f, rail.Y + 15f);
                    ui.txt_Tip.SetSize(rail.Width - 28f, 22f);
                    ApplyText(ui.txt_Tip, fontName, 14, SectionCaptionColor, AlignType.Center, bold: true);
                    ui.txt_Tip.autoSize = AutoSizeType.Shrink;
                }

                GList list = ui.list_lockExpression;
                list.alpha = 1f;
                list.touchable = true;
                // 原版 GList 在 SingleColumn 时会留下非零 child.y，直接切 SingleRow 不会清零 y；
                // 改用 FlowHorizontal 并先重置子项尺寸与坐标，保证单行/双行严格水平网格排布。
                list.autoResizeItem = false;
                ResetListChildren(list);
                list.layout = ListLayoutType.FlowHorizontal;
                list.columnCount = cols;
                list.columnGap = (int)EscPanelLayout.NativeLockColumnGap;
                list.lineGap = rows > 1 ? 14 : 0;
                list.align = AlignType.Center;
                list.verticalAlign = VertAlignType.Middle;
                if (list.scrollPane != null)
                {
                    list.scrollPane.SetPosX(0f, false);
                    list.scrollPane.SetPosY(0f, false);
                }

                float contentW = cols * muteItemW + Math.Max(0, cols - 1) * EscPanelLayout.NativeLockColumnGap;
                float listW = Math.Max(contentW + 4f, (rail.Width - 24f) / avatarScale);
                float listH = rows * muteItemH + Math.Max(0, rows - 1) * (rows > 1 ? 14f : 0f) + 8f;
                list.SetSize(listW, listH);
                list.EnsureBoundsCorrect();
                PlaceScaledControl(list, rail.X + 12f, rail.Y + 40f, avatarScale, avatarScale);
            }
            else
            {
                if (ui.list_lockExpression != null && !ui.list_lockExpression.isDisposed)
                {
                    ui.list_lockExpression.alpha = 0f;
                    ui.list_lockExpression.touchable = false;
                }
                if (ui.txt_Tip != null && !ui.txt_Tip.isDisposed)
                {
                    ui.txt_Tip.alpha = 0f;
                }
            }

            // 4. 左侧栏主区：动态垂直排布当前模式可见的全部原生功能按钮（含扩展的「好友」入口）
            float buttonsStartY = dockMuteInRail ? (rail.Y + 10f + muteCardH + 44f) : (rail.Y + 46f);
            GButton[] btns = isWatcher
                ? new[] { ui.btn_AudienceMonsterLibrary, _friendsBtn, ui.btn_AudienceOpenSetting, ui.btn_AudienceLeaveRoom, ui.btn_AudienceQuitGame }
                : new[] { ui.btn_MonsterLibrary, _friendsBtn, ui.btn_OpenSetting, ui.btn_LeaveRoom, ui.btn_QuitGame };

            var visibleBtns = new List<GButton>(5);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i] != null && !btns[i].isDisposed && btns[i].visible)
                {
                    visibleBtns.Add(btns[i]);
                }
            }

            if (visibleBtns.Count == 0) return buttonsStartY;

            float availH = Math.Max(120f, rail.Y + rail.Height - buttonsStartY - 16f);
            float btnScale = layout.ActionScale;
            float gap = layout.ActionGap;
            float neededH = visibleBtns.Count * EscPanelLayout.NativeActionHeight * btnScale + (visibleBtns.Count - 1) * gap;
            if (neededH > availH)
            {
                gap = Math.Max(6f, Math.Min(gap, 10f));
                float perBtnH = (availH - (visibleBtns.Count - 1) * gap) / visibleBtns.Count;
                btnScale = Math.Max(0.42f, Math.Min(btnScale, perBtnH / EscPanelLayout.NativeActionHeight));
            }

            float btnVisualW = EscPanelLayout.NativeActionWidth * btnScale;
            float btnVisualH = EscPanelLayout.NativeActionHeight * btnScale;
            float btnLeft = rail.X + (rail.Width - btnVisualW) * 0.5f;
            float curY = buttonsStartY;

            for (int i = 0; i < visibleBtns.Count; i++)
            {
                PlaceScaledControl(visibleBtns[i], btnLeft, curY, btnScale, btnScale);
                curY += btnVisualH + gap;
            }

            return curY - gap;
        }

        private void LayoutRailSummaryCard(EscHubLayout layout, float lastButtonBottomY)
        {
            PanelRect rail = layout.LeftRail;
            float topY = lastButtonBottomY + 18f;
            float maxBottom = rail.Y + rail.Height - 12f;
            float remainingH = maxBottom - topY;

            if (remainingH < 96f)
            {
                _railSummaryCard.Root.visible = false;
                return;
            }

            float cardH = Math.Min(156f, remainingH);
            float cardY = maxBottom - cardH;
            float cardW = rail.Width - 20f;
            float cardX = rail.X + 10f;

            _railSummaryCard.Root.visible = true;
            _railSummaryCard.SetRect(cardX, cardY, cardW, cardH);
            _railSummaryCard.SetColors(SummaryCardFill, SummaryCardBorder);

            _railSummaryAccent.SetXY(10f, 3f);
            _railSummaryAccent.SetSize(Math.Max(20f, cardW - 20f), 3f);
            _railSummaryAccent.DrawRoundRect(Math.Max(20f, cardW - 20f), 3f, SummaryTopAccent, new[] { 2f, 2f, 2f, 2f });

            _railSummaryTitle.SetXY(12f, 12f);
            _railSummaryTitle.SetSize(Math.Max(40f, cardW - 24f), 22f);

            float hkH = cardH >= 122f ? 28f : 0f;
            float bodyH = Math.Max(34f, cardH - 38f - (hkH > 0f ? hkH + 14f : 8f));
            _railSummaryBody.SetXY(12f, 36f);
            _railSummaryBody.SetSize(Math.Max(40f, cardW - 24f), bodyH);

            if (hkH > 0f)
            {
                float hkY = cardH - hkH - 10f;
                float hkW = Math.Max(40f, cardW - 20f);
                _railHotkeyBg.visible = true;
                _railHotkeyText.visible = true;
                _railHotkeyBg.SetXY(10f, hkY);
                _railHotkeyBg.SetSize(hkW, hkH);
                _railHotkeyBg.DrawRoundRect(hkW, hkH, HotkeyPillBg, new[] { 6f, 6f, 6f, 6f });
                _railHotkeyText.SetXY(14f, hkY);
                _railHotkeyText.SetSize(Math.Max(20f, hkW - 8f), hkH);
            }
            else
            {
                _railHotkeyBg.visible = false;
                _railHotkeyText.visible = false;
            }
        }

        private void UpdateRailSummaryText(string title, string body, string hotkeyHint, string fontName)
        {
            if (_railSummaryCard == null || !_railSummaryCard.Root.visible) return;
            ApplyText(_railSummaryTitle, fontName, 14, SectionCaptionColor, AlignType.Left, bold: true);
            _railSummaryTitle.text = title ?? string.Empty;

            ApplyText(_railSummaryBody, fontName, 13, SummaryBodyColor, AlignType.Left, bold: false);
            _railSummaryBody.verticalAlign = VertAlignType.Top;
            _railSummaryBody.text = body ?? string.Empty;

            if (_railHotkeyText != null && _railHotkeyText.visible)
            {
                ApplyText(_railHotkeyText, fontName, 12, MutedTextColor, AlignType.Center, bold: true);
                _railHotkeyText.text = hotkeyHint ?? string.Empty;
            }
        }

        private static void ResolveLockItemSize(GList list, out float itemW, out float itemH)
        {
            itemW = EscPanelLayout.NativeLockAvatarSize;
            itemH = EscPanelLayout.NativeLockAvatarSize;
            if (list == null || list.isDisposed || list.numChildren <= 0) return;

            try
            {
                GObject first = list.GetChildAt(0);
                if (first != null && !first.isDisposed)
                {
                    float w = first.sourceWidth > 1f ? first.sourceWidth : first.width;
                    float h = first.sourceHeight > 1f ? first.sourceHeight : first.height;
                    if (w > 1f) itemW = w;
                    if (h > 1f) itemH = h;
                }
            }
            catch { }
        }

        private static void ResetListChildren(GList list)
        {
            if (list == null || list.isDisposed) return;
            int count = list.numChildren;
            for (int i = 0; i < count; i++)
            {
                GObject child = list.GetChildAt(i);
                if (child == null || child.isDisposed) continue;
                child.SetXY(0f, 0f);
                if (child.sourceWidth > 1f && child.sourceHeight > 1f)
                {
                    child.SetSize(child.sourceWidth, child.sourceHeight, ignorePivot: true);
                }
            }
        }

        private static void ComputeMuteListMetrics(
            EscHubLayout layout,
            int lockCount,
            float itemW,
            float itemH,
            out int cols,
            out int rows,
            out float avatarScale,
            out float muteCardH)
        {
            if (lockCount <= 3)
            {
                cols = Math.Max(1, lockCount);
                rows = 1;
            }
            else if (lockCount == 4)
            {
                cols = 2;
                rows = 2;
            }
            else
            {
                cols = 3;
                rows = (lockCount + 2) / 3;
            }

            float colGap = EscPanelLayout.NativeLockColumnGap;
            float lineGap = rows > 1 ? 14f : 0f;
            float contentW = cols * itemW + Math.Max(0, cols - 1) * colGap;
            float maxBoxW = Math.Max(120f, layout.LeftRail.Width - 36f);
            float maxScale = rows > 1 ? 0.38f : 0.44f;
            avatarScale = Math.Max(0.28f, Math.Min(maxScale, maxBoxW / Math.Max(1f, contentW)));
            muteCardH = 38f + (rows * itemH + Math.Max(0, rows - 1) * lineGap) * avatarScale + 14f;
        }

        private void EnsureModeToggleButton(UISettingInBattleWindow ui, Action onToggleClassicClick)
        {
            _onToggleClassicClick = onToggleClassicClick;
            if (_modeToggleBtn == null)
            {
                _modeToggleBtn = new NativeUiKit.NativePillButton();
                _modeToggleBtn.Root.name = "__CesiumPlayerBehavior_ModeToggleBtn";
                _modeToggleBtn.Root.visible = false;
                _modeToggleBtn.Root.onClick.Set((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    NativeUiKit.PlayButtonClickSound();
                    _onToggleClassicClick?.Invoke();
                });
            }

            if (_modeToggleBtn.Root != null && !_modeToggleBtn.Root.isDisposed && !ReferenceEquals(_modeToggleBtn.Root.parent, ui))
            {
                int idx = _chrome != null && ReferenceEquals(_chrome.parent, ui)
                    ? Math.Min(ui.GetChildIndex(_chrome) + 1, ui.numChildren)
                    : ui.numChildren;
                ui.AddChildAt(_modeToggleBtn.Root, idx);
            }
        }

        private static void PlaceScaledControl(GObject obj, float visualLeft, float visualTop, float scaleX, float scaleY)
        {
            if (obj == null || obj.isDisposed) return;
            obj.SetScale(scaleX, scaleY);
            EscPanelLayout.ComputePivotAdjustedPosition(
                visualLeft,
                visualTop,
                obj.width,
                obj.height,
                scaleX,
                scaleY,
                obj.pivotX,
                obj.pivotY,
                obj.pivotAsAnchor,
                out float x,
                out float y);
            obj.SetXY(x, y);
        }

        private int ComputeVisibleActionMask(UISettingInBattleWindow ui, bool isWatcher)
        {
            int mask = 0;
            if (isWatcher)
            {
                if (IsVisible(ui.btn_AudienceMonsterLibrary)) mask |= 1;
                if (IsVisible(ui.btn_AudienceOpenSetting)) mask |= 2;
                if (IsVisible(ui.btn_AudienceLeaveRoom)) mask |= 4;
                if (IsVisible(ui.btn_AudienceQuitGame)) mask |= 8;
            }
            else
            {
                if (IsVisible(ui.btn_MonsterLibrary)) mask |= 1;
                if (IsVisible(ui.btn_OpenSetting)) mask |= 2;
                if (IsVisible(ui.btn_LeaveRoom)) mask |= 4;
                if (IsVisible(ui.btn_QuitGame)) mask |= 8;
            }
            if (IsVisible(_friendsBtn)) mask |= 16;
            return mask;
        }

        private void EnsureFriendsButton(UISettingInBattleWindow ui, string friendsBtnLabel, Action onFriendsClick, string fontName)
        {
            _onFriendsClick = onFriendsClick;
            string label = friendsBtnLabel ?? string.Empty;

            if (_friendsBtn == null || _friendsBtn.isDisposed)
            {
                _friendsBtn = CreateFriendsButton(ui, fontName);
            }

            if (_friendsBtn == null || _friendsBtn.isDisposed) return;

            _friendsBtn.visible = onFriendsClick != null;
            if (!ReferenceEquals(_friendsBtn.parent, ui))
            {
                GButton anchor = ui.btn_MonsterLibrary ?? ui.btn_AudienceMonsterLibrary;
                int idx = anchor != null && ReferenceEquals(anchor.parent, ui)
                    ? Math.Min(ui.GetChildIndex(anchor) + 1, ui.numChildren)
                    : ui.numChildren;
                ui.AddChildAt(_friendsBtn, idx);
            }

            if (!string.Equals(_friendsLabel, label, StringComparison.Ordinal))
            {
                _friendsLabel = label;
                _friendsBtn.title = label;
                _friendsBtn.text = label;
                if (_friendsFallbackPill != null)
                {
                    _friendsFallbackPill.Update(
                        fontName,
                        EscPanelLayout.NativeActionWidth,
                        EscPanelLayout.NativeActionHeight,
                        100,
                        NativeUiKit.NativeButtonSkin.Red,
                        new Color(1f, 0.17f, 0.57f, 1f),
                        new Color(0.04f, 0.06f, 0.09f, 1f),
                        Color.white,
                        label,
                        40,
                        bold: true);
                }
            }
        }

        private GButton CreateFriendsButton(UISettingInBattleWindow ui, string fontName)
        {
            GButton template = (ui.btn_MonsterLibrary != null && !ui.btn_MonsterLibrary.isDisposed)
                ? ui.btn_MonsterLibrary
                : (ui.btn_AudienceMonsterLibrary != null && !ui.btn_AudienceMonsterLibrary.isDisposed ? ui.btn_AudienceMonsterLibrary : null);

            GButton btn = null;
            if (template != null && !string.IsNullOrEmpty(template.resourceURL))
            {
                try { btn = UIPackage.CreateObjectFromURL(template.resourceURL) as GButton; } catch { btn = null; }
            }
            if (btn == null && template != null && template.packageItem != null && template.packageItem.owner != null)
            {
                try { btn = UIPackage.CreateObject(template.packageItem.owner.name, template.packageItem.name) as GButton; } catch { btn = null; }
            }

            if (btn != null)
            {
                btn.name = "__CesiumPlayerBehavior_FriendsBtn";
                float tw = template.width > 1f ? template.width : EscPanelLayout.NativeActionWidth;
                float th = template.height > 1f ? template.height : EscPanelLayout.NativeActionHeight;
                btn.SetSize(tw, th);
                btn.SetPivot(template.pivotX, template.pivotY, template.pivotAsAnchor);
                btn.sound = template.sound;

                GTextField templateTf = template.GetTextField();
                GTextField cloneTf = btn.GetTextField();
                if (templateTf != null && cloneTf != null)
                {
                    try
                    {
                        cloneTf.textFormat = CloneFormat(templateTf.textFormat);
                        cloneTf.align = templateTf.align;
                        cloneTf.verticalAlign = templateTf.verticalAlign;
                        cloneTf.stroke = templateTf.stroke;
                        cloneTf.strokeColor = templateTf.strokeColor;
                        cloneTf.shadowOffset = templateTf.shadowOffset;
                    }
                    catch { }
                }

                btn.onClick.Set(() => _onFriendsClick?.Invoke());
                return btn;
            }

            // 资源模板不可用时使用与原版尺寸一致的粉色漫画胶囊按钮兜底
            var fallback = new GButton
            {
                name = "__CesiumPlayerBehavior_FriendsBtn",
                touchable = true,
                opaque = true
            };
            fallback.SetSize(EscPanelLayout.NativeActionWidth, EscPanelLayout.NativeActionHeight);
            if (template != null)
            {
                fallback.SetPivot(template.pivotX, template.pivotY, template.pivotAsAnchor);
            }

            var pill = new NativeUiKit.NativePillButton();
            pill.Update(
                fontName,
                EscPanelLayout.NativeActionWidth,
                EscPanelLayout.NativeActionHeight,
                100,
                NativeUiKit.NativeButtonSkin.Red,
                new Color(1f, 0.17f, 0.57f, 1f),
                new Color(0.04f, 0.06f, 0.09f, 1f),
                Color.white,
                string.Empty,
                40,
                bold: true);
            pill.Root.touchable = false;
            _friendsFallbackPill = pill;
            fallback.AddChild(pill.Root);
            fallback.onClick.Set(() =>
            {
                NativeUiKit.PlayButtonClickSound();
                _onFriendsClick?.Invoke();
            });
            return fallback;
        }

        private static bool IsVisible(GObject obj)
        {
            return obj != null && !obj.isDisposed && obj.visible;
        }

        private static string BuildLayoutSignature(
            EscHubLayout layout,
            bool isWatcher,
            bool isReplay,
            bool showWatchCode,
            bool dockMuteInRail,
            int lockCount,
            int actionMask,
            int currentRound,
            string modeKind,
            string headerTitle,
            string modeToggleLabel)
        {
            return string.Concat(
                ((int)layout.Hub.X).ToString(), ",",
                ((int)layout.Hub.Y).ToString(), ",",
                ((int)layout.Hub.Width).ToString(), ",",
                ((int)layout.Hub.Height).ToString(), "|",
                isWatcher ? "W" : "P",
                isReplay ? "R" : "-",
                showWatchCode ? "C" : "-",
                dockMuteInRail ? ("M" + lockCount) : "-",
                actionMask.ToString(), "|",
                currentRound.ToString(), "|",
                modeKind ?? string.Empty, "|",
                headerTitle ?? string.Empty, "|",
                modeToggleLabel ?? string.Empty);
        }

        private static void ApplyText(GTextField field, string fontName, int size, Color color, AlignType align, bool bold)
        {
            if (field == null || field.isDisposed) return;
            var tf = new TextFormat
            {
                size = size,
                color = color,
                bold = bold
            };
            if (!string.IsNullOrEmpty(fontName)) tf.font = fontName;
            field.textFormat = tf;
            field.align = align;
            field.verticalAlign = VertAlignType.Middle;
        }

        private static TextFormat CloneFormat(TextFormat src)
        {
            var copy = new TextFormat();
            if (src != null)
            {
                copy.CopyFrom(src);
            }
            return copy;
        }

        private void DisposeChrome()
        {
            if (_chrome != null)
            {
                try
                {
                    if (_chrome.parent != null)
                        _chrome.parent.RemoveChild(_chrome, true);
                    else if (!_chrome.isDisposed)
                        _chrome.Dispose();
                }
                catch { }
            }
            _chrome = null;
            _shadowImg = null;
            _hubRim = null;
            _hubShell = null;
            _headerBg = null;
            _headerStripePink = null;
            _headerStripeBlue = null;
            _headerStripeLime = null;
            _headerTitle = null;
            _roundBadge = null;
            _roundText = null;
            _modeBadge = null;
            _modeText = null;
            _watchCodeBg = null;
            _railBg = null;
            _muteCardBg = null;
            _railDivider = null;
            _railCaptionAccent = null;
            _railCaption = null;
            _railSummaryCard = null;
            _railSummaryAccent = null;
            _railSummaryTitle = null;
            _railSummaryBody = null;
            _railHotkeyBg = null;
            _railHotkeyText = null;

            if (_friendsBtn != null)
            {
                try
                {
                    if (_friendsBtn.parent != null)
                        _friendsBtn.parent.RemoveChild(_friendsBtn, true);
                    else if (!_friendsBtn.isDisposed)
                        _friendsBtn.Dispose();
                }
                catch { }
            }
            _friendsBtn = null;
            _friendsFallbackPill = null;
            _onFriendsClick = null;
            _friendsLabel = null;

            if (_modeToggleBtn != null && _modeToggleBtn.Root != null)
            {
                try
                {
                    if (_modeToggleBtn.Root.parent != null)
                        _modeToggleBtn.Root.parent.RemoveChild(_modeToggleBtn.Root, true);
                    else if (!_modeToggleBtn.Root.isDisposed)
                        _modeToggleBtn.Root.Dispose();
                }
                catch { }
            }
            _modeToggleBtn = null;
            _onToggleClassicClick = null;
        }
    }
}
