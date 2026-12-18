using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using CesiumLoader.SDK.Internals;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// 安卓平台音频后端：当游戏使用 Wwise 并裁剪掉 UnityEngine.AudioSource/AudioClip 时，
    /// 通过反射调用 Unity 内置的 <c>UnityEngine.AndroidJavaObject</c> 驱动系统原生
    /// <c>android.media.MediaPlayer</c> 播放本地 WAV/OGG/MP3/M4A/AAC/FLAC 音频。
    ///
    /// 仅使用非泛型 <c>Call(string, object[])</c> 与 <c>Dispose()</c>，避免 HybridCLR 泛型裁剪风险。
    /// </summary>
    public sealed class AndroidAudioBackend : IAudioBackend, ISuspendableBgmBackend, IDirectFileAudioBackend, IBgmVolumeControlBackend
    {
        private const string Tag = "AUDIO";
        private const int SfxPoolSize = 6;

        private readonly object _lock = new object();
        private volatile bool _initialized;
        private bool _available;

        private Type _javaObjectType;
        private ConstructorInfo _javaObjectCtor;
        private MethodInfo _callMethod;
        private MethodInfo _disposeMethod;

        private readonly object[] _sfxPool = new object[SfxPoolSize];
        private int _sfxCursor;
        private object _bgmPlayer;
        private string _activeBgmPath;
        private object _suspendedBgmPlayer;
        private string _suspendedBgmPath;
        private object _voicePlayer;

        private float _masterVolume = 1.0f;
        private float _bgmVolume = 1.0f;
        private float _sfxVolume = 1.0f;
        private float _voiceVolume = 1.0f;
        private float _customVolume = 1.0f;
        private float _activeBgmTrackVolume = 1.0f;
        private float _lastSentBgmEffectiveVolume = -1f;

        private bool _isBgmPlaying;
        private bool _isBgmPaused;
        private bool _pausedByFocusLoss;
        private bool _focusHookInstalled;
        private bool _isVoicePlaying;

        public bool IsAvailable
        {
            get
            {
                EnsureInitialized();
                return _available;
            }
        }

        public bool IsBgmPlaying => _isBgmPlaying;
        public bool IsVoicePlaying => _isVoicePlaying;

        private void EnsureInitialized()
        {
            if (_initialized) return;
            lock (_lock)
            {
                if (_initialized) return;

                try
                {
                    if (!MobilePlatform.IsAndroid)
                    {
                        _available = false;
                        return;
                    }

                    _javaObjectType = RuntimeAssemblyService.FindType("UnityEngine.AndroidJavaObject");
                    if (_javaObjectType == null)
                    {
                        SdkLog.Warn(Tag, "AndroidAudioBackend: 未找到 UnityEngine.AndroidJavaObject，安卓音频兜底不可用。");
                        return;
                    }

                    _javaObjectCtor = _javaObjectType.GetConstructor(new[] { typeof(string), typeof(object[]) });
                    foreach (var m in _javaObjectType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (m.Name == "Call" && !m.IsGenericMethodDefinition)
                        {
                            var ps = m.GetParameters();
                            if (ps.Length == 2 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(object[]))
                            {
                                _callMethod = m;
                                break;
                            }
                        }
                    }
                    _disposeMethod = _javaObjectType.GetMethod("Dispose", Type.EmptyTypes);

                    if (_javaObjectCtor == null || _callMethod == null)
                    {
                        SdkLog.Warn(Tag, "AndroidAudioBackend: 未找到 AndroidJavaObject 构造函数或 Call(string, object[])。");
                        return;
                    }

                    // 试创建一个 MediaPlayer 验证 JNI 链路可用
                    object probe = CreateMediaPlayer();
                    if (probe == null) return;
                    ReleasePlayer(probe);

                    _available = true;
                    if (!_focusHookInstalled && UnityCall.HookApplicationFocusChanged(OnApplicationFocusChanged))
                    {
                        _focusHookInstalled = true;
                    }
                    SdkLog.Info(Tag, "AndroidAudioBackend 就绪：已启用安卓原生 MediaPlayer 音频后端。");
                }
                catch (Exception ex)
                {
                    SdkLog.Warn(Tag, "AndroidAudioBackend 初始化失败: " + ex.Message);
                    _available = false;
                }
                finally
                {
                    _initialized = true;
                }
            }
        }

        public object CreateAudioClip(string name, float[] samples, int channels, int sampleRate)
        {
            // MediaPlayer 直接按 AudioClipHandle.SourcePath 播放文件，无需创建 Unity AudioClip。
            return null;
        }

        public void PlayOneShot(object clip, float volume, AudioChannel channel)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            float eff = ComputeEffective(channel, volume);
            if (eff <= 0.001f) return;

            try
            {
                object player;
                lock (_lock)
                {
                    int idx = _sfxCursor++ % SfxPoolSize;
                    player = _sfxPool[idx];
                    if (player == null)
                    {
                        player = CreateMediaPlayer();
                        _sfxPool[idx] = player;
                    }
                }
                if (player == null) return;
                PlayFileOnPlayer(player, path, loop: false, eff);
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, $"AndroidAudioBackend.PlayOneShot 失败 ({path}): {ex.Message}");
            }
        }

        public bool SupportsDirectAudioFile(string filePath, AudioChannel channel)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string ext = Path.GetExtension(filePath);
            return string.Equals(ext, ".wav", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".mp3", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".ogg", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".m4a", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".aac", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".flac", StringComparison.OrdinalIgnoreCase);
        }

        public void PlayBgm(object clip, bool loop, float volume, float fadeTime)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            _activeBgmTrackVolume = Mathf.Clamp01(volume);
            float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
            try
            {
                lock (_lock)
                {
                    if (_bgmPlayer == null) _bgmPlayer = CreateMediaPlayer();
                    if (_bgmPlayer == null) return;
                    PlayFileOnPlayer(_bgmPlayer, path, loop, eff);
                    _activeBgmPath = path;
                    _lastSentBgmEffectiveVolume = eff;
                    _isBgmPlaying = true;
                    _isBgmPaused = false;
                    _pausedByFocusLoss = false;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, $"AndroidAudioBackend.PlayBgm 失败 ({path}): {ex.Message}");
            }
        }

        public void PushBgm(object clip, bool loop, float volume, float fadeTime)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            _activeBgmTrackVolume = Mathf.Clamp01(volume);
            float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
            try
            {
                lock (_lock)
                {
                    if (_bgmPlayer != null && !string.IsNullOrEmpty(_activeBgmPath) &&
                        string.Equals(_activeBgmPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        SafeCall(_bgmPlayer, "setLooping", loop);
                        SafeCall(_bgmPlayer, "setVolume", eff, eff);
                        _lastSentBgmEffectiveVolume = eff;
                        if (_isBgmPaused)
                        {
                            SafeCall(_bgmPlayer, "start");
                            _isBgmPaused = false;
                        }
                        _isBgmPlaying = true;
                        _pausedByFocusLoss = false;
                        return;
                    }

                    if (_bgmPlayer != null && !string.IsNullOrEmpty(_activeBgmPath))
                    {
                        if (_suspendedBgmPlayer != null)
                        {
                            ReleasePlayer(_suspendedBgmPlayer);
                            _suspendedBgmPlayer = null;
                            _suspendedBgmPath = null;
                        }
                        SafeCall(_bgmPlayer, "pause");
                        _suspendedBgmPlayer = _bgmPlayer;
                        _suspendedBgmPath = _activeBgmPath;
                        _bgmPlayer = CreateMediaPlayer();
                    }
                    else if (_bgmPlayer == null)
                    {
                        _bgmPlayer = CreateMediaPlayer();
                    }

                    if (_bgmPlayer == null) return;
                    PlayFileOnPlayer(_bgmPlayer, path, loop, eff);
                    _activeBgmPath = path;
                    _lastSentBgmEffectiveVolume = eff;
                    _isBgmPlaying = true;
                    _isBgmPaused = false;
                    _pausedByFocusLoss = false;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, $"AndroidAudioBackend.PushBgm 失败 ({path}): {ex.Message}");
            }
        }

        public void ResumeOrPlayBgm(object clip, bool loop, float volume, float fadeTime)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            _activeBgmTrackVolume = Mathf.Clamp01(volume);
            float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
            try
            {
                lock (_lock)
                {
                    if (_isBgmPaused && _bgmPlayer != null &&
                        string.Equals(_activeBgmPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        SafeCall(_bgmPlayer, "setLooping", loop);
                        SafeCall(_bgmPlayer, "setVolume", eff, eff);
                        SafeCall(_bgmPlayer, "start");
                        _lastSentBgmEffectiveVolume = eff;
                        _isBgmPlaying = true;
                        _isBgmPaused = false;
                        _pausedByFocusLoss = false;
                        return;
                    }

                    if (_suspendedBgmPlayer != null &&
                        string.Equals(_suspendedBgmPath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_bgmPlayer != null)
                        {
                            ReleasePlayer(_bgmPlayer);
                        }
                        _bgmPlayer = _suspendedBgmPlayer;
                        _activeBgmPath = _suspendedBgmPath;
                        _suspendedBgmPlayer = null;
                        _suspendedBgmPath = null;

                        SafeCall(_bgmPlayer, "setLooping", loop);
                        SafeCall(_bgmPlayer, "setVolume", eff, eff);
                        SafeCall(_bgmPlayer, "start");
                        _lastSentBgmEffectiveVolume = eff;
                        _isBgmPlaying = true;
                        _isBgmPaused = false;
                        _pausedByFocusLoss = false;
                        return;
                    }

                    if (_bgmPlayer == null) _bgmPlayer = CreateMediaPlayer();
                    if (_bgmPlayer == null) return;
                    PlayFileOnPlayer(_bgmPlayer, path, loop, eff);
                    _activeBgmPath = path;
                    _lastSentBgmEffectiveVolume = eff;
                    _isBgmPlaying = true;
                    _isBgmPaused = false;
                    _pausedByFocusLoss = false;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, $"AndroidAudioBackend.ResumeOrPlayBgm 失败 ({path}): {ex.Message}");
            }
        }

        public void DropSuspendedBgm(object clip)
        {
            string path = ResolvePath(clip);
            lock (_lock)
            {
                if (_suspendedBgmPlayer != null &&
                    (string.IsNullOrEmpty(path) || string.Equals(_suspendedBgmPath, path, StringComparison.OrdinalIgnoreCase)))
                {
                    ReleasePlayer(_suspendedBgmPlayer);
                    _suspendedBgmPlayer = null;
                    _suspendedBgmPath = null;
                }
            }
        }

        public void ClearSuspendedBgm()
        {
            DropSuspendedBgm(null);
        }

        public void StopBgm(float fadeTime)
        {
            if (!IsAvailable) return;
            lock (_lock)
            {
                if (_bgmPlayer != null)
                {
                    SafeCall(_bgmPlayer, "stop");
                    SafeCall(_bgmPlayer, "reset");
                }
                if (_suspendedBgmPlayer != null)
                {
                    ReleasePlayer(_suspendedBgmPlayer);
                    _suspendedBgmPlayer = null;
                    _suspendedBgmPath = null;
                }
                _activeBgmPath = null;
                _lastSentBgmEffectiveVolume = -1f;
                _isBgmPlaying = false;
                _isBgmPaused = false;
                _pausedByFocusLoss = false;
            }
        }

        public void PauseBgm()
        {
            if (!IsAvailable) return;
            lock (_lock)
            {
                if (_bgmPlayer != null && _isBgmPlaying)
                {
                    SafeCall(_bgmPlayer, "pause");
                    _isBgmPlaying = false;
                    _isBgmPaused = !string.IsNullOrEmpty(_activeBgmPath);
                }
                _pausedByFocusLoss = false;
            }
        }

        public void ResumeBgm()
        {
            if (!IsAvailable) return;
            lock (_lock)
            {
                if (_bgmPlayer != null && !_isBgmPlaying && !string.IsNullOrEmpty(_activeBgmPath))
                {
                    float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
                    SafeCall(_bgmPlayer, "setVolume", eff, eff);
                    _lastSentBgmEffectiveVolume = eff;
                    SafeCall(_bgmPlayer, "start");
                    _isBgmPlaying = true;
                    _isBgmPaused = false;
                    _pausedByFocusLoss = false;
                }
            }
        }

        public void PlayVoice(object clip, float volume)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            float eff = ComputeEffective(AudioChannel.Voice, volume);
            if (eff <= 0.001f) return;
            try
            {
                lock (_lock)
                {
                    if (_voicePlayer == null) _voicePlayer = CreateMediaPlayer();
                    if (_voicePlayer == null) return;
                    PlayFileOnPlayer(_voicePlayer, path, loop: false, eff);
                    _isVoicePlaying = true;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, $"AndroidAudioBackend.PlayVoice 失败 ({path}): {ex.Message}");
            }
        }

        public void StopVoice()
        {
            if (!IsAvailable) return;
            lock (_lock)
            {
                if (_voicePlayer != null)
                {
                    SafeCall(_voicePlayer, "stop");
                    SafeCall(_voicePlayer, "reset");
                }
                _isVoicePlaying = false;
            }
        }

        public void PlayClipAtPoint(object clip, Vector3 position, float volume)
        {
            PlayOneShot(clip, volume, AudioChannel.Sfx);
        }

        public void SetActiveBgmVolume(float volume)
        {
            _activeBgmTrackVolume = Mathf.Clamp01(volume);
            ApplyCurrentBgmVolume();
        }

        public void SetVolume(AudioChannel channel, float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            switch (channel)
            {
                case AudioChannel.Master: _masterVolume = clamped; break;
                case AudioChannel.Bgm: _bgmVolume = clamped; break;
                case AudioChannel.Sfx: _sfxVolume = clamped; break;
                case AudioChannel.Voice: _voiceVolume = clamped; break;
                case AudioChannel.Custom: _customVolume = clamped; break;
            }
            if (channel == AudioChannel.Master || channel == AudioChannel.Bgm)
            {
                ApplyCurrentBgmVolume();
            }
        }

        private void ApplyCurrentBgmVolume()
        {
            lock (_lock)
            {
                if (!_isBgmPlaying || _bgmPlayer == null) return;
                float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
                if (Math.Abs(eff - _lastSentBgmEffectiveVolume) > 0.001f)
                {
                    SafeCall(_bgmPlayer, "setVolume", eff, eff);
                    _lastSentBgmEffectiveVolume = eff;
                }
            }
        }

        private void OnApplicationFocusChanged(bool hasFocus)
        {
            lock (_lock)
            {
                if (!hasFocus)
                {
                    if (_bgmPlayer != null && _isBgmPlaying)
                    {
                        SafeCall(_bgmPlayer, "pause");
                        _isBgmPlaying = false;
                        _isBgmPaused = true;
                        _pausedByFocusLoss = true;
                    }
                }
                else if (_pausedByFocusLoss && _bgmPlayer != null && !string.IsNullOrEmpty(_activeBgmPath))
                {
                    _pausedByFocusLoss = false;
                    float eff = ComputeEffective(AudioChannel.Bgm, _activeBgmTrackVolume);
                    SafeCall(_bgmPlayer, "setVolume", eff, eff);
                    _lastSentBgmEffectiveVolume = eff;
                    SafeCall(_bgmPlayer, "start");
                    _isBgmPlaying = true;
                    _isBgmPaused = false;
                }
            }
        }

        public float GetVolume(AudioChannel channel)
        {
            switch (channel)
            {
                case AudioChannel.Master: return _masterVolume;
                case AudioChannel.Bgm: return _bgmVolume;
                case AudioChannel.Sfx: return _sfxVolume;
                case AudioChannel.Voice: return _voiceVolume;
                case AudioChannel.Custom: return _customVolume;
                default: return 1.0f;
            }
        }

        public void EnsureAudioListener() { }

        private float ComputeEffective(AudioChannel channel, float requested)
        {
            float chVol = channel == AudioChannel.Master ? 1.0f : GetVolume(channel);
            return Mathf.Clamp01(requested * _masterVolume * chVol);
        }

        private static string ResolvePath(object clip)
        {
            if (clip is AudioClipHandle handle && !string.IsNullOrEmpty(handle.SourcePath))
                return handle.SourcePath;
            if (clip is string s) return s;
            return null;
        }

        private object CreateMediaPlayer()
        {
            try
            {
                return _javaObjectCtor.Invoke(new object[] { "android.media.MediaPlayer", new object[0] });
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "创建 android.media.MediaPlayer 失败: " + ex.Message);
                return null;
            }
        }

        private void PlayFileOnPlayer(object player, string path, bool loop, float volume)
        {
            SafeCall(player, "reset");
            CallJava(player, "setDataSource", path);
            CallJava(player, "setLooping", loop);
            CallJava(player, "setVolume", volume, volume);
            CallJava(player, "prepare");
            CallJava(player, "start");
        }

        private void CallJava(object javaObj, string method, params object[] args)
        {
            _callMethod.Invoke(javaObj, new object[] { method, args ?? new object[0] });
        }

        private void SafeCall(object javaObj, string method, params object[] args)
        {
            try { CallJava(javaObj, method, args); } catch { }
        }

        private void ReleasePlayer(object javaObj)
        {
            if (javaObj == null) return;
            SafeCall(javaObj, "release");
            try { _disposeMethod?.Invoke(javaObj, null); } catch { }
        }
    }
}
