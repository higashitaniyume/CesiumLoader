using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using ModSettingsMod.Core;
using UnityEngine;

namespace ModSettingsMod.UI
{
    /// <summary>左侧模组列表栏：持久搜索框（不随输入重建）+ 原生星趴风模组页签（日耀金选中 + 圆形圆点 + 行内开关）。</summary>
    internal sealed class ModListPane
    {
        private readonly GComponent _host;
        private readonly GComponent _bgHost;
        private readonly GComponent _searchHost;
        private readonly GComponent _listHost;

        private GTextInput _searchInput;
        private UiWidgets.VerticalScrollView _scroll;
        private float _scrollY;
        private bool _showInactiveGroup;
        private string _chromeSig;
        private Action<string> _onSearchChanged;

        internal string SearchText { get; private set; } = string.Empty;

        internal ModListPane(GComponent host)
        {
            _host = host;
            _bgHost = new GComponent { name = "modlist.bg", opaque = false };
            _searchHost = new GComponent { name = "modlist.search", opaque = false };
            _listHost = new GComponent { name = "modlist.items", opaque = false };

            _host.AddChild(_bgHost);
            _host.AddChild(_searchHost);
            _host.AddChild(_listHost);
        }

        internal void ClearSearch()
        {
            SearchText = string.Empty;
            _scrollY = 0f;
            _chromeSig = null;
            if (_searchInput != null && !_searchInput.isDisposed)
                _searchInput.text = string.Empty;
        }

        internal void Render(
            float x,
            float y,
            float w,
            float h,
            List<ResolvedModSchema> configurableMods,
            List<ResolvedModSchema> inactiveMods,
            string selectedModId,
            SettingsTheme theme,
            SettingsLocalization loc,
            SessionEditTracker tracker,
            Action<string> onSearchChanged,
            Action<string> onSelectMod,
            Action<ModContext, string, bool> onQuickToggleMaster)
        {
            if (_scroll != null && !_scroll.isDisposed && _scroll.scrollPane != null)
                _scrollY = _scroll.scrollPane.posY;

            _onSearchChanged = onSearchChanged;
            _host.SetXY(x, y);
            _host.SetSize(w, h);

            float pad = theme.Px(10f);
            float innerW = Math.Max(40f, w - pad * 2f);
            float searchH = theme.MinControlHeight(40f);

            string sig = w.ToString("F0") + "|" + h.ToString("F0") + "|" + (theme.IsDark ? "D" : "L")
                + "|" + theme.FontScale.ToString("F2") + "|" + loc.Language;
            if (!string.Equals(_chromeSig, sig, StringComparison.Ordinal))
            {
                _chromeSig = sig;
                _bgHost.SetSize(w, h);
                _bgHost.RemoveChildren(0, -1, true);
                UiWidgets.DrawRoundBox(_bgHost, 0f, 0f, w, h, theme.SidebarBg, theme.Px(12f), theme.CardBorder);

                _searchHost.SetXY(pad, pad);
                _searchHost.SetSize(innerW, searchH);
                _searchHost.RemoveChildren(0, -1, true);
                _searchInput = UiWidgets.InputBox(
                    _searchHost, 0f, 0f, innerW, searchH,
                    theme.Font(16), SearchText, loc.Get("search_mods"), theme,
                    changed =>
                    {
                        if (string.Equals(SearchText, changed, StringComparison.Ordinal)) return;
                        SearchText = changed;
                        _scrollY = 0f;
                        _onSearchChanged?.Invoke(changed);
                    });
            }

            float listY = pad + searchH + theme.Px(8f);
            float listH = Math.Max(40f, h - listY - pad);
            _listHost.SetXY(pad, listY);
            _listHost.SetSize(innerW, listH);
            _listHost.RemoveChildren(0, -1, true);

            _scroll = new UiWidgets.VerticalScrollView(innerW, listH);
            _listHost.AddChild(_scroll);

            float curY = 0f;
            float rowGap = theme.Px(6f);

            if (configurableMods.Count == 0 && inactiveMods.Count == 0)
            {
                UiWidgets.Label(_scroll, loc.Get("no_mods"), theme.Font(16), 4f, 8f, innerW - 8f, theme.TextPx(56f),
                    theme.SidebarTextMuted, singleLine: false, shrink: false);
            }
            else
            {
                for (int i = 0; i < configurableMods.Count; i++)
                {
                    curY = RenderConfigurableRow(
                        configurableMods[i], curY, innerW, selectedModId,
                        theme, loc, tracker, onSelectMod, onQuickToggleMaster);
                    curY += rowGap;
                }

                if (inactiveMods.Count > 0)
                {
                    curY += theme.Px(6f);
                    float hdrH = theme.MinControlHeight(38f);
                    string arrow = _showInactiveGroup ? "▾ " : "▸ ";
                    string grpLabel = arrow + loc.Get("unconfigured_group") + " (" + inactiveMods.Count + ")";
                    UiWidgets.Button(_scroll, grpLabel, 0f, curY, innerW, hdrH, theme.Font(15),
                        theme.ModRowBg, theme.SidebarTextMuted, theme.Px(10f),
                        () =>
                        {
                            _showInactiveGroup = !_showInactiveGroup;
                            _onSearchChanged?.Invoke(SearchText);
                        },
                        theme.ModRowBorder);
                    curY += hdrH + rowGap;

                    if (_showInactiveGroup)
                    {
                        for (int i = 0; i < inactiveMods.Count; i++)
                        {
                            curY = RenderInactiveRow(inactiveMods[i], curY, innerW, selectedModId, theme, loc, onSelectMod);
                            curY += rowGap;
                        }
                    }
                }
            }

            _scroll.EnsureBoundsCorrect();
            if (_scroll.scrollPane != null && _scrollY > 0f)
                _scroll.scrollPane.SetPosY(_scrollY, false);
        }

