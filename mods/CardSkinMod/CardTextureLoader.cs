using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using FairyGUI;
using UnityEngine;

namespace CardSkinMod
{
    /// <summary>
    /// 卡面纹理加载器：将本地图片文件（PNG/JPG）加载为 FairyGUI NTexture
    /// 双通道兼容：优先使用 ImageConversion.LoadImage，回退使用 UnityWebRequestTexture
    /// </summary>
    public sealed class CardTextureLoader : IDisposable
    {
        // FairyGUI 校验 nativeTexture.name == loader.url；同一文件绑定多个资源名时必须各有纹理。
        private readonly Dictionary<string, NTexture> _textureCache = new Dictionary<string, NTexture>(StringComparer.Ordinal);
        // TextureManager may dispose an NTexture with DestroyMethod.None during a scene change.
        // Keep native ownership independently so this cannot orphan the Unity allocation.
        private readonly Dictionary<string, Texture> _nativeTextures = new Dictionary<string, Texture>(StringComparer.Ordinal);

        // 反射解析方法缓存
        private static bool _methodsResolved;
        private static MethodInfo _loadImageMethod;
        private static MethodInfo _getTextureMethod;
        private static bool _loadImageNonReadable;
        private static bool _requestNonReadable;
        public static bool LoadsNonReadable => _loadImageNonReadable;
        internal CardSkinStartupImages StartupImages { get; set; }

        /// <summary>True when the last GetOrCreateTexture deferred because a UnityWebRequest was still pending (retryable, not a hard failure).</summary>
        public bool LastWasPending { get; private set; }

        public static void EnsureMethodsResolved()
        {
            if (_methodsResolved) return;
            _methodsResolved = true;

            try
            {
                // 通道 1: ImageConversion.LoadImage(Texture2D, byte[])
                var imgConvType = RuntimeAssemblyService.FindTypeBySimpleName("ImageConversion");
                if (imgConvType != null)
                {
                    _loadImageMethod = imgConvType.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) })
                        ?? imgConvType.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
                    _loadImageNonReadable = _loadImageMethod != null && _loadImageMethod.GetParameters().Length == 3;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn("CardSkin", "解析 ImageConversion 失败: " + ex.Message);
            }

