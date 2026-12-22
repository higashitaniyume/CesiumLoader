using System;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Audio
{
    /// <summary>
    /// 与《Astral Party》游戏特定内部类型（FairyGUI.Stage、StaticConfigure.Audio、GameSettings、AudioManager）
    /// 进行解耦互操作的适配桥梁。
    /// 
    /// 通过运行时动态查找与反射缓存，保证 SDK 在脱离游戏主程序集（如离线单元测试宿主）
    /// 运行期间不会触发 JIT TypeLoadException 或 FileNotFoundException。
    /// </summary>
    internal static class GameAudioBridge
    {
        private static bool _initialized;
        private static FieldInfo _playSoundCallbackField;
        private static PropertyInfo _stageInstProp;
        private static PropertyInfo _staticAudioProp;
        private static PropertyInfo _eventDictProp;
        private static PropertyInfo _bgmDictProp;
        private static PropertyInfo _bankDictProp;
        private static PropertyInfo _stateDictProp;
        private static MethodInfo _getMasterVol;
        private static MethodInfo _getBgmVol;
        private static MethodInfo _getSfxVol;
        private static MethodInfo _getVoiceVol;
        private static MethodInfo _setRtpcValue;
        private static MethodInfo _isBgmPlayingMethod;
        private static MethodInfo _onPlayUISoundMethod;
        private static FieldInfo _audioManagerInstField;
        private static PropertyInfo _audioManagerInstProp;
        private static PropertyInfo _audioManagerHasInstanceProp;
        private static FieldInfo _uiManagerInstField;
        private static PropertyInfo _uiManagerInstProp;
        private static PropertyInfo _uiManagerHasInstanceProp;
        private static FieldInfo _cachedSettingWindowField;
        private static PropertyInfo _windowIsShowingProp;
        private static FieldInfo _bgmModuleField;
        private static FieldInfo _bgmPlaybacksField;
        private static FieldInfo _bgmCurrentPlaybackField;
        private static FieldInfo _playbackBankIdField;
        private static PropertyInfo _playbackStateFullNameProp;
        private static FieldInfo _playbackStatusField;
        private static FieldInfo _playbackHasStartedField;
        private static FieldInfo _playbackIsReleasedField;
        private static FieldInfo _playbackReleaseRequestedField;
        private static FieldInfo _playbackEventEndedField;
        private static bool _playbackStatusEnumValuesResolved;
        private static object _playingStatusValue;
        private static object _suspendedStatusValue;
        private static Action<int> _cachedGameOriginalPlaySound;
        private static object _cachedGameOriginalAudioManager;

        // 音量缓存：GameSettings.Get*Volume 每次都会走 ES3.Load 同步读盘（安卓 /dev/fuse 高开销）。
        // 游戏内仅 UI.SettingWindow 会修改音量，因此常态使用长 TTL 缓存，仅在设置窗口打开期间缩短 TTL，
        // 设置窗口关闭瞬间立即失效一次缓存以精确落盘最新滑条值。
        private const long SteadyVolumeCacheTtlTicks = 30L * TimeSpan.TicksPerSecond;
        private const long SettingOpenVolumeCacheTtlTicks = 250L * TimeSpan.TicksPerMillisecond;
        private static readonly object _volumeCacheLock = new object();
        private static bool _wasSettingWindowShowing;
        private static bool _hasCachedMasterVol;
        private static float _cachedMasterVol = 70f;
        private static long _cachedMasterVolTicks;
        private static bool _hasCachedBgmVol;
        private static float _cachedBgmVol = 50f;
        private static long _cachedBgmVolTicks;
        private static bool _hasCachedSfxVol;
        private static float _cachedSfxVol = 80f;
        private static long _cachedSfxVolTicks;
        private static bool _hasCachedVoiceVol;
        private static float _cachedVoiceVol = 100f;
        private static long _cachedVoiceVolTicks;

        // 仅供单元测试注入，避免离线测试依赖真实游戏程序集与 ES3 磁盘 I/O
        internal static Func<float> MasterVolumeReaderForTesting;
        internal static Func<float> BgmVolumeReaderForTesting;
        internal static Func<float> SfxVolumeReaderForTesting;
        internal static Func<float> VoiceVolumeReaderForTesting;
        internal static Func<bool> IsSettingWindowOpenForTesting;
        internal static Func<long> UtcNowTicksForTesting;

        // 反射参数数组复用：消除周期性 BGM 静音压制与 IsBGMPlaying 查询的堆分配
        private static readonly object[] BgmMuteRtpcArgs = new object[] { "BGMVolume", 0f };
        [ThreadStatic] private static object[] _rtpcArgsScratch;
        [ThreadStatic] private static object[] _singleIntArgScratch;

        // 背景音乐配表(惰性解析, 只在读取成功后缓存)
        private static readonly object _bgmTableLock = new object();
        private static List<BgmBankInfo> _bgmTable;
        private static Dictionary<int, BgmBankInfo> _bgmByPlayEvent;
        private static Dictionary<int, BgmBankInfo> _bgmByBank;

        private static void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            try
            {
                Type stageType = RuntimeAssemblyService.FindType("FairyGUI.Stage");
                if (stageType != null)
                {
                    _stageInstProp = stageType.GetProperty("inst", BindingFlags.Public | BindingFlags.Static);
                    _playSoundCallbackField = stageType.GetField("playSoundCallback", BindingFlags.Public | BindingFlags.Instance);
                }

                Type staticConfigType = RuntimeAssemblyService.FindType("StaticConfigure");
                if (staticConfigType != null)
                {
                    _staticAudioProp = staticConfigType.GetProperty("Audio", BindingFlags.Public | BindingFlags.Static);
                }

                Type settingsType = RuntimeAssemblyService.FindType("Core.GameSettings");
                if (settingsType != null)
                {
                    _getMasterVol = settingsType.GetMethod("GetMasterVolume", BindingFlags.Public | BindingFlags.Static);
                    _getBgmVol = settingsType.GetMethod("GetBGMVolume", BindingFlags.Public | BindingFlags.Static);
                    _getSfxVol = settingsType.GetMethod("GetSFXVolume", BindingFlags.Public | BindingFlags.Static);
                    _getVoiceVol = settingsType.GetMethod("GetVoiceVolume", BindingFlags.Public | BindingFlags.Static);
                }

                Type audioMgrType = RuntimeAssemblyService.FindType("Core.AudioManager");
                if (audioMgrType != null)
                {
                    _setRtpcValue = audioMgrType.GetMethod("SetRTPCValue", new Type[] { typeof(string), typeof(float) });
                    _isBgmPlayingMethod = audioMgrType.GetMethod("IsBGMPlaying", new Type[] { typeof(int) });
                    _onPlayUISoundMethod = audioMgrType.GetMethod(
                        "OnPlayUISound",
                        BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance,
                        null,
                        new Type[] { typeof(int) },
                        null);

                    // AudioManager 的基类就是已经实例化好的 Tools.SimpleSingletonProvider<AudioManager>，
                    // 直接用它比 MakeGenericType 稳（HybridCLR 下泛型实例化可能不可用）。
                    Type singletonType = audioMgrType.BaseType;
                    if (singletonType == null || !singletonType.IsGenericType)
                    {
                        try
                        {
                            Type open = RuntimeAssemblyService.FindType("Tools.SimpleSingletonProvider`1");
                            singletonType = open == null ? null : MakeGenericSingleton(open, audioMgrType);
                        }
                        catch { singletonType = null; }
                    }

                    if (singletonType != null)
                    {
                        // 只拿成员句柄, 不在这里读 inst: SimpleSingletonProvider.inst 会就地 new 出实例,
                        // 而 AudioManager.InstanceInit 会把 Stage.playSoundCallback 改回游戏自己的回调。
                        _audioManagerInstField = singletonType.GetField("_inst", BindingFlags.NonPublic | BindingFlags.Static);
                        _audioManagerInstProp = singletonType.GetProperty("inst", BindingFlags.Public | BindingFlags.Static);
                        _audioManagerHasInstanceProp = singletonType.GetProperty("hasInstance", BindingFlags.Public | BindingFlags.Static);
                    }

                    _bgmModuleField = audioMgrType.GetField("_bgmModule", BindingFlags.NonPublic | BindingFlags.Instance);
                }

                Type uiMgrType = RuntimeAssemblyService.FindType("UI.UIManager");
                if (uiMgrType != null)
                {
                    _cachedSettingWindowField = uiMgrType.GetField("_cachedSettingWindow", BindingFlags.NonPublic | BindingFlags.Instance);
                    Type uiSingletonType = uiMgrType.BaseType;
                    if (uiSingletonType != null && uiSingletonType.IsGenericType)
                    {
                        _uiManagerInstField = uiSingletonType.GetField("_inst", BindingFlags.NonPublic | BindingFlags.Static);
                        _uiManagerInstProp = uiSingletonType.GetProperty("inst", BindingFlags.Public | BindingFlags.Static);
                        _uiManagerHasInstanceProp = uiSingletonType.GetProperty("hasInstance", BindingFlags.Public | BindingFlags.Static);
                    }
                }

                Type fguiWindowType = RuntimeAssemblyService.FindType("FairyGUI.Window");
                if (fguiWindowType != null)
                {
                    _windowIsShowingProp = fguiWindowType.GetProperty("isShowing", BindingFlags.Public | BindingFlags.Instance);
                }
            }
            catch { }
        }

        private static object GetUIManagerInstance()
        {
            EnsureInit();
            try
            {
                if (_uiManagerInstField != null)
                {
                    return _uiManagerInstField.GetValue(null);
                }

                if (_uiManagerHasInstanceProp != null && !(bool)_uiManagerHasInstanceProp.GetValue(null, null)) return null;
                return _uiManagerInstProp?.GetValue(null, null);
            }
            catch { return null; }
        }

        /// <summary>
        /// 检测游戏设置窗口（UI.SettingWindow）当前是否正在显示。
        /// 仅读取已有缓存字段，不会触发 UIManager 或 SettingWindow 的懒加载构造，零磁盘 I/O。
        /// </summary>
        internal static bool IsSettingWindowOpen()
        {
            if (IsSettingWindowOpenForTesting != null)
            {
                try { return IsSettingWindowOpenForTesting(); }
                catch { return false; }
            }

            EnsureInit();
            if (_cachedSettingWindowField == null || _windowIsShowingProp == null) return false;

            object uiMgr = GetUIManagerInstance();
            if (uiMgr == null) return false;

            try
            {
                object settingWin = _cachedSettingWindowField.GetValue(uiMgr);
                if (settingWin == null) return false;
                object showing = _windowIsShowingProp.GetValue(settingWin, null);
                return showing is bool isShowing && isShowing;
            }
            catch { return false; }
        }

        /// <summary>
        /// 取 AudioManager 单例。游戏尚未创建时返回 null（<b>不会</b>顺手把它构造出来）。
        /// </summary>
        private static object GetAudioManagerInstance()
        {
            EnsureInit();
            try
            {
                // 优先读私有静态字段 _inst: 它是 inst 属性真正持有的实例, 不会触发构造。
                if (_audioManagerInstField != null)
                {
                    object cached = _audioManagerInstField.GetValue(null);
                    if (cached != null) return cached;
                    return null;
                }

                if (_audioManagerHasInstanceProp != null && !(bool)_audioManagerHasInstanceProp.GetValue(null, null)) return null;
                return _audioManagerInstProp?.GetValue(null, null);
            }
            catch { return null; }
        }

        /// <summary>游戏的 AudioManager 单例是否已存在（存在才可能有 BGM 在播）。</summary>
        internal static bool IsAudioManagerReady
        {
            get { return GetAudioManagerInstance() != null; }
        }

        /// <summary>
        /// 单独一个方法承载 <c>Type.MakeGenericType</c>。
        /// 按 <see cref="CesiumLoader.SDK.Internals.UnityCall"/> 的约定，可能被裁剪的调用必须隔离：
        /// 一旦它在 HybridCLR 下不可用，失败只局限在这个方法，不会带走整个 EnsureInit。
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static Type MakeGenericSingleton(Type openGeneric, Type argument)
        {
            return openGeneric.MakeGenericType(argument);
        }

        public static object GetStageInstance()
        {
            EnsureInit();
            try { return _stageInstProp?.GetValue(null, null); }
            catch { return null; }
        }

        public static Action<int> GetStagePlaySoundCallback(object stage)
        {
            EnsureInit();
            if (stage == null || _playSoundCallbackField == null) return null;
            try { return _playSoundCallbackField.GetValue(stage) as Action<int>; }
            catch { return null; }
        }

        public static bool SetStagePlaySoundCallback(object stage, Action<int> callback)
        {
            EnsureInit();
            if (stage == null || _playSoundCallbackField == null) return false;
            try
            {
                _playSoundCallbackField.SetValue(stage, callback);
                return true;
            }
            catch { return false; }
        }

        internal static bool IsGameOriginalPlaySoundCallback(Action<int> callback)
        {
            if (callback == null) return false;
            EnsureInit();

            try
            {
                MethodInfo method = callback.Method;
                if (method == null) return false;
                if (_onPlayUISoundMethod != null && method == _onPlayUISoundMethod) return true;

                return string.Equals(method.DeclaringType?.FullName, "Core.AudioManager", StringComparison.Ordinal)
                    && string.Equals(method.Name, "OnPlayUISound", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        internal static Action<int> TryGetGameOriginalPlaySoundCallback()
        {
            EnsureInit();
            if (_onPlayUISoundMethod == null) return null;

            object audioManager = GetAudioManagerInstance();
            if (audioManager == null) return null;

            if (_cachedGameOriginalPlaySound != null && ReferenceEquals(_cachedGameOriginalAudioManager, audioManager))
            {
                return _cachedGameOriginalPlaySound;
            }

            Action<int> callback = null;
            try
            {
                callback = Delegate.CreateDelegate(typeof(Action<int>), audioManager, _onPlayUISoundMethod) as Action<int>;
            }
            catch
            {
                callback = null;
            }

            if (callback == null)
            {
                MethodInfo method = _onPlayUISoundMethod;
                object target = audioManager;
                callback = eventConfigId =>
                {
                    try { method.Invoke(target, new object[] { eventConfigId }); }
                    catch { }
                };
            }

            _cachedGameOriginalAudioManager = audioManager;
            _cachedGameOriginalPlaySound = callback;
            return callback;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Tuple<string, uint>> _eventInfoCache =
            new System.Collections.Concurrent.ConcurrentDictionary<int, Tuple<string, uint>>();

        public static bool TryGetAudioEventInfo(int configId, out string eventName, out uint wwiseEventId)
        {
            if (_eventInfoCache.TryGetValue(configId, out var cached))
            {
                eventName = cached.Item1;
                wwiseEventId = cached.Item2;
                return true;
            }

            eventName = string.Empty;
            wwiseEventId = 0;
            EnsureInit();

            try
            {
                object audioConfig = _staticAudioProp?.GetValue(null, null);
                if (audioConfig == null) return false;

                if (_eventDictProp == null)
                    _eventDictProp = audioConfig.GetType().GetProperty("EventDict");

                var dict = _eventDictProp?.GetValue(audioConfig, null) as System.Collections.IDictionary;
                if (dict != null && dict.Contains(configId))
                {
                    object eventObj = dict[configId];
                    if (eventObj != null)
                    {
                        var nameProp = eventObj.GetType().GetProperty("EventName");
                        var idProp = eventObj.GetType().GetProperty("EventID");
                        eventName = nameProp?.GetValue(eventObj, null) as string ?? string.Empty;
                        wwiseEventId = (uint)(idProp?.GetValue(eventObj, null) ?? 0u);
                        _eventInfoCache[configId] = Tuple.Create(eventName, wwiseEventId);
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        public static float GetGameMasterVolume()
        {
            EnsureInit();
            return GetCachedVolume(
                ref _hasCachedMasterVol,
                ref _cachedMasterVol,
                ref _cachedMasterVolTicks,
                _getMasterVol,
                MasterVolumeReaderForTesting,
                70f);
        }

        public static float GetGameBgmVolume()
        {
            EnsureInit();
            return GetCachedVolume(
                ref _hasCachedBgmVol,
                ref _cachedBgmVol,
                ref _cachedBgmVolTicks,
                _getBgmVol,
                BgmVolumeReaderForTesting,
                50f);
        }

        public static float GetGameSfxVolume()
        {
            EnsureInit();
            return GetCachedVolume(
                ref _hasCachedSfxVol,
                ref _cachedSfxVol,
                ref _cachedSfxVolTicks,
                _getSfxVol,
                SfxVolumeReaderForTesting,
                80f);
        }

        public static float GetGameVoiceVolume()
        {
            EnsureInit();
            return GetCachedVolume(
                ref _hasCachedVoiceVol,
                ref _cachedVoiceVol,
                ref _cachedVoiceVolTicks,
                _getVoiceVol,
                VoiceVolumeReaderForTesting,
                100f);
        }

        /// <summary>清除已缓存的游戏设置音量，促使下一次读取直接刷新。</summary>
        internal static void InvalidateVolumeCache()
        {
            lock (_volumeCacheLock)
            {
                InvalidateVolumeCacheLocked();
            }
        }

        /// <summary>单元测试专用：重置音量缓存与测试读取委托。</summary>
        internal static void ResetVolumeCacheForTesting()
        {
            lock (_volumeCacheLock)
            {
                _wasSettingWindowShowing = false;
                InvalidateVolumeCacheLocked();
                _cachedMasterVol = 70f;
                _cachedBgmVol = 50f;
                _cachedSfxVol = 80f;
                _cachedVoiceVol = 100f;
            }
            MasterVolumeReaderForTesting = null;
            BgmVolumeReaderForTesting = null;
            SfxVolumeReaderForTesting = null;
            VoiceVolumeReaderForTesting = null;
            IsSettingWindowOpenForTesting = null;
            UtcNowTicksForTesting = null;
        }

        private static void InvalidateVolumeCacheLocked()
        {
            _hasCachedMasterVol = false;
            _hasCachedBgmVol = false;
            _hasCachedSfxVol = false;
            _hasCachedVoiceVol = false;
            _cachedMasterVolTicks = 0;
            _cachedBgmVolTicks = 0;
            _cachedSfxVolTicks = 0;
            _cachedVoiceVolTicks = 0;
        }

        private static float GetCachedVolume(
            ref bool hasCached,
            ref float cachedValue,
            ref long cachedTicks,
            MethodInfo gameGetter,
            Func<float> testReader,
            float fallback)
        {
            EnsureInit();
            bool settingOpen = IsSettingWindowOpen();
            long nowTicks = UtcNowTicksForTesting != null ? UtcNowTicksForTesting() : DateTime.UtcNow.Ticks;

            lock (_volumeCacheLock)
            {
                if (!settingOpen && _wasSettingWindowShowing)
                {
                    // 设置窗口刚关闭：立即失效全部通道缓存，确保立刻同步玩家最终拖动的音量。
                    _wasSettingWindowShowing = false;
                    InvalidateVolumeCacheLocked();
                }
                else if (settingOpen)
                {
                    _wasSettingWindowShowing = true;
                }

                long ttlTicks = settingOpen ? SettingOpenVolumeCacheTtlTicks : SteadyVolumeCacheTtlTicks;
                if (hasCached && nowTicks >= cachedTicks && (nowTicks - cachedTicks) < ttlTicks)
                {
                    return cachedValue;
                }
            }

            float value = fallback;
            bool readOk = false;
            try
            {
                if (testReader != null)
                {
                    value = testReader();
                    readOk = true;
                }
                else if (gameGetter != null)
                {
                    value = (float)gameGetter.Invoke(null, null);
                    readOk = true;
                }
            }
            catch
            {
                readOk = false;
            }

            if (readOk)
            {
                lock (_volumeCacheLock)
                {
                    cachedValue = value;
                    cachedTicks = nowTicks;
                    hasCached = true;
                }
                return value;
            }

            lock (_volumeCacheLock)
            {
                return hasCached ? cachedValue : fallback;
            }
        }

        public static void SetWwiseRtpc(string rtpcName, float value)
        {
            EnsureInit();
            try
            {
                object audioManager = GetAudioManagerInstance();
                if (audioManager != null && _setRtpcValue != null)
                {
                    object[] args;
                    if (value == 0f && string.Equals(rtpcName, "BGMVolume", StringComparison.Ordinal))
                    {
                        args = BgmMuteRtpcArgs;
                    }
                    else
                    {
                        args = _rtpcArgsScratch ?? (_rtpcArgsScratch = new object[2]);
                        args[0] = rtpcName;
                        args[1] = value;
                    }
                    _setRtpcValue.Invoke(audioManager, args);
                }
            }
            catch { }
        }

        // =====================================================================
        // 背景音乐(BGM)配表与播放状态
        // =====================================================================

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            try
            {
                Type t = target.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (p != null) return p.GetValue(target, null);
                FieldInfo f = t.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                return f?.GetValue(target);
            }
            catch { return null; }
        }

        private static int ReadInt(object target, string name)
        {
            return ToIntSafe(ReadMember(target, name));
        }

        /// <summary>
        /// 读 Wwise 事件数值 ID。配表里是 `uint`(fixed32)，高位大于 int.MaxValue 的值很常见，
        /// 用 Convert.ToInt32 会溢出，必须按无符号读。
        /// </summary>
        private static uint ReadUInt(object target, string name)
        {
            object v = ReadMember(target, name);
            if (v == null) return 0u;
            try
            {
                if (v is uint u) return u;
                if (v is ulong ul) return (uint)ul;
                return Convert.ToUInt32(v);
            }
            catch { return 0u; }
        }

        /// <summary>
        /// 解析并缓存全部背景音乐银行（按 bank 去重）。
        /// 配表未就绪时返回 false，调用方应等下一轮再试（不会缓存失败结果）。
        /// </summary>
        internal static bool TryGetBgmTable(out List<BgmBankInfo> banks)
        {
            lock (_bgmTableLock)
            {
                if (_bgmTable != null)
                {
                    banks = _bgmTable;
                    return true;
                }
            }

            banks = null;
            EnsureInit();

            try
            {
                object audioConfig = _staticAudioProp?.GetValue(null, null);
                if (audioConfig == null) return false;

                if (_bgmDictProp == null) _bgmDictProp = audioConfig.GetType().GetProperty("BGMDict");
                if (_bankDictProp == null) _bankDictProp = audioConfig.GetType().GetProperty("BankDict");
                if (_stateDictProp == null) _stateDictProp = audioConfig.GetType().GetProperty("StateDict");
                if (_eventDictProp == null) _eventDictProp = audioConfig.GetType().GetProperty("EventDict");

                var bgmDict = _bgmDictProp?.GetValue(audioConfig, null) as System.Collections.IDictionary;
                var bankDict = _bankDictProp?.GetValue(audioConfig, null) as System.Collections.IDictionary;
                if (bgmDict == null || bankDict == null) return false;

                var stateDict = _stateDictProp?.GetValue(audioConfig, null) as System.Collections.IDictionary;
                var eventDict = _eventDictProp?.GetValue(audioConfig, null) as System.Collections.IDictionary;

                var list = new List<BgmBankInfo>();
                var byBank = new Dictionary<int, BgmBankInfo>();

                foreach (System.Collections.DictionaryEntry entry in bgmDict)
                {
                    object cfg = entry.Value;
                    if (cfg == null) continue;

                    int bankId = ReadInt(cfg, "BankId");
                    if (bankId == 0) continue;
                    if (byBank.ContainsKey(bankId)) continue; // 同一 bank 的状态变体只需一条

                    if (!bankDict.Contains(bankId)) continue;
                    object bank = bankDict[bankId];
                    if (bank == null) continue;

                    var info = new BgmBankInfo
                    {
                        BankId = bankId,
                        BgmId = ToIntSafe(entry.Key),
                        PlayEventConfigId = ReadInt(bank, "PlayEventId"),
                        StopEventConfigId = ReadInt(bank, "StopEventId"),
                        StateConfigId = ReadInt(cfg, "StateId")
                    };

                    if (info.StateConfigId != 0 && stateDict != null && stateDict.Contains(info.StateConfigId))
                    {
                        object state = stateDict[info.StateConfigId];
                        info.StateName = (ReadMember(state, "State") as string) ?? string.Empty;
                    }

                    if (eventDict != null && info.PlayEventConfigId != 0 && eventDict.Contains(info.PlayEventConfigId))
                    {
                        object ev = eventDict[info.PlayEventConfigId];
                        if (ev != null)
                        {
                            info.EventName = (ReadMember(ev, "EventName") as string) ?? string.Empty;
                            info.WwiseEventId = ReadUInt(ev, "EventID");
                        }
                    }

                    byBank[bankId] = info;
                    list.Add(info);
                }

                if (list.Count == 0) return false;

                var byPlayEvent = new Dictionary<int, BgmBankInfo>();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].PlayEventConfigId != 0 && !byPlayEvent.ContainsKey(list[i].PlayEventConfigId))
                        byPlayEvent[list[i].PlayEventConfigId] = list[i];
                }

                lock (_bgmTableLock)
                {
                    _bgmByPlayEvent = byPlayEvent;
                    _bgmByBank = byBank;
                    _bgmTable = list;
                }

                banks = list;
                return true;
            }
            catch { return false; }
        }

        private static int ToIntSafe(object value)
        {
            if (value == null) return 0;
            try
            {
                // 配表里的整数类型混用(int/uint/sfixed32/fixed32)，高位值直接 Convert 会溢出。
                if (value is int i) return i;
                if (value is uint u) return unchecked((int)u);
                if (value is long l) return unchecked((int)l);
                if (value is ulong ul) return unchecked((int)ul);
                return Convert.ToInt32(value);
            }
            catch { return 0; }
        }

        /// <summary>该 `Audio.Event` 配表 ID 是否为某个 BGM 银行的播放事件。</summary>
        internal static bool IsBgmPlayEvent(int eventConfigId)
        {
            return eventConfigId != 0 && TryGetBgmInfoByEventConfigId(eventConfigId, out _);
        }

        /// <summary>该 `Audio.Event` 配表 ID 是否为某个 BGM 银行的停止事件。</summary>
        internal static bool IsBgmStopEvent(int eventConfigId)
        {
            if (eventConfigId == 0) return false;
            if (!TryGetBgmTable(out var banks)) return false;
            for (int i = 0; i < banks.Count; i++)
            {
                if (banks[i].StopEventConfigId == eventConfigId) return true;
            }
            return false;
        }

        /// <summary>按 `Audio.Event` 配表 ID（播放事件）查找 BGM 记录。</summary>
        internal static bool TryGetBgmInfoByEventConfigId(int eventConfigId, out BgmBankInfo info)
        {
            info = null;
            if (eventConfigId == 0) return false;
            if (!TryGetBgmTable(out _)) return false;

            lock (_bgmTableLock)
            {
                if (_bgmByPlayEvent == null) return false;
                return _bgmByPlayEvent.TryGetValue(eventConfigId, out info);
            }
        }

        /// <summary>按 `Audio.Bank` 配表 ID 查找 BGM 记录。</summary>
        internal static bool TryGetBgmInfoByBank(int bankId, out BgmBankInfo info)
        {
            info = null;
            if (bankId == 0) return false;
            if (!TryGetBgmTable(out _)) return false;

            lock (_bgmTableLock)
            {
                if (_bgmByBank == null) return false;
                return _bgmByBank.TryGetValue(bankId, out info);
            }
        }

        /// <summary>某个 BGM 银行的曲目当前是否正在播放（游戏自己的 BGM 状态机判定）。</summary>
        internal static bool IsBgmBankPlaying(int bankId)
        {
            EnsureInit();
            if (_isBgmPlayingMethod == null) return false;

            object audioManager = GetAudioManagerInstance();
            if (audioManager == null) return false;

            try
            {
                object[] args = _singleIntArgScratch ?? (_singleIntArgScratch = new object[1]);
                args[0] = bankId;
                return (bool)_isBgmPlayingMethod.Invoke(audioManager, args);
            }
            catch { return false; }
        }

        private static void EnsurePlaybackReflection(Type playbackType)
        {
            if (playbackType == null) return;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            if (_playbackBankIdField == null) _playbackBankIdField = playbackType.GetField("BankID", flags);
            if (_playbackStateFullNameProp == null) _playbackStateFullNameProp = playbackType.GetProperty("StateFullName", flags);
            if (_playbackStatusField == null) _playbackStatusField = playbackType.GetField("Status", flags);
            if (_playbackHasStartedField == null) _playbackHasStartedField = playbackType.GetField("HasStarted", flags);
            if (_playbackIsReleasedField == null) _playbackIsReleasedField = playbackType.GetField("IsReleased", flags);
            if (_playbackReleaseRequestedField == null) _playbackReleaseRequestedField = playbackType.GetField("ReleaseRequested", flags);
            if (_playbackEventEndedField == null) _playbackEventEndedField = playbackType.GetField("EventEnded", flags);

            if (!_playbackStatusEnumValuesResolved && _playbackStatusField != null && _playbackStatusField.FieldType.IsEnum)
            {
                _playbackStatusEnumValuesResolved = true;
                try { _playingStatusValue = Enum.Parse(_playbackStatusField.FieldType, "Playing", false); } catch { }
                try { _suspendedStatusValue = Enum.Parse(_playbackStatusField.FieldType, "Suspended", false); } catch { }
            }
        }

        private static bool IsPlaybackActivePlaying(object playback)
        {
            if (playback == null) return false;
            EnsurePlaybackReflection(playback.GetType());
            if (_playbackStatusField == null || _playbackHasStartedField == null || _playbackEventEndedField == null)
            {
                return false;
            }
            if (_playbackIsReleasedField != null && (_playbackIsReleasedField.GetValue(playback) as bool? == true))
            {
                return false;
            }
            if (_playbackHasStartedField.GetValue(playback) as bool? != true)
            {
                return false;
            }
            if (_playbackEventEndedField.GetValue(playback) as bool? == true)
            {
                return false;
            }

            object status = _playbackStatusField.GetValue(playback);
            if (status == null) return false;
            if (_playingStatusValue != null) return status.Equals(_playingStatusValue);
            return string.Equals(status.ToString(), "Playing", StringComparison.Ordinal);
        }

        private static bool TryReadPlaybackBankId(object playback, out int bankId)
        {
            bankId = 0;
            if (playback == null) return false;
            EnsurePlaybackReflection(playback.GetType());
            if (_playbackBankIdField == null) return false;
            object raw = _playbackBankIdField.GetValue(playback);
            if (raw is int id && id != 0)
            {
                bankId = id;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 读取指定 BGM 银行当前激活播放态的 Wwise 状态全名（如 "BGM_Map_Phase.Phase2" / "BGM_HomeSystem.Shop"）。
        /// 游戏未创建 AudioManager、当前不在播该 bank 或状态为空时返回 null；不会提前实例化 AudioManager。
        /// </summary>
        internal static string GetPlayingBgmStateName(int bankId)
        {
            if (bankId == 0) return null;
            EnsureInit();
            if (_bgmModuleField == null) return null;

            object audioManager = GetAudioManagerInstance();
            if (audioManager == null) return null;

            try
            {
                object bgmModule = _bgmModuleField.GetValue(audioManager);
                if (bgmModule == null) return null;

                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                if (_bgmCurrentPlaybackField == null)
                {
                    _bgmCurrentPlaybackField = bgmModule.GetType().GetField("_currentPlayback", flags);
                }

                object playback = _bgmCurrentPlaybackField?.GetValue(bgmModule);
                if (playback == null) return null;

                EnsurePlaybackReflection(playback.GetType());
                if (_playbackBankIdField == null || _playbackStateFullNameProp == null) return null;
                object rawBankId = _playbackBankIdField.GetValue(playback);
                if (!(rawBankId is int currentBankId) || currentBankId != bankId) return null;

                return _playbackStateFullNameProp.GetValue(playback, null) as string;
            }
            catch { return null; }
        }

        /// <summary>
        /// 某个 BGM 银行当前是否处于游戏自身的「挂起暂停（Suspended）」态（例如进战斗时被临时压栈，战斗结束后会续播）。
        /// </summary>
        internal static bool IsBgmBankSuspended(int bankId)
        {
            if (bankId == 0) return false;
            EnsureInit();
            if (_bgmModuleField == null) return false;

            object audioManager = GetAudioManagerInstance();
            if (audioManager == null) return false;

            try
            {
                object bgmModule = _bgmModuleField.GetValue(audioManager);
                if (bgmModule == null) return false;

                if (_bgmPlaybacksField == null)
                {
                    _bgmPlaybacksField = bgmModule.GetType().GetField("_playbacks", BindingFlags.NonPublic | BindingFlags.Instance);
                }

                var dict = _bgmPlaybacksField?.GetValue(bgmModule) as System.Collections.IDictionary;
                if (dict == null || !dict.Contains(bankId)) return false;

                object playback = dict[bankId];
                if (playback == null) return false;

                EnsurePlaybackReflection(playback.GetType());

                if (_playbackIsReleasedField != null && (_playbackIsReleasedField.GetValue(playback) as bool? == true)) return false;
                if (_playbackReleaseRequestedField != null && (_playbackReleaseRequestedField.GetValue(playback) as bool? == true)) return false;
                if (_playbackEventEndedField != null && (_playbackEventEndedField.GetValue(playback) as bool? == true)) return false;

                object status = _playbackStatusField?.GetValue(playback);
                if (status == null) return false;
                if (_suspendedStatusValue != null) return status.Equals(_suspendedStatusValue);
                return string.Equals(status.ToString(), "Suspended", StringComparison.Ordinal);
            }
            catch { return false; }
        }

        /// <summary>
        /// 找出当前正在播放的 BGM。
        /// 优先直接读取 <c>BGMModule._currentPlayback</c>（O(1)、零数组分配），
        /// 避免每次轮询遍历全部 30+ 个 BGM Bank 反射调用 <c>IsBGMPlaying(bankId)</c>；
        /// 若反射字段不可用则回退为逐 bank 扫描。
        /// </summary>
        internal static bool TryGetPlayingBgmBank(int previousEventConfigId, out BgmBankInfo info)
        {
            info = null;
            if (!TryGetBgmTable(out var banks)) return false;
            object audioManager = GetAudioManagerInstance();
            if (audioManager == null) return false;

            // O(1) 快速路径：直读 BGMModule._currentPlayback 与活跃 _playbacks
            if (_bgmModuleField != null)
            {
                try
                {
                    object bgmModule = _bgmModuleField.GetValue(audioManager);
                    if (bgmModule != null)
                    {
                        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                        if (_bgmCurrentPlaybackField == null)
                        {
                            _bgmCurrentPlaybackField = bgmModule.GetType().GetField("_currentPlayback", flags);
                        }
                        if (_bgmPlaybacksField == null)
                        {
                            _bgmPlaybacksField = bgmModule.GetType().GetField("_playbacks", flags);
                        }

                        if (_bgmCurrentPlaybackField != null)
                        {
                            object currentPlayback = _bgmCurrentPlaybackField.GetValue(bgmModule);
                            if (currentPlayback != null)
                            {
                                EnsurePlaybackReflection(currentPlayback.GetType());
                                if (_playbackStatusField != null && _playbackHasStartedField != null && _playbackEventEndedField != null)
                                {
                                    if (IsPlaybackActivePlaying(currentPlayback)
                                        && TryReadPlaybackBankId(currentPlayback, out int currentBankId)
                                        && TryGetBgmInfoByBank(currentBankId, out BgmBankInfo currentInfo))
                                    {
                                        info = currentInfo;
                                        return true;
                                    }
                                }
                            }

                            var playbacks = _bgmPlaybacksField?.GetValue(bgmModule) as System.Collections.IDictionary;
                            if (playbacks != null)
                            {
                                if (playbacks.Count == 0)
                                {
                                    return false;
                                }

                                // 仅检查当前已加载的 1~2 个活跃播放对象（而非配表全部 30+ 个 Bank）
                                bool canInspectPlaybacks = true;
                                BgmBankInfo firstActive = null;
                                foreach (object pb in playbacks.Values)
                                {
                                    if (pb == null) continue;
                                    EnsurePlaybackReflection(pb.GetType());
                                    if (_playbackStatusField == null || _playbackHasStartedField == null || _playbackEventEndedField == null)
                                    {
                                        canInspectPlaybacks = false;
                                        break;
                                    }
                                    if (!IsPlaybackActivePlaying(pb)) continue;
                                    if (!TryReadPlaybackBankId(pb, out int pbBankId)) continue;
                                    if (!TryGetBgmInfoByBank(pbBankId, out BgmBankInfo pbInfo)) continue;

                                    if (pbInfo.PlayEventConfigId != previousEventConfigId)
                                    {
                                        info = pbInfo;
                                        return true;
                                    }
                                    if (firstActive == null) firstActive = pbInfo;
                                }

                                if (canInspectPlaybacks)
                                {
                                    info = firstActive;
                                    return info != null;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // 兼容回退：逐 bank 调用 AudioManager.IsBGMPlaying(bankId)
            BgmBankInfo first = null;
            for (int i = 0; i < banks.Count; i++)
            {
                if (!IsBgmBankPlaying(banks[i].BankId)) continue;

                if (banks[i].PlayEventConfigId != previousEventConfigId)
                {
                    info = banks[i];
                    return true;
                }
                if (first == null) first = banks[i];
            }

            info = first;
            return info != null;
        }
    }
}
