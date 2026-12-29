// Multi-source log reader & exporter for the Console page: API log, mod errors,
// mod activity, and mobile bootstrap log — all using HybridCLR-safe File/Directory APIs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CesiumAndroid;

namespace CesiumOverlayMod
{
    internal static class OverlayLogs
    {
        internal sealed class LogSource
        {
            internal readonly string Key;
            internal readonly string Label;
            internal LogSource(string key, string label) { Key = key; Label = label; }
        }

        internal static readonly LogSource[] Sources =
        {
            new LogSource("errors", "错误"),
            new LogSource("activity", "行为"),
            new LogSource("boot", "引导"),
            new LogSource("api", "API"),
        };

        internal static string ResolvePath(string key)
        {
            try
            {
                switch (key)
                {
                    case "errors":
                        return ResolveEnvOrLatest("CESIUM_ERROR_LOG_FILE", "mod-errors-*.log", "mod-errors.log");
                    case "activity":
                        return ResolveEnvOrLatest("CESIUM_ACTIVITY_LOG_FILE", "activity-mod-*.log", "activity-mod.log");
                    case "boot":
                        return ResolveEnvOrLatest(null, "bootstrap-*.log", "bootstrap-error-*.txt");
                    case "api":
                    default:
                        return AndroidApi.LogPath;
                }
            }
            catch
            {
                return AndroidApi.LogPath;
            }
        }

        internal static List<string> ReadTail(string key, int limit, int maxLineWidth = 104)
        {
            var result = new List<string>();
            try
            {
                string path = ResolvePath(key);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;
                string content = File.ReadAllText(path);
                if (string.IsNullOrEmpty(content)) return result;

                // Walk backwards from the end so huge logs only materialize the last [limit] non-empty lines.
                var reversed = new List<string>(limit);
                int end = content.Length;
                while (end > 0 && reversed.Count < limit)
                {
                    int nl = content.LastIndexOf('\n', end - 1);
                    int start = nl + 1;
                    int len = end - start;
                    if (len > 0 && content[start + len - 1] == '\r') len--;
                    if (len > 0)
                    {
                        string line = content.Substring(start, len);
                        if (maxLineWidth > 0 && line.Length > maxLineWidth)
                            line = line.Substring(0, maxLineWidth) + "…";
                        reversed.Add(line);
                    }
                    end = nl;
                }
                for (int i = reversed.Count - 1; i >= 0; i--) result.Add(reversed[i]);
            }
            catch (Exception error)
            {
                AndroidApi.LogError("OverlayLogs.ReadTail(" + key + "): " + error.Message);
            }
            return result;
        }

        internal static void AppendExportBundle(StringBuilder text)
        {
            foreach (var source in Sources)
            {
                string path = ResolvePath(source.Key);
                text.Append("\n=== ").Append(source.Label)
                    .Append(" (").Append(string.IsNullOrEmpty(path) ? "无" : Path.GetFileName(path)).Append(") ===\n");
                var lines = ReadTail(source.Key, 200, 0);
                if (lines.Count == 0) text.Append("(空)\n");
                else
                {
                    for (int i = 0; i < lines.Count; i++) text.Append(lines[i]).Append('\n');
                }
            }
        }

        private static string ResolveEnvOrLatest(string envVar, string pattern, string fallbackName)
        {
            if (!string.IsNullOrEmpty(envVar))
            {
                string envPath = Environment.GetEnvironmentVariable(envVar);
                if (!string.IsNullOrEmpty(envPath) && File.Exists(envPath)) return envPath;
            }
            string logsDir = Environment.GetEnvironmentVariable("CESIUM_LOG_DIR");
            if (string.IsNullOrEmpty(logsDir)) logsDir = AndroidApi.LogsDirectory;
            if (!Directory.Exists(logsDir)) return null;

            string latest = FindLatestByName(logsDir, pattern);
            if (!string.IsNullOrEmpty(latest)) return latest;
            if (!string.IsNullOrEmpty(fallbackName))
            {
                if (fallbackName.IndexOf('*') >= 0) return FindLatestByName(logsDir, fallbackName);
                string direct = Path.Combine(logsDir, fallbackName);
                if (File.Exists(direct)) return direct;
            }
            return null;
        }

        private static string FindLatestByName(string dir, string pattern)
        {
            try
            {
                string[] files = Directory.GetFiles(dir, pattern);
                if (files == null || files.Length == 0) return null;
                Array.Sort(files, StringComparer.Ordinal);
                return files[files.Length - 1];
            }
            catch
            {
                return null;
            }
        }
    }
}
