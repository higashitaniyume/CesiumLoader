using System;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 照（HeroId 124）PVE【降神】追击攻击读数，显示在右下角发动技能按钮的正上方。
    ///
    /// 计算口径（反编译与对局日志核对）：
    ///   追击攻击 = 照实时面板攻击 + 【狐光】层数（狐光为 0 层时不触发追击）
    ///   追击伤害 = max(1, 追击攻击 - 目标面板防御) + 目标持续受伤修正（不含防御骰与筹码加攻）
    ///
    /// 仅在 PVE 对局中显示（PVP 照 12401 无追击机制）；锚点与梅加斯覆盖层一致，
    /// 因角色互斥（124 vs 122），两者不会同时显示。只读，不发送任何指令。
    /// </summary>
    internal sealed class ZhaoPursuitOverlay
    {
        private const float TickInterval = 0.1f;
        private const float AnchorGap = 4f;
        private const float EdgePad = 4f;

        private static readonly Color32 TotalColor = new Color32(0xFF, 0xD2, 0x4A, 0xFF);
        private static readonly Color32 AtkColor = new Color32(0x7F, 0xD4, 0xFF, 0xFF);
        private static readonly Color32 FoxColor = new Color32(0xFF, 0x9A, 0x5A, 0xFF);
        private static readonly Color32 TargetColor = new Color32(0x5A, 0xE3, 0x7A, 0xFF);
        private static readonly Color32 LabelColor = new Color32(0xA9, 0xB4, 0xC3, 0xFF);

        private UI.UIHandCardPanel _panel;
        private GComponent _anchor;
        private GComponent _box;
        private GGraph _bg;
        private GTextField[] _titleParts;
        private GTextField[] _detailParts;
        private GTextField _zero;
        private GTextField _descentTag;
        private bool _enabled = true;
        private bool _started;
        private bool _warned;
        private float _lastWidth = -1f;
        private float _lastHeight = -1f;
        private int _lastTitleSize;
        private int _autoSize;
        private string _shownKey;
        private double _offsetX;
        private double _offsetY;
        private double _fontSize;

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        /// <summary>开关只改标记：配置热重载可能来自后台线程，真正的隐藏发生在主线程刷新里。</summary>
        public void SetEnabled(bool enabled) { _enabled = enabled; }

        /// <summary>配置热重载时同步字号/偏移(下一次刷新生效)。fontSize&lt;=0 表示自动跟随 HUD 字号。</summary>
        public void SetLayout(double fontSize, double offsetX, double offsetY)
        {
            _fontSize = fontSize;
            _offsetX = offsetX;
            _offsetY = offsetY;
            ApplyFontSize();
        }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            Reset();
        }

        private void Reset()
        {
            if (_box != null)
            {
                try
                {
                    if (_box.parent != null) _box.parent.RemoveChild(_box, true);
                    else if (!_box.isDisposed) _box.Dispose();
                }
                catch { }
            }
            _panel = null;
            _anchor = null;
            _box = null;
            _bg = null;
            _titleParts = null;
            _detailParts = null;
            _zero = null;
            _descentTag = null;
            _lastWidth = -1f;
            _lastHeight = -1f;
            _lastTitleSize = 0;
            _autoSize = 0;
            _shownKey = null;
        }

        private void Hide()
        {
            if (_box != null && !_box.isDisposed) _box.visible = false;
        }

        private void Refresh(object unused)
        {
            try
            {
                if (!_enabled) { Hide(); return; }

                Players.MatchInfo match;
                if (!Players.TryGetMatch(out match) || !match.IsPve) { Hide(); return; }

                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || gm.battle == null) { Reset(); return; }

                var self = gm.battle.GetSelfPlayerData();
                if (self?.player?.Hero == null || self.player.Hero.HeroId != CombatMath.ZhaoHeroId)
                {
                    Hide();
                    return;
                }

                var panel = FindPanel(gm);
                if (panel == null || panel.com_Skill == null || panel.com_Skill.isDisposed)
                {
                    Reset();
                    return;
                }

                if (!ReferenceEquals(panel, _panel) || !ReferenceEquals(panel.com_Skill, _anchor) ||
                    _box == null || _box.isDisposed || _box.parent != panel)
                {
                    Reset();
                    _panel = panel;
                    _anchor = panel.com_Skill;
                    if (!Build(panel)) return;
                }

                long zhaoId = self.player.Id;
                int zhaoAtk = ModEntry.PanelAtkOf(zhaoId);
                int fox = CombatMath.FoxLightStacks(ModEntry.TargetBuffsOf(zhaoId));
                int pursuitAtk = CombatMath.ZhaoPursuitAttack(zhaoAtk, fox);
                string descentTarget = FindDescentTargetNick(zhaoId);

                UpdateText(zhaoAtk, fox, pursuitAtk, descentTarget);
                Layout(panel);
                _box.visible = panel.visible && _anchor.visible;
            }
            catch (Exception e)
            {
                Hide();
                WarnOnce(e);
            }
        }

        private static string FindDescentTargetNick(long zhaoId)
        {
            try
            {
                foreach (var pd in Players.All())
                {
                    if (pd?.player == null || pd.player.Id == zhaoId) continue;
                    if (pd.characterType == CharacterType.Monster) continue;
                    if (!CombatMath.HasDivineDescent(ModEntry.TargetBuffsOf(pd.player.Id))) continue;
                    string nick = Players.SafeNick(pd);
                    return string.IsNullOrEmpty(nick) ? ("P" + pd.player.Id) : nick;
                }
            }
            catch { }
            return null;
        }

        private static UI.UIHandCardPanel FindPanel(GameLogicManager gm)
        {
            try
            {
                var panel = gm != null && gm.battle != null && gm.battle.handCard != null
                    ? gm.battle.handCard.UIObject
                    : null;
                if (panel == null || panel.isDisposed || panel.parent == null) return null;
                return panel;
            }
            catch { return null; }
        }

        private bool Build(UI.UIHandCardPanel panel)
        {
            try
            {
                TextFormat source = null;
                try { if (panel.txt_CardState != null) source = panel.txt_CardState.textFormat; }
                catch { }
                if (source == null)
                {
                    try
                    {
                        var skillButton = panel.com_Skill != null ? panel.com_Skill.btn_Skill : null;
                        var skillText = skillButton != null ? skillButton.GetTextField() : null;
                        if (skillText != null) source = skillText.textFormat;
                    }
                    catch { }
                }

                int baseSize = 20;
                if (source != null && source.size > 0)
                    baseSize = Mathf.Clamp(source.size - 2, 14, 48);
                _autoSize = baseSize;
                int titleSize = ResolveFontSize(baseSize);
                int detailSize = titleSize;
                _lastTitleSize = titleSize;

                var box = new GComponent { name = "cesium-zhao-pursuit", touchable = false, opaque = false };
                var bg = new GGraph { touchable = false };
                box.AddChild(bg);

                _titleParts = new[]
                {
                    CreateText(box, "照 追击攻击", titleSize, Color.white, true, source),
                    CreateText(box, "0", titleSize, TotalColor, true, source),
                };
                _detailParts = new[]
                {
                    CreateText(box, "攻", detailSize, LabelColor, false, source),
                    CreateText(box, "0", detailSize, AtkColor, true, source),
                    CreateText(box, " + 狐光", detailSize, LabelColor, false, source),
                    CreateText(box, "0", detailSize, FoxColor, true, source),
                };
                _zero = CreateText(box, "狐光0层 · 无法追击", detailSize, LabelColor, false, source);
                _zero.visible = false;
                _descentTag = CreateText(box, string.Empty, detailSize, TargetColor, true, source);
                _descentTag.visible = false;

                panel.AddChild(box);
                _box = box;
                _bg = bg;
                return true;
            }
            catch (Exception e)
            {
                WarnOnce(e);
                return false;
            }
        }

        private void UpdateText(int zhaoAtk, int fox, int pursuitAtk, string descentTarget)
        {
            string key = zhaoAtk + "|" + fox + "|" + pursuitAtk + "|" + (descentTarget ?? string.Empty);
            if (key == _shownKey) return;
            _shownKey = key;
            if (_titleParts == null || _detailParts == null || _zero == null || _descentTag == null) return;

            bool canPursuit = fox > 0;
            SetText(_titleParts[1], pursuitAtk.ToString());
            SetColor(_titleParts[1], canPursuit ? (Color)TotalColor : (Color)LabelColor);

            for (int i = 0; i < _detailParts.Length; i++)
                if (_detailParts[i] != null) _detailParts[i].visible = canPursuit;
            _zero.visible = !canPursuit;

            if (canPursuit)
            {
                SetText(_detailParts[1], zhaoAtk.ToString());
                SetText(_detailParts[3], fox.ToString());
            }

            if (!string.IsNullOrEmpty(descentTarget))
            {
                SetText(_descentTag, " · 降神:" + descentTarget);
                _descentTag.visible = true;
            }
            else
            {
                _descentTag.visible = false;
            }
        }

        private static void SetText(GTextField field, string text)
        {
            if (field != null && !field.isDisposed) field.text = text;
        }

        private static void SetColor(GTextField field, Color color)
        {
            try
            {
                if (field == null || field.isDisposed) return;
                var format = field.textFormat;
                if (format == null || format.color.Equals(color)) return;
                format.color = color;
                field.textFormat = format;
            }
            catch { }
        }

        private void Layout(UI.UIHandCardPanel panel)
        {
            if (_box == null || _box.isDisposed || _anchor == null ||
                _titleParts == null || _detailParts == null || _zero == null || _descentTag == null) return;

            float baseSize = _lastTitleSize > 0 ? _lastTitleSize : 18f;
            float pad = Mathf.Max(5f, baseSize * 0.34f);
            float gap = Mathf.Max(1f, baseSize * 0.12f);

            float titleX = pad;
            float titleWidth = 0f;
            float titleHeight = 0f;
            for (int i = 0; i < _titleParts.Length; i++)
            {
                var part = _titleParts[i];
                if (part == null || part.isDisposed || !part.visible) continue;
                part.SetXY(titleX, pad);
                titleX += part.width;
                if (i == 0) titleX += Mathf.Max(2f, baseSize * 0.12f);
                titleWidth = Mathf.Max(titleWidth, titleX - pad);
                titleHeight = Mathf.Max(titleHeight, part.height);
            }

            float detailY = pad + titleHeight + gap;
            float detailX = pad;
            float detailWidth = 0f;
            float detailHeight = 0f;
            for (int i = 0; i < _detailParts.Length; i++)
            {
                var part = _detailParts[i];
                if (part == null || part.isDisposed || !part.visible) continue;
                part.SetXY(detailX, detailY);
                detailX += part.width;
                detailWidth = Mathf.Max(detailWidth, detailX - pad);
                detailHeight = Mathf.Max(detailHeight, part.height);
            }
            if (_zero.visible)
            {
                _zero.SetXY(detailX, detailY);
                detailX += _zero.width;
                detailWidth = Mathf.Max(detailWidth, detailX - pad);
                detailHeight = Mathf.Max(detailHeight, _zero.height);
            }
            if (_descentTag.visible)
            {
                _descentTag.SetXY(detailX, detailY);
                detailX += _descentTag.width;
                detailWidth = Mathf.Max(detailWidth, detailX - pad);
                detailHeight = Mathf.Max(detailHeight, _descentTag.height);
            }

            float width = Mathf.Max(titleWidth, detailWidth) + pad * 2f;
            float height = titleHeight + gap + detailHeight + pad * 2f;
            if (Math.Abs(width - _lastWidth) > 0.01f || Math.Abs(height - _lastHeight) > 0.01f)
            {
                _lastWidth = width;
                _lastHeight = height;
                _box.SetSize(width, height);
                _bg.DrawRect(width, height, 1,
                    new Color(0f, 0f, 0f, 0f), new Color(0.02f, 0.03f, 0.05f, 0.84f));
            }

            float x = _anchor.x + (_anchor.width - width) * 0.5f;
            float y = _anchor.y - height - AnchorGap;

            float panelWidth = panel.width;
            if (panelWidth > 0f && x + width > panelWidth - EdgePad)
                x = panelWidth - width - EdgePad;
            if (x < EdgePad) x = EdgePad;
            if (y < EdgePad) y = EdgePad;

            x += (float)_offsetX;
            y += (float)_offsetY;

            _box.SetXY(x, y);
            if (_box.parent != null)
                _box.parent.SetChildIndex(_box, _box.parent.numChildren - 1);
        }

        private int ResolveFontSize(int autoSize)
        {
            if (_fontSize > 0)
                return Mathf.Clamp((int)Math.Round(_fontSize), 12, 48);
            return autoSize;
        }

        private void ApplyFontSize()
        {
            try
            {
                int size = ResolveFontSize(_autoSize > 0 ? _autoSize : _lastTitleSize);
                if (size <= 0) return;
                if (_lastTitleSize != size) _lastTitleSize = size;
                if (_titleParts != null)
                    for (int i = 0; i < _titleParts.Length; i++)
                        SetSize(_titleParts[i], size);
                if (_detailParts != null)
                    for (int i = 0; i < _detailParts.Length; i++)
                        SetSize(_detailParts[i], size);
                SetSize(_zero, size);
                SetSize(_descentTag, size);
                _lastWidth = -1f;
                _lastHeight = -1f;
            }
            catch { }
        }

        private static void SetSize(GTextField field, int size)
        {
            try
            {
                if (field == null || field.isDisposed) return;
                var format = field.textFormat;
                if (format == null) return;
                if (format.size == size) return;
                format.size = size;
                field.textFormat = format;
            }
            catch { }
        }

        private static GTextField CreateText(GComponent parent, string text, int size, Color color, bool bold, TextFormat source)
        {
            var field = new GTextField { touchable = false, autoSize = AutoSizeType.Both };
            field.textFormat = BuildFormat(source, size, color, bold);
            field.text = text;
            parent.AddChild(field);
            return field;
        }

        private static TextFormat BuildFormat(TextFormat source, int size, Color color, bool bold)
        {
            var format = new TextFormat();
            if (source != null) format.font = source.font;
            format.size = size;
            format.color = color;
            format.bold = bold;
            format.italic = false;
            format.underline = false;
            format.strikethrough = false;
            format.lineSpacing = 0;
            format.letterSpacing = 0;
            format.faceDilate = 0f;
            format.underlaySoftness = 0f;
            format.gradientColor = null;
            format.specialStyle = TextFormat.SpecialStyle.None;
            format.outline = 0f;
            format.outlineColor = Color.clear;
            format.outlineSoftness = 0f;
            format.shadowColor = Color.clear;
            format.shadowOffset = Vector2.zero;
            return format;
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "照追击伤害显示失败: " + e.Message);
        }
    }
}
