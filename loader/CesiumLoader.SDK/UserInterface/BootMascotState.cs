using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 加载界面小人抽签的持久状态(跨启动避重)。
    ///
    /// 文件: <c>&lt;加载器目录&gt;\boot-mascot.json</c>, 内容
    /// <c>{ "last": "Hero107_04_Walk_PC", "recent": ["...", "..."] }</c>。
    /// 只保留最近 N 条(受 boot-overlay.json 的 mascotAvoidRecentCount 约束, 上限 50)。
    /// 任何读写失败都静默降级为"不避重", 不影响界面。
    /// </summary>
    internal static class BootMascotState
    {
        internal const string FileName = "boot-mascot.json";
        private const int MaxRecentStored = 50;

        private static readonly object _sync = new object();
        private static List<string> _recent;
        private static bool _loaded;

        /// <summary>最近抽到过的动画 key(最早的在前)。</summary>
        internal static string ReadRecent()
        {
            lock (_sync)
            {
                EnsureLoadedLocked();
                return BootMascotPool.SerializeRecent(_recent);
            }
        }

        /// <summary>记录本次抽到的 key; 连续重复不重复入队。</summary>
        internal static void RememberPick(string key)
        {
            if (string.IsNullOrEmpty(key)) return;

            lock (_sync)
            {
                EnsureLoadedLocked();
                if (_recent.Count > 0 && string.Equals(_recent[_recent.Count - 1], key, StringComparison.Ordinal))
                {
                    // 同一个 key 连续出现(避重失败 / 固定模式)不必重复记录
                }
                else
                {
                    _recent.Add(key);
                    while (_recent.Count > MaxRecentStored) _recent.RemoveAt(0);
                }
                WriteLocked();
            }
        }

        internal static void ResetForTesting()
        {
            lock (_sync)
            {
                _recent = new List<string>();
                _loaded = true;
            }
        }

        private static void EnsureLoadedLocked()
        {
            if (_loaded) return;
            _loaded = true;
            _recent = new List<string>();

            try
            {
                string path = StatePath();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

                var map = CesiumJson.Deserialize(File.ReadAllText(path)) as IDictionary<string, object>;
                if (map == null) return;

                var values = CesiumJson.GetList<object>(map, "recent");
                for (int i = 0; i < values.Count; i++)
                {
                    string key = values[i] as string;
                    if (string.IsNullOrEmpty(key)) continue;
                    _recent.Add(key);
                }
                while (_recent.Count > MaxRecentStored) _recent.RemoveAt(0);
            }
            catch { }
        }

        private static void WriteLocked()
        {
            try
            {
                string path = StatePath();
                if (string.IsNullOrEmpty(path)) return;

                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var values = new List<object>(_recent.Count);
                for (int i = 0; i < _recent.Count; i++) values.Add(_recent[i]);

                var map = new Dictionary<string, object>
                {
                    ["last"] = _recent.Count > 0 ? _recent[_recent.Count - 1] : null,
                    ["recent"] = values
                };

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, CesiumJson.Serialize(map));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch
            {
                // 写不进去就只是不避重, 不打扰玩家
            }
        }

        private static string StatePath()
        {
            try
            {
                string dir = CesiumLoader.SDK.IO.Path.LoaderDirectory;
                if (string.IsNullOrEmpty(dir)) return null;
                return Path.Combine(dir, FileName);
            }
            catch { return null; }
        }
    }
}
