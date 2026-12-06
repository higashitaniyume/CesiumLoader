using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.UserInterface;
using UnityEngine;

namespace UpdateNoticeMod
{
    /// <summary>
    /// 左上角的更新吐司：白色圆角卡片 + 绿色对勾 + 一行标题/一行版本，底部绿色进度条倒计时，
    /// 到点后淡出收回。点卡片打开详情面板，点 × 立即收回。
    ///
    /// 动画全部由 <see cref="Tick"/> 逐帧驱动：滑动改 anchoredPosition，淡入淡出改各控件颜色的 alpha
    /// （SDK 没有 CanvasGroup 封装）。计时用 <see cref="DateTime.UtcNow"/>，不受加载器变速影响。
    ///
    /// 坐标是 CanvasScaler 参考分辨率（1920×1080）下的像素。
    /// </summary>
    internal sealed class UpdateToast : IDisposable
    {
        private const int SortingOrder = 3001;

        private const float Width = 400f;
        private const float Height = 68f;
        private const float Margin = 24f;

        private const double EnterSeconds = 0.42;
        private const double ExitSeconds = 0.3;

        /// <summary>出现到开始收回的时长（进度条从满走到空）。</summary>
        public const double VisibleSeconds = 5.0;

        private static readonly Color Green = new Color(0.2f, 0.72f, 0.38f, 1f);
        private static readonly Color CardColor = new Color(1f, 1f, 1f, 0.98f);
        private static readonly Color TitleColor = new Color(0.13f, 0.14f, 0.17f, 1f);
        private static readonly Color SubtitleColor = new Color(0.42f, 0.45f, 0.5f, 1f);
        private static readonly Color CloseColor = new Color(0.5f, 0.52f, 0.56f, 1f);

        private readonly ModLogger _log;
        private readonly Action _open;

        private readonly List<Fade> _fades = new List<Fade>();

        private WidgetScope _scope;
        private WidgetHandle _root;
        private WidgetHandle _title;
        private WidgetHandle _subtitle;
        private WidgetHandle _bar;

        private bool _built;
        private bool _barVisible = true;
        private bool _disposed;
        private bool _warnedUnavailable;

        private Phase _phase = Phase.Hidden;
        private DateTime _shownAt;
        private DateTime _exitAt;
        private float _exitFromX;

        private enum Phase { Hidden, Showing, Leaving }

        private struct Fade
        {
            public WidgetHandle Handle;
            public Color Color;
        }

        public UpdateToast(ModLogger log, Action open)
        {
            _log = log;
            _open = open;
        }

        public bool IsVisible
        {
            get { return _phase != Phase.Hidden; }
        }

        // =====================================================================
        // 对外
        // =====================================================================

        public void Show(string title, string subtitle)
        {
            if (_disposed) return;
            if (!EnsureBuilt()) return;

            SetText(_title, "<b>" + (title ?? "") + "</b>");
            SetText(_subtitle, subtitle ?? "");

            _shownAt = DateTime.UtcNow;
            _phase = Phase.Showing;
            _barVisible = !_barVisible;   // 强制下一帧重设进度条显隐
            ApplyFrame(_shownAt);
            _root.SetActive(true);
        }

        /// <summary>播放收回动画（已经在收回或没显示时什么都不做）。</summary>
        public void Dismiss()
        {
            if (_phase != Phase.Showing) return;
            _exitFromX = CurrentX(DateTime.UtcNow);
            _exitAt = DateTime.UtcNow;
            _phase = Phase.Leaving;
        }

        /// <summary>不播动画，直接藏起来（打开详情面板时用）。</summary>
        public void HideNow()
        {
            _phase = Phase.Hidden;
            if (_root != null) _root.SetActive(false);
        }

        /// <summary>每帧调用一次。</summary>
        public void Tick()
        {
            if (_phase == Phase.Hidden || _disposed) return;

            if (_root == null || !_root.IsAlive)
            {
                // 画布被带走了：吐司本来就是一次性的，不补显示。
                _phase = Phase.Hidden;
                return;
            }

            var now = DateTime.UtcNow;
            if (_phase == Phase.Showing && (now - _shownAt).TotalSeconds >= VisibleSeconds)
            {
                _exitFromX = CurrentX(now);
                _exitAt = now;
                _phase = Phase.Leaving;
            }

            ApplyFrame(now);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _phase = Phase.Hidden;
            try { if (_scope != null) _scope.Dispose(); } catch { }
            _scope = null;
            _root = null;
            _fades.Clear();
        }

        // =====================================================================
        // 动画
        // =====================================================================

