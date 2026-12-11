using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Updates;
using CesiumLoader.SDK.UserInterface;
using UnityEngine;

namespace UpdateNoticeMod
{
    /// <summary>
    /// 更新提示详情弹窗（uGUI，经 SDK 的 <see cref="WidgetService"/> 反射创建）。
    ///
    /// 视觉语言与 <see cref="UpdateToast"/> 保持统一：
    ///   - 白色圆角卡片 + 双层柔和阴影 + 1px 浅灰描边 + 轻微屏幕压暗遮罩；
    ///   - 左上角同款圆环状态图标（更新/最新为绿色对勾，失败为红色感叹号，关闭为灰色横杠）+ 左对齐标题与版本副标题 + 右上角 × 关闭；
    ///   - 中部浅灰圆角信息卡片承载版本标签、日期与更新说明；
    ///   - 右下角主次分明的操作按钮（主操作沿用 Toast 同款翡翠绿，次操作为浅灰圆角按钮），底部配同款 3px 状态强调条。
    ///
    /// 坐标基于 CanvasScaler 参考分辨率（1920×1080），面板居中显示，仅按钮接收点击。
    /// </summary>
    internal sealed class UpdatePanel : IDisposable
    {
        private const int SortingOrder = 3000;
        private const float PanelWidth = 560f;
        private const float PanelHeight = 368f;
        private const float SidePadding = 24f;
        private const float ContentWidth = PanelWidth - SidePadding * 2f;

        private const float ButtonWidth = 132f;
        private const float ButtonHeight = 40f;
        private const float ButtonGap = 10f;
        private const float ButtonBottomOffset = 50f;

        /// <summary>正文区一行的最大显示列数（14px 字号、480px 宽，中文 2 列、ASCII 1 列）。</summary>
        private const int MaxNoteColumns = 64;

        // 视觉色板：与 UpdateToast.cs 严格统一
        private static readonly Color Green = new Color(0.20f, 0.72f, 0.38f, 1f);
        private static readonly Color GreenSoft = new Color(0.91f, 0.97f, 0.93f, 1f);
        private static readonly Color ErrorRed = new Color(0.86f, 0.28f, 0.26f, 1f);
        private static readonly Color ErrorSoft = new Color(0.99f, 0.93f, 0.93f, 1f);
        private static readonly Color MutedAccent = new Color(0.50f, 0.54f, 0.60f, 1f);
        private static readonly Color MutedSoft = new Color(0.94f, 0.95f, 0.96f, 1f);

        private static readonly Color ScrimColor = new Color(0.06f, 0.08f, 0.12f, 0.22f);
        private static readonly Color CardColor = new Color(1f, 1f, 1f, 0.985f);
        private static readonly Color CardBorderColor = new Color(0.88f, 0.90f, 0.93f, 0.96f);
        private static readonly Color DividerColor = new Color(0.91f, 0.92f, 0.94f, 1f);
        private static readonly Color SurfaceMutedColor = new Color(0.96f, 0.97f, 0.985f, 1f);
        private static readonly Color SurfaceBorderColor = new Color(0.90f, 0.92f, 0.95f, 1f);

        private static readonly Color TitleColor = new Color(0.13f, 0.14f, 0.17f, 1f);
        private static readonly Color BodyColor = new Color(0.24f, 0.27f, 0.32f, 1f);
        private static readonly Color SubtitleColor = new Color(0.42f, 0.45f, 0.50f, 1f);
        private static readonly Color HintColor = new Color(0.55f, 0.58f, 0.64f, 1f);
        private static readonly Color CloseColor = new Color(0.50f, 0.52f, 0.56f, 1f);

        private static readonly Color SecondaryBtnBg = new Color(0.93f, 0.94f, 0.96f, 1f);
        private static readonly Color SubtleBtnBg = new Color(0.95f, 0.96f, 0.975f, 1f);

        private readonly ModLogger _log;
        private readonly Action _openPage;
        private readonly Action _ignoreVersion;
        private readonly Action _retry;
        private readonly Action _dismiss;

