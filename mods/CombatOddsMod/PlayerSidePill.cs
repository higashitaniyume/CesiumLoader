using System;
using FairyGUI;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 复用游戏原生素材构建的玩家头像侧边胶囊组件（Common_Internal 灰底 + 漫画风黑边 + 原生图标 + SHOWG_TMP 粗体数字）。
    /// 当游戏原生贴图 URL 不可用时自动平滑回退至圆角 GGraph 胶囊。
    /// </summary>
    internal sealed class PlayerSidePill
    {
        internal const string NativeFillUrl = "ui://1ov1i0v9hmjf8c";    // Common_Internal/Images/PlayerInfo/灰底 (54×50, scale9)
        internal const string NativeBorderUrl = "ui://1ov1i0v9hmjf8d";  // Common_Internal/Images/PlayerInfo/边 (54×50, scale9)
        internal const string NativeClockUrl = "ui://xuaw6o8jg1i49m";   // Common/Images/时间 (41×42)
        internal const string NativeCardUrl = "ui://xuaw6o8jmmmw41";    // Common/Components/Com_Attr/Com_Icon_Card (150×150)

        private const float PadLeft = 15f;
        private const float PadRight = 13f;
        private const float IconGap = 5f;
        private const float ImageIconSize = 31f;
        private const float ComponentIconSize = 36f; // Com_Icon_Card (150×150) 内带透明边距，放大一点与时钟图标视觉等大

        private readonly GComponent _host;
        private readonly GComponent _inner;
        private readonly GImage _nativeFill;
        private readonly GImage _nativeBorder;
        private readonly GGraph _fallbackBg;
        private readonly GGraph _fallbackBorder;
        private readonly GObject _icon;
        private readonly GTextField _text;
        private readonly bool _useNativeFrame;
        private readonly float _iconAspect;
        private readonly int _baseFontSize;

        private float _appliedWidth = -1f;
        private int _appliedFontSize = -1;
        private bool _hasShownOnce;

        public GComponent Host => _host;
        public bool IsDisposed => _host == null || _host.isDisposed;

        private PlayerSidePill(
            GComponent host,
            GComponent inner,
            GImage nativeFill,
            GImage nativeBorder,
            GGraph fallbackBg,
            GGraph fallbackBorder,
            GObject icon,
            float iconAspect,
            GTextField text,
            int baseFontSize)
        {
            _host = host;
            _inner = inner;
            _nativeFill = nativeFill;
            _nativeBorder = nativeBorder;
            _fallbackBg = fallbackBg;
            _fallbackBorder = fallbackBorder;
            _icon = icon;
            _iconAspect = iconAspect;
            _text = text;
            _baseFontSize = baseFontSize;
            _useNativeFrame = nativeFill != null && nativeBorder != null;
        }

        internal static PlayerSidePill Create(
            string name,
            UI.UICom_PlayerInfo info,
            GObject iconObject,
            NTexture fallbackIconTexture,
            int baseFontSize = 28)
        {
            if (info == null || info.isDisposed) return null;

            var host = new GComponent { name = name, touchable = false, opaque = false };
            host.SetPivot(0.5f, 0.5f, true);

            var inner = new GComponent { name = "inner", touchable = false, opaque = false };
            inner.SetPivot(0.5f, 0.5f, true);
            host.AddChild(inner);

            // 优先使用玩家信息条同款九宫格原生底框（灰底 + 黑描边）
            GImage nativeFill = TryCreateImage(NativeFillUrl);
            GImage nativeBorder = TryCreateImage(NativeBorderUrl);
            GGraph fallbackBg = null;
            GGraph fallbackBorder = null;

            if (nativeFill != null && nativeBorder != null)
            {
                nativeFill.touchable = false;
                nativeBorder.touchable = false;
                inner.AddChild(nativeFill);
                inner.AddChild(nativeBorder);
            }
            else
            {
                if (nativeFill != null) { try { nativeFill.Dispose(); } catch { } nativeFill = null; }
                if (nativeBorder != null) { try { nativeBorder.Dispose(); } catch { } nativeBorder = null; }
                fallbackBorder = new GGraph { touchable = false };
                fallbackBg = new GGraph { touchable = false };
                inner.AddChild(fallbackBorder);
                inner.AddChild(fallbackBg);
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
                inner.AddChild(icon);
            }

            var text = new GTextField
            {
                name = "value",
                touchable = false,
                autoSize = AutoSizeType.None,
                align = AlignType.Center,
                verticalAlign = VertAlignType.Middle
            };
            text.textFormat = CloneHudNumberFormat(info, baseFontSize);
            inner.AddChild(text);

            info.AddChild(host);

            return new PlayerSidePill(
                host, inner, nativeFill, nativeBorder, fallbackBg, fallbackBorder,
                icon, iconAspect, text, baseFontSize);
        }

        internal void ApplyStyle(SideBadgePalette palette, string valueText)
        {
            if (IsDisposed) return;

            if (_useNativeFrame)
            {
                _nativeFill.color = ToColor(palette.FillTint);
                _nativeBorder.color = Color.white; // 保持原图纯黑漫画描边
            }
            else
            {
                DrawFallback(_appliedWidth > 0f ? _appliedWidth : PlayerSideHudStyle.CdBaseNativeWidth, palette);
            }

            if (_icon != null)
            {
                ApplyIconTint(_icon, ToColor(palette.IconTint));
            }

            int fontSize = (!string.IsNullOrEmpty(valueText) && valueText.Length >= 4)
                ? Math.Max(20, _baseFontSize - 4)
                : _baseFontSize;
            if (fontSize != _appliedFontSize)
            {
                _appliedFontSize = fontSize;
                var fmt = _text.textFormat;
                if (fmt != null)
                {
                    fmt.size = fontSize;
                    _text.textFormat = fmt;
                }
            }
            _text.color = ToColor(palette.TextColor);
            _text.text = valueText ?? string.Empty;
        }

        internal void ApplyLayout(SideBadgeLayout layout, SideBadgePalette palette)
        {
            if (IsDisposed) return;

            if (Math.Abs(_appliedWidth - layout.NativeWidth) > 0.25f)
            {
                _appliedWidth = layout.NativeWidth;
                float w = layout.NativeWidth;
                float h = layout.NativeHeight;

                _host.SetSize(layout.VisualWidth, layout.VisualHeight);
                _inner.SetSize(w, h);
                _inner.SetPosition(layout.VisualWidth * 0.5f, layout.VisualHeight * 0.5f, 0f);
                _inner.SetScale(layout.Scale, layout.Scale);

                if (_useNativeFrame)
                {
                    _nativeFill.SetPosition(0f, 0f, 0f);
                    _nativeFill.SetSize(w, h);
                    _nativeBorder.SetPosition(-1f, 0f, 0f);
                    _nativeBorder.SetSize(w + 2f, h);
                }
                else
                {
                    DrawFallback(w, palette);
                }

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
                        _icon.SetXY(PadLeft + (iw - actualW) * 0.5f, (h - actualH) * 0.5f);
                    }
                    else
                    {
                        _icon.SetSize(iw, ih);
                        _icon.SetXY(PadLeft, (h - ih) * 0.5f);
                    }
                    // Com_Icon_Card 两侧略带留白，文字稍微贴近 3px 更紧凑
                    float effectiveIconW = isComponentIcon ? Math.Max(24f, iw - 4f) : iw;
                    textLeft = PadLeft + effectiveIconW + IconGap;
                }

                float textWidth = Math.Max(28f, w - textLeft - PadRight);
                _text.SetPosition(textLeft, 0f, 0f);
                _text.SetSize(textWidth, h);
            }

            _host.SetPosition(layout.CenterX, layout.CenterY, 0f);
            if (_host.parent != null)
            {
                _host.parent.SetChildIndex(_host, _host.parent.numChildren - 1);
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
                PlayPulse(0.84f, 0.22f);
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

        internal static void MeasureHeaderRowAnchor(UI.UICom_PlayerInfo info, out float startX, out float topY)
        {
            float headRight = 0f;
            float nameBarTop = 0f;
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
                    if (info.numChildren > 13)
                    {
                        var n79 = info.GetChildAt(13);
                        if (n79 != null && n79.width > 100f) nameBarTop = n79.y;
                    }
                    if (nameBarTop <= 0f && info.txt_PlayerName != null)
                    {
                        nameBarTop = info.txt_PlayerName.y;
                    }
                }
                catch { }
            }
            startX = PlayerSideHudStyle.ResolveStartX(headRight);
            topY = PlayerSideHudStyle.ResolveTopY(nameBarTop);
        }

        internal static GImage TryCreateImage(string url)
        {
            try { return UIPackage.CreateObjectFromURL(url) as GImage; }
            catch { return null; }
        }

        internal static GObject TryCreateObject(string url)
        {
            try { return UIPackage.CreateObjectFromURL(url); }
            catch { return null; }
        }

        private void DrawFallback(float width, SideBadgePalette palette)
        {
            if (_fallbackBorder == null || _fallbackBg == null) return;
            float h = PlayerSideHudStyle.NativeHeight;
            float r = h * 0.48f;
            float[] outerCorners = { r, r, r, r };
            float[] innerCorners = { r - 2f, r - 2f, r - 2f, r - 2f };

            _fallbackBorder.SetPosition(0f, 0f, 0f);
            _fallbackBorder.SetSize(width, h);
            _fallbackBorder.DrawRoundRect(width, h, ToColor(palette.FallbackBorder), outerCorners);

            _fallbackBg.SetPosition(2f, 2f, 0f);
            _fallbackBg.SetSize(width - 4f, h - 4f);
            _fallbackBg.DrawRoundRect(width - 4f, h - 4f, ToColor(palette.FallbackBg), innerCorners);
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
            // 优先克隆玩家栏金币数字（SHOWG_TMP）字体，保证与星币/礼物/血量同款粗体风格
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

        private static Color ToColor(HudRgba c)
        {
            return new Color32(c.R, c.G, c.B, c.A);
        }
    }
}
