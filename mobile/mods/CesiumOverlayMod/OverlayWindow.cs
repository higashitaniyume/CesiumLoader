// Options polling plus the seven page bodies (including the live ModConfig editor and
// multi-source Console log viewer). The panel is rebuilt into `body` whenever the visible
// content would change; the shell (blob/panel/nav) is untouched while it scrolls.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CesiumAndroid;
using CesiumLoader.SDK.Mods;
using FairyGUI;
using UnityEngine;

namespace CesiumOverlayMod
{
    public sealed partial class OverlayController
    {
        private OverlayOptions options = OverlayOptions.Defaults();
        private string optionsRaw;

        /// <summary>Hold this long on a config row to jump into that mod's detail page.</summary>
        private const float LongPressSeconds = .45f;
        private const int ConsoleLines = 40;

        private string longPressRow;
        private int longPressTouch = -1;
        private float longPressAt;
        private Vector2 longPressStart;
        private bool longPressFired;

        // Inline live config editor state (for exact numeric / text / key inputs).
        private string editingModId;
        private string editingFieldKey;
        private string editingDraft;
        private bool editingNeedsFocus;

        // Selected log source on the Console page.
        private string consoleSource = "errors";

        internal OverlayOptions Options => options;

        private string OptionsPath => AndroidApi.GetLoaderPath("data", "toys-overlay.txt");

        private void ClearInlineEditor()
        {
            editingModId = null;
            editingFieldKey = null;
            editingDraft = null;
            editingNeedsFocus = false;
            try
            {
                if (GRoot.inst != null && GRoot.inst.focus is GTextInput) GRoot.inst.focus = null;
            }
            catch { }
        }

        private bool PollOptions()
        {
            try
            {
                string path = OptionsPath;
                string raw = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
                if (raw == optionsRaw) return false;
                optionsRaw = raw;
                if (string.IsNullOrWhiteSpace(raw)) return false;
                options = OverlayOptions.Parse(raw);
                if (page >= OverlayPresentation.Pages.Length) page = 0;
                return true;
            }
            catch (Exception error)
            {
                AndroidApi.ShowNotice("悬浮窗设置读取失败，保留当前设置：" + error.Message);
                return false;
            }
        }

        private void SaveSize(float w, float h) => Save(current =>
        {
            current.Width = OverlayOptions.Clamp(w, .65f, 1.6f, 1f);
            current.Height = OverlayOptions.Clamp(h, .65f, 1.6f, 1f);
        });

        private void SaveOpacity(float value) => Save(current =>
            current.Opacity = OverlayOptions.Clamp(value, .25f, 1f, .5f));

        private void SaveFontScale(float value) => Save(current =>
            current.FontScale = OverlayOptions.Clamp(value, .8f, 1.4f, 1f));

        /// <summary>Idle seconds before the blob dims; 0 disables the fade entirely.</summary>
        private void SaveIdleSeconds(float value) => Save(current =>
            current.IdleSeconds = OverlayOptions.Clamp(value, 0f, 60f, 5f));

        private void SaveIdleOpacity(float value) => Save(current =>
            current.IdleOpacity = OverlayOptions.Clamp(value, .15f, 1f, .35f));

        private void SavePreviousSpeed(float value) => Save(current =>
            current.PreviousSpeed = OverlayOptions.Clamp(value, 1f, 10f, 1f));

        /// <summary>
        /// Applies a speed, then remembers the last successful non-default multiplier.
        /// Choosing 1.0x keeps the shared session memory for the resume action.
        /// </summary>
        private void SetSpeed(double target)
        {
            // Go through the shared panel entry so the loader-side speed state stays in sync.
            SpeedPanel.Choose(target);
            float remember = (float)SpeedPanel.SavedSpeed;
            if (remember > 1.0001f && Mathf.Abs(Options.PreviousSpeed - remember) > .0001f)
                SavePreviousSpeed(remember);
        }

        /// <summary>Restores original speed, or resumes the latest successful multiplier.</summary>
        private void RestoreSpeed()
        {
            if (LocalSpeed.SelectedSpeed > 1.0001) { SetSpeed(1); return; }
            float target = SpeedPanel.SavedSpeed > 1.0001 ? (float)SpeedPanel.SavedSpeed
                : Mathf.Clamp(Options.PreviousSpeed, 1f, 10f);
            if (target <= 1.0001f) { AndroidApi.ShowNotice("还没有可恢复的倍速"); return; }
            SetSpeed(target);
        }

        /// <summary>Remembers where the blob sits (vertical fraction + docked edge) across restarts.</summary>
        private void SaveDockPosition(float centre, string dockedEdge)
        {
            if (height <= 0f) return;
            float fraction = Mathf.Clamp01(centre / height);
            string normalizedEdge = OverlayOptions.NormalizeEdge(dockedEdge);
            Save(current =>
            {
                current.Center = OverlayOptions.Clamp(fraction, 0f, 1f, -1f);
                if (normalizedEdge.Length > 0) current.Edge = normalizedEdge;
            });
        }

        /// <summary>
        /// Merges one change into the newest on-disk options and writes it back atomically.
        /// Re-reading first means a concurrent APK save (groups, opacity) is never clobbered.
        /// </summary>
        private void Save(Action<OverlayOptions> mutate)
        {
            try
            {
                var latest = OverlayOptions.Defaults();
                string path = OptionsPath;
                if (File.Exists(path)) latest = OverlayOptions.Parse(File.ReadAllText(path));
                mutate(latest);
                string encoded = latest.Encode();
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                string temp = path + ".game-tmp";
                File.WriteAllText(temp, encoded);
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
                optionsRaw = encoded;
                options = latest;
            }
            catch (Exception error)
            {
                AndroidApi.ShowNotice("悬浮窗设置保存失败：" + error.Message);
            }
        }

        // ---- page bodies ---------------------------------------------------------------
        private bool BodyAlive => body != null && !body.isDisposed && body.parent != null;

