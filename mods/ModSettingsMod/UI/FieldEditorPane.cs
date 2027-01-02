using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using ModSettingsMod.Core;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>
    /// 右侧配置编辑区：持久元信息与筛选栏（互不遮挡且保持输入法会话不断开）、
    /// 工具栏、日耀金分组条与设置卡片滚动列表、底部实时状态栏。
    /// </summary>
    internal sealed class FieldEditorPane
    {
        private readonly GComponent _host;
        private readonly GComponent _bgHost;
        private readonly GComponent _headerHost;
        private readonly GComponent _filterHost;
        private readonly GComponent _actionHost;
        private readonly GComponent _bodyHost;
        private readonly GComponent _statusHost;
        private readonly FieldControls _controls = new FieldControls();
        private readonly HashSet<string> _collapsedSections = new HashSet<string>(StringComparer.Ordinal);

        private GTextInput _filterInput;
        private UiWidgets.VerticalScrollView _scroll;
        private float _scrollY;
        private string _lastModId;
        private string _fieldFilter = string.Empty;
        private string _headerSig;
        private Action _onFilterChanged;

        internal FieldEditorPane(GComponent host)
        {
            _host = host;
            _bgHost = new GComponent { name = "fieldeditor.bg", opaque = false };
            _headerHost = new GComponent { name = "fieldeditor.header", opaque = false };
            _filterHost = new GComponent { name = "fieldeditor.filter", opaque = false };
            _actionHost = new GComponent { name = "fieldeditor.actions", opaque = false };
            _bodyHost = new GComponent { name = "fieldeditor.body", opaque = false };
            _statusHost = new GComponent { name = "fieldeditor.status", opaque = false };

            _host.AddChild(_bgHost);
            _host.AddChild(_headerHost);
            _host.AddChild(_filterHost);
            _host.AddChild(_actionHost);
            _host.AddChild(_bodyHost);
            _host.AddChild(_statusHost);
        }

        internal void ClearTransient()
        {
            _controls.ClearTransientEditors();
            _fieldFilter = string.Empty;
            _scrollY = 0f;
            _headerSig = null;
            if (_filterInput != null && !_filterInput.isDisposed)
                _filterInput.text = string.Empty;
        }

        internal void Render(
            float x,
            float y,
            float w,
            float h,
            ResolvedModSchema schema,
            bool isPeekMode,
            SettingsTheme theme,
            SettingsLocalization loc,
            SessionEditTracker tracker,
            string statusText,
            bool statusIsWarning,
            Action onBackToListInPeek,
            Action<string, object, bool, bool> onApplyValue,
            Action<bool> onSliderDragStateChanged,
            Action<GObject, ResolvedField> onOpenDropdown,
            Action onUndoSession,
            Action onResetAllDefaults,
            Action<string> onResetField,
            Action onReloadDisk,
            Action<ResolvedField> onOpenKeyCapture,
            Action onFilterChanged,
            Action onLayoutChanged,
            Action<string> onError)
        {
            if (_scroll != null && !_scroll.isDisposed && _scroll.scrollPane != null)
                _scrollY = _scroll.scrollPane.posY;

            _onFilterChanged = onFilterChanged ?? onLayoutChanged;

            if (schema != null && !string.Equals(_lastModId, schema.Context.ModId, StringComparison.OrdinalIgnoreCase))
            {
                _lastModId = schema.Context.ModId;
                _controls.ClearTransientEditors();
                _fieldFilter = string.Empty;
                _scrollY = 0f;
                _headerSig = null;
                if (_filterInput != null && !_filterInput.isDisposed)
                    _filterInput.text = string.Empty;
            }

            _controls.SetKeyApplyHandler((k, val) => onApplyValue?.Invoke(k, val, false, false));

            _host.SetXY(x, y);
            _host.SetSize(w, h);

            if (schema == null)
            {
                _headerSig = null;
                _bgHost.SetSize(w, h);
                _bgHost.RemoveChildren(0, -1, true);
                UiWidgets.DrawRoundBox(_bgHost, 0f, 0f, w, h, theme.EditorTrayBg, theme.Px(12f), theme.CardBorder);

                _headerHost.RemoveChildren(0, -1, true);
                _filterHost.visible = false;
                _filterHost.RemoveChildren(0, -1, true);
                _filterInput = null;
                _actionHost.visible = false;
                _actionHost.RemoveChildren(0, -1, true);
                _statusHost.RemoveChildren(0, -1, true);
                _bodyHost.SetXY(theme.Px(12f), theme.Px(12f));
                _bodyHost.SetSize(Math.Max(40f, w - theme.Px(24f)), Math.Max(40f, h - theme.Px(24f)));
                _bodyHost.RemoveChildren(0, -1, true);
                UiWidgets.Label(_bodyHost, loc.Get("no_mods"), theme.Font(17), 0f, 0f,
                    _bodyHost.width, theme.TextPx(48f), theme.TrayTextMuted);
                return;
            }

            ModContext ctx = schema.Context;
            float pad = theme.Px(12f);
            float innerW = Math.Max(80f, w - pad * 2f);

            float toolH = theme.MinControlHeight(40f);
            float btnGap = theme.Px(6f);
            float btnW = isPeekMode ? theme.TextPx(78f) : theme.TextPx(100f);
            float buttonsTotalW = btnW * 3f + btnGap * 2f;
            bool twoRowToolbar = innerW < buttonsTotalW + btnGap + theme.TextPx(150f);
            float filterW = twoRowToolbar ? innerW : Math.Max(80f, innerW - buttonsTotalW - btnGap);

            string sig = ctx.ModId + "|" + w.ToString("F0") + "|" + h.ToString("F0") + "|" + (isPeekMode ? "P" : "F")
                + "|" + (theme.IsDark ? "D" : "L") + "|" + theme.FontScale.ToString("F2") + "|" + loc.Language
                + "|" + (schema.HasConfig ? "1" : "0") + "|" + (schema.SupportsHotReload ? "1" : "0");

            if (!string.Equals(_headerSig, sig, StringComparison.Ordinal))
            {
                _headerSig = sig;
                _bgHost.SetSize(w, h);
                _bgHost.RemoveChildren(0, -1, true);
                UiWidgets.DrawRoundBox(_bgHost, 0f, 0f, w, h, theme.EditorTrayBg, theme.Px(12f), theme.CardBorder);

                _headerHost.SetXY(pad, pad);
                _headerHost.RemoveChildren(0, -1, true);

                float curY = 0f;
                float headerLeft = 0f;
                if (isPeekMode)
                {
                    float backW = theme.TextPx(88f);
                    float backH = theme.TextPx(34f);
                    UiWidgets.Button(_headerHost, loc.Get("back_list"), 0f, curY, backW, backH, theme.Font(15),
                        theme.HeaderBtnBg, theme.Gold, backH * 0.45f, onBackToListInPeek, theme.HeaderBtnBorder,
                        bold: true, stopTouchBegin: true);
                    headerLeft += backW + theme.Px(8f);
                }

                UiWidgets.Label(_headerHost, schema.DisplayName, theme.Font(23), headerLeft, curY,
                    Math.Max(60f, innerW - headerLeft), theme.TextPx(34f), theme.TrayTextPrimary, bold: true);
                curY += theme.TextPx(34f);

                string metaLine = ctx.ModId + " · " + loc.Format("version_label", ctx.Version);
                if (!string.IsNullOrEmpty(ctx.Author))
                    metaLine += " · " + loc.Format("author_label", ctx.Author);
                UiWidgets.Label(_headerHost, metaLine, theme.Font(14), 0f, curY, innerW, theme.TextPx(22f), theme.TrayTextMuted);
                curY += theme.TextPx(24f);

                if (!string.IsNullOrEmpty(schema.Description) && !isPeekMode)
                {
                    UiWidgets.Label(_headerHost, schema.Description, theme.Font(15), 0f, curY, innerW, theme.TextPx(26f), theme.TrayTextSecondary);
                    curY += theme.TextPx(28f);
                }

                if (schema.HasConfig && !schema.SupportsHotReload)
                {
                    float bannerH = theme.TextPx(34f);
                    UiWidgets.DrawRoundBox(_headerHost, 0f, curY, innerW, bannerH, theme.WarningBg, theme.Px(8f));
                    UiWidgets.Label(_headerHost, loc.Get("legacy_notice"), theme.Font(14), theme.Px(10f), curY,
                        innerW - theme.Px(20f), bannerH, theme.WarningText);
                    curY += bannerH + theme.Px(6f);
                }

                _headerHost.SetSize(innerW, curY);

                _filterHost.RemoveChildren(0, -1, true);
                if (schema.HasConfig)
                {
                    _filterHost.visible = true;
                    _filterHost.SetXY(pad, pad + curY);
                    _filterHost.SetSize(filterW, toolH);
                    _filterInput = UiWidgets.InputBox(_filterHost, 0f, 0f, filterW, toolH, theme.Font(15),
                        _fieldFilter, loc.Get("search_fields"), theme,
                        val =>
                        {
                            if (string.Equals(_fieldFilter, val, StringComparison.Ordinal)) return;
                            _fieldFilter = val;
                            _scrollY = 0f;
                            _onFilterChanged?.Invoke();
                        });
                }
                else
                {
                    _filterHost.visible = false;
                    _filterInput = null;
                }
            }

            float toolbarY = _headerHost.y + _headerHost.height;
            float bodyTopY;

            _actionHost.RemoveChildren(0, -1, true);
            if (schema.HasConfig)
            {
                _actionHost.visible = true;
                if (twoRowToolbar)
                {
                    float actionY = toolbarY + toolH + theme.Px(6f);
                    _actionHost.SetXY(pad, actionY);
                    _actionHost.SetSize(innerW, toolH);
                    float thirdW = (innerW - btnGap * 2f) / 3f;
                    RenderToolbarButtons(thirdW, btnGap, toolH, ctx, theme, loc, tracker,
                        onUndoSession, onResetAllDefaults, onReloadDisk);
                    bodyTopY = actionY + toolH + theme.Px(8f);
                }
                else
                {
                    _actionHost.SetXY(pad + filterW + btnGap, toolbarY);
                    _actionHost.SetSize(buttonsTotalW, toolH);
                    RenderToolbarButtons(btnW, btnGap, toolH, ctx, theme, loc, tracker,
                        onUndoSession, onResetAllDefaults, onReloadDisk);
                    bodyTopY = toolbarY + toolH + theme.Px(8f);
                }
            }
            else
            {
                _actionHost.visible = false;
                bodyTopY = toolbarY + theme.Px(4f);
            }

            float statusBarH = theme.TextPx(34f);
            float statusY = h - statusBarH - theme.Px(8f);
            _statusHost.SetXY(pad, statusY);
            _statusHost.SetSize(innerW, statusBarH);
            _statusHost.RemoveChildren(0, -1, true);
            UiWidgets.DrawRoundBox(_statusHost, 0f, 0f, innerW, statusBarH, theme.StatusBarBg, theme.Px(8f));
            UiWidgets.Label(_statusHost, string.IsNullOrEmpty(statusText) ? loc.Get("subtitle") : statusText,
                theme.Font(14), theme.Px(10f), 0f, innerW - theme.Px(20f), statusBarH,
                statusIsWarning ? theme.StatusWarningText : (string.IsNullOrEmpty(statusText) ? theme.StatusBarText : theme.SuccessText));

            float bodyH = Math.Max(40f, statusY - bodyTopY - theme.Px(8f));
            _bodyHost.SetXY(pad, bodyTopY);
            _bodyHost.SetSize(innerW, bodyH);
            _bodyHost.RemoveChildren(0, -1, true);

            _scroll = new UiWidgets.VerticalScrollView(innerW, bodyH);
            _bodyHost.AddChild(_scroll);

            if (!schema.HasConfig)
            {
                float boxY = theme.Px(6f);
                UiWidgets.DrawRoundBox(_scroll, 0f, boxY, innerW, theme.TextPx(124f), theme.CardBg, theme.Px(14f), theme.CardBorder);
                UiWidgets.Label(_scroll, loc.Get("mod_no_fields_status") + " · " + ModListPane.FormatModState(ctx, loc),
                    theme.Font(17), theme.Px(14f), boxY + theme.TextPx(12f), innerW - theme.Px(28f), theme.TextPx(28f), theme.TextPrimary, bold: true);
                string detail = ctx.LastError != null ? ctx.LastError.ToString() : schema.Description;
                UiWidgets.Label(_scroll, detail, theme.Font(15), theme.Px(14f), boxY + theme.TextPx(46f),
                    innerW - theme.Px(28f), theme.TextPx(64f), ctx.LastError != null ? theme.DangerText : theme.TextSecondary,
                    valign: VertAlignType.Top, singleLine: false, shrink: false);
            }
            else
            {
                var sections = ConfigSchemaResolver.GroupAndFilter(schema, _fieldFilter, loc);
                if (sections.Count == 0)
                {
                    UiWidgets.Label(_scroll, loc.Get("no_fields_match"), theme.Font(16), 4f, 12f,
                        innerW - 8f, theme.TextPx(44f), theme.TrayTextMuted);
                }
                else
                {
                    float fieldY = 0f;
                    for (int s = 0; s < sections.Count; s++)
                    {
                        var sec = sections[s];
                        bool collapsed = _collapsedSections.Contains(sec.Title) && string.IsNullOrWhiteSpace(_fieldFilter);
                        float secH = theme.TextPx(34f);

                        if (sections.Count > 1 || !string.Equals(sec.Title, loc.Get("section_general"), StringComparison.Ordinal))
                        {
                            string arrow = collapsed ? "▸ " : "▾ ";
                            UiWidgets.Button(_scroll, arrow + sec.Title + " (" + sec.Fields.Count + ")",
                                0f, fieldY, innerW, secH, theme.Font(15),
                                theme.Gold, theme.GoldText, secH * 0.45f,
                                () =>
                                {
                                    if (collapsed) _collapsedSections.Remove(sec.Title);
                                    else _collapsedSections.Add(sec.Title);
                                    onLayoutChanged?.Invoke();
                                }, bold: true);
                            fieldY += secH + theme.Px(8f);
                        }

                        if (collapsed) continue;

                        for (int f = 0; f < sec.Fields.Count; f++)
                        {
                            fieldY = _controls.RenderFieldRow(
                                _scroll, ctx, sec.Fields[f], fieldY, innerW,
                                theme, loc, onApplyValue, onSliderDragStateChanged, onOpenDropdown,
                                onResetField, onOpenKeyCapture, onLayoutChanged, onError);
                            fieldY += theme.Px(8f);
                        }

                        fieldY += theme.Px(4f);
                    }
                }
            }

            _scroll.EnsureBoundsCorrect();
            if (_scroll.scrollPane != null && _scrollY > 0f)
                _scroll.scrollPane.SetPosY(_scrollY, false);
        }

        private void RenderToolbarButtons(
            float btnW,
            float gap,
            float h,
            ModContext ctx,
            SettingsTheme theme,
            SettingsLocalization loc,
            SessionEditTracker tracker,
            Action onUndoSession,
            Action onResetAllDefaults,
            Action onReloadDisk)
        {
            bool canUndo = tracker.HasUndo(ctx);
            bool canDefaults = ctx.Config != null && ctx.Config.Defaults.Count > 0;
            float r = h * 0.45f;

            UiWidgets.Button(_actionHost, loc.Get("undo"), 0f, 0f, btnW, h, theme.Font(15),
                canUndo ? theme.Primary : theme.HeaderBtnBg,
                canUndo ? theme.OnPrimary : theme.TrayTextMuted, r,
                onUndoSession, canUndo ? (Color?)theme.Primary : theme.HeaderBtnBorder,
                enabled: canUndo, bold: canUndo, stopTouchBegin: true);

            UiWidgets.Button(_actionHost, loc.Get("reset_defaults"), btnW + gap, 0f, btnW, h, theme.Font(15),
                theme.HeaderBtnBg, canDefaults ? theme.HeaderBtnText : theme.TrayTextMuted, r,
                onResetAllDefaults, theme.HeaderBtnBorder, enabled: canDefaults, stopTouchBegin: true);

            UiWidgets.Button(_actionHost, loc.Get("reload_disk"), (btnW + gap) * 2f, 0f, btnW, h, theme.Font(15),
                theme.HeaderBtnBg, theme.HeaderBtnText, r,
                onReloadDisk, theme.HeaderBtnBorder, stopTouchBegin: true);
        }
    }
}