        private readonly List<ButtonSlot> _slots = new List<ButtonSlot>();
        private readonly List<WidgetHandle> _checkGlyphParts = new List<WidgetHandle>();
        private readonly List<WidgetHandle> _errorGlyphParts = new List<WidgetHandle>();
        private readonly List<WidgetHandle> _disabledGlyphParts = new List<WidgetHandle>();

        private WidgetScope _scope;
        private WidgetHandle _root;
        private WidgetHandle _card;
        private WidgetHandle _iconHalo;
        private WidgetHandle _iconRing;
        private WidgetHandle _title;
        private WidgetHandle _version;
        private WidgetHandle _notes;
        private WidgetHandle _hint;
        private WidgetHandle _bottomBar;

        private ButtonSlot _openSlot;
        private ButtonSlot _ignoreSlot;
        private ButtonSlot _retrySlot;
        private ButtonSlot _closeSlot;

        private bool _built;
        private bool _disposed;
        private bool _warnedUnavailable;

        private enum VisualTone { Success, Error, Muted }

        public UpdatePanel(ModLogger log, Action openPage, Action ignoreVersion, Action retry, Action dismiss)
        {
            _log = log;
            _openPage = openPage;
            _ignoreVersion = ignoreVersion;
            _retry = retry;
            _dismiss = dismiss;
        }

        public bool IsVisible { get; private set; }

        /// <summary>
        /// 面板曾经建好、但底层 Canvas 已经没了（场景切换/容器销毁会带走它）。
        /// 调用方据此决定"要不要重建一次"，避免玩家按 F8 只看到空气。
        /// </summary>
        public bool NeedsRebuild
        {
            get { return _built && (_root == null || !_root.IsAlive); }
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

                // 场景切换/容器销毁把 Canvas 带走了：清句柄重建，否则之后按 F8 只会看到空气。
                _log.Info("面板画布已随场景销毁，重建一次");
                ResetBuild();
            }

            if (!WidgetService.IsAvailable)
            {
                if (!_warnedUnavailable)
                {
                    _warnedUnavailable = true;
                    _log.Warn("uGUI 不可用，更新提示面板无法显示：" + WidgetService.UnavailableReason);
                }
                return false;
            }

            _scope = WidgetService.CreateScope("update-notice");

            var canvas = _scope.Track(WidgetService.Canvas("UpdateNoticeCanvas", SortingOrder, persist: true));
            if (canvas == null)
            {
                _log.Warn("面板构建失败：Canvas 创建失败");
                ResetBuild();
                return false;
            }
            WidgetService.EnsureEventSystem();

            // 轻微压暗背景（默认 raycastTarget=false，不拦截游戏操作），让浅色卡片在亮色场景下同样清晰。
            _root = WidgetService.Panel(canvas.Rect, ScrimColor, rounded: false);
            if (_root == null)
            {
                _log.Warn("面板构建失败：根节点创建失败");
                ResetBuild();
                return false;
            }
            WidgetService.Stretch(_root.Rect);
            _scope.Track(_root);

            // 居中卡片容器（承载双层投影、1px 边框与白色圆角主体，结构对齐 UpdateToast）。
            var cardHost = WidgetService.Panel(_root.Rect, new Color(0f, 0f, 0f, 0f), rounded: false);
            if (cardHost == null)
            {
                _log.Warn("面板构建失败：卡片容器创建失败");
                ResetBuild();
                return false;
            }
            WidgetService.Place(cardHost.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(PanelWidth, PanelHeight));

            BuildShadow(cardHost.Rect, new Vector2(-10f, -14f), new Vector2(10f, 4f), 0.07f);
            BuildShadow(cardHost.Rect, new Vector2(-4f, -6f), new Vector2(4f, 2f), 0.11f);

            var border = WidgetService.Panel(cardHost.Rect, CardBorderColor, rounded: true);
            if (border != null)
            {
                WidgetService.Anchor(border.Rect, Vector2.zero, Vector2.one, new Vector2(-1f, -1f), new Vector2(1f, 1f));
            }

            _card = WidgetService.Panel(cardHost.Rect, CardColor, rounded: true);
            if (_card == null)
            {
                _log.Warn("面板构建失败：卡片主体创建失败");
                ResetBuild();
                return false;
            }
            WidgetService.Stretch(_card.Rect);

