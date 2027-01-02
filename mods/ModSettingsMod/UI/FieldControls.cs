using System;
using System.Collections.Generic;
using System.Globalization;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using ModSettingsMod.Core;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>配置字段交互控件渲染（原生金黄标签 + 黑底胶囊控件 + 玫红开关/滑块 + 浮动下拉触发 + 按键/直输）。</summary>
    internal sealed class FieldControls
    {
        internal string EditingTextFieldKey { get; set; }
        internal string EditingTextDraft { get; set; }
        internal HashSet<string> ExpandedJsonKeys { get; } = new HashSet<string>(StringComparer.Ordinal);

        private Action<string, string> _applyKeyHandler;

        internal void ClearTransientEditors()
        {
            EditingTextFieldKey = null;
            EditingTextDraft = null;
        }

        internal void SetKeyApplyHandler(Action<string, string> applyKey)
        {
            _applyKeyHandler = applyKey;
        }

        internal float RenderFieldRow(
            GComponent container,
            ModContext mod,
            ResolvedField field,
            float y,
            float width,
            SettingsTheme theme,
            SettingsLocalization loc,
            Action<string, object, bool, bool> onApplyValue,
            Action<bool> onSliderDragStateChanged,
            Action<GObject, ResolvedField> onOpenDropdown,
            Action<string> onResetField,
            Action<ResolvedField> onOpenKeyCapture,
            Action onLayoutChanged,
            Action<string> onError)
        {
            float pad = theme.Px(12f);
            float innerW = Math.Max(60f, width - pad * 2f);
            bool isComplex = field.Kind == FieldEditorKind.ComplexReadOnly;
            bool isBool = field.Kind == FieldEditorKind.Boolean;

            bool hasDesc = !string.IsNullOrEmpty(field.Description);
            int descFont = theme.Font(15);
            int descLines = hasDesc ? EstimateLines(field.Description, innerW - (isBool ? theme.Px(74f) : 0f), descFont) : 0;
            float lineH = Math.Max(theme.TextPx(22f), Mathf.Ceil(descFont * 1.42f));
            float descH = hasDesc ? Mathf.Max(theme.TextPx(24f), descLines * lineH + theme.Px(4f)) : 0f;

            float titleRowH = theme.TextPx(34f);
            float headerH = pad + titleRowH + (hasDesc ? theme.Px(4f) + descH : 0f);

            float bodyH = 0f;
            bool editingThisText = string.Equals(EditingTextFieldKey, field.Key, StringComparison.Ordinal);
            bool jsonExpanded = isComplex && ExpandedJsonKeys.Contains(field.Key);

            if (isBool)
            {
                bodyH = 0f;
            }
            else if (field.Kind == FieldEditorKind.Integer || field.Kind == FieldEditorKind.Float)
            {
                float sliderH = field.HasRange ? theme.TextPx(38f) : 0f;
                float stepperH = theme.MinControlHeight(40f);
                float inlineH = editingThisText ? theme.TextPx(48f) : 0f;
                bodyH = theme.Px(8f) + sliderH + stepperH + inlineH + pad;
            }
            else if (field.Kind == FieldEditorKind.Choice)
            {
                bodyH = theme.Px(8f) + theme.MinControlHeight(40f) + pad;
            }
            else if (field.Kind == FieldEditorKind.KeyBinding)
            {
                var conflicts = KeyCaptureMapper.FindConflicts(
                    mod.ModId, field.Key, Convert.ToString(field.Value, CultureInfo.InvariantCulture),
                    ModRegistry.All, loc.Language);
                float conflictH = conflicts.Count > 0 ? theme.TextPx(26f) : 0f;
                bodyH = theme.Px(8f) + theme.MinControlHeight(40f) + conflictH + pad;
            }
            else if (field.Kind == FieldEditorKind.Text)
            {
                float rowH = theme.MinControlHeight(40f);
                float inlineH = editingThisText ? theme.TextPx(48f) : 0f;
                bodyH = theme.Px(8f) + rowH + inlineH + pad;
            }
            else
            {
                float rowH = theme.MinControlHeight(40f);
                float jsonBoxH = jsonExpanded ? theme.TextPx(176f) : 0f;
                bodyH = theme.Px(8f) + rowH + jsonBoxH + pad;
            }

            float totalH = isBool ? Math.Max(theme.MinControlHeight(66f), headerH + pad) : (headerH + bodyH);

            var card = new GComponent { opaque = true, touchable = true };
            card.SetXY(0f, y);
            card.SetSize(width, totalH);
            container.AddChild(card);

            UiWidgets.DrawRoundBox(card, 0f, 0f, width, totalH, theme.CardBg, theme.Px(14f), theme.CardBorder, touchable: true);

            float titleLeft = pad;
            float rightReserve = isBool ? theme.Px(74f) : theme.Px(12f);
            float titleRight = width - rightReserve;

            if (field.HasDefault && field.IsModifiedFromDefault && !field.ReadOnly)
            {
                float rstW = theme.TextPx(66f);
                float rstH = theme.TextPx(28f);
                UiWidgets.Button(card, "↺ " + loc.Get("reset_field"),
                    titleRight - rstW, pad + theme.Px(3f), rstW, rstH, theme.Font(13),
                    theme.PrimarySoft, theme.Primary, rstH * 0.45f,
                    () => onResetField?.Invoke(field.Key),
                    bold: true, stopTouchBegin: true);
                titleRight -= (rstW + theme.Px(6f));
            }

            if (field.RequiresRestart)
            {
                float bW = theme.TextPx(68f);
                UiWidgets.Badge(card, loc.Get("badge_restart"), titleRight - bW, pad + theme.Px(3f),
                    theme.Font(13), theme.WarningBg, theme.WarningText, theme.Px(6f), theme.TextPx(28f), bW);
                titleRight -= (bW + theme.Px(6f));
            }
            else if (field.ReadOnly && !isComplex)
            {
                float bW = theme.TextPx(60f);
                UiWidgets.Badge(card, loc.Get("badge_readonly"), titleRight - bW, pad + theme.Px(3f),
                    theme.Font(13), theme.CardHoverBg, theme.TextMuted, theme.Px(6f), theme.TextPx(28f), bW);
                titleRight -= (bW + theme.Px(6f));
            }

            // Native Sunny-Gold rounded title pill + optional key label
            float availTitleW = Math.Max(60f, titleRight - titleLeft);
            float tagW = MeasureBadgeWidth(field.DisplayName, theme.Font(16), theme.Px(12f), theme.TextPx(64f), availTitleW);
            UiWidgets.DrawRoundBox(card, titleLeft, pad, tagW, titleRowH, theme.Gold, theme.Px(10f));
            UiWidgets.Label(card, field.DisplayName, theme.Font(16), titleLeft + theme.Px(8f), pad,
                Math.Max(20f, tagW - theme.Px(16f)), titleRowH, theme.GoldText,
                AlignType.Center, VertAlignType.Middle, bold: true);

            if (!string.Equals(field.DisplayName, field.Key, StringComparison.Ordinal))
            {
                float keyX = titleLeft + tagW + theme.Px(8f);
                float keyW = titleRight - keyX;
                if (keyW >= theme.Px(48f))
                {
                    UiWidgets.Label(card, "(" + field.Key + ")", theme.Font(14), keyX, pad,
                        keyW, titleRowH, theme.TextMuted);
                }
            }

            if (hasDesc)
            {
                float descW = isBool ? Math.Max(40f, width - pad * 2f - theme.Px(70f)) : innerW;
                UiWidgets.Label(card, field.Description, descFont, pad, pad + titleRowH + theme.Px(4f),
                    descW, descH, theme.TextSecondary, valign: VertAlignType.Top, singleLine: false, shrink: false);
            }

            float ctrlY = headerH + theme.Px(6f);

            if (isBool)
            {
                bool cur = field.Value is bool b && b;
                float swW = theme.Px(52f);
                float swH = theme.Px(28f);
                UiWidgets.ToggleSwitch(card, width - pad - swW, (totalH - swH) * 0.5f, swW, swH, cur, theme,
                    next => onApplyValue?.Invoke(field.Key, next, false, false), enabled: !field.ReadOnly);
            }
            else if (field.Kind == FieldEditorKind.Integer || field.Kind == FieldEditorKind.Float)
            {
                RenderNumericControl(card, field, pad, ctrlY, innerW, theme, loc, editingThisText,
                    onApplyValue, onSliderDragStateChanged, onLayoutChanged, onError);
            }
            else if (field.Kind == FieldEditorKind.Choice)
            {
                RenderChoiceControl(card, field, pad, ctrlY, innerW, theme, onApplyValue, onOpenDropdown);
            }
            else if (field.Kind == FieldEditorKind.KeyBinding)
            {
                RenderKeyControlFixed(card, mod, field, pad, ctrlY, innerW, theme, loc, onOpenKeyCapture);
            }
            else if (field.Kind == FieldEditorKind.Text)
            {
                RenderTextControl(card, field, pad, ctrlY, innerW, theme, loc, editingThisText,
                    onApplyValue, onLayoutChanged);
            }
            else
            {
                RenderComplexControl(card, field, pad, ctrlY, innerW, theme, loc, jsonExpanded, onLayoutChanged);
            }

            return y + totalH;
        }

        private void RenderNumericControl(
            GComponent card,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            SettingsLocalization loc,
            bool editingThisText,
            Action<string, object, bool, bool> onApplyValue,
            Action<bool> onSliderDragStateChanged,
            Action onLayoutChanged,
            Action<string> onError)
        {
            GTextField valueText = null;
            float curY = y;

            if (field.HasRange)
            {
                float sliderH = theme.TextPx(34f);
                float trackH = theme.Px(9f);
                float knobD = theme.Px(20f);
                float innerKnobD = Math.Max(8f, knobD - theme.Px(6f));
                float trackW = Math.Max(40f, w - knobD);

                var sliderHost = new GComponent { opaque = true, touchable = !field.ReadOnly };
                sliderHost.SetXY(x, curY);
                sliderHost.SetSize(w, sliderH);
                card.AddChild(sliderHost);

                UiWidgets.DrawRoundBox(sliderHost, knobD * 0.5f, (sliderH - trackH) * 0.5f, trackW, trackH,
                    theme.ToggleOffBg, trackH * 0.5f);

                double min = field.Min;
                double max = field.Max;
                double val = Convert.ToDouble(field.Value, CultureInfo.InvariantCulture);
                float ratio = (float)Math.Max(0.0, Math.Min(1.0, (val - min) / Math.Max(1e-6, max - min)));

                var fill = new GGraph { touchable = false };
                fill.SetXY(knobD * 0.5f, (sliderH - trackH) * 0.5f);
                sliderHost.AddChild(fill);

                var knobOuter = new GGraph { touchable = false };
                sliderHost.AddChild(knobOuter);

                var knobInner = new GGraph { touchable = false };
                sliderHost.AddChild(knobInner);

                Action<float, object> updateVisual = (r, snappedObj) =>
                {
                    float fw = Mathf.Max(trackH, trackW * r);
                    fill.SetSize(fw, trackH);
                    fill.DrawRoundRect(fw, trackH, theme.Primary, new[] { trackH * 0.5f, trackH * 0.5f, trackH * 0.5f, trackH * 0.5f });

                    float centerX = knobD * 0.5f + trackW * r;
                    knobOuter.SetXY(centerX - knobD * 0.5f, (sliderH - knobD) * 0.5f);
                    knobOuter.SetSize(knobD, knobD);
                    knobOuter.DrawEllipse(knobD, knobD, theme.Primary);

                    knobInner.SetXY(centerX - innerKnobD * 0.5f, (sliderH - innerKnobD) * 0.5f);
                    knobInner.SetSize(innerKnobD, innerKnobD);
                    knobInner.DrawEllipse(innerKnobD, innerKnobD, Color.white);

                    if (valueText != null && !valueText.isDisposed && snappedObj != null)
                    {
                        var clone = new ResolvedField { Kind = field.Kind, Value = snappedObj };
                        valueText.text = ConfigSchemaResolver.FormatScalarDisplay(clone);
                    }
                };

                updateVisual(ratio, null);

                if (!field.ReadOnly)
                {
                    bool draggingThis = false;

                    Action<EventContext, bool> applyPointer = (ctx, isEnd) =>
                    {
                        Vector2 local = sliderHost.GlobalToLocal(ctx.inputEvent.position);
                        float r = Mathf.Clamp01((local.x - knobD * 0.5f) / Math.Max(1f, trackW));
                        double target = min + r * (max - min);
                        object snapped = ConfigSchemaResolver.SnapNumericValue(field, target);
                        double snappedD = Convert.ToDouble(snapped, CultureInfo.InvariantCulture);
                        float snappedRatio = (float)Math.Max(0.0, Math.Min(1.0, (snappedD - min) / Math.Max(1e-6, max - min)));
                        updateVisual(snappedRatio, snapped);
                        field.Value = snapped;
                        onApplyValue?.Invoke(field.Key, snapped, !isEnd, !isEnd);
                    };

                    sliderHost.onTouchBegin.Add((EventContext ctx) =>
                    {
                        ctx.StopPropagation();
                        ctx.CaptureTouch();
                        draggingThis = true;
                        onSliderDragStateChanged?.Invoke(true);
                        applyPointer(ctx, false);
                    });
                    sliderHost.onTouchMove.Add((EventContext ctx) =>
                    {
                        if (!draggingThis) return;
                        ctx.StopPropagation();
                        applyPointer(ctx, false);
                    });
                    sliderHost.onTouchEnd.Add((EventContext ctx) =>
                    {
                        if (!draggingThis) return;
                        draggingThis = false;
                        ctx.StopPropagation();
                        onSliderDragStateChanged?.Invoke(false);
                        applyPointer(ctx, true);
                    });
                }

                curY += sliderH + theme.Px(4f);
            }

            float stepH = theme.MinControlHeight(40f);
            float btnW = theme.TextPx(52f);
            float gap = theme.Px(8f);
            float valW = Math.Max(60f, w - btnW * 2f - gap * 2f);
            float pillR = stepH * 0.5f;

            UiWidgets.Button(card, "−", x, curY, btnW, stepH, theme.Font(20),
                theme.CardHoverBg, theme.TextPrimary, pillR,
                () =>
                {
                    object next = ConfigSchemaResolver.StepNumericValue(field, -1);
                    onApplyValue?.Invoke(field.Key, next, true, false);
                },
                theme.CardBorder, enabled: !field.ReadOnly, bold: true, stopTouchBegin: true);

            string displayVal = ConfigSchemaResolver.FormatScalarDisplay(field);
            var valBtn = UiWidgets.Button(card, string.Empty, x + btnW + gap, curY, valW, stepH, theme.Font(17),
                theme.PillBg, theme.PillAccentText, pillR,
                () =>
                {
                    if (editingThisText)
                        ClearTransientEditors();
                    else
                    {
                        EditingTextFieldKey = field.Key;
                        EditingTextDraft = displayVal;
                    }
                    onLayoutChanged?.Invoke();
                },
                theme.PillBorder, enabled: !field.ReadOnly, stopTouchBegin: true);

            valueText = UiWidgets.Label(valBtn, displayVal, theme.Font(17), 10f, 0f, valW - 20f, stepH,
                theme.PillAccentText, AlignType.Center, VertAlignType.Middle, bold: true);

            UiWidgets.Button(card, "+", x + btnW + gap + valW + gap, curY, btnW, stepH, theme.Font(20),
                theme.CardHoverBg, theme.TextPrimary, pillR,
                () =>
                {
                    object next = ConfigSchemaResolver.StepNumericValue(field, +1);
                    onApplyValue?.Invoke(field.Key, next, true, false);
                },
                theme.CardBorder, enabled: !field.ReadOnly, bold: true, stopTouchBegin: true);

            if (editingThisText)
            {
                RenderInlineTextCommit(card, field, x, curY + stepH + theme.Px(6f), w, theme, loc,
                    raw =>
                    {
                        if (!ConfigSchemaResolver.TryParseTextValue(field, raw, out object parsed))
                        {
                            onError?.Invoke(loc.Get("status_invalid_number"));
                            return;
                        }
                        ClearTransientEditors();
                        onApplyValue?.Invoke(field.Key, parsed, false, false);
                    },
                    () =>
                    {
                        ClearTransientEditors();
                        onLayoutChanged?.Invoke();
                    });
            }
        }

        private void RenderChoiceControl(
            GComponent card,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            Action<string, object, bool, bool> onApplyValue,
            Action<GObject, ResolvedField> onOpenDropdown)
        {
            var choices = field.Choices ?? Array.Empty<ResolvedChoice>();
            string current = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            float btnH = theme.MinControlHeight(40f);
            float pillR = btnH * 0.48f;

            if (choices.Length <= 4)
            {
                float gap = theme.Px(6f);
                float cellW = Math.Max(30f, (w - gap * Math.Max(0, choices.Length - 1)) / Math.Max(1, choices.Length));
                for (int i = 0; i < choices.Length; i++)
                {
                    var opt = choices[i];
                    bool active = string.Equals(opt.Value, current, StringComparison.OrdinalIgnoreCase);
                    UiWidgets.Button(card, opt.Label, x + i * (cellW + gap), y, cellW, btnH, theme.Font(16),
                        active ? theme.Primary : theme.PillBg,
                        active ? theme.OnPrimary : theme.PillText,
                        pillR,
                        () =>
                        {
                            object commitVal = CoerceChoiceValue(field, opt.Value);
                            onApplyValue?.Invoke(field.Key, commitVal, false, false);
                        },
                        active ? (Color?)theme.Primary : theme.PillBorder,
                        enabled: !field.ReadOnly, bold: active, stopTouchBegin: true);
                }
                return;
            }

            string currentLabel = ConfigSchemaResolver.FormatScalarDisplay(field);
            GComponent triggerBtn = null;
            triggerBtn = UiWidgets.Button(card, currentLabel + "  ▾", x, y, w, btnH, theme.Font(16),
                theme.PillBg, theme.PillAccentText, pillR,
                () => onOpenDropdown?.Invoke(triggerBtn, field),
                theme.PillBorder, enabled: !field.ReadOnly, bold: true, stopTouchBegin: true);
        }

        internal static object CoerceChoiceValue(ResolvedField field, string rawValue)
        {
            if (field.DefaultValue is int || field.DefaultValue is long || field.Value is int || field.Value is long)
            {
                if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                    return parsed;
            }
            return rawValue;
        }

        private void RenderKeyControlFixed(
            GComponent card,
            ModContext mod,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            SettingsLocalization loc,
            Action<ResolvedField> onOpenKeyCapture)
        {
            string cur = Convert.ToString(field.Value, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(cur)) cur = "None";

            float btnH = theme.MinControlHeight(40f);
            float pillR = btnH * 0.48f;
            float clearW = theme.TextPx(88f);
            float capW = Math.Max(80f, w - clearW - theme.Px(8f));

            UiWidgets.Button(card, "[ " + cur + " ]", x, y, capW, btnH, theme.Font(17),
                theme.PillBg, theme.Gold, pillR,
                () => onOpenKeyCapture?.Invoke(field),
                theme.Primary, enabled: !field.ReadOnly, bold: true, stopTouchBegin: true);

            UiWidgets.Button(card, loc.Get("clear"), x + capW + theme.Px(8f), y, clearW, btnH, theme.Font(16),
                theme.CardHoverBg, theme.TextSecondary, pillR,
                () => _applyKeyHandler?.Invoke(field.Key, "None"),
                theme.CardBorder, enabled: !field.ReadOnly, stopTouchBegin: true);

            var conflicts = KeyCaptureMapper.FindConflicts(mod.ModId, field.Key, cur, ModRegistry.All, loc.Language);
            if (conflicts.Count > 0)
            {
                var names = new List<string>(conflicts.Count);
                for (int i = 0; i < conflicts.Count; i++)
                    names.Add(conflicts[i].ModName + "." + conflicts[i].FieldKey);
                UiWidgets.Label(card, loc.Format("key_conflict", cur, string.Join(", ", names.ToArray())),
                    theme.Font(14), x, y + btnH + theme.Px(4f), w, theme.TextPx(22f), theme.WarningText);
            }
        }

        private void RenderTextControl(
            GComponent card,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            SettingsLocalization loc,
            bool editingThisText,
            Action<string, object, bool, bool> onApplyValue,
            Action onLayoutChanged)
        {
            string cur = Convert.ToString(field.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            float rowH = theme.MinControlHeight(40f);
            float pillR = rowH * 0.48f;
            float editW = theme.TextPx(88f);
            float previewW = Math.Max(60f, w - editW - theme.Px(8f));

            UiWidgets.DrawRoundBox(card, x, y, previewW, rowH, theme.PillBg, pillR, theme.PillBorder);
            UiWidgets.Label(card, string.IsNullOrEmpty(cur) ? "(空)" : cur, theme.Font(16),
                x + theme.Px(12f), y, previewW - theme.Px(24f), rowH,
                string.IsNullOrEmpty(cur) ? theme.TrayTextMuted : theme.PillText);

            UiWidgets.Button(card, editingThisText ? loc.Get("cancel") : loc.Get("edit"),
                x + previewW + theme.Px(8f), y, editW, rowH, theme.Font(16),
                editingThisText ? theme.CardHoverBg : theme.Primary,
                editingThisText ? theme.TextPrimary : theme.OnPrimary,
                pillR,
                () =>
                {
                    if (editingThisText) ClearTransientEditors();
                    else
                    {
                        EditingTextFieldKey = field.Key;
                        EditingTextDraft = cur;
                    }
                    onLayoutChanged?.Invoke();
                },
                editingThisText ? theme.CardBorder : (Color?)theme.Primary,
                enabled: !field.ReadOnly, bold: !editingThisText, stopTouchBegin: true);

            if (editingThisText)
            {
                RenderInlineTextCommit(card, field, x, y + rowH + theme.Px(6f), w, theme, loc,
                    raw =>
                    {
                        ClearTransientEditors();
                        onApplyValue?.Invoke(field.Key, raw ?? string.Empty, false, false);
                    },
                    () =>
                    {
                        ClearTransientEditors();
                        onLayoutChanged?.Invoke();
                    });
            }
        }

        private void RenderComplexControl(
            GComponent card,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            SettingsLocalization loc,
            bool jsonExpanded,
            Action onLayoutChanged)
        {
            float rowH = theme.MinControlHeight(40f);
            float pillR = rowH * 0.48f;
            float btnW = theme.TextPx(122f);
            float summaryW = Math.Max(60f, w - btnW - theme.Px(8f));

            UiWidgets.DrawRoundBox(card, x, y, summaryW, rowH, theme.PillBg, pillR, theme.PillBorder);
            UiWidgets.Label(card, field.ComplexSummary ?? "Complex", theme.Font(15),
                x + theme.Px(12f), y, summaryW - theme.Px(24f), rowH, theme.TrayTextSecondary);

            UiWidgets.Button(card, jsonExpanded ? loc.Get("complex_collapse") : loc.Get("complex_expand"),
                x + summaryW + theme.Px(8f), y, btnW, rowH, theme.Font(15),
                theme.PrimarySoft, theme.Primary, pillR,
                () =>
                {
                    if (jsonExpanded) ExpandedJsonKeys.Remove(field.Key);
                    else ExpandedJsonKeys.Add(field.Key);
                    onLayoutChanged?.Invoke();
                },
                bold: true, stopTouchBegin: true);

            if (jsonExpanded)
            {
                float boxY = y + rowH + theme.Px(6f);
                float boxH = theme.TextPx(168f);
                UiWidgets.DrawRoundBox(card, x, boxY, w, boxH, theme.PillBg, theme.Px(10f), theme.PillBorder);
                UiWidgets.Label(card, loc.Get("complex_hint"), theme.Font(14),
                    x + theme.Px(10f), boxY + theme.Px(4f), w - theme.Px(20f), theme.TextPx(24f), theme.StatusWarningText);

                var scroll = new UiWidgets.VerticalScrollView(w - theme.Px(16f), boxH - theme.TextPx(32f));
                scroll.SetXY(x + theme.Px(8f), boxY + theme.TextPx(28f));
                card.AddChild(scroll);

                string jsonText = field.PrettyJson ?? string.Empty;
                int lines = Math.Max(1, jsonText.Split('\n').Length);
                float textH = Math.Max(scroll.height, lines * theme.TextPx(21f) + theme.Px(8f));
                UiWidgets.Label(scroll, jsonText, theme.Font(14), 0f, 0f, scroll.width - 4f, textH,
                    theme.TrayTextSecondary, valign: VertAlignType.Top, singleLine: false, shrink: false);
                scroll.EnsureBoundsCorrect();
            }
        }

        private void RenderInlineTextCommit(
            GComponent card,
            ResolvedField field,
            float x,
            float y,
            float w,
            SettingsTheme theme,
            SettingsLocalization loc,
            Action<string> onApply,
            Action onCancel)
        {
            float rowH = theme.TextPx(40f);
            float pillR = rowH * 0.48f;
            float btnW = theme.TextPx(82f);
            float gap = theme.Px(6f);
            float inputW = Math.Max(80f, w - btnW * 2f - gap * 2f);

            var input = UiWidgets.InputBox(card, x, y, inputW, rowH, theme.Font(16),
                EditingTextDraft ?? string.Empty, string.Empty, theme,
                draft => EditingTextDraft = draft,
                submitted => onApply?.Invoke(submitted));

            try { input.RequestFocus(); } catch { }

            UiWidgets.Button(card, loc.Get("apply"), x + inputW + gap, y, btnW, rowH, theme.Font(16),
                theme.Primary, theme.OnPrimary, pillR,
                () => onApply?.Invoke(input.isDisposed ? EditingTextDraft : (input.text ?? string.Empty)),
                theme.Primary, bold: true, stopTouchBegin: true);

            UiWidgets.Button(card, loc.Get("cancel"), x + inputW + gap + btnW + gap, y, btnW, rowH, theme.Font(16),
                theme.CardHoverBg, theme.TextSecondary, pillR,
                onCancel, theme.CardBorder, stopTouchBegin: true);
        }

        private static float MeasureBadgeWidth(string text, int fontSize, float padX, float minW, float maxW)
        {
            if (string.IsNullOrEmpty(text)) return minW;
            float units = 0f;
            for (int i = 0; i < text.Length; i++)
                units += text[i] > 0x2E80 ? 1.05f : 0.60f;
            float est = units * fontSize + padX * 2f;
            return Mathf.Clamp(est, minW, Math.Max(minW, maxW));
        }

        private static int EstimateLines(string text, float availWidth, int fontSize)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            float safeWidth = Math.Max(40f, availWidth);
            int total = 0;
            string[] paragraphs = text.Split('\n');
            for (int i = 0; i < paragraphs.Length; i++)
            {
                string p = paragraphs[i];
                if (string.IsNullOrEmpty(p))
                {
                    total += 1;
                    continue;
                }
                int lines = 1;
                float curW = 0f;
                for (int j = 0; j < p.Length; j++)
                {
                    float cw = (p[j] > 0x2E80 ? 1.05f : 0.58f) * fontSize;
                    if (curW + cw > safeWidth && curW > 0f)
                    {
                        lines++;
                        curW = cw;
                    }
                    else
                    {
                        curW += cw;
                    }
                }
                total += lines;
            }
            return total;
        }
    }
}