        private void Render()
        {
            if (panel == null || panel.isDisposed || mode != ShellMode.Expanded) return;
            string key = BuildContentKey();
            if (key == contentKey) { if (BodyAlive) body.visible = true; return; }
            if (FingerDown && !forceRender) { renderPending = true; if (BodyAlive) body.visible = true; return; }
            if (BodyAlive) body.visible = false;
            contentKey = key;

            float scroll = 0f;
            if (BodyAlive)
            {
                if (body.scrollPane != null) scroll = body.scrollPane.posY;
                body.Dispose();
            }
            body = null;
            body = new OverlayScrollView(Mathf.Max(1f, panel.width - Px(32)),
                Mathf.Max(1f, panel.height - Px(64) - Px(24)));
            body.name = "overlay.body";
            body.SetXY(Px(16), Px(64));
            panel.AddChild(body);
            if (scroll > 0f && body.scrollPane != null) body.scrollPane.SetPosY(scroll, false);

            switch (OverlayPresentation.Pages[page].Key)
            {
                case "apps":
                    if (openModPage >= 0 && openMod != null) RenderActions(openMod);
                    else RenderApps();
                    break;
                case "speed": RenderSpeed(); break;
                case "config": RenderConfig(); break;
                case "keys": RenderScreenKeys(); break;
                case "settings": RenderSettings(); break;
                case "console": RenderConsole(); break;
                case "info": RenderInfo(); break;
            }

            body.EnsureBoundsCorrect();
            if (body.scrollPane != null) body.scrollPane.SetPosY(page == OverlayPresentation.KeysPage && resetKeyScroll ? 0 : scroll, false);
            resetKeyScroll = false;
        }

        private string BuildContentKey()
        {
            var sb = new StringBuilder(256);
            sb.Append(page).Append('|').Append(openMod ?? string.Empty)
                .Append('|').Append(OverlayTheme.Dark ? '1' : '0')
                .Append('|').Append(options.Opacity.ToString("F2", CultureInfo.InvariantCulture))
                .Append('|').Append(options.Width.ToString("F2", CultureInfo.InvariantCulture))
                .Append('|').Append(options.Height.ToString("F2", CultureInfo.InvariantCulture))
                .Append('|').Append(options.FontScale.ToString("F2", CultureInfo.InvariantCulture));

            if (openMod != null && (page == OverlayPresentation.ConfigPage || page == OverlayPresentation.AppsPage))
            {
                var mod = ModRegistry.Get(openMod);
                sb.Append("|rev:").Append(mod?.Config != null ? mod.Config.Revision : -1L)
                    .Append("|st:").Append(StateLabel(openMod))
                    .Append("|edit:").Append(editingFieldKey ?? string.Empty)
                    .Append(MappingSignature(openMod));
                foreach (var action in AndroidApi.GetActions(openMod))
                    sb.Append('|').Append(action.Id).Append(':').Append(action.Label).Append(':')
                        .Append(action.Get == null ? 'a' : SafeToggleValue(action) ? '1' : '0');
                return sb.ToString();
            }

            switch (page)
            {
                case OverlayPresentation.SpeedPage:
                    sb.Append("|sp:").Append(LocalSpeed.SelectedSpeed.ToString("F2", CultureInfo.InvariantCulture))
                        .Append("|prev:").Append(options.PreviousSpeed.ToString("F2", CultureInfo.InvariantCulture))
                        .Append("|saved:").Append(SpeedPanel.SavedSpeed.ToString("F2", CultureInfo.InvariantCulture));
                    break;

                case OverlayPresentation.KeysPage:
                    sb.Append('|').Append(keyRevision);
                    break;
                case OverlayPresentation.SettingsPage:
                    sb.Append("|idle:").Append(options.IdleSeconds.ToString("F1", CultureInfo.InvariantCulture))
                        .Append("|idleA:").Append(options.IdleOpacity.ToString("F2", CultureInfo.InvariantCulture))
                        .Append("|edge:").Append(options.Edge ?? string.Empty)
                        .Append("|g:").Append(options.Groups.Count);
                    for (int i = 0; i < options.Groups.Count; i++)
                        sb.Append(',').Append(options.Groups[i].Name).Append(':').Append(options.Groups[i].Mods.Count);
                    break;

                case OverlayPresentation.ConsolePage:
                    sb.Append("|log:").Append(consoleSource)
                        .Append('|').Append((int)(Time.realtimeSinceStartup / 1.5f));
                    break;

                case OverlayPresentation.InfoPage:
                    sb.Append("|n:").Append(CachedModIds().Count).Append('|').Append(Version);
                    break;

                case OverlayPresentation.AppsPage:
                    foreach (var shortcut in AndroidApi.Shortcuts)
                    {
                        bool state = false;
                        if (shortcut.IsToggle) { try { state = shortcut.Get(); } catch { state = false; } }
                        sb.Append("|sc:").Append(shortcut.ModId).Append('/').Append(shortcut.Id)
                            .Append('=').Append(shortcut.Label).Append(':').Append(state ? '1' : '0')
                            .Append(':').Append(shortcut.Detail);
                    }
                    foreach (var entry in MappedMods())
                    {
                        sb.Append("|map:").Append(entry.Key).Append('=').Append(entry.Value)
                            .Append(':').Append(StateLabel(entry.Key));
                        var toggle = FindMainToggle(entry.Key);
                        if (toggle != null) sb.Append(':').Append(SafeToggleValue(toggle) ? '1' : '0');
                    }
                    break;

                case OverlayPresentation.ConfigPage:
                    sb.Append("|g:").Append(options.Groups.Count);
                    for (int i = 0; i < options.Groups.Count; i++)
                        sb.Append(',').Append(options.Groups[i].Name).Append(':').Append(options.Groups[i].Mods.Count);
                    foreach (var id in CachedModIds())
                    {
                        var mod = ModRegistry.Get(id);
                        sb.Append('|').Append(id).Append(':').Append(StateLabel(id))
                            .Append(':').Append(mod?.Config != null ? mod.Config.Count : 0);
                    }
                    break;
            }
            return sb.ToString();
        }

