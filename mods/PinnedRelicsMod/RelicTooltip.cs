using System;
using CesiumLoader.SDK.Inputs;
using FairyGUI;
using UnityEngine;

namespace PinnedRelicsMod
{
    /// <summary>
    /// Hover window for the pinned icons, styled and timed like ToysBadgeMod's badge tooltip:
    /// shown at once while the mouse is over an icon, fixed beside that icon (not the cursor),
    /// hidden as soon as the mouse leaves. The icons stay non-touchable so the avatar button
    /// keeps every click; hover is found by polling the mouse position against icon rectangles.
    /// </summary>
    internal sealed class RelicTooltip : IDisposable
    {
        private const int SortingOrder = 30000;
        private const int FontSize = 18;
        private const float PadX = 10f, PadY = 7f, Gap = 8f, Margin = 4f, MinW = 60f, MinH = 28f;
        private static readonly Color Fill = new Color(0.05f, 0.06f, 0.09f, 0.95f);
        private static readonly Color Border = new Color(1f, 1f, 1f, 0.28f);
        private static readonly float[] OuterRadius = { 8f, 8f, 8f, 8f };
        private static readonly float[] InnerRadius = { 7f, 7f, 7f, 7f };

        private GComponent _box;
        private GGraph _border, _bg;
        private GTextField _text;
        private string _shownText;

        /// <summary>FairyGUI global coordinates (origin top-left) of the mouse.</summary>
        internal static bool TryMouse(out Vector2 mouse)
        {
            mouse = Vector2.zero;
            Vector2 unity;
            if (!InputService.TryGetMousePosition(out unity)) return false;
            mouse = new Vector2(unity.x, Screen.height - unity.y);
            return true;
        }

        /// <summary>
        /// anchor: the hovered icon, or null when the mouse is outside every icon.
        /// font: a game text format to copy the Chinese font from (may be null).
        /// </summary>
        internal void Update(GObject anchor, string text, TextFormat font)
        {
            if (anchor == null || anchor.isDisposed || string.IsNullOrEmpty(text)) { Hide(); return; }
            var root = GRoot.inst;
            if (root == null) return;
            if (!Ensure(root, font)) return;
            if (!string.Equals(text, _shownText, StringComparison.Ordinal)) Layout(text);
            Place(root, anchor);
            _box.visible = true;
        }

        private bool Ensure(GRoot root, TextFormat font)
        {
            if (_box != null && !_box.isDisposed && _box.parent == root) return true;
            Dispose();
            _box = new GComponent { name = "PinnedRelicsMod.Tooltip", touchable = false, opaque = false, sortingOrder = SortingOrder };
            _border = new GGraph { touchable = false };
            _bg = new GGraph { touchable = false };
            _text = new GTextField { touchable = false, autoSize = AutoSizeType.Both, UBBEnabled = true, textFormat = Format(font) };
            _box.AddChild(_border);
            _box.AddChild(_bg);
            _box.AddChild(_text);
            root.AddChild(_box);
            _box.visible = false;
            return true;
        }

        /// <summary>Same font as the game's HUD text (the default FairyGUI font may lack CJK glyphs).</summary>
        private static TextFormat Format(TextFormat source)
        {
            var format = new TextFormat();
            if (source != null) format.CopyFrom(source);
            if (string.IsNullOrEmpty(format.font))
                try { format.font = UIConfig.defaultFont; } catch { }
            format.size = FontSize;
            format.color = Color.white;
            format.outline = 0f;
            return format;
        }

        private void Layout(string text)
        {
            _text.text = text;
            float w = Mathf.Max(MinW, _text.textWidth + PadX * 2f);
            float h = Mathf.Max(MinH, _text.textHeight + PadY * 2f);
            _border.DrawRoundRect(w, h, Border, OuterRadius);
            _bg.SetXY(1f, 1f);
            _bg.DrawRoundRect(w - 2f, h - 2f, Fill, InnerRadius);
            _text.SetXY(PadX, PadY);
            _box.SetSize(w, h);
            _shownText = text;
        }

        /// <summary>Right of the icon, vertically centred; flipped to the left near the screen edge.</summary>
        private void Place(GRoot root, GObject anchor)
        {
            var tl = root.GlobalToLocal(anchor.LocalToGlobal(Vector2.zero));
            var br = root.GlobalToLocal(anchor.LocalToGlobal(new Vector2(anchor.width, anchor.height)));
            float w = _box.width, h = _box.height;
            float maxX = Mathf.Max(Margin, root.width - w - Margin);
            float maxY = Mathf.Max(Margin, root.height - h - Margin);
            float x = br.x + Gap;
            float y = (tl.y + br.y - h) * 0.5f;
            if (x > maxX) x = tl.x - w - Gap;
            x = Mathf.Clamp(x, Margin, maxX);
            y = Mathf.Clamp(y, Margin, maxY);
            _box.SetXY(Mathf.Round(x), Mathf.Round(y));
        }

        internal void Hide()
        {
            try { if (_box != null && !_box.isDisposed) _box.visible = false; } catch { }
        }

        public void Dispose()
        {
            try { if (_box != null && !_box.isDisposed) _box.Dispose(); } catch { }
            _box = null;
            _shownText = null;
        }
    }
}
