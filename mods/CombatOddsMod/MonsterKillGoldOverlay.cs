using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 在棋盘怪物信息条（<c>UICom_AttrInfo</c>）名字行右侧以游戏原生胶囊显示击败该怪物可获得的星币数，
    /// 实时计入小偷（1001）与大盗（1070）的偷取星币及【盗亦有道】额外奖励。
    ///
    /// 视觉与布局：
    ///   - 复用游戏原生九宫格底框（<c>Common_Internal</c> 灰底 + 漫画黑描边）与原生星币图标（<c>Com_Icon_Gold</c>）；
    ///   - 挂在 <c>UICom_AttrInfo</c> 内（<c>GComponent</c> 容器名 <c>cesium-monster-gold</c>），随怪物名牌同步移动/隐藏，
    ///     且不干扰 <c>MonsterCooldownOverlay</c> 的 <c>GTextField</c> 行扫描；
    ///   - 若该怪同时显示了 <c>cesium-monster-cd</c>，自动顺排在其右侧，避免重叠；
    ///   - 奖励为 0（如大部分 Boss / 友方单位）时隐藏不显示。
    /// </summary>
    internal sealed class MonsterKillGoldOverlay
    {
        private const float TickInterval = 0.15f;
        private const float Gap = 6f;
        private const float NativeHeight = 50f;
        private const float PillScale = 0.60f;
        private const float PadLeft = 14f;
        private const float PadRight = 13f;
        private const float IconGap = 4f;
        private const float ComponentIconSize = 36f;
        private const float ImageIconSize = 30f;
        private const int BaseFontSize = 28;

        private const string NativeGoldCompUrl = "ui://xuaw6o8jmmmw3y"; // Common/Components/Com_Attr/Com_Icon_Gold (150×150)
        private const string NativeGoldImgUrl = "ui://xuaw6o8jmmmw3x";  // Common/Images/星币 (150×150)

        private static readonly Color32 StandardFillTint = new Color32(0xD6, 0xA4, 0x44, 0xFF);
        private static readonly Color32 StandardFallbackBg = new Color32(0x4A, 0x36, 0x14, 0xEE);
        private static readonly Color32 StandardFallbackBorder = new Color32(0xE8, 0xB8, 0x4A, 0xFF);
        private static readonly Color32 StandardTextColor = new Color32(0xFF, 0xFF, 0xFF, 0xFF);

        private static readonly Color32 BonusFillTint = new Color32(0xFF, 0xC6, 0x24, 0xFF);
        private static readonly Color32 BonusFallbackBg = new Color32(0x5E, 0x3C, 0x0C, 0xF2);
        private static readonly Color32 BonusFallbackBorder = new Color32(0xFF, 0xD8, 0x4A, 0xFF);
        private static readonly Color32 BonusTextColor = new Color32(0xFF, 0xFF, 0xFF, 0xFF);

        private sealed class Badge
        {
            public long PlayerId;
            public GObject Parent;
            public GComponent Host;
            public GComponent Inner;
            public GImage NativeFill;
            public GImage NativeBorder;
            public GGraph FallbackBorder;
            public GGraph FallbackBg;
            public GObject Icon;
            public GTextField Text;
            public bool UseNativeFrame;
            public float IconAspect = 1f;
            public float AppliedWidth = -1f;
            public int AppliedFontSize = -1;
            public int LastTotalGold = int.MinValue;
            public bool LastHasBonus;
            public bool HasShownOnce;
        }

        private readonly Dictionary<long, Badge> _badges = new Dictionary<long, Badge>();
        private readonly List<CombatMath.TargetBuff> _buffBuffer = new List<CombatMath.TargetBuff>(8);
        private readonly HashSet<long> _seen = new HashSet<long>();
        private readonly List<long> _stale = new List<long>();

        private BattleLogic _battle;
        private bool _enabled = true;
        private bool _started;
        private bool _warned;

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            ClearBadges();
            _battle = null;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
        }

        private void Refresh(object unused)
        {
            try { RefreshCore(); }
            catch (Exception e) { WarnOnce("怪物击杀星币显示失败: " + e.Message); }
        }

        private void RefreshCore()
        {
            var battle = CurrentBattle();
            if (!ReferenceEquals(battle, _battle))
            {
                _battle = battle;
                ClearBadges();
            }

            if (battle == null || battle.PlayerDatas == null || !_enabled)
            {
                HideAll();
                return;
            }

            _seen.Clear();
            var players = battle.PlayerDatas;
            for (int i = 0; i < players.Count; i++)
            {
                var data = players[i];
                if (data == null || data.player == null || data.Property == null) continue;
                if (data.characterType != CharacterType.Monster) continue;

                long id = data.player.Id;
                if (id == 0) continue;
                if (SafeHp(data) <= 0)
                {
                    HideBadge(id);
                    continue;
                }

                int heroId = SafeHeroId(data);
                int configGold = SafeConfigGold(heroId);
                int liveGold = SafeLiveGold(data);
                ReadRawBuffs(data, _buffBuffer);

                var result = MonsterKillGoldCalculator.Calculate(heroId, configGold, liveGold, _buffBuffer);
                if (result.TotalGold <= 0)
                {
                    HideBadge(id);
                    continue;
                }

                var info = AttrInfoOf(data);
                if (info == null)
                {
                    HideBadge(id);
                    continue;
                }

                _seen.Add(id);
                Show(id, info, result);
            }

            if (_badges.Count > 0)
            {
                _stale.Clear();
                foreach (var pair in _badges)
                {
                    if (!_seen.Contains(pair.Key)) _stale.Add(pair.Key);
                }
                for (int i = 0; i < _stale.Count; i++) HideBadge(_stale[i]);
            }
        }

        private void Show(long id, UI.UICom_AttrInfo info, MonsterKillGoldResult result)
        {
            var badge = EnsureBadge(id, info);
            if (badge == null) return;

            string text = MonsterKillGoldCalculator.FormatPillText(result.TotalGold);
            float nativeWidth = ResolveNativeWidth(text);
            bool valueChanged = badge.LastTotalGold != result.TotalGold || badge.LastHasBonus != result.HasBonus;
            bool increased = badge.LastTotalGold > 0 && result.TotalGold > badge.LastTotalGold;

            if (valueChanged || Math.Abs(badge.AppliedWidth - nativeWidth) > 0.25f)
            {
                ApplyStyleAndSize(badge, nativeWidth, text, result.HasBonus);
                badge.LastTotalGold = result.TotalGold;
                badge.LastHasBonus = result.HasBonus;
            }

            bool wasVisible = badge.Host.visible;
            badge.Host.visible = true;
            Position(badge, info, nativeWidth);

            if (!wasVisible && !badge.HasShownOnce)
            {
                badge.HasShownOnce = true;
                PlayPulse(badge.Host, 0.85f, 0.20f);
            }
            else if (increased)
            {
                PlayPulse(badge.Host, 1.16f, 0.22f);
            }
        }

        private Badge EnsureBadge(long id, UI.UICom_AttrInfo info)
        {
            Badge badge;
            if (_badges.TryGetValue(id, out badge))
            {
                if (badge.Host != null && !badge.Host.isDisposed &&
                    ReferenceEquals(badge.Parent, info) &&
                    ReferenceEquals(badge.Host.parent, info))
                {
                    return badge;
                }
                DisposeBadge(badge);
            }

            try
            {
                var host = new GComponent { name = "cesium-monster-gold", touchable = false, opaque = false, visible = false };
                host.SetPivot(0.5f, 0.5f, true);

                var inner = new GComponent { name = "inner", touchable = false, opaque = false };
                inner.SetPivot(0.5f, 0.5f, true);
                host.AddChild(inner);

                GImage nativeFill = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeFillUrl);
                GImage nativeBorder = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeBorderUrl);
                GGraph fallbackBorder = null;
                GGraph fallbackBg = null;
                bool useNative = nativeFill != null && nativeBorder != null;

                if (useNative)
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

                GObject icon = PlayerSidePill.TryCreateObject(NativeGoldCompUrl)
                    ?? (GObject)PlayerSidePill.TryCreateImage(NativeGoldImgUrl);
                float iconAspect = 1f;
                if (icon != null)
                {
                    icon.touchable = false;
                    if (icon.height > 0.5f && icon.width > 0.5f)
                        iconAspect = icon.width / icon.height;
                    else if (icon is GImage gi && gi.texture != null && gi.texture.height > 0)
                        iconAspect = (float)gi.texture.width / gi.texture.height;
                    inner.AddChild(icon);
                }

                var label = new GTextField
                {
                    name = "value",
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle
                };
                label.textFormat = CloneMonsterNumberFormat(info, BaseFontSize);
                inner.AddChild(label);

                info.AddChild(host);

                badge = new Badge
                {
                    PlayerId = id,
                    Parent = info,
                    Host = host,
                    Inner = inner,
                    NativeFill = nativeFill,
                    NativeBorder = nativeBorder,
                    FallbackBorder = fallbackBorder,
                    FallbackBg = fallbackBg,
                    Icon = icon,
                    Text = label,
                    UseNativeFrame = useNative,
                    IconAspect = iconAspect
                };
                _badges[id] = badge;
                return badge;
            }
            catch (Exception e)
            {
                WarnOnce("创建怪物星币胶囊失败: " + e.Message);
                return null;
            }
        }

        private static void ApplyStyleAndSize(Badge badge, float nativeWidth, string text, bool hasBonus)
        {
            float visualW = nativeWidth * PillScale;
            float visualH = NativeHeight * PillScale;

            if (Math.Abs(badge.AppliedWidth - nativeWidth) > 0.25f)
            {
                badge.AppliedWidth = nativeWidth;
                badge.Host.SetSize(visualW, visualH);
                badge.Inner.SetSize(nativeWidth, NativeHeight);
                badge.Inner.SetPosition(visualW * 0.5f, visualH * 0.5f, 0f);
                badge.Inner.SetScale(PillScale, PillScale);

                if (badge.UseNativeFrame)
                {
                    badge.NativeFill.SetPosition(0f, 0f, 0f);
                    badge.NativeFill.SetSize(nativeWidth, NativeHeight);
                    badge.NativeBorder.SetPosition(-1f, 0f, 0f);
                    badge.NativeBorder.SetSize(nativeWidth + 2f, NativeHeight);
                }

                float textLeft = PadLeft;
                if (badge.Icon != null)
                {
                    bool isComponentIcon = badge.Icon is GComponent && badge.Icon.sourceWidth > 0 && badge.Icon.sourceHeight > 0;
                    float boxSize = isComponentIcon ? ComponentIconSize : ImageIconSize;
                    float ih = boxSize;
                    float iw = ih * badge.IconAspect;
                    if (isComponentIcon)
                    {
                        float s = Math.Min(iw / badge.Icon.sourceWidth, ih / badge.Icon.sourceHeight);
                        badge.Icon.SetPivot(0f, 0f, false);
                        badge.Icon.SetScale(s, s);
                        float actualW = badge.Icon.sourceWidth * s;
                        float actualH = badge.Icon.sourceHeight * s;
                        badge.Icon.SetXY(PadLeft + (iw - actualW) * 0.5f, (NativeHeight - actualH) * 0.5f);
                    }
                    else
                    {
                        badge.Icon.SetSize(iw, ih);
                        badge.Icon.SetXY(PadLeft, (NativeHeight - ih) * 0.5f);
                    }
                    float effectiveIconW = isComponentIcon ? Math.Max(24f, iw - 4f) : iw;
                    textLeft = PadLeft + effectiveIconW + IconGap;
                }

                float textWidth = Math.Max(28f, nativeWidth - textLeft - PadRight);
                badge.Text.SetPosition(textLeft, 0f, 0f);
                badge.Text.SetSize(textWidth, NativeHeight);
            }

            if (badge.UseNativeFrame)
            {
                badge.NativeFill.color = hasBonus ? (Color)BonusFillTint : (Color)StandardFillTint;
                badge.NativeBorder.color = Color.white;
            }
            else if (badge.FallbackBorder != null && badge.FallbackBg != null)
            {
                float r = NativeHeight * 0.48f;
                float[] outerCorners = { r, r, r, r };
                float[] innerCorners = { r - 2f, r - 2f, r - 2f, r - 2f };
                badge.FallbackBorder.SetPosition(0f, 0f, 0f);
                badge.FallbackBorder.SetSize(nativeWidth, NativeHeight);
                badge.FallbackBorder.DrawRoundRect(nativeWidth, NativeHeight,
                    hasBonus ? (Color)BonusFallbackBorder : (Color)StandardFallbackBorder, outerCorners);
                badge.FallbackBg.SetPosition(2f, 2f, 0f);
                badge.FallbackBg.SetSize(nativeWidth - 4f, NativeHeight - 4f);
                badge.FallbackBg.DrawRoundRect(nativeWidth - 4f, NativeHeight - 4f,
                    hasBonus ? (Color)BonusFallbackBg : (Color)StandardFallbackBg, innerCorners);
            }

            int fontSize = (!string.IsNullOrEmpty(text) && text.Length >= 4) ? BaseFontSize - 4 : BaseFontSize;
            if (fontSize != badge.AppliedFontSize)
            {
                badge.AppliedFontSize = fontSize;
                var fmt = badge.Text.textFormat;
                if (fmt != null)
                {
                    fmt.size = fontSize;
                    badge.Text.textFormat = fmt;
                }
            }

            badge.Text.color = hasBonus ? (Color)BonusTextColor : (Color)StandardTextColor;
            badge.Text.text = text;
        }

        private static void Position(Badge badge, UI.UICom_AttrInfo info, float nativeWidth)
        {
            try
            {
                float left, top, right, bottom;
                if (!TryNameRowRect(info, badge.Host, out left, out top, out right, out bottom)) return;
                float visualW = nativeWidth * PillScale;
                float centerX = right + Gap + visualW * 0.5f;
                float centerY = top + (bottom - top) * 0.5f;
                badge.Host.SetPosition(centerX, centerY, 0f);
            }
            catch { }
        }

        private static bool TryNameRowRect(
            UI.UICom_AttrInfo info,
            GObject ignore,
            out float left,
            out float top,
            out float right,
            out float bottom)
        {
            left = top = right = bottom = 0f;
            var name = info.txt_Name;
            if (name == null || name.isDisposed) return false;

            VisualRect(name, out left, out top, out right, out bottom);
            float nameTop = top;
            float rowHeight = Math.Max(20f, bottom - top);
            float topTolerance = Math.Max(8f, rowHeight * 0.55f);

            int count = info.numChildren;
            for (int i = 0; i < count; i++)
            {
                var child = info.GetChildAt(i);
                if (child == null || ReferenceEquals(child, ignore) || ReferenceEquals(child, name)) continue;
                if (!child.visible) continue;

                // 囊括同排文字（编号、怪物 CD 标签）及怪物 CD 的深色底框，避免任何重叠。
                bool isRowText = child is GTextField;
                bool isCdBackdrop = child.name == "cesium-monster-cd-bg";
                if (!isRowText && !isCdBackdrop) continue;

                float l, t, r, b;
                VisualRect(child, out l, out t, out r, out b);
                if (Math.Abs(t - nameTop) > topTolerance) continue;

                if (r > right) right = r;
                if (l < left) left = l;
                if (b > bottom) bottom = b;
            }

            return true;
        }

        private static void VisualRect(GObject o, out float left, out float top, out float right, out float bottom)
        {
            float pivotX = o.pivotAsAnchor ? o.pivotX : 0f;
            float pivotY = o.pivotAsAnchor ? o.pivotY : 0f;
            float width = o.width;
            float height = o.height;
            if (width <= 0f && o is GTextField tf1) width = tf1.textWidth;
            if (height <= 0f && o is GTextField tf2) height = tf2.textHeight;
            left = o.x - width * pivotX;
            top = o.y - height * pivotY;
            right = left + width;
            bottom = top + height;
        }

        private static float ResolveNativeWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 108f;
            if (text.Length >= 4) return 140f; // "+100"
            if (text.Length >= 3) return 124f; // "+12", "+24"
            return 108f;                       // "+5", "+8"
        }

        private static TextFormat CloneMonsterNumberFormat(UI.UICom_AttrInfo info, int fontSize)
        {
            TextFormat src = null;
            try { src = info.txt_HP != null && !info.txt_HP.isDisposed ? info.txt_HP.textFormat : null; } catch { }
            if (src == null || string.IsNullOrEmpty(src.font))
            {
                try { src = info.txt_Name != null && !info.txt_Name.isDisposed ? info.txt_Name.textFormat : null; } catch { }
            }

            var fmt = new TextFormat();
            if (src != null)
            {
                fmt.font = src.font;
                fmt.italic = src.italic;
                fmt.letterSpacing = src.letterSpacing;
            }
            bool isTmp = PlayerSideHudStyle.IsTmpFont(fmt.font);
            fmt.size = fontSize;
            fmt.color = Color.white;
            fmt.bold = !isTmp;
            fmt.faceDilate = 0f;
            fmt.outline = PlayerSideHudStyle.TextOutlineWidth;
            fmt.outlineColor = Color.clear;
            fmt.outlineSoftness = 0f;
            fmt.underlaySoftness = 0f;
            fmt.shadowColor = Color.clear;
            fmt.shadowOffset = Vector2.zero;
            return fmt;
        }

        private static void PlayPulse(GComponent host, float startScale, float duration)
        {
            if (host == null || host.isDisposed || !host.visible) return;
            try
            {
                GTween.Kill(host, TweenPropType.Scale, false);
                host.SetScale(startScale, startScale);
                host.TweenScale(Vector2.one, duration).SetEase(EaseType.BackOut);
            }
            catch
            {
                host.SetScale(1f, 1f);
            }
        }

        private void HideBadge(long id)
        {
            Badge badge;
            if (_badges.TryGetValue(id, out badge))
            {
                _badges.Remove(id);
                DisposeBadge(badge);
            }
        }

        private void HideAll()
        {
            foreach (var badge in _badges.Values)
            {
                if (badge.Host != null && !badge.Host.isDisposed) badge.Host.visible = false;
            }
        }

        private void ClearBadges()
        {
            foreach (var badge in _badges.Values) DisposeBadge(badge);
            _badges.Clear();
        }

        private static void DisposeBadge(Badge badge)
        {
            if (badge?.Host == null) return;
            try { GTween.Kill(badge.Host, false); } catch { }
            try
            {
                if (badge.Host.parent != null) badge.Host.parent.RemoveChild(badge.Host, true);
                else if (!badge.Host.isDisposed) badge.Host.Dispose();
            }
            catch { }
            badge.Host = null;
        }

        private static BattleLogic CurrentBattle()
        {
            try { return SimpleSingletonProvider<GameLogicManager>.inst?.battle; }
            catch { return null; }
        }

        private static UI.UICom_AttrInfo AttrInfoOf(BattlePlayerData data)
        {
            try
            {
                var character = data.CharacterInst;
                var window = character != null ? character.window : null;
                var info = window != null ? window.Com_AttrInfo : null;
                return info != null && !info.isDisposed ? info : null;
            }
            catch { return null; }
        }

        private static int SafeHp(BattlePlayerData data)
        {
            try { return data.Property.HP != null ? data.Property.HP.Value : 0; }
            catch { return 0; }
        }

        private static int SafeHeroId(BattlePlayerData data)
        {
            try { return data.player?.Hero != null ? data.player.Hero.HeroId : 0; }
            catch { return 0; }
        }

        private static int SafeConfigGold(int heroId)
        {
            if (heroId <= 0) return 0;
            try { return CharacterHandle.TryGetCharacterGold(heroId); }
            catch { }
            try
            {
                MonsterInfoConfigure info;
                if (StaticConfigure.Monster != null && StaticConfigure.Monster.InfoDict.TryGetValue(heroId, out info))
                    return info.Gold;
            }
            catch { }
            return 0;
        }

        private static int SafeLiveGold(BattlePlayerData data)
        {
            try
            {
                if (data.Property?.gold != null) return Math.Max(0, data.Property.gold.Value);
            }
            catch { }
            try
            {
                if (data.player?.Hero != null) return Math.Max(0, data.player.Hero.Gold);
            }
            catch { }
            return 0;
        }

        private static void ReadRawBuffs(BattlePlayerData data, List<CombatMath.TargetBuff> buffer)
        {
            buffer.Clear();
            try
            {
                var live = data.buffContainer?._buffDict;
                if (live != null)
                {
                    foreach (var pair in live)
                    {
                        var b = pair.Value;
                        if (b == null) continue;
                        buffer.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                    }
                    return;
                }
            }
            catch { }

            try
            {
                var heroBuffs = data.player?.Hero?.Buffs;
                if (heroBuffs != null)
                {
                    foreach (var pair in heroBuffs)
                    {
                        var b = pair.Value;
                        if (b == null) continue;
                        buffer.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                    }
                }
            }
            catch { }
        }

        private void WarnOnce(string message)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", message);
        }
    }
}
