using System;
using System.Collections.Generic;

namespace CesiumOverlayMod
{
    internal enum KeyAction { None, Tap, Hold, Release, Drag, Save }

    // One owner per button. Whichever happens first, movement or a hold, locks the gesture.
    internal sealed class ScreenKeyGesture
    {
        internal int? Owner { get; private set; }
        private float startX, startY, startTime, distance;
        internal float DX { get; private set; }
        internal float DY { get; private set; }
        private KeyAction mode;

        internal bool Begin(int id, float x, float y, float now, float threshold)
        {
            if (Owner.HasValue) return false;
            Owner = id;
            startX = x; startY = y; startTime = now; distance = threshold;
            mode = KeyAction.None;
            return true;
        }

        // The UI probe and the Unity touch use physical pixels. Allow for float
        // rounding when FairyGUI flips the vertical coordinate twice.
        internal bool HitCaptured(int id, float x, float y, float probeX, float probeY) =>
            Owner == id && Math.Abs(x - probeX) < .5f && Math.Abs(y - probeY) < .5f;

        internal KeyAction Tick(float now)
        {
            if (!Owner.HasValue || mode != KeyAction.None || now - startTime < .30f) return KeyAction.None;
            return mode = KeyAction.Hold;
        }

        internal KeyAction Move(int id, float x, float y)
        {
            if (Owner != id || mode == KeyAction.Hold) return KeyAction.None;
            DX = x - startX; DY = y - startY;
            if (DX * DX + DY * DY >= distance * distance) mode = KeyAction.Drag;
            return mode;
        }

        internal KeyAction End(int id)
        {
            if (Owner != id) return KeyAction.None;
            Owner = null;
            return mode == KeyAction.Hold ? KeyAction.Release :
                mode == KeyAction.Drag ? KeyAction.Save : KeyAction.Tap;
        }

        // Also release an outstanding tap pulse when the view disappears.
        internal KeyAction Cancel()
        {
            Owner = null;
            return KeyAction.Release;
        }
    }

    internal struct KeyBounds
    {
        internal readonly float Left, Top, Width, Height;
        internal KeyBounds(float left, float top, float width, float height)
        {
            Left = left; Top = top; Width = width; Height = height;
        }
        internal bool Overlaps(KeyBounds b) => Left < b.Left + b.Width && Left + Width > b.Left &&
            Top < b.Top + b.Height && Top + Height > b.Top;
    }

    internal sealed class KeyLayout
    {
        private readonly float width, height, unit;
        internal KeyLayout(float width, float height, float unit)
        {
            this.width = width; this.height = height; this.unit = unit;
        }

        // X and Y are the centre of the circle, including when a caption is added later.
        internal KeyBounds Bounds(float x, float y, string note)
        {
            float w = Math.Min(width, unit * Math.Max(56, 14 * note.Length + 12));
            float h = Math.Min(height, unit * (note.Length == 0 ? 56 : 80));
            return new KeyBounds(Math.Max(0, Math.Min(width - w, x * width - w / 2)),
                Math.Max(0, Math.Min(height - h, y * height + 28 * unit - h)), w, h);
        }

        internal void Store(ScreenKey key, KeyBounds box)
        {
            key.X = (box.Left + box.Width / 2) / width;
            key.Y = (box.Top + box.Height - 28 * unit) / height;
        }

        /// <param name="right">Fill from the right side; callers pass the side opposite the rail so
        /// new buttons are not hidden behind the open panel.</param>
        internal bool Place(ScreenKey key, List<KeyBounds> used, bool right)
        {
            // A little below the middle, within thumb reach and clear of the corners; the rest of
            // the column above and below is used once that spot is taken.
            float middle = height * .62f;
            int steps = (int)Math.Ceiling(height / (8 * unit));
            for (float x = 48 * unit; x <= width; x += 8 * unit)
                for (int step = 0; step <= 2 * steps; step++)
                {
                    float y = middle + (step % 2 == 0 ? -step / 2 : step / 2 + 1) * 8 * unit;
                    if (y < 0 || y > height) continue;
                    var box = Bounds(right ? 1 - x / width : x / width, y / height, key.Note);
                    var padded = new KeyBounds(box.Left - 4 * unit, box.Top - 4 * unit,
                        box.Width + 8 * unit, box.Height + 8 * unit);
                    bool free = true;
                    foreach (var other in used)
                        if (padded.Overlaps(other)) { free = false; break; }
                    if (!free) continue;
                    Store(key, box);
                    return true;
                }
            return false;
        }
    }
}
