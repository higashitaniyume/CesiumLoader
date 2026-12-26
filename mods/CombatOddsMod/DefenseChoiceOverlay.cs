using System;
using System.Reflection;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 防御选择阶段（<c>UIFightWindow.step == 5</c>）在「防御」(<c>btn_Defend</c>) 与
    /// 「闪避」(<c>btn_Dodge</c>) 两个按钮正上方显示的游戏原生风格提示卡片（默认关闭，可在配置中开启）。
    ///
    /// 视觉与结构：
    ///   - 复用游戏原生九宫格白底黑顶弹窗帧（<c>Common/Images/白底框</c>）与战斗原生盾牌/闪避图标
    ///     （<c>Fight/Images/fightInfoUI</c>），字体继承 <c>JingNanBoBoHei</c> 漫画体，与下方按钮风格统一；
    ///   - 禁止闪避（NoDodge）时自动切换为紧凑的原生单行灰底黑边胶囊（<c>Common_Internal</c>）；
    ///   - 当原生贴图不可用时自动平滑回退至同配色的漫画风圆角自绘；
    ///   - 卡片挂在 <c>UIFightWindow</c> 顶层而非按钮子节点，所有控件均设 <c>touchable = false</c>，完全不拦截点击。
    /// </summary>
    internal sealed class DefenseChoiceOverlay : IDisposable
    {
        private const float TickInterval = 0.1f;
        private const float AnchorGap = 10f;
        private const float EdgePad = 8f;
        private const float CardGap = 12f;
        private const int DefenseChoiceStepIndex = 5;

        // 游戏原生 UI 素材 URL（Common 与 Fight 包在战斗窗口打开时常驻已加载）
        internal const string NativeCardUrl = "ui://xuaw6o8jl38os8z";     // Common/Images/白底框 (118×181, scale9=(48,94,18,16))
        internal const string NativeDefendIconUrl = "ui://8irq146hwvm9w"; // Fight/Images/fightInfoUI/防御图标 (120×120)
        internal const string NativeDodgeIconUrl = "ui://8irq146hwvm910"; // Fight/Images/fightInfoUI/闪避图标 (120×120)

        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo CachedFightWindowField =
            typeof(UIManager).GetField("_cachedFightWindow", PrivateInstance);
        private static readonly FieldInfo DodgeNoAvailableField =
            typeof(FightWindow).GetField("dodgeNoAvailable", PrivateInstance);

        // 黑色顶栏上的高对比亮色（标题与推荐色）
        private static readonly Color HeaderGreen = new Color32(0x63, 0xF0, 0x84, 0xFF);
        private static readonly Color HeaderYellow = new Color32(0xFF, 0xD6, 0x4A, 0xFF);
        private static readonly Color HeaderRed = new Color32(0xFF, 0x78, 0x78, 0xFF);
        private static readonly Color HeaderMuted = new Color32(0xE2, 0xE6, 0xEC, 0xFF);

        // 推荐强调色条（紧贴黑顶/白底分界线，呼应防御蓝 / 闪避绿）
        private static readonly Color AccentDefendBest = new Color32(0x4A, 0xA8, 0xFF, 0xFF);
        private static readonly Color AccentDodgeBest = new Color32(0x4A, 0xE8, 0x7A, 0xFF);

        // 纯白卡片正文上的高对比漫画色（与手牌概率覆盖层及原生白底说明框一致）
        private static readonly Color BodyGreen = new Color32(0x15, 0x80, 0x3D, 0xFF);
        private static readonly Color BodyOrange = new Color32(0xC2, 0x41, 0x0C, 0xFF);
        private static readonly Color BodyRed = new Color32(0xC9, 0x20, 0x2B, 0xFF);
        private static readonly Color BodyBlue = new Color32(0x10, 0x52, 0x9F, 0xFF);
        private static readonly Color BodyAmber = new Color32(0xB4, 0x53, 0x09, 0xFF);
        private static readonly Color BodyInk = new Color32(0x18, 0x1E, 0x29, 0xFF);

        // 不可闪避紧凑胶囊配色
        private static readonly Color CompactFillTint = new Color32(0x88, 0x92, 0xA0, 0xFF);
        private static readonly Color CompactFallbackBg = new Color32(0x2F, 0x36, 0x42, 0xF0);
        private static readonly Color CompactFallbackBorder = new Color32(0x14, 0x17, 0x1E, 0xFF);

        private UIFightWindow _pane;
        private ChoiceCard _defendCard;
        private ChoiceCard _dodgeCard;
        private bool _enabled = false;
        private bool _colorHighlight = true;
        private int _fontSize = 20;
        private int _offsetY;
        private bool _started;
        private bool _warned;
        private string _lastKey;

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            _lastKey = null;
        }

        public void SetStyle(int fontSize, int offsetY, bool colorHighlight)
        {
            int clamped = Math.Max(12, Math.Min(40, fontSize));
            if (_fontSize != clamped)
            {
                _fontSize = clamped;
                _defendCard?.ApplyFontSize(clamped);
                _dodgeCard?.ApplyFontSize(clamped);
            }
            _offsetY = offsetY;
            _colorHighlight = colorHighlight;
            _lastKey = null;
        }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            Reset();
        }

        private void Reset()
        {
            _defendCard?.Dispose();
            _dodgeCard?.Dispose();
            _defendCard = null;
            _dodgeCard = null;
            _pane = null;
            _lastKey = null;
        }

        private void Hide()
        {
            _defendCard?.SetVisible(false);
            _dodgeCard?.SetVisible(false);
            _lastKey = null;
        }

        private void Refresh(object unused)
        {
            try
            {
                if (!_enabled) { Hide(); return; }
                if (!SimpleSingletonProvider<UIManager>.hasInstance) { Hide(); return; }
                var ui = UIManager.inst;
                if (ui == null) { Hide(); return; }

                var window = CachedFightWindowField != null ? CachedFightWindowField.GetValue(ui) as FightWindow : null;
                if (window == null || !window.isShowing) { Hide(); return; }

                var uiWin = window.contentPane as UIFightWindow;
                if (uiWin == null || uiWin.isDisposed) { Reset(); return; }

                if (uiWin.step == null || uiWin.step.selectedIndex != DefenseChoiceStepIndex)
                {
                    Hide();
                    return;
                }

                var btnDefend = uiWin.btn_Defend;
                var btnDodge = uiWin.btn_Dodge;
                if (btnDefend == null || btnDefend.isDisposed || !btnDefend.visible ||
                    btnDodge == null || btnDodge.isDisposed || !btnDodge.visible)
                {
                    Hide();
                    return;
                }

                bool dodgeDisabled = IsDodgeDisabled(window, btnDodge);
                if (!ModEntry.TryEvaluateSelfDefenseChoice(!dodgeDisabled,
                        out var defend, out var dodge, out bool defendBetter, out bool dodgeBetter))
                {
                    Hide();
                    return;
                }

                if (!EnsureCards(uiWin)) return;

                string defendTitle = FormatDefendTitle(defend, defendBetter);
                Color defendTitleColor = _colorHighlight ? SurviveHeaderColor(defend.SurviveProb) : Color.white;
                Color defendDamageColor = _colorHighlight
                    ? (defend.MaxDamage == 0 ? BodyGreen : BodyOrange)
                    : BodyInk;
                Color defendDiceColor = _colorHighlight
                    ? SafeDiceBodyColor(defend.SurviveProb, defend.PossibleSafeRolls != null && defend.PossibleSafeRolls.Length > 0)
                    : BodyInk;

                string dodgeTitle = FormatDodgeTitle(dodge, dodgeBetter);
                Color dodgeTitleColor;
                Color dodgeDamageColor;
                Color dodgeDiceColor;
                if (!dodge.Available)
                {
                    dodgeTitleColor = HeaderMuted;
                    dodgeDamageColor = BodyInk;
                    dodgeDiceColor = BodyInk;
                }
                else
                {
                    dodgeTitleColor = _colorHighlight ? SurviveHeaderColor(dodge.SurviveProb) : Color.white;
                    dodgeDamageColor = _colorHighlight
                        ? (dodge.FailDamage == 0 || dodge.DodgeSuccessProb >= 1.0 - 1e-9 ? BodyGreen : BodyOrange)
                        : BodyInk;
                    dodgeDiceColor = _colorHighlight ? SafeDiceBodyColor(dodge.SurviveProb, false) : BodyInk;
                }

                string key = string.Concat(
                    defendTitle, "|", defend.DamageText, "|", defend.SafeDiceText, "|", defendBetter ? "1" : "0", "|",
                    dodge.Available ? "1" : "0", "|", dodgeTitle, "|", dodge.DamageText, "|", dodge.SafeDiceText, "|", dodgeBetter ? "1" : "0", "|",
                    _fontSize.ToString(), "|", _offsetY.ToString(), "|", _colorHighlight ? "1" : "0", "|",
                    Math.Round(btnDefend.x).ToString(), ",", Math.Round(btnDefend.y).ToString(), "|",
                    Math.Round(btnDodge.x).ToString(), ",", Math.Round(btnDodge.y).ToString());

                if (!string.Equals(key, _lastKey, StringComparison.Ordinal))
                {
                    _lastKey = key;
                    Color defAccent = _colorHighlight && defendBetter ? AccentDefendBest : Color.clear;
                    Color dodAccent = _colorHighlight && dodgeBetter ? AccentDodgeBest : Color.clear;

                    _defendCard.UpdateContent(
                        defendTitle, defendTitleColor,
                        defend.DamageText, defendDamageColor,
                        defend.SafeDiceText, defendDiceColor,
                        defAccent, compactMode: false);

                    _dodgeCard.UpdateContent(
                        dodgeTitle, dodgeTitleColor,
                        dodge.Available ? dodge.DamageText : null, dodgeDamageColor,
                        dodge.Available ? dodge.SafeDiceText : null, dodgeDiceColor,
                        dodAccent, compactMode: !dodge.Available);

                    LayoutCards(uiWin, btnDefend, btnDodge);
                }

                _defendCard.SetVisible(true);
                _dodgeCard.SetVisible(true);
            }
            catch (Exception e)
            {
                Hide();
                WarnOnce(e);
            }
        }

        private bool EnsureCards(UIFightWindow uiWin)
        {
            if (ReferenceEquals(_pane, uiWin) &&
                _defendCard != null && _defendCard.IsAttachedTo(uiWin) &&
                _dodgeCard != null && _dodgeCard.IsAttachedTo(uiWin))
            {
                return true;
            }

            Reset();
            try
            {
                string fontName = ResolveNativeComicFont(uiWin);
                _defendCard = new ChoiceCard(uiWin, "cesium-defense-choice-defend", NativeDefendIconUrl, _fontSize, fontName);
                _dodgeCard = new ChoiceCard(uiWin, "cesium-defense-choice-dodge", NativeDodgeIconUrl, _fontSize, fontName);
                _pane = uiWin;
                return true;
            }
            catch (Exception e)
            {
                Reset();
                WarnOnce(e);
                return false;
            }
        }

        /// <summary>
        /// 优先取战斗窗口原生漫画字体（JingNanBoBoHei 动态字体，完整覆盖中文与符号且与按钮/战斗提示一致），
        /// 缺失时回退到 UIConfig.defaultFont。
        /// </summary>
        private static string ResolveNativeComicFont(UIFightWindow uiWin)
        {
            string font = TryFontOf(uiWin?.txt_Defend);
            if (string.IsNullOrEmpty(font)) font = TryFontOf(uiWin?.txt_Dodge);
            if (string.IsNullOrEmpty(font))
            {
                try { font = UIConfig.defaultFont; } catch { }
            }
            if (string.IsNullOrEmpty(font)) font = TryFontOf(uiWin?.txt_ChoiceTip);
            return font;
        }

        private static string TryFontOf(GTextField field)
        {
            try
            {
                if (field != null && !field.isDisposed && field.textFormat != null && !string.IsNullOrEmpty(field.textFormat.font))
                    return field.textFormat.font;
            }
            catch { }
            return null;
        }

        private void LayoutCards(UIFightWindow uiWin, GObject btnDefend, GObject btnDodge)
        {
            float paneW = uiWin.width;
            float paneH = uiWin.height;

            ComputeTargetPos(btnDefend, _defendCard.Width, _defendCard.Height, paneW, paneH, out float defX, out float defY);
            ComputeTargetPos(btnDodge, _dodgeCard.Width, _dodgeCard.Height, paneW, paneH, out float dodX, out float dodY);

            // 若两张卡片水平方向过近产生重叠，向两侧对称推开，同时保持在窗口边界内。
            bool defendOnLeft = defX <= dodX;
            float leftX = defendOnLeft ? defX : dodX;
            float leftW = defendOnLeft ? _defendCard.Width : _dodgeCard.Width;
            float rightX = defendOnLeft ? dodX : defX;
            float rightW = defendOnLeft ? _dodgeCard.Width : _defendCard.Width;

            float overlap = (leftX + leftW + CardGap) - rightX;
            if (overlap > 0f)
            {
                float half = overlap * 0.5f;
                leftX -= half;
                rightX += half;
                if (leftX < EdgePad)
                {
                    rightX += EdgePad - leftX;
                    leftX = EdgePad;
                }
                if (paneW > 0f && rightX + rightW > paneW - EdgePad)
                {
                    float push = (rightX + rightW) - (paneW - EdgePad);
                    rightX -= push;
                    leftX = Math.Max(EdgePad, leftX - push);
                }
                if (defendOnLeft) { defX = leftX; dodX = rightX; }
                else { dodX = leftX; defX = rightX; }
            }

            _defendCard.SetPosition(defX, defY);
            _dodgeCard.SetPosition(dodX, dodY);
        }

        private void ComputeTargetPos(GObject btn, float cardW, float cardH, float paneW, float paneH,
            out float x, out float y)
        {
            float left = btn.x - (btn.pivotAsAnchor ? btn.width * btn.pivotX : 0f);
            float top = btn.y - (btn.pivotAsAnchor ? btn.height * btn.pivotY : 0f);
            x = left + (btn.width - cardW) * 0.5f;
            y = top - cardH - AnchorGap + _offsetY;

            if (paneW > 0f)
            {
                if (x + cardW > paneW - EdgePad) x = paneW - cardW - EdgePad;
                if (x < EdgePad) x = EdgePad;
            }
            if (paneH > 0f)
            {
                if (y + cardH > paneH - EdgePad) y = paneH - cardH - EdgePad;
                if (y < EdgePad) y = EdgePad;
            }
        }

        private static bool IsDodgeDisabled(FightWindow window, UIFight_Button_Dodge btnDodge)
        {
            try
            {
                if (btnDodge?.available != null && btnDodge.available.selectedIndex == 1)
                    return true;
            }
            catch { }

            try
            {
                if (DodgeNoAvailableField != null && DodgeNoAvailableField.GetValue(window) is bool flag)
                    return flag;
            }
            catch { }

            return false;
        }

        private static string FormatDefendTitle(in CombatMath.DefendChoiceAnalysis defend, bool recommended)
        {
            string prefix = recommended ? "★防御 " : "防御 ";
            if (defend.SurviveProb >= 1.0 - 1e-9) return prefix + "必活 100%";
            if (defend.SurviveProb <= 1e-9) return prefix + "存活 0%";
            return prefix + "存活 " + PctPlain(defend.SurviveProb);
        }

        private static string FormatDodgeTitle(in CombatMath.DodgeChoiceAnalysis dodge, bool recommended)
        {
            if (!dodge.Available) return "不可闪避";

            string prefix = recommended ? "★" : string.Empty;
            if (dodge.DodgeSuccessProb >= 1.0 - 1e-9)
                return prefix + "必闪 100%";

            if (dodge.SurviveProb >= 1.0 - 1e-9)
                return prefix + "闪避 " + PctPlain(dodge.DodgeSuccessProb) + " · 必活";

            if (Math.Abs(dodge.SurviveProb - dodge.DodgeSuccessProb) <= 1e-9)
                return prefix + "闪避 " + PctPlain(dodge.DodgeSuccessProb);

            return prefix + "闪避 " + PctPlain(dodge.DodgeSuccessProb) + " · 活 " + PctPlain(dodge.SurviveProb);
        }

        private static string PctPlain(double p) => (p * 100.0).ToString("0.#") + "%";

        private static Color SurviveHeaderColor(double surviveProb)
        {
            if (surviveProb >= 0.80 - 1e-9) return HeaderGreen;
            if (surviveProb >= 0.50 - 1e-9) return HeaderYellow;
            return HeaderRed;
        }

        private static Color SafeDiceBodyColor(double surviveProb, bool hasUncertainCardRange)
        {
            if (surviveProb >= 1.0 - 1e-9) return BodyGreen;
            if (surviveProb <= 1e-9) return BodyRed;
            return hasUncertainCardRange ? BodyAmber : BodyBlue;
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "防御选择按钮上方提示刷新失败: " + e.Message);
        }

        private sealed class ChoiceCard : IDisposable
        {
            // Common/Images/白底框 原生尺寸为 118×181（y=6..68 黑顶栏，y=68..165 纯白正文，y=166..181 投影）
            private const float NativeCardHeight = 181f;
            private const float NativeHeaderTop = 6f;
            private const float NativeHeaderBottom = 68f;
            private const float NativeBodyTop = 68f;
            private const float NativeBodyBottom = 165f;
            private const float NativeMinCardWidth = 264f;

            // 不可闪避紧凑胶囊（Common_Internal/灰底 + 边，原生高 50px）
            private const float NativeCompactHeight = 50f;
            private const float NativeMinCompactWidth = 176f;

            private const int NativeTitleFontSize = 27;
            private const int NativeBodyFontSize = 25;
            private const float NativePadX = 24f;
            private const float NativeIconHeight = 38f;
            private const float NativeCompactIconHeight = 28f;
            private const float NativeIconGap = 8f;

            private readonly GComponent _box;
            private readonly GComponent _inner;

            // 完整原生卡片底框（优先 Common/白底框，不可用时回退自绘漫画框）
            private readonly GImage _nativeCard;
            private readonly GGraph _fallbackCardShadow;
            private readonly GGraph _fallbackCardWhite;
            private readonly GGraph _fallbackCardHeader;
            private readonly GGraph _accentStrip;

            // 不可闪避紧凑胶囊底框（优先 Common_Internal 灰底+黑边，回退自绘胶囊）
            private readonly GImage _nativePillFill;
            private readonly GImage _nativePillBorder;
            private readonly GGraph _fallbackPillBorder;
            private readonly GGraph _fallbackPillBg;

            private readonly GImage _icon;
            private readonly float _iconAspect;
            private readonly GTextField _title;
            private readonly GTextField _damage;
            private readonly GTextField _dice;
            private float _scale;

            public float Width { get; private set; }
            public float Height { get; private set; }

            public ChoiceCard(GComponent parent, string name, string iconUrl, int fontSize, string fontName)
            {
                _scale = ResolveScale(fontSize);

                _box = new GComponent
                {
                    name = name,
                    touchable = false,
                    opaque = false,
                    sortingOrder = 8900,
                    visible = false,
                };
                _inner = new GComponent
                {
                    name = "inner",
                    touchable = false,
                    opaque = false,
                };
                _box.AddChild(_inner);

                // 1) 完整卡片原生白底框
                _nativeCard = PlayerSidePill.TryCreateImage(NativeCardUrl);
                if (_nativeCard != null)
                {
                    _nativeCard.touchable = false;
                    _inner.AddChild(_nativeCard);
                }
                else
                {
                    _fallbackCardShadow = new GGraph { touchable = false };
                    _fallbackCardWhite = new GGraph { touchable = false };
                    _fallbackCardHeader = new GGraph { touchable = false };
                    _inner.AddChild(_fallbackCardShadow);
                    _inner.AddChild(_fallbackCardWhite);
                    _inner.AddChild(_fallbackCardHeader);
                }

                // 推荐项的高亮分界线（位于黑顶与白底交界处）
                _accentStrip = new GGraph { touchable = false, visible = false };
                _inner.AddChild(_accentStrip);

                // 2) 紧凑胶囊原生帧（不可闪避时启用）
                _nativePillFill = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeFillUrl);
                _nativePillBorder = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeBorderUrl);
                if (_nativePillFill != null && _nativePillBorder != null)
                {
                    _nativePillFill.touchable = false;
                    _nativePillBorder.touchable = false;
                    _nativePillFill.color = CompactFillTint;
                    _nativePillBorder.color = Color.white;
                    _inner.AddChild(_nativePillFill);
                    _inner.AddChild(_nativePillBorder);
                }
                else
                {
                    if (_nativePillFill != null) { try { _nativePillFill.Dispose(); } catch { } _nativePillFill = null; }
                    if (_nativePillBorder != null) { try { _nativePillBorder.Dispose(); } catch { } _nativePillBorder = null; }
                    _fallbackPillBorder = new GGraph { touchable = false };
                    _fallbackPillBg = new GGraph { touchable = false };
                    _inner.AddChild(_fallbackPillBorder);
                    _inner.AddChild(_fallbackPillBg);
                }

                // 3) 战斗原生图标（防御盾牌 / 闪避小人）
                _icon = PlayerSidePill.TryCreateImage(iconUrl);
                _iconAspect = 1f;
                if (_icon != null)
                {
                    _icon.touchable = false;
                    if (_icon.height > 0.5f && _icon.width > 0.5f)
                        _iconAspect = _icon.width / _icon.height;
                    else if (_icon.texture != null && _icon.texture.height > 0)
                        _iconAspect = (float)_icon.texture.width / _icon.texture.height;
                    _inner.AddChild(_icon);
                }

                // 4) 三行漫画体文本（按原生坐标系排版，统一随 _inner 缩放）
                _title = CreateText(_inner, NativeTitleFontSize, Color.white, true, fontName);
                _damage = CreateText(_inner, NativeBodyFontSize, BodyInk, true, fontName);
                _dice = CreateText(_inner, NativeBodyFontSize + 1, BodyInk, true, fontName);

                parent.AddChild(_box);
            }

            public bool IsAttachedTo(GComponent parent)
            {
                return _box != null && !_box.isDisposed && ReferenceEquals(_box.parent, parent);
            }

            public void ApplyFontSize(int fontSize)
            {
                _scale = ResolveScale(fontSize);
            }

            public void UpdateContent(
                string title, Color titleColor,
                string damage, Color damageColor,
                string dice, Color diceColor,
                Color accentColor, bool compactMode)
            {
                if (_box == null || _box.isDisposed) return;

                SetLine(_title, title, titleColor, true);
                SetLine(_damage, damage, damageColor, !compactMode && !string.IsNullOrEmpty(damage));
                SetLine(_dice, dice, diceColor, !compactMode && !string.IsNullOrEmpty(dice));

                SetFullFrameVisible(!compactMode);
                SetCompactFrameVisible(compactMode);

                if (compactMode)
                {
                    LayoutCompact();
                }
                else
                {
                    LayoutFullCard(accentColor);
                }
            }

            private void LayoutFullCard(Color accentColor)
            {
                float iconW = 0f;
                float iconH = 0f;
                if (_icon != null)
                {
                    _icon.visible = true;
                    _icon.grayed = false;
                    _icon.alpha = 1f;
                    iconH = NativeIconHeight;
                    iconW = Mathf.Clamp(iconH * _iconAspect, 24f, 50f);
                    iconH = iconW / Mathf.Max(0.3f, _iconAspect);
                    _icon.SetSize(iconW, iconH);
                }

                float headerContentW = _title.width + (iconW > 0f ? iconW + NativeIconGap : 0f);
                float bodyContentW = Mathf.Max(
                    _damage.visible ? _damage.width : 0f,
                    _dice.visible ? _dice.width : 0f);
                float nativeW = Mathf.Max(NativeMinCardWidth, Mathf.Max(headerContentW, bodyContentW) + NativePadX * 2f);
                float nativeH = NativeCardHeight;

                ApplyContainerGeometry(nativeW, nativeH);

                if (_nativeCard != null)
                {
                    _nativeCard.SetXY(0f, 0f);
                    _nativeCard.SetSize(nativeW, nativeH);
                }
                else
                {
                    DrawFallbackFullCard(nativeW, nativeH);
                }

                // 顶部黑栏居中摆放（图标 + 标题）
                float headerCenterY = (NativeHeaderTop + NativeHeaderBottom) * 0.5f;
                float headerStartX = (nativeW - headerContentW) * 0.5f;
                if (_icon != null)
                {
                    _icon.SetXY(headerStartX, headerCenterY - iconH * 0.5f);
                    _title.SetXY(headerStartX + iconW + NativeIconGap, headerCenterY - _title.height * 0.5f);
                }
                else
                {
                    _title.SetXY((nativeW - _title.width) * 0.5f, headerCenterY - _title.height * 0.5f);
                }

                // 推荐项：在黑顶与白底分界线画一条干脆的强调条
                if (accentColor.a > 0.05f)
                {
                    float stripInset = 6f;
                    float stripW = Mathf.Max(20f, nativeW - stripInset * 2f);
                    _accentStrip.SetXY(stripInset, NativeHeaderBottom - 2f);
                    _accentStrip.DrawRect(stripW, 5f, 0, Color.clear, accentColor);
                    _accentStrip.visible = true;
                }
                else
                {
                    _accentStrip.visible = false;
                }

                // 白色正文区居中摆放（1 行或 2 行）
                float bodyH = NativeBodyBottom - NativeBodyTop;
                if (_damage.visible && _dice.visible)
                {
                    const float lineGap = 8f;
                    float blockH = _damage.height + lineGap + _dice.height;
                    float topY = NativeBodyTop + (bodyH - blockH) * 0.5f;
                    _damage.SetXY((nativeW - _damage.width) * 0.5f, topY);
                    _dice.SetXY((nativeW - _dice.width) * 0.5f, topY + _damage.height + lineGap);
                }
                else if (_damage.visible)
                {
                    _damage.SetXY((nativeW - _damage.width) * 0.5f, NativeBodyTop + (bodyH - _damage.height) * 0.5f);
                }
                else if (_dice.visible)
                {
                    _dice.SetXY((nativeW - _dice.width) * 0.5f, NativeBodyTop + (bodyH - _dice.height) * 0.5f);
                }
            }

            private void LayoutCompact()
            {
                _accentStrip.visible = false;

                float iconW = 0f;
                float iconH = 0f;
                if (_icon != null)
                {
                    _icon.visible = true;
                    _icon.grayed = true;
                    _icon.alpha = 0.72f;
                    iconH = NativeCompactIconHeight;
                    iconW = Mathf.Clamp(iconH * _iconAspect, 18f, 36f);
                    iconH = iconW / Mathf.Max(0.3f, _iconAspect);
                    _icon.SetSize(iconW, iconH);
                }

                float contentW = _title.width + (iconW > 0f ? iconW + NativeIconGap : 0f);
                float nativeW = Mathf.Max(NativeMinCompactWidth, contentW + NativePadX * 1.6f);
                float nativeH = NativeCompactHeight;

                ApplyContainerGeometry(nativeW, nativeH);

                if (_nativePillFill != null && _nativePillBorder != null)
                {
                    _nativePillFill.SetXY(0f, 0f);
                    _nativePillFill.SetSize(nativeW, nativeH);
                    _nativePillBorder.SetXY(-1f, 0f);
                    _nativePillBorder.SetSize(nativeW + 2f, nativeH);
                }
                else if (_fallbackPillBorder != null && _fallbackPillBg != null)
                {
                    float r = nativeH * 0.48f;
                    float[] outerR = { r, r, r, r };
                    float[] innerR = { r - 2f, r - 2f, r - 2f, r - 2f };
                    _fallbackPillBorder.SetXY(0f, 0f);
                    _fallbackPillBorder.DrawRoundRect(nativeW, nativeH, CompactFallbackBorder, outerR);
                    _fallbackPillBg.SetXY(2f, 2f);
                    _fallbackPillBg.DrawRoundRect(nativeW - 4f, nativeH - 4f, CompactFallbackBg, innerR);
                }

                float startX = (nativeW - contentW) * 0.5f;
                if (_icon != null)
                {
                    _icon.SetXY(startX, (nativeH - iconH) * 0.5f);
                    _title.SetXY(startX + iconW + NativeIconGap, (nativeH - _title.height) * 0.5f);
                }
                else
                {
                    _title.SetXY((nativeW - _title.width) * 0.5f, (nativeH - _title.height) * 0.5f);
                }
            }

            private void ApplyContainerGeometry(float nativeW, float nativeH)
            {
                float visualW = nativeW * _scale;
                float visualH = nativeH * _scale;
                Width = visualW;
                Height = visualH;
                _box.SetSize(visualW, visualH);
                _inner.SetSize(nativeW, nativeH);
                _inner.SetXY(0f, 0f);
                _inner.SetScale(_scale, _scale);
            }

            private void DrawFallbackFullCard(float width, float height)
            {
                if (_fallbackCardShadow == null || _fallbackCardWhite == null || _fallbackCardHeader == null) return;
                const float r = 24f;
                float bodyH = height - 12f;
                _fallbackCardShadow.SetXY(0f, 4f);
                _fallbackCardShadow.DrawRoundRect(width, bodyH, new Color(0f, 0f, 0f, 0.28f), new[] { r, r, r, r });
                _fallbackCardWhite.SetXY(0f, 0f);
                _fallbackCardWhite.DrawRoundRect(width, bodyH, Color.white, new[] { r, r, r, r });
                _fallbackCardHeader.SetXY(0f, 0f);
                _fallbackCardHeader.DrawRoundRect(width, NativeHeaderBottom, Color.black, new[] { r, r, 0f, 0f });
            }

            private void SetFullFrameVisible(bool visible)
            {
                if (_nativeCard != null) _nativeCard.visible = visible;
                if (_fallbackCardShadow != null) _fallbackCardShadow.visible = visible;
                if (_fallbackCardWhite != null) _fallbackCardWhite.visible = visible;
                if (_fallbackCardHeader != null) _fallbackCardHeader.visible = visible;
            }

            private void SetCompactFrameVisible(bool visible)
            {
                if (_nativePillFill != null) _nativePillFill.visible = visible;
                if (_nativePillBorder != null) _nativePillBorder.visible = visible;
                if (_fallbackPillBorder != null) _fallbackPillBorder.visible = visible;
                if (_fallbackPillBg != null) _fallbackPillBg.visible = visible;
            }

            public void SetPosition(float x, float y)
            {
                if (_box == null || _box.isDisposed) return;
                _box.SetXY(x, y);
            }

            public void SetVisible(bool visible)
            {
                if (_box != null && !_box.isDisposed) _box.visible = visible;
            }

            public void Dispose()
            {
                if (_box == null) return;
                try
                {
                    if (_box.parent != null) _box.parent.RemoveChild(_box, true);
                    else if (!_box.isDisposed) _box.Dispose();
                }
                catch { }
            }

            private static float ResolveScale(int fontSize)
            {
                return Mathf.Clamp(fontSize / 28f, 0.45f, 1.45f);
            }

            private static GTextField CreateText(GComponent parent, int size, Color color, bool bold, string fontName)
            {
                var field = new GTextField { touchable = false, autoSize = AutoSizeType.Both };
                var tf = new TextFormat();
                if (!string.IsNullOrEmpty(fontName)) tf.font = fontName;
                tf.size = size;
                tf.color = color;
                tf.bold = bold;
                tf.italic = false;
                tf.underline = false;
                tf.strikethrough = false;
                tf.lineSpacing = 0;
                tf.letterSpacing = 0;
                tf.faceDilate = 0f;
                tf.underlaySoftness = 0f;
                tf.gradientColor = null;
                tf.specialStyle = TextFormat.SpecialStyle.None;
                tf.outline = 0f;
                tf.outlineColor = Color.clear;
                tf.outlineSoftness = 0f;
                tf.shadowColor = Color.clear;
                tf.shadowOffset = Vector2.zero;
                field.textFormat = tf;
                parent.AddChild(field);
                return field;
            }

            private static void SetLine(GTextField field, string text, Color color, bool visible)
            {
                if (field == null || field.isDisposed) return;
                field.visible = visible;
                if (!visible) return;
                var tf = field.textFormat;
                if (tf != null && !tf.color.Equals(color))
                {
                    tf.color = color;
                    field.textFormat = tf;
                }
                if (!string.Equals(field.text, text, StringComparison.Ordinal))
                    field.text = text ?? string.Empty;
            }
        }
    }
}