        private float RenderConfigurableRow(
            ResolvedModSchema schema,
            float y,
            float w,
            string selectedModId,
            SettingsTheme theme,
            SettingsLocalization loc,
            SessionEditTracker tracker,
            Action<string> onSelectMod,
            Action<ModContext, string, bool> onQuickToggleMaster)
        {
            ModContext ctx = schema.Context;
            bool selected = string.Equals(ctx.ModId, selectedModId, StringComparison.OrdinalIgnoreCase);
            bool hasUndo = tracker.HasUndo(ctx);
            float rowH = theme.MinControlHeight(68f);

            var row = new GComponent { opaque = true, touchable = true };
            row.SetXY(0f, y);
            row.SetSize(w, rowH);
            _scroll.AddChild(row);

            Color bg = selected ? theme.ModRowSelectedBg : theme.ModRowBg;
            Color? border = selected ? (Color?)theme.Gold : (Color?)theme.ModRowBorder;
            UiWidgets.DrawRoundBox(row, 0f, 0f, w, rowH, bg, theme.Px(12f), border, touchable: true);

            // Native circular tab dot (white when gold-selected, hot pink when unselected)
            float dotD = theme.Px(10f);
            float dotX = theme.Px(10f);
            var dot = new GGraph { touchable = false };
            dot.SetXY(dotX, (rowH - dotD) * 0.5f);
            dot.SetSize(dotD, dotD);
            dot.DrawEllipse(dotD, dotD, selected ? Color.white : theme.Primary);
            row.AddChild(dot);

            bool hasMaster = !string.IsNullOrEmpty(schema.MasterEnabledKey);
            float toggleW = hasMaster ? theme.Px(48f) : 0f;
            float toggleH = theme.Px(26f);
            float rightReserve = hasMaster ? (toggleW + theme.Px(16f)) : theme.Px(10f);
            float textX = dotX + dotD + theme.Px(8f);
            float textW = Math.Max(40f, w - textX - rightReserve);

            string title = schema.DisplayName;
            if (hasUndo) title = "● " + title;
            UiWidgets.Label(row, title, theme.Font(17), textX, theme.TextPx(8f), textW, theme.TextPx(28f),
                selected ? theme.ModRowSelectedText : theme.SidebarTextPrimary, bold: true);

            string sub = ctx.ModId + " · " + loc.Format("mod_field_count", schema.AllFields.Count);
            Color subColor = selected ? theme.ModRowSelectedSub : theme.SidebarTextMuted;
            if (hasMaster && !schema.MasterEnabledValue)
            {
                sub = ctx.ModId + " · " + loc.Get("mod_disabled_note");
                subColor = selected ? theme.ModRowSelectedSub : theme.WarningText;
            }

            UiWidgets.Label(row, sub, theme.Font(14), textX, theme.TextPx(38f), textW, theme.TextPx(22f), subColor);

            if (hasMaster)
            {
                string masterKey = schema.MasterEnabledKey;
                bool masterVal = schema.MasterEnabledValue;
                UiWidgets.ToggleSwitch(row, w - toggleW - theme.Px(10f), (rowH - toggleH) * 0.5f,
                    toggleW, toggleH, masterVal, theme,
                    next => onQuickToggleMaster?.Invoke(ctx, masterKey, next));
            }

            row.onClick.Add((EventContext e) =>
            {
                e.StopPropagation();
                UiWidgets.PlayClickSound();
                onSelectMod?.Invoke(ctx.ModId);
            });

            return y + rowH;
        }