            try
            {
                // 通道 2: UnityWebRequestTexture.GetTexture(string)
                var uwrTexType = RuntimeAssemblyService.FindTypeBySimpleName("UnityWebRequestTexture");
                if (uwrTexType != null)
                {
                    _getTextureMethod = uwrTexType.GetMethod("GetTexture", new[] { typeof(string), typeof(bool) })
                        ?? uwrTexType.GetMethod("GetTexture", new[] { typeof(string) });
                    _requestNonReadable = _getTextureMethod != null && _getTextureMethod.GetParameters().Length == 2;
                }
            }
            catch (Exception ex)
            {
                SdkLog.Warn("CardSkin", "解析 UnityWebRequestTexture 失败: " + ex.Message);
            }
        }

        /// <summary>
        /// 加载或从缓存中获取文件的 NTexture
        /// </summary>
        public NTexture GetOrCreateTexture(string filePath, string assetKey = null, int expectedWidth = 0, int expectedHeight = 0)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                return null;
            }

            string cacheKey = (assetKey ?? string.Empty) + "\n" + filePath;
            if (_textureCache.TryGetValue(cacheKey, out var cached))
            {
                if (cached != null && !cached.disposed && cached.nativeTexture != null)
                {
                    return cached;
                }
                DestroyCachedTexture(cacheKey);
            }

            EnsureMethodsResolved();
            LastWasPending = false;
            NTexture loaded = LoadFromFile(filePath, expectedWidth, expectedHeight);
            if (loaded != null)
            {
                loaded.nativeTexture.name = assetKey ?? string.Empty;
                _textureCache[cacheKey] = loaded;
                _nativeTextures[cacheKey] = loaded.nativeTexture;
            }
            return loaded;
        }

        private NTexture LoadFromFile(string filePath, int expectedWidth, int expectedHeight)
        {
            try
            {
                byte[] bytes = StartupImages?.Take(filePath) ?? File.ReadAllBytes(filePath);
                if (bytes == null || bytes.Length == 0) return null;
                if (expectedWidth > 0 && !CardAnimation.ValidPngHeader(bytes, expectedWidth, expectedHeight)) return null;

                // 尝试通道 1: ImageConversion
                if (_loadImageMethod != null)
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    bool owned = false;
                    try
                    {
                        // Animated frames are never read back on the CPU; release the readable copy.
                        bool ok = (bool)_loadImageMethod.Invoke(null, _loadImageNonReadable
                            ? new object[] { tex, bytes, true } : new object[] { tex, bytes });
                        if (ok && tex != null)
                        {
                            var nTex = new NTexture(tex) { destroyMethod = DestroyMethod.None };
                            owned = true;
                            return nTex;
                        }
                    }
                    finally { if (!owned && tex != null) UnityEngine.Object.Destroy(tex); }
                }

                // 尝试通道 2: UnityWebRequestTexture 同步/阻塞读取本地 file://
                if (_getTextureMethod != null)
                {
                    string fileUrl = "file:///" + Path.GetFullPath(filePath).Replace('\\', '/');
                    object req = _getTextureMethod.Invoke(null, _requestNonReadable
                        ? new object[] { fileUrl, true } : new object[] { fileUrl });
                    if (req != null)
                    {
                        try
                        {
                        var sendMethod = req.GetType().GetMethod("SendWebRequest", Type.EmptyTypes);
                        var asyncOp = sendMethod?.Invoke(req, null);
                        if (asyncOp != null)
                        {
                            // Non-blocking: never spin on the main thread. If the request is not
                            // already done, defer to the next Pump tick so a slow local file does
                            // not stall the game frame for up to 1s.
                            var isDoneProp = asyncOp.GetType().GetProperty("isDone");
                            bool done = isDoneProp == null;
                            try { if (!done) done = (bool)isDoneProp.GetValue(asyncOp, null); } catch { done = false; }
                            if (!done)
                            {
                                // Defer: Pump will retry the same index next frame.
                                // Mark pending so CardAnimationPlayer does not treat this as a hard failure.
                                LastWasPending = true;
                                return null;
                            }
                        }

                        var handlerProp = req.GetType().GetProperty("downloadHandler");
                        var handler = handlerProp?.GetValue(req, null);
                        if (handler != null)
                        {
                            var textureProp = handler.GetType().GetProperty("texture");
                            var uTex = textureProp?.GetValue(handler, null) as Texture;
                            if (uTex != null)
                            {
                                var nTex = new NTexture(uTex)
                                {
                                    destroyMethod = DestroyMethod.None
                                };
                                return nTex;
                            }
                        }
                        }
                        finally { (req as IDisposable)?.Dispose(); }
                    }
                }

                SdkLog.Warn("CardSkin", "无法解码图片文件: " + filePath);
                return null;
            }
            catch (Exception ex)
            {
                SdkLog.Error("CardSkin", "加载卡图文件失败: " + filePath + " " + ex.Message);
                return null;
            }
        }

        public void ReleaseFile(string filePath, string assetKey)
        {
            DestroyCachedTexture((assetKey ?? string.Empty) + "\n" + filePath);
        }

        public void RetainFiles(string first, string second)
        {
            var remove = new List<string>();
            foreach (var pair in _textureCache)
                if (!pair.Key.EndsWith("\n" + first, StringComparison.Ordinal) && !pair.Key.EndsWith("\n" + second, StringComparison.Ordinal)) remove.Add(pair.Key);
            foreach (string key in remove) DestroyCachedTexture(key);
        }

        public bool OwnsTexture(NTexture texture)
        {
            if (texture == null || texture.disposed) return false;
            foreach (var entry in _textureCache)
            {
                if (entry.Value == texture) return true;
            }
            return false;
        }

        private void DestroyCachedTexture(string key)
        {
            try
            {
                if (_textureCache.TryGetValue(key, out var texture) && texture != null && !texture.disposed)
                { texture.destroyMethod = DestroyMethod.None; texture.Dispose(); }
            }
            finally
            {
                if (_nativeTextures.TryGetValue(key, out var native) && native != null) UnityEngine.Object.Destroy(native);
                _nativeTextures.Remove(key);
                _textureCache.Remove(key);
            }
        }

        public void Clear()
        {
            var keys = new List<string>(_textureCache.Keys);
            foreach (string key in keys) { try { DestroyCachedTexture(key); } catch { } }
            _textureCache.Clear();
            _nativeTextures.Clear();
        }

        public void Dispose()
        {
            StartupImages = null;
            Clear();
        }
    }
}
