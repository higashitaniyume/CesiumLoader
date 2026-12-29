using System;
using System.Collections.Generic;
using System.Text;
using CesiumAndroid;
using CesiumLoader.SDK.Mods;

namespace CesiumOverlayMod
{
    public sealed partial class OverlayController
    {
        private ScreenKeyOptions screenKeys;
        private bool keyReadFailed;
        private int keyRevision;
        private string keySignature;
        private readonly List<ScreenBinding> keyBindings = new List<ScreenBinding>();
        private string KeyPath => AndroidApi.GetLoaderPath("data", "toys-keys.txt");

        private sealed class ScreenBinding
        {
            internal string Mod, Field, Label, Chord, Reason;
            internal bool Matches(ScreenKey key) => string.Equals(Mod, key.Mod, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Field, key.Id, StringComparison.OrdinalIgnoreCase);
        }

        private void LoadScreenKeys()
        {
            try
            {
                screenKeys = ScreenKeyFile.Load(KeyPath);
                keyReadFailed = screenKeys == null;
                if (keyReadFailed) AndroidApi.LogError("Screen keys: unsupported header or oversized file");
            }
            catch (Exception error)
            {
                keyReadFailed = true;
                AndroidApi.LogError("Reading screen keys: " + error);
            }
        }

        private void SaveScreenKeys(bool redraw = true)
        {
            if (keyReadFailed) return;
            try { ScreenKeyFile.Save(KeyPath, screenKeys); }
            catch (Exception error)
            {
                AndroidApi.LogError("Saving screen keys: " + error);
                KeyToast("按键设置未能保存，本次游戏仍可使用");
            }
            keyRevision++;
            if (redraw) SyncScreenKeys();
        }

        private static string BindingProblem(string id, string chord)
        {
            if (string.Equals(id, "TownTrainer", StringComparison.OrdinalIgnoreCase)) return "不支持模拟按键，请用「功能」页开关";
            if (string.IsNullOrWhiteSpace(chord) || chord.Trim().Equals("None", StringComparison.OrdinalIgnoreCase))
                return "未绑定，请先在模组配置中选键";
            if (!VirtualKeyboard.TryParse(chord, out _)) return "按键无效，请先修改模组配置";
            var mod = ModRegistry.Get(id);
            if (mod == null || (mod.State != ModLifecycleState.Initialized && mod.State.ToString() != "Enabled"))
                return "模组未运行";
            if (mod.Config != null && !mod.Config.GetBool("enabled", mod.Config.GetBool("Enabled", true)))
                return "请先启用模组";
            return null;
        }

        private void RefreshScreenBindings(bool repaint)
        {
            if (keyReadFailed) return;
            try { UpdateScreenBindings(repaint); }
            catch (Exception error)
            {
                // Keep the launcher usable if an optional key API is stripped by the game.
                keyReadFailed = true;
                AndroidApi.LogError("Screen keys: " + error);
            }
        }

        private void UpdateScreenBindings(bool repaint)
        {
            if (screenKeys == null) LoadScreenKeys();
            if (keyReadFailed) return;
            if (page != OverlayPresentation.KeysPage && !screenKeys.Keys.Exists(k => !k.Custom))
            {
                if (repaint && screenKeys.Keys.Count != 0) SyncScreenKeys(true);
                return;
            }
            var signature = new StringBuilder();
            keyBindings.Clear();
            foreach (string id in CachedModIds())
            {
                foreach (var b in KeyBindings(id, true))
                {
                    var row = new ScreenBinding { Mod = id, Field = b.Id, Label = b.Label, Chord = b.Keys ?? "",
                        Reason = BindingProblem(id, b.Keys) };
                    keyBindings.Add(row);
                    signature.Append(id).Append('|').Append(b.Id).Append('|').Append(b.Label)
                        .Append('|').Append(b.Keys).Append('|').Append(row.Reason).AppendLine();
                }
            }
            string updated = signature.ToString();
            if (updated == keySignature && !repaint) return;
            keySignature = updated;
            keyRevision++;
            if (keyLayer != null && !keyLayer.isDisposed) SyncScreenKeys(repaint);
        }

        private bool PlaceKey(ScreenKey key)
        {
            var used = new List<KeyBounds> { new KeyBounds(edge == "left" ? 0 : width - S,
                (restoreCY > 0 ? restoreCY : vCY) - S / 2, S, S) };
            foreach (var other in screenKeys.Keys)
                if (other != key) used.Add(keyLayout.Bounds(other.X, other.Y, other.Note));
            if (keyLayout.Place(key, used, edge != "right")) return true;
            KeyToast("没有空位，请先移动其他按键");
            return false;
        }
    }
}