        /// <summary>The dedicated speed page; the panel is now tall enough to spread it out.</summary>
        private void RenderSpeed()
        {
            float w = body.width;
            float y = 0f;

            Text(body, "当前倍速", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(28);
            var card = new GComponent { opaque = true };
            card.SetXY(0, y); card.SetSize(w, Px(132)); body.AddChild(card);
            RoundRect(card, w, Px(132), OverlayTheme.SurfaceContainerHigh, Px(18));
            var speedValue = Text(card, LocalSpeed.SelectedSpeed.ToString("0.0", CultureInfo.InvariantCulture) + "x",
                Font(44), 0, Px(14), w, Px(64), OverlayTheme.SpeedValue, true);
            speedValue.name = "speed.current";
            Text(card, "1.0x – 10.0x", Font(12), 0, Px(80), w, Px(22), OverlayTheme.OnSurfaceVariant, true);
            y += Px(142);

            double[] steps = { -.5, +.5 };
            float stepGap = Px(10);
            float stepWidth = (w - stepGap) / 2f;
            for (int i = 0; i < steps.Length; i++)
            {
                double delta = steps[i];
                bool enabled = LocalSpeed.SelectedSpeed + delta >= 1 && LocalSpeed.SelectedSpeed + delta <= 10;
                var button = Button(body, delta > 0 ? "+0.5x" : "-0.5x", "speed.step." + i,
                    i * (stepWidth + stepGap), y, stepWidth, Px(48),
                    () => Run(() => SetSpeed(LocalSpeed.SelectedSpeed + delta)),
                    OverlayTheme.SpeedButton, OverlayTheme.OnSurface);
                if (!enabled) { button.touchable = false; button.alpha = .48f; }
            }
            y += Px(58);

            // Preset stops read faster than repeated stepping on a small panel.
            float[] presets = { 1f, 1.5f, 2f, 3f, 5f };
            float presetGap = Px(6);
            float presetWidth = (w - presetGap * (presets.Length - 1)) / presets.Length;
            for (int i = 0; i < presets.Length; i++)
            {
                float target = presets[i];
                bool active = Mathf.Abs((float)LocalSpeed.SelectedSpeed - target) < .01f;
                Button(body, target.ToString("0.#", CultureInfo.InvariantCulture) + "x", "speed.preset." + i,
                    i * (presetWidth + presetGap), y, presetWidth, Px(40),
                    () => Run(() => SetSpeed(target)),
                    active ? OverlayTheme.SpeedPrimary : OverlayTheme.SurfaceContainerHigh,
                    active ? OverlayTheme.SpeedPrimaryText : OverlayTheme.OnSurface);
            }
            y += Px(56);

            // The label describes the next action; active acceleration must remain clickable.
            float remembered = SpeedPanel.SavedSpeed > 1.0001 ? (float)SpeedPanel.SavedSpeed
                : Mathf.Clamp(Options.PreviousSpeed, 1f, 10f);
            bool accelerated = LocalSpeed.SelectedSpeed > 1.0001;
            bool canRestore = accelerated || remembered > 1.0001f;
            string restoreLabel = accelerated ? "恢复原速（1.0x）" : "启用原变速" +
                (remembered > 1.0001f ? "（" + remembered.ToString("0.#", CultureInfo.InvariantCulture) + "x）" : "");
            var restore = Button(body, restoreLabel,
                "speed.restore", 0, y, w, Px(44),
                () => Run(RestoreSpeed),
                canRestore ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                canRestore ? OverlayTheme.OnPrimary : OverlayTheme.OnSurfaceVariant);
            restore.touchable = canRestore;
            if (!canRestore) restore.alpha = .55f;
            y += Px(56);

            Text(body, "变速会改写 Time.timeScale，游戏内动画会同步变化；收起悬浮窗或小窗切换后仍保持。",
                Font(12), 0, y, w, Px(40), OverlayTheme.OnSurfaceVariant); y += Px(46);
            Text(body, "初始为 1.0x，退出游戏后恢复。", Font(12), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant);
        }

        /// <summary>
        /// Mod configuration list: honours user-configured groups from the APK when present,
        /// falling back to a flat list. Every row enters the live config &amp; action detail page.
        /// </summary>
        private void RenderConfig()
        {
            float w = body.width;
            float y = 0f;

            if (openModPage >= 0 && openMod != null) { RenderActions(openMod); return; }

            var ids = AllMods();
            if (ids.Count == 0)
            {
                string notice = CachedModIds().Count <= 1
                    ? "尚未加载任何模组。"
                    : "没有可调的模组。带配置项、选项或按键映射的模组会列在这里。";
                Text(body, notice, Font(13), 0, y, w, Px(60), OverlayTheme.OnSurfaceVariant);
                return;
            }

            Text(body, "点按进入实时配置、开关与按键映射", Font(12), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(28);

            if (options.Groups.Count == 0)
            {
                foreach (var id in ids) y = RenderConfigRow(id, y);
                return;
            }

            var available = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
            var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool anySection = false;
            foreach (var group in options.Groups)
            {
                var members = new List<string>();
                foreach (var modId in group.Mods)
                    if (available.Contains(modId) && shown.Add(modId)) members.Add(modId);
                if (members.Count == 0) continue;
                anySection = true;
                Text(body, group.Name, Font(13), 0, y, w, Px(24), OverlayTheme.Primary); y += Px(28);
                foreach (var member in members) y = RenderConfigRow(member, y);
                y += Px(6);
            }

            var rest = new List<string>();
            foreach (var id in ids)
                if (!shown.Contains(id)) rest.Add(id);

            if (rest.Count > 0)
            {
                if (anySection)
                {
                    Text(body, "其他", Font(13), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant); y += Px(28);
                }
                foreach (var id in rest) y = RenderConfigRow(id, y);
            }
        }

        private List<string> AllMods()
        {
            var result = new List<string>();
            foreach (var id in CachedModIds())
            {
                if (string.Equals(id, "CesiumOverlayMod", StringComparison.OrdinalIgnoreCase)) continue;
                if (HasOptions(id)) result.Add(id);
            }
            return result;
        }

        private bool HasOptions(string id)
        {
            if (ModConfigLive.HasEditableConfig(ModRegistry.Get(id))) return true;
            var master = FindMainToggle(id);
            foreach (var action in AndroidApi.GetActions(id))
            {
                if (action.Id == "toys.status" || action.Id.StartsWith("toys.speed.")) continue;
                if (ReferenceEquals(action, master)) continue;
                return true;
            }
            foreach (var binding in KeyBindings(id))
                if (!string.IsNullOrWhiteSpace(binding.Keys)) return true;
            return false;
        }

        private float RenderConfigRow(string id, float y)
        {
            float w = body.width;
            var row = new GComponent { opaque = true };
            row.SetXY(0, y); row.SetSize(w, Px(58)); body.AddChild(row);
            RoundRect(row, w, Px(58), OverlayTheme.SurfaceContainerHigh, Px(14));
            var label = Text(row, ModCatalog.Name(id, AndroidApi.GetModName(id)), Font(15), Px(14), Px(4),
                w - Px(60), Px(28), OverlayTheme.OnSurface);
            label.verticalAlign = VertAlignType.Top;
            var mod = ModRegistry.Get(id);
            int cfgCount = mod?.Config != null && !string.Equals(id, OverlayPresentation.SpeedId, StringComparison.OrdinalIgnoreCase)
                ? mod.Config.Count : 0;
            string subtitle = cfgCount > 0 ? StateLabel(id) + " · " + cfgCount + " 项配置" : StateLabel(id);
            Text(row, subtitle, Font(11), Px(14), Px(30), w - Px(60), Px(20), OverlayTheme.OnSurfaceVariant);
            Text(row, "›", Font(16), w - Px(40), Px(14), Px(32), Px(30), OverlayTheme.OnSurfaceVariant, true);

            row.onClick.Add((EventContext context) => { context.StopPropagation(); OpenMod(id); });
            return y + Px(64);
        }

        private void TickLongPress()
        {
            if (longPressRow == null || longPressFired) return;
            int down = 0;
            Vector2 at = longPressStart;
            try
            {
                down = Stage.inst != null ? Stage.inst.touchCount : 0;
                if (down > 0) at = Stage.inst.touchPosition;
            }
            catch (Exception) { down = 0; }
            if (down == 0 || Vector2.Distance(at, longPressStart) > Px(12))
            {
                longPressRow = null; longPressTouch = -1; return;
            }
            if (Time.realtimeSinceStartup - longPressAt < LongPressSeconds) return;
            longPressFired = true;
            string id = longPressRow;
            longPressRow = null; longPressTouch = -1;
            forceRender = true;
            OpenMod(id);
            forceRender = false;
        }

        /// <summary>Multi-source log tail (Errors / Activity / Bootstrap / API) with unified export.</summary>
        private void RenderConsole()
        {
            float w = body.width;
            float y = 0f;

            float tabGap = Px(6);
            int tabCount = OverlayLogs.Sources.Length;
            float tabW = (w - tabGap * (tabCount - 1)) / tabCount;
            for (int i = 0; i < tabCount; i++)
            {
                var src = OverlayLogs.Sources[i];
                bool selected = string.Equals(consoleSource, src.Key, StringComparison.OrdinalIgnoreCase);
                Button(body, src.Label, "console.tab." + src.Key,
                    i * (tabW + tabGap), y, tabW, Px(36),
                    () => Run(() => { consoleSource = src.Key; }),
                    selected ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                    selected ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
            }
            y += Px(44);

            Button(body, "导出全部日志", "console.export", 0, y, w, Px(40),
                () => Run(ExportLog), OverlayTheme.PrimaryContainer, OverlayTheme.OnPrimaryContainer);
            y += Px(48);

            string activePath = OverlayLogs.ResolvePath(consoleSource);
            string fileHint = string.IsNullOrEmpty(activePath) ? "暂无日志文件" : Path.GetFileName(activePath);
            var lines = OverlayLogs.ReadTail(consoleSource, ConsoleLines);
            if (lines.Count == 0)
            {
                Text(body, fileHint + "（空）", Font(12), 0, y, w, Px(26), OverlayTheme.OnSurfaceVariant);
                return;
            }
            Text(body, fileHint + " · 最近 " + lines.Count + " 行", Font(11), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            foreach (var line in lines)
            {
                var text = Text(body, line, Font(10), 0, y, w, Px(18), OverlayTheme.OnSurfaceVariant);
                text.textFormat.color = OverlayTheme.OnSurfaceVariant;
                y += Px(20);
            }
        }

        private void RenderApps()
        {
            float w = body.width;
            float y = 0f;

            var shortcuts = AndroidApi.Shortcuts;
            var published = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (shortcuts.Count > 0)
            {
                Text(body, "快捷开关", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
                for (int i = 0; i < shortcuts.Count; i++)
                {
                    published.Add(shortcuts[i].ModId);
                    y = RenderShortcutRow(shortcuts[i], y);
                }
                y += Px(10);
            }

            var mapped = MappedMods();
            var rows = new List<KeyValuePair<string, string>>();
            foreach (var entry in mapped)
                if (!published.Contains(entry.Key)) rows.Add(entry);
            if (rows.Count > 0)
            {
                Text(body, "按键映射", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
                Text(body, "可以在『按键』页放到屏幕上", Font(13), 0, y, w, Px(24)); y += Px(26);
                foreach (var entry in rows) y = RenderModRow(entry.Key, y, entry.Value);
            }

            if (y <= 0f)
            {
                Text(body, "暂无可用快捷项。带快捷键的模组和已注册快捷功能的模组会出现在这里。",
                    Font(13), 0, 0, w, Px(60), OverlayTheme.OnSurfaceVariant);
            }
        }

        private float RenderShortcutRow(CesiumAndroid.ShortcutItem item, float y)
        {
            float w = body.width;
            bool on = false;
            if (item.IsToggle)
            {
                try { on = item.Get(); } catch (Exception) { on = false; }
            }

            var row = new GComponent { opaque = true };
            row.SetXY(0, y); row.SetSize(w, Px(58)); body.AddChild(row);
            RoundRect(row, w, Px(58),
                on ? OverlayTheme.PrimaryContainer : OverlayTheme.SurfaceContainerHigh, Px(14));
            var name = Text(row, item.Label, Font(15), Px(14), Px(4), w - Px(92), Px(28),
                on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurface);
            name.verticalAlign = VertAlignType.Top;
            string detail = string.IsNullOrEmpty(item.Detail) ? ModCatalog.Name(item.ModId, AndroidApi.GetModName(item.ModId)) : item.Detail;
            Text(row, detail, Font(11), Px(14), Px(30), w - Px(92), Px(20),
                on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant);
            if (item.IsToggle)
                Text(row, on ? "开" : "关", Font(12), w - Px(56), Px(18), Px(42), Px(22),
                    on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant, true);

            row.onClick.Add((EventContext context) =>
            {
                context.StopPropagation();
                Run(() => { if (item.Run != null) item.Run(); });
            });
            return y + Px(64);
        }

        private float RenderModRow(string id, float y, string chords = null)
        {
            float w = body.width;
            var toggle = FindMainToggle(id);
            bool on = toggle != null && SafeToggleValue(toggle);

            var row = new GComponent { opaque = true };
            row.SetXY(0, y); row.SetSize(w, Px(58)); body.AddChild(row);
            RoundRect(row, w, Px(58),
                on ? OverlayTheme.PrimaryContainer : OverlayTheme.SurfaceContainerHigh, Px(14));
            var name = Text(row, ModCatalog.Name(id, AndroidApi.GetModName(id)), Font(15), Px(14), Px(4),
                w - Px(92), Px(28), on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurface);
            name.verticalAlign = VertAlignType.Top;
            string detail = string.IsNullOrEmpty(chords) ? StateLabel(id) : StateLabel(id) + " · 按键 " + chords;
            Text(row, detail, Font(11), Px(14), Px(30), w - Px(92), Px(20),
                on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant);
            Text(row, on ? "开" : "关", Font(12), w - Px(56), Px(18), Px(42), Px(22),
                on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant, true);

            if (toggle != null)
            {
                row.onTouchBegin.Add((EventContext context) =>
                {
                    longPressRow = id;
                    longPressTouch = context.inputEvent.touchId;
                    longPressAt = Time.realtimeSinceStartup;
                    longPressStart = context.inputEvent.position;
                    longPressFired = false;
                });
                row.onTouchEnd.Add((EventContext context) =>
                {
                    if (context.inputEvent.touchId != longPressTouch) return;
                    bool fired = longPressFired;
                    longPressRow = null; longPressTouch = -1; longPressFired = false;
                    context.StopPropagation();
                    if (fired) return;
                    Run(() => SetToggle(toggle, !SafeToggleValue(toggle)));
                });
            }
            else
            {
                string chord = chords != null && chords.IndexOf('/') >= 0
                    ? chords.Substring(0, chords.IndexOf('/')).Trim()
                    : chords;
                row.onTouchBegin.Add((EventContext context) =>
                {
                    longPressRow = id;
                    longPressTouch = context.inputEvent.touchId;
                    longPressAt = Time.realtimeSinceStartup;
                    longPressStart = context.inputEvent.position;
                    longPressFired = false;
                });
                row.onTouchEnd.Add((EventContext context) =>
                {
                    if (context.inputEvent.touchId != longPressTouch) return;
                    bool fired = longPressFired;
                    longPressRow = null; longPressTouch = -1; longPressFired = false;
                    context.StopPropagation();
                    if (fired) return;
                    if (string.IsNullOrEmpty(chord)) { OpenMod(id); return; }
                    string source = id + ":row:tap";
                    Run(() => SendKey(id, source, chord, false));
                });
            }
            return y + Px(64);
        }

        private void OpenMod(string id)
        {
            if (string.Equals(id, OverlayPresentation.SpeedId, StringComparison.OrdinalIgnoreCase))
            {
                SelectPage(OverlayPresentation.SpeedPage);
                return;
            }
            ModConfigLive.TickPendingSaves(0f, force: true);
            ClearInlineEditor();
            openMod = id;
            openModPage = page;
            contentKey = null;
            Render();
        }

        private void RenderActions(string id)
        {
            float w = body.width;
            float y = 0f;
            var mod = ModRegistry.Get(id);

            Button(body, "‹ 返回", "actions.back", 0, y, Px(76), Px(32), () =>
            {
                ModConfigLive.TickPendingSaves(0f, force: true);
                ClearInlineEditor();
                int back = openModPage >= 0 ? openModPage : page;
                openMod = null; openModPage = -1;
                page = back;
                AndroidApi.ShowNotice(string.Empty);
                PaintChrome();
                contentKey = null;
                Render();
            }, OverlayTheme.SurfaceContainerHigh, OverlayTheme.Primary);

            if (ModConfigLive.HasEditableConfig(mod))
            {
                Button(body, "重读配置", "actions.reload", w - Px(92), y, Px(92), Px(32), () =>
                {
                    Run(() =>
                    {
                        ClearInlineEditor();
                        bool ok = ModConfigLive.ReloadFromDisk(mod);
                        AndroidApi.ShowNotice(ok ? "已从磁盘重新加载配置" : "配置文件不存在，保留当前配置");
                    });
                }, OverlayTheme.SurfaceContainerHigh, OverlayTheme.OnSurface);
            }
            y += Px(40);

            Text(body, ModCatalog.Name(id, AndroidApi.GetModName(id)), Font(20), 0, y, w, Px(32), OverlayTheme.OnSurface); y += Px(34);
            Text(body, ModCatalog.Description(id), Font(12), 0, y, w, Px(32), OverlayTheme.OnSurfaceVariant); y += Px(36);

            bool any = false;

            // ---- Live ModConfig Editor ----
            if (ModConfigLive.HasEditableConfig(mod))
            {
                var fields = ModConfigLive.ReadFields(mod);
                if (fields.Count > 0)
                {
                    any = true;
                    Text(body, "实时配置（即时生效）", Font(14), 0, y, w, Px(24), OverlayTheme.Primary); y += Px(30);
                    for (int i = 0; i < fields.Count; i++)
                        y = RenderLiveConfigField(mod, fields[i], y);
                    y += Px(6);
                }
            }

            // ---- Custom Mod Actions ----
            var master = FindMainToggle(id);
            bool hasCustomActions = false;
            foreach (var action in AndroidApi.GetActions(id))
            {
                if (action.Id == "toys.status" || action.Id.StartsWith("toys.speed.")) continue;
                if (ReferenceEquals(action, master)) continue;
                if (!hasCustomActions)
                {
                    hasCustomActions = true;
                    Text(body, "模组操作", Font(14), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant); y += Px(30);
                }
                any = true;
                var item = action;
                if (item.IsToggle)
                {
                    bool on = SafeToggleValue(item);
                    var row = new GComponent { opaque = true };
                    row.SetXY(0, y); row.SetSize(w, Px(48)); body.AddChild(row);
                    RoundRect(row, w, Px(48),
                        on ? OverlayTheme.PrimaryContainer : OverlayTheme.SurfaceContainerHigh, Px(12));
                    Text(row, ModCatalog.ActionName(item.Label, true), Font(14), Px(12), 0, w - Px(76), Px(48),
                        on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurface).verticalAlign = VertAlignType.Middle;
                    Text(row, on ? "开" : "关", Font(12), w - Px(56), Px(13), Px(42), Px(22),
                        on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant, true);
                    row.onClick.Add((EventContext context) =>
                    {
                        context.StopPropagation();
                        Run(() => SetToggle(item, !SafeToggleValue(item)));
                    });
                }
                else
                {
                    Button(body, ModCatalog.ActionName(item.Label, false), "action." + item.Id, 0, y, w, Px(40),
                        () => Run(() => item.Run?.Invoke()), OverlayTheme.SurfaceContainerHigh, OverlayTheme.OnSurface);
                }
                y += Px(52);
            }

            if (!any && KeyBindings(id).Count == 0)
            {
                Text(body, "此模组没有可调配置项。", Font(12), 0, y, w, Px(30), OverlayTheme.OnSurfaceVariant);
                y += Px(34);
            }

            y = RenderKeyMappings(id, y);
            Text(body, "状态：" + StateLabel(id), Font(12), 0, y, w, Px(26), OverlayTheme.OnSurfaceVariant);
        }

        private float RenderLiveConfigField(ModContext mod, LiveConfigField field, float y)
        {
            float w = body.width;
            string title = string.Equals(field.Key, "enabled", StringComparison.OrdinalIgnoreCase)
                ? "模组总开关 (" + field.Key + ")"
                : field.Key;
            bool hasDesc = !string.IsNullOrEmpty(field.Description);
            bool editingThis = string.Equals(editingModId, mod.ModId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(editingFieldKey, field.Key, StringComparison.Ordinal);

            switch (field.Kind)
            {
                case LiveFieldKind.Boolean:
                {
                    bool on = field.Value is bool b && b;
                    float rowH = hasDesc ? Px(62) : Px(48);
                    var row = new GComponent { opaque = true };
                    row.SetXY(0, y); row.SetSize(w, rowH); body.AddChild(row);
                    RoundRect(row, w, rowH,
                        on ? OverlayTheme.PrimaryContainer : OverlayTheme.SurfaceContainerHigh, Px(12));
                    Text(row, title, Font(14), Px(12), hasDesc ? Px(6) : Px(10), w - Px(70), Px(26),
                        on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurface);
                    if (hasDesc)
                        Text(row, field.Description, Font(11), Px(12), Px(34), w - Px(70), Px(22),
                            on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant);
                    Text(row, on ? "开" : "关", Font(12), w - Px(54), (rowH - Px(22)) * .5f, Px(42), Px(22),
                        on ? OverlayTheme.OnPrimaryContainer : OverlayTheme.OnSurfaceVariant, true);
                    row.onClick.Add((EventContext context) =>
                    {
                        context.StopPropagation();
                        Run(() => ApplyLiveConfig(mod, field.Key, !on, deferDiskSave: false));
                    });
                    return y + rowH + Px(6);
                }

                case LiveFieldKind.Integer:
                case LiveFieldKind.Float:
                {
                    float headerH = hasDesc ? Px(48) : Px(26);
                    float cardH = headerH + Px(46);
                    var card = new GComponent { opaque = true };
                    card.SetXY(0, y); card.SetSize(w, cardH); body.AddChild(card);
                    RoundRect(card, w, cardH, OverlayTheme.SurfaceContainerHigh, Px(12));
                    Text(card, title, Font(13), Px(12), Px(4), w - Px(24), Px(22), OverlayTheme.OnSurface);
                    if (hasDesc)
                        Text(card, field.Description, Font(11), Px(12), Px(26), w - Px(24), Px(20), OverlayTheme.OnSurfaceVariant);

                    float ctrlY = headerH + Px(4);
                    float btnW = Px(52);
                    float valW = Mathf.Max(Px(60), w - Px(24) - btnW * 2 - Px(12));
                    Button(card, "−", "cfg.dec." + field.Key, Px(12), ctrlY, btnW, Px(34),
                        () => Run(() => ApplyLiveConfig(mod, field.Key, ModConfigLive.StepNumber(field, -1), deferDiskSave: true)),
                        OverlayTheme.SpeedButton, OverlayTheme.OnSurface);
                    Button(card, field.Display, "cfg.val." + field.Key, Px(12) + btnW + Px(6), ctrlY, valW, Px(34),
                        () => Run(() => BeginInlineEdit(mod.ModId, field.Key, field.Display)),
                        OverlayTheme.SurfaceContainer, OverlayTheme.Primary);
                    Button(card, "+", "cfg.inc." + field.Key, Px(12) + btnW + valW + Px(12), ctrlY, btnW, Px(34),
                        () => Run(() => ApplyLiveConfig(mod, field.Key, ModConfigLive.StepNumber(field, +1), deferDiskSave: true)),
                        OverlayTheme.SpeedButton, OverlayTheme.OnSurface);

                    y += cardH + Px(6);
                    if (editingThis) y = RenderInlineEditor(mod, field, y);
                    return y;
                }

                case LiveFieldKind.Choice:
                {
                    float headerH = hasDesc ? Px(48) : Px(26);
                    float cardH = headerH + Px(44);
                    var card = new GComponent { opaque = true };
                    card.SetXY(0, y); card.SetSize(w, cardH); body.AddChild(card);
                    RoundRect(card, w, cardH, OverlayTheme.SurfaceContainerHigh, Px(12));
                    Text(card, title, Font(13), Px(12), Px(4), w - Px(24), Px(22), OverlayTheme.OnSurface);
                    if (hasDesc)
                        Text(card, field.Description, Font(11), Px(12), Px(26), w - Px(24), Px(20), OverlayTheme.OnSurfaceVariant);

                    string current = field.Display ?? string.Empty;
                    int count = field.Choices.Length;
                    float gap = Px(6);
                    float innerW = w - Px(24);
                    float pillW = (innerW - gap * (count - 1)) / count;
                    for (int i = 0; i < count; i++)
                    {
                        string option = field.Choices[i];
                        bool selected = string.Equals(current, option, StringComparison.OrdinalIgnoreCase);
                        Button(card, option, "cfg.opt." + field.Key + "." + i,
                            Px(12) + i * (pillW + gap), headerH + Px(4), pillW, Px(34),
                            () => Run(() => ApplyLiveConfig(mod, field.Key, option, deferDiskSave: false)),
                            selected ? OverlayTheme.Primary : OverlayTheme.SurfaceContainer,
                            selected ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
                    }
                    return y + cardH + Px(6);
                }

                case LiveFieldKind.Key:
                case LiveFieldKind.Text:
                {
                    float rowH = hasDesc ? Px(66) : Px(50);
                    var card = new GComponent { opaque = true };
                    card.SetXY(0, y); card.SetSize(w, rowH); body.AddChild(card);
                    RoundRect(card, w, rowH, OverlayTheme.SurfaceContainerHigh, Px(12));
                    float editW = Px(58);
                    float textW = w - Px(28) - editW;
                    string prefix = field.Kind == LiveFieldKind.Key ? "[键位] " : string.Empty;
                    Text(card, prefix + title + " = " + (string.IsNullOrEmpty(field.Display) ? "(空)" : field.Display),
                        Font(13), Px(12), hasDesc ? Px(6) : Px(12), textW, Px(24), OverlayTheme.OnSurface);
                    if (hasDesc)
                        Text(card, field.Description, Font(11), Px(12), Px(34), textW, Px(24), OverlayTheme.OnSurfaceVariant);
                    Button(card, editingThis ? "收起" : "编辑", "cfg.edit." + field.Key,
                        w - editW - Px(10), (rowH - Px(34)) * .5f, editW, Px(34),
                        () => Run(() =>
                        {
                            if (editingThis) ClearInlineEditor();
                            else BeginInlineEdit(mod.ModId, field.Key, field.Value as string ?? string.Empty);
                        }),
                        editingThis ? OverlayTheme.Primary : OverlayTheme.SurfaceContainer,
                        editingThis ? OverlayTheme.OnPrimary : OverlayTheme.Primary);

                    y += rowH + Px(6);
                    if (editingThis) y = RenderInlineEditor(mod, field, y);
                    return y;
                }

                default:
                {
                    float rowH = hasDesc ? Px(58) : Px(44);
                    var card = new GComponent { opaque = true };
                    card.SetXY(0, y); card.SetSize(w, rowH); body.AddChild(card);
                    RoundRect(card, w, rowH, OverlayTheme.SurfaceContainerHigh, Px(12));
                    Text(card, title, Font(13), Px(12), Px(4), w - Px(24), Px(22), OverlayTheme.OnSurfaceVariant);
                    Text(card, hasDesc ? field.Description + " · " + field.Display : field.Display,
                        Font(11), Px(12), Px(26), w - Px(24), Px(22), OverlayTheme.OnSurfaceVariant);
                    return y + rowH + Px(6);
                }
            }
        }

        private void BeginInlineEdit(string modId, string key, string initial)
        {
            editingModId = modId;
            editingFieldKey = key;
            editingDraft = initial ?? string.Empty;
            editingNeedsFocus = true;
        }

        private float RenderInlineEditor(ModContext mod, LiveConfigField field, float y)
        {
            float w = body.width;
            float boxH = Px(94);
            var box = new GComponent { opaque = true };
            box.SetXY(0, y); box.SetSize(w, boxH); body.AddChild(box);
            RoundRect(box, w, boxH, OverlayTheme.SurfaceContainer, Px(12), border: true);

            RoundRect(box, w - Px(20), Px(36), OverlayTheme.Surface, Px(8));
            var inputBg = box.GetChildAt(box.numChildren - 1);
            inputBg.SetXY(Px(10), Px(8));

            var input = new GTextInput
            {
                name = "cfg.input." + field.Key,
                singleLine = true,
                editable = true,
                keyboardInput = true,
                text = editingDraft ?? string.Empty,
                verticalAlign = VertAlignType.Middle,
            };
            var fmt = input.textFormat;
            fmt.size = Font(14);
            fmt.color = OverlayTheme.OnSurface;
            input.textFormat = fmt;
            input.SetXY(Px(16), Px(8));
            input.SetSize(w - Px(32), Px(36));
            input.onChanged.Add(() => { editingDraft = input.text; });
            Action commit = () => Run(() =>
            {
                string raw = input.isDisposed ? editingDraft : input.text;
                if (!ModConfigLive.TryParseInput(field, raw, out object parsed, out string err))
                {
                    AndroidApi.ShowNotice(err);
                    return;
                }
                ClearInlineEditor();
                ApplyLiveConfig(mod, field.Key, parsed, deferDiskSave: false);
            });
            input.onSubmit.Add(() => commit());
            box.AddChild(input);

            if (editingNeedsFocus)
            {
                editingNeedsFocus = false;
                try { input.RequestFocus(); } catch { }
            }

            float half = (w - Px(28)) / 2f;
            Button(box, "应用", "cfg.apply." + field.Key, Px(10), Px(50), half, Px(34),
                commit, OverlayTheme.Primary, OverlayTheme.OnPrimary);
            Button(box, "取消", "cfg.cancel." + field.Key, Px(18) + half, Px(50), half, Px(34),
                () => Run(ClearInlineEditor), OverlayTheme.SurfaceContainerHigh, OverlayTheme.OnSurface);

            return y + boxH + Px(6);
        }

        private void ApplyLiveConfig(ModContext mod, string key, object value, bool deferDiskSave)
        {
            var outcome = ModConfigLive.ApplyScalar(mod, key, value, deferDiskSave, Time.realtimeSinceStartup);
            if (ModConfigLive.IsKeyField(key) || key.Equals("enabled", StringComparison.OrdinalIgnoreCase))
                RefreshScreenBindings(false);
            switch (outcome)
            {
                case LiveSaveOutcome.Saved:
                    AndroidApi.ShowNotice(key + " 已实时生效并保存");
                    break;
                case LiveSaveOutcome.PendingDebounce:
                    AndroidApi.ShowNotice(key + " = " + ModConfigLive.ToJsonToken(value) + "（已实时生效）");
                    break;
                case LiveSaveOutcome.MemoryOnly:
                    AndroidApi.ShowNotice(key + " 已在本局生效（配置文件只读，未持久化）");
                    break;
            }
        }

        private void RenderInfo()
        {
            float w = body.width;
            float y = 0f;
            Text(body, "Cesium Android FloatingWindow", Font(20), 0, y, w, Px(32), OverlayTheme.OnSurface); y += Px(36);
            Text(body, "悬浮窗 " + Version, Font(13), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant); y += Px(30);
            Text(body, "已加载模组：" + CachedModIds().Count + " 个", Font(12), 0, y, w, Px(26), OverlayTheme.OnSurfaceVariant);
        }

        /// <summary>Appearance/size controls, all persisted through the shared options file.</summary>
        private void RenderSettings()
        {
            float w = body.width;
            float y = 0f;

            Text(body, "不透明度", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            float[] opacities = { .5f, .7f, .85f, 1f };
            float gap = Px(6);
            float cell = (w - gap * 3) / 4f;
            for (int i = 0; i < opacities.Length; i++)
            {
                float value = opacities[i];
                bool active = Mathf.Abs(Options.Opacity - value) < .02f;
                Button(body, Mathf.RoundToInt(value * 100f) + "%", "settings.opacity." + i,
                    i * (cell + gap), y, cell, Px(38),
                    () => Run(() => { SaveOpacity(value); MarkLayoutDirty(); }),
                    active ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                    active ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
            }
            y += Px(46);

            Text(body, "字体大小", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            float[] fonts = { .85f, 1f, 1.15f, 1.3f };
            float fontGap = Px(6);
            float fontCell = (w - fontGap * 3) / 4f;
            for (int i = 0; i < fonts.Length; i++)
            {
                float value = fonts[i];
                bool active = Mathf.Abs(Options.FontScale - value) < .03f;
                Button(body, Mathf.RoundToInt(value * 100f) + "%", "settings.font." + i,
                    i * (fontCell + fontGap), y, fontCell, Px(38),
                    () => Run(() => SaveFontScale(value)),
                    active ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                    active ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
            }
            y += Px(46);

            Text(body, "闲置淡出", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            float[] idleWaits = { 0f, 3f, 5f, 10f };
            string[] idleLabels = { "不淡出", "3 秒", "5 秒", "10 秒" };
            float idleGap = Px(6);
            float idleCell = (w - idleGap * 3) / 4f;
            for (int i = 0; i < idleWaits.Length; i++)
            {
                float value = idleWaits[i];
                bool active = Mathf.Abs(Options.IdleSeconds - value) < .01f;
                Button(body, idleLabels[i], "settings.idle." + i,
                    i * (idleCell + idleGap), y, idleCell, Px(38),
                    () => Run(() => { SaveIdleSeconds(value); MarkLayoutDirty(); }),
                    active ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                    active ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
            }
            y += Px(46);

            Text(body, "闲置后的浓度", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            float[] idleAlphas = { .2f, .35f, .55f, .75f };
            float alphaGap = Px(6);
            float alphaCell = (w - alphaGap * 3) / 4f;
            for (int i = 0; i < idleAlphas.Length; i++)
            {
                float value = idleAlphas[i];
                bool active = Mathf.Abs(Options.IdleOpacity - value) < .02f;
                Button(body, Mathf.RoundToInt(value * 100f) + "%", "settings.idleOpacity." + i,
                    i * (alphaCell + alphaGap), y, alphaCell, Px(38),
                    () => Run(() => { SaveIdleOpacity(value); MarkLayoutDirty(); }),
                    active ? OverlayTheme.Primary : OverlayTheme.SurfaceContainerHigh,
                    active ? OverlayTheme.OnPrimary : OverlayTheme.OnSurface);
            }
            y += Px(46);

            Text(body, "模组配置分组", Font(13), 0, y, w, Px(22), OverlayTheme.OnSurfaceVariant); y += Px(26);
            if (options.Groups.Count == 0)
            {
                Text(body, "尚未分组，全部模组平铺显示在「模组配置」页。在 App 的「悬浮窗」页可创建最多 8 个分组。",
                    Font(12), 0, y, w, Px(44), OverlayTheme.OnSurfaceVariant);
                y += Px(50);
            }
            else
            {
                foreach (var group in options.Groups)
                {
                    Text(body, group.Name + "  ·  " + group.Mods.Count + " 个模组",
                        Font(12), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant);
                    y += Px(28);
                }
                y += Px(6);
            }

            Text(body, "深浅色跟随手机设置；配色来自 App 的 Material You 取色，"
                + "在 App 内切换主题后游戏内立即生效，无需重启。",
                Font(12), 0, y, w, Px(44), OverlayTheme.OnSurfaceVariant); y += Px(50);
            Text(body, "当前方案：" + (OverlayTheme.Dark ? "深色" : "浅色") + " · 停靠侧：" + (edge == "right" ? "右" : "左"),
                Font(12), 0, y, w, Px(24), OverlayTheme.OnSurfaceVariant);
        }

        // ---- catalogue helpers ---------------------------------------------------------
        private CesiumAndroid.ActionItem FindMainToggle(string id)
        {
            var actions = AndroidApi.GetActions(id);
            CesiumAndroid.ActionItem fallback = null;
            foreach (var action in actions)
            {
                if (action.Id == "toys.enabled") return action;
                if (fallback == null && action.IsToggle) fallback = action;
            }
            return fallback;
        }

        private static bool SafeToggleValue(CesiumAndroid.ActionItem item)
        {
            try { return item.Get != null && item.Get(); }
            catch { return false; }
        }

        private static void SetToggle(CesiumAndroid.ActionItem item, bool value)
        {
            item.Set?.Invoke(value);
        }

        private string StateLabel(string id)
        {
            var mod = ModRegistry.Get(id);
            if (mod == null) return "未运行";
            switch (mod.State)
            {
                case ModLifecycleState.Initialized:
                    return "运行中";
                case ModLifecycleState.Loaded:
                case ModLifecycleState.Initializing:
                    return "加载中";
                case ModLifecycleState.Failed:
                    return "加载失败";
                default:
                    string state = mod.State.ToString();
                    if (state == "Enabled") return "运行中";
                    if (state == "Faulted") return "加载失败";
                    return "未运行";
            }
        }

        private void ExportLog()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string target = AndroidApi.GetLoaderPath("data", "toys-log-" + stamp + ".log");
            var text = new StringBuilder();
            text.Append("Cesium Android FloatingWindow ").Append(Version).Append('\n');
            text.Append("导出时间 ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append('\n');
            text.Append("屏幕 ").Append(Screen.width).Append('x').Append(Screen.height)
                .Append(" · 方案 ").Append(OverlayTheme.Dark ? "深色" : "浅色").Append('\n');
            text.Append("倍速 ").Append(LocalSpeed.SelectedSpeed.ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
            text.Append("分组 ").Append(options.Groups.Count).Append('\n');

            foreach (var id in CachedModIds())
                text.Append("[mod] ").Append(id).Append(' ').Append(StateLabel(id)).Append('\n');

            OverlayLogs.AppendExportBundle(text);

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
                File.WriteAllText(target, text.ToString());
                AndroidApi.ShowNotice("日志已导出：" + target);
            }
            catch (Exception error)
            {
                AndroidApi.LogError(error.ToString());
                AndroidApi.ShowNotice("日志导出失败：" + error.Message);
            }
        }

        private void Run(Action action)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                AndroidApi.LogError(error.ToString());
                AndroidApi.ShowNotice(ModCatalog.HasChinese(error.Message) ? error.Message : "操作失败，请检查模组日志");
            }
            contentKey = null;
            if (FingerDown && !forceRender) renderPending = true;
            else Render();
        }
    }
}
