using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Mods;
using UnityEngine;

namespace ModSettingsMod.Core
{
    public sealed class KeyConflictInfo
    {
        public string ModId { get; set; }
        public string ModName { get; set; }
        public string FieldKey { get; set; }
    }

    /// <summary>
    /// 按键录制归一化、鼠标侧键过滤、取消/清空语义及跨模组快捷键冲突检测。
    /// 纯托管无 Unity ECall 依赖。
    /// </summary>
    public static class KeyCaptureMapper
    {
        public static readonly KeyCode[] CapturableKeys = BuildCapturableKeys();

        public static readonly string[] AndroidPresets =
        {
            "None", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10",
            "H", "O", "T", "F", "Tab", "BackQuote", "Delete"
        };

        public static bool TryClassifyKey(KeyCode key, out string normalizedName, out bool isCancel, out bool isClear)
        {
            normalizedName = null;
            isCancel = false;
            isClear = false;

            if (key == KeyCode.None) return false;
            if (key == KeyCode.Escape)
            {
                isCancel = true;
                return true;
            }
            if (key == KeyCode.Backspace || key == KeyCode.Delete)
            {
                isClear = true;
                normalizedName = "None";
                return true;
            }

            // Exclude primary/right/middle mouse clicks so UI clicks never bind accidentally.
            if (key == KeyCode.Mouse0 || key == KeyCode.Mouse1 || key == KeyCode.Mouse2)
                return false;

            normalizedName = key.ToString();
            return !string.IsNullOrEmpty(normalizedName);
        }

        public static bool TryParseKeyCode(string raw, out KeyCode key)
        {
            key = KeyCode.None;
            if (string.IsNullOrWhiteSpace(raw)) return true;
            string trimmed = raw.Trim();
            if (string.Equals(trimmed, "None", StringComparison.OrdinalIgnoreCase))
                return true;
            return Enum.TryParse(trimmed, true, out key);
        }

        public static List<KeyConflictInfo> FindConflicts(
            string targetModId,
            string targetFieldKey,
            string keyName,
            IEnumerable<ModContext> allMods,
            string language)
        {
            var conflicts = new List<KeyConflictInfo>();
            if (string.IsNullOrWhiteSpace(keyName) ||
                string.Equals(keyName.Trim(), "None", StringComparison.OrdinalIgnoreCase) ||
                allMods == null)
                return conflicts;

            string norm = keyName.Trim();
            foreach (var mod in allMods)
            {
                if (mod == null || mod.Config == null) continue;
                var all = mod.Config.All;
                if (all == null) continue;

                foreach (var pair in all)
                {
                    if (string.Equals(mod.ModId, targetModId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(pair.Key, targetFieldKey, StringComparison.Ordinal))
                        continue;

                    if (!ConfigSchemaResolver.IsKeyFieldName(pair.Key)) continue;
                    string bound = pair.Value as string;
                    if (string.IsNullOrWhiteSpace(bound) ||
                        string.Equals(bound.Trim(), "None", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (string.Equals(bound.Trim(), norm, StringComparison.OrdinalIgnoreCase))
                    {
                        conflicts.Add(new KeyConflictInfo
                        {
                            ModId = mod.ModId,
                            ModName = ModCatalogInfo.GetDisplayName(mod, language),
                            FieldKey = pair.Key
                        });
                    }
                }
            }
            return conflicts;
        }

        private static KeyCode[] BuildCapturableKeys()
        {
            var list = new List<KeyCode>();
            // Control keys
            list.Add(KeyCode.Escape);
            list.Add(KeyCode.Backspace);
            list.Add(KeyCode.Delete);
            list.Add(KeyCode.Tab);
            list.Add(KeyCode.Space);
            list.Add(KeyCode.Return);
            list.Add(KeyCode.BackQuote);
            list.Add(KeyCode.Minus);
            list.Add(KeyCode.Equals);
            list.Add(KeyCode.LeftBracket);
            list.Add(KeyCode.RightBracket);
            list.Add(KeyCode.Backslash);
            list.Add(KeyCode.Semicolon);
            list.Add(KeyCode.Quote);
            list.Add(KeyCode.Comma);
            list.Add(KeyCode.Period);
            list.Add(KeyCode.Slash);

            // F1..F12
            for (KeyCode k = KeyCode.F1; k <= KeyCode.F12; k++) list.Add(k);
            // A..Z
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++) list.Add(k);
            // Alpha0..Alpha9
            for (KeyCode k = KeyCode.Alpha0; k <= KeyCode.Alpha9; k++) list.Add(k);
            // Keypad0..Keypad9 + ops
            for (KeyCode k = KeyCode.Keypad0; k <= KeyCode.Keypad9; k++) list.Add(k);
            list.Add(KeyCode.KeypadPlus);
            list.Add(KeyCode.KeypadMinus);
            list.Add(KeyCode.KeypadMultiply);
            list.Add(KeyCode.KeypadDivide);
            list.Add(KeyCode.KeypadEnter);

            // Navigation & Arrows
            list.Add(KeyCode.UpArrow);
            list.Add(KeyCode.DownArrow);
            list.Add(KeyCode.LeftArrow);
            list.Add(KeyCode.RightArrow);
            list.Add(KeyCode.Insert);
            list.Add(KeyCode.Home);
            list.Add(KeyCode.End);
            list.Add(KeyCode.PageUp);
            list.Add(KeyCode.PageDown);

            // Modifiers
            list.Add(KeyCode.LeftShift);
            list.Add(KeyCode.RightShift);
            list.Add(KeyCode.LeftControl);
            list.Add(KeyCode.RightControl);
            list.Add(KeyCode.LeftAlt);
            list.Add(KeyCode.RightAlt);

            // Side mouse buttons (Mouse3..Mouse6)
            list.Add(KeyCode.Mouse3);
            list.Add(KeyCode.Mouse4);
            list.Add(KeyCode.Mouse5);
            list.Add(KeyCode.Mouse6);

            return list.ToArray();
        }
    }
}
