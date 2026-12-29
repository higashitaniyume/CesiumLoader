using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CesiumOverlayMod
{
    internal sealed class ScreenKey
    {
        internal string Mod = "", Id, Chord = "", Note = "";
        internal bool Enabled = true;
        internal float X, Y;
        internal bool Custom => Mod.Length == 0;
        internal const string Prefix = "screen:";
        internal string Source => Prefix + Mod.Length + ":" + Mod + Id;

        internal static string Caption(string value)
        {
            // The Android player strips StringInfo. Walk UTF-16 without splitting a
            // surrogate pair, combining marks, flag pairs or joined emoji at the cut.
            string text = (value ?? "").Trim().Replace('\r', ' ').Replace('\n', ' ');
            if (text.Length <= 8) return text;
            int count = 0;
            bool join = false, regional = false;
            for (int i = 0; i < text.Length;)
            {
                int code = text[i];
                int size = 1;
                if (code >= 0xd800 && code <= 0xdbff && i + 1 < text.Length &&
                    text[i + 1] >= 0xdc00 && text[i + 1] <= 0xdfff)
                {
                    code = 0x10000 + ((code - 0xd800) << 10) + text[i + 1] - 0xdc00;
                    size = 2;
                }
                bool flag = code >= 0x1f1e6 && code <= 0x1f1ff;
                bool continuation = join || (regional && flag) || code == 0x200d ||
                    (code >= 0x1f3fb && code <= 0x1f3ff) || (code >= 0xe0100 && code <= 0xe01ef);
                if (size == 1 && code >= 0x300)
                {
                    var category = char.GetUnicodeCategory(text[i]);
                    continuation |= category == UnicodeCategory.NonSpacingMark ||
                        category == UnicodeCategory.SpacingCombiningMark || category == UnicodeCategory.EnclosingMark;
                }
                if (!continuation && ++count > 8) return text.Substring(0, i);
                regional = flag && !regional;
                join = code == 0x200d;
                i += size;
            }
            return text;
        }

        internal static string Short(string chord)
        {
            string[] parts = chord.Split('+');
            for (int i = 0; i < parts.Length; i++)
            {
                string key = parts[i].Trim();
                switch (key.ToLowerInvariant())
                {
                    case "leftcontrol": case "rightcontrol": case "ctrl": key = "Ctrl"; break;
                    case "leftshift": case "rightshift": key = "Shift"; break;
                    case "leftalt": case "rightalt": key = "Alt"; break;
                    case "backquote": key = "\u0060"; break;
                    case "space": key = "空格"; break;
                    case "escape": key = "Esc"; break;
                    case "return": key = "回车"; break;
                    case "uparrow": key = "↑"; break;
                    case "downarrow": key = "↓"; break;
                    case "leftarrow": key = "←"; break;
                    case "rightarrow": key = "→"; break;
                    default:
                        if (key.StartsWith("Alpha", StringComparison.OrdinalIgnoreCase) && key.Length == 6)
                            key = key.Substring(5);
                        if (key.StartsWith("Keypad", StringComparison.OrdinalIgnoreCase))
                            key = "N" + key.Substring(6).Replace("Plus", "+").Replace("Minus", "-")
                                .Replace("Multiply", "×").Replace("Divide", "÷").Replace("Period", ".");
                        break;
                }
                parts[i] = key;
            }
            return string.Join("+", parts);
        }
    }

    internal sealed class ScreenKeyOptions
    {
        internal const int Limit = 24, MaxBytes = 65536;
        internal bool Visible = true;
        internal float Opacity = .7f;
        internal readonly List<ScreenKey> Keys = new List<ScreenKey>();
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        private static string Pack(string value) => Convert.ToBase64String(Utf8.GetBytes(value));
        private static string Unpack(string value) => Utf8.GetString(Convert.FromBase64String(value));
        private static bool Number(string value, out float n)
        {
            if (!float.TryParse(value, NumberStyles.Float, Invariant, out n) ||
                float.IsNaN(n) || float.IsInfinity(n)) return false;
            n = Math.Max(0, Math.Min(1, n));
            return true;
        }

        internal string Encode()
        {
            var text = new StringBuilder("version=1\nvisible=").Append(Visible ? 1 : 0)
                .Append("\nopacity=").Append(Opacity.ToString("R", Invariant)).Append('\n');
            foreach (var k in Keys)
                text.Append("key=").Append(Pack(k.Mod)).Append('|').Append(Pack(k.Id)).Append('|')
                    .Append(Pack(k.Custom ? k.Chord : "")).Append('|').Append(Pack(ScreenKey.Caption(k.Note)))
                    .Append('|').Append(k.Enabled ? 1 : 0).Append('|').Append(k.X.ToString("R", Invariant))
                    .Append('|').Append(k.Y.ToString("R", Invariant)).Append('\n');
            if (text.Length > MaxBytes || Keys.Count > Limit) throw new FormatException();
            return text.ToString();
        }

        // Only a genuinely empty file is equivalent to a fresh installation.
        internal static ScreenKeyOptions Parse(string raw)
        {
            if (raw == null || raw.Length > MaxBytes || Utf8.GetByteCount(raw) > MaxBytes) return null;
            if (raw.Length == 0) return new ScreenKeyOptions();
            if (raw[0] == '\ufeff') raw = raw.Substring(1);
            var lines = raw.Replace("\r\n", "\n").Split('\n');
            if (lines[0] != "version=1") return null;
            var options = new ScreenKeyOptions();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines)
            {
                if (line == "visible=0" || line == "visible=1") options.Visible = line == "visible=1";
                else if (line.StartsWith("opacity=", StringComparison.Ordinal) && Number(line.Substring(8), out float a))
                    options.Opacity = Math.Max(.3f, a);
                else if (line.StartsWith("key=", StringComparison.Ordinal) && options.Keys.Count < Limit)
                {
                    string[] f = line.Substring(4).Split('|');
                    if (f.Length != 7 || (f[4] != "0" && f[4] != "1") ||
                        !Number(f[5], out float x) || !Number(f[6], out float y)) continue;
                    try
                    {
                        var k = new ScreenKey { Mod = Unpack(f[0]), Id = Unpack(f[1]), Chord = Unpack(f[2]),
                            Note = ScreenKey.Caption(Unpack(f[3])), Enabled = f[4] == "1", X = x, Y = y };
                        if (string.IsNullOrWhiteSpace(k.Id) || (k.Custom && string.IsNullOrWhiteSpace(k.Chord)) ||
                            !seen.Add(k.Source)) continue;
                        options.Keys.Add(k);
                    }
                    catch (FormatException) { }
                    catch (ArgumentException) { }
                }
            }
            return options;
        }
    }
}
