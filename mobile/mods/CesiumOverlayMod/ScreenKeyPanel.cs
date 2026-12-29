using System;
using CesiumAndroid;
using FairyGUI;
using UnityEngine;

namespace CesiumOverlayMod
{
    public sealed partial class OverlayController
    {
        private ScreenKey keyDraft, editingKey;
        private bool resetKeyScroll;
        private static readonly string[] MainKeys = (
            "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z " +
            "Alpha0 Alpha1 Alpha2 Alpha3 Alpha4 Alpha5 Alpha6 Alpha7 Alpha8 Alpha9 " +
            "F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 " +
            "Space Escape Tab Return LeftArrow UpArrow DownArrow RightArrow BackQuote Backspace Delete Insert Home End PageUp PageDown " +
            "Keypad0 Keypad1 Keypad2 Keypad3 Keypad4 Keypad5 Keypad6 Keypad7 Keypad8 Keypad9").Split(' ');

        private GComponent KeyButton(string label, string name, float x, float y, float w, Action action, bool on = false)
        {
            return Button(body, label, "keys." + name, x, y, w, Px(38), () => Run(action),
                on ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                on ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
        }

        private float KeyLine(string label, float y)
        {
            Text(body, label, Font(13), 0, y, body.width, Px(24), OverlayTheme.OnSurfaceVariant);
            return y + Px(28);
        }

        private bool CanAddKey()
        {
            if (screenKeys.Keys.Count < ScreenKeyOptions.Limit) return true;
            KeyToast("最多保存 24 个按键，请先移除一个");
            return false;
        }

        private void RenderScreenKeys()
        {
            if (keyReadFailed)
            {
                KeyLine("无法读取按键设置，已保留原文件", 0);
                KeyButton("重新读取", "retry", 0, Px(32), body.width, () =>
                {
                    keyReadFailed = false;
                    screenKeys = null;
                    RefreshScreenBindings(true);
                });
                return;
            }
            if (keyDraft != null) { RenderKeyEditor(); return; }
            float w = body.width, toggle = Px(64);
            Text(body, "在屏幕上显示按键", Font(15), 0, 0, w - toggle, Px(38));
            KeyButton(screenKeys.Visible ? "开" : "关", "visible", w - toggle, 0, toggle, () =>
            {
                screenKeys.Visible = !screenKeys.Visible;
                SaveScreenKeys();
            }, screenKeys.Visible);
            float y = KeyLine("按键不透明度", Px(46));
            float cell = (w - Px(18)) / 4;
            int index = 0;
            foreach (int value in new[] { 30, 50, 70, 100 })
            {
                KeyButton(value + "%", "opacity." + value, index++ * (cell + Px(6)), y, cell,
                    () => { screenKeys.Opacity = value / 100f; SaveScreenKeys(); },
                    Mathf.Abs(screenKeys.Opacity - value / 100f) < .01f);
            }
            y += Px(48);
            if (screenKeys.Keys.Count == 0) y = KeyLine("打开下方开关，或点「添加按键」开始。", y);
            if (screenKeys.Keys.Count >= ScreenKeyOptions.Limit) y = KeyLine("已保存 24 个按键，移除一个后可继续添加。", y);
            y = KeyLine("模组的按键", y);
            y = KeyLine("要指着目标的按键（如集火）：先点目标，再点按键。", y - Px(4));
            foreach (var row in keyBindings)
                y = RenderKeyRow(screenKeys.Keys.Find(row.Matches), row, y);
            foreach (var key in screenKeys.Keys)
                if (!key.Custom && !keyBindings.Exists(b => b.Matches(key)))
                    y = RenderKeyRow(key, new ScreenBinding { Mod = key.Mod, Field = key.Id,
                        Label = key.Id, Chord = "", Reason = "模组或按键不可用，设置已保留" }, y);
            if (keyBindings.Count == 0 && !screenKeys.Keys.Exists(k => !k.Custom))
                y = KeyLine("暂无可用的模组按键", y);
            y = KeyLine("自定义按键", y + Px(8));
            KeyButton("添加按键", "add", 0, y, w, () => { if (CanAddKey()) EditKey(null); }, true);
            y += Px(46);
            foreach (var key in screenKeys.Keys)
                if (key.Custom) y = RenderKeyRow(key, null, y);
        }

        private float RenderKeyRow(ScreenKey key, ScreenBinding row, float y)
        {
            string chord = row?.Chord ?? key.Chord;
            string reason = row?.Reason;
            if (row == null && !VirtualKeyboard.TryParse(chord, out _)) reason = "按键无效，请重新选择";
            if (string.IsNullOrWhiteSpace(chord) || chord.Trim().Equals("None", StringComparison.OrdinalIgnoreCase))
                chord = "未绑定";
            string title = row == null ? (key.Note.Length == 0 ? "自定义" : key.Note)
                : ModCatalog.Name(row.Mod, AndroidApi.GetModName(row.Mod)) + " · " + row.Label;
            float w = body.width, toggle = Px(64);
            string source = key?.Source ?? row.Mod + "." + row.Field;
            Text(body, title, Font(14), 0, y, w - toggle - Px(6), Px(24));
            string detail = "[" + ScreenKey.Short(chord) + "] " + (reason ?? (row == null ? "" : key?.Note));
            Text(body, detail, Font(13), 0, y + Px(24), w - toggle - Px(6), Px(22), OverlayTheme.OnSurfaceVariant);
            bool on = key?.Enabled == true;
            var button = KeyButton(on ? "开" : "关", "toggle." + source, w - toggle, y + Px(4), toggle, () =>
            {
                if (key == null)
                {
                    if (!CanAddKey()) return;
                    var added = new ScreenKey { Mod = row.Mod, Id = row.Field, Note = ScreenKey.Caption(row.Label) };
                    if (!PlaceKey(added)) return;
                    screenKeys.Keys.Add(added);
                }
                else key.Enabled = !key.Enabled;
                SaveScreenKeys();
            }, on);
            if (!on && reason != null) { button.touchable = false; button.alpha = .5f; }
            y += Px(52);
            if (key == null) return y;
            float cell = (w - Px(12)) / 3;
            KeyButton(key.Custom ? "编辑" : "改备注", "edit." + source, 0, y, cell, () => EditKey(key));
            KeyButton("恢复位置", "reset." + source, cell + Px(6), y, cell,
                () => { if (PlaceKey(key)) SaveScreenKeys(); });
            KeyButton(key.Custom ? "删除" : "移除", "remove." + source, 2 * (cell + Px(6)), y, cell,
                () => { screenKeys.Keys.Remove(key); SaveScreenKeys(); });
            return y + Px(48);
        }

        private void EditKey(ScreenKey key)
        {
            editingKey = key;
            keyDraft = key == null ? new ScreenKey { Id = Guid.NewGuid().ToString("N"), Chord = "X" }
                : new ScreenKey { Mod = key.Mod, Id = key.Id, Chord = key.Chord, Note = key.Note };
            resetKeyScroll = true;
        }

        private void RenderKeyEditor()
        {
            var draft = keyDraft;
            float w = body.width;
            float y = KeyLine("备注（选填，最多 8 个字）", 0);
            var field = RoundRect(body, w, Px(40), OverlayTheme.SurfaceContainer, Px(12));
            field.SetXY(0, y);
            var input = new GTextInput { singleLine = true, editable = true, keyboardInput = true,
                text = draft.Note, verticalAlign = VertAlignType.Middle };
            var format = input.textFormat;
            format.size = Font(15); format.color = OverlayTheme.OnSurface;
            input.textFormat = format;
            input.SetSize(w - Px(20), Px(40));
            input.SetXY(Px(10), y);
            input.onChanged.Add(() => draft.Note = input.text);
            body.AddChild(input);
            y += Px(48);
            float half = (w - Px(6)) / 2;
            KeyButton("取消", "cancel", 0, y, half, () => { keyDraft = null; ClearInlineEditor(); });
            KeyButton("保存", "save", half + Px(6), y, half, () =>
            {
                if (draft.Custom && !VirtualKeyboard.TryParse(draft.Chord, out _)) { KeyToast("请选择主键"); return; }
                draft.Note = ScreenKey.Caption(input.isDisposed ? draft.Note : input.text);
                if (editingKey == null)
                {
                    if (!CanAddKey() || !PlaceKey(draft)) return;
                    screenKeys.Keys.Add(draft);
                }
                else { editingKey.Note = draft.Note; editingKey.Chord = draft.Chord; }
                keyDraft = null;
                ClearInlineEditor();
                SaveScreenKeys();
            }, true);
            if (!draft.Custom) return;
            y = KeyLine("当前按键  " + ScreenKey.Short(draft.Chord), y + Px(48));
            string[] parts = draft.Chord.Split('+');
            string main = parts[parts.Length - 1];
            string[] modifiers = { "Ctrl", "Alt", "Shift" };
            float third = (w - Px(12)) / 3;
            for (int i = 0; i < modifiers.Length; i++)
            {
                string mod = modifiers[i];
                bool active = Array.IndexOf(parts, mod) >= 0;
                KeyButton(mod, mod, i * (third + Px(6)), y, third, () =>
                {
                    string prefix = "";
                    foreach (string name in modifiers)
                        if (name == mod ? !active : Array.IndexOf(parts, name) >= 0) prefix += name + "+";
                    draft.Chord = prefix + main;
                }, active);
            }
            y += Px(46);
            int columns = Mathf.Max(3, Mathf.FloorToInt((w + Px(6)) / Px(50)));
            float cell = (w + Px(6)) / columns;
            for (int i = 0; i < MainKeys.Length; i++)
            {
                string choice = MainKeys[i];
                KeyButton(ScreenKey.Short(choice), choice, i % columns * cell, y + i / columns * Px(44),
                    cell - Px(6), () => draft.Chord = draft.Chord.Substring(0, draft.Chord.LastIndexOf('+') + 1) + choice,
                    choice == main);
            }
        }
    }
}
