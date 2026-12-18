using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;

namespace ContentPatcherMod
{
    /// <summary>仅管理本内容包引擎实际接管的 Windows 原生 BGM。</summary>
    internal sealed class PackBgmPlayer : IDisposable
    {
        private readonly ModLogger _log;
        private readonly Dictionary<string, object> _clips;
        private BgmPlayEventArgs _track;
        private object _selected;
        private Dictionary<string, string> _states;
        private string _basePath, _current, _wanted, _lastState;
        private DateTime _nextTick, _nextStateCheck;
        private int _fade;
        private float _saved, _applied;
        private bool _ownsVolume;

        public PackBgmPlayer(ModLogger log, Dictionary<string, object> clips)
        {
            _log = log;
            _clips = clips;
        }

        // NativeAudioBackend 直接使用 SourcePath；长度、采样率等未知元数据留零。
        public static AudioClipHandle FileClip(string path) =>
            new AudioClipHandle(null, Path.GetFileNameWithoutExtension(path), 0, 0, 0, 0, path);

        public void Start() => AudioEvents.BeforeBgmPlay += BeforePlay;

        private void BeforePlay(object sender, BgmPlayEventArgs e)
        {
            Reset();
            if (ModHost.IsQuitting || !e.Cancel || !(e.CustomClip is AudioClipHandle clip) ||
                !_clips.ContainsValue(clip) || string.IsNullOrEmpty(clip.SourcePath)) return;

            _track = e;
            _selected = clip;
            _basePath = _current = _wanted = clip.SourcePath;
            try
            {
                string map = _basePath + ".states.txt";
                if (!File.Exists(map)) return;
                _states = BgmStates.Parse(File.ReadAllText(map));
                Resolve();
                if (_wanted != _current)
                {
                    _current = _wanted;
                    _selected = e.CustomClip = FileClip(_current);
                }
            }
            catch (Exception ex) { DisableStates(ex); }
        }

        private void DisableStates(Exception ex)
        {
            _states = null;
            _fade = 0;
            _log.Warn("动态音乐状态不可用，保留当前曲目: " + ex.Message);
        }

        private void Resolve()
        {
            string name = LiveState.Read(_track.BankId);
            if (name == null || name == _lastState) return;
            _lastState = name;
            string file = BgmStates.Lookup(_states, name);
            string path = file == null ? null : Path.Combine(Path.GetDirectoryName(_basePath), file);
            _wanted = File.Exists(path) ? path : _basePath;
            _log.Debug($"{_track.EventName} {name} -> {Path.GetFileName(_wanted)}");
        }

        private bool OwnsPlayback => _track != null && _track.Cancel &&
            ReferenceEquals(_selected, _track.CustomClip) &&
            _track.EventConfigId == AudioEvents.CurrentBgmEventConfigId &&
            AudioService.IsBgmOverrideActive && !AudioService.IsBgmMuteOnly;

        public void Step()
        {
            if (_track == null || ModHost.IsQuitting) return;
            var now = DateTime.UtcNow;
            if (now < _nextTick) return;
            _nextTick = now.AddMilliseconds(150);
            if (!OwnsPlayback) { Reset(); return; }
            if (!AudioService.IsBgmPlaying) return;

            if (_states != null && now >= _nextStateCheck)
            {
                _nextStateCheck = now.AddMilliseconds(150);
                try { Resolve(); }
                catch (Exception ex) { DisableStates(ex); }
            }

            try { UpdateVolumeAndTrack(now); }
            catch (Exception ex)
            {
                _log.Warn("停止跟踪当前 BGM: " + ex.Message);
                Reset();
            }
        }

        private void UpdateVolumeAndTrack(DateTime now)
        {
            if (!_ownsVolume) _saved = AudioService.GetVolume(AudioChannel.Bgm);
            float target = _saved * _track.CustomVolume;
            if (AudioService.SyncWithGameSettings)
                target *= Core.GameSettings.GetMasterVolume() * Core.GameSettings.GetBGMVolume() / 10000f;
            target = Math.Min(1f, Math.Max(0f, target));

            // 原生播放器仅有一个活动槽。四步淡出，在静音点切换，四步淡入。
            if (_states != null && _current != _wanted && _fade == 0) _fade = 1;
            if (_fade != 0)
            {
                _nextTick = now.AddMilliseconds(40);
                target *= Math.Abs(_fade - 4) / 4f;
            }

            if (!_ownsVolume || Math.Abs(AudioService.GetVolume(AudioChannel.Bgm) - target) > 0.00001f)
            {
                AudioService.SetVolume(AudioChannel.Bgm, target);
                _applied = target;
                _ownsVolume = true;
            }

            if (_fade == 4 && _current != _wanted)
            {
                if (!File.Exists(_wanted)) _wanted = _basePath;
                if (_current != _wanted && File.Exists(_wanted))
                {
                    AudioService.Backend.PlayBgm(_wanted, _track.Loop, 1f, 0f);
                    _current = _wanted;
                }
                else _wanted = _current;
            }
            if (_fade > 0 && ++_fade > 8) _fade = 0;
        }

        private void Reset()
        {
            _track = null;
            _selected = null;
            _states = null;
            _lastState = null;
            _nextTick = _nextStateCheck = DateTime.MinValue;
            _fade = 0;
            if (!_ownsVolume) return;
            _ownsVolume = false;
            if (!ModHost.IsQuitting && Math.Abs(AudioService.GetVolume(AudioChannel.Bgm) - _applied) < 0.00001f)
                AudioService.SetVolume(AudioChannel.Bgm, _saved);
        }

        public void Dispose()
        {
            AudioEvents.BeforeBgmPlay -= BeforePlay;
            if (OwnsPlayback && AudioService.IsBgmPlaying) AudioService.StopBgm(0f);
            Reset();
        }

        // 同一个 bank 内切换 Phase 不会重新派发播放事件。只读现有单例，避免提前创建 AudioManager。
        private static class LiveState
        {
            private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly Type Manager = typeof(Core.AudioManager);
            private static readonly FieldInfo Singleton = Manager.BaseType?.GetField("_inst", BindingFlags.Static | BindingFlags.NonPublic);
            private static readonly FieldInfo Module = Manager.GetField("_bgmModule", Instance);
            private static readonly FieldInfo Playback = Module?.FieldType.GetField("_currentPlayback", Instance);
            private static readonly FieldInfo Bank = Playback?.FieldType.GetField("BankID");
            private static readonly PropertyInfo State = Playback?.FieldType.GetProperty("StateFullName");

            public static string Read(int bankId)
            {
                object manager = Singleton?.GetValue(null);
                object module = manager == null ? null : Module?.GetValue(manager);
                object playback = module == null ? null : Playback?.GetValue(module);
                if (playback == null || !(Bank?.GetValue(playback) is int id) || id != bankId) return null;
                return State?.GetValue(playback, null) as string;
            }
        }
    }
}
