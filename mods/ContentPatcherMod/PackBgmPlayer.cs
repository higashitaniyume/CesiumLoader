using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责按游戏 BGM 的实时 Wwise State（由 SDK <see cref="AudioEvents.BeforeBgmPlay"/> 提供）
    /// 为内容包 BGM 选择对应阶段的音频句柄。
    ///
    /// 状态监听、音量联动与淡出/淡入切歌均由 SDK 统一驱动，Windows 与 Android 共享同一套实现。
    /// </summary>
    internal sealed class PackBgmPlayer : IDisposable
    {
        private readonly ModLogger _log;
        private readonly Dictionary<string, object> _clipCache;
        private readonly Dictionary<string, Dictionary<string, string>> _statesByBasePath =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<object, Dictionary<string, string>> _statesByBaseClip =
            new Dictionary<object, Dictionary<string, string>>();
        private bool _subscribed;

        public bool HasStateMappings => _statesByBasePath.Count > 0 || _statesByBaseClip.Count > 0;

        public PackBgmPlayer(ModLogger log, Dictionary<string, object> clipCache)
        {
            _log = log;
            _clipCache = clipCache;
        }

        public void RegisterStates(object baseClip, Dictionary<string, string> stateToPhysicalPath)
        {
            if (baseClip == null || stateToPhysicalPath == null || stateToPhysicalPath.Count == 0) return;

            _statesByBaseClip[baseClip] = stateToPhysicalPath;
            if (baseClip is AudioClipHandle handle && !string.IsNullOrEmpty(handle.SourcePath))
            {
                _statesByBasePath[handle.SourcePath] = stateToPhysicalPath;
            }
        }

        public void Start()
        {
            if (_subscribed || !HasStateMappings) return;
            AudioEvents.BeforeBgmPlay += OnBeforeBgmPlay;
            _subscribed = true;
        }

        private void OnBeforeBgmPlay(object sender, BgmPlayEventArgs e)
        {
            if (e == null || !e.Cancel || e.CustomClip == null || string.IsNullOrEmpty(e.StateName)) return;

            Dictionary<string, string> stateMap = null;
            if (!_statesByBaseClip.TryGetValue(e.CustomClip, out stateMap) &&
                e.CustomClip is AudioClipHandle handle && !string.IsNullOrEmpty(handle.SourcePath))
            {
                _statesByBasePath.TryGetValue(handle.SourcePath, out stateMap);
            }

            if (stateMap == null || stateMap.Count == 0) return;

            string targetPath = BgmStates.Lookup(stateMap, e.StateName);
            if (string.IsNullOrEmpty(targetPath) || !File.Exists(targetPath)) return;

            if (e.CustomClip is AudioClipHandle currentHandle &&
                string.Equals(currentHandle.SourcePath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            object stateClip = GetOrLoadStateClip(targetPath);
            if (stateClip != null)
            {
                e.CustomClip = stateClip;
                _log.Debug($"BGM 状态选曲: {e.EventName} [{e.StateName}] -> {Path.GetFileName(targetPath)}");
            }
        }

        private object GetOrLoadStateClip(string physicalPath)
        {
            string cacheKey = "state\n" + physicalPath;
            if (_clipCache.TryGetValue(cacheKey, out object cached)) return cached;

            try
            {
                object clip = AudioService.LoadAudioFile(physicalPath, AudioChannel.Bgm);
                if (clip != null) _clipCache[cacheKey] = clip;
                return clip;
            }
            catch (Exception ex)
            {
                _log.Warn($"加载状态 BGM 失败 ({Path.GetFileName(physicalPath)}): {ex.Message}");
                return null;
            }
        }

        public void Dispose()
        {
            if (_subscribed)
            {
                AudioEvents.BeforeBgmPlay -= OnBeforeBgmPlay;
                _subscribed = false;
            }
            _statesByBasePath.Clear();
            _statesByBaseClip.Clear();
        }
    }
}
