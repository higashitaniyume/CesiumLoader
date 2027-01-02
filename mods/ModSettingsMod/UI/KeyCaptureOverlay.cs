using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Inputs;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using ModSettingsMod.Core;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>
    /// 快捷键录制弹窗（PC 按键/侧键捕获；Android 提供预设快速点选）。
    /// 捕获期间优先级高于窗口 Esc 关闭，按 Esc 仅取消本次录制。
    /// </summary>
    internal sealed class KeyCaptureOverlay
    {
        private readonly GComponent _overlay;
        private readonly GGraph _scrim;
        private readonly GComponent _card;

        private string _modId;
        private string _fieldKey;
        private string _currentValue;
        private Action<string> _onPicked;
        private Action _onClosed;
        private bool _isOpen;
        private DateTime _openedAtUtc;

        internal bool IsOpen => _isOpen;

        internal KeyCaptureOverlay(GComponent parent)
        {
            _overlay = new GComponent { name = "modsettings.keycapture", visible = false, opaque = true, touchable = true };
            parent.AddChild(_overlay);

            _scrim = new GGraph { touchable = true };
            _scrim.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
            _scrim.onClick.Add((EventContext ctx) =>
            {
                ctx.StopPropagation();
                Close();
            });
            _overlay.AddChild(_scrim);

            _card = new GComponent { opaque = true, touchable = true };
            _card.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
            _overlay.AddChild(_card);
        }

        internal void Open(
            string modId,
            string fieldKey,
            string fieldDisplay,
            string currentValue,
            SettingsTheme theme,
            SettingsLocalization loc,
            float rootW,
            float rootH,
            Action<string> onPicked,
            Action onClosed)
        {
            _modId = modId;
            _fieldKey = fieldKey;
            _currentValue = string.IsNullOrWhiteSpace(currentValue) ? "None" : currentValue;
            _onPicked = onPicked;
            _onClosed = onClosed;
            _isOpen = true;
            _openedAtUtc = DateTime.UtcNow;

            Rebuild(theme, loc, rootW, rootH, fieldDisplay);
            _overlay.visible = true;
            if (_overlay.parent != null)
                _overlay.parent.SetChildIndex(_overlay, _overlay.parent.numChildren - 1);
        }

        internal void Close()
        {
            if (!_isOpen) return;
            _isOpen = false;
            _overlay.visible = false;
            if (!_card.isDisposed)
                _card.RemoveChildren(0, -1, true);
            var cb = _onClosed;
            _onClosed = null;
            _onPicked = null;
            cb?.Invoke();
        }

        /// <summary>PC 帧轮询捕获按下键；返回 true 表示本帧拦截了输入。</summary>
        internal bool TickInput(bool isTouchDevice)
        {
            if (!_isOpen || isTouchDevice) return false;

            if ((DateTime.UtcNow - _openedAtUtc).TotalMilliseconds < 120) return true;

            var keys = KeyCaptureMapper.CapturableKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                KeyCode key = keys[i];
                if (!InputService.IsKeyPressed(key)) continue;

                if (!KeyCaptureMapper.TryClassifyKey(key, out string normalized, out bool isCancel, out bool isClear))
                    continue;

                if (isCancel)
                {
                    Close();
                    return true;
                }

                string picked = isClear ? "None" : normalized;
                var cb = _onPicked;
                Close();
                cb?.Invoke(picked);
                return true;
            }
            return true;
        }

        private void Rebuild(SettingsTheme theme, SettingsLocalization loc, float rootW, float rootH, string fieldDisplay)
        {
            _overlay.SetXY(0f, 0f);
            _overlay.SetSize(rootW, rootH);
            _scrim.SetSize(rootW, rootH);
            _scrim.DrawRect(rootW, rootH, 0, Color.clear, new Color(0.06f, 0.04f, 0.12f, 0.58f));

            _card.RemoveChildren(0, -1, true);

            bool isTouch = theme.IsTouchDevice;
            float cardW = Mathf.Min(rootW * 0.88f, theme.TextPx(isTouch ? 620f : 540f));
            float cardH = theme.TextPx(isTouch ? 400f : 280f);
            _card.SetXY((rootW - cardW) * 0.5f, (rootH - cardH) * 0.5f);
            _card.SetSize(cardW, cardH);

            float radius = theme.Px(14f);
            UiWidgets.DrawRoundBox(_card, 0f, 0f, cardW, cardH, theme.WindowBg, radius, theme.WindowBorder, touchable: true);
            UiWidgets.DrawAccentStripe(_card, 1f, 1f, cardW - 2f, theme.Px(4f), theme, radius);

            float pad = theme.Px(20f);
            float innerW = cardW - pad * 2f;

            UiWidgets.Label(_card, loc.Get("key_capture_title") + "  ·  " + fieldDisplay,
                theme.Font(21), pad, theme.TextPx(16f), innerW, theme.TextPx(34f), theme.HeaderText, bold: true);

            float pillY = theme.TextPx(58f);
            float pillH = theme.TextPx(54f);
            UiWidgets.DrawRoundBox(_card, pad, pillY, innerW, pillH, theme.PillBg, pillH * 0.5f, theme.Primary);
            UiWidgets.Label(_card, "[ " + _currentValue + " ]", theme.Font(22), pad, pillY, innerW, pillH,
                theme.Gold, AlignType.Center, VertAlignType.Middle, bold: true);

            var conflicts = KeyCaptureMapper.FindConflicts(_modId, _fieldKey, _currentValue, ModRegistry.All, loc.Language);
            float hintY = pillY + pillH + theme.Px(12f);
            if (conflicts.Count > 0)
            {
                var parts = new List<string>(conflicts.Count);
                for (int i = 0; i < conflicts.Count; i++)
                    parts.Add(conflicts[i].ModName + "." + conflicts[i].FieldKey);
                string msg = loc.Format("key_conflict", _currentValue, string.Join(", ", parts.ToArray()));
                UiWidgets.Label(_card, msg, theme.Font(15), pad, hintY, innerW, theme.TextPx(28f), theme.StatusWarningText);
                hintY += theme.TextPx(28f);
            }

            if (isTouch)
            {
                UiWidgets.Label(_card, loc.Get("key_android_hint"),
                    theme.Font(15), pad, hintY, innerW, theme.TextPx(28f), theme.TrayTextSecondary);
                float gridY = hintY + theme.TextPx(34f);
                var presets = KeyCaptureMapper.AndroidPresets;
                int cols = 6;
                float gap = theme.Px(6f);
                float cellW = (innerW - gap * (cols - 1)) / cols;
                float cellH = theme.TextPx(40f);
                for (int i = 0; i < presets.Length; i++)
                {
                    int row = i / cols;
                    int col = i % cols;
                    string keyName = presets[i];
                    bool active = string.Equals(keyName, _currentValue, StringComparison.OrdinalIgnoreCase);
                    UiWidgets.Button(_card, keyName,
                        pad + col * (cellW + gap), gridY + row * (cellH + gap), cellW, cellH,
                        theme.Font(15),
                        active ? theme.Primary : theme.PillBg,
                        theme.OnPrimary,
                        theme.Px(8f),
                        () =>
                        {
                            var cb = _onPicked;
                            Close();
                            cb?.Invoke(keyName);
                        },
                        active ? (Color?)theme.Primary : theme.PillBorder,
                        bold: active,
                        stopTouchBegin: true);
                }
            }
            else
            {
                UiWidgets.Label(_card, loc.Get("key_capture_hint"),
                    theme.Font(16), pad, hintY, innerW, theme.TextPx(54f), theme.TrayTextSecondary,
                    singleLine: false, shrink: false);
            }

            float btnW = theme.TextPx(120f);
            float btnH = theme.TextPx(40f);
            float btnY = cardH - pad - btnH;
            UiWidgets.Button(_card, loc.Get("clear"), pad, btnY, btnW, btnH, theme.Font(16),
                theme.PillBg, theme.PillText, btnH * 0.5f,
                () =>
                {
                    var cb = _onPicked;
                    Close();
                    cb?.Invoke("None");
                }, theme.PillBorder, stopTouchBegin: true);

            UiWidgets.Button(_card, loc.Get("cancel"), cardW - pad - btnW, btnY, btnW, btnH, theme.Font(16),
                theme.HeaderBtnBg, theme.HeaderBtnText, btnH * 0.5f, Close, theme.HeaderBtnBorder, stopTouchBegin: true);
        }
    }
}
