using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// CesiumLoader SDK 音频服务门面类。
    /// 
    /// 提供统一的自定义音频播放（BGM、音效、角色语音）、WAV 解码与缓存、
    /// 原版音频事件拦截替换、背景音乐覆盖以及与游戏设置音量联动等功能。
    /// </summary>
    public static class AudioService
    {
        private static readonly object _ruleLock = new object();
        private static readonly List<AudioReplacementRule> _rules = new List<AudioReplacementRule>();
        private static int _ruleCount;
        private static readonly Dictionary<string, object> _clipCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private static IAudioBackend _backend;
        private static bool _syncWithGameSettings = true;
        private static bool _bgmOverrideActive = false;
        private static bool _bgmMuteOnly = false;
        private static float _previousWwiseBgmVolume = -1f;
        private static float _currentBgmBaseVolume = 1.0f;
        private static float _currentBgmFadeMultiplier = 1.0f;

        // 同 bank 状态切歌的淡出 -> 换曲 -> 淡入状态机（不污染全局 AudioChannel.Bgm）
        private static bool _bgmFadeActive;
        private static int _bgmFadeStep;
        private static int _bgmFadeHalfSteps = 4;
        private static object _pendingBgmClip;
        private static bool _pendingBgmLoop = true;
        private static float _pendingBgmVolume = 1.0f;

        /// <summary>当前是否正在执行 BGM 状态切换淡入淡出。</summary>
        internal static bool IsBgmFading => _bgmFadeActive;

        /// <summary>单元测试可调：单程淡出/淡入步数（默认 4 步，0 表示直接切换）。</summary>
        internal static int BgmStateFadeStepsForTesting
        {
            get => _bgmFadeHalfSteps;
            set => _bgmFadeHalfSteps = value < 0 ? 0 : value;
        }

        /// <summary>
        /// 底层音频后端。默认使用 Unity 原生后端（测试时可注入模拟后端）。
        /// </summary>
        public static IAudioBackend Backend
        {
            get
            {
                if (_backend == null)
                {
                    var unityBackend = new UnityAudioBackend();
                    if (unityBackend.IsAvailable)
                    {
                        _backend = unityBackend;
                    }
                    else if (MobilePlatform.IsMobile)
                    {
                        // 安卓端若 UnityEngine.AudioSource 被裁剪，使用原生 MediaPlayer 音频后端兜底。
                        if (MobilePlatform.IsAndroid)
                        {
                            var androidBackend = new AndroidAudioBackend();
                            _backend = androidBackend.IsAvailable ? (IAudioBackend)androidBackend : unityBackend;
                        }
                        else
                        {
                            _backend = unityBackend;
                        }
                    }
                    else
                    {
                        // 原生音频后端要 winmm；iOS 上平台判定可能漏判，构造失败就退回 Unity 后端
                        try
                        {
                            var nativeBackend = new NativeAudioBackend();
                            _backend = nativeBackend.IsAvailable ? (IAudioBackend)nativeBackend : unityBackend;
                        }
                        catch (Exception)
                        {
                            MobilePlatform.MarkNativeUnavailable();
                            _backend = unityBackend;
                        }
                    }
                }
                return _backend;
            }
            set
            {
                _backend = value;
            }
        }

        /// <summary>音频服务是否可用（原生引擎是否就绪）。</summary>
        public static bool IsAvailable => Backend != null && Backend.IsAvailable;

        /// <summary>是否自动与《Astral Party》游戏内设置面板的音量联动。</summary>
        public static bool SyncWithGameSettings
        {
            get => _syncWithGameSettings;
            set => _syncWithGameSettings = value;
        }

        /// <summary>当前是否有自定义 BGM 覆盖正在运行（含「只静音原版 BGM」模式）。</summary>
        public static bool IsBgmOverrideActive => _bgmOverrideActive;

        /// <summary>当前覆盖是否只是静音原版 BGM（没有播放自定义音乐）。</summary>
        public static bool IsBgmMuteOnly => _bgmMuteOnly;

        /// <summary>当前 BGM 是否正在播放。</summary>
        public static bool IsBgmPlaying => Backend != null && Backend.IsBgmPlaying;

        /// <summary>当前语音是否正在播放。</summary>
        public static bool IsVoicePlaying => Backend != null && Backend.IsVoicePlaying;

        static AudioService()
        {
            // 自动开启事件钩子维护改为按需（首次注册替换规则或订阅事件时启动）
        }

        /// <summary>当前是否注册了任何音频替换规则(无锁读取: 音效播放热路径每次都会查)。</summary>
        public static bool HasRules
        {
            get { return _ruleCount > 0; }
        }

        // =====================================================================
        // 音频播放 API
        // =====================================================================

        /// <summary>
        /// 播放一次性音效。
        /// </summary>
        /// <param name="clip">AudioClip 对象句柄。</param>
        /// <param name="volumeScale">音量缩放系数 (0.0 ~ 1.0)。</param>
        /// <param name="channel">音频通道（默认 Sfx）。</param>
        public static void PlayOneShot(object clip, float volumeScale = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            if (clip == null || Backend == null) return;
            float vol = ComputeEffectiveVolume(channel, volumeScale);
            Backend.PlayOneShot(clip, vol, channel);
        }

        /// <summary>
        /// 从文件路径加载并播放一次性音效（自动缓存）。
        /// </summary>
        public static void PlayOneShot(string filePath, float volumeScale = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            object clip = GetOrLoadClip(filePath);
            if (clip != null)
            {
                PlayOneShot(clip, volumeScale, channel);
            }
        }

        /// <summary>
        /// 播放背景音乐（BGM）。
        /// </summary>
        public static void PlayBgm(object clip, bool loop = true, float volume = 1.0f, float fadeTime = 0.5f)
        {
            if (clip == null || Backend == null) return;
            float vol = ComputeEffectiveVolume(AudioChannel.Bgm, volume);
            Backend.PlayBgm(clip, loop, vol, fadeTime);
        }

        /// <summary>
        /// 从文件路径加载并播放背景音乐（BGM）。
        /// </summary>
        public static void PlayBgm(string filePath, bool loop = true, float volume = 1.0f, float fadeTime = 0.5f)
        {
            object clip = GetOrLoadClip(filePath);
            if (clip != null)
            {
                PlayBgm(clip, loop, volume, fadeTime);
            }
        }

        /// <summary>
        /// 停止背景音乐。
        /// </summary>
        public static void StopBgm(float fadeTime = 0.5f)
        {
            Backend?.StopBgm(fadeTime);
        }

        /// <summary>
        /// 暂停背景音乐。
        /// </summary>
        public static void PauseBgm()
        {
            Backend?.PauseBgm();
        }

        /// <summary>
        /// 恢复背景音乐。
        /// </summary>
        public static void ResumeBgm()
        {
            Backend?.ResumeBgm();
        }

        /// <summary>
        /// 播放角色语音（独占 Voice 通道，可打断上一句自定义语音）。
        /// </summary>
        public static void PlayVoice(object clip, float volume = 1.0f)
        {
            if (clip == null || Backend == null) return;
            float vol = ComputeEffectiveVolume(AudioChannel.Voice, volume);
            Backend.PlayVoice(clip, vol);
        }

        /// <summary>
        /// 停止角色语音播放。
        /// </summary>
        public static void StopVoice()
        {
            Backend?.StopVoice();
        }

        /// <summary>
        /// 在 3D 空间坐标处播放声音（空间定位音效）。
        /// </summary>
        public static void PlayClipAtPoint(object clip, Vector3 position, float volume = 1.0f)
        {
            if (clip == null || Backend == null) return;
            float vol = ComputeEffectiveVolume(AudioChannel.Sfx, volume);
            Backend.PlayClipAtPoint(clip, position, vol);
        }

        // =====================================================================
        // 音量管理与联动
        // =====================================================================

        /// <summary>设置指定通道的基础音量 (0.0 ~ 1.0)。</summary>
        public static void SetVolume(AudioChannel channel, float volume)
        {
            Backend?.SetVolume(channel, volume);
        }

        /// <summary>设置指定通道的基础音量（SetVolume 别名）。</summary>
        public static void SetChannelVolume(AudioChannel channel, float volume)
        {
            SetVolume(channel, volume);
        }

        /// <summary>从游戏设置中同步音量（会立即失效缓存并刷新当前正在播放的自定义 BGM 音量）。</summary>
        public static void SyncVolumeFromGameSettings()
        {
            try
            {
                GameAudioBridge.InvalidateVolumeCache();
                _ = GameAudioBridge.GetGameMasterVolume();
                SyncActiveBgmVolume();
            }
            catch { }
        }

        /// <summary>获取指定通道的基础音量。</summary>
        public static float GetVolume(AudioChannel channel)
        {
            return Backend != null ? Backend.GetVolume(channel) : 1.0f;
        }

        /// <summary>
        /// 计算结合通道音量、主音量以及游戏内设置后的最终有效音量。
        /// </summary>
        public static float ComputeEffectiveVolume(AudioChannel channel, float requestedVolume = 1.0f)
        {
            float baseVol = Mathf.Clamp01(requestedVolume);
            if (!_syncWithGameSettings) return baseVol;

            try
            {
                float gameMaster = GameAudioBridge.GetGameMasterVolume() / 100f;
                float gameChannel = 1.0f;

                switch (channel)
                {
                    case AudioChannel.Bgm:
                        gameChannel = GameAudioBridge.GetGameBgmVolume() / 100f;
                        break;
                    case AudioChannel.Sfx:
                        gameChannel = GameAudioBridge.GetGameSfxVolume() / 100f;
                        break;
                    case AudioChannel.Voice:
                        gameChannel = GameAudioBridge.GetGameVoiceVolume() / 100f;
                        break;
                }

                return Mathf.Clamp01(baseVol * gameMaster * gameChannel);
            }
            catch
            {
                return baseVol;
            }
        }

        // =====================================================================
        // 音频加载与缓存
        // =====================================================================

        /// <summary>
        /// 当前音频后端是否支持按路径加载指定音频文件（WAV 或原生后端直接支持的 MP3/OGG 等格式）。
        /// </summary>
        public static bool SupportsAudioFile(string filePath, AudioChannel channel = AudioChannel.Sfx)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            if (Backend is IDirectFileAudioBackend direct && direct.SupportsDirectAudioFile(filePath, channel))
                return true;
            return string.Equals(Path.GetExtension(filePath), ".wav", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 从文件路径加载音频句柄。
        /// 在 Windows 原生 MCI 与 Android 原生 MediaPlayer 后端上直接返回带路径的轻量句柄，
        /// 免去启动期整首 PCM 解码并原生支持 MP3（Android 额外支持 OGG/M4A/AAC/FLAC）；
        /// 其他后端对 WAV 回退到 <see cref="LoadWav(string)"/>。
        /// </summary>
        public static object LoadAudioFile(string filePath, AudioChannel channel = AudioChannel.Sfx)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                SdkLog.Warn("AUDIO", "音频文件不存在: " + filePath);
                return null;
            }

            if (Backend is IDirectFileAudioBackend direct && direct.SupportsDirectAudioFile(filePath, channel))
            {
                string clipName = Path.GetFileNameWithoutExtension(filePath);
                return new AudioClipHandle(null, clipName, 0f, 0, 0, 0, filePath);
            }

            if (string.Equals(Path.GetExtension(filePath), ".wav", StringComparison.OrdinalIgnoreCase))
            {
                return LoadWav(filePath);
            }

            SdkLog.Warn("AUDIO", "当前音频后端不支持该音频格式: " + filePath);
            return null;
        }

        /// <summary>
        /// 从文件路径同步解码并创建 AudioClip 对象句柄（支持标准 WAV 文件）。
        /// </summary>
        public static object LoadWav(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                SdkLog.Warn("AUDIO", "WAV 文件不存在: " + filePath);
                return null;
            }

            if (!WavUtility.TryDecode(filePath, out float[] samples, out int channels, out int sampleRate))
            {
                SdkLog.Error("AUDIO", "WAV 文件解码失败: " + filePath);
                return null;
            }

            string clipName = Path.GetFileNameWithoutExtension(filePath);
            object rawClip = Backend?.CreateAudioClip(clipName, samples, channels, sampleRate);
            float duration = (channels > 0 && sampleRate > 0) ? (float)samples.Length / (channels * sampleRate) : 0f;
            return new AudioClipHandle(rawClip, clipName, duration, channels, sampleRate, samples.Length, filePath);
        }

        /// <summary>
        /// 从内存字节数组同步解码并创建 AudioClip。
        /// </summary>
        public static object LoadWav(byte[] wavBytes, string clipName = "CustomWav")
        {
            if (wavBytes == null || wavBytes.Length == 0) return null;

            if (!WavUtility.TryDecode(wavBytes, out float[] samples, out int channels, out int sampleRate))
            {
                SdkLog.Error("AUDIO", "内存 WAV 数据解码失败: " + clipName);
                return null;
            }

            object rawClip = Backend?.CreateAudioClip(clipName, samples, channels, sampleRate);
            float duration = (channels > 0 && sampleRate > 0) ? (float)samples.Length / (channels * sampleRate) : 0f;
            return new AudioClipHandle(rawClip, clipName, duration, channels, sampleRate, samples.Length, null);
        }

        /// <summary>
        /// 获取已缓存的音频片段，或首次自动从磁盘加载。
        /// </summary>
        public static object GetOrLoadClip(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return null;

            lock (_clipCache)
            {
                if (_clipCache.TryGetValue(filePath, out object cached) && cached != null)
                {
                    return cached;
                }
            }

            object clip = LoadAudioFile(filePath, AudioChannel.Sfx);
            if (clip != null)
            {
                lock (_clipCache)
                {
                    _clipCache[filePath] = clip;
                }
            }
            return clip;
        }

        /// <summary>
        /// 释放已缓存的音频片段。
        /// </summary>
        public static void UnloadClip(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;
            lock (_clipCache)
            {
                _clipCache.Remove(filePath);
            }
        }

        /// <summary>
        /// 清空所有音频缓存。
        /// </summary>
        public static void ClearClipCache()
        {
            lock (_clipCache)
            {
                _clipCache.Clear();
            }
        }

        // =====================================================================
        // 音频替换规则管理 (声明式 API)
        // =====================================================================

        /// <summary>
        /// 注册音频替换规则对象。
        /// </summary>
        public static void RegisterReplacement(AudioReplacementRule rule)
        {
            AddRule(rule);
        }

        /// <summary>
        /// 注册按游戏事件配置 ID 替换声音的规则。
        /// </summary>
        public static void RegisterReplacement(int eventConfigId, object clip, float volume = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            AddRule(new AudioReplacementRule(eventConfigId, clip, volume, channel));
        }

        /// <summary>
        /// 注册按游戏事件配置 ID 替换声音文件的规则。
        /// </summary>
        public static void RegisterReplacement(int eventConfigId, string audioFilePath, float volume = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            AddRule(new AudioReplacementRule(eventConfigId, audioFilePath, volume, channel));
        }

        /// <summary>
        /// 注册按 Wwise 事件名称替换声音的规则。
        /// </summary>
        public static void RegisterReplacement(string eventName, object clip, bool prefix = false, float volume = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            AddRule(new AudioReplacementRule(eventName, clip, prefix, volume, channel));
        }

        /// <summary>
        /// 注册按 Wwise 事件名称替换声音文件的规则。
        /// </summary>
        public static void RegisterReplacement(string eventName, string audioFilePath, bool prefix = false, float volume = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            AddRule(new AudioReplacementRule(eventName, audioFilePath, prefix, volume, channel));
        }

        /// <summary>
        /// 注册基于自定义谓词条件与解析器的替换规则。
        /// </summary>
        public static void RegisterReplacement(Predicate<SoundPlayEventArgs> filter, Func<SoundPlayEventArgs, object> resolver, float volume = 1.0f, AudioChannel channel = AudioChannel.Sfx)
        {
            AddRule(new AudioReplacementRule(filter, resolver, volume, channel));
        }

        private static void AddRule(AudioReplacementRule rule)
        {
            if (rule == null) return;
            lock (_ruleLock)
            {
                _rules.Add(rule);
                _ruleCount = _rules.Count;
            }
            AudioEvents.StartAutoHook();
            AudioEvents.EnsureHooked();
            AudioEvents.NotifyRulesChanged();
        }

        /// <summary>
        /// 按引用精确移除指定替换规则（不影响同一事件 ID 上由其他模组或规则注册的条目）。
        /// </summary>
        public static bool UnregisterReplacement(AudioReplacementRule rule)
        {
            if (rule == null) return false;
            bool removed;
            lock (_ruleLock)
            {
                removed = _rules.Remove(rule);
                _ruleCount = _rules.Count;
            }
            if (removed) AudioEvents.NotifyRulesChanged();
            return removed;
        }

        /// <summary>
        /// 移除所有与指定配置 ID 关联的替换规则。
        /// </summary>
        public static void UnregisterReplacement(int eventConfigId)
        {
            lock (_ruleLock)
            {
                _rules.RemoveAll(r => r.MatchMode == AudioMatchMode.ConfigId && r.TargetConfigId == eventConfigId);
                _ruleCount = _rules.Count;
            }
            AudioEvents.NotifyRulesChanged();
        }

        /// <summary>
        /// 移除所有与指定事件名称关联的替换规则。
        /// </summary>
        public static void UnregisterReplacement(string eventName)
        {
            lock (_ruleLock)
            {
                _rules.RemoveAll(r => (r.MatchMode == AudioMatchMode.EventNameExact || r.MatchMode == AudioMatchMode.EventNamePrefix) &&
                                      string.Equals(r.TargetEventName, eventName, StringComparison.OrdinalIgnoreCase));
                _ruleCount = _rules.Count;
            }
            AudioEvents.NotifyRulesChanged();
        }

        /// <summary>
        /// 清空所有注册的替换规则。
        /// </summary>
        public static void ClearReplacements()
        {
            lock (_ruleLock)
            {
                _rules.Clear();
                _ruleCount = 0;
            }
            AudioEvents.NotifyRulesChanged();
        }

        /// <summary>
        /// 查找匹配当前音频事件的最高优先级替换规则（后注册者优先）。
        /// </summary>
        internal static AudioReplacementRule FindMatchingRule(SoundPlayEventArgs args)
        {
            if (args == null) return null;
            lock (_ruleLock)
            {
                for (int i = _rules.Count - 1; i >= 0; i--)
                {
                    if (_rules[i].Matches(args))
                        return _rules[i];
                }
            }
            return null;
        }

        // =====================================================================
        // 背景音乐覆盖 (BGM Override)
        // =====================================================================

        /// <summary>
        /// 启用全局自定义 BGM 覆盖。
        /// 会自动将原版 Wwise BGM 音量静音，并播放自定义背景音乐。
        /// </summary>
        public static void SetBgmOverride(object clip, bool loop = true, float volume = 1.0f, float fadeTime = 0.5f)
        {
            SetBgmOverride(clip, loop, volume, suspendCurrent: false, fadeTime: fadeTime);
        }

        internal static void SetBgmOverride(object clip, bool loop, float volume, bool suspendCurrent, float fadeTime = 0.5f)
        {
            if (clip == null) return;

            CancelBgmFade();
            MuteGameWwiseBgm();
            _bgmOverrideActive = true;
            _bgmMuteOnly = false;
            _currentBgmBaseVolume = Mathf.Clamp01(volume);
            _currentBgmFadeMultiplier = 1.0f;
            if (suspendCurrent && Backend is ISuspendableBgmBackend stackBackend)
            {
                float vol = ComputeEffectiveVolume(AudioChannel.Bgm, _currentBgmBaseVolume);
                stackBackend.PushBgm(clip, loop, vol, fadeTime);
            }
            else
            {
                PlayBgm(clip, loop, _currentBgmBaseVolume, fadeTime);
            }
            SdkLog.Info("AUDIO", "已启用自定义 BGM 覆盖。");
        }

        internal static void ResumeOrSetBgmOverride(object clip, bool loop, float volume, float fadeTime = 0.5f)
        {
            if (clip == null) return;

            CancelBgmFade();
            MuteGameWwiseBgm();
            _bgmOverrideActive = true;
            _bgmMuteOnly = false;
            _currentBgmBaseVolume = Mathf.Clamp01(volume);
            _currentBgmFadeMultiplier = 1.0f;
            if (Backend is ISuspendableBgmBackend stackBackend)
            {
                float vol = ComputeEffectiveVolume(AudioChannel.Bgm, _currentBgmBaseVolume);
                stackBackend.ResumeOrPlayBgm(clip, loop, vol, fadeTime);
            }
            else
            {
                PlayBgm(clip, loop, _currentBgmBaseVolume, fadeTime);
            }
            SdkLog.Info("AUDIO", "已恢复自定义 BGM 覆盖。");
        }

        /// <summary>
        /// 同一个 BGM Bank 内因 Wwise State 变化切换曲目时使用：
        /// 支持在不修改全局 <see cref="AudioChannel.Bgm"/> 通道音量的前提下做平滑淡出 -> 换曲 -> 淡入。
        /// </summary>
        internal static void TransitionBgmOverride(object clip, bool loop, float volume, bool fade)
        {
            if (clip == null) return;

            if (!fade || _bgmFadeHalfSteps <= 0 || !IsBgmPlaying || !(Backend is IBgmVolumeControlBackend))
            {
                SetBgmOverride(clip, loop, volume, suspendCurrent: false, fadeTime: 0f);
                return;
            }

            _pendingBgmClip = clip;
            _pendingBgmLoop = loop;
            _pendingBgmVolume = Mathf.Clamp01(volume);

            if (!_bgmFadeActive)
            {
                _bgmFadeActive = true;
                _bgmFadeStep = 0;
            }
            else if (_bgmFadeStep > _bgmFadeHalfSteps)
            {
                // 正在淡入过程中又发生状态变化：对称折回淡出阶段，避免音量跳变。
                _bgmFadeStep = Math.Max(0, _bgmFadeHalfSteps * 2 - _bgmFadeStep);
            }

            StepBgmFade();
        }

        /// <summary>
        /// 推进一次 BGM 状态切歌淡出/淡入步进（由 AudioEvents 循环按 40ms 节奏驱动）。
        /// </summary>
        internal static void StepBgmFade()
        {
            if (!_bgmFadeActive)
            {
                SyncActiveBgmVolume();
                return;
            }

            if (ModHost.IsQuitting || !_bgmOverrideActive || _bgmMuteOnly || !IsBgmPlaying)
            {
                CancelBgmFade();
                return;
            }

            int half = _bgmFadeHalfSteps;
            if (half <= 0)
            {
                object target = _pendingBgmClip;
                bool loop = _pendingBgmLoop;
                float vol = _pendingBgmVolume;
                CancelBgmFade();
                if (target != null)
                {
                    SetBgmOverride(target, loop, vol, suspendCurrent: false, fadeTime: 0f);
                }
                return;
            }

            _bgmFadeStep++;
            _currentBgmFadeMultiplier = Mathf.Clamp01(Math.Abs(_bgmFadeStep - half) / (float)half);

            if (_bgmFadeStep == half)
            {
                SyncActiveBgmVolume();
                object target = _pendingBgmClip;
                bool loop = _pendingBgmLoop;
                float vol = _pendingBgmVolume;
                _pendingBgmClip = null;
                if (target != null)
                {
                    _currentBgmBaseVolume = vol;
                    Backend?.PlayBgm(target, loop, 0f, 0f);
                }
            }
            else
            {
                SyncActiveBgmVolume();
            }

            if (_bgmFadeStep >= half * 2)
            {
                _bgmFadeActive = false;
                _bgmFadeStep = 0;
                _currentBgmFadeMultiplier = 1.0f;
                _pendingBgmClip = null;
                SyncActiveBgmVolume();
            }
        }

        /// <summary>
        /// 按游戏设置面板当前的主音量/音乐音量与淡入淡出系数，实时同步正在播放的自定义 BGM 单轨音量。
        /// 不会改动全局 <see cref="AudioChannel.Bgm"/> 通道音量，避免与其他模组冲突或叠加二次衰减。
        /// </summary>
        internal static void SyncActiveBgmVolume()
        {
            if (!_bgmOverrideActive || _bgmMuteOnly || !IsBgmPlaying || ModHost.IsQuitting) return;
            if (!(Backend is IBgmVolumeControlBackend volumeBackend)) return;

            float effective = ComputeEffectiveVolume(AudioChannel.Bgm, _currentBgmBaseVolume) * _currentBgmFadeMultiplier;
            volumeBackend.SetActiveBgmVolume(Mathf.Clamp01(effective));
        }

        private static void CancelBgmFade()
        {
            _bgmFadeActive = false;
            _bgmFadeStep = 0;
            _currentBgmFadeMultiplier = 1.0f;
            _pendingBgmClip = null;
        }

        /// <summary>
        /// 启用全局自定义 BGM 覆盖（从文件路径加载）。
        /// </summary>
        public static void SetBgmOverride(string audioFilePath, bool loop = true, float volume = 1.0f, float fadeTime = 0.5f)
        {
            object clip = GetOrLoadClip(audioFilePath);
            if (clip != null)
            {
                SetBgmOverride(clip, loop, volume, fadeTime);
            }
        }

        /// <summary>
        /// 只静音游戏原版 BGM，不播放自定义音乐（用于「把某首 BGM 静音」的替换规则）。
        /// 会停止此前由本服务播放的自定义 BGM。
        /// </summary>
        public static void MuteGameBgm(float fadeTime = 0.2f)
        {
            MuteGameBgm(suspendCurrent: false, fadeTime: fadeTime);
        }

        internal static void MuteGameBgm(bool suspendCurrent, float fadeTime = 0.2f)
        {
            CancelBgmFade();
            MuteGameWwiseBgm();
            if (suspendCurrent && _bgmOverrideActive && !_bgmMuteOnly)
            {
                PauseBgm();
            }
            else
            {
                StopBgm(fadeTime);
            }
            _bgmOverrideActive = true;
            _bgmMuteOnly = true;
            SdkLog.Info("AUDIO", "已静音游戏原版 BGM。");
        }

        internal static void SuspendBgmOverride()
        {
            if (!_bgmOverrideActive) return;

            CancelBgmFade();
            if (!_bgmMuteOnly)
            {
                PauseBgm();
            }
            RestoreGameWwiseBgm();
            _bgmOverrideActive = false;
            _bgmMuteOnly = false;
            SdkLog.Info("AUDIO", "已暂停自定义 BGM 覆盖并临时交还游戏音乐。");
        }

        internal static void DropSuspendedBgm(object clip)
        {
            if (clip == null) return;
            (Backend as ISuspendableBgmBackend)?.DropSuspendedBgm(clip);
        }

        internal static void ClearSuspendedBgm()
        {
            (Backend as ISuspendableBgmBackend)?.ClearSuspendedBgm();
        }

        /// <summary>
        /// 重新把原版 BGM 音量压回静音。
        ///
        /// 覆盖生效期间玩家仍可能在设置里拖动「背景音乐」滑条，游戏会把新的音量写进
        /// `BGMVolume` RTPC，导致原版音乐重新出声并与自定义音乐重叠；SDK 在覆盖期间会周期性调用本方法复位。
        /// </summary>
        public static void RefreshBgmMute()
        {
            if (!_bgmOverrideActive) return;
            try { GameAudioBridge.SetWwiseRtpc(BgmRtpcName, 0f); }
            catch { }
        }

        /// <summary>
        /// 取消自定义 BGM 覆盖，停止自定义音乐并恢复原版游戏 BGM 音量。
        /// </summary>
        public static void ClearBgmOverride(float fadeTime = 0.5f)
        {
            CancelBgmFade();
            if (!_bgmOverrideActive)
            {
                ClearSuspendedBgm();
                return;
            }

            StopBgm(fadeTime);
            ClearSuspendedBgm();
            // 退出游戏期间不再写回原版 Wwise BGM 音量，避免进程关闭瞬间音量突增。
            if (!ModHost.IsQuitting)
            {
                RestoreGameWwiseBgm();
            }
            _bgmOverrideActive = false;
            _bgmMuteOnly = false;
            SdkLog.Info("AUDIO", "已取消自定义 BGM 覆盖并恢复游戏音乐。");
        }

        /// <summary>游戏原版 BGM 音量所用的 Wwise RTPC 名称（与游戏设置面板一致）。</summary>
        private const string BgmRtpcName = "BGMVolume";

        private static void MuteGameWwiseBgm()
        {
            try
            {
                _previousWwiseBgmVolume = GameAudioBridge.GetGameBgmVolume();
                // 通过 Wwise RTPC 将原版 BGM 音量归零，不破坏原版状态机
                GameAudioBridge.SetWwiseRtpc(BgmRtpcName, 0f);
            }
            catch (Exception ex)
            {
                SdkLog.Warn("AUDIO", "静音原版 Wwise BGM 失败: " + ex.Message);
            }
        }

        private static void RestoreGameWwiseBgm()
        {
            try
            {
                // 优先用当前设置值恢复: 覆盖期间玩家可能改过音量，游戏自己也是按这个值写 RTPC 的。
                float targetVol = GameAudioBridge.GetGameBgmVolume();
                if (targetVol < 0f)
                {
                    targetVol = _previousWwiseBgmVolume >= 0f ? _previousWwiseBgmVolume : 0f;
                }
                GameAudioBridge.SetWwiseRtpc(BgmRtpcName, targetVol);
            }
            catch (Exception ex)
            {
                SdkLog.Warn("AUDIO", "恢复原版 Wwise BGM 失败: " + ex.Message);
            }
        }
    }
}
