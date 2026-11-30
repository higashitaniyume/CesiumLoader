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
    /// 全屏加载界面进度条上方的角色走路动画。
    ///
    /// 资源来自游戏自身的 Addressables: 走路动画是独立 key(<c>Hero&lt;角色&gt;_Walk_PC</c>,
    /// 移动端 <c>_Walk_Mobile</c>), 与皮肤立绘共用同一套角色皮肤表。
    /// 驱动方式: 隐身 <c>Animator + SpriteRenderer</c> 逐帧采样 → 同步到 uGUI <c>Image</c>
    /// (避免 3D SpriteRenderer 与 ScreenSpaceOverlay Canvas / URP 相机的层级冲突)。
    ///
    /// 候选池与抽签见 <see cref="BootMascotPool"/>; 抽签失败一律回退官方默认角色,
    /// 加载失败只写一条 Warn(不刷屏、不阻塞进游戏)。
    /// </summary>
    internal sealed class BootMascotPlayer : IDisposable
    {
        private const float MinDisplayHeightPx = 64f;
        private const float MaxDisplayHeightPx = 640f;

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
        private readonly BootOverlaySettings _settings;

        private bool _disposed;
        private bool _loadStarted;
        private bool _loadFinished;
        private bool _playing;
        private bool _loggedSyncError;
        private int _waitFrames;
        private object _loadHandle;

        private string[] _candidates;
        private int _candidateIndex;
        private long _candidateStartedMs;
        private string _currentKey;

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

        public BootMascotPlayer(object stageGroup, WidgetHandle imageHandle, BootOverlaySettings settings)
        {
            _stageGroup = stageGroup;
            _imageHandle = imageHandle;
            _settings = settings ?? new BootOverlaySettings();
        }

        /// <summary>当前正在(或曾经)播放的动画 key, 供日志/诊断读取。</summary>
        public string CurrentKey
        {
            get { return _currentKey; }
        }

        /// <summary>
        /// 开始加载: 按设置决定固定 key 还是抽签; 任何失败都静默回退。
        /// 池子还没就绪(后台解析中 / 等主线程兜底)时先不锁死 —— <see cref="Tick"/> 会在下一帧重试。
        /// </summary>
        public void StartLoad()
        {
            if (_disposed || _loadStarted) return;
            _loadStarted = true;

            try
            {
                BootMascotPool.Ensure();
                BeginIfPoolReady();
            }
            catch (Exception e)
            {
                _loadFinished = true;
                WarnOnce("角色动画加载失败: " + e.Message);
            }
        }

        /// <summary>池子可用(或已确定解析失败)时开始加载候选; 仍在解析则留给下一帧。</summary>
        private void BeginIfPoolReady()
        {
            if (_candidates != null) return;

            // fixed / off 模式不依赖池子, 直接进
            bool poolReady = BootMascotPool.Current != null;
            bool needsPool = string.Equals(_settings.MascotMode, "random", StringComparison.OrdinalIgnoreCase);
            if (needsPool && !poolReady && BootMascotPool.AwaitingRuntimeFallback) return;
            if (needsPool && !poolReady && _waitFrames < 180) { _waitFrames++; return; }

            _candidates = ResolveCandidates();
            _candidateIndex = -1;
            _candidateStartedMs = 0;
            AdvanceCandidate();
        }

        public void Tick(float dt)
        {
            if (_disposed) return;

            // 加载器目录里没有 catalog 缓存时, 池子要等主线程用游戏自己的地址解析器兜底;
            // 这一步必须在这里(主线程)做, 后台线程读不到游戏配表。
            if (!_loadFinished && _candidates == null)
            {
                if (BootMascotPool.AwaitingRuntimeFallback) BootMascotPool.UseRuntimePool();
                BeginIfPoolReady();
            }

            if (_loadStarted && !_loadFinished)
            {
                try { PollLoadHandle(); }
                catch (Exception e)
                {
                    _loadFinished = true;
                    WarnOnce("角色动画加载失败: " + e.Message);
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
            catch (Exception e)
            {
                if (!_loggedSyncError)
                {
                    _loggedSyncError = true;
                    WarnOnce("角色动画帧同步失败: " + e.Message);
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

        // =====================================================================
        // 候选与抽签
        // =====================================================================

        private string[] ResolveCandidates()
        {
            string mode = _settings.MascotMode;
            if (string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase))
                return new string[0];

            if (string.Equals(mode, "fixed", StringComparison.OrdinalIgnoreCase))
            {
                string fixedKey = string.IsNullOrWhiteSpace(_settings.MascotKey)
                    ? BootMascotPool.DefaultMascotKey
                    : _settings.MascotKey.Trim();
                return new[] { fixedKey };
            }

            // random: 抽一个; 抽到的若立即失败, 再补抽若干个, 最后兜底官方默认角色
            int attempts = Math.Max(1, _settings.MascotMaxAttempts);
            var list = new string[attempts + 1];
            for (int i = 0; i < attempts; i++)
            {
                list[i] = BootMascotPool.Pick(BootMascotState.ReadRecent(), _settings.MascotAvoidRecentCount);
            }
            list[attempts] = BootMascotPool.DefaultMascotKey;

            // 池子还没就绪(Pick 只会返回默认角色)时也留个痕: 这是"永远同一个角色"的头号原因
            if (BootMascotPool.Current == null)
            {
                WarnOnce("角色动画候选池为空, 本次固定使用官方默认角色");
            }

            // 去重(相邻重复没必要重试)
            var unique = new System.Collections.Generic.List<string>(list.Length);
            for (int i = 0; i < list.Length; i++)
            {
                string key = list[i];
                if (string.IsNullOrEmpty(key)) continue;
                if (unique.Contains(key)) continue;
                unique.Add(key);
            }
            return unique.ToArray();
        }

        private void AdvanceCandidate()
        {
            _candidateIndex++;
            if (_candidates == null || _candidateIndex >= _candidates.Length)
            {
                _loadFinished = true;
                ReleaseLoadHandleSafely();
                WarnOnce("角色动画加载失败: 没有可用的候选动画");
                return;
            }

            _currentKey = _candidates[_candidateIndex];
            _candidateStartedMs = NowMs();
            if (_candidateIndex > 0)
            {
                // 换候选说明前面抽到的不存在/加载失败 —— 这条必须留痕, 否则"永远同一个角色"无从排查
                WarnOnce("角色动画回退到候选 #" + _candidateIndex + ": " + _currentKey);
            }

            try
            {
                StartLoadCore(_currentKey);
            }
            catch (Exception e)
            {
                WarnOnce("角色动画加载失败(" + _currentKey + "): " + e.Message);
                ReleaseLoadHandleSafely();
                AdvanceCandidate();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void StartLoadCore(string key)
        {
            if (!EnsureTypes())
            {
                _loadFinished = true;
                WarnOnce("角色动画加载失败: 运行时缺少 Addressables / 动画类型");
                return;
            }

            ReleaseLoadHandleSafely();
            _loadHandle = _loadObjectMethod.Invoke(null, new object[] { key });
            if (_loadHandle == null)
            {
                ReleaseLoadHandleSafely();
                AdvanceCandidate();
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
            if (!isDone)
            {
                if (_candidateStartedMs > 0 && NowMs() - _candidateStartedMs >= _settings.MascotLoadTimeoutMs)
                {
                    ReleaseLoadHandleSafely();
                    AdvanceCandidate();
                }
                return;
            }

            object status = _handleStatusProp.GetValue(_loadHandle, null);
            bool succeeded = status != null && string.Equals(status.ToString(), "Succeeded", StringComparison.Ordinal);
            UnityEngine.Object result = succeeded ? _handleResultProp.GetValue(_loadHandle, null) as UnityEngine.Object : null;

            UnityEngine.Object clip = ExtractWalkClip(result);
            if (clip != null)
            {
                _loadFinished = true;
                BeginPlayback(clip);
                return;
            }

            ReleaseLoadHandleSafely();
            AdvanceCandidate();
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
            {
                WarnOnce("角色动画加载失败: 界面控件不可用");
                return;
            }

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
                WarnOnce("角色动画加载失败: 采样组件创建失败");
                return;
            }

            // 仅禁止 3D/URP 渲染提交, 保持 Renderer.enabled = true 让 Animator 稳定驱动 sprite 曲线
            sr.enabled = true;
            sr.forceRenderingOff = true;
            SetEnumByName(anim, "cullingMode", "AlwaysAnimate");
            SetEnumByName(anim, "updateMode", "UnscaledTime");
            WidgetService.SetMember(anim, "speed", _settings.MascotSpeed);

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
            if (!_playing)
            {
                UnityObject.SafeDestroy(go);
                _samplerGo = null;
                _samplerRenderer = null;
                _animator = null;
                WarnOnce("角色动画加载失败: 播放器创建失败");
                return;
            }

            BootMascotState.RememberPick(_currentKey);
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
                }

                ApplySpriteGeometry(sprite, _samplerRenderer.flipX);
            }

            if (_scaleInitialized && _stageGroup != null && _fadeElapsed < _settings.MascotFadeSeconds)
            {
                _fadeElapsed = Math.Min(_settings.MascotFadeSeconds, _fadeElapsed + dt);
                float alpha = _settings.MascotFadeSeconds <= 0f ? 1f : _fadeElapsed / _settings.MascotFadeSeconds;
                BootOverlayVisuals.SetCanvasGroupAlpha(_stageGroup, alpha);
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
                float targetHeight = Math.Max(MinDisplayHeightPx, Math.Min(MaxDisplayHeightPx, _settings.MascotHeightPx));
                _displayScale = targetHeight / rect.height;
                _basePivotY = pivotPx.y * _displayScale;
            }

            var rt = _imageHandle.Rect;
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(pivotPx.x / rect.width, pivotPx.y / rect.height);
            rt.sizeDelta = new Vector2(rect.width * _displayScale, rect.height * _displayScale);
            rt.anchoredPosition = new Vector2(0f, _basePivotY);
            // 原生走路精灵默认朝左; MascotFlip=true 时水平镜像, 让角色朝右行进
            bool mirrored = _settings.MascotFlip ? !flipX : flipX;
            rt.localScale = new Vector3(mirrored ? -1f : 1f, 1f, 1f);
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

                if (_loadObjectMethod == null) return false;

                Type handleType = _loadObjectMethod.ReturnType;
                _handleIsDoneProp = handleType.GetProperty("IsDone", BindingFlags.Public | BindingFlags.Instance);
                _handleStatusProp = handleType.GetProperty("Status", BindingFlags.Public | BindingFlags.Instance);
                _handleResultProp = handleType.GetProperty("Result", BindingFlags.Public | BindingFlags.Instance);
                _handleIsValidMethod = handleType.GetMethod("IsValid", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

                if (_handleIsDoneProp == null || _handleStatusProp == null || _handleResultProp == null)
                    return false;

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
                return _reflectionReady;
            }
            catch
            {
                _reflectionReady = false;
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

        private static long NowMs()
        {
            return DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        }

        private void WarnOnce(string message)
        {
            WarnOnceCore(message);
        }

        private static readonly object _warnLock = new object();
        private static string _lastWarn;

        private static void WarnOnceCore(string message)
        {
            lock (_warnLock)
            {
                if (string.Equals(_lastWarn, message, StringComparison.Ordinal)) return;
                _lastWarn = message;
            }
            try { SdkLog.Warn("BOOTUI", message); } catch { }
        }
    }
}
