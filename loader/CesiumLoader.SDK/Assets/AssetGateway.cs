using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Internals;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using FairyGUI;
using Tools;
using UI;
using UnityEngine;

namespace CesiumLoader.SDK.Assets
{
    /// <summary>
    /// 统一资源拦截与替换总线（ContentPatcher 及同类模组的 SDK 网关）。
    ///
    /// <para>
    /// <b>双端统一路由：</b>
    /// - <b>移动端</b>：由安装期 IL 织入的 <c>__CesiumAssetHooks</c> 直接在 <c>TextureManager.AsyncLoad</c>、
    ///   <c>AudioManager.SendEvent</c>、<c>CriMovieManager.Load</c>/<c>SetAsset</c>、<c>CommonUIManager.RendererCardContent</c>
    ///   处转发进入本总线；
    /// - <b>Windows 端</b>：由原生核心 <c>CesiumLoader.dll</c> 通过 MinHook 拦截 <c>AkSoundEngine.PostEvent</c>、
    ///   <c>CriManaPlayerExtentionForAsset.SetAsset</c> 后调用本总线入口，并与托管侧纹理缓存及 UI 刷新协同。
    /// </para>
    /// </summary>
    public static class AssetGateway
    {
        private const string Tag = "ASSETS";

        private sealed class Subscription : IDisposable
        {
            private Action _unsubscribe;
            public Subscription(Action unsubscribe) { _unsubscribe = unsubscribe; }
            public void Dispose()
            {
                var action = Interlocked.Exchange(ref _unsubscribe, null);
                action?.Invoke();
            }
        }

        private static readonly object _gate = new object();
        private static readonly List<Func<TextureAssetContext, bool>> _textureInterceptors = new List<Func<TextureAssetContext, bool>>();
        private static readonly List<Action<TextureLoadedContext>> _texturePostProcessors = new List<Action<TextureLoadedContext>>();
        private static readonly List<Func<AudioEventContext, bool>> _audioInterceptors = new List<Func<AudioEventContext, bool>>();
        private static readonly List<Func<VideoAssetContext, bool>> _videoInterceptors = new List<Func<VideoAssetContext, bool>>();
        private static readonly List<Action<CardRenderContext>> _cardRenderInterceptors = new List<Action<CardRenderContext>>();

        private static volatile Func<TextureAssetContext, bool>[] _textureInterceptorSnapshot = new Func<TextureAssetContext, bool>[0];
        private static volatile Action<TextureLoadedContext>[] _texturePostSnapshot = new Action<TextureLoadedContext>[0];
        private static volatile Func<AudioEventContext, bool>[] _audioInterceptorSnapshot = new Func<AudioEventContext, bool>[0];
        private static volatile Func<VideoAssetContext, bool>[] _videoInterceptorSnapshot = new Func<VideoAssetContext, bool>[0];
        private static volatile Action<CardRenderContext>[] _cardRenderInterceptorSnapshot = new Action<CardRenderContext>[0];
        private static readonly Dictionary<string, int> _speedProtectedVideoRefs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static volatile HashSet<string> _speedProtectedVideoSnapshot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [ThreadStatic] private static int _audioDispatchDepth;
        [ThreadStatic] private static bool _inTextureDispatch;

        private static volatile bool _runtimeHooksAttached;
        private static volatile bool _nativeHooksActive;
        private static volatile bool _compressUnsupported;

        // 反射缓存
        private static bool _texMethodsResolved;
        private static MethodInfo _loadImageMethod;
        private static bool _loadImageHasNonReadable;
        private static FieldInfo _cachedTextureDictField;
        private static MethodInfo _loaderExternalSuccess;
        private static bool _loggedMissingLoadImage;
        private static bool _loggedMissingTextureCacheField;
        private static bool _loggedTextureCacheFieldFallback;
        private static int _createTextureFailureLogs;
        private const int MaxCreateTextureFailureLogs = 5;

        private static volatile bool _audioMapBuilt;
        private static Dictionary<uint, int> _wwiseIdToConfigId;
        private static HashSet<uint> _bgmWwiseEventIds;

        private static bool _criResolved;
        private static MethodInfo _criPlayerSetFile;
        private static Type _criSetModeType;
        private static object _criSetModeNone;
        private static Type _criControllerForGGraphType;
        private static Type _criFileControllerType;
        private static PropertyInfo _criControllerPlayerProp;
        private static PropertyInfo _criControllerMaterialProp;
        private static PropertyInfo _criControllerIsMaterialAvailableProp;
        private static FieldInfo _criMovieMaterialField;
        private static MethodInfo _criPlayerStartMethod;
        private static MethodInfo _criPlayerStopMethod;
        private static MethodInfo _criPlayerPauseMethod;
        private static MethodInfo _criPlayerSetLoopMethod;
        private static PropertyInfo _criPlayerStatusProp;
        private static MethodInfo _criControllerPlayMethod;
        private static MethodInfo _criControllerStopMethod;
        private static MethodInfo _criControllerFinalizeMethod;

        private sealed class CustomUsmBridge
        {
            public string UsmPath;
            public GameObject Host;
            public MeshRenderer Renderer;
            public Component Controller;
            public Material OwnedMaterial;
            public object CachedPlayer;
            public Material ReadyMaterial;
            public bool IsMaterialReady;
            public bool IsPaused;
            public long LastUsedUtcTicks;
        }

        private static GameObject _customUsmBridgeRoot;
        private static readonly Dictionary<string, CustomUsmBridge> _customUsmBridges = new Dictionary<string, CustomUsmBridge>(StringComparer.OrdinalIgnoreCase);

        /// <summary>是否已检测到 Windows 原生 AOT 资源钩子处于激活状态。</summary>
        public static bool IsNativeHooksActive
        {
            get { return _nativeHooksActive; }
            internal set { _nativeHooksActive = value; }
        }

        /// <summary>是否已检测到托管 IL 织入桩点（__CesiumAssetHooks）并完成绑定。</summary>
        public static bool IsIlHooksAttached
        {
            get { return _runtimeHooksAttached; }
        }

        // =====================================================================
        // 订阅注册 API
        // =====================================================================

        /// <summary>注册纹理加载前拦截器（命中并设置 Handled=true 后将跳过原版 Addressables 加载）。</summary>
        public static IDisposable AddTextureInterceptor(Func<TextureAssetContext, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate)
            {
                _textureInterceptors.Add(handler);
                _textureInterceptorSnapshot = _textureInterceptors.ToArray();
            }
            return new Subscription(() =>
            {
                lock (_gate)
                {
                    if (_textureInterceptors.Remove(handler))
                        _textureInterceptorSnapshot = _textureInterceptors.ToArray();
                }
            });
        }

