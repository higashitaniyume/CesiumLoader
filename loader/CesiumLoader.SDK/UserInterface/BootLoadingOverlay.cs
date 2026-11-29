using System;
using System.Threading;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.Scheduling;
using UnityEngine;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 方案 A 全屏加载遮罩(基于 <see cref="WidgetService"/> uGUI 独立 Canvas):
    ///  - 仅在游戏从登录页切入可玩场景之后显示, 绝不遮挡登录页交互;
    ///  - 实时展示 <see cref="BootCoordinator"/> 汇总的模组初始化与异步资源预热进度;
    ///  - 开启全屏射线拦截与输入屏蔽, 防止加载未完成时误触大厅按钮;
    ///  - 全部就绪后短暂停留并平滑淡出销毁(不支持 CanvasGroup 时自动退化为直接收起)。
    /// </summary>
    public static class BootLoadingOverlay
    {
        private const int OverlaySortingOrder = 30000;
        private const float CardWidth = 680f;
        private const float CardHeight = 236f;
        private const float BarWidth = 600f;
        private const float BarHeight = 14f;
        private const float CompleteHoldSeconds = 0.16f;
        private const float FadeOutSeconds = 0.24f;

        private static readonly object _stateLock = new object();
        private static int _installed;
        private static bool _blockingInput;
        private static bool _finished;
        private static bool _warnedUnavailable;
        private static bool _notifiedIssues;

        private static UpdateSubscription _subscription;
        private static WidgetScope _scope;
        private static WidgetHandle _canvas;
        private static WidgetHandle _backdrop;
        private static WidgetHandle _card;
        private static WidgetHandle _titleText;
        private static WidgetHandle _percentText;
        private static WidgetHandle _statusText;
        private static WidgetHandle _barTrack;
        private static WidgetHandle _barFill;
        private static WidgetHandle _detailText;
        private static WidgetHandle _elapsedText;
        private static object _canvasGroup;

        private static Type _canvasGroupType;
        private static bool _canvasGroupResolved;

        private static bool _built;
        private static bool _visible;
        private static bool _fadingOut;
        private static float _displayProgress;
        private static float _completeHoldElapsed;
        private static float _fadeElapsed;
        private static float _pulseElapsed;
        private static string _lastTitle;
        private static string _lastPercent;
        private static string _lastStatus;
        private static string _lastDetail;
        private static string _lastElapsed;
        private static float _lastBarFillRatio = -1f;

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

        /// <summary>
        /// 挂载每帧更新驱动(线程安全、幂等、不阻塞调用线程)。
        /// </summary>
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

        internal static void Tick()
        {
            BootProgressSnapshot snap = BootCoordinator.TickAndGetSnapshot();
            float dt = ReadUnscaledDeltaTimeSafely();

            UpdateSubscription subToDispose = null;
            WidgetScope scopeToDispose = null;
            bool shouldNotify = false;
            int notifyIssues = 0;

            lock (_stateLock)
            {
                if (_finished) return;

                if (snap.Phase == BootPhase.Completed)
                {
                    HandleCompletedLocked(snap, dt, out subToDispose, out scopeToDispose, out shouldNotify, out notifyIssues);
                }
                else if (!snap.ShouldShowOverlay)
                {
                    SetBlockingLocked(false);
                }
                else if (EnsureBuiltLocked())
                {
                    SetVisibleLocked(true);
                    SetBlockingLocked(true);
                    UpdateContentLocked(snap, dt);
                }
            }

            FinishExternalCleanup(subToDispose, scopeToDispose, shouldNotify, notifyIssues);
        }

        internal static void ResetForTesting()
        {
            UpdateSubscription sub;
            WidgetScope scope;
            lock (_stateLock)
            {
                sub = _subscription;
                scope = _scope;
                _subscription = null;
                _scope = null;
                ResetHandlesLocked();
                _installed = 0;
                _blockingInput = false;
                _finished = false;
                _warnedUnavailable = false;
                _notifiedIssues = false;
                _visible = false;
                _fadingOut = false;
                _displayProgress = 0f;
                _completeHoldElapsed = 0f;
                _fadeElapsed = 0f;
                _pulseElapsed = 0f;
            }

            try { if (sub != null) sub.Dispose(); } catch { }
            try { if (scope != null) scope.Dispose(); } catch { }
        }

        private static void HandleCompletedLocked(BootProgressSnapshot snap, float dt,
            out UpdateSubscription subToDispose, out WidgetScope scopeToDispose,
            out bool shouldNotify, out int notifyIssues)
        {
            subToDispose = null;
            scopeToDispose = null;
            shouldNotify = false;
            notifyIssues = 0;

            if (!_built || !_visible)
            {
                CleanupAndFinishLocked(snap, out subToDispose, out scopeToDispose, out shouldNotify, out notifyIssues);
                return;
            }

            if (!_fadingOut)
            {
                _fadingOut = true;
                _completeHoldElapsed = 0f;
                _fadeElapsed = 0f;
            }

            _displayProgress = MoveTowards(_displayProgress, 1f, Math.Max(0.03f, dt * 4f));
            UpdateProgressVisualsLocked(snap, _displayProgress);

            if (_completeHoldElapsed < CompleteHoldSeconds)
            {
                _completeHoldElapsed += dt;
                return;
            }

            // 淡出阶段放开输入屏蔽, 避免最后 0.2s 感觉像卡顿
            SetBlockingLocked(false);

            if (_canvasGroup == null)
            {
                CleanupAndFinishLocked(snap, out subToDispose, out scopeToDispose, out shouldNotify, out notifyIssues);
                return;
            }

            _fadeElapsed += dt;
            float alpha = 1f - Clamp01(_fadeElapsed / FadeOutSeconds);
            WidgetService.SetMember(_canvasGroup, "alpha", alpha);

            if (alpha <= 0.001f)
            {
                CleanupAndFinishLocked(snap, out subToDispose, out scopeToDispose, out shouldNotify, out notifyIssues);
            }
        }

        private static void CleanupAndFinishLocked(BootProgressSnapshot snap,
            out UpdateSubscription subToDispose, out WidgetScope scopeToDispose,
            out bool shouldNotify, out int notifyIssues)
        {
            subToDispose = _subscription;
            scopeToDispose = _scope;
            _subscription = null;
            _scope = null;
            ResetHandlesLocked();
            _visible = false;
            _fadingOut = false;
            _blockingInput = false;
            _finished = true;

            shouldNotify = !_notifiedIssues && snap != null && (snap.TimedOutCount > 0 || snap.FailedMods > 0);
            if (shouldNotify) _notifiedIssues = true;
            notifyIssues = snap != null ? snap.TimedOutCount + snap.FailedMods : 0;
        }

        private static void FinishExternalCleanup(UpdateSubscription sub, WidgetScope scope, bool shouldNotify, int issues)
        {
            try { if (sub != null) sub.Dispose(); } catch { }
            try { if (scope != null) scope.Dispose(); } catch { }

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

        private static bool EnsureBuiltLocked()
        {
            if (_built)
            {
                if (_canvas != null && _canvas.IsAlive) return true;
                // 切场景导致画布被销毁时重建, 防止进度展示中途消失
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

            var scope = WidgetService.CreateScope("cesium-boot-overlay");
            var canvas = scope.Track(WidgetService.Canvas("CesiumBootLoadingCanvas", OverlaySortingOrder, persist: true));
            if (canvas == null)
            {
                scope.Dispose();
                return false;
            }
            WidgetService.EnsureEventSystem();

            // 1. 全屏拦截背景
            var backdrop = WidgetService.Panel(canvas.Rect, new Color(0.035f, 0.045f, 0.075f, 0.92f), rounded: false);
            if (backdrop == null)
            {
                scope.Dispose();
                return false;
            }
            WidgetService.Stretch(backdrop.Rect);
            backdrop.SetRaycastTarget(true);
            scope.Track(backdrop);

            // 2. 居中主卡片
            var card = WidgetService.Panel(backdrop.Rect, new Color(0.075f, 0.095f, 0.145f, 0.98f), rounded: true);
            if (card == null)
            {
                scope.Dispose();
                return false;
            }
            WidgetService.Place(card.Rect, WidgetAnchor.Center, new Vector2(0f, 12f), new Vector2(CardWidth, CardHeight));
            card.SetRaycastTarget(true);
            scope.Track(card);

            // 顶部强调条
            var accent = WidgetService.Panel(card.Rect, new Color(0.36f, 0.65f, 0.98f, 0.95f), rounded: true);
            if (accent != null)
            {
                WidgetService.Place(accent.Rect, WidgetAnchor.Top, new Vector2(0f, -10f), new Vector2(CardWidth - 48f, 4f));
                scope.Track(accent);
            }

            // 标题 + 百分比
            var title = WidgetService.Text(card.Rect, "CesiumLoader · 正在准备模组", 24, Color.white, WidgetAnchor.TopLeft);
            if (title != null)
            {
                WidgetService.Place(title.Rect, WidgetAnchor.TopLeft, new Vector2(40f, -28f), new Vector2(460f, 34f));
                scope.Track(title);
            }

            var percent = WidgetService.Text(card.Rect, "0%", 24, new Color(0.58f, 0.80f, 1f, 1f), WidgetAnchor.TopRight);
            if (percent != null)
            {
                WidgetService.Place(percent.Rect, WidgetAnchor.TopRight, new Vector2(-40f, -28f), new Vector2(120f, 34f));
                scope.Track(percent);
            }

            // 当前模组/阶段说明
            var status = WidgetService.Text(card.Rect, "正在初始化运行环境...", 18, new Color(0.89f, 0.92f, 0.97f, 1f), WidgetAnchor.MiddleLeft);
            if (status != null)
            {
                WidgetService.Place(status.Rect, WidgetAnchor.TopLeft, new Vector2(40f, -76f), new Vector2(BarWidth, 30f));
                scope.Track(status);
            }

            // 进度条轨道 + 填充
            var track = WidgetService.Panel(card.Rect, new Color(0.14f, 0.17f, 0.25f, 1f), rounded: true);
            WidgetHandle fill = null;
            if (track != null)
            {
                WidgetService.Place(track.Rect, WidgetAnchor.Top, new Vector2(0f, -124f), new Vector2(BarWidth, BarHeight));
                scope.Track(track);

                fill = WidgetService.Panel(track.Rect, new Color(0.35f, 0.68f, 1f, 1f), rounded: true);
                if (fill != null)
                {
                    WidgetService.Anchor(fill.Rect, Vector2.zero, new Vector2(0.02f, 1f),
                        new Vector2(2f, 2f), new Vector2(-2f, -2f));
                    scope.Track(fill);
                }
            }

            // 底部详情与耗时
            var detail = WidgetService.Text(card.Rect, "", 14, new Color(0.62f, 0.69f, 0.80f, 1f), WidgetAnchor.BottomLeft);
            if (detail != null)
            {
                WidgetService.Place(detail.Rect, WidgetAnchor.BottomLeft, new Vector2(40f, 24f), new Vector2(480f, 24f));
                scope.Track(detail);
            }

            var elapsed = WidgetService.Text(card.Rect, "0.0s", 14, new Color(0.62f, 0.69f, 0.80f, 1f), WidgetAnchor.BottomRight);
            if (elapsed != null)
            {
                WidgetService.Place(elapsed.Rect, WidgetAnchor.BottomRight, new Vector2(-40f, 24f), new Vector2(100f, 24f));
                scope.Track(elapsed);
            }

            // 卡片下方极简提示
            var tip = WidgetService.Text(backdrop.Rect, "全部模组与资源就绪后将自动进入游戏", 13,
                new Color(0.48f, 0.54f, 0.65f, 0.9f), WidgetAnchor.Center);
            if (tip != null)
            {
                WidgetService.Place(tip.Rect, WidgetAnchor.Center, new Vector2(0f, -132f), new Vector2(560f, 24f));
                scope.Track(tip);
            }

            _scope = scope;
            _canvas = canvas;
            _backdrop = backdrop;
            _card = card;
            _titleText = title;
            _percentText = percent;
            _statusText = status;
            _barTrack = track;
            _barFill = fill;
            _detailText = detail;
            _elapsedText = elapsed;
            _canvasGroup = TryAttachCanvasGroup(canvas.GameObject);
            _built = true;
            return true;
        }

        private static void UpdateContentLocked(BootProgressSnapshot snap, float dt)
        {
            _pulseElapsed += dt;
            float speed = snap.Progress > _displayProgress ? Math.Max(0.02f, dt * 3.2f) : 0f;
            _displayProgress = speed > 0f ? MoveTowards(_displayProgress, snap.Progress, speed) : _displayProgress;
            if (_displayProgress < snap.Progress && snap.Progress - _displayProgress < 0.005f)
                _displayProgress = snap.Progress;

            UpdateProgressVisualsLocked(snap, _displayProgress);
        }

        private static void UpdateProgressVisualsLocked(BootProgressSnapshot snap, float shownProgress)
        {
            float p = Clamp01(shownProgress);
            int dots = ((int)(_pulseElapsed * 2.5f)) % 4;
            string suffix = snap.Phase == BootPhase.Completed ? "" : new string('.', dots);
            string title = snap.Phase == BootPhase.Completed
                ? "CesiumLoader · 模组准备就绪"
                : "CesiumLoader · 正在准备模组" + suffix;

            if (!string.Equals(title, _lastTitle, StringComparison.Ordinal))
            {
                _lastTitle = title;
                if (_titleText != null) _titleText.SetText(title);
            }

            string pct = Math.Min(100, Math.Max(0, (int)Math.Round(p * 100f))) + "%";
            if (!string.Equals(pct, _lastPercent, StringComparison.Ordinal))
            {
                _lastPercent = pct;
                if (_percentText != null) _percentText.SetText(pct);
            }

            string status = snap.CurrentLabel ?? "";
            if (!string.Equals(status, _lastStatus, StringComparison.Ordinal))
            {
                _lastStatus = status;
                if (_statusText != null) _statusText.SetText(status);
            }

            string detail = snap.DetailText ?? "";
            if (!string.Equals(detail, _lastDetail, StringComparison.Ordinal))
            {
                _lastDetail = detail;
                if (_detailText != null) _detailText.SetText(detail);
            }

            string elapsed = (snap.ElapsedMs / 1000.0).ToString("0.0") + "s";
            if (!string.Equals(elapsed, _lastElapsed, StringComparison.Ordinal))
            {
                _lastElapsed = elapsed;
                if (_elapsedText != null) _elapsedText.SetText(elapsed);
            }

            float barRatio = Math.Max(0.02f, p);
            if (_barFill != null && Math.Abs(barRatio - _lastBarFillRatio) >= 0.002f)
            {
                _lastBarFillRatio = barRatio;
                WidgetService.Anchor(_barFill.Rect, Vector2.zero, new Vector2(barRatio, 1f),
                    new Vector2(2f, 2f), new Vector2(-2f, -2f));
            }
        }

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
            if (_backdrop != null) _backdrop.SetRaycastTarget(blocking);
            if (_card != null) _card.SetRaycastTarget(blocking);
        }

        private static void DisposeScopeOnlyLocked()
        {
            var scope = _scope;
            _scope = null;
            try { if (scope != null) scope.Dispose(); } catch { }
        }

        private static void ResetHandlesLocked()
        {
            _built = false;
            _canvas = null;
            _backdrop = null;
            _card = null;
            _titleText = null;
            _percentText = null;
            _statusText = null;
            _barTrack = null;
            _barFill = null;
            _detailText = null;
            _elapsedText = null;
            _canvasGroup = null;
            _lastTitle = null;
            _lastPercent = null;
            _lastStatus = null;
            _lastDetail = null;
            _lastElapsed = null;
            _lastBarFillRatio = -1f;
        }

        private static object TryAttachCanvasGroup(GameObject go)
        {
            if (go == null) return null;
            try
            {
                if (!_canvasGroupResolved)
                {
                    _canvasGroupResolved = true;
                    _canvasGroupType = RuntimeAssemblyService.FindType("UnityEngine.CanvasGroup");
                }
                if (_canvasGroupType == null) return null;
                var group = GameObjectUtil.AddComponent(go, _canvasGroupType);
                if (group != null) WidgetService.SetMember(group, "alpha", 1f);
                return group;
            }
            catch { return null; }
        }

        private static void EnsureMainThreadPumpSafely()
        {
            try { MainThread.Initialize(); } catch { }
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

        private static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }
    }
}