            // 头部：状态圆环图标 + 左对齐标题/版本副标题 + 右上角 × 关闭按钮
            BuildStatusIcon(_card.Rect);

            _title = WidgetService.Text(_card.Rect, "", 20, TitleColor, WidgetAnchor.MiddleLeft);
            if (_title != null)
            {
                WidgetService.Place(_title.Rect, WidgetAnchor.TopLeft, new Vector2(76f, -18f),
                    new Vector2(PanelWidth - 76f - 56f, 28f));
            }

            _version = WidgetService.Text(_card.Rect, "", 14, SubtitleColor, WidgetAnchor.MiddleLeft);
            if (_version != null)
            {
                WidgetService.Place(_version.Rect, WidgetAnchor.TopLeft, new Vector2(76f, -48f),
                    new Vector2(PanelWidth - 76f - 56f, 22f));
            }

            if (WidgetService.IsButtonAvailable)
            {
                var closeTop = WidgetService.Button(_card.Rect, new Color(1f, 1f, 1f, 0f), rounded: true);
                if (closeTop != null)
                {
                    WidgetService.Place(closeTop.Rect, WidgetAnchor.TopRight, new Vector2(-16f, -16f), new Vector2(34f, 34f));
                    var xLabel = WidgetService.Text(closeTop.Rect, "×", 22, CloseColor, WidgetAnchor.Center);
                    if (xLabel != null) WidgetService.Stretch(xLabel.Rect);
                    WidgetService.SetOnClick(closeTop.Rect, () =>
                    {
                        if (_disposed) return;
                        if (_dismiss != null) _dismiss();
                    });
                }
            }

            // 头部细分隔线
            var divider = WidgetService.Panel(_card.Rect, DividerColor, rounded: false);
            if (divider != null)
            {
                WidgetService.Place(divider.Rect, WidgetAnchor.TopLeft, new Vector2(SidePadding, -84f),
                    new Vector2(ContentWidth, 1f));
            }

            // 中部浅灰圆角信息卡片（带 1px 柔和描边），承载标签/日期与更新说明
            var notesBorder = WidgetService.Panel(_card.Rect, SurfaceBorderColor, rounded: true);
            if (notesBorder != null)
            {
                WidgetService.Place(notesBorder.Rect, WidgetAnchor.TopLeft, new Vector2(SidePadding - 1f, -99f),
                    new Vector2(ContentWidth + 2f, 158f));
            }

            var notesBox = WidgetService.Panel(_card.Rect, SurfaceMutedColor, rounded: true);
            if (notesBox != null)
            {
                WidgetService.Place(notesBox.Rect, WidgetAnchor.TopLeft, new Vector2(SidePadding, -100f),
                    new Vector2(ContentWidth, 156f));

                _notes = WidgetService.Text(notesBox.Rect, "", 14, BodyColor, WidgetAnchor.TopLeft);
                if (_notes != null)
                {
                    WidgetService.Anchor(_notes.Rect, Vector2.zero, Vector2.one,
                        new Vector2(16f, 12f), new Vector2(-16f, -12f));
                }
            }

            // 底部按钮区（主操作翡翠绿 + 次操作浅灰圆角，与浅色卡片风格统一）
            if (WidgetService.IsButtonAvailable)
            {
                _openSlot = MakeButton("<b>打开发布页</b>", Green, Color.white, _openPage);
                _retrySlot = MakeButton("<b>立即重试</b>", Green, Color.white, _retry);
                _ignoreSlot = MakeButton("忽略此版本", SubtleBtnBg, SubtitleColor, _ignoreVersion);
                _closeSlot = MakeButton("稍后再看", SecondaryBtnBg, TitleColor, _dismiss);
            }
            else
            {
                _log.Info("按钮控件不可用（uGUI Button 缺失），面板改用键盘操作提示");
            }

            // 底部辅助提示
            _hint = WidgetService.Text(_card.Rect, "", 12, HintColor, WidgetAnchor.MiddleLeft);
            if (_hint != null)
            {
                WidgetService.Place(_hint.Rect, WidgetAnchor.BottomLeft, new Vector2(SidePadding, 16f),
                    new Vector2(ContentWidth, 20f));
            }

