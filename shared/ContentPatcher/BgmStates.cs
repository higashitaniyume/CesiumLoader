using System;
using System.Collections.Generic;
using System.IO;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>与主曲目同目录的 *.states.txt。支持明文状态和 Wwise 的两个十六进制短 ID。</summary>
    public static class BgmStates
    {
        public static bool IsMp3(string path) =>
            string.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase);

        public static bool UsePath(string path, string channel) =>
            IsMp3(path) || (string.Equals(channel, "Bgm", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase));

        public static Dictionary<string, string> Parse(string text)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text) || text.Length > 65536) return result;

            foreach (var line in text.Split('\n'))
            {
                int split = line.IndexOf('=');
                if (split <= 0) continue;
                string state = line.Substring(0, split).Trim();
                string file = line.Substring(split + 1).Trim();
                if (state.Length == 0 || state.StartsWith("#", StringComparison.Ordinal)) continue;
                // 仅接受同目录文件名，禁止路径穿越、设备路径与原生音频指令分隔符。
                if (file.IndexOfAny(new[] { '/', '\\', ':', '|', '"', '\0', '\r' }) >= 0 ||
                    file.Length <= 4 || !UsePath(file, "Bgm")) continue;
                result[state] = file;
            }
            return result;
        }

        public static string Lookup(Dictionary<string, string> map, string state)
        {
            if (string.IsNullOrEmpty(state)) return null;
            if (map.TryGetValue(state, out string name)) return name;
            int dot = state.IndexOf('.');
            if (dot <= 0 || dot == state.Length - 1) return null;
            string key = ShortId(state.Substring(0, dot)) + "." + ShortId(state.Substring(dot + 1));
            return map.TryGetValue(key, out name) ? name : null;
        }

        private static string ShortId(string value)
        {
            uint hash = 2166136261;
            foreach (char c in value.Trim().ToLowerInvariant())
                hash = unchecked(hash * 16777619u ^ c);
            return hash.ToString("x8");
        }
    }
}
