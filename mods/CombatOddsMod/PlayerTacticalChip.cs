using System;
using System.Collections.Generic;
using FairyGUI;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 星币+星级主条正下方的「分体切角战术微标」：
    ///   - 深色半透玻璃切角底座（GGraph.DrawPolygon 绘制右上/左下切角几何，零自建纹理开销）；
    ///   - 左侧 3.5px 竖向强调色刃（手牌微标取槽位色 / 空手牌珊瑚红；CD 微标取就绪绿 / 剩 1 琥珀金 / 冷却珊瑚红）；
    ///   - 可选底部 3px 实时充能进度条（CD 微标直观呈现 (上限-剩余)/上限 充能比例）；
    ///   - 支持单值显示（手牌数）与主/次双段着色显示（CD 剩余高亮 + "/上限" 柔和灰白）。
    /// </summary>
    internal sealed class PlayerTacticalChip
    {
        private const float PadLeft = 10f;
        private const float PadRight = 7f;
        private const float IconGap = 3.5f;
        private const float ImageIconSize = 16.5f;
        private const float ComponentIconSize = 20f;
        private const float AccentWidth = 3.5f;
        private const float BorderWidth = 1.25f;
        private const float ProgressHeight = 2.5f;
        private const float ProgressInsetBottom = 2f;
        private const float ProgressInsetLeft = 6f;
        private const float ProgressInsetRight = 6.5f;

        private readonly GComponent _host;
        private readonly GGraph _body;
        private readonly GGraph _accent;
        private readonly GGraph _topSheen;
        private readonly GGraph _trackBg;
        private readonly GGraph _trackFill;
        private readonly GObject _icon;
        private readonly GTextField _primaryText;
        private readonly GTextField _secondaryText;
        private readonly List<Vector2> _polyBuffer = new List<Vector2>(6);
        private readonly float _iconAspect;
        private readonly int _baseFontSize;
        private readonly bool _showProgressBar;

        private float _appliedWidth = -1f;
        private float _appliedHeight = -1f;
        private float _appliedProgress = -1f;
        private bool _hasBodyColor;
        private HudRgba _appliedBodyFill;
        private HudRgba _appliedBorder;
        private HudRgba _appliedAccent;
        private HudRgba _appliedTrackBg;
        private int _appliedFontSize = -1;
        private string _appliedPrimary;
        private string _appliedSecondary;
        private bool _hasShownOnce;

        public GComponent Host => _host;
        public bool IsDisposed => _host == null || _host.isDisposed;

        private PlayerTacticalChip(
            GComponent host,
            GGraph body,
            GGraph accent,
            GGraph topSheen,
            GGraph trackBg,
            GGraph trackFill,
            GObject icon,
            float iconAspect,
            GTextField primaryText,
            GTextField secondaryText,
            int baseFontSize,
            bool showProgressBar)
        {
            _host = host;
            _body = body;
            _accent = accent;
            _topSheen = topSheen;
            _trackBg = trackBg;
            _trackFill = trackFill;
            _icon = icon;
            _iconAspect = iconAspect;
            _primaryText = primaryText;
            _secondaryText = secondaryText;
            _baseFontSize = baseFontSize;
            _showProgressBar = showProgressBar;
        }

        internal static PlayerTacticalChip Create(
            string name,
            UI.UICom_PlayerInfo info,
            GObject iconObject,
            NTexture fallbackIconTexture,
            int baseFontSize = 18,
            bool showProgressBar = false)
        {
            if (info == null || info.isDisposed) return null;

            var host = new GComponent
            {
                name = name,
                touchable = false,
                opaque = false,
                visible = false
            };
            host.SetPivot(0.5f, 0.5f, true);

            var body = new GGraph { name = "body", touchable = false };
            host.AddChild(body);

            var topSheen = new GGraph { name = "sheen", touchable = false };
            host.AddChild(topSheen);

            var accent = new GGraph { name = "accent", touchable = false };
            host.AddChild(accent);

            GGraph trackBg = null;
            GGraph trackFill = null;
            if (showProgressBar)
            {
                trackBg = new GGraph { name = "track-bg", touchable = false };
                trackFill = new GGraph { name = "track-fill", touchable = false };
                host.AddChild(trackBg);
                host.AddChild(trackFill);
            }

            GObject icon = iconObject;
            float iconAspect = 1f;
            if (icon == null && fallbackIconTexture != null)
            {
                icon = new GImage { texture = fallbackIconTexture, touchable = false };
            }
            if (icon != null)
            {
                icon.touchable = false;
                if (icon.height > 0.5f && icon.width > 0.5f)
                {
                    iconAspect = icon.width / icon.height;
                }
                else if (icon is GImage gi && gi.texture != null && gi.texture.height > 0)
                {
                    iconAspect = (float)gi.texture.width / gi.texture.height;
                }
                host.AddChild(icon);
            }

            var primary = new GTextField
            {
                name = "primary",
                touchable = false,
                autoSize = AutoSizeType.Both,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle
            };
            primary.textFormat = CloneHudNumberFormat(info, baseFontSize);
            host.AddChild(primary);

            GTextField secondary = null;
            if (showProgressBar)
            {
                secondary = new GTextField
                {
                    name = "secondary",
                    touchable = false,
                    autoSize = AutoSizeType.Both,
                    align = AlignType.Left,
                    verticalAlign = VertAlignType.Middle
                };
                secondary.textFormat = CloneHudNumberFormat(info, Math.Max(12, baseFontSize - 4));
                host.AddChild(secondary);
            }

            info.AddChild(host);
            return new PlayerTacticalChip(
                host, body, accent, topSheen, trackBg, trackFill,
                icon, iconAspect, primary, secondary, baseFontSize, showProgressBar);
        }

        internal void ApplyContent(
            TacticalChipPalette palette,
            SideBadgeLayout layout,
            string primaryValue,
            string secondaryValue = null,
            float progress = 1f)
        {
            if (IsDisposed) return;

            float w = layout.VisualWidth;
            float h = layout.VisualHeight;
            float clampedProgress = Math.Max(0f, Math.Min(1f, progress));
            bool sizeChanged = Math.Abs(_appliedWidth - w) > 0.25f || Math.Abs(_appliedHeight - h) > 0.25f;
            bool colorChanged = !_hasBodyColor
                || !SameColor(_appliedBodyFill, palette.BodyFill)
                || !SameColor(_appliedBorder, palette.BorderColor)
                || !SameColor(_appliedAccent, palette.AccentBar)
                || !SameColor(_appliedTrackBg, palette.TrackBg);

            if (sizeChanged)
            {
                _host.SetSize(w, h);
                _appliedWidth = w;
                _appliedHeight = h;
            }

            if (sizeChanged || colorChanged)
            {
                _hasBodyColor = true;
                _appliedBodyFill = palette.BodyFill;
                _appliedBorder = palette.BorderColor;
                _appliedAccent = palette.AccentBar;
                _appliedTrackBg = palette.TrackBg;

                float chamfer = Math.Min(PlayerSideHudStyle.ChipChamfer, h * 0.30f);
                // 右上与左下切角，形成轻量战术铭牌轮廓
                _polyBuffer.Clear();
                _polyBuffer.Add(new Vector2(0f, 0f));
                _polyBuffer.Add(new Vector2(w - chamfer, 0f));
                _polyBuffer.Add(new Vector2(w, chamfer));
                _polyBuffer.Add(new Vector2(w, h));
                _polyBuffer.Add(new Vector2(chamfer, h));
                _polyBuffer.Add(new Vector2(0f, h - chamfer));
                _body.SetXY(0f, 0f);
                _body.DrawPolygon(w, h, _polyBuffer, ToColor(palette.BodyFill), BorderWidth, ToColor(palette.BorderColor));

                // 顶部细微高光线，提升暗底玻璃层次
                _topSheen.SetXY(AccentWidth + 1f, 1.5f);
                _topSheen.DrawRect(Math.Max(4f, w - chamfer - AccentWidth - 2f), 1f, 0, Color.clear, new Color(1f, 1f, 1f, 0.14f));

                // 左侧强调色刃（底部随左下切角微斜）
                _polyBuffer.Clear();
                _polyBuffer.Add(new Vector2(0f, 0f));
                _polyBuffer.Add(new Vector2(AccentWidth, 0f));
                _polyBuffer.Add(new Vector2(AccentWidth, h));
                _polyBuffer.Add(new Vector2(0f, h - chamfer * 0.65f));
                _accent.SetXY(0f, 0f);
                _accent.DrawPolygon(AccentWidth, h, _polyBuffer, ToColor(palette.AccentBar));
            }

            if (_showProgressBar && _trackBg != null && _trackFill != null)
            {
                bool progressChanged = Math.Abs(_appliedProgress - clampedProgress) > 0.005f;
                if (sizeChanged || colorChanged || progressChanged)
                {
                    _appliedProgress = clampedProgress;
                    float trackW = Math.Max(8f, w - ProgressInsetLeft - ProgressInsetRight);
                    float trackY = h - ProgressHeight - ProgressInsetBottom;
                    _trackBg.SetXY(ProgressInsetLeft, trackY);
                    _trackBg.DrawRect(trackW, ProgressHeight, 0, Color.clear, ToColor(palette.TrackBg));

                    float fillW = trackW * clampedProgress;
                    if (fillW > 0.5f)
                    {
                        _trackFill.visible = true;
                        _trackFill.SetXY(ProgressInsetLeft, trackY);
                        _trackFill.DrawRect(fillW, ProgressHeight, 0, Color.clear, ToColor(palette.AccentBar));
                    }
                    else
                    {
                        _trackFill.visible = false;
                    }
                }
            }

            if (_icon != null)
            {
                ApplyIconTint(_icon, ToColor(palette.IconTint));
            }

            string pText = primaryValue ?? string.Empty;
            string sText = secondaryValue ?? string.Empty;
            int totalChars = pText.Length + sText.Length;
            int fontSize = totalChars >= 5 ? Math.Max(14, _baseFontSize - 3) : _baseFontSize;
            bool fontSizeChanged = fontSize != _appliedFontSize;
            if (fontSizeChanged)
            {
                _appliedFontSize = fontSize;
                SetFontSize(_primaryText, fontSize);
                if (_secondaryText != null)
                {
                    SetFontSize(_secondaryText, Math.Max(12, fontSize - 3));
                }
            }

            bool textChanged = !string.Equals(_appliedPrimary, pText, StringComparison.Ordinal)
                || !string.Equals(_appliedSecondary, sText, StringComparison.Ordinal);
            if (textChanged)
            {
                _appliedPrimary = pText;
                _appliedSecondary = sText;
                _primaryText.text = pText;
                if (_secondaryText != null) _secondaryText.text = sText;
            }
            _primaryText.color = ToColor(palette.PrimaryText);
            if (_secondaryText != null) _secondaryText.color = ToColor(palette.SecondaryText);

            LayoutInner(w, h, sizeChanged || textChanged || fontSizeChanged);

            _host.SetPosition(layout.CenterX, layout.CenterY, 0f);
            if (_host.parent != null)
            {
                int topIdx = _host.parent.numChildren - 1;
                int myIdx = _host.parent.GetChildIndex(_host);
                // 避免手牌与 CD 两枚不重叠的微标每 0.1s 相互抢占最顶层引发多余合批失效
                if (myIdx >= 0 && myIdx < topIdx - 2)
                {
                    _host.parent.SetChildIndex(_host, topIdx);
                }
            }
        }

        private void LayoutInner(float w, float h, bool relayout)
        {
            if (!relayout) return;
            float contentCenterY = _showProgressBar ? (h - ProgressHeight - ProgressInsetBottom) * 0.5f + 0.5f : h * 0.5f;
            float textLeft = PadLeft;

            if (_icon != null)
            {
                bool isComponentIcon = _icon is GComponent && _icon.sourceWidth > 0 && _icon.sourceHeight > 0;
                float boxSize = isComponentIcon ? ComponentIconSize : ImageIconSize;
                float ih = boxSize;
                float iw = ih * _iconAspect;
                if (iw > boxSize * 1.15f)
                {
                    iw = boxSize * 1.15f;
                    ih = iw / Math.Max(0.25f, _iconAspect);
                }
                if (isComponentIcon)
                {
                    float s = Math.Min(iw / _icon.sourceWidth, ih / _icon.sourceHeight);
                    _icon.SetPivot(0f, 0f, false);
                    _icon.SetScale(s, s);
                    float actualW = _icon.sourceWidth * s;
                    float actualH = _icon.sourceHeight * s;
                    _icon.SetXY(PadLeft + (iw - actualW) * 0.5f, contentCenterY - actualH * 0.5f);
                }
                else
                {
                    _icon.SetSize(iw, ih);
                    _icon.SetXY(PadLeft, contentCenterY - ih * 0.5f);
                }
                float effectiveIconW = isComponentIcon ? Math.Max(15f, iw - 2f) : iw;
                textLeft = PadLeft + effectiveIconW + IconGap;
            }

            float availW = Math.Max(16f, w - textLeft - PadRight);
            float pW = _primaryText.textWidth > 0f ? _primaryText.textWidth : _primaryText.width;
            float pH = _primaryText.textHeight > 0f ? _primaryText.textHeight : _primaryText.height;

            if (_secondaryText != null && !string.IsNullOrEmpty(_appliedSecondary))
            {
                float sW = _secondaryText.textWidth > 0f ? _secondaryText.textWidth : _secondaryText.width;
                float sH = _secondaryText.textHeight > 0f ? _secondaryText.textHeight : _secondaryText.height;
                float pairGap = 1f;
                float totalW = pW + pairGap + sW;
                float startX = textLeft + Math.Max(0f, (availW - totalW) * 0.5f);
                _primaryText.SetXY(startX, contentCenterY - pH * 0.5f);
                // 基线略微下沉 1px 与主数字底部对齐
                _secondaryText.SetXY(startX + pW + pairGap, contentCenterY - sH * 0.5f + 1.5f);
            }
            else
            {
                _primaryText.SetXY(textLeft + Math.Max(0f, (availW - pW) * 0.5f), contentCenterY - pH * 0.5f);
            }
        }

        internal void SetVisible(bool visible, bool pulseOnReveal = false)
        {
            if (IsDisposed) return;
            bool wasVisible = _host.visible;
            _host.visible = visible;
            if (!visible)
            {
                try { GTween.Kill(_host, false); } catch { }
                _host.SetScale(1f, 1f);
                return;
            }
            if (pulseOnReveal && !wasVisible && !_hasShownOnce)
            {
                _hasShownOnce = true;
                PlayPulse(0.86f, 0.20f);
            }
        }

        internal void PlayPulse(float startScale, float duration)
        {
            if (IsDisposed || !_host.visible) return;
            try
            {
                GTween.Kill(_host, TweenPropType.Scale, false);
                _host.SetScale(startScale, startScale);
                _host.TweenScale(Vector2.one, duration).SetEase(EaseType.BackOut);
            }
            catch
            {
                _host.SetScale(1f, 1f);
            }
        }

        internal void Dispose()
        {
            if (_host == null) return;
            try { GTween.Kill(_host, false); } catch { }
            try
            {
                if (_host.parent != null) _host.parent.RemoveChild(_host, true);
                else if (!_host.isDisposed) _host.Dispose();
            }
            catch { }
        }

        internal const string HandChipNodeName = "cesium-hand-count";
        internal const string CooldownChipNodeName = "cesium-skill-cooldown";
        private const string PinnedRelicsRowName = "PinnedRelicsMod.Row";

        /// <summary>测量玩家信息栏的微标左缘 X、昵称条顶缘 Y、星币主条底缘 Y。</summary>
        internal static void MeasurePlayerRowAnchors(UI.UICom_PlayerInfo info, out float startX, out float nameBarTopY, out float coinBarBottomY)
        {
            float headRight = 0f;
            float nameBarTop = 0f;
            float coinBarBottom = 0f;
            if (info != null && !info.isDisposed)
            {
                try
                {
                    if (info.com_Head != null && info.com_Head.width > 0f)
                    {
                        headRight = info.com_Head.x + info.com_Head.width;
                    }
                }
                catch { }
                try
                {
                    // 按几何特征识别昵称横条与星币+星级横条，避免依赖易变子节点下标
                    int n = info.numChildren;
                    for (int i = 0; i < n; i++)
                    {
                        var child = info.GetChildAt(i);
                        if (child == null || !child.visible) continue;
                        if (child.width >= 150f && child.height >= 26f && child.height <= 52f
                            && child.y >= 15f && child.y <= 45f
                            && (child is GImage || child is GGraph))
                        {
                            if (nameBarTop <= 0f || child.y < nameBarTop) nameBarTop = child.y;
                        }
                        if (child is GImage img
                            && img.width > 180f && img.height >= 35f && img.height <= 65f
                            && img.y >= 40f && img.y <= 75f)
                        {
                            float bottom = img.y + img.height;
                            if (bottom > coinBarBottom) coinBarBottom = bottom;
                        }
                    }
                    if (nameBarTop <= 0f && info.txt_PlayerName != null && !info.txt_PlayerName.isDisposed && info.txt_PlayerName.y > 0f)
                    {
                        nameBarTop = info.txt_PlayerName.y;
                    }
                    if (coinBarBottom <= 0f && info.txt_Gold != null && info.txt_Gold.height > 0f)
                    {
                        coinBarBottom = info.txt_Gold.y + info.txt_Gold.height + 6f;
                    }
                }
                catch { }
            }
            startX = PlayerSideHudStyle.ResolveStartX(headRight);
            nameBarTopY = PlayerSideHudStyle.ResolveNameBarTopY(nameBarTop);
            coinBarBottomY = PlayerSideHudStyle.ResolveCoinBarBottomY(coinBarBottom);
        }

        /// <summary>检测同父节点下 PinnedRelicsMod 实际可见的筹码行当前占据的行槽（1..4）；不可见返回 0。</summary>
        internal static int FindVisibleRelicsSlot(UI.UICom_PlayerInfo info, float nameBarTopY, float coinBarBottomY)
        {
            if (info == null || info.isDisposed) return 0;
            try
            {
                int n = info.numChildren;
                for (int i = 0; i < n; i++)
                {
                    var child = info.GetChildAt(i);
                    if (child == null || child.isDisposed || !child.visible) continue;
                    if (!string.Equals(child.name, PinnedRelicsRowName, StringComparison.Ordinal)) continue;
                    float visualH = Math.Abs(child.height * child.scaleY);
                    float visualW = Math.Abs(child.width * child.scaleX);
                    if (visualW <= 0.5f || visualH <= 0.5f) continue;
                    float centerY = GetVisualCenterY(child);
                    return PlayerSideHudStyle.ClassifyRowSlot(centerY, nameBarTopY, coinBarBottomY);
                }
            }
            catch { }
            return 0;
        }

        /// <summary>计算当前玩家微标（手牌+CD 共用一行）的左缘 X 与顶边 Y（含同号冲突退让）。</summary>
        internal static void MeasureRowAnchor(UI.UICom_PlayerInfo info, int configuredPosition, out float startX, out float topY)
        {
            MeasurePlayerRowAnchors(info, out startX, out float nameBarTopY, out float coinBarBottomY);
            int relicsSlot = FindVisibleRelicsSlot(info, nameBarTopY, coinBarBottomY);
            int effectiveSlot = PlayerSideHudStyle.ResolveEffectiveChipsSlot(configuredPosition, relicsSlot);
            topY = PlayerSideHudStyle.ResolveChipsRowTopY(effectiveSlot, nameBarTopY, coinBarBottomY);
        }

        /// <summary>兼容调用：测量星币+星级主条正下方（位置 3）的微标锚点坐标。</summary>
        internal static void MeasureSubRowAnchor(UI.UICom_PlayerInfo info, out float startX, out float topY)
        {
            MeasurePlayerRowAnchors(info, out startX, out _, out float coinBarBottomY);
            topY = PlayerSideHudStyle.ResolveSubRowTopY(coinBarBottomY);
        }

        private static float GetVisualCenterY(GObject obj)
        {
            float visualH = obj.height * obj.scaleY;
            if (obj.pivotAsAnchor)
            {
                return obj.y + (0.5f - obj.pivotY) * visualH;
            }
            return obj.y + visualH * 0.5f;
        }

        private static void SetFontSize(GTextField field, int size)
        {
            var fmt = field.textFormat;
            if (fmt == null || fmt.size == size) return;
            fmt.size = size;
            field.textFormat = fmt;
        }

        private static void ApplyIconTint(GObject obj, Color color)
        {
            if (obj is GImage img)
            {
                img.color = color;
            }
            else if (obj is GLoader loader)
            {
                loader.color = color;
            }
        }

        private static TextFormat CloneHudNumberFormat(UI.UICom_PlayerInfo info, int fontSize)
        {
            TextFormat src = null;
            try { src = info.txt_Gold != null ? info.txt_Gold.textFormat : null; } catch { }
            if (src == null || string.IsNullOrEmpty(src.font))
            {
                try { src = info.txt_PlayerName != null ? info.txt_PlayerName.textFormat : null; } catch { }
            }

            var format = new TextFormat();
            if (src != null)
            {
                format.font = src.font;
                format.italic = src.italic;
                format.lineSpacing = src.lineSpacing;
                format.letterSpacing = src.letterSpacing;
            }
            bool isTmp = PlayerSideHudStyle.IsTmpFont(format.font);
            format.size = fontSize;
            format.color = Color.white;
            format.bold = !isTmp;
            format.faceDilate = 0f;
            format.outline = PlayerSideHudStyle.TextOutlineWidth;
            format.outlineColor = Color.clear;
            format.outlineSoftness = 0f;
            format.underlaySoftness = 0f;
            format.shadowColor = Color.clear;
            format.shadowOffset = Vector2.zero;
            return format;
        }

        private static bool SameColor(HudRgba a, HudRgba b)
        {
            return a.R == b.R && a.G == b.G && a.B == b.B && a.A == b.A;
        }

        private static Color ToColor(HudRgba c)
        {
            return new Color32(c.R, c.G, c.B, c.A);
        }
    }
}
