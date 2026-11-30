using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.Scheduling;
using UnityEngine;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 方案 A 全屏加载界面(粉色主题 + 歌词滚动时间轴 + 完载手动/自动放行):
    ///  - 仅在游戏从登录页切入可玩场景之后显示, 绝不遮挡登录页交互;
    ///  - 左侧纵向时间轴以"歌词淡入淡出滚动"展示每个阶段与每一个模组的加载耗时;
    ///  - 底部进度条, 全部就绪后切出 [退出] / [进入游戏] 按钮(可配置跳过点击自动进入);
    ///  - 外观与行为全部来自 <see cref="BootOverlaySettings"/>(&lt;加载器目录&gt;\boot-overlay.json)。
    /// </summary>
    public static class BootLoadingOverlay
    {
        private const int OverlaySortingOrder = 30000;
        private const float FocusRowY = 86f;
        private const float BannerBottom = 78f;
        private const float ButtonWidth = 172f;
        private const float EnterButtonWidth = 192f;
        private const float ButtonHeight = 46f;
        private const float ButtonHalfGap = 104f;
        private const float MascotMinAnchorX = 0.045f;
        private const float MascotMaxAnchorX = 0.915f;

        // 文字色是固定的浅色/白, 只随背景不透明度走; 其余颜色见 BootOverlaySettings
        private static readonly Color LineRoseFallback = new Color(0.94f, 0.28f, 0.56f, 1f);
        private static readonly Color InkDark = new Color(1f, 0.96f, 0.98f, 1f);
        private static readonly Color InkMuted = new Color(0.99f, 0.88f, 0.94f, 0.95f);
        private static readonly Color RowMutedTitle = new Color(0.32f, 0.30f, 0.35f, 1f);
        private static readonly Color RowMutedDot = new Color(0.62f, 0.57f, 0.62f, 0.85f);
        private static readonly Color TextShadowColor = new Color(0.28f, 0.05f, 0.16f, 0.78f);

        private static BootOverlaySettings _settings = new BootOverlaySettings();

        private static Color BgPink { get { return _settings.BackgroundValue; } }
        private static Color BannerPink { get { return _settings.BannerValue; } }
        private static Color ProgressFillPink { get { return _settings.ProgressValue; } }
        private static Color LineRose { get { return _settings.AccentValue; } }
        private static int MaxVisibleRows { get { return _settings.TimelineRows; } }
        private static float RowSpacing { get { return _settings.RowSpacing; } }
        private static float BannerHeight { get { return _settings.BannerHeight; } }
        private static float AutoHoldSeconds { get { return _settings.AutoEnterHoldSeconds; } }
        private static float ExitFadeSeconds { get { return _settings.ExitFadeSeconds; } }

        private sealed class RowVisual
        {
            public string Id;
            public RectTransform Root;
            public object Group;
            public WidgetHandle Dot;
            public WidgetHandle Title;
            public WidgetHandle Sub;
            public object TitleShadow;
            public object SubShadow;
            public float CurrentY;
            public float TargetY;
            public float CurrentAlpha;
            public float TargetAlpha;
            public int LastOffset = -1;
            public string LastTitleText;
            public string LastSubText;
            public BootTimelineStatus LastStatus;
            public bool IsHighlight;
        }

        private static readonly object _stateLock = new object();
        private static int _installed;
        private static bool _blockingInput;
        private static bool _finished;
        private static bool _warnedUnavailable;
        private static bool _notifiedIssues;
        private static bool _nickCaptured;

        private static UpdateSubscription _subscription;
        private static BootOverlayVisuals _visuals;
        private static WidgetScope _scope;

        private static WidgetHandle _canvas;
        private static RectTransform _rootRect;
        private static object _rootGroup;
        private static WidgetHandle _solidBase;

        private static RectTransform _timelineViewport;
        private static WidgetHandle _spineBase;
        private static WidgetHandle _spineActive;
        private static RectTransform _pulseRingRect;
        private static object _pulseRingRaw;
        private static readonly List<RowVisual> _rows = new List<RowVisual>();
        private static readonly Dictionary<string, RowVisual> _rowMap =
            new Dictionary<string, RowVisual>(StringComparer.OrdinalIgnoreCase);

        private static WidgetHandle _banner;
        private static object _progressGroup;
        private static WidgetHandle _progressLabel;
        private static WidgetHandle _barTrack;
        private static WidgetHandle _barFill;

        private static object _buttonGroup;
        private static RectTransform _buttonRoot;
        private static WidgetHandle _quitButton;
        private static WidgetHandle _enterButton;
        private static WidgetHandle _footerText;
        private static RectTransform _mascotStage;
        private static BootMascotPlayer _mascot;

        private static bool _built;
        private static bool _visible;
        private static bool _waitingUserClick;
        private static bool _exiting;
        private static float _animTime;
        private static float _displayProgress;
        private static float _buttonRevealElapsed;
        private static float _autoHoldElapsed;
        private static float _exitElapsed;
        private static float _quitScale = 1f;
        private static float _enterScale = 1f;
        private static string _lastProgressLabel;
        private static string _lastFooter;
        private static float _lastBarRatio = -1f;
        private static Color _lastBackground = new Color(-1f, -1f, -1f, -1f);
        private static Color _lastBanner = new Color(-1f, -1f, -1f, -1f);
        private static Color _lastFill = new Color(-1f, -1f, -1f, -1f);

        /// <summary>加载遮罩当前是否可见。</summary>
        public static bool IsVisible
        {
            get { lock (_stateLock) { return _visible; } }
        }

        /// <summary>是否正在通过加载遮罩屏蔽游戏/模组输入。</summary>
        public static bool IsBlockingInput
        {
            get { lock (_stateLock) { return _blockingInput; } }
        }

        /// <summary>是否正停留在加载完成界面等待用户点击「进入游戏」。</summary>
        public static bool IsWaitingForUserClick
        {
            get { lock (_stateLock) { return _waitingUserClick; } }
        }

        /// <summary>挂载每帧更新驱动(线程安全、幂等、不阻塞调用线程)。</summary>
        public static void EnsureInstalled()
        {
            if (Interlocked.CompareExchange(ref _installed, 1, 0) != 0) return;

            lock (_stateLock)
            {
                if (_finished) return;
                _subscription = UpdateService.SubscribeUpdate(Tick, null, "BootLoadingOverlay.Tick");
            }

            EnsureMainThreadPumpSafely();
        }

        /// <summary>手动确认进入游戏(可由按钮点击、快捷键或外部调用触发)。</summary>
        public static void ConfirmEnterGame()
        {
            lock (_stateLock)
            {
                if (!_built || !_visible || _exiting) return;
                _waitingUserClick = false;
                _exiting = true;
                _exitElapsed = 0f;
            }
        }

        internal static void Tick()
        {
            // 每帧刷新一份设置引用: 不透明度 / 开关 / 自动进入 / 小人 都是保存即生效
            try { _settings = BootOverlaySettings.Current; }
            catch { }

            if (!_nickCaptured)
            {
                string nick = TryReadPlayerNickSafely();
                if (!string.IsNullOrEmpty(nick))
                {
                    _nickCaptured = true;
                    BootCoordinator.UpdatePlayerNick(nick);
                }
            }

            if (TryCheckGameTransitionSafely())
            {
                BootCoordinator.NotifyGameTransitioning();
            }

            BootProgressSnapshot snap = BootCoordinator.TickAndGetSnapshot();
            float dt = ReadUnscaledDeltaTimeSafely();

            UpdateSubscription subToDispose = null;
            WidgetScope scopeToDispose = null;
            BootOverlayVisuals visualsToDispose = null;
            BootMascotPlayer mascotToDispose = null;
            bool shouldNotify = false;
            int notifyIssues = 0;
            bool checkShortcuts = false;

            lock (_stateLock)
            {
                if (_finished) return;

                if (snap.Phase == BootPhase.Completed)
                {
                    if (!_built || !_visible)
                    {
                        CleanupAndFinishLocked(snap, out subToDispose, out scopeToDispose, out visualsToDispose,
                            out mascotToDispose, out shouldNotify, out notifyIssues);
                    }
                    else
                    {
                        EnsureCanvasAliveLocked();
                        UpdateVisualsAndTimelineLocked(snap, dt);
                        HandleCompletedStateLocked(snap, dt, out subToDispose, out scopeToDispose, out visualsToDispose,
                            out mascotToDispose, out shouldNotify, out notifyIssues);
                        checkShortcuts = _waitingUserClick && !_exiting;
                    }
                }
                else if (!snap.ShouldShowOverlay)
                {
                    SetBlockingLocked(false);
                }
                else if (EnsureBuiltLocked())
                {
                    SetVisibleLocked(true);
                    SetBlockingLocked(true);
                    UpdateVisualsAndTimelineLocked(snap, dt);
                }
            }

            if (checkShortcuts && IsEnterShortcutPressedSafely())
            {
                ConfirmEnterGame();
            }

            FinishExternalCleanup(subToDispose, scopeToDispose, visualsToDispose, mascotToDispose, shouldNotify, notifyIssues);
        }

        internal static void ResetForTesting()
        {
            UpdateSubscription sub;
            WidgetScope scope;
            BootOverlayVisuals visuals;
            BootMascotPlayer mascot;
            lock (_stateLock)
            {
                sub = _subscription;
                scope = _scope;
                visuals = _visuals;
                mascot = _mascot;
                _subscription = null;
                _scope = null;
                _visuals = null;
                _mascot = null;
                ResetHandlesLocked();
                _installed = 0;
                _blockingInput = false;
                _finished = false;
                _warnedUnavailable = false;
                _notifiedIssues = false;
                _nickCaptured = false;
                _visible = false;
                _waitingUserClick = false;
                _exiting = false;
                _animTime = 0f;
                _displayProgress = 0f;
                _buttonRevealElapsed = 0f;
                _autoHoldElapsed = 0f;
                _exitElapsed = 0f;
                _quitScale = 1f;
                _enterScale = 1f;
            }

            try { if (sub != null) sub.Dispose(); } catch { }
            try { if (mascot != null) mascot.Dispose(); } catch { }
            try { if (scope != null) scope.Dispose(); } catch { }
            try { if (visuals != null) visuals.Dispose(); } catch { }
        }

        // =====================================================================
        // 完成与退场流转
        // =====================================================================

        private static void HandleCompletedStateLocked(BootProgressSnapshot snap, float dt,
            out UpdateSubscription subToDispose, out WidgetScope scopeToDispose, out BootOverlayVisuals visualsToDispose,
            out BootMascotPlayer mascotToDispose, out bool shouldNotify, out int notifyIssues)
        {
            subToDispose = null;
            scopeToDispose = null;
            visualsToDispose = null;
            mascotToDispose = null;
            shouldNotify = false;
            notifyIssues = 0;

            if (_exiting)
            {
                SetBlockingLocked(false);
                _exitElapsed += dt;
                float t = BootOverlayVisuals.Clamp01(_exitElapsed / ExitFadeSeconds);
                float eased = BootOverlayVisuals.EaseOutCubic(t);

                if (_rootGroup != null)
                {
                    BootOverlayVisuals.SetCanvasGroupAlpha(_rootGroup, 1f - eased);
                    BootOverlayVisuals.SetCanvasGroupInteractable(_rootGroup, false, false);
                }

                if (t >= 1f || _rootGroup == null)
                {
                    CleanupAndFinishLocked(snap, out subToDispose, out scopeToDispose, out visualsToDispose,
                        out mascotToDispose, out shouldNotify, out notifyIssues);
                }
                return;
            }

            if (snap.WaitForClick)
            {
                _waitingUserClick = true;
                RevealButtonsLocked(dt);
                UpdateButtonHoverLocked(dt);
                return;
            }

            _autoHoldElapsed += dt;
            if (_autoHoldElapsed >= AutoHoldSeconds)
            {
                _exiting = true;
                _exitElapsed = 0f;
            }
        }

        private static void RevealButtonsLocked(float dt)
        {
            _buttonRevealElapsed += dt;
            float t = BootOverlayVisuals.Clamp01(_buttonRevealElapsed / 0.26f);
            float easedAlpha = BootOverlayVisuals.EaseOutCubic(t);
            float easedScale = 0.94f + 0.06f * BootOverlayVisuals.EaseOutBack(t);

            if (_progressGroup != null)
            {
                BootOverlayVisuals.SetCanvasGroupAlpha(_progressGroup, 1f - easedAlpha);
                BootOverlayVisuals.SetCanvasGroupInteractable(_progressGroup, false, false);
            }
            if (_buttonGroup != null)
            {
                BootOverlayVisuals.SetCanvasGroupAlpha(_buttonGroup, easedAlpha);
                BootOverlayVisuals.SetCanvasGroupInteractable(_buttonGroup, t > 0.2f, t > 0.2f);
            }
            if (!ReferenceEquals(_buttonRoot, null))
            {
                try { _buttonRoot.localScale = new Vector3(easedScale, easedScale, 1f); } catch { }
            }
        }

        private static void UpdateButtonHoverLocked(float dt)
        {
            bool hoverQuit = false;
            bool hoverEnter = false;

            Vector2 mousePx;
            float sw, sh;
            if (TryReadPointerCanvasPos(out mousePx, out sw, out sh))
            {
                float scale = (float)Math.Sqrt((sw / 1920f) * (sh / 1080f));
                if (scale > 0.01f)
                {
                    float canvasH = sh / scale;
                    float cx = (mousePx.x - sw * 0.5f) / scale;
                    float cy = (mousePx.y - sh * 0.5f) / scale;
                    float bannerY = -canvasH * 0.5f + BannerBottom + BannerHeight * 0.5f;

                    hoverQuit = Math.Abs(cx + ButtonHalfGap) <= ButtonWidth * 0.5f
                        && Math.Abs(cy - bannerY) <= ButtonHeight * 0.5f;
                    hoverEnter = Math.Abs(cx - ButtonHalfGap) <= EnterButtonWidth * 0.5f
                        && Math.Abs(cy - bannerY) <= ButtonHeight * 0.5f;
                }
            }

            float k = BootOverlayVisuals.DampFactor(14f, dt);
            _quitScale += ((hoverQuit ? 1.04f : 1f) - _quitScale) * k;
            _enterScale += ((hoverEnter ? 1.04f : 1f) - _enterScale) * k;

            if (_quitButton != null && !ReferenceEquals(_quitButton.Rect, null))
            {
                try { _quitButton.Rect.localScale = new Vector3(_quitScale, _quitScale, 1f); } catch { }
            }
            if (_enterButton != null && !ReferenceEquals(_enterButton.Rect, null))
            {
                try { _enterButton.Rect.localScale = new Vector3(_enterScale, _enterScale, 1f); } catch { }
            }
        }

        private static void CleanupAndFinishLocked(BootProgressSnapshot snap,
            out UpdateSubscription subToDispose, out WidgetScope scopeToDispose, out BootOverlayVisuals visualsToDispose,
            out BootMascotPlayer mascotToDispose, out bool shouldNotify, out int notifyIssues)
        {
            subToDispose = _subscription;
            scopeToDispose = _scope;
            visualsToDispose = _visuals;
            mascotToDispose = _mascot;
            _subscription = null;
            _scope = null;
            _visuals = null;
            _mascot = null;
            ResetHandlesLocked();
            _visible = false;
            _waitingUserClick = false;
            _exiting = false;
            _blockingInput = false;
            _finished = true;

            shouldNotify = !_notifiedIssues && snap != null && (snap.TimedOutCount > 0 || snap.FailedMods > 0);
            if (shouldNotify) _notifiedIssues = true;
            notifyIssues = snap != null ? snap.TimedOutCount + snap.FailedMods : 0;
        }

        private static void FinishExternalCleanup(UpdateSubscription sub, WidgetScope scope, BootOverlayVisuals visuals,
            BootMascotPlayer mascot, bool shouldNotify, int issues)
        {
            try { if (sub != null) sub.Dispose(); } catch { }
            try { if (mascot != null) mascot.Dispose(); } catch { }
            try { if (scope != null) scope.Dispose(); } catch { }
            try { if (visuals != null) visuals.Dispose(); } catch { }

            if (shouldNotify && issues > 0)
            {
                try
                {
                    UiService.Notify(
                        "部分模组启动未完整就绪(" + issues + " 项), 已自动跳过等待, 详情见日志",
                        UiNotificationLevel.Warning,
                        5f);
                }
                catch { }
            }
        }

        // =====================================================================
        // 构建全屏纯粉 UI
        // =====================================================================

        private static void EnsureCanvasAliveLocked()
        {
            if (_built && (_canvas == null || !_canvas.IsAlive))
            {
                DisposeScopeOnlyLocked();
                ResetHandlesLocked();
                EnsureBuiltLocked();
                SetVisibleLocked(true);
            }
        }

        private static bool EnsureBuiltLocked()
        {
            if (_built)
            {
                if (_canvas != null && _canvas.IsAlive) return true;
                DisposeScopeOnlyLocked();
                ResetHandlesLocked();
            }

            if (!WidgetService.IsAvailable)
            {
                if (!_warnedUnavailable)
                {
                    _warnedUnavailable = true;
                    try { SdkLog.Debug("BOOTUI", "uGUI 不可用, 跳过全屏加载界面: " + WidgetService.UnavailableReason); } catch { }
                }
                return false;
            }

            return BuildUiCoreLocked();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool BuildUiCoreLocked()
        {
            var visuals = new BootOverlayVisuals();
            visuals.BuildTextures();

            var scope = WidgetService.CreateScope("cesium-boot-overlay");
            var canvas = scope.Track(WidgetService.Canvas("CesiumBootLoadingCanvas", OverlaySortingOrder, persist: true));
            if (canvas == null)
            {
                scope.Dispose();
                visuals.Dispose();
                return false;
            }
            WidgetService.EnsureEventSystem();

            var rootRect = BootOverlayVisuals.CreateRect("BootOverlayRoot", canvas.Rect);
            if (ReferenceEquals(rootRect, null))
            {
                scope.Dispose();
                visuals.Dispose();
                return false;
            }
            var rootGroup = BootOverlayVisuals.AttachCanvasGroup(rootRect.gameObject, 1f);

            // 1. 可调透明度的背景色块(用 1x1 RawImage, 不依赖 uGUI 内置 Sprite) + 射线拦截
            var solidBase = WidgetService.Panel(rootRect, BgPink, rounded: false);
            if (solidBase == null)
            {
                scope.Dispose();
                visuals.Dispose();
                return false;
            }
            WidgetService.Stretch(solidBase.Rect);
            solidBase.SetRaycastTarget(true);

            // 2. 左侧歌词滚动时间轴区域(仅用 RectMask2D 裁切, 不盖任何黑色遮罩)
            var viewport = BootOverlayVisuals.CreateRect("TimelineViewport", rootRect);
            if (!ReferenceEquals(viewport, null))
            {
                WidgetService.Anchor(viewport, Vector2.zero, Vector2.one,
                    new Vector2(120f, BannerBottom + BannerHeight + 22f), new Vector2(-780f, -40f));
                BootOverlayVisuals.TryAttachRectMask2D(viewport.gameObject);

                var spineBase = WidgetService.Panel(viewport, new Color(LineRose.r, LineRose.g, LineRose.b, 0.22f), rounded: false);
                if (spineBase != null)
                {
                    WidgetService.Anchor(spineBase.Rect, new Vector2(0f, 0f), new Vector2(0f, 1f),
                        new Vector2(22f, 20f), new Vector2(24f, -12f));
                }

                var spineActive = WidgetService.Panel(viewport, new Color(LineRose.r, LineRose.g, LineRose.b, 0.78f), rounded: false);
                if (spineActive != null)
                {
                    WidgetService.Anchor(spineActive.Rect, new Vector2(0f, 0f), new Vector2(0f, 1f),
                        new Vector2(22f, FocusRowY), new Vector2(24f, -12f));
                }

                object pulseRaw;
                var pulseRect = BootOverlayVisuals.CreateRawImage(
                    viewport, "FocusPulseRing", visuals.RingTexture,
                    new Color(LineRose.r, LineRose.g, LineRose.b, 0.65f), false, out pulseRaw);
                if (!ReferenceEquals(pulseRect, null))
                {
                    WidgetService.Anchor(pulseRect, new Vector2(0f, 0f), new Vector2(0f, 0f),
                        new Vector2(23f - 16f, FocusRowY - 16f), new Vector2(23f + 16f, FocusRowY + 16f));
                }

                _timelineViewport = viewport;
                _spineBase = spineBase;
                _spineActive = spineActive;
                _pulseRingRect = pulseRect;
                _pulseRingRaw = pulseRaw;
            }

            // 3. 底部全宽矩形进度条与完成控制栏(整个矩形本身即为进度条)
            var banner = WidgetService.Panel(rootRect, BannerPink, rounded: false);
            if (banner != null)
            {
                WidgetService.Anchor(banner.Rect, new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(0f, BannerBottom), new Vector2(0f, BannerBottom + BannerHeight));
                banner.SetRaycastTarget(true);

                // 3a. 进度条组: 填充条铺满整个矩形高度, 进度文字直接居中写在进度条里
                var progRoot = BootOverlayVisuals.CreateRect("ProgressGroup", banner.Rect);
                if (!ReferenceEquals(progRoot, null))
                {
                    WidgetService.Stretch(progRoot);
                    _progressGroup = BootOverlayVisuals.AttachCanvasGroup(progRoot.gameObject, 1f);

                    _barTrack = banner;
                    _barFill = WidgetService.Panel(progRoot, ProgressFillPink, rounded: false);
                    if (_barFill != null)
                    {
                        WidgetService.Anchor(_barFill.Rect, Vector2.zero, new Vector2(0f, 1f),
                            Vector2.zero, Vector2.zero);
                        _barFill.SetRaycastTarget(false);
                    }

                    _progressLabel = WidgetService.Text(progRoot, "<b>正在准备模组</b>  ·  0%", 20, Color.white, WidgetAnchor.Center);
                    if (_progressLabel != null)
                    {
                        WidgetService.Place(_progressLabel.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(900f, 44f));
                        BootOverlayVisuals.TryAttachSoftShadow(_progressLabel.GameObject, TextShadowColor, new Vector2(1.2f, -1.2f));
                    }
                }

                // 3b. 完成后按钮组
                var btnRoot = BootOverlayVisuals.CreateRect("ButtonGroup", banner.Rect);
                if (!ReferenceEquals(btnRoot, null))
                {
                    WidgetService.Stretch(btnRoot);
                    _buttonRoot = btnRoot;
                    _buttonGroup = BootOverlayVisuals.AttachCanvasGroup(btnRoot.gameObject, 0f);
                    BootOverlayVisuals.SetCanvasGroupInteractable(_buttonGroup, false, false);

                    if (WidgetService.IsButtonAvailable)
                    {
                        _quitButton = WidgetService.Button(btnRoot, new Color(0.84f, 0.29f, 0.45f, 1f), rounded: true);
                        if (_quitButton != null)
                        {
                            WidgetService.Place(_quitButton.Rect, WidgetAnchor.Center,
                                new Vector2(-ButtonHalfGap, 0f), new Vector2(ButtonWidth, ButtonHeight));
                            BootOverlayVisuals.TryAttachSoftShadow(_quitButton.GameObject, new Color(0.45f, 0.10f, 0.25f, 0.20f), new Vector2(0f, -2f));
                            var quitText = WidgetService.Text(_quitButton.Rect, _settings.QuitText, 17, Color.white, WidgetAnchor.Center);
                            if (quitText != null) WidgetService.Stretch(quitText.Rect);
                            WidgetService.SetOnClick(_quitButton.Rect, QuitGameSafely);
                        }

                        _enterButton = WidgetService.Button(btnRoot, new Color(0.86f, 0.16f, 0.47f, 1f), rounded: true);
                        if (_enterButton != null)
                        {
                            WidgetService.Place(_enterButton.Rect, WidgetAnchor.Center,
                                new Vector2(ButtonHalfGap, 0f), new Vector2(EnterButtonWidth, ButtonHeight));
                            BootOverlayVisuals.TryAttachSoftShadow(_enterButton.GameObject, new Color(0.45f, 0.10f, 0.25f, 0.25f), new Vector2(0f, -2f));
                            var enterText = WidgetService.Text(_enterButton.Rect, _settings.EnterText, 17, Color.white, WidgetAnchor.Center);
                            if (enterText != null) WidgetService.Stretch(enterText.Rect);
                            WidgetService.SetOnClick(_enterButton.Rect, ConfirmEnterGame);
                        }
                    }
                    else
                    {
                        var fallbackText = WidgetService.Text(btnRoot, "加载完成 · 按 Enter 或 Space 进入游戏", 16,
                            InkDark, WidgetAnchor.Center);
                        if (fallbackText != null)
                            WidgetService.Place(fallbackText.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(560f, 34f));
                    }
                }

                var topLine = WidgetService.Panel(banner.Rect, new Color(LineRose.r, LineRose.g, LineRose.b, 0.30f), rounded: false);
                if (topLine != null)
                {
                    WidgetService.Anchor(topLine.Rect, new Vector2(0f, 1f), new Vector2(1f, 1f),
                        new Vector2(0f, -1f), Vector2.zero);
                    topLine.SetRaycastTarget(false);
                }

                var botLine = WidgetService.Panel(banner.Rect, new Color(LineRose.r, LineRose.g, LineRose.b, 0.24f), rounded: false);
                if (botLine != null)
                {
                    WidgetService.Anchor(botLine.Rect, Vector2.zero, new Vector2(1f, 0f),
                        Vector2.zero, new Vector2(0f, 1f));
                    botLine.SetRaycastTarget(false);
                }

                _banner = banner;
            }

            // 4. 进度条上方: 角色走路动画(所有角色皮肤里抽一个, 失败回退官方默认角色)
            BootMascotPlayer mascot = null;
            var mascotStage = BootOverlayVisuals.CreateRect("BootMascotStage", rootRect);
            if (!ReferenceEquals(mascotStage, null))
            {
                mascotStage.anchorMin = new Vector2(MascotMinAnchorX, 0f);
                mascotStage.anchorMax = new Vector2(MascotMinAnchorX, 0f);
                mascotStage.pivot = new Vector2(0.5f, 0f);
                mascotStage.sizeDelta = new Vector2(240f, 200f);
                mascotStage.anchoredPosition = new Vector2(0f, BannerBottom + BannerHeight + 2f);

                if (_settings.MascotEnabled && !string.Equals(_settings.MascotMode, "off", StringComparison.OrdinalIgnoreCase))
                {
                    var mascotGroup = BootOverlayVisuals.AttachCanvasGroup(mascotStage.gameObject, 0f);
                    var mascotImg = WidgetService.Panel(mascotStage, Color.clear, rounded: false);
                    if (mascotImg != null)
                    {
                        mascotImg.SetRaycastTarget(false);
                        mascot = new BootMascotPlayer(mascotGroup, mascotImg, _settings);
                        mascot.StartLoad();
                    }
                }
            }

            // 5. 页脚
            _footerText = WidgetService.Text(rootRect, "", 13, InkMuted, WidgetAnchor.Center);
            if (_footerText != null)
            {
                WidgetService.Place(_footerText.Rect, WidgetAnchor.Bottom, new Vector2(0f, 32f), new Vector2(960f, 24f));
                BootOverlayVisuals.TryAttachSoftShadow(_footerText.GameObject, TextShadowColor, new Vector2(1f, -1f));
            }

            _mascotStage = mascotStage;
            _mascot = mascot;
            _visuals = visuals;
            _scope = scope;
            _canvas = canvas;
            _rootRect = rootRect;
            _rootGroup = rootGroup;
            _solidBase = solidBase;
            _built = true;
            return true;
        }

        // =====================================================================
        // 每帧动画与歌词滚动更新
        // =====================================================================

        private static void UpdateVisualsAndTimelineLocked(BootProgressSnapshot snap, float dt)
        {
            _animTime += dt;
            if (_mascot != null) _mascot.Tick(dt);

            UpdateThemeLocked();

            if (!ReferenceEquals(_pulseRingRect, null))
            {
                float cycle = (_animTime * 0.85f) % 1f;
                float ringScale = 0.65f + 0.95f * BootOverlayVisuals.EaseOutCubic(cycle);
                float ringAlpha = (1f - cycle) * 0.72f;
                try { _pulseRingRect.localScale = new Vector3(ringScale, ringScale, 1f); } catch { }
                BootOverlayVisuals.SetRawColor(_pulseRingRaw, new Color(LineRose.r, LineRose.g, LineRose.b, ringAlpha));
            }

            float speed = snap.Progress > _displayProgress
                ? Math.Max(0.015f, dt * Math.Max(0.2f, _settings.ProgressLerpSpeed))
                : 0f;
            _displayProgress = speed > 0f ? MoveTowards(_displayProgress, snap.Progress, speed) : _displayProgress;
            if (_displayProgress < snap.Progress && snap.Progress - _displayProgress < 0.004f)
                _displayProgress = snap.Progress;

            UpdateTimelineRowsLocked(snap, dt);
            UpdateBannerProgressLocked(snap, _displayProgress);
            UpdateFooterLocked(snap);
        }

        /// <summary>
        /// 每帧把「保存即生效」的外观参数刷到已经建好的控件上:
        /// 背景不透明度、四个主题色、进度条填充色。布局类(行数/行距/横幅高度/文案)需要重建, 不在这里改。
        /// </summary>
        private static void UpdateThemeLocked()
        {
            Color bg = _settings.BackgroundValue;
            if (!ReferenceEquals(_solidBase, null) && !SameColor(bg, _lastBackground))
            {
                _lastBackground = bg;
                _solidBase.SetColor(bg);
            }

            Color banner = _settings.BannerValue;
            if (!ReferenceEquals(_banner, null) && !SameColor(banner, _lastBanner))
            {
                _lastBanner = banner;
                _banner.SetColor(banner);
            }

            Color fill = _settings.ProgressValue;
            if (!ReferenceEquals(_barFill, null) && !SameColor(fill, _lastFill))
            {
                _lastFill = fill;
                _barFill.SetColor(fill);
            }
        }

        private static bool SameColor(Color a, Color b)
        {
            return Math.Abs(a.r - b.r) < 0.002f && Math.Abs(a.g - b.g) < 0.002f
                && Math.Abs(a.b - b.b) < 0.002f && Math.Abs(a.a - b.a) < 0.002f;
        }

        private static void UpdateTimelineRowsLocked(BootProgressSnapshot snap, float dt)        {
            if (ReferenceEquals(_timelineViewport, null) || snap.Timeline == null || snap.Timeline.Count == 0)
                return;

            var entries = snap.Timeline;
            int focusIndex = entries.Count - 1;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var s = entries[i].Status;
                if (s == BootTimelineStatus.Active || s == BootTimelineStatus.Highlight)
                {
                    focusIndex = i;
                    break;
                }
            }
            if (focusIndex == entries.Count - 1 && entries[focusIndex].Status == BootTimelineStatus.Pending)
            {
                for (int i = focusIndex - 1; i >= 0; i--)
                {
                    if (entries[i].Status != BootTimelineStatus.Pending)
                    {
                        focusIndex = i;
                        break;
                    }
                }
            }

            int startIndex = Math.Max(0, focusIndex - (MaxVisibleRows - 1));

            var activeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = startIndex; i <= focusIndex; i++) activeIds.Add(entries[i].Id);

            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                if (!activeIds.Contains(_rows[i].Id))
                {
                    var old = _rows[i];
                    _rows.RemoveAt(i);
                    _rowMap.Remove(old.Id);
                    if (!ReferenceEquals(old.Root, null)) WidgetService.Destroy(old.Root);
                }
            }

            float dampPos = BootOverlayVisuals.DampFactor(11f, dt);
            float dampAlpha = BootOverlayVisuals.DampFactor(9f, dt);

            for (int i = startIndex; i <= focusIndex; i++)
            {
                var entry = entries[i];
                int offset = focusIndex - i;

                RowVisual row;
                bool isNew = !_rowMap.TryGetValue(entry.Id, out row);
                if (isNew)
                {
                    row = CreateRowVisualLocked(entry);
                    if (row == null) continue;
                    _rows.Add(row);
                    _rowMap[entry.Id] = row;
                    row.TargetY = FocusRowY + offset * RowSpacing;
                    row.CurrentY = row.TargetY - 24f;
                    row.CurrentAlpha = 0f;
                }

                bool extraGapForHighlight = offset > 0 && entries[focusIndex].Status == BootTimelineStatus.Highlight;
                row.TargetY = FocusRowY + offset * RowSpacing + (extraGapForHighlight ? 14f : 0f);
                row.TargetAlpha = TargetAlphaForOffset(offset);

                row.CurrentY += (row.TargetY - row.CurrentY) * dampPos;
                row.CurrentAlpha += (row.TargetAlpha - row.CurrentAlpha) * dampAlpha;

                try { row.Root.anchoredPosition = new Vector2(0f, row.CurrentY); } catch { }

                if (row.Group != null)
                    BootOverlayVisuals.SetCanvasGroupAlpha(row.Group, row.CurrentAlpha);

                UpdateRowStylingLocked(row, entry, offset);
            }
        }

        private static RowVisual CreateRowVisualLocked(BootTimelineEntry entry)
        {
            var root = BootOverlayVisuals.CreateRect("Row_" + entry.Id, _timelineViewport);
            if (ReferenceEquals(root, null)) return null;

            WidgetService.Anchor(root, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 0f), new Vector2(0f, 70f));
            root.pivot = new Vector2(0.5f, 0.5f);

            var group = BootOverlayVisuals.AttachCanvasGroup(root.gameObject, 0f);

            var dot = WidgetService.Panel(root, LineRose, rounded: true);
            if (dot != null)
            {
                WidgetService.Anchor(dot.Rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(18f, -5f), new Vector2(28f, 5f));
            }

            object titleShadow = null;
            var title = WidgetService.Text(root, "", 28, Color.white, WidgetAnchor.MiddleLeft);
            if (title != null)
            {
                WidgetService.Anchor(title.Rect, new Vector2(0f, 0.42f), new Vector2(1f, 1f),
                    new Vector2(46f, 0f), new Vector2(-12f, 2f));
                titleShadow = BootOverlayVisuals.TryAttachSoftShadow(title.GameObject, TextShadowColor, new Vector2(1.4f, -1.4f));
            }

            object subShadow = null;
            var sub = WidgetService.Text(root, "", 15, Color.white, WidgetAnchor.MiddleLeft);
            if (sub != null)
            {
                WidgetService.Anchor(sub.Rect, new Vector2(0f, 0f), new Vector2(1f, 0.42f),
                    new Vector2(46f, 0f), new Vector2(-12f, 0f));
                subShadow = BootOverlayVisuals.TryAttachSoftShadow(sub.GameObject, TextShadowColor, new Vector2(1f, -1f));
            }

            return new RowVisual
            {
                Id = entry.Id,
                Root = root,
                Group = group,
                Dot = dot,
                Title = title,
                Sub = sub,
                TitleShadow = titleShadow,
                SubShadow = subShadow
            };
        }

        private static void UpdateRowStylingLocked(RowVisual row, BootTimelineEntry entry, int offset)
        {
            bool isFocus = offset == 0;
            bool isHighlight = entry.Status == BootTimelineStatus.Highlight;
            string durTag = entry.DurationMs > 0
                ? (isFocus
                    ? "  <size=15><color=#FFFFFF>" + FormatDuration(entry.DurationMs) + "</color></size>"
                    : "  <size=12><color=#6E6975>" + FormatDuration(entry.DurationMs) + "</color></size>")
                : string.Empty;
            string rawTitle = entry.Title ?? "";
            string titleRich = (isFocus ? "<b>" + rawTitle + "</b>" : rawTitle) + durTag;

            if (!string.Equals(titleRich, row.LastTitleText, StringComparison.Ordinal))
            {
                row.LastTitleText = titleRich;
                if (row.Title != null) row.Title.SetText(titleRich);
            }

            string subRich = FormatSubText(entry.Status, entry.SubText, isFocus);
            if (!string.Equals(subRich, row.LastSubText, StringComparison.Ordinal))
            {
                row.LastSubText = subRich;
                if (row.Sub != null) row.Sub.SetText(subRich);
            }

            if (row.LastOffset != offset || row.LastStatus != entry.Status || row.IsHighlight != isHighlight)
            {
                row.LastOffset = offset;
                row.LastStatus = entry.Status;
                row.IsHighlight = isHighlight;

                if (row.Title != null && row.Title.Component != null)
                {
                    int fontSize = isFocus ? (isHighlight ? 34 : 28) : (offset == 1 ? 15 : 14);
                    Color titleColor = isFocus ? Color.white : RowMutedTitle;
                    WidgetService.SetMember(row.Title.Component, "fontSize", fontSize);
                    WidgetService.SetMember(row.Title.Component, "color", titleColor);
                }
                BootOverlayVisuals.SetShadowColor(row.TitleShadow, isFocus ? TextShadowColor : Color.clear);

                if (row.Sub != null && row.Sub.Component != null)
                {
                    int subSize = isFocus ? (isHighlight ? 17 : 15) : (offset == 1 ? 13 : 12);
                    WidgetService.SetMember(row.Sub.Component, "fontSize", subSize);
                }
                BootOverlayVisuals.SetShadowColor(row.SubShadow, isFocus ? TextShadowColor : Color.clear);

                if (row.Dot != null)
                {
                    Color dotColor;
                    if (!isFocus)
                        dotColor = RowMutedDot;
                    else if (isHighlight || entry.Status == BootTimelineStatus.Active)
                        dotColor = new Color(1f, 0.38f, 0.68f, 1f);
                    else if (entry.Status == BootTimelineStatus.Warning)
                        dotColor = new Color(0.99f, 0.80f, 0.25f, 1f);
                    else if (entry.Status == BootTimelineStatus.Succeeded)
                        dotColor = new Color(0.45f, 0.94f, 0.68f, 1f);
                    else
                        dotColor = Color.white;

                    row.Dot.SetColor(dotColor);

                    float dotHalf = isFocus ? 6f : 3.2f;
                    WidgetService.Anchor(row.Dot.Rect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                        new Vector2(23f - dotHalf, -dotHalf), new Vector2(23f + dotHalf, dotHalf));
                }
            }
        }

        private static float TargetAlphaForOffset(int offset)
        {
            if (offset <= 0) return 1f;
            if (offset == 1) return 0.85f;
            if (offset == 2) return 0.62f;
            if (offset == 3) return 0.40f;
            if (offset == 4) return 0.22f;
            if (offset == 5) return 0.08f;
            return 0f;
        }

        private static void UpdateBannerProgressLocked(BootProgressSnapshot snap, float progress)
        {
            float p = BootOverlayVisuals.Clamp01(progress);
            int pct = Math.Min(100, Math.Max(0, (int)Math.Round(p * 100f)));
            string label = "<b>" + (snap.CurrentLabel ?? "正在准备模组") + "</b>  ·  " + pct + "%";

            if (!string.Equals(label, _lastProgressLabel, StringComparison.Ordinal))
            {
                _lastProgressLabel = label;
                if (_progressLabel != null) _progressLabel.SetText(label);
            }

            if (_barFill != null && Math.Abs(p - _lastBarRatio) >= 0.002f)
            {
                _lastBarRatio = p;
                WidgetService.Anchor(_barFill.Rect, Vector2.zero, new Vector2(p, 1f),
                    Vector2.zero, Vector2.zero);
            }

            if (!ReferenceEquals(_mascotStage, null))
            {
                float anchorX = MascotMinAnchorX + (MascotMaxAnchorX - MascotMinAnchorX) * p;
                try
                {
                    if (Math.Abs(_mascotStage.anchorMin.x - anchorX) >= 0.0005f)
                    {
                        _mascotStage.anchorMin = new Vector2(anchorX, 0f);
                        _mascotStage.anchorMax = new Vector2(anchorX, 0f);
                    }
                }
                catch { }
            }
        }

        private static void UpdateFooterLocked(BootProgressSnapshot snap)
        {
            string elapsed = (snap.ElapsedMs / 1000.0).ToString("0.1") + "s";
            string tip = _waitingUserClick ? "  ·  按 Enter 或点击进入游戏" : "";
            string footer = "<color=#FFFFFF><b>v" + SdkVersion.Current + "</b></color>  ·  CesiumLoader  ·  "
                + snap.TotalMods + " 个模组 · " + elapsed + tip;

            if (!string.Equals(footer, _lastFooter, StringComparison.Ordinal))
            {
                _lastFooter = footer;
                if (_footerText != null) _footerText.SetText(footer);
            }
        }

        private static string FormatDuration(long ms)
        {
            if (ms < 100) return ms + " ms";
            return (ms / 1000.0).ToString("0.1") + " 秒";
        }

        private static string FormatSubText(BootTimelineStatus status, string text, bool isFocus)
        {
            string safe = text ?? "";
            if (!isFocus)
            {
                switch (status)
                {
                    case BootTimelineStatus.Succeeded:
                    case BootTimelineStatus.Highlight:
                        return "<color=#706B77>✓  " + safe + "</color>";
                    case BootTimelineStatus.Warning:
                        return "<color=#9A7B3E>!  " + safe + "</color>";
                    default:
                        return "<color=#706B77>·  " + safe + "</color>";
                }
            }

            switch (status)
            {
                case BootTimelineStatus.Succeeded:
                case BootTimelineStatus.Highlight:
                    return "<color=#6EE7B7>✓</color>  <color=#FFFFFF>" + safe + "</color>";
                case BootTimelineStatus.Warning:
                    return "<color=#FCD34D>!</color>  <color=#FFFFFF>" + safe + "</color>";
                case BootTimelineStatus.Active:
                    return "<color=#FF8CC3>●</color>  <color=#FFFFFF>" + safe + "</color>";
                default:
                    return "<color=#FFFFFF>·  " + safe + "</color>";
            }
        }

        // =====================================================================
        // 工具与销毁
        // =====================================================================

        private static void SetVisibleLocked(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            if (_canvas != null) _canvas.SetActive(visible);
        }

        private static void SetBlockingLocked(bool blocking)
        {
            if (_blockingInput == blocking) return;
            _blockingInput = blocking;
            if (_solidBase != null) _solidBase.SetRaycastTarget(blocking);
            if (_banner != null) _banner.SetRaycastTarget(blocking);
        }

        private static void DisposeScopeOnlyLocked()
        {
            var mascot = _mascot;
            var scope = _scope;
            var visuals = _visuals;
            _mascot = null;
            _scope = null;
            _visuals = null;
            try { if (mascot != null) mascot.Dispose(); } catch { }
            try { if (scope != null) scope.Dispose(); } catch { }
            try { if (visuals != null) visuals.Dispose(); } catch { }
        }

        private static void ResetHandlesLocked()
        {
            _built = false;
            _canvas = null;
            _rootRect = null;
            _rootGroup = null;
            _solidBase = null;
            _timelineViewport = null;
            _spineBase = null;
            _spineActive = null;
            _pulseRingRect = null;
            _pulseRingRaw = null;
            _rows.Clear();
            _rowMap.Clear();
            _banner = null;
            _progressGroup = null;
            _progressLabel = null;
            _barTrack = null;
            _barFill = null;
            _buttonGroup = null;
            _buttonRoot = null;
            _quitButton = null;
            _enterButton = null;
            _footerText = null;
            _mascotStage = null;
            _lastProgressLabel = null;
            _lastFooter = null;
            _lastBarRatio = -1f;
            _lastBackground = new Color(-1f, -1f, -1f, -1f);
            _lastBanner = new Color(-1f, -1f, -1f, -1f);
            _lastFill = new Color(-1f, -1f, -1f, -1f);
        }

        private static void EnsureMainThreadPumpSafely()
        {
            try { MainThread.Initialize(); } catch { }
        }

        private static string TryReadPlayerNickSafely()
        {
            try { return GameBootProbe.TryReadPlayerNick(); }
            catch { return null; }
        }

        private static bool TryCheckGameTransitionSafely()
        {
            try { return GameBootProbe.IsTransitioningToPlayableScene(); }
            catch { return false; }
        }

        private static void QuitGameSafely()
        {
            try { Application.Quit(); } catch { }
        }

        private static bool IsEnterShortcutPressedSafely()
        {
            try
            {
                string keys = _settings.EnterKeys;
                if (string.IsNullOrWhiteSpace(keys)) keys = "Enter,Space";

                string[] parts = keys.Split(',', ';', '|');
                for (int i = 0; i < parts.Length; i++)
                {
                    string name = parts[i] == null ? null : parts[i].Trim();
                    if (string.IsNullOrEmpty(name)) continue;

                    KeyCode code;
                    if (!TryParseKey(name, out code)) continue;
                    if (InputService.IsKeyPressed(code)) return true;
                }
                return false;
            }
            catch { return false; }
        }

        /// <summary>解析快捷键名(容忍 return/enter/space/小键盘前缀)。</summary>
        private static bool TryParseKey(string name, out KeyCode code)
        {
            switch (name.ToLowerInvariant())
            {
                case "enter":
                case "return": code = KeyCode.Return; return true;
                case "keypadenter":
                case "numpadenter": code = KeyCode.KeypadEnter; return true;
                case "space":
                case "空格": code = KeyCode.Space; return true;
                default:
                    try { code = (KeyCode)Enum.Parse(typeof(KeyCode), name, true); return true; }
                    catch { code = KeyCode.None; return false; }
            }
        }

        private static bool TryReadPointerCanvasPos(out Vector2 pos, out float sw, out float sh)
        {
            pos = Vector2.zero;
            sw = 0f;
            sh = 0f;
            try
            {
                if (!InputService.TryGetMousePosition(out pos)) return false;
                sw = Screen.width;
                sh = Screen.height;
                return sw > 0f && sh > 0f;
            }
            catch { return false; }
        }

        private static float ReadUnscaledDeltaTimeSafely()
        {
            try { return ReadUnscaledDeltaTimeCore(); }
            catch { return 0.016f; }
        }

        private static float ReadUnscaledDeltaTimeCore()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.1f) return 0.016f;
            return dt;
        }

        private static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta) return target;
            return current + Math.Sign(target - current) * maxDelta;
        }
    }
}
