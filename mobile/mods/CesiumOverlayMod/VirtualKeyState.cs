using System;
using System.Collections.Generic;

namespace CesiumOverlayMod
{
    /// <summary>Frame-stable virtual keyboard. Sources share modifiers without releasing each other.</summary>
    internal sealed class VirtualKeyState
    {
        private sealed class Source
        {
            internal int[] Keys;
            internal int Start;
            internal int End;
        }
        private readonly Dictionary<string, Source> sources = new Dictionary<string, Source>();
        private HashSet<int> held = new HashSet<int>();
        private HashSet<int> down = new HashSet<int>();
        private HashSet<int> up = new HashSet<int>();
        private int sampled = int.MinValue;

        internal void Press(string source, int[] keys, int frame, bool pulse)
        {
            if (keys == null || keys.Length == 0) return;
            // Never change the input snapshot midway through the mod update loop.
            int start = StartFrame(source, keys, frame);
            sources[source] = new Source { Keys = (int[])keys.Clone(), Start = start,
                End = pulse ? start + 1 : int.MaxValue };
        }

        /// <summary>
        /// Pressing again while the same key is still down has to read as a new press, so the key
        /// goes up for one frame first. Without the gap quick repeated taps merge into one.
        /// </summary>
        private int StartFrame(string source, int[] keys, int frame)
        {
            Source old;
            if (sources.TryGetValue(source, out old))
                foreach (int key in keys)
                    if (Array.IndexOf(old.Keys, key) >= 0) return frame + 2;
            return frame + 1;
        }

        /// <summary>
        /// Holds the chord down for a whole number of frames and then releases it, which is what
        /// mods in "hold to act" mode need: they poll GetKey for a minimum duration instead of
        /// reacting to a single GetKeyDown edge, so a one-frame pulse produces no visible effect.
        /// </summary>
        internal void Press(string source, int[] keys, int frame, int frames)
        {
            if (keys == null || keys.Length == 0) return;
            int start = StartFrame(source, keys, frame);
            sources[source] = new Source { Keys = (int[])keys.Clone(), Start = start,
                End = start + Math.Max(2, frames) - 1 };
        }
        internal void Release(string source, int frame)
        {
            Source value;
            if (sources.TryGetValue(source, out value)) value.End = frame + 1;
        }
        internal bool HasSource(string source) { return sources.ContainsKey(source); }
        internal bool HasSourceLike(string prefix)
        {
            foreach (var item in sources)
                if (item.Key.StartsWith(prefix, StringComparison.Ordinal)) return true;
            return false;
        }
        internal void Advance(int frame)
        {
            if (sampled == frame) return;
            sampled = frame;
            var next = new HashSet<int>();
            var expired = new List<string>();
            foreach (var item in sources)
            {
                if (frame >= item.Value.End) { expired.Add(item.Key); continue; }
                if (frame >= item.Value.Start) foreach (int key in item.Value.Keys) next.Add(key);
            }
            foreach (string source in expired) sources.Remove(source);
            down = new HashSet<int>(next); down.ExceptWith(held);
            up = new HashSet<int>(held); up.ExceptWith(next);
            held = next;
        }
        internal bool Held(int key) { return held.Contains(key); }        internal bool Down(int key) { return down.Contains(key); }
        internal bool Up(int key) { return up.Contains(key); }
        internal void Clear()
        {
            sources.Clear(); held.Clear(); down.Clear(); up.Clear(); sampled = int.MinValue;
        }
    }
}
