using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;
using Core.Scene;
using Core.Unit;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责执行 CharacterAnim 规则上的声明式 HitCues / FrameEvents 打击反馈：
    /// 1) 内容包多段音效（AudioService.LoadAudioFile + PlayOneShot / PlayVoice，Windows & Android 通用）；
    /// 2) 对手 BattleActor.PlayHit() 受击动作；
    /// 3) 零位置漂移的对手根节点增量击退/抖动、SpriteRenderer 受击闪色与 PKMainCamera 增量微震：
    ///    所有视觉偏移与染色均采用「帧末 onBeforeRender 施加增量 / 帧首 OnUpdate 还原」机制，
    ///    天然兼容 CinemachineBrain 与 PlayableDirector/Animator，且在动作或战斗结束时完整归零。
    /// </summary>
    internal sealed class BattleHitCueFeedback : IDisposable
    {
        private readonly ModLogger _log;
        private readonly Dictionary<string, object> _sfxClipCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _failedSfxKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 对手击退状态
        private bool _kbActive;
        private float _kbElapsed;
        private float _kbDuration;
        private float _kbAmplitude;
        private float _kbDirection = 1f;
        private Transform _kbTarget;
        private Vector3 _desiredVictimOffset;
        private Transform _appliedVictimTransform;
        private Vector3 _appliedVictimOffset;

        // 对手受击闪色状态
        private bool _flashActive;
        private float _flashElapsed;
        private float _flashDuration;
        private float _flashR;
        private float _flashG;
        private float _flashB;
        private SpriteRenderer _flashTarget;
        private float _desiredFlashStrength;
        private SpriteRenderer _appliedFlashRenderer;
        private Color _appliedFlashOrigColor;
        private bool _appliedFlashActive;

        // PK 镜头微震状态
        private bool _shakeActive;
        private float _shakeElapsed;
        private float _shakeDuration;
        private float _shakeAmplitude;
        private int _shakeSeed;
        private Transform _shakeTarget;
        private Vector3 _desiredCamOffset;
        private Transform _appliedCamTransform;
        private Vector3 _appliedCamOffset;

        private double _lastStepWallSec;
        private bool _triggeredVisualThisFrame;

        public BattleHitCueFeedback(ModLogger log)
        {
            _log = log;
        }

        /// <summary>是否有正在进行或已施加的视觉反馈。</summary>
        public bool HasPendingVisualState =>
            _kbActive || _flashActive || _shakeActive
            || _appliedVictimOffset.sqrMagnitude > 1e-10f
            || _appliedCamOffset.sqrMagnitude > 1e-10f
            || _appliedFlashActive;

        /// <summary>
        /// 在每帧 OnUpdate 顶部（早于 CinemachineBrain / PlayableDirector / Animator）撤回上一帧渲染前施加的增量偏移与闪色，
        /// 保证零位置漂移、零原色污染。
        /// </summary>
        public void RestoreBeforeUpdate()
        {
            RestoreVictimOffsetNow();
            RestoreCameraOffsetNow();
            RestoreVictimFlashNow();
        }

        /// <summary>触发单条已到达时间点的 HitCue。</summary>
        public void TriggerCue(
            CompiledAnimHitCue cue,
            LoadedContentPack pack,
            Component actorComp,
            BattleAnimRole actorRole,
            bool isBattleActor)
        {
            if (cue.HasSfx && pack?.Source != null)
            {
                PlayPackSfx(pack, cue.SfxPath, cue.Volume, cue.IsVoiceChannel);
            }

            if (!isBattleActor) return;
            if (!cue.VictimPlayHit && !cue.HasKnockback && !cue.VictimFlash && !cue.HasCameraShake) return;

            var director = GetActiveBattleDirector();
            if (director == null) return;

            BattleActor opponent = ResolveOpponent(director, actorComp, actorRole);

            if (cue.VictimPlayHit && IsOpponentHittable(opponent))
            {
                PlayBattleActorHitSafe(opponent);
            }

            if (cue.HasKnockback && IsUnityObjectAlive(opponent) && IsGameObjectActiveSafe(opponent.gameObject))
            {
                Transform oppTr = GetTransformSafe(opponent);
                if (IsUnityObjectAlive(oppTr))
                {
                    Transform actTr = IsUnityObjectAlive(actorComp) ? GetTransformSafe(actorComp) : null;
                    float dir = IsUnityObjectAlive(actTr)
                        ? AnimHitCueLogic.ResolveKnockbackDirection(GetPositionSafe(oppTr).x, GetPositionSafe(actTr).x)
                        : 1.0f;

                    if (_appliedVictimTransform != null && !ReferenceEquals(_appliedVictimTransform, oppTr))
                        RestoreVictimOffsetNow();

                    _kbTarget = oppTr;
                    _kbActive = true;
                    _kbElapsed = 0f;
                    _kbDuration = cue.KnockbackDurationSec;
                    _kbAmplitude = cue.VictimKnockback;
                    _kbDirection = dir;
                    _triggeredVisualThisFrame = true;
                }
            }

            if (cue.VictimFlash && IsUnityObjectAlive(opponent) && IsUnityObjectAlive(opponent.actorRenderer) && IsGameObjectActiveSafe(opponent.gameObject))
            {
                SpriteRenderer sr = GetSpriteRendererSafe(opponent.actorRenderer);
                if (IsUnityObjectAlive(sr))
                {
                    if (_appliedFlashActive && !ReferenceEquals(_appliedFlashRenderer, sr))
                        RestoreVictimFlashNow();

                    _flashTarget = sr;
                    _flashActive = true;
                    _flashElapsed = 0f;
                    _flashDuration = cue.FlashDurationSec;
                    _flashR = cue.FlashR;
                    _flashG = cue.FlashG;
                    _flashB = cue.FlashB;
                    _triggeredVisualThisFrame = true;
                }
            }

            if (cue.HasCameraShake)
            {
                Camera pkCam = IsUnityObjectAlive(director.PKCamera) ? director.PKCamera.PKMainCamera : null;
                Transform camTr = IsUnityObjectAlive(pkCam) ? GetTransformSafe(pkCam) : null;
                if (IsUnityObjectAlive(camTr))
                {
                    if (_appliedCamTransform != null && !ReferenceEquals(_appliedCamTransform, camTr))
                        RestoreCameraOffsetNow();

                    float nextAmp = cue.CameraShake;
                    if (_shakeActive && _shakeDuration > 0f)
                    {
                        float remainRatio = Math.Max(0f, 1f - _shakeElapsed / _shakeDuration);
                        float currentRemainAmp = _shakeAmplitude * remainRatio * remainRatio;
                        if (currentRemainAmp > nextAmp)
                            nextAmp = currentRemainAmp;
                    }

                    _shakeTarget = camTr;
                    _shakeActive = true;
                    _shakeElapsed = 0f;
                    _shakeDuration = cue.ShakeDurationSec;
                    _shakeAmplitude = nextAmp;
                    _shakeSeed++;
                    _triggeredVisualThisFrame = true;
                }
            }
        }

        /// <summary>在每帧 OnLateUpdate（ApplyAllActors 之后）按真实墙钟推进活跃反馈并计算本帧目标偏移与闪色强度。</summary>
        public void StepFrame(double wallNow)
        {
            float dt = 0f;
            if (_lastStepWallSec > 0.0)
            {
                double rawDt = wallNow - _lastStepWallSec;
                if (rawDt > 0.0)
                    dt = (float)Math.Min(rawDt, 0.25);
            }
            _lastStepWallSec = wallNow;

            if (_triggeredVisualThisFrame && dt <= 0f)
                dt = 0.016f;
            _triggeredVisualThisFrame = false;

            if (!_kbActive && !_flashActive && !_shakeActive)
            {
                _desiredVictimOffset = Vector3.zero;
                _desiredCamOffset = Vector3.zero;
                _desiredFlashStrength = 0f;
                return;
            }

            if (GetActiveBattleDirector() == null)
            {
                ResetAllFeedback();
                return;
            }

            if (_kbActive)
            {
                _kbElapsed += dt;
                if (_kbElapsed >= _kbDuration || !IsUnityObjectAlive(_kbTarget))
                {
                    _kbActive = false;
                    _kbTarget = null;
                    _desiredVictimOffset = Vector3.zero;
                }
                else
                {
                    AnimHitCueLogic.EvaluateKnockbackOffset(_kbElapsed, _kbDuration, _kbAmplitude, _kbDirection, out float dx, out float dy);
                    _desiredVictimOffset = new Vector3(dx, dy, 0f);
                }
            }
            else
            {
                _desiredVictimOffset = Vector3.zero;
            }

            if (_flashActive)
            {
                _flashElapsed += dt;
                if (_flashElapsed >= _flashDuration || !IsUnityObjectAlive(_flashTarget))
                {
                    _flashActive = false;
                    _flashTarget = null;
                    _desiredFlashStrength = 0f;
                }
                else
                {
                    _desiredFlashStrength = AnimHitCueLogic.EvaluateFlashStrength(_flashElapsed, _flashDuration);
                }
            }
            else
            {
                _desiredFlashStrength = 0f;
            }

            if (_shakeActive)
            {
                _shakeElapsed += dt;
                if (_shakeElapsed >= _shakeDuration || !IsUnityObjectAlive(_shakeTarget))
                {
                    _shakeActive = false;
                    _shakeTarget = null;
                    _desiredCamOffset = Vector3.zero;
                }
                else
                {
                    AnimHitCueLogic.EvaluateCameraShakeOffset(_shakeElapsed, _shakeDuration, _shakeAmplitude, _shakeSeed, out float dx, out float dy);
                    _desiredCamOffset = new Vector3(dx, dy, 0f);
                }
            }
            else
            {
                _desiredCamOffset = Vector3.zero;
            }
        }

        /// <summary>
        /// 在 Application.onBeforeRender（晚于 CinemachineBrain 与全部 Animator/Timeline）施加本帧增量位移与闪色。
        /// 内部按 delta 施加，即使同帧多次触发 onBeforeRender 也不会重复叠加。
        /// </summary>
        public void ApplyPreRenderEffects()
        {
            if (_desiredVictimOffset.sqrMagnitude > 1e-10f && IsUnityObjectAlive(_kbTarget))
            {
                if (_appliedVictimTransform != null && !ReferenceEquals(_appliedVictimTransform, _kbTarget))
                    RestoreVictimOffsetNow();

                Vector3 delta = _desiredVictimOffset - _appliedVictimOffset;
                if (delta.sqrMagnitude > 1e-10f)
                {
                    AddPositionSafe(_kbTarget, delta);
                    _appliedVictimOffset = _desiredVictimOffset;
                    _appliedVictimTransform = _kbTarget;
                }
            }
            else if (_appliedVictimOffset.sqrMagnitude > 1e-10f)
            {
                RestoreVictimOffsetNow();
            }

            if (_desiredCamOffset.sqrMagnitude > 1e-10f && IsUnityObjectAlive(_shakeTarget))
            {
                if (_appliedCamTransform != null && !ReferenceEquals(_appliedCamTransform, _shakeTarget))
                    RestoreCameraOffsetNow();

                Vector3 delta = _desiredCamOffset - _appliedCamOffset;
                if (delta.sqrMagnitude > 1e-10f)
                {
                    AddPositionSafe(_shakeTarget, delta);
                    _appliedCamOffset = _desiredCamOffset;
                    _appliedCamTransform = _shakeTarget;
                }
            }
            else if (_appliedCamOffset.sqrMagnitude > 1e-10f)
            {
                RestoreCameraOffsetNow();
            }

            if (_desiredFlashStrength > 1e-4f && IsUnityObjectAlive(_flashTarget))
            {
                if (_appliedFlashActive && !ReferenceEquals(_appliedFlashRenderer, _flashTarget))
                    RestoreVictimFlashNow();

                if (!_appliedFlashActive)
                {
                    _appliedFlashOrigColor = GetSpriteColorSafe(_flashTarget);
                    _appliedFlashRenderer = _flashTarget;
                    _appliedFlashActive = true;
                }

                var flashTint = new Color(_flashR, _flashG, _flashB, _appliedFlashOrigColor.a);
                SetSpriteColorSafe(_flashTarget, Color.Lerp(_appliedFlashOrigColor, flashTint, _desiredFlashStrength));
            }
            else if (_appliedFlashActive)
            {
                RestoreVictimFlashNow();
            }
        }

        /// <summary>立即还原所有已施加的位移与闪色并清空全部活跃状态（退战/换人/切场/卸载时调用）。</summary>
        public void ResetAllFeedback()
        {
            RestoreBeforeUpdate();

            _kbActive = false;
            _kbElapsed = 0f;
            _kbTarget = null;
            _desiredVictimOffset = Vector3.zero;

            _flashActive = false;
            _flashElapsed = 0f;
            _flashTarget = null;
            _desiredFlashStrength = 0f;

            _shakeActive = false;
            _shakeElapsed = 0f;
            _shakeTarget = null;
            _desiredCamOffset = Vector3.zero;
            _triggeredVisualThisFrame = false;
        }

        public void Dispose()
        {
            ResetAllFeedback();
            _sfxClipCache.Clear();
            _failedSfxKeys.Clear();
            _lastStepWallSec = 0.0;
        }

        private void RestoreVictimOffsetNow()
        {
            if (_appliedVictimOffset.sqrMagnitude > 1e-10f)
            {
                if (IsUnityObjectAlive(_appliedVictimTransform))
                    AddPositionSafe(_appliedVictimTransform, -_appliedVictimOffset);
                _appliedVictimOffset = Vector3.zero;
            }
            _appliedVictimTransform = null;
        }

        private void RestoreCameraOffsetNow()
        {
            if (_appliedCamOffset.sqrMagnitude > 1e-10f)
            {
                if (IsUnityObjectAlive(_appliedCamTransform))
                    AddPositionSafe(_appliedCamTransform, -_appliedCamOffset);
                _appliedCamOffset = Vector3.zero;
            }
            _appliedCamTransform = null;
        }

        private void RestoreVictimFlashNow()
        {
            if (_appliedFlashActive)
            {
                if (IsUnityObjectAlive(_appliedFlashRenderer))
                    SetSpriteColorSafe(_appliedFlashRenderer, _appliedFlashOrigColor);
                _appliedFlashActive = false;
            }
            _appliedFlashRenderer = null;
        }

        private void PlayPackSfx(LoadedContentPack pack, string sfxPath, float volume, bool isVoice)
        {
            var channel = isVoice ? AudioChannel.Voice : AudioChannel.Sfx;
            string cacheKey = (pack.Manifest?.Id ?? "") + "\n" + (isVoice ? "V\n" : "S\n") + sfxPath;
            if (_failedSfxKeys.Contains(cacheKey)) return;

            if (!_sfxClipCache.TryGetValue(cacheKey, out object clip))
            {
                try
                {
                    if (!pack.Source.Exists(sfxPath))
                    {
                        _failedSfxKeys.Add(cacheKey);
                        _log.Warn($"HitCue 音效文件不存在 ({pack.Manifest?.Id}): {sfxPath}");
                        return;
                    }

                    string physicalPath = pack.Source.TryGetPhysicalPath(sfxPath);
                    if (!string.IsNullOrEmpty(physicalPath))
                    {
                        clip = AudioService.LoadAudioFile(physicalPath, channel);
                    }
                    else if (sfxPath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] wavBytes = pack.Source.ReadBytes(sfxPath);
                        clip = AudioService.LoadWav(wavBytes, (pack.Manifest?.Id ?? "pack") + "_cue_" + sfxPath);
                    }

                    if (clip == null)
                    {
                        _failedSfxKeys.Add(cacheKey);
                        _log.Warn($"HitCue 音效加载返回空句柄 ({pack.Manifest?.Id}): {sfxPath}");
                        return;
                    }
                    _sfxClipCache[cacheKey] = clip;
                }
                catch (Exception ex)
                {
                    _failedSfxKeys.Add(cacheKey);
                    _log.Warn($"HitCue 音效加载失败 ({sfxPath}): {ex.Message}");
                    return;
                }
            }

            try
            {
                if (isVoice)
                    AudioService.PlayVoice(clip, volume);
                else
                    AudioService.PlayOneShot(clip, volume, AudioChannel.Sfx);
            }
            catch (Exception ex)
            {
                _log.Warn($"HitCue 音效播放失败 ({sfxPath}): {ex.Message}");
            }
        }

        private static BattleShowDirector GetActiveBattleDirector()
        {
            try
            {
                var sceneCtrl = BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return null;
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director) || !IsGameObjectActiveSafe(director.gameObject)) return null;
                return director;
            }
            catch
            {
                return null;
            }
        }

        private static BattleActor ResolveOpponent(BattleShowDirector director, Component actorComp, BattleAnimRole actorRole)
        {
            if (actorRole == BattleAnimRole.Attacker) return director.victim;
            if (actorRole == BattleAnimRole.Defender) return director.attacker;
            if (ReferenceEquals(actorComp, director.attacker) || ReferenceEquals(actorComp, director.ChainAttacker))
                return director.victim;
            if (ReferenceEquals(actorComp, director.victim))
                return director.attacker;
            return null;
        }

        private static bool IsOpponentHittable(BattleActor opponent)
        {
            if (!IsUnityObjectAlive(opponent) || !IsGameObjectActiveSafe(opponent.gameObject))
                return false;

            if (IsUnityObjectAlive(opponent.actorRenderer))
            {
                var sr = GetSpriteRendererSafe(opponent.actorRenderer);
                if (IsUnityObjectAlive(sr))
                {
                    var sprite = GetRendererSpriteSafe(sr);
                    if (IsUnityObjectAlive(sprite))
                    {
                        string spriteName = GetObjectNameSafe(sprite);
                        CharacterAnimLogic.ParseSpriteName(spriteName, out string oppAction, out _);
                        if (BattleAnimTriggerLogic.IsBattleTerminalAction(oppAction))
                            return false;
                    }
                }
            }
            return true;
        }

        // =====================================================================
        // Unity ECall 隔离辅助（遵循 CESIUM004，NoInlining 不含 try/catch）
        // =====================================================================

        private static void PlayBattleActorHitSafe(BattleActor actor)
        {
            try { PlayBattleActorHitRaw(actor); }
            catch { }
        }

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        private static Transform GetTransformSafe(Component comp)
        {
            try { return GetTransformRaw(comp); }
            catch { return null; }
        }

        private static Vector3 GetPositionSafe(Transform tr)
        {
            try { return GetPositionRaw(tr); }
            catch { return Vector3.zero; }
        }

        private static void AddPositionSafe(Transform tr, Vector3 delta)
        {
            try { AddPositionRaw(tr, delta); }
            catch { }
        }

        private static SpriteRenderer GetSpriteRendererSafe(GameObject go)
        {
            try { return GetSpriteRendererRaw(go); }
            catch { return null; }
        }

        private static Sprite GetRendererSpriteSafe(SpriteRenderer sr)
        {
            try { return GetRendererSpriteRaw(sr); }
            catch { return null; }
        }

        private static string GetObjectNameSafe(UnityEngine.Object obj)
        {
            try { return GetObjectNameRaw(obj) ?? ""; }
            catch { return ""; }
        }

        private static Color GetSpriteColorSafe(SpriteRenderer sr)
        {
            try { return GetSpriteColorRaw(sr); }
            catch { return Color.white; }
        }

        private static void SetSpriteColorSafe(SpriteRenderer sr, Color color)
        {
            try { SetSpriteColorRaw(sr, color); }
            catch { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void PlayBattleActorHitRaw(BattleActor actor) => actor.PlayHit().Forget();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Transform GetTransformRaw(Component comp) => comp.transform;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector3 GetPositionRaw(Transform tr) => tr.position;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddPositionRaw(Transform tr, Vector3 delta) => tr.position += delta;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer GetSpriteRendererRaw(GameObject go) => go.GetComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite GetRendererSpriteRaw(SpriteRenderer sr) => sr.sprite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetObjectNameRaw(UnityEngine.Object obj) => obj.name;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Color GetSpriteColorRaw(SpriteRenderer sr) => sr.color;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void SetSpriteColorRaw(SpriteRenderer sr, Color color) => sr.color = color;
    }
}