        private float RenderInactiveRow(
            ResolvedModSchema schema,
            float y,
            float w,
            string selectedModId,
            SettingsTheme theme,
            SettingsLocalization loc,
            Action<string> onSelectMod)
        {
            ModContext ctx = schema.Context;
            bool selected = string.Equals(ctx.ModId, selectedModId, StringComparison.OrdinalIgnoreCase);
            float rowH = theme.MinControlHeight(60f);

            var row = new GComponent { opaque = true, touchable = true };
            row.SetXY(0f, y);
            row.SetSize(w, rowH);
            _scroll.AddChild(row);

            bool failed = ctx.State == ModLifecycleState.Failed;
            Color bg = selected ? theme.ModRowSelectedBg : theme.ModRowBg;
            Color border = selected ? theme.Gold : (failed ? theme.DangerText : theme.ModRowBorder);
            UiWidgets.DrawRoundBox(row, 0f, 0f, w, rowH, bg, theme.Px(10f), border, touchable: true);

            string stateText = FormatModState(ctx, loc);
            UiWidgets.Label(row, schema.DisplayName, theme.Font(16), theme.Px(10f), theme.TextPx(7f),
                w - theme.Px(20f), theme.TextPx(26f),
                selected ? theme.ModRowSelectedText : theme.SidebarTextPrimary, bold: selected);
            UiWidgets.Label(row, ctx.ModId + " · " + stateText, theme.Font(14), theme.Px(10f), theme.TextPx(34f),
                w - theme.Px(20f), theme.TextPx(20f),
                selected ? theme.ModRowSelectedSub : (failed ? theme.DangerText : theme.SidebarTextMuted));

            row.onClick.Add((EventContext e) =>
            {
                e.StopPropagation();
                UiWidgets.PlayClickSound();
                onSelectMod?.Invoke(ctx.ModId);
            });

            return y + rowH;
        }

        internal static string FormatModState(ModContext ctx, SettingsLocalization loc)
        {
            if (ctx == null) return string.Empty;
            switch (ctx.State)
            {
                case ModLifecycleState.Initialized:
                    return loc.Get("mod_state_running");
                case ModLifecycleState.Failed:
                    return loc.Get("mod_state_failed");
                case ModLifecycleState.Stopped:
                    return loc.Get("mod_state_stopped");
                default:
                    return loc.Get("mod_state_loading");
            }
        }
    }
}
