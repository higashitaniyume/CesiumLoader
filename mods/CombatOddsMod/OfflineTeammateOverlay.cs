using System;
using CesiumLoader.SDK.Logging;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 左上角玩家头像的掉线状态视觉增强（覆盖实时对局、回放与观战，与游戏原版断线图标同口径）：
    ///   1) 通过 com_Head.loader_Icon.grayed 将头像去色变黑白（不碰父级 com_Head.grayed，
    ///      与游戏原版倒地变灰完全正交，不会被 RefreshLife() 覆写，重连后自动回到原版倒地/正常态）；
    ///   2) 在头像底部边缘居中叠加一条同款漫画黑描边「离线」小条（多语言自适应，收在头像框内，零遮挡）；
    ///   3) 将昵称 txt_PlayerName 略微压暗为灰，重连/停用/离局时精准还原原始颜色与状态。
    /// </summary>
    internal sealed class OfflineTeammateOverlay
    {
        private const float TickInterval = 0.1f;

        private sealed class OfflineBadge
        {
            private const float PadX = 12f;

            private readonly GComponent _host;
            private readonly GComponent _inner;
            private readonly GImage _nativeFill;
            private readonly GImage _nativeBorder;
            private readonly GGraph _fallbackBg;
            private readonly GGraph _fallbackBorder;
            private readonly GTextField _text;
            private readonly bool _useNativeFrame;

            private float _appliedWidth = -1f;
            private string _appliedText;
            private int _appliedFontSize = -1;

            public GComponent Host => _host;
            public bool IsDisposed => _host == null || _host.isDisposed;

            private OfflineBadge(
                GComponent host,
                GComponent inner,
                GImage nativeFill,
                GImage nativeBorder,
                GGraph fallbackBg,
                GGraph fallbackBorder,
                GTextField text)
            {
                _host = host;
                _inner = inner;
                _nativeFill = nativeFill;
                _nativeBorder = nativeBorder;
                _fallbackBg = fallbackBg;
                _fallbackBorder = fallbackBorder;
                _text = text;
                _useNativeFrame = nativeFill != null && nativeBorder != null;
            }

            public static OfflineBadge Create(UI.UICom_PlayerInfo info)
            {
                if (info == null || info.isDisposed) return null;

                var host = new GComponent
                {
                    name = "cesium-offline-badge",
                    touchable = false,
                    opaque = false,
                    visible = false
                };
                host.SetPivot(0.5f, 0.5f, true);

                var inner = new GComponent
                {
                    name = "inner",
                    touchable = false,
                    opaque = false
                };
                inner.SetPivot(0.5f, 0.5f, true);
                host.AddChild(inner);

                GImage nativeFill = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeFillUrl);
                GImage nativeBorder = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeBorderUrl);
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

                var text = new GTextField
                {
                    name = "label",
                    touchable = false,
                    autoSize = AutoSizeType.None,
                    align = AlignType.Center,
                    verticalAlign = VertAlignType.Middle
                };
                text.textFormat = CloneBadgeTextFormat(info, 28);
                inner.AddChild(text);

                info.AddChild(host);
                return new OfflineBadge(host, inner, nativeFill, nativeBorder, fallbackBg, fallbackBorder, text);
            }

            public void Apply(UI.UICom_PlayerInfo info, SideBadgeLayout layout, SideBadgePalette palette, string labelText)
            {
                if (IsDisposed) return;

                string textValue = labelText ?? string.Empty;
                int fontSize = ResolveFontSize(textValue);

                if (_useNativeFrame)
                {
                    _nativeFill.color = ToColor(palette.FillTint);
                    _nativeBorder.color = Color.white;
                }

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
                        DrawFallback(w, h, palette);
                    }

                    _text.SetPosition(PadX, 0f, 0f);
                    _text.SetSize(Math.Max(24f, w - PadX * 2f), h);
                }

                if (_appliedFontSize != fontSize)
                {
                    _appliedFontSize = fontSize;
                    var fmt = _text.textFormat;
                    if (fmt != null)
                    {
                        fmt.size = fontSize;
                        _text.textFormat = fmt;
                    }
                }

                if (!string.Equals(_appliedText, textValue, StringComparison.Ordinal))
                {
                    _appliedText = textValue;
                    _text.text = textValue;
                }
                _text.color = ToColor(palette.TextColor);

                _host.SetPosition(layout.CenterX, layout.CenterY, 0f);
                EnsureAboveHead(info);
            }

            private void EnsureAboveHead(UI.UICom_PlayerInfo info)
            {
                if (_host.parent == null || info == null || info.com_Head == null) return;
                try
                {
                    int headIdx = _host.parent.GetChildIndex(info.com_Head);
                    int myIdx = _host.parent.GetChildIndex(_host);
                    int minIdx = Math.Max(headIdx + 1, 20);
                    int topIdx = _host.parent.numChildren - 1;
                    if (myIdx >= 0 && myIdx < Math.Min(minIdx, topIdx))
                    {
                        _host.parent.SetChildIndex(_host, topIdx);
                    }
                }
                catch { }
            }

            public void SetVisible(bool visible, bool pulseOnReveal)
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
                if (pulseOnReveal && !wasVisible)
                {
                    try
                    {
                        GTween.Kill(_host, TweenPropType.Scale, false);
                        _host.SetScale(0.84f, 0.84f);
                        _host.TweenScale(Vector2.one, 0.20f).SetEase(EaseType.BackOut);
                    }
                    catch
                    {
                        _host.SetScale(1f, 1f);
                    }
                }
            }

            public void Dispose()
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

            private void DrawFallback(float width, float height, SideBadgePalette palette)
            {
                if (_fallbackBorder == null || _fallbackBg == null) return;
                float r = height * 0.46f;
                float[] outerCorners = { r, r, r, r };
                float[] innerCorners = { r - 2f, r - 2f, r - 2f, r - 2f };

                _fallbackBorder.SetPosition(0f, 0f, 0f);
                _fallbackBorder.SetSize(width, height);
                _fallbackBorder.DrawRoundRect(width, height, ToColor(palette.FallbackBorder), outerCorners);

                _fallbackBg.SetPosition(2f, 2f, 0f);
                _fallbackBg.SetSize(width - 4f, height - 4f);
                _fallbackBg.DrawRoundRect(width - 4f, height - 4f, ToColor(palette.FallbackBg), innerCorners);
            }

            private static int ResolveFontSize(string text)
            {
                if (string.IsNullOrEmpty(text) || text.Length <= 2) return 30;
                if (text.Length <= 4) return 26;
                return 24;
            }

            private static TextFormat CloneBadgeTextFormat(UI.UICom_PlayerInfo info, int fontSize)
            {
                // 优先克隆玩家昵称字体，缺失时回退 UIConfig.defaultFont（不回退到缺中文的纯数字字体）
                TextFormat src = null;
                try { src = info.txt_PlayerName != null ? info.txt_PlayerName.textFormat : null; } catch { }

                var format = new TextFormat();
                if (src != null)
                {
                    format.CopyFrom(src);
                }
                if (string.IsNullOrEmpty(format.font))
                {
                    try { format.font = UIConfig.defaultFont; } catch { }
                }
                format.size = fontSize;
                format.bold = true;
                format.outline = 2.4f;
                format.outlineColor = Color.black;
                return format;
            }
        }

        private sealed class SlotState
        {
            public UI.UICom_PlayerInfo Info;
            public GLoader HeadLoader;
            public GTextField NameField;
            public OfflineBadge Badge;
            public long PlayerId;
            public bool AppliedOffline;
            public bool HasSavedNameStyle;
            public Color SavedNameColor;
            public float SavedNameAlpha = 1f;
        }

        private const float OfflineNameAlphaScale = 0.62f;

        private readonly SlotState[] _slots = new SlotState[4];
        private readonly UI.UIBattleInfo_Button_PlayerInfo[] _slotBuffer = new UI.UIBattleInfo_Button_PlayerInfo[4];
        private UI.UIBattleInfoPanel _panel;
        private bool _enabled = true;
        private bool _started;
        private bool _warned;

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
        }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            Reset();
        }

        private void Reset()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                DisposeSlot(i);
                _slotBuffer[i] = null;
            }
            _panel = null;
        }

        private void RestoreAllVisuals()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                RestoreSlotVisuals(_slots[i]);
            }
        }

        private void DisposeSlot(int index)
        {
            var state = _slots[index];
            if (state == null) return;
            RestoreSlotVisuals(state);
            if (state.Badge != null)
            {
                state.Badge.Dispose();
                state.Badge = null;
            }
            _slots[index] = null;
        }

        private static void RestoreSlotVisuals(SlotState state)
        {
            if (state == null) return;
            if (state.AppliedOffline)
            {
                try
                {
                    if (state.HeadLoader != null && !state.HeadLoader.isDisposed)
                    {
                        state.HeadLoader.grayed = false;
                    }
                }
                catch { }
                try
                {
                    if (state.NameField != null && !state.NameField.isDisposed && state.HasSavedNameStyle)
                    {
                        state.NameField.color = state.SavedNameColor;
                        state.NameField.alpha = state.SavedNameAlpha;
                    }
                }
                catch { }
                state.AppliedOffline = false;
            }
            if (state.Badge != null && !state.Badge.IsDisposed)
            {
                state.Badge.SetVisible(false, pulseOnReveal: false);
            }
        }

        private void Refresh(object unused)
        {
            try
            {
                if (!_enabled)
                {
                    RestoreAllVisuals();
                    return;
                }

                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || gm.battle == null)
                {
                    Reset();
                    return;
                }

                if (_panel == null || _panel.isDisposed || _panel.parent == null)
                {
                    SharedPanelLocator.Invalidate();
                    Reset();
                    _panel = SharedPanelLocator.Get();
                }
                if (_panel == null) return;

                var container = _panel.com_BattlePlayer != null ? _panel.com_BattlePlayer.com_Container : null;
                if (container == null) return;

                bool hudVisible = _panel.visible && _panel.scaleX != 0f && _panel.scaleY != 0f
                    && _panel.com_BattlePlayer.visible
                    && _panel.com_BattlePlayer.scaleX != 0f && _panel.com_BattlePlayer.scaleY != 0f
                    && container.scaleX != 0f && container.scaleY != 0f;

                bool isReplayOrWatcher = SkillCooldownTracker.IsReplayOrWatcher();

                BattlePlayerData selfData = null;
                if (!isReplayOrWatcher)
                {
                    try { selfData = gm.battle.GetSelfPlayerData(); } catch { }
                }
                bool hasSelf = selfData != null && selfData.player != null;
                long selfId = hasSelf ? selfData.player.Id : 0L;

                string badgeText = OfflineTeammateRules.ResolveBadgeText(ReadLanguageName());

                _slotBuffer[0] = container.com_Player_1;
                _slotBuffer[1] = container.com_Player_2;
                _slotBuffer[2] = container.com_Player_3;
                _slotBuffer[3] = container.com_Player_4;

                for (int i = 0; i < _slotBuffer.Length; i++)
                {
                    try
                    {
                        RefreshSlot(i, _slotBuffer[i], hudVisible, hasSelf, selfId, isReplayOrWatcher, badgeText);
                    }
                    catch (Exception e)
                    {
                        RestoreSlotVisuals(_slots[i]);
                        WarnOnce(e);
                    }
                }
            }
            catch (Exception e)
            {
                RestoreAllVisuals();
                WarnOnce(e);
            }
        }

        private void RefreshSlot(
            int index,
            UI.UIBattleInfo_Button_PlayerInfo slot,
            bool hudVisible,
            bool hasSelf,
            long selfId,
            bool isReplayOrWatcher,
            string badgeText)
        {
            var playerData = slot != null ? slot.PlayerData : null;
            var roomPlayer = playerData != null ? playerData.player : null;
            var property = playerData != null ? playerData.Property : null;
            var info = slot != null ? slot.com_player as UI.UICom_PlayerInfo : null;

            if (roomPlayer == null || info == null || info.isDisposed
                || (property == null && info.isOnline == null))
            {
                RestoreSlotVisuals(_slots[index]);
                return;
            }

            GLoader headLoader = info.com_Head != null ? info.com_Head.loader_Icon : null;
            GTextField nameField = info.txt_PlayerName;
            long playerId = roomPlayer.Id;

            var state = _slots[index];
            if (state != null && (!ReferenceEquals(state.Info, info)
                || !ReferenceEquals(state.HeadLoader, headLoader)
                || !ReferenceEquals(state.NameField, nameField)
                || state.PlayerId != playerId))
            {
                DisposeSlot(index);
                state = null;
            }

            bool isOnline = ReadIsOnline(property, info);
            bool isSelf = (hasSelf && playerId == selfId) || SafeIsSelf(playerId);
            bool isBot = false;
            try { isBot = roomPlayer.IsBot; } catch { }

            bool shouldMarkOffline = OfflineTeammateRules.ShouldMarkOffline(
                playerId: playerId,
                isOnline: isOnline,
                isSelf: isSelf,
                isBot: isBot,
                isReplayOrWatcher: isReplayOrWatcher);

            if (!shouldMarkOffline)
            {
                RestoreSlotVisuals(state);
                return;
            }

            if (state == null)
            {
                state = new SlotState
                {
                    Info = info,
                    HeadLoader = headLoader,
                    NameField = nameField,
                    PlayerId = playerId
                };
                _slots[index] = state;
            }

            bool justWentOffline = !state.AppliedOffline;

            // 1) 头像去色黑白：只改子节点 loader_Icon.grayed，与游戏倒地 com_Head.grayed 完全独立
            if (headLoader != null && !headLoader.isDisposed && !headLoader.grayed)
            {
                headLoader.grayed = true;
            }

            // 2) 名字压暗灰：同时调 color 与 alpha（兼容带 UBB 颜色标签的彩色昵称），首次进入时缓存原样式以便精确还原
            if (nameField != null && !nameField.isDisposed)
            {
                if (!state.HasSavedNameStyle)
                {
                    state.SavedNameColor = nameField.color;
                    state.SavedNameAlpha = nameField.alpha;
                    state.HasSavedNameStyle = true;
                }
                Color dimmed = ToColor(OfflineTeammateRules.OfflineNameColor);
                if (!ColorsEqual(nameField.color, dimmed))
                {
                    nameField.color = dimmed;
                }
                float dimmedAlpha = Math.Max(0.35f, state.SavedNameAlpha * OfflineNameAlphaScale);
                if (Math.Abs(nameField.alpha - dimmedAlpha) > 0.01f)
                {
                    nameField.alpha = dimmedAlpha;
                }
            }

            // 3) 头像下缘漫画描边「离线」小条
            if (state.Badge == null || state.Badge.IsDisposed || state.Badge.Host.parent != info)
            {
                if (state.Badge != null) state.Badge.Dispose();
                state.Badge = OfflineBadge.Create(info);
            }

            state.AppliedOffline = true;

            if (state.Badge != null && !state.Badge.IsDisposed)
            {
                MeasureHeadRect(info, out float hx, out float hy, out float hw, out float hh);
                var layout = OfflineTeammateRules.ComputeBadgeLayout(hx, hy, hw, hh, badgeText);
                state.Badge.Apply(info, layout, OfflineTeammateRules.OfflineBadgePalette, badgeText);

                bool show = hudVisible && slot.visible && info.visible;
                state.Badge.SetVisible(show, pulseOnReveal: justWentOffline);
            }
        }

        private static void MeasureHeadRect(
            UI.UICom_PlayerInfo info,
            out float x,
            out float y,
            out float width,
            out float height)
        {
            x = OfflineTeammateRules.DefaultHeadX;
            y = OfflineTeammateRules.DefaultHeadY;
            width = OfflineTeammateRules.DefaultHeadWidth;
            height = OfflineTeammateRules.DefaultHeadHeight;
            try
            {
                if (info != null && info.com_Head != null && info.com_Head.width > 40f && info.com_Head.height > 40f)
                {
                    x = info.com_Head.x;
                    y = info.com_Head.y;
                    width = info.com_Head.width;
                    height = info.com_Head.height;
                }
            }
            catch { }
        }

        private static bool ReadIsOnline(Core.Unit.BattleProperty property, UI.UICom_PlayerInfo info)
        {
            try
            {
                if (property != null && property.Online != null)
                {
                    return property.Online.Value;
                }
            }
            catch { }

            try
            {
                if (info != null && info.isOnline != null)
                {
                    return info.isOnline.selectedIndex == 0;
                }
            }
            catch { }

            return true;
        }

        private static bool SafeIsSelf(long playerId)
        {
            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                return gm != null && gm.account != null && gm.account.IsSelf(playerId);
            }
            catch
            {
                return false;
            }
        }

        private static string ReadLanguageName()
        {
            try
            {
                switch (GameSettings.languageType)
                {
                    case LanguageType.SimplifiedChinese: return "SimplifiedChinese";
                    case LanguageType.TraditionalChinese: return "TraditionalChinese";
                    case LanguageType.Japanese: return "Japanese";
                    case LanguageType.Korean: return "Korean";
                    case LanguageType.English: return "English";
                    default: return "SimplifiedChinese";
                }
            }
            catch
            {
                return "SimplifiedChinese";
            }
        }

        private static bool ColorsEqual(Color a, Color b)
        {
            return Math.Abs(a.r - b.r) < 0.004f
                && Math.Abs(a.g - b.g) < 0.004f
                && Math.Abs(a.b - b.b) < 0.004f
                && Math.Abs(a.a - b.a) < 0.004f;
        }

        private static Color ToColor(HudRgba c)
        {
            return new Color32(c.R, c.G, c.B, c.A);
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "离线队友头像提示显示失败: " + e.Message);
        }
    }
}
