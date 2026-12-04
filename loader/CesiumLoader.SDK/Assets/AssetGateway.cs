using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using CesiumLoader.SDK.Audio;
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

        [ThreadStatic] private static int _audioDispatchDepth;
        [ThreadStatic] private static bool _inTextureDispatch;

        private static bool _runtimeHooksAttached;
        private static bool _nativeHooksActive;

        // 反射缓存
        private static bool _texMethodsResolved;
        private static MethodInfo _loadImageMethod;
        private static bool _loadImageHasNonReadable;
        private static FieldInfo _cachedTextureDictField;
        private static MethodInfo _loaderExternalSuccess;

        private static bool _audioMapBuilt;
        private static Dictionary<uint, int> _wwiseIdToConfigId;
        private static HashSet<uint> _bgmWwiseEventIds;

        private static bool _criResolved;
        private static MethodInfo _criPlayerSetFile;
        private static Type _criSetModeType;
        private static object _criSetModeNone;
        private static Type _criControllerForGGraphType;
        private static PropertyInfo _criControllerPlayerProp;
        private static PropertyInfo _criControllerMaterialProp;
        private static FieldInfo _criMovieMaterialField;
        private static MethodInfo _criPlayerStartMethod;
        private static MethodInfo _criPlayerSetLoopMethod;
        private static PropertyInfo _criPlayerStatusProp;
        private static PropertyInfo _criControllerTargetProp;
        private static PropertyInfo _criControllerRenderModeProp;
        private static PropertyInfo _criControllerMaxFrameDropProp;
        private static PropertyInfo _criControllerCurrentKeyProp;
        private static MethodInfo _criControllerManualSetupMethod;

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
            lock (_gate) _textureInterceptors.Add(handler);
            return new Subscription(() => { lock (_gate) _textureInterceptors.Remove(handler); });
        }

        /// <summary>注册纹理加载后处理器（用于 EditImage 局部像素拼贴/修图）。</summary>
        public static IDisposable AddTexturePostProcessor(Action<TextureLoadedContext> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate) _texturePostProcessors.Add(handler);
            return new Subscription(() => { lock (_gate) _texturePostProcessors.Remove(handler); });
        }

        /// <summary>注册 Wwise 音频事件拦截器（命中并设置 Handled=true 后将屏蔽原版 Wwise 播放）。</summary>
        public static IDisposable AddAudioEventInterceptor(Func<AudioEventContext, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate) _audioInterceptors.Add(handler);
            return new Subscription(() => { lock (_gate) _audioInterceptors.Remove(handler); });
        }

        /// <summary>注册 CRIWARE (.usm) 视频拦截器。</summary>
        public static IDisposable AddVideoInterceptor(Func<VideoAssetContext, bool> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate) _videoInterceptors.Add(handler);
            return new Subscription(() => { lock (_gate) _videoInterceptors.Remove(handler); });
        }

        /// <summary>注册卡牌渲染拦截器（用于将静态卡面切换为 .usm 视频或自定义布局）。</summary>
        public static IDisposable AddCardRenderInterceptor(Action<CardRenderContext> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            EnsureRuntimeHooks();
            lock (_gate) _cardRenderInterceptors.Add(handler);
            return new Subscription(() => { lock (_gate) _cardRenderInterceptors.Remove(handler); });
        }

        // =====================================================================
        // 运行时 IL 桩点绑定（__CesiumAssetHooks）
        // =====================================================================

        /// <summary>尝试查找并绑定由移动端补丁器或织入器注入的 __CesiumAssetHooks 静态委托。</summary>
        public static void EnsureRuntimeHooks()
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
            Func<TextureAssetContext, bool>[] handlers;
            lock (_gate)
            {
                if (_textureInterceptors.Count == 0) return false;
                handlers = _textureInterceptors.ToArray();
            }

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
            Action<TextureLoadedContext>[] handlers;
            lock (_gate)
            {
                if (_texturePostProcessors.Count == 0) return nTexture;
                handlers = _texturePostProcessors.ToArray();
            }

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
                var ctx = new AudioEventContext
                {
                    ConfigId = configId,
                    WwiseEventId = wwiseEventId,
                    Attached = gameObject,
                    MarkerType = flags
                };

                if (InvokeAudioInterceptors(ctx))
                {
                    InvokeWwiseCallbackSafe(callback, cookie, gameObject);
                    return true;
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
            Func<AudioEventContext, bool>[] handlers;
            lock (_gate)
            {
                if (_audioInterceptors.Count == 0) return false;
                handlers = _audioInterceptors.ToArray();
            }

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
                if (attached is GameObject go) objId = go.GetInstanceID();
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
                            if (gameObjField.FieldType == typeof(ulong)) gameObjField.SetValue(akInfo, (ulong)(uint)go.GetInstanceID());
                            else if (gameObjField.FieldType == typeof(int)) gameObjField.SetValue(akInfo, go.GetInstanceID());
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
            Func<VideoAssetContext, bool>[] handlers;
            lock (_gate)
            {
                if (_videoInterceptors.Count == 0) return false;
                handlers = _videoInterceptors.ToArray();
            }

            string key = null;
            try
            {
                if (criManaUsmAsset is UnityEngine.Object uo) key = uo.name;
            }
            catch { }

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
            Action<CardRenderContext>[] handlers;
            lock (_gate)
            {
                if (_cardRenderInterceptors.Count == 0) return;
                handlers = _cardRenderInterceptors.ToArray();
            }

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
                var imgConv = RuntimeAssemblyService.FindTypeBySimpleName("ImageConversion");
                if (imgConv != null)
                {
                    _loadImageMethod = imgConv.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) })
                        ?? imgConv.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                    _loadImageHasNonReadable = _loadImageMethod != null && _loadImageMethod.GetParameters().Length == 3;
                }
                _cachedTextureDictField = typeof(TextureManager).GetField("_cachedTextureDict", BindingFlags.Instance | BindingFlags.NonPublic);
                _loaderExternalSuccess = typeof(GLoader).GetMethod("onExternalLoadSuccess", BindingFlags.Instance | BindingFlags.NonPublic);
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "解析纹理反射成员失败: " + ex.Message);
            }
        }

        /// <summary>获取游戏 TextureManager 内部缓存字典。</summary>
        public static Dictionary<string, NTexture> GetTextureCache()
        {
            EnsureTextureReflection();
            try
            {
                if (!SimpleSingletonProvider<TextureManager>.hasInstance || _cachedTextureDictField == null)
                    return null;
                return _cachedTextureDictField.GetValue(SimpleSingletonProvider<TextureManager>.inst) as Dictionary<string, NTexture>;
            }
            catch { return null; }
        }

        /// <summary>向 TextureManager 缓存注入自定义 NTexture。</summary>
        public static bool InjectTextureCache(string url, object nTextureObj)
        {
            if (string.IsNullOrEmpty(url) || !(nTextureObj is NTexture nTex)) return false;
            var cache = GetTextureCache();
            if (cache == null) return false;
            try
            {
                if (nTex.nativeTexture != null) nTex.nativeTexture.name = url;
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

        /// <summary>刷新当前舞台上使用指定 URL（或全部）的 FairyGUI GLoader。</summary>
        public static void RefreshVisibleLoaders(string urlFilter = null)
        {
            try
            {
                var root = GRoot.inst;
                if (root == null) return;
                RefreshChildren(root, urlFilter, 0);
            }
            catch { }
        }

        private static void RefreshChildren(GObject node, string urlFilter, int depth)
        {
            if (node == null || node.isDisposed || depth > 24) return;
            if (node is GLoader loader && !string.IsNullOrEmpty(loader.url))
            {
                if (string.IsNullOrEmpty(urlFilter) || string.Equals(loader.url, urlFilter, StringComparison.Ordinal))
                {
                    if (TryGetCachedTexture(loader.url, out var cached) && loader.texture != cached && _loaderExternalSuccess != null)
                    {
                        loader.ClearContent();
                        cached.AddRef();
                        try { _loaderExternalSuccess.Invoke(loader, new object[] { cached }); }
                        catch { if (loader.texture != cached) cached.ReleaseRef(); }
                    }
                    else if (!TryGetCachedTexture(loader.url, out _))
                    {
                        string saved = loader.url;
                        loader.url = "";
                        loader.url = saved;
                    }
                }
            }
            if (node is GComponent comp)
            {
                int count = comp.numChildren;
                for (int i = 0; i < count; i++) RefreshChildren(comp.GetChildAt(i), urlFilter, depth + 1);
            }
        }

        /// <summary>从图片字节流创建 NTexture（默认 DestroyMethod.None）。</summary>
        public static NTexture CreateNTexture(byte[] imageBytes, string assetKey, bool readable = false)
        {
            if (imageBytes == null || imageBytes.Length == 0) return null;
            EnsureTextureReflection();
            if (_loadImageMethod == null) return null;

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                object[] args = _loadImageHasNonReadable
                    ? new object[] { tex, imageBytes, !readable }
                    : new object[] { tex, imageBytes };
                bool ok = (bool)_loadImageMethod.Invoke(null, args);
                if (!ok)
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                tex.name = assetKey ?? string.Empty;
                var nTex = new NTexture(tex);
                nTex.destroyMethod = DestroyMethod.None;
                return nTex;
            }
            catch
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
        }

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
                    output.name = resultName ?? baseTexture.name ?? string.Empty;
                    output.SetPixels32(basePixels);
                    output.Apply(false, false);
                    return output;
                }
                finally
                {
                    if (createdTempOverlay) UnityEngine.Object.Destroy(readableOverlay);
                }
            }
            catch (Exception ex)
            {
                SdkLog.Error(Tag, "合成纹理失败: " + ex.Message);
                return null;
            }
            finally
            {
                if (createdTempBase) UnityEngine.Object.Destroy(readableBase);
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

        private static void EnsureAudioEventMap()
        {
            if (_audioMapBuilt) return;
            try
            {
                var staticCfg = RuntimeAssemblyService.FindType("StaticConfigure");
                var audioProp = staticCfg?.GetProperty("Audio", BindingFlags.Public | BindingFlags.Static);
                var audioCfg = audioProp?.GetValue(null, null);
                if (audioCfg == null) return;

                var eventDictProp = audioCfg.GetType().GetProperty("EventDict");
                var eventDict = eventDictProp?.GetValue(audioCfg, null) as IDictionary;
                if (eventDict == null || eventDict.Count == 0) return;

                var map = new Dictionary<uint, int>(eventDict.Count);
                foreach (DictionaryEntry de in eventDict)
                {
                    int cfgId = Convert.ToInt32(de.Key);
                    var item = de.Value;
                    if (item == null) continue;
                    var eidObj = item.GetType().GetProperty("EventID")?.GetValue(item, null);
                    if (eidObj == null) continue;
                    uint eid = Convert.ToUInt32(eidObj);
                    if (eid != 0 && !map.ContainsKey(eid)) map[eid] = cfgId;
                }

                var bgmSet = new HashSet<uint>();
                var bgmDict = audioCfg.GetType().GetProperty("BgmDict")?.GetValue(audioCfg, null) as IDictionary;
                if (bgmDict != null)
                {
                    foreach (DictionaryEntry de in bgmDict)
                    {
                        var item = de.Value;
                        if (item == null) continue;
                        AddEventFromConfig(map, item, "PlayEventID", bgmSet, eventDict);
                        AddEventFromConfig(map, item, "StopEventID", bgmSet, eventDict);
                    }
                }

                _wwiseIdToConfigId = map;
                _bgmWwiseEventIds = bgmSet;
                _audioMapBuilt = true;
            }
            catch { }
        }

        private static void AddEventFromConfig(Dictionary<uint, int> map, object item, string propName, HashSet<uint> target, IDictionary eventDict)
        {
            try
            {
                var val = item.GetType().GetProperty(propName)?.GetValue(item, null);
                if (val == null) return;
                int cfgId = Convert.ToInt32(val);
                if (cfgId != 0 && eventDict.Contains(cfgId))
                {
                    var ev = eventDict[cfgId];
                    var eidObj = ev?.GetType().GetProperty("EventID")?.GetValue(ev, null);
                    if (eidObj != null) target.Add(Convert.ToUInt32(eidObj));
                }
            }
            catch { }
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
                Type baseCtrl = _criControllerForGGraphType.BaseType;
                Type matBase = RuntimeAssemblyService.FindType("CriWare.CriManaMovieMaterialBase");
                _criControllerPlayerProp = baseCtrl?.GetProperty("player") ?? matBase?.GetProperty("player");
                _criControllerMaterialProp = baseCtrl?.GetProperty("material") ?? matBase?.GetProperty("material");
                _criControllerRenderModeProp = baseCtrl?.GetProperty("renderMode") ?? matBase?.GetProperty("renderMode");
                _criControllerMaxFrameDropProp = baseCtrl?.GetProperty("maxFrameDrop") ?? matBase?.GetProperty("maxFrameDrop");
                _criControllerManualSetupMethod = baseCtrl?.GetMethod("PlayerManualSetup", Type.EmptyTypes)
                    ?? matBase?.GetMethod("PlayerManualSetup", Type.EmptyTypes);
                _criControllerTargetProp = _criControllerForGGraphType.GetProperty("Target")
                    ?? baseCtrl?.GetProperty("Target");
                _criControllerCurrentKeyProp = _criControllerForGGraphType.GetProperty("CurrentVideoKey");
                _criMovieMaterialField = typeof(CriMovieManager).GetField("CriMaterial", BindingFlags.Public | BindingFlags.Static);
            }
            catch (Exception ex)
            {
                SdkLog.Warn(Tag, "解析 CRIWARE 反射成员失败: " + ex.Message);
            }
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

        /// <summary>在卡牌控件 UICom_Card 的视频槽位上直接播放本地 .usm 文件（支持将静态卡面转为动态视频卡面）。</summary>
        public static bool ApplyCustomUsmToCard(object uiComCardObj, string usmPath, bool fullCard, string trackingKey)
        {
            if (!(uiComCardObj is UICom_Card card) || string.IsNullOrEmpty(usmPath)) return false;
            EnsureCriReflection();
            if (_criPlayerSetFile == null || _criControllerPlayerProp == null) return false;

            try
            {
                GGraph targetGraph = fullCard ? card.video_FullCard : card.video_FrontCard;
                if (targetGraph == null || targetGraph.shape == null || targetGraph.shape.gameObject == null) return false;

                if (card.frontState != null) card.frontState.selectedIndex = fullCard ? 2 : 1;
                if (card.isVideo != null) card.isVideo.selectedIndex = 1;
                targetGraph.visible = true;

                var controller = targetGraph.shape.gameObject.GetComponent(_criControllerForGGraphType);
                if (controller == null)
                    controller = targetGraph.shape.gameObject.AddComponent(_criControllerForGGraphType);

                string currentKey = _criControllerCurrentKeyProp?.GetValue(controller, null) as string;
                if (string.Equals(currentKey, trackingKey, StringComparison.Ordinal))
                    return true;

                object player = _criControllerPlayerProp.GetValue(controller, null);
                if (player == null) return false;

                if (_criControllerMaterialProp != null && _criControllerMaterialProp.GetValue(controller, null) == null)
                {
                    var criMat = _criMovieMaterialField?.GetValue(null) as Material;
                    if (criMat != null)
                        _criControllerMaterialProp.SetValue(controller, new Material(criMat), null);
                }

                if (_criControllerTargetProp != null && _criControllerTargetProp.GetValue(controller, null) == null)
                    _criControllerTargetProp.SetValue(controller, new FManaMovieMaterialFGUIGraphTarget(targetGraph.shape.graphics.meshRenderer), null);

                _criControllerManualSetupMethod?.Invoke(controller, null);
                var ctrlMat = _criControllerMaterialProp?.GetValue(controller, null) as Material;
                if (ctrlMat != null) targetGraph.shape.graphics.material = ctrlMat;

                if (_criControllerRenderModeProp != null)
                {
                    var rmType = _criControllerRenderModeProp.PropertyType;
                    _criControllerRenderModeProp.SetValue(controller, rmType.IsEnum ? Enum.ToObject(rmType, 0) : 0, null);
                }
                if (_criControllerMaxFrameDropProp != null)
                {
                    var fdType = _criControllerMaxFrameDropProp.PropertyType;
                    _criControllerMaxFrameDropProp.SetValue(controller, fdType.IsEnum ? Enum.ToObject(fdType, 2) : 2, null);
                }
                targetGraph.shape.graphics.meshRenderer.enabled = true;
                targetGraph.color = Color.white;

                _criControllerCurrentKeyProp?.SetValue(controller, trackingKey, null);
                _criPlayerSetLoopMethod?.Invoke(player, new object[] { true });
                if (!PlayCustomUsmOnPlayer(player, usmPath, 0)) return false;
                _criPlayerStartMethod?.Invoke(player, null);
                return true;
            }
            catch (Exception ex)
            {
                SdkLog.Error(Tag, $"ApplyCustomUsmToCard 失败 ({usmPath}): {ex.Message}");
                return false;
            }
        }
    }
}