            // 底部 3px 圆角状态强调条：直接呼应 UpdateToast 底部的绿色细条
            _bottomBar = WidgetService.Panel(_card.Rect, Green, rounded: true);
            if (_bottomBar != null)
            {
                WidgetService.Place(_bottomBar.Rect, WidgetAnchor.BottomLeft, new Vector2(12f, 4f),
                    new Vector2(PanelWidth - 24f, 3f));
            }

            SetActive(false);
            _built = true;
            _log.Info("面板已构建：按钮" + (WidgetService.IsButtonAvailable ? "可用" : "不可用") +
                      "，Canvas " + (canvas.IsAlive ? "存活" : "已失效"));
            return true;
        }

        private static void BuildShadow(RectTransform parent, Vector2 offsetMin, Vector2 offsetMax, float alpha)
        {
            var shadow = WidgetService.Panel(parent, new Color(0f, 0f, 0f, alpha), rounded: true);
            if (shadow != null)
            {
                WidgetService.Anchor(shadow.Rect, Vector2.zero, Vector2.one, offsetMin, offsetMax);
            }
        }

        /// <summary>
        /// 头部左上角状态圆环图标：与 UpdateToast 的圆环 + 几何对勾一脉相承，
        /// 并按状态切换对勾（有更新/已是最新）、感叹号（检查失败）、横杠（已关闭）。
        /// </summary>
        private void BuildStatusIcon(RectTransform parent)
        {
            _iconHalo = WidgetService.Panel(parent, GreenSoft, rounded: true);
            if (_iconHalo == null) return;
            WidgetService.Place(_iconHalo.Rect, WidgetAnchor.TopLeft, new Vector2(SidePadding, -22f), new Vector2(40f, 40f));

            _iconRing = WidgetService.Panel(_iconHalo.Rect, Green, rounded: true);
            if (_iconRing == null) return;
            WidgetService.Place(_iconRing.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(26f, 26f));

            var hole = WidgetService.Panel(_iconRing.Rect, Color.white, rounded: true);
            if (hole != null)
            {
                WidgetService.Place(hole.Rect, WidgetAnchor.Center, Vector2.zero, new Vector2(21f, 21f));
            }

            // 对勾（同 UpdateToast 旋转细条，不依赖字体字形）
            AddGlyphStroke(_checkGlyphParts, _iconRing.Rect, Green, new Vector2(-3.2f, -1.6f), new Vector2(2.4f, 5.0f), 45f);
            AddGlyphStroke(_checkGlyphParts, _iconRing.Rect, Green, new Vector2(1.6f, 0.3f), new Vector2(2.4f, 10.0f), -42.7f);

            // 感叹号 !
            AddGlyphStroke(_errorGlyphParts, _iconRing.Rect, ErrorRed, new Vector2(0f, 1.9f), new Vector2(2.4f, 7.6f), 0f);
            AddGlyphStroke(_errorGlyphParts, _iconRing.Rect, ErrorRed, new Vector2(0f, -4.4f), new Vector2(2.4f, 2.4f), 0f);

            // 横杠 —
            AddGlyphStroke(_disabledGlyphParts, _iconRing.Rect, MutedAccent, Vector2.zero, new Vector2(9.6f, 2.4f), 0f);
        }

        private void AddGlyphStroke(List<WidgetHandle> bucket, RectTransform parent, Color color, Vector2 center, Vector2 size, float angle)
        {
            var stroke = WidgetService.Panel(parent, color, rounded: true);
            if (stroke == null) return;
            WidgetService.Place(stroke.Rect, WidgetAnchor.Center, center, size);
            if (Math.Abs(angle) > 0.01f)
            {
                try { Rotate(stroke.Rect, angle); }
                catch (Exception e) { _log.Warn("图标笔画旋转失败：" + e.Message); }
            }
            bucket.Add(stroke);
        }

