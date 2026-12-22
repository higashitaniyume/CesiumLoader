using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;

namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// 音频事件中枢与挂钩管理。
    ///
    /// 负责拦截游戏内所有一次性音效、角色语音与 UI 声音（通过 FairyGUI Stage.inst.playSoundCallback），
    /// 并派发给 SDK 订阅者或执行声明式的音频替换规则。
    ///
    /// <para>
    /// 背景音乐（BGM）不在上述回调里：游戏的 BGM 由
    /// <c>Core.Audio.BGMHelper.TryPlayBGM</c> → <c>AudioManager.PlayBGM</c> → <c>BGMModule.PlayBGM</c> →
    /// <c>AkSoundEngine.PostEvent</c> 直接播放，没有任何可以替换的委托字段。因此这里额外维护一个
    /// BGM 监视循环：按固定间隔询问游戏自身「哪首 BGM 在播」，识别到换曲/停止时按同一套替换规则
    /// 决定静音还是用自定义音乐覆盖（见 <see cref="BeforeBgmPlay"/>）。
    /// </para>
    /// </summary>
    public static class AudioEvents
    {
        /// <summary>BGM 状态与音量同步检查间隔(毫秒)。</summary>
        private const int BgmWatchIntervalMs = 250;

        /// <summary>BGM 同 bank 切歌淡入淡出步进间隔(毫秒)。</summary>
        private const int BgmFadeIntervalMs = 40;

        /// <summary>常态下原版 Wwise BGM 静音压制巡检间隔(毫秒)；设置窗口打开期间每次 watch 立即压制。</summary>
        private const int BgmMuteRefreshIntervalMs = 1000;

        /// <summary>Stage 音效挂钩巡检间隔(毫秒)。</summary>
        private const int StageHookIntervalMs = 1000;

        /// <summary>连续多少个 tick 没看到任何 BGM 播放，才认为「BGM 已停止」（避免换曲瞬间的抖动）。</summary>
        private const int BgmMissingTicksBeforeRelease = 2;

        /// <summary>单次音效派发允许的最大嵌套重入深度，防止极端循环调用栈溢出。</summary>
        private const int MaxSoundReentryDepth = 4;

        private static readonly Action<int> WrappedPlaySoundDelegate = OnWrappedPlaySound;

        internal sealed class PlaySoundHookHost
        {
            public Func<object> GetStage { get; set; }
            public Func<object, Action<int>> GetCallback { get; set; }
            public Func<object, Action<int>, bool> SetCallback { get; set; }
            public Func<Action<int>, bool> IsGameOriginalCallback { get; set; }
            public Func<Action<int>> TryGetGameOriginalCallback { get; set; }
        }

        private static PlaySoundHookHost _hookHostOverride;
        private static Action<int> _myWrappedPlaySound;
        private static Action<int> _originalPlaySound;
        private static Action<int> _gameOriginalPlaySound;
        private static object _hookedStage;
        private static bool _externalTakeoverLogged;
        private static bool _cycleBreakLogged;
        [ThreadStatic] private static bool _inOriginalPlaySoundInvoke;
        internal static bool IsInOriginalPlaySoundInvoke => _inOriginalPlaySoundInvoke;
        internal static bool HasSoundListeners => _beforeSoundPlay != null || _afterSoundPlay != null || _beforeBgmPlay != null;
        [ThreadStatic] private static int _soundCallbackDepth;
        private static int _autoHookStarted;
        private static int _interceptedCount;
        private static int _replacedCount;
        private static int _mutedCount;

        // ---- BGM 监视状态 ----

        private sealed class SuspendedBgmEntry
        {
            public int BankId;
            public int EventConfigId;
            public object Clip;
        }

        private static EventHandler<BgmPlayEventArgs> _beforeBgmPlay;
        private static int _bgmAppliedEventConfigId;
        private static int _bgmAppliedBankId;
        private static string _bgmAppliedStateName = string.Empty;
        private static bool _bgmAppliedSuppress;
        private static bool _bgmAppliedMuteOnly;
        private static object _bgmAppliedClip;
        private static readonly System.Collections.Generic.List<SuspendedBgmEntry> _suspendedBgmOverrides =
            new System.Collections.Generic.List<SuspendedBgmEntry>();
        internal static Func<int, bool> IsBgmBankSuspendedOverrideForTesting;
        internal static Func<int, string> GetBgmStateNameOverrideForTesting;
        internal static bool UseFadeTransitionsForTesting;
        private static volatile bool _bgmForceReevaluate;
        private static int _bgmMissingTicks;
        private static int _currentBgmEventConfigId;
        private static string _currentBgmEventName = string.Empty;
        private static string _currentBgmStateName = string.Empty;
        private static int _bgmInterceptedCount;
        private static int _bgmReplacedCount;
        private static int _bgmMutedCount;

        private static EventHandler<SoundPlayEventArgs> _beforeSoundPlay;
        /// <summary>声音播放前触发（允许取消、重定向或指定替换音频）。</summary>
        public static event EventHandler<SoundPlayEventArgs> BeforeSoundPlay
        {
            add { _beforeSoundPlay += value; StartAutoHook(); }
            remove { _beforeSoundPlay -= value; }
        }

        private static Action<int, string> _afterSoundPlay;
        /// <summary>声音播放后触发（已拦截/取消的声音不会触发）。</summary>
        public static event Action<int, string> AfterSoundPlay
        {
            add { _afterSoundPlay += value; StartAutoHook(); }
            remove { _afterSoundPlay -= value; }
        }

        /// <summary>
        /// 背景音乐（BGM）切换前触发（换曲、恢复上一首时）。
        ///
        /// 参数里的 <see cref="BgmPlayEventArgs.EventConfigId"/> 与该 BGM 在游戏 `Audio.Event`
        /// 配表中的播放事件 ID 一致（例如 10011 = BGM_Login），可以用它与音效同样的方式匹配。
        /// 订阅后 SDK 会自动开始监视 BGM 状态；除订阅之外，注册到
        /// <see cref="AudioService.RegisterReplacement(AudioReplacementRule)"/> 的规则也会自动生效。
        /// </summary>
        public static event EventHandler<BgmPlayEventArgs> BeforeBgmPlay
        {
            add { _beforeBgmPlay += value; StartAutoHook(); }
            remove { _beforeBgmPlay -= value; }
        }

        /// <summary>累计拦截的声音次数。</summary>
        public static int InterceptedCount => _interceptedCount;

        /// <summary>累计替换为自定义音频的声音次数。</summary>
        public static int ReplacedCount => _replacedCount;

        /// <summary>累计被静音的声音次数。</summary>
        public static int MutedCount => _mutedCount;

        /// <summary>累计识别到的 BGM 播放次数（含未匹配任何规则的原版曲目）。</summary>
        public static int BgmInterceptedCount => _bgmInterceptedCount;

        /// <summary>累计被自定义音乐替换的 BGM 次数。</summary>
        public static int BgmReplacedCount => _bgmReplacedCount;

        /// <summary>累计被静音的 BGM 次数。</summary>
        public static int BgmMutedCount => _bgmMutedCount;

        /// <summary>当前正在播放的 BGM 的 `Audio.Event` 配置 ID；无法识别时为 0。</summary>
        public static int CurrentBgmEventConfigId => _currentBgmEventConfigId;

        /// <summary>当前正在播放的 BGM 的 Wwise 事件名；无法识别时为空。</summary>
        public static string CurrentBgmEventName => _currentBgmEventName;

        /// <summary>当前正在播放的 BGM 的 Wwise 实时状态全名（如 "BGM_Map_Phase.Phase2"）；无法识别时为空。</summary>
        public static string CurrentBgmStateName => _currentBgmStateName;

        /// <summary>
        /// 该 `Audio.Event` 配置 ID 是否为 BGM 播放事件。
        /// 供 Mod 判断一条规则属于 BGM 还是普通音效（BGM 替换走循环与覆盖逻辑）。
        /// </summary>
        public static bool IsBgmEvent(int eventConfigId)
        {
            return GameAudioBridge.IsBgmPlayEvent(eventConfigId);
        }

        /// <summary>
        /// 该 `Audio.Event` 配置 ID 是否为 BGM 停止事件（如 10012 = BGM_Login_Stop）。
        /// 停止事件本身不播放音乐，为它注册替换规则不会生效，可用于给玩家提示。
        /// </summary>
        public static bool IsBgmStopEvent(int eventConfigId)
        {
            return GameAudioBridge.IsBgmStopEvent(eventConfigId);
        }

        /// <summary>
        /// 启动内部自动挂钩循环（每 250 毫秒检查一次 BGM 状态，每秒确认一次音效挂钩）。
        /// 首次订阅事件或显式调用时均会自动启动。
        /// </summary>
        public static void StartAutoHook()
        {
            if (Interlocked.CompareExchange(ref _autoHookStarted, 1, 0) != 0) return;
            try
            {
                AutoHookLoopAsync().Forget();
            }
            catch
            {
                Interlocked.Exchange(ref _autoHookStarted, 0);
            }
        }

        private static async UniTaskVoid AutoHookLoopAsync()
        {
            DateTime nextStageCheck = DateTime.MinValue;
            DateTime nextWatchCheck = DateTime.MinValue;
            DateTime nextMuteRefresh = DateTime.MinValue;
            try
            {
                while (!ModHost.IsQuitting)
                {
                    DateTime now = DateTime.UtcNow;
                    bool wasFading = AudioService.IsBgmFading;
                    try
                    {
                        if (now >= nextStageCheck)
                        {
                            nextStageCheck = now.AddMilliseconds(StageHookIntervalMs);
                            try { EnsureHooked(); } catch { }
                        }

                        if (now >= nextWatchCheck)
                        {
                            nextWatchCheck = now.AddMilliseconds(BgmWatchIntervalMs);
                            try { ProcessBgmWatch(); } catch { }
                            // 覆盖生效期间把原版 BGM 音量持续压回静音：
                            // 设置窗口打开时每次 watch 立即压制，常态每 1000ms 压制一次以减少无效反射/Wwise 写入。
                            if (AudioService.IsBgmOverrideActive && (now >= nextMuteRefresh || GameAudioBridge.IsSettingWindowOpen()))
                            {
                                nextMuteRefresh = now.AddMilliseconds(BgmMuteRefreshIntervalMs);
                                try { AudioService.RefreshBgmMute(); } catch { }
                            }
                            if (!AudioService.IsBgmFading)
                            {
                                try { AudioService.SyncActiveBgmVolume(); } catch { }
                            }
                        }

                        if (wasFading && AudioService.IsBgmFading)
                        {
                            try { AudioService.StepBgmFade(); } catch { }
                        }
                    }
                    catch { }

                    int delayMs = AudioService.IsBgmFading ? BgmFadeIntervalMs : BgmWatchIntervalMs;
                    try { await UniTask.Delay(delayMs, ignoreTimeScale: true); }
                    catch
                    {
                        return;
                    }
                }
            }
            finally
            {
                if (ModHost.IsQuitting && _bgmAppliedSuppress && !_bgmAppliedMuteOnly && AudioService.IsBgmPlaying)
                {
                    try { AudioService.StopBgm(0f); } catch { }
                }
                // 循环退出后允许后续再次 StartAutoHook 重启, 否则 BGM 监视会永久失效。
                Interlocked.Exchange(ref _autoHookStarted, 0);
            }
        }

        /// <summary>
        /// 检查并安装 Stage.inst.playSoundCallback 的挂钩包装。
        /// 幂等且安全：若 Stage 尚未初始化则静默跳过，待自动循环下一秒重试；
        /// 若发现其他模组接管了回调，则礼让不再反包，避免互包成环。
        /// </summary>
        public static void EnsureHooked()
        {
            try
            {
                object stage = GetStageInstance();
                if (stage == null) return;

                if (_hookedStage != null && !ReferenceEquals(stage, _hookedStage))
                {
                    _myWrappedPlaySound = null;
                    _originalPlaySound = null;
                    _hookedStage = null;
                    _externalTakeoverLogged = false;
                    _cycleBreakLogged = false;
                }

                Action<int> cur = GetStagePlaySoundCallback(stage);
                if (cur == null || IsMyWrappedCallback(cur)) return;

                bool curIsGameOriginal = IsGameOriginalCallback(cur);
                if (curIsGameOriginal)
                {
                    _gameOriginalPlaySound = cur;
                }
                else if (_gameOriginalPlaySound == null)
                {
                    _gameOriginalPlaySound = TryGetGameOriginalCallback();
                }

                // 若当前已有生效包装且并非游戏原版重置，说明外部模组把我们包在内层或接管了回调。
                // 此时不能再次反包回去，否则会与定时重挂的第三方模组形成死循环。
                if (_myWrappedPlaySound != null && !curIsGameOriginal)
                {
                    if (AreSameCallback(cur, _originalPlaySound))
                    {
                        Action<int> fallback = ResolveGameOriginalFallback();
                        if (IsMyWrappedCallback(fallback) || AreSameCallback(fallback, cur))
                        {
                            fallback = null;
                        }
                        _originalPlaySound = fallback;

                        if (!_externalTakeoverLogged)
                        {
                            _externalTakeoverLogged = true;
                            SdkLog.Warn("AUDIO",
                                "检测到外部音效回调接管 (" + DescribeCallback(cur) + ")，已让出外层挂钩并切换回退至游戏原版以避免递归循环。");
                        }
                    }
                    else if (!_externalTakeoverLogged)
                    {
                        _externalTakeoverLogged = true;
                        SdkLog.Warn("AUDIO",
                            "检测到 Stage.inst.playSoundCallback 已被外部回调接管 (" + DescribeCallback(cur) + ")，保持当前链不重复挂钩。");
                    }
                    return;
                }

                Action<int> previousOriginal = _originalPlaySound;
                _originalPlaySound = cur;

                if (SetStagePlaySoundCallback(stage, WrappedPlaySoundDelegate))
                {
                    _myWrappedPlaySound = WrappedPlaySoundDelegate;
                    _hookedStage = stage;
                    _externalTakeoverLogged = false;
                    SdkLog.Write("AUDIO", "[挂钩] Stage.inst.playSoundCallback");
                }
                else
                {
                    _originalPlaySound = previousOriginal;
                }
            }
            catch { }
        }

        private static void OnWrappedPlaySound(int eventConfigId)
        {
            if (_inOriginalPlaySoundInvoke)
            {
                Action<int> cyclicTarget = _originalPlaySound;
                Action<int> fallback = ResolveGameOriginalFallback();
                if (IsMyWrappedCallback(fallback) || AreSameCallback(fallback, cyclicTarget))
                {
                    fallback = null;
                }

                _originalPlaySound = fallback;

                if (!_cycleBreakLogged)
                {
                    _cycleBreakLogged = true;
                    SdkLog.Warn("AUDIO",
                        "检测到音效回调递归环 (" + DescribeCallback(cyclicTarget) + ")，已断开循环并回退至游戏原版回调。");
                }

                if (fallback != null && _soundCallbackDepth < MaxSoundReentryDepth)
                {
                    _soundCallbackDepth++;
                    try { fallback(eventConfigId); }
                    catch (Exception ex) { SdkLog.Error("AUDIO", "音频回退原版处理异常: " + ex); }
                    finally { _soundCallbackDepth--; }
                }
                return;
            }

            if (_myWrappedPlaySound == null)
            {
                InvokeOriginalPlaySoundGuarded(eventConfigId);
                return;
            }

            if (_soundCallbackDepth >= MaxSoundReentryDepth)
            {
                return;
            }

            _soundCallbackDepth++;
            try
            {
                try
                {
                    if (ProcessSoundEvent(eventConfigId, InvokeOriginalPlaySoundGuarded))
                    {
                        return; // 已被取消、替换或重定向
                    }
                }
                catch (Exception ex)
                {
                    SdkLog.Error("AUDIO", "音频拦截处理异常: " + ex);
                    if (ex is StackOverflowException) return;
                }

                InvokeOriginalPlaySoundGuarded(eventConfigId);
            }
            finally
            {
                _soundCallbackDepth--;
            }
        }

        private static void InvokeOriginalPlaySoundGuarded(int eventConfigId)
        {
            Action<int> target = _originalPlaySound;
            if (target == null || IsMyWrappedCallback(target)) return;

            bool prev = _inOriginalPlaySoundInvoke;
            _inOriginalPlaySoundInvoke = true;
            try
            {
                target(eventConfigId);
            }
            finally
            {
                _inOriginalPlaySoundInvoke = prev;
            }
        }

        /// <summary>
        /// 恢复原生回调（用于测试或清理）。
        /// </summary>
        public static void Unhook()
        {
            try
            {
                object stage = GetStageInstance();
                if (stage != null && IsMyWrappedCallback(GetStagePlaySoundCallback(stage)))
                {
                    SetStagePlaySoundCallback(stage, _originalPlaySound);
                    _originalPlaySound = null;
                }
                else
                {
                    Action<int> fallback = ResolveGameOriginalFallback();
                    if (fallback != null && !IsMyWrappedCallback(fallback))
                    {
                        _originalPlaySound = fallback;
                    }
                }
            }
            catch { }
            _myWrappedPlaySound = null;
            _hookedStage = null;
            _externalTakeoverLogged = false;
            _cycleBreakLogged = false;
        }

        private static object GetStageInstance()
        {
            return _hookHostOverride?.GetStage != null
                ? _hookHostOverride.GetStage()
                : GameAudioBridge.GetStageInstance();
        }

        private static Action<int> GetStagePlaySoundCallback(object stage)
        {
            return _hookHostOverride?.GetCallback != null
                ? _hookHostOverride.GetCallback(stage)
                : GameAudioBridge.GetStagePlaySoundCallback(stage);
        }

        private static bool SetStagePlaySoundCallback(object stage, Action<int> callback)
        {
            return _hookHostOverride?.SetCallback != null
                ? _hookHostOverride.SetCallback(stage, callback)
                : GameAudioBridge.SetStagePlaySoundCallback(stage, callback);
        }

        private static bool IsGameOriginalCallback(Action<int> callback)
        {
            if (callback == null) return false;
            return _hookHostOverride?.IsGameOriginalCallback != null
                ? _hookHostOverride.IsGameOriginalCallback(callback)
                : GameAudioBridge.IsGameOriginalPlaySoundCallback(callback);
        }

        private static Action<int> TryGetGameOriginalCallback()
        {
            return _hookHostOverride?.TryGetGameOriginalCallback != null
                ? _hookHostOverride.TryGetGameOriginalCallback()
                : GameAudioBridge.TryGetGameOriginalPlaySoundCallback();
        }

        private static Action<int> ResolveGameOriginalFallback()
        {
            if (_gameOriginalPlaySound != null && !IsMyWrappedCallback(_gameOriginalPlaySound))
            {
                return _gameOriginalPlaySound;
            }

            Action<int> resolved = TryGetGameOriginalCallback();
            if (resolved != null && !IsMyWrappedCallback(resolved))
            {
                _gameOriginalPlaySound = resolved;
                return resolved;
            }
            return null;
        }

        private static bool IsMyWrappedCallback(Action<int> callback)
        {
            if (callback == null) return false;
            return ReferenceEquals(callback, WrappedPlaySoundDelegate) || WrappedPlaySoundDelegate.Equals(callback);
        }

        private static bool AreSameCallback(Action<int> a, Action<int> b)
        {
            if (a == null || b == null) return false;
            if (ReferenceEquals(a, b) || a.Equals(b)) return true;
            return a.Method != null && b.Method != null && a.Method == b.Method;
        }

        private static string DescribeCallback(Action<int> callback)
        {
            if (callback?.Method == null) return "<unknown>";
            string typeName = callback.Method.DeclaringType?.FullName ?? "<global>";
            return typeName + "." + callback.Method.Name;
        }

        /// <summary>
        /// 处理声音事件逻辑。返回 true 表示已完全拦截（不调用原委托）。
        /// </summary>
        internal static bool ProcessSoundEvent(int eventConfigId, Action<int> originalInvoker)
        {
            _interceptedCount++;

            // 快速路径：若未注册任何规则且无任何事件订阅者，直接放行，避免反射与对象分配
            if (!AudioService.HasRules && _beforeSoundPlay == null && _afterSoundPlay == null && _beforeBgmPlay == null)
            {
                return false;
            }

            // 少数 BGM 播放事件会经 UI 通道派发(AudioManager.SendEvent)。这类事件不能走 PlayOneShot：
            // 既不循环，也不会在换曲/停止时收尾。改由 BGM 覆盖路径处理。
            if (GameAudioBridge.IsBgmPlayEvent(eventConfigId))
            {
                bool bgmSuppressed = false;
                try { bgmSuppressed = HandleBgmEventFromSoundCallback(eventConfigId); }
                catch (Exception ex) { SdkLog.Error("AUDIO", "BGM 事件处理异常: " + ex); }

                if (bgmSuppressed) return true;
                TriggerAfterSoundPlay(eventConfigId);
                return false;
            }

            string eventName = ResolveEventName(eventConfigId, out uint wwiseEventId);
            var args = new SoundPlayEventArgs(eventConfigId, eventName, wwiseEventId);

            // 1. 检查 AudioService 中注册的规则
            var rule = AudioService.FindMatchingRule(args);
            if (rule != null)
            {
                if (rule.RedirectConfigId > 0)
                {
                    args.RedirectConfigId = rule.RedirectConfigId;
                }
                else
                {
                    args.Cancel = true;
                    args.CustomClip = rule.ResolveClip(args);
                    args.CustomVolume = rule.Volume;
                    args.Channel = rule.Channel;
                }
            }

            // 2. 派发前置事件
            try
            {
                _beforeSoundPlay?.Invoke(null, args);
            }
            catch (Exception ex)
            {
                SdkLog.Error("AUDIO", "BeforeSoundPlay 事件订阅者抛出异常: " + ex);
            }

            // 3. 处理取消 / 替换
            if (args.Cancel)
            {
                if (args.CustomClip != null)
                {
                    _replacedCount++;
                    AudioService.PlayOneShot(args.CustomClip, args.CustomVolume, args.Channel);
                }
                else
                {
                    _mutedCount++;
                }
                return true;
            }

            // 4. 处理重定向
            if (args.RedirectConfigId.HasValue && args.RedirectConfigId.Value != eventConfigId)
            {
                originalInvoker?.Invoke(args.RedirectConfigId.Value);
                TriggerAfterSoundPlay(args.RedirectConfigId.Value);
                return true;
            }

            // 5. 允许原版播放
            TriggerAfterSoundPlay(eventConfigId, eventName);
            return false;
        }

        // =====================================================================
        // 背景音乐（BGM）监视与替换
        // =====================================================================

        /// <summary>
        /// 规则集合发生变化时调用：丢弃「已处理过哪首 BGM」的记忆，让下一次监视重新判定当前曲目。
        /// </summary>
        internal static void NotifyRulesChanged()
        {
            _bgmForceReevaluate = true;
        }

        /// <summary>
        /// BGM 监视 tick。识别当前曲目，并在「换曲 / 规则变化 / 覆盖被清除」时重新判定与应用替换。
        /// </summary>
        internal static void ProcessBgmWatch()
        {
            try
            {
                bool hasRules = AudioService.HasRules;
                bool hasSubscribers = _beforeBgmPlay != null;

                if (!hasRules && !hasSubscribers)
                {
                    // 没有人再关心 BGM：如果之前是本循环接管的，把原版音乐放回来并清掉挂起曲目。
                    _suspendedBgmOverrides.Clear();
                    if (_bgmAppliedSuppress) AudioService.ClearBgmOverride();
                    else AudioService.ClearSuspendedBgm();
                    _bgmAppliedEventConfigId = 0;
                    _bgmAppliedBankId = 0;
                    _bgmAppliedStateName = string.Empty;
                    _bgmAppliedSuppress = false;
                    _bgmAppliedMuteOnly = false;
                    _bgmAppliedClip = null;
                    _bgmMissingTicks = 0;
                    _currentBgmEventConfigId = 0;
                    _currentBgmEventName = string.Empty;
                    _currentBgmStateName = string.Empty;
                    return;
                }

                bool force = _bgmForceReevaluate;
                _bgmForceReevaluate = false;

                if (!GameAudioBridge.TryGetPlayingBgmBank(_bgmAppliedEventConfigId, out var current))
                {
                    _bgmMissingTicks++;
                    if (_bgmMissingTicks < BgmMissingTicksBeforeRelease) return;

                    if (_bgmAppliedSuppress && !_bgmAppliedMuteOnly && _bgmAppliedClip != null
                        && _bgmAppliedBankId != 0 && IsBgmBankSuspended(_bgmAppliedBankId))
                    {
                        UpsertSuspendedBgmOverride(_bgmAppliedBankId, _bgmAppliedEventConfigId, _bgmAppliedClip);
                        AudioService.SuspendBgmOverride();
                    }
                    else
                    {
                        _suspendedBgmOverrides.Clear();
                        if (_bgmAppliedSuppress) AudioService.ClearBgmOverride();
                        else AudioService.ClearSuspendedBgm();
                    }

                    _bgmAppliedEventConfigId = 0;
                    _bgmAppliedBankId = 0;
                    _bgmAppliedStateName = string.Empty;
                    _bgmAppliedSuppress = false;
                    _bgmAppliedMuteOnly = false;
                    _bgmAppliedClip = null;
                    _currentBgmEventConfigId = 0;
                    _currentBgmEventName = string.Empty;
                    _currentBgmStateName = string.Empty;
                    return;
                }

                _bgmMissingTicks = 0;
                PruneReleasedSuspendedBgmOverrides(current.BankId);

                string liveState = GetBgmStateName(current.BankId);
                bool sameTrackStateChanged = !force
                    && _bgmAppliedEventConfigId == current.PlayEventConfigId
                    && _bgmAppliedBankId == current.BankId
                    && !string.IsNullOrEmpty(liveState)
                    && !string.Equals(_bgmAppliedStateName, liveState, StringComparison.OrdinalIgnoreCase);

                bool needEvaluate = force
                    || _bgmAppliedEventConfigId != current.PlayEventConfigId
                    || (_bgmAppliedSuppress && !AudioService.IsBgmOverrideActive)
                    || sameTrackStateChanged;

                if (!needEvaluate) return;

                EvaluateAndApplyBgm(current, liveState, sameTrackStateChanged);
            }
            catch (Exception ex)
            {
                SdkLog.Error("AUDIO", "BGM 监视异常: " + ex.Message);
            }
        }

        /// <summary>
        /// 处理经音效回调派发过来的 BGM 播放事件。返回 true 表示已抑制原版音乐。
        /// </summary>
        private static bool HandleBgmEventFromSoundCallback(int eventConfigId)
        {
            if (!GameAudioBridge.TryGetBgmInfoByEventConfigId(eventConfigId, out var info))
            {
                // 配表里找不到 bank 记录时用事件自身信息兜底，至少让规则与事件订阅者能看到。
                info = new BgmBankInfo
                {
                    PlayEventConfigId = eventConfigId,
                    EventName = ResolveEventName(eventConfigId, out uint wwiseId),
                    WwiseEventId = wwiseId
                };
            }

            return EvaluateAndApplyBgm(info);
        }

        /// <summary>
        /// 按替换规则与该曲目的信息判定并应用 BGM 处理，返回是否抑制了原版音乐。
        /// </summary>
        private static bool EvaluateAndApplyBgm(BgmBankInfo info, string liveState = null, bool isSameTrackStateChange = false)
        {
            _bgmInterceptedCount++;

            string effectiveState = !string.IsNullOrEmpty(liveState)
                ? liveState
                : (info.StateName ?? string.Empty);

            var args = new BgmPlayEventArgs(
                info.PlayEventConfigId,
                info.EventName,
                info.WwiseEventId,
                info.BgmId,
                info.BankId,
                info.StateConfigId,
                effectiveState);

            // 1. 与音效共用同一套替换规则：命中后按 BGM 语义处理（循环、覆盖、随曲目切换收尾）
            var ruleArgs = new SoundPlayEventArgs(info.PlayEventConfigId, info.EventName, info.WwiseEventId);
            var rule = AudioService.FindMatchingRule(ruleArgs);
            if (rule != null)
            {
                if (rule.RedirectConfigId > 0)
                {
                    // 自定义音频不是 Wwise 事件，无法把 BGM 重定向到游戏内的另一条事件。
                    // 这里保持原版播放，而不是静音，避免玩家以为规则生效了却听不到任何音乐。
                    SdkLog.Warn("AUDIO", "BGM 事件 " + info.EventName + "(" + info.PlayEventConfigId +
                        ") 配置为重定向，但 BGM 不支持重定向，已保持原版播放。");
                }
                else
                {
                    args.Cancel = true;
                    args.CustomClip = rule.ResolveClip(ruleArgs);
                    args.CustomVolume = rule.Volume;
                    args.Loop = rule.Loop;
                }
            }

            // 2. 派发前置事件（可再次改写自定义音频、按 StateName 选曲或取消静音）
            try
            {
                _beforeBgmPlay?.Invoke(null, args);
            }
            catch (Exception ex)
            {
                SdkLog.Error("AUDIO", "BeforeBgmPlay 事件订阅者抛出异常: " + ex);
            }

            _currentBgmEventConfigId = args.EventConfigId;
            _currentBgmEventName = args.EventName;
            _currentBgmStateName = effectiveState;

            // 同一个 BGM Bank 内仅发生 Wwise State 变化（例如地图切 Phase 或大厅进商店）：
            // - 命中同一文件时保持连续播放，不重新起播；
            // - 命中不同文件时走平滑淡出 -> 换曲 -> 淡入，保留原版挂起栈不受影响。
            if (isSameTrackStateChange && _bgmAppliedSuppress && !_bgmAppliedMuteOnly && args.Cancel && args.CustomClip != null)
            {
                if (AreSameClip(_bgmAppliedClip, args.CustomClip))
                {
                    _bgmAppliedStateName = effectiveState;
                    return true;
                }

                _bgmReplacedCount++;
                bool shouldFade = _autoHookStarted != 0 || UseFadeTransitionsForTesting;
                AudioService.TransitionBgmOverride(args.CustomClip, args.Loop, args.CustomVolume, fade: shouldFade);
                _bgmAppliedClip = args.CustomClip;
                _bgmAppliedStateName = effectiveState;
                PruneReleasedSuspendedBgmOverrides(info.BankId);
                return true;
            }

            // 3. 应用（识别游戏原版 BGM 是否处于 Suspended 挂起态，决定暂停保留还是停止销毁）
            bool previousIsSuspended = _bgmAppliedSuppress
                && !_bgmAppliedMuteOnly
                && _bgmAppliedClip != null
                && _bgmAppliedBankId != 0
                && _bgmAppliedBankId != info.BankId
                && IsBgmBankSuspended(_bgmAppliedBankId);

            if (previousIsSuspended)
            {
                UpsertSuspendedBgmOverride(_bgmAppliedBankId, _bgmAppliedEventConfigId, _bgmAppliedClip);
            }

            SuspendedBgmEntry suspendedMatch = TakeSuspendedBgmOverride(info.BankId, args.EventConfigId);

            bool suppressed;
            if (args.Cancel)
            {
                if (args.CustomClip != null)
                {
                    _bgmReplacedCount++;
                    if (suspendedMatch != null && AreSameClip(suspendedMatch.Clip, args.CustomClip))
                    {
                        AudioService.ResumeOrSetBgmOverride(args.CustomClip, args.Loop, args.CustomVolume);
                    }
                    else
                    {
                        if (suspendedMatch != null)
                        {
                            AudioService.DropSuspendedBgm(suspendedMatch.Clip);
                        }
                        AudioService.SetBgmOverride(
                            args.CustomClip,
                            args.Loop,
                            args.CustomVolume,
                            suspendCurrent: previousIsSuspended);
                    }
                }
                else
                {
                    if (suspendedMatch != null)
                    {
                        AudioService.DropSuspendedBgm(suspendedMatch.Clip);
                    }
                    _bgmMutedCount++;
                    AudioService.MuteGameBgm(suspendCurrent: previousIsSuspended);
                }
                suppressed = true;
            }
            else
            {
                if (suspendedMatch != null)
                {
                    AudioService.DropSuspendedBgm(suspendedMatch.Clip);
                }

                if (previousIsSuspended)
                {
                    AudioService.SuspendBgmOverride();
                }
                else if (_bgmAppliedSuppress)
                {
                    AudioService.ClearBgmOverride();
                }
                suppressed = false;
            }

            _bgmAppliedBankId = info.BankId;
            _bgmAppliedEventConfigId = args.EventConfigId;
            _bgmAppliedStateName = effectiveState;
            _bgmAppliedSuppress = suppressed;
            _bgmAppliedMuteOnly = suppressed && args.CustomClip == null;
            _bgmAppliedClip = suppressed ? args.CustomClip : null;

            PruneReleasedSuspendedBgmOverrides(info.BankId);
            return suppressed;
        }

        private static string GetBgmStateName(int bankId)
        {
            if (bankId == 0) return string.Empty;
            if (GetBgmStateNameOverrideForTesting != null)
            {
                return GetBgmStateNameOverrideForTesting(bankId) ?? string.Empty;
            }
            return GameAudioBridge.GetPlayingBgmStateName(bankId) ?? string.Empty;
        }

        private static bool IsBgmBankSuspended(int bankId)
        {
            if (bankId == 0) return false;
            if (IsBgmBankSuspendedOverrideForTesting != null)
            {
                return IsBgmBankSuspendedOverrideForTesting(bankId);
            }
            return GameAudioBridge.IsBgmBankSuspended(bankId);
        }

        private static void UpsertSuspendedBgmOverride(int bankId, int eventConfigId, object clip)
        {
            if (bankId == 0 || clip == null) return;
            for (int i = 0; i < _suspendedBgmOverrides.Count; i++)
            {
                if (_suspendedBgmOverrides[i].BankId == bankId)
                {
                    _suspendedBgmOverrides[i].EventConfigId = eventConfigId;
                    _suspendedBgmOverrides[i].Clip = clip;
                    return;
                }
            }
            _suspendedBgmOverrides.Add(new SuspendedBgmEntry
            {
                BankId = bankId,
                EventConfigId = eventConfigId,
                Clip = clip
            });
        }

        private static SuspendedBgmEntry TakeSuspendedBgmOverride(int bankId, int eventConfigId)
        {
            for (int i = _suspendedBgmOverrides.Count - 1; i >= 0; i--)
            {
                var item = _suspendedBgmOverrides[i];
                if ((bankId != 0 && item.BankId == bankId) ||
                    (bankId == 0 && eventConfigId != 0 && item.EventConfigId == eventConfigId))
                {
                    _suspendedBgmOverrides.RemoveAt(i);
                    return item;
                }
            }
            return null;
        }

        private static void PruneReleasedSuspendedBgmOverrides(int activeBankId)
        {
            for (int i = _suspendedBgmOverrides.Count - 1; i >= 0; i--)
            {
                var item = _suspendedBgmOverrides[i];
                if (item.BankId != activeBankId && !IsBgmBankSuspended(item.BankId))
                {
                    _suspendedBgmOverrides.RemoveAt(i);
                    AudioService.DropSuspendedBgm(item.Clip);
                }
            }
        }

        private static bool AreSameClip(object a, object b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a is AudioClipHandle ha && b is AudioClipHandle hb)
            {
                if (!string.IsNullOrEmpty(ha.SourcePath) && !string.IsNullOrEmpty(hb.SourcePath))
                {
                    return string.Equals(ha.SourcePath, hb.SourcePath, StringComparison.OrdinalIgnoreCase);
                }
                return ha.RawClip != null && ReferenceEquals(ha.RawClip, hb.RawClip);
            }
            return false;
        }

        private static void TriggerAfterSoundPlay(int configId, string name = null)
        {
            try
            {
                if (name == null) name = ResolveEventName(configId, out _);
                _afterSoundPlay?.Invoke(configId, name);
            }
            catch { }
        }

        private static string ResolveEventName(int eventConfigId, out uint wwiseId)
        {
            if (GameAudioBridge.TryGetAudioEventInfo(eventConfigId, out string eventName, out wwiseId))
            {
                return eventName;
            }
            wwiseId = 0;
            return string.Empty;
        }

        /// <summary>
        /// 单元测试专用入口：在脱离真实 Stage.inst 环境下模拟声音调度。
        /// </summary>
        internal static bool DispatchSoundForTesting(int eventConfigId, Action<int> originalInvoker)
        {
            if (ProcessSoundEvent(eventConfigId, originalInvoker))
            {
                return true;
            }
            originalInvoker?.Invoke(eventConfigId);
            return false;
        }

        /// <summary>
        /// 单元测试专用入口：在不依赖游戏配表的情况下模拟一次 BGM 事件或同 bank 状态变化。
        /// </summary>
        internal static bool DispatchBgmForTesting(int eventConfigId, string eventName, uint wwiseEventId = 0, int bgmId = 0, int bankId = 0, string stateName = null)
        {
            var info = new BgmBankInfo
            {
                PlayEventConfigId = eventConfigId,
                EventName = eventName ?? string.Empty,
                WwiseEventId = wwiseEventId,
                BgmId = bgmId,
                BankId = bankId,
                StateName = stateName ?? string.Empty
            };
            bool isSameTrackStateChange = !string.IsNullOrEmpty(stateName)
                && _bgmAppliedEventConfigId == eventConfigId
                && _bgmAppliedBankId == bankId
                && !string.Equals(_bgmAppliedStateName, stateName, StringComparison.OrdinalIgnoreCase);
            return EvaluateAndApplyBgm(info, stateName, isSameTrackStateChange);
        }

        /// <summary>
        /// 单元测试重置计数与 BGM 监视状态。
        /// </summary>
        internal static void ResetStatsForTesting()
        {
            _interceptedCount = 0;
            _replacedCount = 0;
            _mutedCount = 0;
            _bgmInterceptedCount = 0;
            _bgmReplacedCount = 0;
            _bgmMutedCount = 0;
            _bgmAppliedEventConfigId = 0;
            _bgmAppliedBankId = 0;
            _bgmAppliedStateName = string.Empty;
            _bgmAppliedSuppress = false;
            _bgmAppliedMuteOnly = false;
            _bgmAppliedClip = null;
            _suspendedBgmOverrides.Clear();
            IsBgmBankSuspendedOverrideForTesting = null;
            GetBgmStateNameOverrideForTesting = null;
            UseFadeTransitionsForTesting = false;
            _bgmForceReevaluate = false;
            _bgmMissingTicks = 0;
            _currentBgmEventConfigId = 0;
            _currentBgmEventName = string.Empty;
            _currentBgmStateName = string.Empty;
        }

        internal static void SetHookHostForTesting(PlaySoundHookHost host)
        {
            _hookHostOverride = host;
        }

        internal static void ResetHookStateForTesting()
        {
            _hookHostOverride = null;
            _myWrappedPlaySound = null;
            _originalPlaySound = null;
            _gameOriginalPlaySound = null;
            _hookedStage = null;
            _externalTakeoverLogged = false;
            _cycleBreakLogged = false;
            _inOriginalPlaySoundInvoke = false;
            _soundCallbackDepth = 0;
        }
    }
}