        private void ApplyFrame(DateTime now)
        {
            float x, alpha, progress;

            if (_phase == Phase.Leaving)
            {
                var t = Clamp01((float)((now - _exitAt).TotalSeconds / ExitSeconds));
                var e = t * t * t;                                   // ease-in cubic
                x = _exitFromX - 48f * e;
                alpha = 1f - e;
                progress = 0f;
                if (t >= 1f)
                {
                    _phase = Phase.Hidden;
                    if (_root != null) _root.SetActive(false);
                    return;
                }
            }
            else
            {
                var elapsed = (now - _shownAt).TotalSeconds;
                x = CurrentX(now);
                alpha = Clamp01((float)(elapsed / (EnterSeconds * 0.6)));
                progress = 1f - Clamp01((float)(elapsed / VisibleSeconds));
            }

            if (_root != null) _root.SetAnchoredPosition(x, -Margin);
            ApplyAlpha(alpha);
            if (_bar != null)
            {
                var barVisible = progress > 0.002f;
                if (barVisible != _barVisible)
                {
                    _barVisible = barVisible;
                    _bar.SetActive(barVisible);
                }
                if (barVisible) _bar.SetSize((Width - 16f) * progress, 3f);
            }
        }

        /// <summary>入场位置：从屏幕左外侧滑入，ease-out-back 带一点回弹。</summary>
        private float CurrentX(DateTime now)
        {
            var t = Clamp01((float)((now - _shownAt).TotalSeconds / EnterSeconds));
            const float s = 1.4f;
            var u = t - 1f;
            var e = 1f + (s + 1f) * u * u * u + s * u * u;
            var from = -(Width + Margin);
            return from + (Margin - from) * e;
        }

        private void ApplyAlpha(float alpha)
        {
            for (var i = 0; i < _fades.Count; i++)
            {
                var f = _fades[i];
                if (f.Handle == null) continue;
                var c = f.Color;
                f.Handle.SetColor(new Color(c.r, c.g, c.b, c.a * alpha));
            }
        }

        private static float Clamp01(float v)
        {
            return v < 0f ? 0f : (v > 1f ? 1f : v);
        }

        // =====================================================================
        // 构建
        // =====================================================================

        private bool EnsureBuilt()
        {
            if (_disposed) return false;
            if (_built)
            {
                if (_root != null && _root.IsAlive) return true;
                ResetBuild();
            }

            if (!WidgetService.IsAvailable)
            {
                if (!_warnedUnavailable)
                {
                    _warnedUnavailable = true;
                    _log.Warn("uGUI 不可用，更新吐司无法显示：" + WidgetService.UnavailableReason);
                }
                return false;
            }

            _scope = WidgetService.CreateScope("update-toast");
            var canvas = _scope.Track(WidgetService.Canvas("UpdateNoticeToastCanvas", SortingOrder, persist: true));
            if (canvas == null)
            {
                _log.Warn("吐司构建失败：Canvas 创建失败");
                return false;
            }
            WidgetService.EnsureEventSystem();

            // 根节点透明，只负责整体位移；阴影和卡片都挂在它下面。
            _root = WidgetService.Panel(canvas.Rect, new Color(0f, 0f, 0f, 0f));
            if (_root == null)
            {
                _log.Warn("吐司构建失败：根节点创建失败");
                return false;
            }
            WidgetService.Place(_root.Rect, WidgetAnchor.TopLeft, new Vector2(Margin, -Margin), new Vector2(Width, Height));
            _scope.Track(_root);

            // 两层浅阴影，模拟视频里卡片下方的柔和投影。
            Shadow(new Vector2(-6f, -9f), new Vector2(6f, 3f), 0.06f);
            Shadow(new Vector2(-2f, -4f), new Vector2(2f, 1f), 0.10f);

            var card = Faded(WidgetService.Panel(_root.Rect, CardColor, rounded: true), CardColor);
            if (card == null)
            {
                _log.Warn("吐司构建失败：卡片创建失败");
                return false;
            }
            WidgetService.Stretch(card.Rect);

            // 整张卡片可点：透明按钮铺满，排在最前面，后面的文字不接收命中，× 按钮在它之上。
            if (WidgetService.IsButtonAvailable)
            {
                var hit = WidgetService.Button(card.Rect, new Color(1f, 1f, 1f, 0f), rounded: false);
                if (hit != null)
                {
                    WidgetService.Stretch(hit.Rect);
                    WidgetService.SetOnClick(hit.Rect, () =>
                    {
                        if (_disposed || _phase == Phase.Hidden) return;
                        if (_open != null) _open();
                    });
                }
            }

            BuildCheckIcon(card.Rect);

            _title = Faded(WidgetService.Text(card.Rect, "", 17, TitleColor, WidgetAnchor.MiddleLeft), TitleColor);
            if (_title != null)
            {
                WidgetService.Place(_title.Rect, WidgetAnchor.TopLeft, new Vector2(54f, -11f), new Vector2(Width - 54f - 44f, 24f));
            }

            _subtitle = Faded(WidgetService.Text(card.Rect, "", 13, SubtitleColor, WidgetAnchor.MiddleLeft), SubtitleColor);
            if (_subtitle != null)
            {
                WidgetService.Place(_subtitle.Rect, WidgetAnchor.TopLeft, new Vector2(54f, -36f), new Vector2(Width - 54f - 44f, 20f));
            }

            if (WidgetService.IsButtonAvailable)
            {
                var close = WidgetService.Button(card.Rect, new Color(1f, 1f, 1f, 0f), rounded: false);
                if (close != null)
                {
                    WidgetService.Place(close.Rect, WidgetAnchor.MiddleRight, new Vector2(-8f, 2f), new Vector2(30f, 30f));
                    var x = Faded(WidgetService.Text(close.Rect, "×", 20, CloseColor, WidgetAnchor.Center), CloseColor);
                    if (x != null) WidgetService.Stretch(x.Rect);
                    WidgetService.SetOnClick(close.Rect, () =>
                    {
                        if (_disposed) return;
                        Dismiss();
                    });
                }
            }

            _bar = Faded(WidgetService.Panel(card.Rect, Green, rounded: true), Green);
            if (_bar != null)
            {
                WidgetService.Place(_bar.Rect, WidgetAnchor.BottomLeft, new Vector2(8f, 3f), new Vector2(Width - 16f, 3f));
            }

            _root.SetActive(false);
            _built = true;
            return true;
        }