        // Transform.localEulerAngles 是 ECall：单独成方法，失败时外层 try/catch 能接住。
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Rotate(RectTransform rect, float angle)
        {
            rect.localEulerAngles = new Vector3(0f, 0f, angle);
        }

        /// <summary>清掉构建状态（保留 <see cref="_disposed"/>），下次 <see cref="EnsureBuilt"/> 重建。</summary>
        private void ResetBuild()
        {
            try { if (_scope != null) _scope.Dispose(); } catch { }
            _scope = null;
            _root = null;
            _card = null;
            _iconHalo = null;
            _iconRing = null;
            _title = null;
            _version = null;
            _notes = null;
            _hint = null;
            _bottomBar = null;
            _openSlot = null;
            _ignoreSlot = null;
            _retrySlot = null;
            _closeSlot = null;
            _slots.Clear();
            _checkGlyphParts.Clear();
            _errorGlyphParts.Clear();
            _disabledGlyphParts.Clear();
            _built = false;
        }

        private ButtonSlot MakeButton(string text, Color background, Color textColor, Action action)
        {
            var button = WidgetService.Button(_card.Rect, background, rounded: true);
            if (button == null) return null;

            var label = WidgetService.Text(button.Rect, text, 15, textColor, WidgetAnchor.Center);
            if (label != null)
            {
                WidgetService.Stretch(label.Rect);
            }

            WidgetService.SetOnClick(button.Rect, () =>
            {
                if (_disposed) return;
                if (action != null) action();
            });

            var slot = new ButtonSlot { Button = button, Label = label, Action = action };
            _slots.Add(slot);
            return slot;
        }

        private sealed class ButtonSlot
        {
            public WidgetHandle Button;
            public WidgetHandle Label;
            public Action Action;
        }

        // =====================================================================
        // 显示
        // =====================================================================

