using System;
using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using UnityEngine;
using UnityEngine.Playables;

namespace CesiumLoader.SDK.UserInterface
{
    /// <summary>
    /// 在全屏加载界面的进度条右上方渲染官方角色移动动画(雪地精灵·恋 <c>Hero107_04_Walk_PC</c>)。
    /// 直接调用游戏自身的 Addressables 与 AnimationPlayableUtilities, 不依赖外部模组或外置素材:
    ///   - 通过隐身采样节点上的 <c>Animator + SpriteRenderer</c> 驱动逐帧精灵切换;
    ///   - 每帧将当前 <see cref="Sprite"/> 同步到 uGUI <c>Image</c> 并按原画 pivot/尺寸自适应缩放,
    ///     彻底规避 3D <c>SpriteRenderer</c> 与 ScreenSpaceOverlay Canvas 及 URP 相机的层级冲突;
    ///   - 在不支持 Addressables/AnimationModule 的离线测试环境或资源尚未就绪时静默退避。
    /// </summary>
    internal sealed class BootMascotPlayer : IDisposable
    {
        internal const string PrimaryAnimationKey = "Hero107_04_Walk_PC";
        internal const string FallbackCharacterKey = "Hero107_04_PC";
        private const float TargetDisplayHeightPx = 172f;
        private const float FadeInSeconds = 0.25f;

        private static bool _typesResolved;
        private static bool _reflectionReady;
        private static Type _addressablesType;
        private static MethodInfo _loadObjectMethod;
        private static MethodInfo _releaseHandleMethod;
        private static PropertyInfo _handleIsDoneProp;
        private static PropertyInfo _handleStatusProp;
        private static PropertyInfo _handleResultProp;
        private static MethodInfo _handleIsValidMethod;

        private static Type _animatorType;
        private static Type _animationClipType;
        private static MethodInfo _playClipMethod;
        private static PropertyInfo _clipLengthProp;
        private static PropertyInfo _clipLoopingProp;

        private static PropertyInfo _imageSpriteProp;
        private static PropertyInfo _imageColorProp;
        private static PropertyInfo _imageUseSpriteMeshProp;
        private static PropertyInfo _imagePreserveAspectProp;

        private readonly object _stageGroup;
        private readonly WidgetHandle _imageHandle;

        private bool _disposed;
        private bool _loadStarted;
        private bool _loadFinished;
        private bool _usingFallback;
        private bool _playing;
        private bool _loggedSyncError;
        private object _loadHandle;

        private GameObject _samplerGo;
        private SpriteRenderer _samplerRenderer;
        private object _animator;
        private PlayableGraph _playableGraph;
        private UnityEngine.Object _clipObj;
        private float _clipLength;
        private bool _clipLooping;
        private float _playElapsed;

        private Sprite _lastSprite;
        private bool _scaleInitialized;
        private float _displayScale = 1f;
        private float _basePivotY;
        private float _fadeElapsed;

        public BootMascotPlayer(object stageGroup, WidgetHandle imageHandle)
        {
            _stageGroup = stageGroup;
            _imageHandle = imageHandle;
        }

        public void StartLoad()
        {
            if (_disposed || _loadStarted) return;
            _loadStarted = true;
            try { StartLoadCore(PrimaryAnimationKey, usingFallback: false); }
            catch (Exception ex)
            {
                _loadFinished = true;
                SdkLog.Warn("BOOTUI", "加载雪地精灵动画失败: " + ex.Message);
            }
        }