        private void Shadow(Vector2 offsetMin, Vector2 offsetMax, float alpha)
        {
            var shadow = Faded(WidgetService.Panel(_root.Rect, new Color(0f, 0f, 0f, alpha), rounded: true), new Color(0f, 0f, 0f, alpha));
            if (shadow != null)
            {
                WidgetService.Anchor(shadow.Rect, Vector2.zero, Vector2.one, offsetMin, offsetMax);
            }
        }

        /// <summary>绿色圆环 + 对勾。对勾用两根旋转的细条拼，不依赖字体里有没有 ✓ 字形。</summary>
        private void BuildCheckIcon(RectTransform parent)
        {
            var ring = Faded(WidgetService.Panel(parent, Green, rounded: true), Green);
            if (ring == null) return;
            WidgetService.Place(ring.Rect, WidgetAnchor.MiddleLeft, new Vector2(18f, 2f), new Vector2(24f, 24f));

            var hole = Faded(WidgetService.Panel(ring.Rect, Color.white, rounded: true), Color.white);
            if (hole != null) WidgetService.Place(hole.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(19.5f, 19.5f));

            // 短臂 (-4.5,0)→(-1.5,-3)，长臂 (-1.5,-3)→(4.5,3.5)：竖条旋转到对应方向。
            Stroke(ring.Rect, new Vector2(-3f, -1.5f), 4.6f, 45f);
            Stroke(ring.Rect, new Vector2(1.5f, 0.25f), 9.2f, -42.7f);
        }

        private void Stroke(RectTransform parent, Vector2 center, float length, float angle)
        {
            var stroke = Faded(WidgetService.Panel(parent, Green), Green);
            if (stroke == null) return;
            WidgetService.Place(stroke.Rect, WidgetAnchor.Center, center, new Vector2(2.2f, length));
            try { Rotate(stroke.Rect, angle); }
            catch (Exception e) { _log.Warn("对勾旋转失败：" + e.Message); }
        }

        // Transform.localEulerAngles 是 ECall：单独成方法，失败时外层 try/catch 能接住。
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Rotate(RectTransform rect, float angle)
        {
            rect.localEulerAngles = new Vector3(0f, 0f, angle);
        }

        private WidgetHandle Faded(WidgetHandle handle, Color color)
        {
            if (handle == null) return null;
            _fades.Add(new Fade { Handle = handle, Color = color });
            return handle;
        }

        private void ResetBuild()
        {
            try { if (_scope != null) _scope.Dispose(); } catch { }
            _scope = null;
            _root = null;
            _title = null;
            _subtitle = null;
            _bar = null;
            _fades.Clear();
            _built = false;
            _phase = Phase.Hidden;
        }

        private static void SetText(WidgetHandle handle, string text)
        {
            if (handle != null) handle.SetText(text);
        }
    }
}