        /// <summary>显示面板。<paramref name="allowIgnore"/> 为 false 时不显示「忽略此版本」。</summary>
        public void Show(UpdateCheckState state, bool allowIgnore, bool showNotes)
        {
            if (_disposed || state == null) return;
            if (!EnsureBuilt()) return;

            var visible = new List<ButtonSlot>();

            if (state.HasUpdate)
            {
                ApplyTone(VisualTone.Success);
                SetText(_title, "<b>加载器有新版本可用</b>");
                SetText(_version, state.CurrentVersion + "   →   <b><color=#1D8A46>" + state.LatestVersion + "</color></b>");
                SetText(_notes, BuildNotes(state, showNotes, allowIgnore));
                SetSlotLabel(_closeSlot, "稍后再看");
                visible.Add(_closeSlot);
                if (allowIgnore) visible.Add(_ignoreSlot);
                visible.Add(_openSlot);
                SetText(_hint, WidgetService.IsButtonAvailable
                    ? "安装请使用 Toys 或前往发布页 · 按 F8 / Esc 关闭"
                    : "按钮不可用：请手动访问 " + ShortUrl(state) + " · 按 F8 / Esc 关闭");
            }
            else if (state.IsError)
            {
                ApplyTone(VisualTone.Error);
                SetText(_title, "<b>更新检查失败</b>");
                SetText(_version, "当前版本 " + state.CurrentVersion);
                SetText(_notes, BuildNotes(state, showNotes, allowIgnore));
                SetSlotLabel(_closeSlot, "稍后再看");
                visible.Add(_closeSlot);
                visible.Add(_retrySlot);
                SetText(_hint, "不影响游戏与模组运行 · 按 F8 / Esc 关闭");
            }
            else if (state.IsDisabled)
            {
                ApplyTone(VisualTone.Muted);
                SetText(_title, "<b>更新检查已关闭</b>");
                SetText(_version, "当前版本 " + state.CurrentVersion);
                SetText(_notes, BuildNotes(state, showNotes, allowIgnore));
                SetSlotLabel(_closeSlot, "知道了");
                visible.Add(_closeSlot);
                SetText(_hint, "可在 doorstop_config.json 中将 updateCheckEnabled 改为 true · 按 F8 / Esc 关闭");
            }
            else
            {
                ApplyTone(VisualTone.Success);
                SetText(_title, "<b>已是最新版本</b>");
                SetText(_version, "当前版本 " + state.CurrentVersion);
                SetText(_notes, BuildNotes(state, showNotes, allowIgnore));
                SetSlotLabel(_closeSlot, "知道了");
                visible.Add(_closeSlot);
                SetText(_hint, state.CheckedAtUtc == DateTime.MinValue
                    ? "来自加载器的更新检查结果 · 按 F8 / Esc 关闭"
                    : "检查于 " + state.CheckedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · 按 F8 / Esc 关闭");
            }

            LayoutButtons(visible);
            SetActive(true);
            IsVisible = true;
            _log.Info("面板显示：" + state.Describe());
        }

        private void ApplyTone(VisualTone tone)
        {
            Color accent;
            Color halo;
            switch (tone)
            {
                case VisualTone.Error:
                    accent = ErrorRed;
                    halo = ErrorSoft;
                    break;
                case VisualTone.Muted:
                    accent = MutedAccent;
                    halo = MutedSoft;
                    break;
                default:
                    accent = Green;
                    halo = GreenSoft;
                    break;
            }

            if (_iconHalo != null) _iconHalo.SetColor(halo);
            if (_iconRing != null) _iconRing.SetColor(accent);
            if (_bottomBar != null) _bottomBar.SetColor(accent);

            SetHandlesActive(_checkGlyphParts, tone == VisualTone.Success);
            SetHandlesActive(_errorGlyphParts, tone == VisualTone.Error);
            SetHandlesActive(_disabledGlyphParts, tone == VisualTone.Muted);
        }

        private static void SetHandlesActive(List<WidgetHandle> handles, bool active)
        {
            for (var i = 0; i < handles.Count; i++)
            {
                if (handles[i] != null) handles[i].SetActive(active);
            }
        }

        public void Hide()
        {
            IsVisible = false;
            SetActive(false);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            IsVisible = false;
            try { if (_scope != null) _scope.Dispose(); } catch { }
            _scope = null;
            _root = null;
            _card = null;
            _iconHalo = null;
            _iconRing = null;
            _title = null;
            _version = null;
            _notes = null;
            _hint = null;
            _bottomBar = null;
            _slots.Clear();
            _checkGlyphParts.Clear();
            _errorGlyphParts.Clear();
            _disabledGlyphParts.Clear();
        }

        // =====================================================================
        // 内容
        // =====================================================================

        private static string BuildNotes(UpdateCheckState state, bool showNotes, bool allowIgnore)
        {
            var sb = new StringBuilder();

            if (state.HasUpdate)
            {
                var meta = new StringBuilder();
                if (!string.IsNullOrEmpty(state.ReleaseTag)) meta.Append(state.ReleaseTag);
                if (!string.IsNullOrEmpty(state.ReleaseDate))
                {
                    if (meta.Length > 0) meta.Append("  ·  ");
                    meta.Append(state.ReleaseDate);
                }
                if (meta.Length > 0)
                {
                    sb.Append("<color=#6B7380><b>").Append(meta).Append("</b></color>");
                }

                if (showNotes && !string.IsNullOrEmpty(state.ReleaseNotes))
                {
                    if (sb.Length > 0) sb.Append("\n\n");
                    sb.Append(TrimNotes(state.ReleaseNotes));
                }
                else if (!string.IsNullOrEmpty(state.ReleaseUrl))
                {
                    if (sb.Length > 0) sb.Append("\n\n");
                    sb.Append(state.ReleaseUrl);
                }

                if (!allowIgnore)
                {
                    if (sb.Length > 0) sb.Append("\n\n");
                    sb.Append("<color=#6B7380>此版本已在「忽略」列表中，不会再自动弹出提示。</color>");
                }
            }
            else if (state.IsError)
            {
                sb.Append("<b>错误原因：</b>").Append(string.IsNullOrEmpty(state.Error) ? "未知错误" : state.Error).Append('\n');
                sb.Append('\n').Append("检查失败不影响游戏与模组运行；可以点击「立即重试」，或前往发布页手动查看。");
            }
            else if (state.IsDisabled)
            {
                sb.Append("当前加载器配置中 <color=#1D8A46>updateCheckEnabled=false</color>，启动时不会联网检查更新。\n\n");
                sb.Append("如需重新接收更新提示，请将其改为 true 后重启游戏。");
            }
            else
            {
                sb.Append("当前版本 <b>").Append(state.CurrentVersion).Append("</b> 已经是发布通道上的最新版本。");
            }

            return sb.ToString();
        }

        /// <summary>
        /// 更新说明控制在 4 行内，超出交给发布页；按显示列宽（全角 2 列 / 半角 1 列）裁剪，避免折行撑出卡片。
        /// </summary>
        private static string TrimNotes(string notes)
        {
            var text = notes.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (text.Length == 0) return "";

            var lines = text.Split('\n');
            var sb = new StringBuilder();
            var truncated = false;
            for (var i = 0; i < lines.Length; i++)
            {
                if (i >= 4)
                {
                    truncated = true;
                    break;
                }

                if (i > 0) sb.Append('\n');
                var line = ClampLine(lines[i].Trim(), MaxNoteColumns, out var clipped);
                truncated |= clipped;
                sb.Append(line);
            }

            if (truncated)
            {
                var result = sb.ToString();
                return result.Length > 0 && !result.EndsWith("…", StringComparison.Ordinal) ? result + "…" : result;
            }
            return sb.ToString();
        }

        /// <summary>按显示列宽裁一行；CJK/全角/emoji 记 2 列。</summary>
        private static string ClampLine(string line, int maxColumns, out bool clipped)
        {
            clipped = false;
            if (string.IsNullOrEmpty(line)) return "";

            var width = 0;
            for (var i = 0; i < line.Length; i++)
            {
                var w = IsWide(line[i]) ? 2 : 1;
                if (width + w > maxColumns)
                {
                    clipped = true;
                    return line.Substring(0, i).TrimEnd() + "…";
                }
                width += w;
            }
            return line;
        }

        private static bool IsWide(char c)
        {
            return (c >= 0x1100 && c <= 0x115F) ||
                   (c >= 0x2E80 && c <= 0xA4CF) ||
                   (c >= 0xAC00 && c <= 0xD7A3) ||
                   (c >= 0xF900 && c <= 0xFAFF) ||
                   (c >= 0xFE30 && c <= 0xFE6F) ||
                   (c >= 0xFF00 && c <= 0xFF60) ||
                   (c >= 0xFFE0 && c <= 0xFFE6);
        }

        private static string ShortUrl(UpdateCheckState state)
        {
            if (!string.IsNullOrEmpty(state.ReleaseUrl)) return state.ReleaseUrl;
            return UpdateCheck.FallbackReleasePage;
        }

        // =====================================================================
        // 布局
        // =====================================================================

        private void LayoutButtons(List<ButtonSlot> visible)
        {
            for (var i = 0; i < _slots.Count; i++)
            {
                var slot = _slots[i];
                if (slot != null && slot.Button != null) slot.Button.SetActive(false);
            }

            var shown = new List<ButtonSlot>();
            for (var i = 0; i < visible.Count; i++)
            {
                if (visible[i] != null && visible[i].Button != null) shown.Add(visible[i]);
            }
            if (shown.Count == 0) return;

            // 右对齐排列（最右侧为主要操作按钮），视觉与浅色卡片风格更协调。
            var rightOffset = SidePadding;
            for (var i = shown.Count - 1; i >= 0; i--)
            {
                shown[i].Button.SetActive(true);
                WidgetService.Place(shown[i].Button.Rect, WidgetAnchor.BottomRight,
                    new Vector2(-rightOffset, ButtonBottomOffset), new Vector2(ButtonWidth, ButtonHeight));
                rightOffset += ButtonWidth + ButtonGap;
            }
        }

        private static void SetSlotLabel(ButtonSlot slot, string text)
        {
            if (slot != null && slot.Label != null) slot.Label.SetText(text ?? "");
        }

        private static void SetText(WidgetHandle handle, string text)
        {
            if (handle != null) handle.SetText(text ?? "");
        }

        private void SetActive(bool active)
        {
            if (_root != null) _root.SetActive(active);
        }
    }
}
