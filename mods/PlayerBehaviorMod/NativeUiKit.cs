using System;
using System.Reflection;
using Core;
using FairyGUI;
using UnityEngine;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 复用 Astral Party 原生 FairyGUI 素材（Common / Common_Internal）的轻量视觉工厂。
    /// 大面积卡片与容器优先使用纯白九宫格贴图 <c>局内背景-白底</c>（1.0 亮度，不受 0.41 灰底压暗），
    /// 并在资源不可用或尺寸过小时平滑降级为双层漫画风圆角 <c>GGraph</c>。
    /// </summary>
    internal static class NativeUiKit
    {
        // 窗口壳层、边框与阴影（scale9 原生贴图）
        internal const string UrlWindowShadow = "ui://1ov1i0v9ec7w14";  // Common_Internal/Images/Com/小窗口阴影_改
        internal const string UrlDarkPanel = "ui://xuaw6o8jgzrrap";      // Common/Images/di (#252525)
        internal const string UrlWhiteCard = "ui://xuaw6o8jejjwq4c";     // Common/Components/Bottom/TremsBg/Image/局内背景-白底 (纯白 1.0 亮度)
        internal const string UrlAccentBorder = "ui://xuaw6o8jejjwq4e";  // Common/Components/Bottom/TremsBg/Image/局内背景-只有边沿
        internal const string UrlComicFill = "ui://1ov1i0v9hmjf8c";      // Common_Internal/Images/PlayerInfo/灰底
        internal const string UrlComicBorder = "ui://1ov1i0v9hmjf8d";    // Common_Internal/Images/PlayerInfo/边
        internal const string UrlHeaderBanner = "ui://1ov1i0v9imo3s7w";  // Common_Internal/Images/Tips/大提示底图
        internal const string UrlDetailFrame = "ui://xuaw6o8jpj0zq44";   // Common/Components/Com_Attr/AttrIcon/怪物-说明框
        internal const string UrlWindow2 = "ui://xuaw6o8jrle7p";         // Common/Images/窗口2
        internal const string UrlWhiteFrame = "ui://xuaw6o8jl38os8z";    // Common/Images/白底框

        // 原生漫画风按钮贴图（scale9）
        internal const string UrlBtnBlue = "ui://xuaw6o8js2pwe";         // 按钮-蓝 (#3265FF)
        internal const string UrlBtnGreen = "ui://xuaw6o8js2pwd";        // 按钮-绿 (#A4FB3B)
        internal const string UrlBtnRed = "ui://xuaw6o8js2pwn";          // 按钮-红 (#FF2B91)
        internal const string UrlBtnGray = "ui://xuaw6o8js2pwg";         // 按钮-灰 (#6D6D6D)
        internal const string UrlBtnYellow = "ui://xuaw6o8jr1ee9h";      // 切换按钮 (#FFCA0F)

        // 原生属性与统计图标
        internal const string UrlIconDamage = "ui://xuaw6o8jmmmw3v";     // 攻 (150x150)
        internal const string UrlIconGold = "ui://xuaw6o8jmmmw3x";       // 星币 (150x150)
        internal const string UrlIconTransfer = "ui://1ov1i0v9cz37bo";   // 礼物UI (40x40)
        internal const string UrlIconMonsterKo = "ui://1ov1i0v9gd4d8u";  // 怪物轮icon (35x36)
        internal const string UrlIconKnockdown = "ui://xuaw6o8jmmmw3s";  // 血 (150x150)
        internal const string UrlIconCards = "ui://xuaw6o8jmmmw3w";      // 卡 (150x150)
        internal const string UrlIconSteps = "ui://xuaw6o8jmmmw3t";      // 移动 (150x150)

        // 原生卡牌类型徽标（120x120）
        internal const string UrlCardTypeAttack = "ui://xuaw6o8jxmq42t";
        internal const string UrlCardTypeDefend = "ui://xuaw6o8jxmq430";
        internal const string UrlCardTypeEffect = "ui://xuaw6o8jxmq432";
        internal const string UrlCardTypeCounter = "ui://xuaw6o8jg3zr3i";
        internal const string UrlCardTypeEvent = "ui://xuaw6o8jxmq431";
        internal const string UrlCardTypeLuck = "ui://xuaw6o8jxmq42n";
        internal const string UrlCardTypeJinx = "ui://xuaw6o8jxmq437";
        internal const string UrlCardTypeCurse = "ui://xuaw6o8jodf7q47";
        internal const string UrlCardTypeBuild = "ui://xuaw6o8jy5q4s8t";

        private static readonly Color[] FallbackSlotColors =
        {
            new Color(1.00f, 0.2745f, 0.2745f, 1f), // 1st Red
            new Color(0.5804f, 1.00f, 0.2745f, 1f), // 2nd Lime
            new Color(0.2627f, 0.5255f, 0.9569f, 1f), // 3rd Blue
            new Color(1.00f, 0.7020f, 0.2745f, 1f), // 4th Amber
            new Color(0.6275f, 0.3255f, 0.8314f, 1f)  // Monster Purple
        };

        private static readonly Color ContrastDarkText = new Color(0.05f, 0.07f, 0.11f, 1f);
        private static readonly float[] DefaultRadius = { 10f, 10f, 10f, 10f };
        private static readonly float[] PillOuterRadius = { 9f, 9f, 9f, 9f };
        private static readonly float[] PillInnerRadius = { 7f, 7f, 7f, 7f };
        private static readonly float[] SheenRadius = { 6f, 6f, 2f, 2f };

        private static readonly FieldInfo NativeClipField =
            typeof(NAudioClip).GetField("nativeClip", BindingFlags.Instance | BindingFlags.Public);
        private static readonly MethodInfo PlayOneShotMethod = ResolvePlayOneShotMethod();

        internal enum NativeButtonSkin
        {
            Blue,
            Green,
            Red,
            Gray,
            Yellow,
            ComicTint
        }

        internal static GImage TryCreateImage(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            try
            {
                return UIPackage.CreateObjectFromURL(url) as GImage;
            }
            catch
            {
                return null;
            }
        }

        internal static GImage TryCreateIcon(string url, float size, Color? tint = null)
        {
            GImage img = TryCreateImage(url);
            if (img == null) return null;
            img.touchable = false;
            img.SetSize(size, size);
            if (tint.HasValue)
            {
                img.color = tint.Value;
            }
            return img;
        }

        internal static GImage TryCreateTransferIcon(float size)
        {
            GImage gift = TryCreateIcon(UrlIconTransfer, size);
            if (gift != null) return gift;
            return TryCreateIcon(UrlIconGold, size, new Color(0.45f, 0.90f, 0.98f, 1f));
        }

        internal static string GetCardTypeBadgeUrl(CardType type)
        {
            switch (type)
            {
                case CardType.Attack: return UrlCardTypeAttack;
                case CardType.Defend: return UrlCardTypeDefend;
                case CardType.Effect: return UrlCardTypeEffect;
                case CardType.Counter: return UrlCardTypeCounter;
                case CardType.Event: return UrlCardTypeEvent;
                case CardType.Luck: return UrlCardTypeLuck;
                case CardType.Jinx: return UrlCardTypeJinx;
                case CardType.Curse: return UrlCardTypeCurse;
                case CardType.Build: return UrlCardTypeBuild;
                default: return null;
            }
        }

        internal static Color ResolveSlotColor(int slot)
        {
            try
            {
                var list = GameConfig.slotColor;
                if (list != null && list.Count > 0)
                {
                    int idx = slot < 0 ? 0 : (slot >= list.Count ? list.Count - 1 : slot);
                    return list[idx];
                }
            }
            catch { }

            int fallbackIdx = slot < 0 ? 0 : (slot >= FallbackSlotColors.Length ? FallbackSlotColors.Length - 1 : slot);
            return FallbackSlotColors[fallbackIdx];
        }

        /// <summary>根据底色感知亮度自动返回黑字或白字，保障座位胶囊与徽章在各种色彩下高对比清晰可读。</summary>
        internal static Color ResolveContrastTextColor(Color bg)
        {
            float luminance = 0.299f * bg.r + 0.587f * bg.g + 0.114f * bg.b;
            return luminance >= 0.58f ? ContrastDarkText : Color.white;
        }

        private static MethodInfo ResolvePlayOneShotMethod()
        {
            try
            {
                var methods = typeof(Stage).GetMethods(BindingFlags.Instance | BindingFlags.Public);
                for (int i = 0; i < methods.Length; i++)
                {
                    if (methods[i].Name != "PlayOneShotSound") continue;
                    var ps = methods[i].GetParameters();
                    if (ps.Length == 2 && ps[1].ParameterType == typeof(float))
                        return methods[i];
                }
            }
            catch { }
            return null;
        }

        internal static void PlayButtonClickSound()
        {
            try
            {
                if (UIConfig.buttonSound == null || NativeClipField == null || PlayOneShotMethod == null || Stage.inst == null) return;
                object clip = NativeClipField.GetValue(UIConfig.buttonSound);
                if (clip != null)
                {
                    PlayOneShotMethod.Invoke(Stage.inst, new[] { clip, (object)UIConfig.buttonSoundVolumeScale });
                }
            }
            catch { }
        }

        /// <summary>
        /// 可复用的漫画风面板框：大容器默认基于纯白原生九宫格贴图 <c>局内背景-白底</c> + 外层描边实现 100% 真实色彩还原；
        /// 小尺寸徽标或回退路径自动使用双层圆角 <c>GGraph</c>，避免九宫格边距畸变。
        /// </summary>
        internal sealed class ComicBox
        {
            internal readonly GComponent Root;
            private readonly GGraph _outerBorder;
            private readonly GImage _nativeWhiteFill;
            private readonly GImage _nativeAccentEdge;
            private readonly GGraph _innerFallbackFill;
            private readonly bool _hasNativeWhite;
            private readonly bool _useAccentEdge;

            private float _w = -1f;
            private float _h = -1f;
            private bool _renderedNative;
            private Color _fillColor = new Color(0.14f, 0.18f, 0.28f, 0.98f);
            private Color _borderColor = new Color(0.04f, 0.06f, 0.09f, 0.98f);
            private float[] _radius = DefaultRadius;

            internal ComicBox(bool touchable = false, bool useAccentBorder = false)
            {
                Root = new GComponent { touchable = touchable, opaque = touchable };
                _useAccentEdge = useAccentBorder;

                _outerBorder = new GGraph { touchable = touchable };
                Root.AddChild(_outerBorder);

                _nativeWhiteFill = TryCreateImage(UrlWhiteCard);
                if (_nativeWhiteFill != null)
                {
                    _hasNativeWhite = true;
                    _nativeWhiteFill.touchable = false;
                    Root.AddChild(_nativeWhiteFill);
                }

                _innerFallbackFill = new GGraph { touchable = false, visible = !_hasNativeWhite };
                Root.AddChild(_innerFallbackFill);

                if (useAccentBorder)
                {
                    _nativeAccentEdge = TryCreateImage(UrlAccentBorder);
                    if (_nativeAccentEdge != null)
                    {
                        _nativeAccentEdge.touchable = false;
                        Root.AddChild(_nativeAccentEdge);
                    }
                }
            }

            internal void SetRadius(float[] radius)
            {
                if (radius != null && radius.Length == 4)
                {
                    _radius = radius;
                }
            }

            internal void SetRect(float x, float y, float w, float h)
            {
                Root.SetXY(x, y);
                SetSize(w, h);
            }

            internal void SetSize(float w, float h)
            {
                if (w < 4f) w = 4f;
                if (h < 4f) h = 4f;
                bool useNativeNow = _hasNativeWhite && w >= 52f && h >= 52f;
                if (Math.Abs(_w - w) <= 0.25f && Math.Abs(_h - h) <= 0.25f && _renderedNative == useNativeNow) return;
                _w = w;
                _h = h;
                _renderedNative = useNativeNow;
                Root.SetSize(w, h);
                Redraw();
            }

            internal void SetColors(Color fillColor, Color borderColor)
            {
                _fillColor = fillColor;
                _borderColor = borderColor;
                Redraw();
            }

            private void Redraw()
            {
                if (_w <= 2f || _h <= 2f) return;

                _outerBorder.SetXY(0f, 0f);
                _outerBorder.SetSize(_w, _h);
                _outerBorder.DrawRoundRect(_w, _h, _borderColor, _radius);

                float pad = 2f;
                float iw = Math.Max(2f, _w - pad * 2f);
                float ih = Math.Max(2f, _h - pad * 2f);

                if (_renderedNative && _nativeWhiteFill != null)
                {
                    _nativeWhiteFill.visible = true;
                    _nativeWhiteFill.SetXY(pad, pad);
                    _nativeWhiteFill.SetSize(iw, ih);
                    _nativeWhiteFill.color = _fillColor;
                    _innerFallbackFill.visible = false;
                }
                else
                {
                    if (_nativeWhiteFill != null) _nativeWhiteFill.visible = false;
                    _innerFallbackFill.visible = true;
                    _innerFallbackFill.SetXY(pad, pad);
                    _innerFallbackFill.SetSize(iw, ih);
                    float[] innerR =
                    {
                        Math.Max(2f, _radius[0] - 1.5f),
                        Math.Max(2f, _radius[1] - 1.5f),
                        Math.Max(2f, _radius[2] - 1.5f),
                        Math.Max(2f, _radius[3] - 1.5f)
                    };
                    _innerFallbackFill.DrawRoundRect(iw, ih, _fillColor, innerR);
                }

                if (_useAccentEdge && _nativeAccentEdge != null)
                {
                    if (_w >= 64f && _h >= 64f)
                    {
                        _nativeAccentEdge.visible = true;
                        _nativeAccentEdge.SetXY(pad, pad);
                        _nativeAccentEdge.SetSize(iw, ih);
                        _nativeAccentEdge.color = new Color(_borderColor.r, _borderColor.g, _borderColor.b, Math.Min(1f, _borderColor.a * 0.72f));
                    }
                    else
                    {
                        _nativeAccentEdge.visible = false;
                    }
                }
            }
        }

        /// <summary>
        /// 漫画街机风全高胶囊按钮：双层 2px 黑边 + 饱满色块 + 顶部轻微高光条 + 悬停提亮 + 点击音效。
        /// 彻底避免窄条按钮强制拉伸原版带透明留白的 308×102 贴图导致文字压扁或透明不可见的问题。
        /// </summary>
        internal sealed class NativePillButton
        {
            internal readonly GComponent Root;
            internal readonly GTextField Label;
            private readonly GGraph _outerBorder;
            private readonly GGraph _innerFill;
            private readonly GGraph _topSheen;
            private readonly GGraph _slotDot;

            private float _w = -1f;
            private float _h = -1f;
            private int _styleKey = int.MinValue;
            private NativeButtonSkin _skin = NativeButtonSkin.Gray;
            private Color _baseBg = Color.gray;
            private Color _borderColor = new Color(0.04f, 0.06f, 0.09f, 1f);
            private Color _textColor = Color.white;
            private bool _hovered;
            private bool _hasDot;
            private Color _dotColor;
            private string _lastText;
            private int _lastFontSize;
            private string _lastFontName;
            private bool _lastBold = true;

            internal CardHistoryFilter BoundFilter;
            internal BehaviorTabId BoundTab;

            internal NativePillButton(bool withSlotDot = false)
            {
                Root = new GComponent { touchable = true, opaque = true };
                _outerBorder = new GGraph { touchable = false };
                _innerFill = new GGraph { touchable = true };
                _topSheen = new GGraph { touchable = false };

                Root.AddChild(_outerBorder);
                Root.AddChild(_innerFill);
                Root.AddChild(_topSheen);

                if (withSlotDot)
                {
                    _slotDot = new GGraph { touchable = false, visible = false };
                    Root.AddChild(_slotDot);
                }

                Label = new GTextField
                {
                    autoSize = AutoSizeType.Shrink,
                    singleLine = true,
                    touchable = false
                };
                Root.AddChild(Label);

                Root.onRollOver.Add(OnHoverEnter);
                Root.onRollOut.Add(OnHoverExit);
            }

            internal void SetSlotDot(bool visible, Color color)
            {
                if (_slotDot == null) return;
                _hasDot = visible;
                _dotColor = color;
                _slotDot.visible = visible;
                if (visible && _h > 4f)
                {
                    float dotSize = 8f;
                    _slotDot.SetXY(10f, (_h - dotSize) * 0.5f);
                    _slotDot.SetSize(dotSize, dotSize);
                    _slotDot.DrawEllipse(dotSize, dotSize, color);
                    Label.SetXY(22f, 0f);
                    Label.SetSize(Math.Max(12f, _w - 28f), _h);
                }
                else if (_w > 4f)
                {
                    Label.SetXY(6f, 0f);
                    Label.SetSize(Math.Max(12f, _w - 12f), _h);
                }
            }

            internal void Update(
                string fontName,
                float width,
                float height,
                int styleKey,
                NativeButtonSkin skin,
                Color tintOrBg,
                Color borderColor,
                Color textColor,
                string text,
                int fontSize,
                bool bold = true)
            {
                bool sizeChanged = Math.Abs(_w - width) > 0.5f || Math.Abs(_h - height) > 0.5f;
                bool styleChanged = _styleKey != styleKey || _skin != skin || _baseBg != tintOrBg || _borderColor != borderColor;

                if (sizeChanged || styleChanged)
                {
                    _w = width;
                    _h = height;
                    _styleKey = styleKey;
                    _skin = skin;
                    _baseBg = tintOrBg;
                    _borderColor = borderColor;

                    Root.SetSize(width, height);
                    ApplyVisualState();

                    float leftPad = _hasDot ? 22f : 6f;
                    float rightPad = _hasDot ? 6f : 6f;
                    Label.SetXY(leftPad, 0f);
                    Label.SetSize(Math.Max(10f, width - leftPad - rightPad), height);

                    if (_slotDot != null && _hasDot)
                    {
                        float dotSize = 8f;
                        _slotDot.SetXY(10f, (height - dotSize) * 0.5f);
                        _slotDot.SetSize(dotSize, dotSize);
                        _slotDot.DrawEllipse(dotSize, dotSize, _dotColor);
                    }
                }

                if (_lastText != text || _lastFontSize != fontSize || _lastFontName != fontName || _textColor != textColor || _lastBold != bold || styleChanged)
                {
                    _lastText = text;
                    _lastFontSize = fontSize;
                    _lastFontName = fontName;
                    _textColor = textColor;
                    _lastBold = bold;
                    var tf = new TextFormat
                    {
                        size = fontSize,
                        color = textColor,
                        bold = bold
                    };
                    if (!string.IsNullOrEmpty(fontName)) tf.font = fontName;
                    Label.textFormat = tf;
                    Label.align = AlignType.Center;
                    Label.verticalAlign = VertAlignType.Middle;
                    Label.text = text ?? string.Empty;
                }
            }

            private void OnHoverEnter()
            {
                _hovered = true;
                ApplyVisualState();
            }

            private void OnHoverExit()
            {
                _hovered = false;
                ApplyVisualState();
            }

            private void ApplyVisualState()
            {
                if (_w <= 2f || _h <= 2f) return;

                Color fill = _hovered
                    ? new Color(
                        Math.Min(1f, _baseBg.r + 0.10f),
                        Math.Min(1f, _baseBg.g + 0.10f),
                        Math.Min(1f, _baseBg.b + 0.10f),
                        _baseBg.a)
                    : _baseBg;

                Color border = _hovered
                    ? new Color(
                        Math.Min(1f, _borderColor.r + 0.14f),
                        Math.Min(1f, _borderColor.g + 0.14f),
                        Math.Min(1f, _borderColor.b + 0.14f),
                        _borderColor.a)
                    : _borderColor;

                _outerBorder.SetXY(0f, 0f);
                _outerBorder.SetSize(_w, _h);
                _outerBorder.DrawRoundRect(_w, _h, border, PillOuterRadius);

                float fw = Math.Max(2f, _w - 4f);
                float fh = Math.Max(2f, _h - 4f);
                _innerFill.SetXY(2f, 2f);
                _innerFill.SetSize(fw, fh);
                _innerFill.DrawRoundRect(fw, fh, fill, PillInnerRadius);

                float sheenH = Math.Min(4f, Math.Max(2f, fh * 0.16f));
                _topSheen.visible = fh >= 18f;
                if (_topSheen.visible)
                {
                    float sw = Math.Max(4f, fw - 4f);
                    float sheenAlpha = (_skin == NativeButtonSkin.ComicTint) ? 0.08f : 0.22f;
                    _topSheen.SetXY(4f, 3f);
                    _topSheen.SetSize(sw, sheenH);
                    _topSheen.DrawRoundRect(sw, sheenH, new Color(1f, 1f, 1f, sheenAlpha), SheenRadius);
                }
            }
        }
    }
}
