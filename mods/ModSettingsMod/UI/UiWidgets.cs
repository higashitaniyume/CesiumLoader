using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using FairyGUI;
using FairyGUI.Utils;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>纯 FairyGUI 原生风格矢量控件工厂（复用游戏默认字体与点击音效）。</summary>
    internal static class UiWidgets
    {
        private static readonly FieldInfo NativeClipField =
            typeof(NAudioClip).GetField("nativeClip", BindingFlags.Instance | BindingFlags.Public);
        private static readonly MethodInfo PlayOneShotMethod = ResolvePlayOneShotMethod();

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void PlayClickSound()
        {
            try
            {
                if (UIConfig.buttonSound == null || NativeClipField == null || PlayOneShotMethod == null || Stage.inst == null)
                    return;
                object clip = NativeClipField.GetValue(UIConfig.buttonSound);
                if (clip != null)
                    PlayOneShotMethod.Invoke(Stage.inst, new[] { clip, (object)UIConfig.buttonSoundVolumeScale });
            }
            catch { }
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

        internal static GGraph DrawRoundBox(
            GComponent parent,
            float x,
            float y,
            float w,
            float h,
            Color fill,
            float radius,
            Color? border = null,
            bool touchable = false)
        {
            if (w < 2f) w = 2f;
            if (h < 2f) h = 2f;
            float r = Math.Max(0f, Math.Min(radius, Math.Min(w, h) * 0.5f));

            if (border.HasValue)
            {
                var outer = new GGraph { touchable = touchable };
                outer.SetXY(x, y);
                outer.SetSize(w, h);
                outer.DrawRoundRect(w, h, border.Value, new[] { r, r, r, r });
                parent.AddChild(outer);

                float iw = Math.Max(2f, w - 2f);
                float ih = Math.Max(2f, h - 2f);
                float ir = Math.Max(0f, r - 1f);
                var inner = new GGraph { touchable = false };
                inner.SetXY(x + 1f, y + 1f);
                inner.SetSize(iw, ih);
                inner.DrawRoundRect(iw, ih, fill, new[] { ir, ir, ir, ir });
                parent.AddChild(inner);
                return outer;
            }

            var graph = new GGraph { touchable = touchable };
            graph.SetXY(x, y);
            graph.SetSize(w, h);
            graph.DrawRoundRect(w, h, fill, new[] { r, r, r, r });
            parent.AddChild(graph);
            return graph;
        }

        internal static void DrawAccentStripe(
            GComponent parent,
            float x,
            float y,
            float w,
            float h,
            SettingsTheme theme,
            float topRadius = 0f)
        {
            if (w < 4f || h < 1f) return;
            float goldW = (float)Math.Round(w * 0.38f);
            float pinkW = Math.Max(2f, w - goldW);
            float tr = Math.Min(topRadius, h);

            var goldBar = new GGraph { touchable = false };
            goldBar.SetXY(x, y);
            goldBar.SetSize(goldW, h);
            goldBar.DrawRoundRect(goldW, h, theme.Gold, new[] { tr, 0f, 0f, 0f });
            parent.AddChild(goldBar);

            var pinkBar = new GGraph { touchable = false };
            pinkBar.SetXY(x + goldW, y);
            pinkBar.SetSize(pinkW, h);
            pinkBar.DrawRoundRect(pinkW, h, theme.Primary, new[] { 0f, tr, 0f, 0f });
            parent.AddChild(pinkBar);
        }

        internal static GTextField Label(
            GComponent parent,
            string text,
            int fontSize,
            float x,
            float y,
            float w,
            float h,
            Color color,
            AlignType align = AlignType.Left,
            VertAlignType valign = VertAlignType.Middle,
            bool bold = false,
            bool singleLine = true,
            bool shrink = true)
        {
            var tf = new GTextField
            {
                touchable = false,
                text = text ?? string.Empty,
                singleLine = singleLine,
                autoSize = shrink ? AutoSizeType.Shrink : AutoSizeType.None,
                align = align,
                verticalAlign = valign
            };
            var fmt = tf.textFormat;
            if (!string.IsNullOrEmpty(UIConfig.defaultFont))
                fmt.font = UIConfig.defaultFont;
            fmt.size = fontSize;
            fmt.color = color;
            fmt.bold = bold;
            fmt.outline = 0f;
            fmt.shadowOffset = Vector2.zero;
            tf.textFormat = fmt;
            tf.SetXY(x, y);
            tf.SetSize(Math.Max(4f, w), Math.Max(4f, h));
            parent.AddChild(tf);
            return tf;
        }

        internal static GComponent Button(
            GComponent parent,
            string labelText,
            float x,
            float y,
            float w,
            float h,
            int fontSize,
            Color bgColor,
            Color fgColor,
            float radius,
            Action onClick,
            Color? borderColor = null,
            bool enabled = true,
            bool bold = false,
            bool stopTouchBegin = false)
        {
            var btn = new GComponent { opaque = true, touchable = enabled };
            btn.SetXY(x, y);
            btn.SetSize(w, h);
            if (!enabled) btn.alpha = 0.45f;
            DrawRoundBox(btn, 0f, 0f, w, h, bgColor, radius, borderColor, touchable: true);

            if (!string.IsNullOrEmpty(labelText))
            {
                Label(btn, labelText, fontSize, 8f, 0f, Math.Max(8f, w - 16f), h, fgColor,
                    AlignType.Center, VertAlignType.Middle, bold: bold, singleLine: true, shrink: true);
            }

            if (enabled)
            {
                btn.onRollOver.Add(() => { if (!btn.isDisposed) btn.alpha = 0.92f; });
                btn.onRollOut.Add(() => { if (!btn.isDisposed) btn.alpha = 1f; });
                btn.onTouchBegin.Add((EventContext ctx) =>
                {
                    if (stopTouchBegin) ctx.StopPropagation();
                    if (!btn.isDisposed) btn.alpha = 0.80f;
                });
                btn.onTouchEnd.Add(() => { if (!btn.isDisposed) btn.alpha = 1f; });
                btn.onClick.Add((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    PlayClickSound();
                    onClick?.Invoke();
                });
            }

            parent.AddChild(btn);
            return btn;
        }

        internal static GComponent ToggleSwitch(
            GComponent parent,
            float x,
            float y,
            float w,
            float h,
            bool isOn,
            SettingsTheme theme,
            Action<bool> onToggle,
            bool enabled = true)
        {
            var host = new GComponent { opaque = true, touchable = enabled };
            host.SetXY(x, y);
            host.SetSize(w, h);
            if (!enabled) host.alpha = 0.45f;

            float r = h * 0.5f;
            DrawRoundBox(host, 0f, 0f, w, h, isOn ? theme.Primary : theme.ToggleOffBg, r, touchable: true);

            float pad = Math.Max(3f, h * 0.14f);
            float knobD = Math.Max(8f, h - pad * 2f);
            float knobX = isOn ? (w - pad - knobD) : pad;
            var knob = new GGraph { touchable = false };
            knob.SetXY(knobX, pad);
            knob.SetSize(knobD, knobD);
            knob.DrawEllipse(knobD, knobD, theme.ToggleKnob);
            host.AddChild(knob);

            if (enabled)
            {
                host.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
                host.onClick.Add((EventContext ctx) =>
                {
                    ctx.StopPropagation();
                    PlayClickSound();
                    onToggle?.Invoke(!isOn);
                });
            }

            parent.AddChild(host);
            return host;
        }

        internal static GComponent Badge(
            GComponent parent,
            string text,
            float x,
            float y,
            int fontSize,
            Color bg,
            Color fg,
            float padX,
            float h,
            float maxW = 140f)
        {
            float estW = Mathf.Clamp((text?.Length ?? 0) * fontSize * 0.72f + padX * 2f, 32f, maxW);
            var box = new GComponent { touchable = false };
            box.SetXY(x, y);
            box.SetSize(estW, h);
            DrawRoundBox(box, 0f, 0f, estW, h, bg, h * 0.45f);
            Label(box, text, fontSize, padX * 0.5f, 0f, estW - padX, h, fg,
                AlignType.Center, VertAlignType.Middle, bold: true, singleLine: true, shrink: true);
            parent.AddChild(box);
            return box;
        }

        internal static GTextInput InputBox(
            GComponent parent,
            float x,
            float y,
            float w,
            float h,
            int fontSize,
            string text,
            string promptText,
            SettingsTheme theme,
            Action<string> onChanged = null,
            Action<string> onSubmit = null)
        {
            var box = new GComponent { opaque = true, touchable = true };
            box.SetXY(x, y);
            box.SetSize(w, h);
            parent.AddChild(box);

            float radius = Math.Min(h * 0.5f, theme.Px(14f));
            DrawRoundBox(box, 0f, 0f, w, h, theme.InputBg, radius, theme.InputBorder, touchable: true);

            float padX = theme.Px(12f);
            var input = new GTextInput
            {
                singleLine = true,
                editable = true,
                keyboardInput = true,
                SubmitOnEnter = true,
                touchable = true,
                text = text ?? string.Empty,
                promptText = promptText ?? string.Empty,
                verticalAlign = VertAlignType.Middle
            };
            var fmt = input.textFormat;
            if (!string.IsNullOrEmpty(UIConfig.defaultFont))
                fmt.font = UIConfig.defaultFont;
            fmt.size = fontSize;
            fmt.color = theme.InputText;
            fmt.outline = 0f;
            fmt.shadowOffset = Vector2.zero;
            input.textFormat = fmt;
            input.SetXY(padX, 1f);
            input.SetSize(Math.Max(20f, w - padX * 2f), Math.Max(20f, h - 2f));

            box.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());
            box.onClick.Add((EventContext ctx) =>
            {
                ctx.StopPropagation();
                if (!input.isDisposed) input.RequestFocus();
            });
            input.onTouchBegin.Add((EventContext ctx) => ctx.StopPropagation());

            if (onChanged != null)
            {
                input.onChanged.Add(() =>
                {
                    if (!input.isDisposed) onChanged(input.text ?? string.Empty);
                });
            }
            if (onSubmit != null)
            {
                input.onSubmit.Add(() =>
                {
                    if (!input.isDisposed) onSubmit(input.text ?? string.Empty);
                });
            }

            box.AddChild(input);
            return input;
        }

        internal sealed class VerticalScrollView : GComponent
        {
            internal VerticalScrollView(float w, float h)
            {
                SetSize(Math.Max(10f, w), Math.Max(10f, h));
                opaque = true;
                byte[] data =
                {
                    (byte)ScrollType.Vertical,
                    (byte)ScrollBarDisplayType.Hidden,
                    0, 0, 0, 0x90, 0,
                    0xff, 0xfe, 0xff, 0xfe, 0xff, 0xfe, 0xff, 0xfe
                };
                SetupScroll(new ByteBuffer(data));
                if (scrollPane != null)
                {
                    scrollPane.mouseWheelEnabled = true;
                    scrollPane.scrollStep = 64f;
                }
            }
        }
    }
}
