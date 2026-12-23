using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;
using CesiumLoader.SDK.Internals;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Audio
{
    internal interface IAndroidMediaPlayerBridge
    {
        bool SupportsWorkerThread { get; }
        bool AttachCurrentThread();
        void DetachCurrentThread();
        object CreateMediaPlayer();
        void Call(object player, string method, params object[] args);
        void ReleasePlayer(object player);
    }

    /// <summary>
    /// 安卓平台音频后端：当游戏使用 Wwise 并裁剪掉 UnityEngine.AudioSource/AudioClip 时，
    /// 通过反射调用 Unity 内置的 <c>UnityEngine.AndroidJavaObject</c> 驱动系统原生
    /// <c>android.media.MediaPlayer</c> 播放本地 WAV/OGG/MP3/M4A/AAC/FLAC 音频。
    ///
    /// 线程模型：
    ///   - 所有会触发跨进程 Binder IPC 的 <c>MediaPlayer</c> 调用（特别是同步阻塞的 <c>prepare()</c>）
    ///     均由单一懒启动后台线程（经 <c>AndroidJNI.AttachCurrentThread</c> 绑定 JVM）串行执行；
    ///   - Unity 主线程仅在极短内存锁内更新逻辑状态与版本序号后投递命令并立即返回，彻底消除主线程
    ///     持锁同步调用 <c>prepare()</c> 引发的掉帧或硬卡死风险；
    ///   - 切歌/暂停/停播在 <c>prepare()</c> 完成后通过版本序号二次校验，防止过期曲目抢播；
    ///   - 仅使用非泛型 <c>Call(string, object[])</c> 与 <c>Dispose()</c>，避免 HybridCLR 泛型裁剪风险；
    ///   - 若运行环境裁剪了 <c>AndroidJNI.AttachCurrentThread</c>，自动退回调用线程串行执行。
    /// </summary>
    public sealed class AndroidAudioBackend : IAudioBackend, ISuspendableBgmBackend, IDirectFileAudioBackend, IBgmVolumeControlBackend
    {
        private const string Tag = "AUDIO";
        private const int SfxPoolSize = 6;
        private const int MaxQueuedSfx = 12;
        private const int WorkerWaitSliceMs = 250;

        private enum CommandKind
        {
            PlayOneShot,
            PlayBgm,
            PushBgm,
            ResumeOrPlayBgm,
            DropSuspendedBgm,
            StopBgm,
            PauseBgm,
            ResumeBgm,
            PlayVoice,
            StopVoice
        }

        private struct AudioCommand
        {
            public CommandKind Kind;
            public string Path;
            public bool Loop;
            public float Volume;
            public long Seq;
        }

        private readonly object _initLock = new object();
        private readonly object _stateLock = new object();
        private readonly object _fallbackExecLock = new object();
        private readonly List<AudioCommand> _commandQueue = new List<AudioCommand>(16);
        private readonly AutoResetEvent _workSignal = new AutoResetEvent(false);

        private readonly bool _skipFileExistsCheck;
        private IAndroidMediaPlayerBridge _bridge;

        private volatile bool _initialized;
        private bool _available;

        // 后台工作线程状态（由 _stateLock 保护）
        private Thread _workerThread;
        private bool _workerStarted;
        private bool _workerFailed;
        private volatile bool _shutdownRequested;
        private int _queuedSfxCount;

        // 仅由单一执行线程（工作线程，或降级时的 _fallbackExecLock）访问的 MediaPlayer 实例
        private readonly object[] _sfxPool = new object[SfxPoolSize];
        private int _sfxCursor;
        private object _bgmPlayer;
        private string _workerActiveBgmPath;
        private bool _workerBgmPaused;
        private object _suspendedBgmPlayer;
        private string _workerSuspendedBgmPath;
        private object _voicePlayer;
        private float _lastSentBgmEffectiveVolume = -1f;

        // 逻辑状态（由极短内存锁 _stateLock 保护，主线程零 JNI 阻塞读写）
        private float _masterVolume = 1.0f;
        private float _bgmVolume = 1.0f;
        private float _sfxVolume = 1.0f;
        private float _voiceVolume = 1.0f;
        private float _customVolume = 1.0f;
        private float _activeBgmTrackVolume = 1.0f;
        private bool _bgmVolumeDirty;

        private string _activeBgmPath;
        private volatile bool _isBgmPlaying;
        private volatile bool _isBgmPaused;
        private volatile bool _isVoicePlaying;
        private long _bgmOpSeq;
        private long _bgmStopSeq;
        private long _voiceOpSeq;

        public AndroidAudioBackend()
        {
        }

        internal AndroidAudioBackend(IAndroidMediaPlayerBridge bridge, bool skipFileExistsCheckForTesting = false)
        {
            _bridge = bridge ?? throw new ArgumentNullException(nameof(bridge));
            _skipFileExistsCheck = skipFileExistsCheckForTesting;
            _available = true;
            _initialized = true;
        }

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

        internal bool UsesBackgroundWorker
        {
            get
            {
                EnsureInitialized();
                return _available && _bridge != null && _bridge.SupportsWorkerThread && !_workerFailed;
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            lock (_initLock)
            {
                if (_initialized) return;

                try
                {
                    if (!MobilePlatform.IsAndroid)
                    {
                        _available = false;
                        return;
                    }

                    var bridge = ReflectionAndroidMediaPlayerBridge.TryCreate(out string error);
                    if (bridge == null)
                    {
                        if (!string.IsNullOrEmpty(error))
                            SdkLog.Warn(Tag, error);
                        return;
                    }

                    // 试创建一个空 MediaPlayer 验证 JNI 链路可用（不调 prepare，零 I/O 阻塞）
                    object probe = bridge.CreateMediaPlayer();
                    if (probe == null) return;
                    bridge.ReleasePlayer(probe);

                    _bridge = bridge;
                    _available = true;
                    // 不订阅 Application.focusChanged 暂停自定义 BGM：
                    // 安卓小窗/分屏/浮窗切出（如左侧划出 QQ 小窗）会触发 hasFocus=false，
                    // 而游戏本体与 Wwise BGMVolume=0 覆盖仍持续运行，导致自定义 BGM 意外静音或恢复失败。
                    SdkLog.Info(Tag, bridge.SupportsWorkerThread
                        ? "AndroidAudioBackend 就绪：已启用安卓原生 MediaPlayer 音频后端（后台异步 prepare 工作线程已就绪）。"
                        : "AndroidAudioBackend 就绪：已启用安卓原生 MediaPlayer 音频后端（AndroidJNI.AttachCurrentThread 不可用，使用同步回退模式）。");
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
            if (!IsReadableAudioPath(path)) return;

            float eff;
            lock (_stateLock)
            {
                eff = ComputeEffectiveLocked(channel, volume);
            }
            if (eff <= 0.001f) return;

            DispatchCommand(new AudioCommand
            {
                Kind = CommandKind.PlayOneShot,
                Path = path,
                Volume = eff
            });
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
            if (!IsReadableAudioPath(path)) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                _activeBgmTrackVolume = Mathf.Clamp01(volume);
                float eff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
                _activeBgmPath = path;
                _isBgmPlaying = true;
                _isBgmPaused = false;
                _bgmVolumeDirty = false;
                long seq = ++_bgmOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.PlayBgm,
                    Path = path,
                    Loop = loop,
                    Volume = eff,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void PushBgm(object clip, bool loop, float volume, float fadeTime)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (!IsReadableAudioPath(path)) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                _activeBgmTrackVolume = Mathf.Clamp01(volume);
                float eff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
                _activeBgmPath = path;
                _isBgmPlaying = true;
                _isBgmPaused = false;
                _bgmVolumeDirty = false;
                long seq = ++_bgmOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.PushBgm,
                    Path = path,
                    Loop = loop,
                    Volume = eff,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void ResumeOrPlayBgm(object clip, bool loop, float volume, float fadeTime)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (!IsReadableAudioPath(path)) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                _activeBgmTrackVolume = Mathf.Clamp01(volume);
                float eff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
                _activeBgmPath = path;
                _isBgmPlaying = true;
                _isBgmPaused = false;
                _bgmVolumeDirty = false;
                long seq = ++_bgmOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.ResumeOrPlayBgm,
                    Path = path,
                    Loop = loop,
                    Volume = eff,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void DropSuspendedBgm(object clip)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            DispatchCommand(new AudioCommand
            {
                Kind = CommandKind.DropSuspendedBgm,
                Path = path
            });
        }

        public void ClearSuspendedBgm()
        {
            DropSuspendedBgm(null);
        }

        public void StopBgm(float fadeTime)
        {
            if (!IsAvailable) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                _activeBgmPath = null;
                _isBgmPlaying = false;
                _isBgmPaused = false;
                _bgmVolumeDirty = false;
                long seq = ++_bgmOpSeq;
                _bgmStopSeq = seq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.StopBgm,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void PauseBgm()
        {
            if (!IsAvailable) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                if (!_isBgmPlaying) return;
                _isBgmPlaying = false;
                _isBgmPaused = !string.IsNullOrEmpty(_activeBgmPath);
                long seq = ++_bgmOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.PauseBgm,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void ResumeBgm()
        {
            if (!IsAvailable) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                if (_isBgmPlaying || string.IsNullOrEmpty(_activeBgmPath)) return;
                float eff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
                _isBgmPlaying = true;
                _isBgmPaused = false;
                _bgmVolumeDirty = false;
                long seq = ++_bgmOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.ResumeBgm,
                    Volume = eff,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void PlayVoice(object clip, float volume)
        {
            if (!IsAvailable) return;
            string path = ResolvePath(clip);
            if (!IsReadableAudioPath(path)) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                float eff = ComputeEffectiveLocked(AudioChannel.Voice, volume);
                if (eff <= 0.001f) return;
                _isVoicePlaying = true;
                long seq = ++_voiceOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.PlayVoice,
                    Path = path,
                    Volume = eff,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void StopVoice()
        {
            if (!IsAvailable) return;

            AudioCommand cmd;
            lock (_stateLock)
            {
                _isVoicePlaying = false;
                long seq = ++_voiceOpSeq;
                cmd = new AudioCommand
                {
                    Kind = CommandKind.StopVoice,
                    Seq = seq
                };
            }

            DispatchCommand(cmd);
        }

        public void PlayClipAtPoint(object clip, Vector3 position, float volume)
        {
            PlayOneShot(clip, volume, AudioChannel.Sfx);
        }

        public void SetActiveBgmVolume(float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            bool needSignal;
            bool runInline = false;

            lock (_stateLock)
            {
                _activeBgmTrackVolume = clamped;
                if (!_isBgmPlaying) return;
                _bgmVolumeDirty = true;
                needSignal = _workerStarted && !_workerFailed;
                if (!needSignal && _available && _bridge != null && (!_bridge.SupportsWorkerThread || _workerFailed))
                {
                    runInline = true;
                }
            }

            if (needSignal)
            {
                SignalWorker();
            }
            else if (runInline)
            {
                lock (_fallbackExecLock)
                {
                    ApplyPendingBgmVolumeOnExecutor();
                }
            }
        }

        public void SetVolume(AudioChannel channel, float volume)
        {
            float clamped = Mathf.Clamp01(volume);
            bool needSignal = false;
            bool runInline = false;

            lock (_stateLock)
            {
                switch (channel)
                {
                    case AudioChannel.Master: _masterVolume = clamped; break;
                    case AudioChannel.Bgm: _bgmVolume = clamped; break;
                    case AudioChannel.Sfx: _sfxVolume = clamped; break;
                    case AudioChannel.Voice: _voiceVolume = clamped; break;
                    case AudioChannel.Custom: _customVolume = clamped; break;
                }

                if ((channel == AudioChannel.Master || channel == AudioChannel.Bgm) && _isBgmPlaying)
                {
                    _bgmVolumeDirty = true;
                    needSignal = _workerStarted && !_workerFailed;
                    if (!needSignal && _available && _bridge != null && (!_bridge.SupportsWorkerThread || _workerFailed))
                    {
                        runInline = true;
                    }
                }
            }

            if (needSignal)
            {
                SignalWorker();
            }
            else if (runInline)
            {
                lock (_fallbackExecLock)
                {
                    ApplyPendingBgmVolumeOnExecutor();
                }
            }
        }

        public float GetVolume(AudioChannel channel)
        {
            lock (_stateLock)
            {
                return GetVolumeLocked(channel);
            }
        }

        public void EnsureAudioListener() { }

        internal void ShutdownForTesting(int timeoutMs = 2000)
        {
            Thread worker;
            lock (_stateLock)
            {
                _shutdownRequested = true;
                worker = _workerThread;
            }
            SignalWorker();
            if (worker != null && worker.IsAlive)
            {
                try { worker.Join(timeoutMs); } catch { }
            }
        }

        // =====================================================================
        // 命令调度与后台 JNI 工作线程
        // =====================================================================

        private void DispatchCommand(AudioCommand cmd)
        {
            if (!_available || _bridge == null) return;

            bool useWorker;
            bool workerRunning;
            lock (_stateLock)
            {
                workerRunning = _workerStarted && !_workerFailed;
                bool canRunOnWorker = _bridge.SupportsWorkerThread && !_workerFailed && !_shutdownRequested && !ModHost.IsQuitting;
                if (canRunOnWorker)
                {
                    EnqueueCommandLocked(cmd);
                    if (!_workerStarted)
                    {
                        if (!TryStartWorkerLocked())
                        {
                            canRunOnWorker = false;
                            _commandQueue.Clear();
                            _queuedSfxCount = 0;
                        }
                    }
                    workerRunning = _workerStarted && !_workerFailed;
                }
                useWorker = canRunOnWorker;
            }

            if (useWorker)
            {
                SignalWorker();
                return;
            }

            // 若工作线程仍在运行（例如刚进入 ModHost.IsQuitting），只唤醒让工作线程自行收尾释放，
            // 绝不在主线程跨线程并发触碰工作线程拥有的 MediaPlayer 实例。
            if (workerRunning)
            {
                SignalWorker();
                return;
            }

            // 降级同步串行执行（不持有 _stateLock，仅持独立执行锁）
            lock (_fallbackExecLock)
            {
                ExecuteCommandOnExecutor(cmd);
                ApplyPendingBgmVolumeOnExecutor();
            }
        }

        private void EnqueueCommandLocked(AudioCommand cmd)
        {
            if (cmd.Kind == CommandKind.PlayOneShot)
            {
                while (_queuedSfxCount >= MaxQueuedSfx)
                {
                    int oldestSfx = FindFirstIndexLocked(CommandKind.PlayOneShot);
                    if (oldestSfx < 0) break;
                    _commandQueue.RemoveAt(oldestSfx);
                    _queuedSfxCount--;
                }
                _commandQueue.Add(cmd);
                _queuedSfxCount++;
                return;
            }

            if (cmd.Kind == CommandKind.StopBgm)
            {
                // StopBgm 会清空主 BGM 与挂起 BGM：所有尚未执行的旧 BGM 队列操作全部作废
                for (int i = _commandQueue.Count - 1; i >= 0; i--)
                {
                    if (IsBgmCommand(_commandQueue[i].Kind))
                    {
                        _commandQueue.RemoveAt(i);
                    }
                }
                _commandQueue.Add(cmd);
                return;
            }

            if (cmd.Kind == CommandKind.PlayBgm)
            {
                // 连续未出队的普通 PlayBgm 可安全合并，只保留最新曲目
                for (int i = _commandQueue.Count - 1; i >= 0; i--)
                {
                    if (_commandQueue[i].Kind == CommandKind.PlayBgm)
                    {
                        _commandQueue.RemoveAt(i);
                    }
                    else if (IsBgmCommand(_commandQueue[i].Kind))
                    {
                        break;
                    }
                }
                _commandQueue.Add(cmd);
                return;
            }

            if (cmd.Kind == CommandKind.PlayVoice || cmd.Kind == CommandKind.StopVoice)
            {
                // 语音为独占通道：清除尚未执行的旧语音命令
                for (int i = _commandQueue.Count - 1; i >= 0; i--)
                {
                    CommandKind k = _commandQueue[i].Kind;
                    if (k == CommandKind.PlayVoice || k == CommandKind.StopVoice)
                    {
                        _commandQueue.RemoveAt(i);
                    }
                }
                _commandQueue.Add(cmd);
                return;
            }

            _commandQueue.Add(cmd);
        }

        private int FindFirstIndexLocked(CommandKind kind)
        {
            for (int i = 0; i < _commandQueue.Count; i++)
            {
                if (_commandQueue[i].Kind == kind) return i;
            }
            return -1;
        }

        private static bool IsBgmCommand(CommandKind kind)
        {
            return kind == CommandKind.PlayBgm
                || kind == CommandKind.PushBgm
                || kind == CommandKind.ResumeOrPlayBgm
                || kind == CommandKind.DropSuspendedBgm
                || kind == CommandKind.StopBgm
                || kind == CommandKind.PauseBgm
                || kind == CommandKind.ResumeBgm;
        }

        private bool TryStartWorkerLocked()
        {
            try
            {
                var worker = new Thread(WorkerLoop)
                {
                    IsBackground = true,
                    Name = "CesiumAndroidAudio"
                };
                _workerThread = worker;
                _workerStarted = true;
                worker.Start();
                return true;
            }
            catch (Exception ex)
            {
                _workerThread = null;
                _workerStarted = false;
                _workerFailed = true;
                SdkLog.Warn(Tag, "AndroidAudioBackend 启动后台音频线程失败，退回同步模式: " + ex.Message);
                return false;
            }
        }

        private void SignalWorker()
        {
            try { _workSignal.Set(); }
            catch { }
        }

        private void WorkerLoop()
        {
            bool attached = false;
            try
            {
                attached = _bridge.AttachCurrentThread();
                if (!attached)
                {
                    SdkLog.Warn(Tag, "AndroidAudioBackend 后台线程 AndroidJNI.AttachCurrentThread 失败，后续音频调用退回同步模式。");
                    lock (_stateLock)
                    {
                        _workerFailed = true;
                        _workerStarted = false;
                        _commandQueue.Clear();
                        _queuedSfxCount = 0;
                    }
                    return;
                }

                while (!ModHost.IsQuitting && !_shutdownRequested)
                {
                    AudioCommand cmd;
                    bool hasCommand;
                    bool hasVolumeUpdate;

                    lock (_stateLock)
                    {
                        if (_commandQueue.Count > 0)
                        {
                            cmd = _commandQueue[0];
                            _commandQueue.RemoveAt(0);
                            if (cmd.Kind == CommandKind.PlayOneShot && _queuedSfxCount > 0)
                                _queuedSfxCount--;
                            hasCommand = true;
                        }
                        else
                        {
                            cmd = default(AudioCommand);
                            hasCommand = false;
                        }
                        hasVolumeUpdate = !hasCommand && _bgmVolumeDirty;
                    }

                    if (hasCommand)
                    {
                        ExecuteCommandOnExecutor(cmd);
                        ApplyPendingBgmVolumeOnExecutor();
                        continue;
                    }

                    if (hasVolumeUpdate)
                    {
                        ApplyPendingBgmVolumeOnExecutor();
                        continue;
                    }

                    try { _workSignal.WaitOne(WorkerWaitSliceMs); }
                    catch { break; }
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "AndroidAudioBackend 后台音频线程异常退出: " + ex.Message);
            }
            finally
            {
                ReleaseAllPlayersOnExecutor();
                if (attached)
                {
                    try { _bridge.DetachCurrentThread(); }
                    catch { }
                }
                lock (_stateLock)
                {
                    _workerStarted = false;
                    _workerThread = null;
                }
            }
        }

        // =====================================================================
        // 单执行线程 MediaPlayer 操作（严禁在 _stateLock 内调用）
        // =====================================================================

        private void ExecuteCommandOnExecutor(AudioCommand cmd)
        {
            try
            {
                switch (cmd.Kind)
                {
                    case CommandKind.PlayOneShot:
                        ExecutePlayOneShot(cmd.Path, cmd.Volume);
                        break;
                    case CommandKind.PlayBgm:
                        ExecutePlayBgm(cmd);
                        break;
                    case CommandKind.PushBgm:
                        ExecutePushBgm(cmd);
                        break;
                    case CommandKind.ResumeOrPlayBgm:
                        ExecuteResumeOrPlayBgm(cmd);
                        break;
                    case CommandKind.DropSuspendedBgm:
                        ExecuteDropSuspendedBgm(cmd.Path);
                        break;
                    case CommandKind.StopBgm:
                        ExecuteStopBgm();
                        break;
                    case CommandKind.PauseBgm:
                        ExecutePauseBgm();
                        break;
                    case CommandKind.ResumeBgm:
                        ExecuteResumeBgm(cmd);
                        break;
                    case CommandKind.PlayVoice:
                        ExecutePlayVoice(cmd);
                        break;
                    case CommandKind.StopVoice:
                        ExecuteStopVoice();
                        break;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, $"AndroidAudioBackend 执行 {cmd.Kind} 失败 ({cmd.Path ?? ""}): {ex.Message}");
            }
        }

        private void ExecutePlayOneShot(string path, float eff)
        {
            int idx = _sfxCursor++ % SfxPoolSize;
            object player = _sfxPool[idx];
            if (player == null)
            {
                player = _bridge.CreateMediaPlayer();
                _sfxPool[idx] = player;
            }
            if (player == null) return;

            try
            {
                SafeCall(player, "reset");
                _bridge.Call(player, "setDataSource", path);
                _bridge.Call(player, "setLooping", false);
                _bridge.Call(player, "setVolume", eff, eff);
                _bridge.Call(player, "prepare");
                if (!ModHost.IsQuitting && !_shutdownRequested)
                {
                    _bridge.Call(player, "start");
                }
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, $"AndroidAudioBackend.PlayOneShot 失败 ({path}): {ex.Message}");
            }
        }

        private void ExecutePlayBgm(AudioCommand cmd)
        {
            if (IsBgmCommandSupersededByStop(cmd.Seq)) return;

            if (_bgmPlayer == null) _bgmPlayer = _bridge.CreateMediaPlayer();
            if (_bgmPlayer == null) return;

            PrepareAndMaybeStartBgm(_bgmPlayer, cmd.Path, cmd.Loop, cmd.Volume, cmd.Seq);
        }

        private void ExecutePushBgm(AudioCommand cmd)
        {
            if (IsBgmCommandSupersededByStop(cmd.Seq)) return;

            if (_bgmPlayer != null && !string.IsNullOrEmpty(_workerActiveBgmPath) &&
                string.Equals(_workerActiveBgmPath, cmd.Path, StringComparison.OrdinalIgnoreCase))
            {
                SafeCall(_bgmPlayer, "setLooping", cmd.Loop);
                SafeCall(_bgmPlayer, "setVolume", cmd.Volume, cmd.Volume);
                _lastSentBgmEffectiveVolume = cmd.Volume;
                if (_workerBgmPaused && ShouldStartBgmAfterPrepare(cmd.Seq, out float latestEff))
                {
                    if (Math.Abs(latestEff - cmd.Volume) > 0.001f)
                    {
                        SafeCall(_bgmPlayer, "setVolume", latestEff, latestEff);
                        _lastSentBgmEffectiveVolume = latestEff;
                    }
                    SafeCall(_bgmPlayer, "start");
                    _workerBgmPaused = false;
                }
                return;
            }

            if (_bgmPlayer != null && !string.IsNullOrEmpty(_workerActiveBgmPath))
            {
                if (_suspendedBgmPlayer != null)
                {
                    _bridge.ReleasePlayer(_suspendedBgmPlayer);
                    _suspendedBgmPlayer = null;
                    _workerSuspendedBgmPath = null;
                }
                // 仅当正在播放时调 pause；若仍停留在 Prepared 态（未 start），直接挂起避免 MediaPlayer(-38) 状态错误
                if (!_workerBgmPaused)
                {
                    SafeCall(_bgmPlayer, "pause");
                }
                _suspendedBgmPlayer = _bgmPlayer;
                _workerSuspendedBgmPath = _workerActiveBgmPath;
                _bgmPlayer = _bridge.CreateMediaPlayer();
                _workerActiveBgmPath = null;
                _workerBgmPaused = false;
            }
            else if (_bgmPlayer == null)
            {
                _bgmPlayer = _bridge.CreateMediaPlayer();
            }

            if (_bgmPlayer == null) return;
            PrepareAndMaybeStartBgm(_bgmPlayer, cmd.Path, cmd.Loop, cmd.Volume, cmd.Seq);
        }

        private void ExecuteResumeOrPlayBgm(AudioCommand cmd)
        {
            if (IsBgmCommandSupersededByStop(cmd.Seq)) return;

            if (_workerBgmPaused && _bgmPlayer != null &&
                string.Equals(_workerActiveBgmPath, cmd.Path, StringComparison.OrdinalIgnoreCase))
            {
                SafeCall(_bgmPlayer, "setLooping", cmd.Loop);
                if (ShouldStartBgmAfterPrepare(cmd.Seq, out float latestEff))
                {
                    SafeCall(_bgmPlayer, "setVolume", latestEff, latestEff);
                    _lastSentBgmEffectiveVolume = latestEff;
                    SafeCall(_bgmPlayer, "start");
                    _workerBgmPaused = false;
                }
                return;
            }

            if (_suspendedBgmPlayer != null &&
                string.Equals(_workerSuspendedBgmPath, cmd.Path, StringComparison.OrdinalIgnoreCase))
            {
                if (_bgmPlayer != null)
                {
                    _bridge.ReleasePlayer(_bgmPlayer);
                }
                _bgmPlayer = _suspendedBgmPlayer;
                _workerActiveBgmPath = _workerSuspendedBgmPath;
                _suspendedBgmPlayer = null;
                _workerSuspendedBgmPath = null;

                SafeCall(_bgmPlayer, "setLooping", cmd.Loop);
                if (ShouldStartBgmAfterPrepare(cmd.Seq, out float latestEff))
                {
                    SafeCall(_bgmPlayer, "setVolume", latestEff, latestEff);
                    _lastSentBgmEffectiveVolume = latestEff;
                    SafeCall(_bgmPlayer, "start");
                    _workerBgmPaused = false;
                }
                else
                {
                    _workerBgmPaused = true;
                }
                return;
            }

            if (_bgmPlayer == null) _bgmPlayer = _bridge.CreateMediaPlayer();
            if (_bgmPlayer == null) return;
            PrepareAndMaybeStartBgm(_bgmPlayer, cmd.Path, cmd.Loop, cmd.Volume, cmd.Seq);
        }

        private void PrepareAndMaybeStartBgm(object player, string path, bool loop, float initialEff, long seq)
        {
            _workerActiveBgmPath = null;
            _workerBgmPaused = false;
            SafeCall(player, "reset");
            _bridge.Call(player, "setDataSource", path);
            _bridge.Call(player, "setLooping", loop);
            _bridge.Call(player, "setVolume", initialEff, initialEff);
            _bridge.Call(player, "prepare");

            _workerActiveBgmPath = path;
            _lastSentBgmEffectiveVolume = initialEff;

            // prepare() 可能耗时数十~数百毫秒；期间若主线程已切歌、暂停或停止，绝不抢先 start()
            if (!ShouldStartBgmAfterPrepare(seq, out float latestEff))
            {
                _workerBgmPaused = true;
                return;
            }

            if (Math.Abs(latestEff - initialEff) > 0.001f)
            {
                SafeCall(player, "setVolume", latestEff, latestEff);
                _lastSentBgmEffectiveVolume = latestEff;
            }

            _bridge.Call(player, "start");
            _workerBgmPaused = false;
        }

        private void ExecuteDropSuspendedBgm(string path)
        {
            if (_suspendedBgmPlayer != null &&
                (string.IsNullOrEmpty(path) || string.Equals(_workerSuspendedBgmPath, path, StringComparison.OrdinalIgnoreCase)))
            {
                _bridge.ReleasePlayer(_suspendedBgmPlayer);
                _suspendedBgmPlayer = null;
                _workerSuspendedBgmPath = null;
            }
        }

        private void ExecuteStopBgm()
        {
            if (_bgmPlayer != null)
            {
                SafeCall(_bgmPlayer, "stop");
                SafeCall(_bgmPlayer, "reset");
            }
            if (_suspendedBgmPlayer != null)
            {
                _bridge.ReleasePlayer(_suspendedBgmPlayer);
                _suspendedBgmPlayer = null;
                _workerSuspendedBgmPath = null;
            }
            _workerActiveBgmPath = null;
            _workerBgmPaused = false;
            _lastSentBgmEffectiveVolume = -1f;
        }

        private void ExecutePauseBgm()
        {
            if (_bgmPlayer != null && !string.IsNullOrEmpty(_workerActiveBgmPath))
            {
                if (!_workerBgmPaused)
                {
                    SafeCall(_bgmPlayer, "pause");
                }
                _workerBgmPaused = true;
            }
        }

        private void ExecuteResumeBgm(AudioCommand cmd)
        {
            if (_bgmPlayer == null || string.IsNullOrEmpty(_workerActiveBgmPath)) return;
            if (!ShouldStartBgmAfterPrepare(cmd.Seq, out float latestEff)) return;

            SafeCall(_bgmPlayer, "setVolume", latestEff, latestEff);
            _lastSentBgmEffectiveVolume = latestEff;
            SafeCall(_bgmPlayer, "start");
            _workerBgmPaused = false;
        }

        private void ExecutePlayVoice(AudioCommand cmd)
        {
            if (_voicePlayer == null) _voicePlayer = _bridge.CreateMediaPlayer();
            if (_voicePlayer == null) return;

            try
            {
                SafeCall(_voicePlayer, "reset");
                _bridge.Call(_voicePlayer, "setDataSource", cmd.Path);
                _bridge.Call(_voicePlayer, "setLooping", false);
                _bridge.Call(_voicePlayer, "setVolume", cmd.Volume, cmd.Volume);
                _bridge.Call(_voicePlayer, "prepare");

                bool shouldStart;
                lock (_stateLock)
                {
                    shouldStart = !ModHost.IsQuitting && !_shutdownRequested && _isVoicePlaying && cmd.Seq == _voiceOpSeq;
                }
                if (shouldStart)
                {
                    _bridge.Call(_voicePlayer, "start");
                }
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, $"AndroidAudioBackend.PlayVoice 失败 ({cmd.Path}): {ex.Message}");
            }
        }

        private void ExecuteStopVoice()
        {
            if (_voicePlayer != null)
            {
                SafeCall(_voicePlayer, "stop");
                SafeCall(_voicePlayer, "reset");
            }
        }

        private void ApplyPendingBgmVolumeOnExecutor()
        {
            float eff;
            bool shouldApply;
            lock (_stateLock)
            {
                if (!_bgmVolumeDirty) return;
                _bgmVolumeDirty = false;
                shouldApply = _isBgmPlaying;
                eff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
            }

            if (!shouldApply || _bgmPlayer == null) return;
            if (Math.Abs(eff - _lastSentBgmEffectiveVolume) > 0.001f)
            {
                SafeCall(_bgmPlayer, "setVolume", eff, eff);
                _lastSentBgmEffectiveVolume = eff;
            }
        }

        private void ReleaseAllPlayersOnExecutor()
        {
            if (_bridge == null) return;
            try
            {
                if (_bgmPlayer != null)
                {
                    _bridge.ReleasePlayer(_bgmPlayer);
                    _bgmPlayer = null;
                }
                if (_suspendedBgmPlayer != null)
                {
                    _bridge.ReleasePlayer(_suspendedBgmPlayer);
                    _suspendedBgmPlayer = null;
                }
                if (_voicePlayer != null)
                {
                    _bridge.ReleasePlayer(_voicePlayer);
                    _voicePlayer = null;
                }
                for (int i = 0; i < _sfxPool.Length; i++)
                {
                    if (_sfxPool[i] != null)
                    {
                        _bridge.ReleasePlayer(_sfxPool[i]);
                        _sfxPool[i] = null;
                    }
                }
            }
            catch { }
        }

        private bool IsBgmCommandSupersededByStop(long seq)
        {
            lock (_stateLock)
            {
                return ModHost.IsQuitting || _shutdownRequested || seq < _bgmStopSeq;
            }
        }

        private bool ShouldStartBgmAfterPrepare(long seq, out float latestEff)
        {
            lock (_stateLock)
            {
                latestEff = ComputeEffectiveLocked(AudioChannel.Bgm, _activeBgmTrackVolume);
                _bgmVolumeDirty = false;
                return !ModHost.IsQuitting && !_shutdownRequested && _isBgmPlaying && seq == _bgmOpSeq;
            }
        }

        private float GetVolumeLocked(AudioChannel channel)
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

        private float ComputeEffectiveLocked(AudioChannel channel, float requested)
        {
            float chVol = channel == AudioChannel.Master ? 1.0f : GetVolumeLocked(channel);
            return Mathf.Clamp01(requested * _masterVolume * chVol);
        }

        private bool IsReadableAudioPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return _skipFileExistsCheck || File.Exists(path);
        }

        private static string ResolvePath(object clip)
        {
            if (clip is AudioClipHandle handle && !string.IsNullOrEmpty(handle.SourcePath))
                return handle.SourcePath;
            if (clip is string s) return s;
            return null;
        }

        private void SafeCall(object javaObj, string method, params object[] args)
        {
            try { _bridge.Call(javaObj, method, args); } catch { }
        }

        // =====================================================================
        // 生产反射桥：UnityEngine.AndroidJavaObject + UnityEngine.AndroidJNI
        // =====================================================================

        private sealed class ReflectionAndroidMediaPlayerBridge : IAndroidMediaPlayerBridge
        {
            private readonly ConstructorInfo _javaObjectCtor;
            private readonly MethodInfo _callMethod;
            private readonly MethodInfo _disposeMethod;
            private readonly MethodInfo _attachThreadMethod;
            private readonly MethodInfo _detachThreadMethod;

            private ReflectionAndroidMediaPlayerBridge(
                ConstructorInfo javaObjectCtor,
                MethodInfo callMethod,
                MethodInfo disposeMethod,
                MethodInfo attachThreadMethod,
                MethodInfo detachThreadMethod)
            {
                _javaObjectCtor = javaObjectCtor;
                _callMethod = callMethod;
                _disposeMethod = disposeMethod;
                _attachThreadMethod = attachThreadMethod;
                _detachThreadMethod = detachThreadMethod;
            }

            public bool SupportsWorkerThread => _attachThreadMethod != null && _detachThreadMethod != null;

            public static ReflectionAndroidMediaPlayerBridge TryCreate(out string error)
            {
                error = null;
                Type javaObjectType = RuntimeAssemblyService.FindType("UnityEngine.AndroidJavaObject");
                if (javaObjectType == null)
                {
                    error = "AndroidAudioBackend: 未找到 UnityEngine.AndroidJavaObject，安卓音频兜底不可用。";
                    return null;
                }

                ConstructorInfo ctor = javaObjectType.GetConstructor(new[] { typeof(string), typeof(object[]) });
                MethodInfo callMethod = null;
                foreach (var m in javaObjectType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (m.Name == "Call" && !m.IsGenericMethodDefinition)
                    {
                        var ps = m.GetParameters();
                        if (ps.Length == 2 && ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(object[]))
                        {
                            callMethod = m;
                            break;
                        }
                    }
                }
                MethodInfo disposeMethod = javaObjectType.GetMethod("Dispose", Type.EmptyTypes);

                if (ctor == null || callMethod == null)
                {
                    error = "AndroidAudioBackend: 未找到 AndroidJavaObject 构造函数或 Call(string, object[])。";
                    return null;
                }

                MethodInfo attachMethod = null;
                MethodInfo detachMethod = null;
                try
                {
                    Type jniType = RuntimeAssemblyService.FindType("UnityEngine.AndroidJNI");
                    if (jniType != null)
                    {
                        attachMethod = jniType.GetMethod("AttachCurrentThread", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                        detachMethod = jniType.GetMethod("DetachCurrentThread", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    }
                }
                catch { }

                return new ReflectionAndroidMediaPlayerBridge(ctor, callMethod, disposeMethod, attachMethod, detachMethod);
            }

            public bool AttachCurrentThread()
            {
                if (_attachThreadMethod == null) return false;
                try
                {
                    object result = _attachThreadMethod.Invoke(null, null);
                    if (result is int code) return code == 0;
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            public void DetachCurrentThread()
            {
                if (_detachThreadMethod == null) return;
                try { _detachThreadMethod.Invoke(null, null); }
                catch { }
            }

            public object CreateMediaPlayer()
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

            public void Call(object javaObj, string method, params object[] args)
            {
                _callMethod.Invoke(javaObj, new object[] { method, args ?? new object[0] });
            }

            public void ReleasePlayer(object javaObj)
            {
                if (javaObj == null) return;
                try { Call(javaObj, "release"); } catch { }
                try { _disposeMethod?.Invoke(javaObj, null); } catch { }
            }
        }
    }
}