        /// <summary>注册纹理加载后处理器（用于 EditImage 局部像素拼贴/修图）。</summary>
        public static IDisposable AddTexturePostProcessor(Action<TextureLoadedContext> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate)
            {
                _texturePostProcessors.Add(handler);
                _texturePostSnapshot = _texturePostProcessors.ToArray();
            }
            return new Subscription(() =>
            {
                lock (_gate)
                {
                    if (_texturePostProcessors.Remove(handler))
                        _texturePostSnapshot = _texturePostProcessors.ToArray();
                }
            });
        }

        /// <summary>注册 Wwise 音频事件拦截器（命中并设置 Handled=true 后将屏蔽原版 Wwise 播放）。</summary>
        public static IDisposable AddAudioEventInterceptor(Func<AudioEventContext, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate)
            {
                _audioInterceptors.Add(handler);
                _audioInterceptorSnapshot = _audioInterceptors.ToArray();
            }
            return new Subscription(() =>
            {
                lock (_gate)
                {
                    if (_audioInterceptors.Remove(handler))
                        _audioInterceptorSnapshot = _audioInterceptors.ToArray();
                }
            });
        }

        /// <summary>注册 CRIWARE (.usm) 视频拦截器。</summary>
        public static IDisposable AddVideoInterceptor(Func<VideoAssetContext, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate)
            {
                _videoInterceptors.Add(handler);
                _videoInterceptorSnapshot = _videoInterceptors.ToArray();
            }
            return new Subscription(() =>
            {
                lock (_gate)
                {
                    if (_videoInterceptors.Remove(handler))
                        _videoInterceptorSnapshot = _videoInterceptors.ToArray();
                }
            });
        }

        /// <summary>注册或解除对指定视频 Key 的 SpeedHack 加速与高丢帧保护（支持多次注册引用计数）。</summary>
        public static void SetVideoSpeedProtected(string videoKey, bool protect)
        {
            if (string.IsNullOrWhiteSpace(videoKey)) return;
            string key = videoKey.Trim();
            lock (_gate)
            {
                _speedProtectedVideoRefs.TryGetValue(key, out int count);
                if (protect)
                {
                    _speedProtectedVideoRefs[key] = count + 1;
                }
                else
                {
                    if (count <= 1) _speedProtectedVideoRefs.Remove(key);
                    else _speedProtectedVideoRefs[key] = count - 1;
                }
                _speedProtectedVideoSnapshot = new HashSet<string>(_speedProtectedVideoRefs.Keys, StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>查询指定视频 Key 当前是否受模组保护（应免受 SpeedHackMod 强行加速及 maxFrameDrop=Ten 丢帧）。</summary>
        public static bool IsVideoProtectedFromSpeedHack(string videoKey)
        {
            if (string.IsNullOrWhiteSpace(videoKey)) return false;
            var snap = _speedProtectedVideoSnapshot;
            return snap.Count > 0 && snap.Contains(videoKey.Trim());
        }

        internal static void ClearVideoSpeedProtectionsForTesting()
        {
            lock (_gate)
            {
                _speedProtectedVideoRefs.Clear();
                _speedProtectedVideoSnapshot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>注册卡牌渲染拦截器（用于将静态卡面切换为 .usm 视频或自定义布局）。</summary>
        public static IDisposable AddCardRenderInterceptor(Action<CardRenderContext> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate)
            {
                _cardRenderInterceptors.Add(handler);
                _cardRenderInterceptorSnapshot = _cardRenderInterceptors.ToArray();
            }
            return new Subscription(() =>
            {
                lock (_gate)
                {
                    if (_cardRenderInterceptors.Remove(handler))
                        _cardRenderInterceptorSnapshot = _cardRenderInterceptors.ToArray();
                }
            });
        }

        // =====================================================================
        // 运行时 IL 桩点绑定（__CesiumAssetHooks）
        // =====================================================================

        /// <summary>尝试查找并绑定由移动端补丁器或织入器注入的 __CesiumAssetHooks 静态委托。</summary>
        public static void EnsureRuntimeHooks()
        {
            if (_runtimeHooksAttached) return;
            lock (_gate)
            {
                if (_runtimeHooksAttached) return;
                try
                {
                    Type hooks = RuntimeAssemblyService.FindType("__CesiumAssetHooks");
                    if (hooks == null) return;

                    BindField(hooks, "OnTextureLoad", (Func<string, object, object, bool>)DispatchTextureLoad);
                    BindField(hooks, "OnTextureLoaded", (Func<string, object, object>)DispatchTextureLoaded);
                    BindField(hooks, "OnAudioSendEvent", (Func<int, object, uint, Action<int, int>, bool>)DispatchAudioSendEvent);
                    BindField(hooks, "OnVideoSetAsset", (Func<object, object, int, bool>)DispatchVideoSetAsset);
                    BindField(hooks, "OnCardRendered", (Action<object, object>)DispatchCardRendered);

                    _runtimeHooksAttached = true;
                    SdkLog.Info(Tag, "已绑定 __CesiumAssetHooks 运行时 IL 桩点");
                }
                catch (Exception ex)
                {
                    SdkLog.Debug(Tag, "绑定 __CesiumAssetHooks 时发生异常: " + ex.Message);
                }
            }
        }

        private static void BindField(Type type, string fieldName, Delegate handler)
        {
            try
            {
                var field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (field != null && field.FieldType.IsAssignableFrom(handler.GetType()))
                    field.SetValue(null, handler);
            }
            catch { }
        }

        // =====================================================================
        // 统一派发入口（供 IL 桩点与 Windows 原生 Hook 调用）
        // =====================================================================

        /// <summary>纹理加载前拦截入口（兼容强类型 Action&lt;NTexture&gt; 与通用 Action&lt;object&gt;）。</summary>
        public static bool DispatchTextureLoad(string url, object onSucceededObj, object onFailedObj)
        {
            Action<object> okWrapper = null;
            if (onSucceededObj is Action<NTexture> typedOk)
                okWrapper = obj => { if (obj is NTexture nt) typedOk(nt); };
            else if (onSucceededObj is Action<object> rawOk)
                okWrapper = rawOk;
            return DispatchTextureLoad(url, okWrapper, onFailedObj as Action);
        }

        /// <summary>纹理加载前拦截入口。</summary>
        public static bool DispatchTextureLoad(string url, Action<object> onSucceeded, Action onFailed)
        {
            if (string.IsNullOrEmpty(url) || _inTextureDispatch) return false;
            var handlers = _textureInterceptorSnapshot;
            if (handlers.Length == 0) return false;

            _inTextureDispatch = true;
            try
            {
                var ctx = new TextureAssetContext { Url = url };
                for (int i = 0; i < handlers.Length; i++)
                {
                    try
                    {
                        if (handlers[i](ctx) && ctx.Handled && ctx.ResultNTexture != null)
                        {
                            InjectTextureCache(url, ctx.ResultNTexture);
                            onSucceeded?.Invoke(ctx.ResultNTexture);
                            return true;
                        }
                    }
                    catch (Exception ex)
                    {
                        SdkLog.Error(Tag, $"纹理拦截器异常 ({url}): {ex.Message}");
                    }
                }
            }
            finally
            {
                _inTextureDispatch = false;
            }
            return false;
        }

        /// <summary>纹理加载后编辑入口（EditImage）。</summary>
        public static object DispatchTextureLoaded(string url, object nTexture)
        {
            if (string.IsNullOrEmpty(url) || nTexture == null) return nTexture;
            var handlers = _texturePostSnapshot;
            if (handlers.Length == 0) return nTexture;

            var ctx = new TextureLoadedContext { Url = url, NTexture = nTexture };
            for (int i = 0; i < handlers.Length; i++)
            {
                try { handlers[i](ctx); }
                catch (Exception ex)
                {
                    SdkLog.Error(Tag, $"纹理后处理异常 ({url}): {ex.Message}");
                }
            }
            if (ctx.Modified && ctx.NTexture != null)
            {
                InjectTextureCache(url, ctx.NTexture);
                return ctx.NTexture;
            }
            return nTexture;
        }

        /// <summary>托管侧 AudioManager.SendEvent 拦截入口。</summary>
        public static bool DispatchAudioSendEvent(int configId, object attached, uint markerType, Action<int, int> finishedCallback)
        {
            if (configId == 0 || _audioDispatchDepth > 3) return false;
            _audioDispatchDepth++;
            try
            {
                var ctx = new AudioEventContext
                {
                    ConfigId = configId,
                    Attached = attached,
                    MarkerType = markerType,
                    FinishedCallback = finishedCallback
                };

                if (InvokeAudioInterceptors(ctx))
                {
                    InvokeAudioFinishedSafe(finishedCallback, attached, configId);
                    return true;
                }

                // 转发给 AudioEvents（支持 AudioReplacementRule 等统一音频规则）
                if (TryDispatchViaAudioEvents(configId))
                {
                    InvokeAudioFinishedSafe(finishedCallback, attached, configId);
                    return true;
                }
            }
            finally
            {
                _audioDispatchDepth--;
            }
            return false;
        }

        /// <summary>Windows 原生 MinHook (AkSoundEngine.PostEvent) 回调入口。</summary>
        public static bool NativeTryInterceptWwiseEvent(uint wwiseEventId, object gameObject, uint flags, object callback, object cookie)
        {
            _nativeHooksActive = true;
            if (wwiseEventId == 0 || _audioDispatchDepth > 3) return false;

            var handlers = _audioInterceptorSnapshot;
            if (handlers.Length == 0 && !AudioService.HasRules && !AudioEvents.HasSoundListeners)
                return false;

            EnsureAudioEventMap();
            if (_bgmWwiseEventIds != null && _bgmWwiseEventIds.Contains(wwiseEventId))
            {
                // BGM 由 AudioEvents BGM 监视循环按状态机统一覆盖音量，避免打断 BGMModule 内部播放状态
                return false;
            }

            int configId = 0;
            if (_wwiseIdToConfigId != null)
                _wwiseIdToConfigId.TryGetValue(wwiseEventId, out configId);

            _audioDispatchDepth++;
            try
            {
                if (handlers.Length > 0)
                {
                    var ctx = new AudioEventContext
                    {
                        ConfigId = configId,
                        WwiseEventId = wwiseEventId,
                        Attached = gameObject,
                        MarkerType = flags
                    };

                    if (InvokeAudioInterceptors(handlers, ctx))
                    {
                        InvokeWwiseCallbackSafe(callback, cookie, gameObject);
                        return true;
                    }
                }

                if (configId != 0 && TryDispatchViaAudioEvents(configId))
                {
                    InvokeWwiseCallbackSafe(callback, cookie, gameObject);
                    return true;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Debug(Tag, $"NativeTryInterceptWwiseEvent 异常 (event={wwiseEventId}): {ex.Message}");
            }
            finally
            {
                _audioDispatchDepth--;
            }
            return false;
        }

        private static bool InvokeAudioInterceptors(AudioEventContext ctx)
        {
            return InvokeAudioInterceptors(_audioInterceptorSnapshot, ctx);
        }

        private static bool InvokeAudioInterceptors(Func<AudioEventContext, bool>[] handlers, AudioEventContext ctx)
        {
            if (handlers == null || handlers.Length == 0) return false;

            for (int i = 0; i < handlers.Length; i++)
            {
                try
                {
                    if (handlers[i](ctx) && ctx.Handled) return true;
                }
                catch (Exception ex)
                {
                    SdkLog.Error(Tag, $"音频拦截器异常 (configId={ctx.ConfigId}, wwise={ctx.WwiseEventId}): {ex.Message}");
                }
            }
            return false;
        }

        private static bool TryDispatchViaAudioEvents(int configId)
        {
            if (AudioEvents.IsInOriginalPlaySoundInvoke) return false;
            try
            {
                return AudioEvents.ProcessSoundEvent(configId, null);
            }
            catch
            {
                return false;
            }
        }

        private static void InvokeAudioFinishedSafe(Action<int, int> finishedCallback, object attached, int configId)
        {
            if (finishedCallback == null) return;
            try
            {
                int objId = 0;
                if (attached is GameObject go) objId = UnityCall.InstanceId(go);
                finishedCallback(objId, configId);
            }
            catch { }
        }

        private static void InvokeWwiseCallbackSafe(object callbackObj, object cookie, object attached)
        {
            if (!(callbackObj is Delegate del)) return;
            try
            {
                var ps = del.Method.GetParameters();
                if (ps.Length == 3)
                {
                    object akType = ps[1].ParameterType.IsEnum ? Enum.ToObject(ps[1].ParameterType, 1) : 1; // AK_EndOfEvent = 1
                    object akInfo = Activator.CreateInstance(ps[2].ParameterType);
                    if (akInfo != null && attached is GameObject go)
                    {
                        var gameObjField = ps[2].ParameterType.GetField("gameObjID");
                        if (gameObjField != null)
                        {
                            if (gameObjField.FieldType == typeof(ulong)) gameObjField.SetValue(akInfo, (ulong)(uint)UnityCall.InstanceId(go));
                            else if (gameObjField.FieldType == typeof(int)) gameObjField.SetValue(akInfo, UnityCall.InstanceId(go));
                        }
                    }
                    del.DynamicInvoke(cookie, akType, akInfo);
                }
            }
            catch { }
        }

        /// <summary>Windows 原生 MinHook (CriManaPlayerExtentionForAsset.SetAsset) 入口。</summary>
        public static bool NativeTryInterceptCriAsset(object criPlayer, object criManaUsmAsset, int setMode)
        {
            _nativeHooksActive = true;
            return DispatchVideoSetAsset(criPlayer, criManaUsmAsset, setMode);
        }

        /// <summary>CRIWARE 视频 SetAsset 统一拦截入口。</summary>
        public static bool DispatchVideoSetAsset(object criPlayer, object criManaUsmAsset, int setMode)
        {
            if (criPlayer == null || criManaUsmAsset == null) return false;
            var handlers = _videoInterceptorSnapshot;
            if (handlers.Length == 0) return false;

            string key = null;
            if (criManaUsmAsset is UnityEngine.Object uo) key = UnityCall.Name(uo);

            if (string.IsNullOrEmpty(key)) return false;

            var ctx = new VideoAssetContext
            {
                Key = key,
                CriPlayer = criPlayer,
                OriginalUsmAsset = criManaUsmAsset,
                SetMode = setMode
            };

            for (int i = 0; i < handlers.Length; i++)
            {
                try
                {
                    if (handlers[i](ctx) && ctx.Handled)
                    {
                        if (!string.IsNullOrEmpty(ctx.OverrideUsmPath))
                            return PlayCustomUsmOnPlayer(criPlayer, ctx.OverrideUsmPath, setMode);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    SdkLog.Error(Tag, $"视频拦截器异常 ({key}): {ex.Message}");
                }
            }
            return false;
        }

        /// <summary>卡牌渲染完成后的派发入口。</summary>
        public static void DispatchCardRendered(object uiComCard, object cardView)
        {
            if (uiComCard == null) return;
            var handlers = _cardRenderInterceptorSnapshot;
            if (handlers.Length == 0) return;

            var ctx = BuildCardRenderContext(uiComCard, cardView);
            for (int i = 0; i < handlers.Length; i++)
            {
                try { handlers[i](ctx); }
                catch (Exception ex)
                {
                    SdkLog.Error(Tag, $"卡牌渲染拦截异常 ({ctx.CardKey}): {ex.Message}");
                }
            }
        }

        private static CardRenderContext BuildCardRenderContext(object uiComCard, object cardView)
        {
            var ctx = new CardRenderContext { UiComCard = uiComCard, CardView = cardView };
            try
            {
                if (cardView != null)
                {
                    var t = cardView.GetType();
                    ctx.CardKey = t.GetField("Key")?.GetValue(cardView) as string;
                    ctx.CardId = Convert.ToInt32(t.GetField("CardId")?.GetValue(cardView) ?? 0);
                    ctx.AltArtCardId = Convert.ToInt32(t.GetField("AltArtCardId")?.GetValue(cardView) ?? 0);
                    ctx.IsOriginalVideo = Convert.ToBoolean(t.GetField("IsVideo")?.GetValue(cardView) ?? false);
                    ctx.CardType = Convert.ToInt32(t.GetField("CardType")?.GetValue(cardView) ?? 0);
                }
                else if (uiComCard is UICom_Card card)
                {
                    ctx.CardType = card.frontState?.selectedIndex ?? 0;
                    ctx.IsOriginalVideo = card.isVideo != null && card.isVideo.selectedIndex != 0;
                    ctx.CardKey = ctx.CardType == 2 ? card.loader_FullCard?.url : card.loader_FrontCard?.url;
                }
            }
            catch { }
            return ctx;
        }

        // =====================================================================
        // 纹理缓存操作与辅助工具
        // =====================================================================

        private static void EnsureTextureReflection()
        {
            if (_texMethodsResolved) return;
            _texMethodsResolved = true;
            try
            {
                var imgConv = RuntimeAssemblyService.FindType("UnityEngine.ImageConversion")
                    ?? RuntimeAssemblyService.FindTypeBySimpleName("ImageConversion");
                if (imgConv != null)
                {
                    _loadImageMethod = imgConv.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) })
                        ?? imgConv.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                    _loadImageHasNonReadable = _loadImageMethod != null && _loadImageMethod.GetParameters().Length == 3;
                }
                if (_loadImageMethod == null && !_loggedMissingLoadImage)
                {
                    _loggedMissingLoadImage = true;
                    SdkLog.Warn(Tag, "未解析到 UnityEngine.ImageConversion.LoadImage，自定义 2D 贴图将无法解码");
                }

                _cachedTextureDictField = FindTextureCacheField(typeof(TextureManager));
                if (_cachedTextureDictField == null)
                {
                    if (!_loggedMissingTextureCacheField)
                    {
                        _loggedMissingTextureCacheField = true;
                        SdkLog.Warn(Tag, "未找到 TextureManager 纹理缓存字典字段（热更程序集可能被外部补丁改动），将回退至 GLoader 舞台直刷");
                    }
                }
                else if (!string.Equals(_cachedTextureDictField.Name, "_cachedTextureDict", StringComparison.Ordinal)
                         && !_loggedTextureCacheFieldFallback)
                {
                    _loggedTextureCacheFieldFallback = true;
                    SdkLog.Info(Tag, $"TextureManager 缓存字段已通过类型回退绑定: {_cachedTextureDictField.Name}");
                }

                _loaderExternalSuccess = typeof(GLoader).GetMethod("onExternalLoadSuccess", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "解析纹理反射成员失败: " + ex.Message);
            }
        }

        /// <summary>在 TextureManager 类型上解析纹理缓存字典字段（优先按名 _cachedTextureDict，失败时按字段类型回退）。</summary>
        internal static FieldInfo FindTextureCacheField(Type textureManagerType)
        {
            return FindTextureCacheField(textureManagerType, typeof(Dictionary<string, NTexture>));
        }

        /// <summary>按字段名优先、字段类型回退的通用纹理缓存字典查找逻辑（便于离线单测）。</summary>
        internal static FieldInfo FindTextureCacheField(Type textureManagerType, Type expectedCacheType)
        {
            if (textureManagerType == null || expectedCacheType == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            var exact = textureManagerType.GetField("_cachedTextureDict", flags);
            if (exact != null && expectedCacheType.IsAssignableFrom(exact.FieldType))
                return exact;

            Type cursor = textureManagerType;
            int guard = 0;
            while (cursor != null && guard++ < 8)
            {
                var fields = cursor.GetFields(flags | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    var field = fields[i];
                    if (expectedCacheType.IsAssignableFrom(field.FieldType))
                        return field;
                }
                cursor = cursor.BaseType;
            }
            return null;
        }

        /// <summary>当前运行时是否已解析到可用的 2D 贴图解码器（ImageConversion.LoadImage）。</summary>
        public static bool IsTextureDecoderAvailable
        {
            get
            {
                EnsureTextureReflection();
                return _loadImageMethod != null;
            }
        }

        /// <summary>当前运行时是否已解析到 TextureManager 纹理缓存字段。</summary>
        public static bool IsTextureCacheFieldResolved
        {
            get
            {
                EnsureTextureReflection();
                return _cachedTextureDictField != null;
            }
        }

        /// <summary>获取游戏 TextureManager 内部缓存字典；不可用时输出具体原因。</summary>
        public static bool TryGetTextureCache(out Dictionary<string, NTexture> cache, out string unavailableReason)
        {
            cache = null;
            unavailableReason = null;
            EnsureTextureReflection();
            try
            {
                if (_cachedTextureDictField == null)
                {
                    unavailableReason = "TextureManager 缺少纹理缓存字典字段";
                    return false;
                }
                if (!SimpleSingletonProvider<TextureManager>.hasInstance)
                {
                    unavailableReason = "TextureManager 尚未实例化 (hasInstance=False)";
                    return false;
                }
                var inst = SimpleSingletonProvider<TextureManager>.inst;
                if (inst == null)
                {
                    unavailableReason = "TextureManager.inst 为 null";
                    return false;
                }
                cache = _cachedTextureDictField.GetValue(inst) as Dictionary<string, NTexture>;
                if (cache == null)
                {
                    unavailableReason = $"TextureManager.{_cachedTextureDictField.Name} 为 null 或类型不匹配";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                unavailableReason = "读取 TextureManager 缓存异常: " + ex.Message;
                return false;
            }
        }

        /// <summary>获取游戏 TextureManager 内部缓存字典。</summary>
        public static Dictionary<string, NTexture> GetTextureCache()
        {
            return TryGetTextureCache(out var cache, out _) ? cache : null;
        }

        /// <summary>向 TextureManager 缓存注入自定义 NTexture。</summary>
        public static bool InjectTextureCache(string url, object nTextureObj)
        {
            if (string.IsNullOrEmpty(url) || !(nTextureObj is NTexture nTex)) return false;
            var cache = GetTextureCache();
            if (cache == null) return false;
            try
            {
                if (nTex.nativeTexture != null) UnityCall.SetName(nTex.nativeTexture, url);
                nTex.destroyMethod = DestroyMethod.None;
                cache[url] = nTex;
                return true;
            }
            catch { return false; }
        }

        /// <summary>从 TextureManager 缓存读取纹理（未加载返回 false）。</summary>
        public static bool TryGetCachedTexture(string url, out NTexture nTexture)
        {
            nTexture = null;
            if (string.IsNullOrEmpty(url)) return false;
            var cache = GetTextureCache();
            if (cache == null) return false;
            return cache.TryGetValue(url, out nTexture) && nTexture != null && !nTexture.disposed;
        }

        /// <summary>使指定纹理缓存失效，并尝试刷新当前舞台上的可见 GLoader。</summary>
        public static void InvalidateTexture(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            var cache = GetTextureCache();
            cache?.Remove(url);
            RefreshVisibleLoaders(url);
        }

        /// <summary>刷新当前舞台上使用指定 URL（或全部已缓存外部贴图）的 FairyGUI GLoader。</summary>
        public static void RefreshVisibleLoaders(string urlFilter = null)
        {
            try
            {
                var root = GRoot.inst;
                if (root == null) return;
                var cache = GetTextureCache();
                bool allowReloadMissing = !string.IsNullOrEmpty(urlFilter);
                RefreshChildren(root, urlFilter, null, cache, allowReloadMissing, 0);
            }
            catch { }
        }

        /// <summary>仅刷新当前舞台上命中指定 URL 集合的 FairyGUI GLoader（避免无关 ui:// 节点被误重载）。</summary>
        public static void RefreshVisibleLoaders(HashSet<string> urlFilters, bool reloadIfUncached = false)
        {
            if (urlFilters == null || urlFilters.Count == 0) return;
            try
            {
                var root = GRoot.inst;
                if (root == null) return;
                var cache = GetTextureCache();
                RefreshChildren(root, null, urlFilters, cache, reloadIfUncached, 0);
            }
            catch { }
        }

        private static void RefreshChildren(
            GObject node,
            string urlFilter,
            HashSet<string> urlFilters,
            Dictionary<string, NTexture> cache,
            bool allowReloadMissing,
            int depth)
        {
            if (node == null || node.isDisposed || depth > 24) return;
            if (node is GLoader loader)
            {
                string url = loader.url;
                if (!string.IsNullOrEmpty(url))
                {
                    bool matched = urlFilters != null
                        ? urlFilters.Contains(url)
                        : (string.IsNullOrEmpty(urlFilter) || string.Equals(url, urlFilter, StringComparison.Ordinal));
                    if (matched)
                    {
                        NTexture cached = null;
                        bool inCache = cache != null && cache.TryGetValue(url, out cached) && cached != null && !cached.disposed;
                        if (inCache && loader.texture != cached && _loaderExternalSuccess != null)
                        {
                            loader.ClearContent();
                            cached.AddRef();
                            try { _loaderExternalSuccess.Invoke(loader, new object[] { cached }); }
                            catch { if (loader.texture != cached) cached.ReleaseRef(); }
                        }
                        else if (!inCache && allowReloadMissing && !url.StartsWith("ui://", StringComparison.OrdinalIgnoreCase))
                        {
                            string saved = url;
                            loader.url = "";
                            loader.url = saved;
                        }
                    }
                }
            }
            if (node is GComponent comp)
            {
                int count = comp.numChildren;
                for (int i = 0; i < count; i++) RefreshChildren(comp.GetChildAt(i), urlFilter, urlFilters, cache, allowReloadMissing, depth + 1);
            }
        }

        /// <summary>
        /// 直接将自定义纹理映射覆盖到当前舞台上已命中目标 URL 的可见 FairyGUI GLoader。
        /// 即使 TextureManager 缓存不可用或被第三方补丁绕过，依然能直接生效；
        /// 纹理已一致时仅做引用比对，无额外写入开销。
        /// </summary>
        public static int ApplyVisibleLoaderOverrides(IDictionary<string, NTexture> textureOverrides)
        {
            if (textureOverrides == null || textureOverrides.Count == 0) return 0;
            EnsureTextureReflection();
            try
            {
                var root = GRoot.inst;
                if (root == null) return 0;
                return ApplyOverridesRecursive(root, textureOverrides, 0);
            }
            catch
            {
                return 0;
            }
        }

        private static int ApplyOverridesRecursive(
            GObject node,
            IDictionary<string, NTexture> textureOverrides,
            int depth)
        {
            if (node == null || node.isDisposed || depth > 24) return 0;
            int applied = 0;

            if (node is GLoader loader)
            {
                string url = loader.url;
                if (!string.IsNullOrEmpty(url)
                    && !(url.Length >= 5 && (url[0] == 'u' || url[0] == 'U') && url.StartsWith("ui://", StringComparison.OrdinalIgnoreCase))
                    && textureOverrides.TryGetValue(url, out var target)
                    && target != null
                    && !target.disposed
                    && !ReferenceEquals(loader.texture, target))
                {
                    if (_loaderExternalSuccess != null)
                    {
                        loader.ClearContent();
                        target.AddRef();
                        try
                        {
                            _loaderExternalSuccess.Invoke(loader, new object[] { target });
                            if (ReferenceEquals(loader.texture, target)) applied++;
                            else target.ReleaseRef();
                        }
                        catch
                        {
                            if (!ReferenceEquals(loader.texture, target)) target.ReleaseRef();
                        }
                    }
                    else
                    {
                        try
                        {
                            loader.texture = target;
                            applied++;
                        }
                        catch { }
                    }
                }
            }

            if (node is GComponent comp)
            {
                int count = comp.numChildren;
                for (int i = 0; i < count; i++)
                    applied += ApplyOverridesRecursive(comp.GetChildAt(i), textureOverrides, depth + 1);
            }

            return applied;
        }

        /// <summary>从图片字节流创建 NTexture（默认 DestroyMethod.None）。</summary>
        public static NTexture CreateNTexture(byte[] imageBytes, string assetKey, bool readable = false)
        {
            return CreateNTexture(imageBytes, assetKey, readable, compress: false);
        }

        /// <summary>
        /// 从图片字节流创建 NTexture（默认 DestroyMethod.None）。
        /// 当 <paramref name="compress"/> 为 true 且处于桌面端、非可读、尺寸为 4 的倍数时，
        /// 自动执行 DXT5 块压缩并释放 CPU 像素副本（显存占用降至 RGBA32 的 1/4）。
        /// </summary>
        public static NTexture CreateNTexture(byte[] imageBytes, string assetKey, bool readable, bool compress)
        {
            if (imageBytes == null || imageBytes.Length == 0) return null;
            bool hasPngDim = TryReadPngDimensions(imageBytes, out int pngW, out int pngH);
            if (hasPngDim)
            {
                int maxTex = GetMaxTextureSizeSafe();
                if (pngW <= 0 || pngH <= 0 || pngW > maxTex || pngH > maxTex)
                {
                    SdkLog.Warn("ASSETS", $"贴图尺寸超出 GPU 上限，已跳过: {assetKey} ({pngW}x{pngH}, 上限 {maxTex})");
                    return null;
                }
            }
            EnsureTextureReflection();
            if (_loadImageMethod == null) return null;

            bool wantCompress = compress
                && !readable
                && !_compressUnsupported
                && !MobilePlatform.IsMobile
                && (!hasPngDim || (pngW >= 4 && pngH >= 4 && (pngW & 3) == 0 && (pngH & 3) == 0));

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                bool markNonReadableOnLoad = !readable && !wantCompress;
                object[] args = _loadImageHasNonReadable
                    ? new object[] { tex, imageBytes, markNonReadableOnLoad }
                    : new object[] { tex, imageBytes };
                bool ok = (bool)_loadImageMethod.Invoke(null, args);
                if (!ok)
                {
                    LogCreateTextureFailure(assetKey, $"ImageConversion.LoadImage 返回 false (bytes={imageBytes.Length}, header={FormatHeaderHex(imageBytes)})");
                    UnityCall.DestroyObject(tex);
                    return null;
                }
                if (wantCompress)
                {
                    TryCompressAndFinalize(tex);
                }
                UnityCall.SetName(tex, assetKey ?? string.Empty);
                var nTex = new NTexture(tex);
                nTex.destroyMethod = DestroyMethod.None;
                return nTex;
            }
            catch (Exception ex)
            {
                Exception inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                LogCreateTextureFailure(assetKey, $"{inner.GetType().Name}: {inner.Message}");
                UnityCall.DestroyObject(tex);
                return null;
            }
        }

        private static void LogCreateTextureFailure(string assetKey, string detail)
        {
            int count = Interlocked.Increment(ref _createTextureFailureLogs);
            if (count <= MaxCreateTextureFailureLogs)
            {
                SdkLog.Warn(Tag, $"解码自定义贴图失败 ({assetKey}): {detail}");
            }
            else if (count == MaxCreateTextureFailureLogs + 1)
            {
                SdkLog.Warn(Tag, "解码自定义贴图失败次数较多，后续同类错误已折叠");
            }
        }

        private static string FormatHeaderHex(byte[] data)
        {
            if (data == null || data.Length == 0) return "(empty)";
            int n = Math.Min(8, data.Length);
            char[] hex = new char[n * 2];
            const string digits = "0123456789ABCDEF";
            for (int i = 0; i < n; i++)
            {
                byte b = data[i];
                hex[i * 2] = digits[b >> 4];
                hex[i * 2 + 1] = digits[b & 0xF];
            }
            return new string(hex);
        }

        private static void TryCompressAndFinalize(Texture2D tex)
        {
            try
            {
                int w = ReadTextureWidthRaw(tex);
                int h = ReadTextureHeightRaw(tex);
                if (!_compressUnsupported && w >= 4 && h >= 4 && (w & 3) == 0 && (h & 3) == 0)
                {
                    try
                    {
                        CompressTextureRaw(tex);
                    }
                    catch (MissingMethodException)
                    {
                        _compressUnsupported = true;
                    }
                    catch { }
                }
                ApplyNonReadableRaw(tex);
            }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReadTextureWidthRaw(Texture2D tex) => tex.width;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReadTextureHeightRaw(Texture2D tex) => tex.height;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CompressTextureRaw(Texture2D tex) => tex.Compress(false);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyNonReadableRaw(Texture2D tex) => tex.Apply(false, true);

        private static bool TryReadPngDimensions(byte[] data, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (data == null || data.Length < 24) return false;
            // PNG signature + IHDR chunk
            if (data[0] != 0x89 || data[1] != 0x50 || data[2] != 0x4E || data[3] != 0x47
                || data[4] != 0x0D || data[5] != 0x0A || data[6] != 0x1A || data[7] != 0x0A)
                return false;
            width = (data[16] << 24) | (data[17] << 16) | (data[18] << 8) | data[19];
            height = (data[20] << 24) | (data[21] << 16) | (data[22] << 8) | data[23];
            return true;
        }

        private static int GetMaxTextureSizeSafe()
        {
            try
            {
                int limit = ReadSystemMaxTextureSize();
                return limit > 0 ? limit : 16384;
            }
            catch
            {
                return 16384;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReadSystemMaxTextureSize() => SystemInfo.maxTextureSize;

        /// <summary>
        /// 把叠加纹理合成到基础纹理上（供 EditImage 使用；自动兼容 isReadable=false 的原版 Addressables 纹理）。
        /// </summary>
        public static Texture2D CompositeTexture(Texture baseTexture, Texture2D overlay, ImagePatchRect? targetRect, ImagePatchMode mode, string resultName)
        {
            if (baseTexture == null || overlay == null) return null;
            int w = baseTexture.width;
            int h = baseTexture.height;
            if (w <= 0 || h <= 0) return null;

            Texture2D readableBase = EnsureReadableTexture2D(baseTexture);
            if (readableBase == null) return null;

            bool createdTempBase = !ReferenceEquals(readableBase, baseTexture);
            try
            {
                Color32[] basePixels = readableBase.GetPixels32();
                Texture2D readableOverlay = EnsureReadableTexture2D(overlay);
                bool createdTempOverlay = readableOverlay != null && !ReferenceEquals(readableOverlay, overlay);
                if (readableOverlay == null) return null;
                try
                {
                    Color32[] srcPixels = readableOverlay.GetPixels32();
                    int sw = readableOverlay.width;
                    int sh = readableOverlay.height;

                    var rect = targetRect ?? new ImagePatchRect(0, 0, w, h);
                    int rx = rect.X;
                    int ry = rect.Y;
                    int rw = rect.Width > 0 ? rect.Width : sw;
                    int rh = rect.Height > 0 ? rect.Height : sh;

                    for (int dy = 0; dy < rh; dy++)
                    {
                        int targetTopY = ry + dy;
                        if (targetTopY < 0 || targetTopY >= h) continue;
                        // Unity Texture2D 像素数组原点在左下角，而编辑器/配置坐标约定原点在左上角
                        int dstUnityY = h - 1 - targetTopY;
                        int srcTopY = (int)((long)dy * sh / rh);
                        int srcUnityY = sh - 1 - Math.Min(sh - 1, Math.Max(0, srcTopY));

                        for (int dx = 0; dx < rw; dx++)
                        {
                            int dstX = rx + dx;
                            if (dstX < 0 || dstX >= w) continue;
                            int srcX = (int)((long)dx * sw / rw);
                            srcX = Math.Min(sw - 1, Math.Max(0, srcX));

                            Color32 src = srcPixels[srcUnityY * sw + srcX];
                            int dstIdx = dstUnityY * w + dstX;
                            if (mode == ImagePatchMode.Replace)
                            {
                                basePixels[dstIdx] = src;
                            }
                            else
                            {
                                if (src.a == 0) continue;
                                if (src.a == 255)
                                {
                                    basePixels[dstIdx] = src;
                                }
                                else
                                {
                                    Color32 dst = basePixels[dstIdx];
                                    float sa = src.a / 255f;
                                    float inv = 1f - sa;
                                    basePixels[dstIdx] = new Color32(
                                        (byte)Math.Min(255, (int)(src.r * sa + dst.r * inv)),
                                        (byte)Math.Min(255, (int)(src.g * sa + dst.g * inv)),
                                        (byte)Math.Min(255, (int)(src.b * sa + dst.b * inv)),
                                        (byte)Math.Min(255, Math.Max(dst.a, src.a + (int)(dst.a * inv))));
                                }
                            }
                        }
                    }

                    var output = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    UnityCall.SetName(output, resultName ?? UnityCall.Name(baseTexture) ?? string.Empty);
                    output.SetPixels32(basePixels);
                    output.Apply(false, false);
                    return output;
                }
                finally
                {
                    if (createdTempOverlay) UnityCall.DestroyObject(readableOverlay);
                }
            }
            catch (Exception ex)
            {
                SdkLog.Error(Tag, "合成纹理失败: " + ex.Message);
                return null;
            }
            finally
            {
                if (createdTempBase) UnityCall.DestroyObject(readableBase);
            }
        }

        private static Texture2D EnsureReadableTexture2D(Texture tex)
        {
            if (tex is Texture2D t2d)
            {
                try { if (t2d.isReadable) return t2d; }
                catch { }
            }

            RenderTexture prev = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                copy.Apply(false, false);
                return copy;
            }
            catch
            {
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        // =====================================================================
        // Wwise 映射与 CRIWARE 视频控制
        // =====================================================================

        /// <summary>计算 Wwise 标准事件名哈希（FNV-1 32-bit，小写 ASCII）。</summary>
        public static uint ComputeWwiseEventHash(string eventName)
        {
            if (string.IsNullOrEmpty(eventName)) return 0u;
            uint h = 2166136261u;
            for (int i = 0; i < eventName.Length; i++)
            {
                char ch = eventName[i];
                if (ch >= 'A' && ch <= 'Z') ch = (char)(ch - 'A' + 'a');
                h = unchecked(h * 16777619u) ^ (byte)(ch & 0xFF);
            }
            return h;
        }

        internal static void ResetAudioEventMapForTesting()
        {
            _audioMapBuilt = false;
            _wwiseIdToConfigId = null;
            _bgmWwiseEventIds = null;
        }

        internal static bool LoadAudioEventMapFromConfig(object audioCfg)
        {
            if (!TryBuildAudioEventMap(audioCfg, out var map, out var bgmSet))
                return false;
            _wwiseIdToConfigId = map;
            _bgmWwiseEventIds = bgmSet;
            _audioMapBuilt = true;
            return true;
        }

        private static void EnsureAudioEventMap()
        {
            if (_audioMapBuilt) return;
            lock (_gate)
            {
                if (_audioMapBuilt) return;
                try
                {
                    var staticCfg = RuntimeAssemblyService.FindType("StaticConfigure");
                    var audioProp = staticCfg?.GetProperty("Audio", BindingFlags.Public | BindingFlags.Static);
                    var audioCfg = audioProp?.GetValue(null, null);
                    if (audioCfg == null) return;
                    LoadAudioEventMapFromConfig(audioCfg);
                }
                catch { }
            }
        }

        internal static bool TryBuildAudioEventMap(object audioCfg, out Dictionary<uint, int> wwiseToConfig, out HashSet<uint> bgmEvents)
        {
            wwiseToConfig = null;
            bgmEvents = null;
            if (audioCfg == null) return false;

            try
            {
                var cfgType = audioCfg.GetType();
                var eventDict = cfgType.GetProperty("EventDict")?.GetValue(audioCfg, null) as IDictionary;
                if (eventDict == null || eventDict.Count == 0) return false;

                var map = new Dictionary<uint, int>(eventDict.Count);
                foreach (DictionaryEntry de in eventDict)
                {
                    int cfgId = ToIntSafe(de.Key);
                    var item = de.Value;
                    if (item == null) continue;
                    uint eid = ReadUIntProperty(item, "EventID");
                    if (eid != 0 && !map.ContainsKey(eid)) map[eid] = cfgId;
                }

                var bgmSet = new HashSet<uint>();
                // 游戏的 AudioConfigure 中 BGM 播放/停止事件配置在 BankDict (AudioBankConfigure.PlayEventId / StopEventId)
                var bankDict = cfgType.GetProperty("BankDict")?.GetValue(audioCfg, null) as IDictionary;
                if (bankDict != null)
                {
                    foreach (DictionaryEntry de in bankDict)
                    {
                        var item = de.Value;
                        if (item == null) continue;
                        AddBgmEventFromConfig(item, "PlayEventId", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "StopEventId", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "PlayEventID", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "StopEventID", bgmSet, eventDict);
                    }
                }

                // 兼容历史/自定义结构直接在 BGMDict/BgmDict 上挂 PlayEventId 的情形
                var bgmDict = (cfgType.GetProperty("BGMDict") ?? cfgType.GetProperty("BgmDict"))?.GetValue(audioCfg, null) as IDictionary;
                if (bgmDict != null)
                {
                    foreach (DictionaryEntry de in bgmDict)
                    {
                        var item = de.Value;
                        if (item == null) continue;
                        AddBgmEventFromConfig(item, "PlayEventId", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "StopEventId", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "PlayEventID", bgmSet, eventDict);
                        AddBgmEventFromConfig(item, "StopEventID", bgmSet, eventDict);
                    }
                }

                wwiseToConfig = map;
                bgmEvents = bgmSet;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void AddBgmEventFromConfig(object item, string propName, HashSet<uint> target, IDictionary eventDict)
        {
            try
            {
                var val = item.GetType().GetProperty(propName)?.GetValue(item, null);
                if (val == null) return;
                int cfgId = ToIntSafe(val);
                if (cfgId != 0 && eventDict.Contains(cfgId))
                {
                    var ev = eventDict[cfgId];
                    uint eid = ReadUIntProperty(ev, "EventID");
                    if (eid != 0) target.Add(eid);
                }
            }
            catch { }
        }

        private static int ToIntSafe(object value)
        {
            if (value == null) return 0;
            try
            {
                if (value is int i) return i;
                if (value is uint u) return unchecked((int)u);
                if (value is long l) return unchecked((int)l);
                if (value is ulong ul) return unchecked((int)ul);
                return Convert.ToInt32(value);
            }
            catch { return 0; }
        }

        private static uint ReadUIntProperty(object item, string propName)
        {
            if (item == null) return 0u;
            try
            {
                var val = item.GetType().GetProperty(propName)?.GetValue(item, null);
                if (val == null) return 0u;
                if (val is uint u) return u;
                if (val is int i) return unchecked((uint)i);
                if (val is ulong ul) return unchecked((uint)ul);
                if (val is long l) return unchecked((uint)l);
                return Convert.ToUInt32(val);
            }
            catch { return 0u; }
        }

        private static void EnsureCriReflection()
        {
            if (_criResolved) return;
            _criResolved = true;
            try
            {
                Type playerType = RuntimeAssemblyService.FindType("CriWare.CriMana.Player");
                if (playerType != null)
                {
                    _criPlayerStatusProp = playerType.GetProperty("status");
                    _criPlayerStartMethod = playerType.GetMethod("Start", Type.EmptyTypes);
                    _criPlayerStopMethod = playerType.GetMethod("Stop", Type.EmptyTypes);
                    _criPlayerPauseMethod = playerType.GetMethod("Pause", new[] { typeof(bool) });
                    _criPlayerSetLoopMethod = playerType.GetMethod("Loop", new[] { typeof(bool) });
                    foreach (var m in playerType.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (m.Name != "SetFile") continue;
                        var ps = m.GetParameters();
                        if (ps.Length == 3 && ps[1].ParameterType == typeof(string))
                        {
                            _criPlayerSetFile = m;
                            _criSetModeType = ps[2].ParameterType;
                            _criSetModeNone = Enum.ToObject(_criSetModeType, 0);
                            break;
                        }
                    }
                }
                _criControllerForGGraphType = typeof(CriManaMovieControllerForGGraph);
                _criFileControllerType = RuntimeAssemblyService.FindType("CriWare.CriManaMovieController");
                Type matBase = RuntimeAssemblyService.FindType("CriWare.CriManaMovieMaterialBase");
                Type ctrlBase = _criFileControllerType ?? matBase;
                _criControllerPlayerProp = ctrlBase?.GetProperty("player", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("player");
                _criControllerMaterialProp = ctrlBase?.GetProperty("material", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("material");
                _criControllerIsMaterialAvailableProp = ctrlBase?.GetProperty("isMaterialAvailable", BindingFlags.Public | BindingFlags.Instance | BindingFlags.FlattenHierarchy)
                    ?? matBase?.GetProperty("isMaterialAvailable");
                _criControllerPlayMethod = ctrlBase?.GetMethod("Play", Type.EmptyTypes)
                    ?? matBase?.GetMethod("Play", Type.EmptyTypes);
                _criControllerStopMethod = ctrlBase?.GetMethod("Stop", Type.EmptyTypes)
                    ?? matBase?.GetMethod("Stop", Type.EmptyTypes);
                _criControllerFinalizeMethod = ctrlBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes)
                    ?? matBase?.GetMethod("PlayerManualFinalize", Type.EmptyTypes);
                _criMovieMaterialField = typeof(CriMovieManager).GetField("CriMaterial", BindingFlags.Public | BindingFlags.Static);
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "解析 CRIWARE 反射成员失败: " + ex.Message);
            }
        }

        private static bool SetMemberValue(object instance, string name, object value)
        {
            if (instance == null) return false;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            for (Type t = instance.GetType(); t != null; t = t.BaseType)
            {
                var prop = t.GetProperty(name, flags | BindingFlags.DeclaredOnly);
                if (prop != null && prop.CanWrite)
                {
                    object converted = ConvertMemberValue(prop.PropertyType, value);
                    prop.SetValue(instance, converted, null);
                    return true;
                }
                var field = t.GetField(name, flags | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    object converted = ConvertMemberValue(field.FieldType, value);
                    field.SetValue(instance, converted);
                    return true;
                }
            }
            return false;
        }

        private static object ConvertMemberValue(Type targetType, object value)
        {
            if (value == null) return null;
            if (targetType.IsInstanceOfType(value)) return value;
            if (targetType.IsEnum) return Enum.ToObject(targetType, value);
            return value;
        }

        /// <summary>让游戏 CRIWARE Player 直接加载磁盘上的 .usm 文件。</summary>
        public static bool PlayCustomUsmOnPlayer(object criPlayer, string usmPath, int setMode = 0)
        {
            if (criPlayer == null || string.IsNullOrEmpty(usmPath)) return false;
            EnsureCriReflection();
            if (_criPlayerSetFile == null) return false;
            try
            {
                object modeArg = _criSetModeType != null ? Enum.ToObject(_criSetModeType, setMode) : _criSetModeNone;
                object res = _criPlayerSetFile.Invoke(criPlayer, new object[] { null, usmPath, modeArg });
                return res is bool b ? b : true;
            }
            catch (Exception ex)
            {
                SdkLog.Error(Tag, $"Player.SetFile 失败 ({usmPath}): {ex.Message}");
                return false;
            }
        }

        /// <summary>预热并常驻指定本地 .usm 文件的共享解码 Bridge，避免首次展示卡面时出现等待延迟。</summary>
        public static void PrewarmCustomUsm(string usmPath)
        {
            if (string.IsNullOrEmpty(usmPath)) return;
            EnsureCriReflection();
            if (_criFileControllerType == null) return;
            try { GetOrCreateCustomUsmBridge(usmPath); } catch { }
        }

        /// <summary>释放所有由 ContentPatcher 创建的常驻自定义 .usm 解码 Bridge。</summary>
        public static void ReleaseAllCustomUsmBridges()
        {
            foreach (var kv in _customUsmBridges)
            {
                var b = kv.Value;
                if (b == null) continue;
                try
                {
                    if (b.Controller != null)
                        _criControllerFinalizeMethod?.Invoke(b.Controller, null);
                }
                catch { }
                if (b.OwnedMaterial != null)
                    UnityCall.DestroyObject(b.OwnedMaterial);
                if (b.Host != null)
                    UnityCall.DestroyObject(b.Host);
            }
            _customUsmBridges.Clear();
        }

        private static CustomUsmBridge GetOrCreateCustomUsmBridge(string usmPath)
        {
            if (_customUsmBridges.TryGetValue(usmPath, out var existing))
            {
                if (existing != null && existing.Host != null && existing.Controller != null && existing.Renderer != null)
                    return existing;
                _customUsmBridges.Remove(usmPath);
            }

            if (_customUsmBridgeRoot == null)
            {
                _customUsmBridgeRoot = new GameObject("CesiumCustomUsmBridgeRoot");
                UnityEngine.Object.DontDestroyOnLoad(_customUsmBridgeRoot);
            }

            var host = new GameObject("CesiumUsm_" + System.IO.Path.GetFileNameWithoutExtension(usmPath));
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.transform.SetParent(_customUsmBridgeRoot.transform, false);

            var renderer = host.AddComponent<MeshRenderer>();
            renderer.enabled = false;

            var controller = host.AddComponent(_criFileControllerType);
            if (controller == null)
            {
                UnityEngine.Object.Destroy(host);
                return null;
            }

            var criMat = _criMovieMaterialField?.GetValue(null) as Material;
            Material ctrlMat = criMat != null ? new Material(criMat) : null;
            if (ctrlMat != null)
            {
                _criControllerMaterialProp?.SetValue(controller, ctrlMat, null);
                renderer.sharedMaterial = ctrlMat;
            }

            SetMemberValue(controller, "target", renderer);
            SetMemberValue(controller, "useOriginalMaterial", false);
            SetMemberValue(controller, "uiRenderMode", true);
            SetMemberValue(controller, "playOnStart", true);
            SetMemberValue(controller, "loop", true);
            SetMemberValue(controller, "renderMode", 0); // RenderMode.Always
            SetMemberValue(controller, "maxFrameDrop", 2); // MaxFrameDrop.Two
            SetMemberValue(controller, "moviePath", usmPath);

            var bridge = new CustomUsmBridge
            {
                UsmPath = usmPath,
                Host = host,
                Renderer = renderer,
                Controller = controller,
                OwnedMaterial = ctrlMat,
                LastUsedUtcTicks = DateTime.UtcNow.Ticks
            };
            _customUsmBridges[usmPath] = bridge;
            SdkLog.Info(Tag, $"已创建常驻 USM 解码桥: {usmPath}");
            return bridge;
        }

        private static readonly object[] BoxedTrue = { true };
        private static readonly object[] BoxedFalse = { false };

        private static void SetBridgePaused(CustomUsmBridge bridge, bool pause)
        {
            if (bridge == null || bridge.Controller == null || bridge.IsPaused == pause) return;
            if (_criPlayerPauseMethod == null) return;
            try
            {
                if (bridge.CachedPlayer == null)
                    bridge.CachedPlayer = _criControllerPlayerProp?.GetValue(bridge.Controller, null);
                if (bridge.CachedPlayer == null) return;
                _criPlayerPauseMethod.Invoke(bridge.CachedPlayer, pause ? BoxedTrue : BoxedFalse);
                bridge.IsPaused = pause;
            }
            catch { }
        }

        /// <summary>暂停超过指定空闲时长且未在屏幕上显示的常驻 USM 解码桥，避免后台空转解码浪费 CPU/GPU。</summary>
        public static void PauseIdleCustomUsmBridges(HashSet<string> activePaths, int idleMs = 1500)
        {
            if (_customUsmBridges.Count == 0 || _criPlayerPauseMethod == null) return;
            long now = DateTime.UtcNow.Ticks;
            long threshold = TimeSpan.TicksPerMillisecond * Math.Max(200, idleMs);
            foreach (var kv in _customUsmBridges)
            {
                var bridge = kv.Value;
                if (bridge == null || bridge.Controller == null) continue;
                bool active = activePaths != null && activePaths.Contains(kv.Key);
                if (active)
                {
                    bridge.LastUsedUtcTicks = now;
                    if (bridge.IsPaused) SetBridgePaused(bridge, false);
                }
                else if (bridge.IsMaterialReady && !bridge.IsPaused && (now - bridge.LastUsedUtcTicks) >= threshold)
                {
                    SetBridgePaused(bridge, true);
                }
            }
        }

        private static Material GetReadyBridgeMaterial(CustomUsmBridge bridge)
        {
            if (bridge == null || bridge.Controller == null) return null;
            if (bridge.IsMaterialReady && bridge.ReadyMaterial != null)
                return bridge.ReadyMaterial;
            if (_criControllerIsMaterialAvailableProp != null)
            {
                object avail = _criControllerIsMaterialAvailableProp.GetValue(bridge.Controller, null);
                if (avail is bool b && !b) return null;
            }
            var mat = _criControllerMaterialProp?.GetValue(bridge.Controller, null) as Material
                ?? bridge.Renderer?.sharedMaterial;
            if (mat != null)
            {
                bridge.IsMaterialReady = true;
                bridge.ReadyMaterial = mat;
            }
            return mat;
        }

        /// <summary>在卡牌控件 UICom_Card 的视频槽位上直接播放本地 .usm 文件（常驻共享解码桥，移动/复用零黑屏零闪回）。</summary>
        public static bool ApplyCustomUsmToCard(object uiComCardObj, string usmPath, bool fullCard, string trackingKey)
        {
            if (!(uiComCardObj is UICom_Card card) || string.IsNullOrEmpty(usmPath)) return false;
            EnsureCriReflection();
            if (_criFileControllerType == null)
            {
                SdkLog.Warn(Tag, "ApplyCustomUsmToCard: 未找到 CriWare.CriManaMovieController 类型");
                return false;
            }

            try
            {
                GGraph targetGraph = fullCard ? card.video_FullCard : card.video_FrontCard;
                if (targetGraph == null || targetGraph.shape == null || targetGraph.shape.graphics == null) return false;
                var renderer = targetGraph.shape.graphics.meshRenderer;
                if (renderer == null) return false;

                var bridge = GetOrCreateCustomUsmBridge(usmPath);
                if (bridge == null) return false;

                bridge.LastUsedUtcTicks = DateTime.UtcNow.Ticks;
                if (bridge.IsPaused) SetBridgePaused(bridge, false);

                // 解码桥首帧尚未就绪前保持原卡面显示，避免出现任何黑屏闪烁
                var bridgeMat = GetReadyBridgeMaterial(bridge);
                if (bridgeMat == null) return false;

                var cardMat = targetGraph.shape.graphics.material;
                bool needNewMat = cardMat == null
                    || !string.Equals(targetGraph.VideoKey, trackingKey, StringComparison.Ordinal)
                    || cardMat.shader != bridgeMat.shader;

                bool stateChanged = needNewMat || !targetGraph.visible || !renderer.enabled;
                if (fullCard)
                {
                    if (card.frontState != null && card.frontState.selectedIndex != 2)
                    {
                        if (card.loader_CardFrame != null && string.IsNullOrEmpty(card.loader_CardFront?.url))
                            EnsureGearDisplayIncludesPage(card.loader_CardFrame.GetGear(0) as FairyGUI.GearDisplay, "2");
                        card.frontState.selectedIndex = 2;
                        stateChanged = true;
                    }
                    else if (needNewMat && card.loader_CardFrame != null && string.IsNullOrEmpty(card.loader_CardFront?.url))
                    {
                        EnsureGearDisplayIncludesPage(card.loader_CardFrame.GetGear(0) as FairyGUI.GearDisplay, "2");
                    }
                }
                else
                {
                    if (needNewMat)
                        EnsureGearDisplay2IncludesPage(targetGraph.GetGear(8) as FairyGUI.GearDisplay2, "0");
                    if (card.frontState != null && card.frontState.selectedIndex != 0)
                    {
                        card.frontState.selectedIndex = 0;
                        stateChanged = true;
                    }
                    if (stateChanged)
                        targetGraph.HandleControllerChanged(card.frontState);
                }

                if (card.isVideo != null && card.isVideo.selectedIndex != 1)
                {
                    card.isVideo.selectedIndex = 1;
                    stateChanged = true;
                }
                if (stateChanged)
                {
                    targetGraph.HandleControllerChanged(card.isVideo);
                    if (!targetGraph.visible) targetGraph.visible = true;
                    targetGraph.color = Color.white;
                }

                if (needNewMat)
                {
                    bool prevWasCustom = !string.IsNullOrEmpty(targetGraph.VideoKey)
                        && targetGraph.VideoKey.StartsWith("CP_USM:", StringComparison.Ordinal);
                    Material oldMat = prevWasCustom ? cardMat : null;

                    cardMat = new Material(bridgeMat);
                    targetGraph.shape.graphics.material = cardMat;
                    targetGraph.VideoKey = trackingKey;

                    if (oldMat != null && !ReferenceEquals(oldMat, cardMat))
                    {
                        UnityCall.DestroyObject(oldMat);
                    }
                }
                else
                {
                    // 与游戏原生 CriManaMovieBridge.UpdateBridge 一致：同步最新解码纹理与颜色矩阵，同时保留每张卡独立的 FairyGUI 裁剪/透明属性
                    cardMat.CopyMatchingPropertiesFromMaterial(bridgeMat);
                }

                if (!renderer.enabled) renderer.enabled = true;
                return true;
            }
            catch (Exception ex)
            {
                SdkLog.Error(Tag, $"ApplyCustomUsmToCard 失败 ({usmPath}): {ex.Message}");
                return false;
            }
        }

        private static void EnsureGearDisplayIncludesPage(FairyGUI.GearDisplay gear, string pageId)
        {
            if (gear == null || string.IsNullOrEmpty(pageId)) return;
            var pages = gear.pages;
            if (pages == null || pages.Length == 0) return;
            for (int i = 0; i < pages.Length; i++)
                if (string.Equals(pages[i], pageId, StringComparison.Ordinal)) return;
            var next = new string[pages.Length + 1];
            Array.Copy(pages, next, pages.Length);
            next[pages.Length] = pageId;
            gear.pages = next;
        }

        private static void EnsureGearDisplay2IncludesPage(FairyGUI.GearDisplay2 gear, string pageId)
        {
            if (gear == null || string.IsNullOrEmpty(pageId)) return;
            var pages = gear.pages;
            if (pages == null || pages.Length == 0) return;
            for (int i = 0; i < pages.Length; i++)
                if (string.Equals(pages[i], pageId, StringComparison.Ordinal)) return;
            var next = new string[pages.Length + 1];
            Array.Copy(pages, next, pages.Length);
            next[pages.Length] = pageId;
            gear.pages = next;
        }

        /// <summary>当 FairyGUI 复用卡牌控件渲染普通静态卡面时，停止先前挂载的自定义 .usm 播放。</summary>
        public static void ClearCustomUsmFromCard(object uiComCardObj)
        {
            if (!(uiComCardObj is UICom_Card card)) return;
            EnsureCriReflection();
            if (_criFileControllerType == null) return;

            bool cleared = ClearCustomUsmGraph(card.video_FrontCard);
            cleared |= ClearCustomUsmGraph(card.video_FullCard);
            if (cleared && card.loader_FrontCard != null)
                card.loader_FrontCard.visible = true;
        }

        private static bool ClearCustomUsmGraph(GGraph graph)
        {
            if (graph == null || string.IsNullOrEmpty(graph.VideoKey) || !graph.VideoKey.StartsWith("CP_USM:", StringComparison.Ordinal))
                return false;
            try
            {
                graph.VideoKey = null;
                if (graph.shape?.graphics != null)
                {
                    Material oldMat = graph.shape.graphics.material;
                    graph.shape.graphics.material = null;
                    if (oldMat != null)
                    {
                        UnityCall.DestroyObject(oldMat);
                    }
                    if (graph.shape.graphics.meshRenderer != null)
                        graph.shape.graphics.meshRenderer.enabled = false;
                }
                graph.visible = false;
                return true;
            }
            catch { return false; }
        }
    }
}