        public void Tick(float dt)
        {
            if (_disposed) return;

            if (_loadStarted && !_loadFinished)
            {
                try { PollLoadHandle(); }
                catch (Exception ex)
                {
                    _loadFinished = true;
                    SdkLog.Warn("BOOTUI", "轮询雪地精灵动画失败: " + ex.Message);
                }
            }

            if (!_playing || _samplerRenderer == null) return;

            if (!_clipLooping && _clipLength > 0.05f)
            {
                _playElapsed += dt;
                if (_playElapsed >= _clipLength)
                {
                    _playElapsed = 0f;
                    try { StartPlayableCore(); } catch { }
                }
            }

            try { SyncCurrentSprite(dt); }
            catch (Exception ex)
            {
                if (!_loggedSyncError)
                {
                    _loggedSyncError = true;
                    SdkLog.Warn("BOOTUI", "同步雪地精灵帧失败: " + ex.Message);
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _playing = false;

            DestroyPlayableSafely();
            if (_samplerGo != null)
            {
                try { UnityObject.SafeDestroy(_samplerGo); } catch { }
                _samplerGo = null;
                _samplerRenderer = null;
                _animator = null;
            }
            ReleaseLoadHandleSafely();
            _clipObj = null;
            _lastSprite = null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void StartLoadCore(string key, bool usingFallback)
        {
            if (!EnsureTypes())
            {
                _loadFinished = true;
                SdkLog.Warn("BOOTUI", "雪地精灵动画初始化类型失败(离线或运行时裁剪)");
                return;
            }

            SdkLog.Info("BOOTUI", "开始加载雪地精灵移动动画: " + key);
            ReleaseLoadHandleSafely();
            _usingFallback = usingFallback;
            _loadHandle = _loadObjectMethod.Invoke(null, new object[] { key });
            if (_loadHandle == null)
            {
                _loadFinished = true;
                SdkLog.Warn("BOOTUI", "Addressables.LoadAssetAsync 返回空句柄: " + key);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void PollLoadHandle()
        {
            if (_loadHandle == null)
            {
                _loadFinished = true;
                return;
            }

            bool isDone = (bool)_handleIsDoneProp.GetValue(_loadHandle, null);
            if (!isDone) return;

            object status = _handleStatusProp.GetValue(_loadHandle, null);
            bool succeeded = status != null && string.Equals(status.ToString(), "Succeeded", StringComparison.Ordinal);
            UnityEngine.Object result = succeeded ? _handleResultProp.GetValue(_loadHandle, null) as UnityEngine.Object : null;

            SdkLog.Info("BOOTUI", "动画资源加载结束: fallback=" + _usingFallback
                + ", status=" + (status == null ? "null" : status.ToString())
                + ", result=" + (result == null ? "null" : result.GetType().Name + "(" + result.name + ")"));

            UnityEngine.Object clip = ExtractWalkClip(result);
            if (clip != null)
            {
                _loadFinished = true;
                BeginPlayback(clip);
                return;
            }

            if (!_usingFallback)
            {
                // 主键(Hero107_04_Walk_PC)未命中时回退尝试角色包(Hero107_04_PC)里的 Walk 片段
                StartLoadCore(FallbackCharacterKey, usingFallback: true);
                return;
            }

            _loadFinished = true;
            ReleaseLoadHandleSafely();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static UnityEngine.Object ExtractWalkClip(UnityEngine.Object asset)
        {
            if (asset == null) return null;
            if (_animationClipType != null && _animationClipType.IsInstanceOfType(asset))
                return asset;

            FieldInfo clipsField = asset.GetType().GetField("animationClips", BindingFlags.Public | BindingFlags.Instance);
            if (clipsField != null && clipsField.GetValue(asset) is IList clips)
            {
                UnityEngine.Object fallbackWalk = null;
                for (int i = 0; i < clips.Count; i++)
                {
                    var clip = clips[i] as UnityEngine.Object;
                    if (clip == null) continue;
                    string name = clip.name ?? string.Empty;
                    if (string.Equals(name, "Walk", StringComparison.OrdinalIgnoreCase)) return clip;
                    if (fallbackWalk == null && name.IndexOf("Walk", StringComparison.OrdinalIgnoreCase) >= 0)
                        fallbackWalk = clip;
                }
                return fallbackWalk;
            }

            return null;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void BeginPlayback(UnityEngine.Object clip)
        {
            if (_animatorType == null || _playClipMethod == null || _imageHandle == null || _imageHandle.Component == null)
                return;

            var go = GameObjectUtil.Create("CesiumBootMascotSampler", typeof(SpriteRenderer));
            if (go == null) return;
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = new Vector3(-99999f, -99999f, -99999f);
            UnityObject.DontDestroyOnLoad(go);

            var sr = GameObjectUtil.GetComponent<SpriteRenderer>(go);
            var anim = GameObjectUtil.AddComponent(go, _animatorType);
            if (sr == null || anim == null)
            {
                UnityObject.SafeDestroy(go);
                SdkLog.Warn("BOOTUI", "雪地精灵采样组件创建失败: sr=" + (sr != null) + ", anim=" + (anim != null));
                return;
            }

            // 仅禁止 3D/URP 渲染提交，保持 Renderer.enabled = true 让 Animator 稳定驱动 sprite 曲线
            sr.enabled = true;
            sr.forceRenderingOff = true;
            SetEnumByName(anim, "cullingMode", "AlwaysAnimate");
            SetEnumByName(anim, "updateMode", "UnscaledTime");
            WidgetService.SetMember(anim, "speed", 1f);

            _samplerGo = go;
            _samplerRenderer = sr;
            _animator = anim;
            _clipObj = clip;
            _clipLength = _clipLengthProp != null ? (float)_clipLengthProp.GetValue(clip, null) : 0f;
            _clipLooping = _clipLoopingProp != null ? (bool)_clipLoopingProp.GetValue(clip, null) : true;
            _playElapsed = 0f;
            _fadeElapsed = 0f;
            _scaleInitialized = false;
            _lastSprite = null;

            StartPlayableCore();
            _playing = _playableGraph.IsValid();
            SdkLog.Info("BOOTUI", "雪地精灵播放图启动: valid=" + _playing + ", clip=" + clip.name
                + ", length=" + _clipLength.ToString("0.00") + "s, loop=" + _clipLooping);
            if (!_playing)
            {
                UnityObject.SafeDestroy(go);
                _samplerGo = null;
                _samplerRenderer = null;
                _animator = null;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void StartPlayableCore()
        {
            if (_animator == null || _clipObj == null || _playClipMethod == null) return;
            DestroyPlayableSafely();

            object[] args = new object[] { _animator, _clipObj, default(PlayableGraph) };
            _playClipMethod.Invoke(null, args);
            if (args[2] is PlayableGraph graph)
            {
                _playableGraph = graph;
                if (_playableGraph.IsValid()) _playableGraph.Play();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void SyncCurrentSprite(float dt)
        {
            Sprite sprite = _samplerRenderer.sprite;
            if (sprite != null && !ReferenceEquals(sprite, _lastSprite))
            {
                _lastSprite = sprite;
                if (_imageSpriteProp != null) _imageSpriteProp.SetValue(_imageHandle.Component, sprite, null);

                if (!_scaleInitialized)
                {
                    if (_imageUseSpriteMeshProp != null && _imageUseSpriteMeshProp.CanWrite)
                        _imageUseSpriteMeshProp.SetValue(_imageHandle.Component, true, null);
                    if (_imagePreserveAspectProp != null && _imagePreserveAspectProp.CanWrite)
                        _imagePreserveAspectProp.SetValue(_imageHandle.Component, false, null);
                    if (_imageColorProp != null)
                        _imageColorProp.SetValue(_imageHandle.Component, Color.white, null);

                    SdkLog.Info("BOOTUI", "雪地精灵首帧渲染: sprite=" + sprite.name
                        + ", rect=" + sprite.rect.width.ToString("0") + "x" + sprite.rect.height.ToString("0")
                        + ", useSpriteMesh=" + (_imageUseSpriteMeshProp != null));
                }

                ApplySpriteGeometry(sprite, _samplerRenderer.flipX);
            }

            if (_scaleInitialized && _stageGroup != null && _fadeElapsed < FadeInSeconds)
            {
                _fadeElapsed = Math.Min(FadeInSeconds, _fadeElapsed + dt);
                BootOverlayVisuals.SetCanvasGroupAlpha(_stageGroup, _fadeElapsed / FadeInSeconds);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ApplySpriteGeometry(Sprite sprite, bool flipX)
        {
            Rect rect = sprite.rect;
            if (rect.width <= 1f || rect.height <= 1f || ReferenceEquals(_imageHandle.Rect, null)) return;

            Vector2 pivotPx = sprite.pivot;
            if (!_scaleInitialized)
            {
                _scaleInitialized = true;
                _displayScale = TargetDisplayHeightPx / rect.height;
                _basePivotY = pivotPx.y * _displayScale;
            }

            var rt = _imageHandle.Rect;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(pivotPx.x / rect.width, pivotPx.y / rect.height);
            rt.sizeDelta = new Vector2(rect.width * _displayScale, rect.height * _displayScale);
            rt.anchoredPosition = new Vector2(0f, _basePivotY);
            // 原生 Walk 精灵面向左侧；默认水平镜像使角色面向右侧行进
            rt.localScale = new Vector3(flipX ? 1f : -1f, 1f, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void DestroyPlayableSafely()
        {
            try
            {
                if (_playableGraph.IsValid()) _playableGraph.Destroy();
            }
            catch { }
            _playableGraph = default(PlayableGraph);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ReleaseLoadHandleSafely()
        {
            if (_loadHandle == null) return;
            try
            {
                bool valid = _handleIsValidMethod != null && (bool)_handleIsValidMethod.Invoke(_loadHandle, null);
                if (valid && _releaseHandleMethod != null)
                    _releaseHandleMethod.Invoke(null, new object[] { _loadHandle });
            }
            catch { }
            _loadHandle = null;
        }

        private static bool EnsureTypes()
        {
            if (_typesResolved) return _reflectionReady;
            _typesResolved = true;

            try
            {
                _addressablesType = RuntimeAssemblyService.FindType("UnityEngine.AddressableAssets.Addressables");
                _animatorType = RuntimeAssemblyService.FindType("UnityEngine.Animator");
                _animationClipType = RuntimeAssemblyService.FindType("UnityEngine.AnimationClip");
                Type apuType = RuntimeAssemblyService.FindType("UnityEngine.Playables.AnimationPlayableUtilities");
                Type imageType = RuntimeAssemblyService.FindType("UnityEngine.UI.Image");

                if (_addressablesType == null || _animatorType == null || _animationClipType == null || apuType == null || imageType == null)
                {
                    // 仅在至少拿到核心 UI/Addressables 运行时时告警，离线 .NET 测试环境保持安静
                    if (_addressablesType != null || imageType != null)
                    {
                        SdkLog.Warn("BOOTUI", "EnsureTypes 缺类型: addr=" + (_addressablesType != null)
                            + ", anim=" + (_animatorType != null) + ", clip=" + (_animationClipType != null)
                            + ", apu=" + (apuType != null) + ", img=" + (imageType != null));
                    }
                    return false;
                }

                foreach (MethodInfo m in _addressablesType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name == "LoadAssetAsync" && m.IsGenericMethodDefinition)
                    {
                        var ps = m.GetParameters();
                        if (ps.Length == 1 && ps[0].ParameterType == typeof(object))
                        {
                            _loadObjectMethod = m.MakeGenericMethod(typeof(UnityEngine.Object));
                            break;
                        }
                    }
                }

                foreach (MethodInfo m in _addressablesType.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    if (m.Name == "Release" && m.IsGenericMethodDefinition)
                    {
                        var ps = m.GetParameters();
                        if (ps.Length == 1 && ps[0].ParameterType.Name.StartsWith("AsyncOperationHandle", StringComparison.Ordinal))
                        {
                            _releaseHandleMethod = m.MakeGenericMethod(typeof(UnityEngine.Object));
                            break;
                        }
                    }
                }

                if (_loadObjectMethod == null)
                {
                    SdkLog.Warn("BOOTUI", "EnsureTypes 找不到 Addressables.LoadAssetAsync<Object>(object)");
                    return false;
                }

                Type handleType = _loadObjectMethod.ReturnType;
                _handleIsDoneProp = handleType.GetProperty("IsDone", BindingFlags.Public | BindingFlags.Instance);
                _handleStatusProp = handleType.GetProperty("Status", BindingFlags.Public | BindingFlags.Instance);
                _handleResultProp = handleType.GetProperty("Result", BindingFlags.Public | BindingFlags.Instance);
                _handleIsValidMethod = handleType.GetMethod("IsValid", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

                if (_handleIsDoneProp == null || _handleStatusProp == null || _handleResultProp == null)
                {
                    SdkLog.Warn("BOOTUI", "EnsureTypes 缺句柄属性: done=" + (_handleIsDoneProp != null)
                        + ", status=" + (_handleStatusProp != null) + ", result=" + (_handleResultProp != null));
                    return false;
                }

                Type graphRefType = typeof(PlayableGraph).MakeByRefType();
                _playClipMethod = apuType.GetMethod("PlayClip", BindingFlags.Public | BindingFlags.Static,
                    null, new Type[] { _animatorType, _animationClipType, graphRefType }, null);
                _clipLengthProp = _animationClipType.GetProperty("length", BindingFlags.Public | BindingFlags.Instance);
                _clipLoopingProp = _animationClipType.GetProperty("isLooping", BindingFlags.Public | BindingFlags.Instance);

                _imageSpriteProp = imageType.GetProperty("sprite", BindingFlags.Public | BindingFlags.Instance);
                _imageColorProp = imageType.GetProperty("color", BindingFlags.Public | BindingFlags.Instance);
                _imageUseSpriteMeshProp = imageType.GetProperty("useSpriteMesh", BindingFlags.Public | BindingFlags.Instance);
                _imagePreserveAspectProp = imageType.GetProperty("preserveAspect", BindingFlags.Public | BindingFlags.Instance);

                _reflectionReady = _playClipMethod != null && _imageSpriteProp != null;
                if (!_reflectionReady)
                    SdkLog.Warn("BOOTUI", "EnsureTypes 缺播放成员: playClip=" + (_playClipMethod != null) + ", sprite=" + (_imageSpriteProp != null));
                return _reflectionReady;
            }
            catch (Exception ex)
            {
                _reflectionReady = false;
                SdkLog.Warn("BOOTUI", "EnsureTypes 异常: " + ex.Message);
                return false;
            }
        }

        private static void SetEnumByName(object target, string propName, string enumName)
        {
            if (target == null) return;
            try
            {
                PropertyInfo prop = RuntimeAssemblyService.FindProperty(target.GetType(), propName);
                if (prop == null || !prop.CanWrite) return;
                object val = Enum.Parse(prop.PropertyType, enumName, ignoreCase: true);
                prop.SetValue(target, val, null);
            }
            catch { }
        }
    }
}
