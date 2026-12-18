using System;
using System.Collections.Generic;
using UnityEngine;
using CesiumLoader.SDK.Audio;

namespace CesiumLoader.SDK.Tests
{
    /// <summary>
    /// 测试用纯托管音频后端模拟器。
    /// </summary>
    internal sealed class FakeAudioBackend : IAudioBackend, ISuspendableBgmBackend, IDirectFileAudioBackend, IBgmVolumeControlBackend
    {
        public sealed class PlayedSoundRecord
        {
            public object Clip;
            public float Volume;
            public AudioChannel Channel;
            public Vector3? Position;
        }

        public bool IsAvailable { get; set; } = true;
        public Func<string, AudioChannel, bool> DirectFilePredicate { get; set; }
        public List<float> ActiveBgmVolumeHistory { get; } = new List<float>();

        public List<PlayedSoundRecord> PlayedSounds = new List<PlayedSoundRecord>();
        public object CurrentBgmClip;
        public bool CurrentBgmLoop;
        public float CurrentBgmVolume;
        public bool IsBgmPlaying { get; set; }
        public bool IsBgmPaused { get; private set; }
        public int PlayBgmCount { get; private set; }
        public int StopBgmCount { get; private set; }
        public int PauseBgmCount { get; private set; }
        public int ResumeBgmCount { get; private set; }
        public int PushBgmCount { get; private set; }
        public int ResumeOrPlayBgmCount { get; private set; }
        public int ResumedFromSuspendedCount { get; private set; }
        public List<object> SuspendedBgmClips { get; } = new List<object>();

        public object CurrentVoiceClip;
        public float CurrentVoiceVolume;
        public bool IsVoicePlaying { get; set; }

        public bool AudioListenerEnsured;

        private float _masterVolume = 1.0f;
        private float _bgmVolume = 1.0f;
        private float _sfxVolume = 1.0f;
        private float _voiceVolume = 1.0f;
        private float _customVolume = 1.0f;

        public object CreateAudioClip(string name, float[] samples, int channels, int sampleRate)
        {
            if (!IsAvailable || samples == null || samples.Length == 0 || channels <= 0 || sampleRate <= 0)
                return null;

            return new AudioClipHandle(new object(), name, (float)samples.Length / channels / sampleRate, channels, sampleRate, samples.Length / channels);
        }

        public void PlayOneShot(object clip, float volume, AudioChannel channel)
        {
            PlayedSounds.Add(new PlayedSoundRecord
            {
                Clip = clip,
                Volume = volume,
                Channel = channel
            });
        }

        public bool SupportsDirectAudioFile(string filePath, AudioChannel channel)
        {
            return DirectFilePredicate != null && DirectFilePredicate(filePath, channel);
        }

        public void SetActiveBgmVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            CurrentBgmVolume = clamped;
            ActiveBgmVolumeHistory.Add(clamped);
        }

        public void PlayBgm(object clip, bool loop, float volume, float fadeTime)
        {
            PlayBgmCount++;
            CurrentBgmClip = clip;
            CurrentBgmLoop = loop;
            CurrentBgmVolume = volume;
            IsBgmPlaying = true;
            IsBgmPaused = false;
        }

        public void PushBgm(object clip, bool loop, float volume, float fadeTime)
        {
            PushBgmCount++;
            if (CurrentBgmClip != null && !ReferenceEquals(CurrentBgmClip, clip))
            {
                SuspendedBgmClips.Add(CurrentBgmClip);
            }
            CurrentBgmClip = clip;
            CurrentBgmLoop = loop;
            CurrentBgmVolume = volume;
            IsBgmPlaying = true;
            IsBgmPaused = false;
        }

        public void ResumeOrPlayBgm(object clip, bool loop, float volume, float fadeTime)
        {
            ResumeOrPlayBgmCount++;
            if (IsBgmPaused && ReferenceEquals(CurrentBgmClip, clip))
            {
                ResumedFromSuspendedCount++;
                CurrentBgmLoop = loop;
                CurrentBgmVolume = volume;
                IsBgmPlaying = true;
                IsBgmPaused = false;
                return;
            }

            int idx = SuspendedBgmClips.FindIndex(c => ReferenceEquals(c, clip));
            if (idx >= 0)
            {
                SuspendedBgmClips.RemoveAt(idx);
                ResumedFromSuspendedCount++;
                CurrentBgmClip = clip;
                CurrentBgmLoop = loop;
                CurrentBgmVolume = volume;
                IsBgmPlaying = true;
                IsBgmPaused = false;
                return;
            }

            PlayBgm(clip, loop, volume, fadeTime);
        }

        public void DropSuspendedBgm(object clip)
        {
            SuspendedBgmClips.RemoveAll(c => ReferenceEquals(c, clip));
        }

        public void ClearSuspendedBgm()
        {
            SuspendedBgmClips.Clear();
        }

        public void StopBgm(float fadeTime)
        {
            StopBgmCount++;
            IsBgmPlaying = false;
            IsBgmPaused = false;
            SuspendedBgmClips.Clear();
        }

        public void PauseBgm()
        {
            PauseBgmCount++;
            IsBgmPlaying = false;
            if (CurrentBgmClip != null) IsBgmPaused = true;
        }

        public void ResumeBgm()
        {
            ResumeBgmCount++;
            if (CurrentBgmClip != null)
            {
                IsBgmPlaying = true;
                IsBgmPaused = false;
            }
        }

        public void PlayVoice(object clip, float volume)
        {
            CurrentVoiceClip = clip;
            CurrentVoiceVolume = volume;
            IsVoicePlaying = true;
        }

        public void StopVoice()
        {
            IsVoicePlaying = false;
        }

        public void PlayClipAtPoint(object clip, Vector3 position, float volume)
        {
            PlayedSounds.Add(new PlayedSoundRecord
            {
                Clip = clip,
                Volume = volume,
                Channel = AudioChannel.Sfx,
                Position = position
            });
        }

        public void SetVolume(AudioChannel channel, float volume)
        {
            switch (channel)
            {
                case AudioChannel.Master: _masterVolume = volume; break;
                case AudioChannel.Bgm: _bgmVolume = volume; break;
                case AudioChannel.Sfx: _sfxVolume = volume; break;
                case AudioChannel.Voice: _voiceVolume = volume; break;
                case AudioChannel.Custom: _customVolume = volume; break;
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

        public void EnsureAudioListener()
        {
            AudioListenerEnsured = true;
        }

        public void Reset()
        {
            PlayedSounds.Clear();
            CurrentBgmClip = null;
            IsBgmPlaying = false;
            IsBgmPaused = false;
            PlayBgmCount = 0;
            StopBgmCount = 0;
            PauseBgmCount = 0;
            ResumeBgmCount = 0;
            PushBgmCount = 0;
            ResumeOrPlayBgmCount = 0;
            ResumedFromSuspendedCount = 0;
            SuspendedBgmClips.Clear();
            CurrentVoiceClip = null;
            IsVoicePlaying = false;
            AudioListenerEnsured = false;
            _masterVolume = 1.0f;
            _bgmVolume = 1.0f;
            _sfxVolume = 1.0f;
            _voiceVolume = 1.0f;
            _customVolume = 1.0f;
        }
    }
}
