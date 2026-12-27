using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>
    /// 顶层战斗闪图（Foreground: true）的纯逻辑辅助（无 Unity 依赖）：
    /// 1) ForegroundVideoGuard：单次攻击内防重复触发掐断当前闪图，并在攻守切换/反击/新战斗时自动重置；
    /// 2) ForegroundVideoTransition：首尾 50ms / 100ms 缩放淡入淡出曲线与剩余时长估算。
    /// </summary>
    public sealed class ForegroundVideoGuard
    {
        private readonly HashSet<string> _triggeredKeysInAttack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int _attackEpoch;
        private long _lastAttackerId;
        private long _lastDefenderId;
        private bool _directorWasActive;

        public int AttackEpoch => _attackEpoch;

        /// <summary>同步战斗台活跃状态与攻守双方 ID；攻守切换、反击或战斗台关闭重开时推进攻击代次并清空去重记录。</summary>
        public bool SyncBattleState(bool directorActive, long attackerId, long defenderId)
        {
            if (!directorActive)
            {
                if (_directorWasActive)
                {
                    _directorWasActive = false;
                    _lastAttackerId = 0;
                    _lastDefenderId = 0;
                    _triggeredKeysInAttack.Clear();
                    _attackEpoch++;
                    return true;
                }
                return false;
            }

            if (!_directorWasActive || attackerId != _lastAttackerId || defenderId != _lastDefenderId)
            {
                _directorWasActive = true;
                _lastAttackerId = attackerId;
                _lastDefenderId = defenderId;
                _triggeredKeysInAttack.Clear();
                _attackEpoch++;
                return true;
            }

            return false;
        }

        /// <summary>手动开启新攻击轮次（例如收到新 BattleUpdate 或 BattleDice）。</summary>
        public void BeginNewAttackEpoch()
        {
            _triggeredKeysInAttack.Clear();
            _attackEpoch++;
        }

        /// <summary>
        /// 判定是否允许本次顶层闪图触发进入播放/等待队列：
        /// - 当 dedupePerAttack=true 或 oncePerAttack=true 时，若当前已有顶层闪图正在播放或等待阶段动作播完，拒绝任何后续触发以避免掐断；
        /// - 当 oncePerAttack=true 时，同一攻击代次内只要已触发过任一顶层闪图（哪怕是不同 Key，如 VFight_307_00_01 → 02），后续触发一律吞掉；
        /// - 当 dedupePerAttack=true 时，同一攻击代次内相同 videoKey 已触发过一次也会拒绝重复触发。
        /// </summary>
        public bool TryAcceptTrigger(
            string videoKey,
            bool dedupePerAttack,
            bool isCurrentlyActiveOrPending,
            bool oncePerAttack = false)
        {
            if (string.IsNullOrEmpty(videoKey)) return false;
            if (isCurrentlyActiveOrPending && (dedupePerAttack || oncePerAttack)) return false;
            if (oncePerAttack && _triggeredKeysInAttack.Count > 0) return false;
            if (dedupePerAttack && _triggeredKeysInAttack.Contains(videoKey)) return false;
            _triggeredKeysInAttack.Add(videoKey);
            return true;
        }

        public void Reset()
        {
            _triggeredKeysInAttack.Clear();
            _directorWasActive = false;
            _lastAttackerId = 0;
            _lastDefenderId = 0;
            _attackEpoch++;
        }
    }

    /// <summary>顶层闪图首尾淡入淡出与微缩放计算（纯数学，无 Unity 依赖）。</summary>
    public static class ForegroundVideoTransition
    {
        public const int DefaultFadeInMs = 50;
        public const int DefaultFadeOutMs = 100;
        public const float DefaultFadeInScale = 1.06f;
        public const float DefaultFadeOutScale = 1.04f;
        public const float DefaultMaxWaitSec = 4.0f;

        /// <summary>
        /// 统一解析时间缩放开关：UseUnscaledTime 优先，其次 RespectTimeScale，其次 RespectBattleSpeed，缺省回退 defaultValue。
        /// </summary>
        public static bool ResolveRespectTimeScale(
            bool? useUnscaledTime,
            bool? respectTimeScale,
            bool? respectBattleSpeed,
            bool defaultValue)
        {
            if (useUnscaledTime.HasValue) return !useUnscaledTime.Value;
            if (respectTimeScale.HasValue) return respectTimeScale.Value;
            if (respectBattleSpeed.HasValue) return respectBattleSpeed.Value;
            return defaultValue;
        }

        /// <summary>解析淡入/淡出时长（优先毫秒字段，其次秒字段，最后默认值；负数按 0 处理）。</summary>
        public static int ResolveFadeDurationMs(int? ms, float? sec, int defaultMs)
        {
            if (ms.HasValue) return ms.Value < 0 ? 0 : ms.Value;
            if (sec.HasValue)
            {
                float s = sec.Value;
                if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0f) return 0;
                return (int)Math.Round(s * 1000.0);
            }
            return defaultMs < 0 ? 0 : defaultMs;
        }

        /// <summary>解析 WaitForPhaseAnim 超时上限（秒），非法或非正数回退默认值。</summary>
        public static double ResolveMaxWaitSec(float? configuredSec)
        {
            if (configuredSec.HasValue
                && !float.IsNaN(configuredSec.Value)
                && !float.IsInfinity(configuredSec.Value)
                && configuredSec.Value > 0f)
            {
                return Math.Min(configuredSec.Value, 30.0);
            }
            return DefaultMaxWaitSec;
        }

        /// <summary>估算 CRI 视频当前剩余播放时长（毫秒）；信息无效返回 -1。</summary>
        public static double EstimateRemainingMs(int currentFrameNo, uint totalFrames, uint framerateN, uint framerateD, float playbackSpeed)
        {
            if (totalFrames == 0 || framerateN == 0 || framerateD == 0 || currentFrameNo < 0)
                return -1.0;
            double fps = (double)framerateN / framerateD;
            if (fps <= 0.01 || double.IsNaN(fps) || double.IsInfinity(fps))
                return -1.0;

            long remainingFrames = (long)totalFrames - 1L - currentFrameNo;
            if (remainingFrames <= 0) return 0.0;

            double speed = playbackSpeed > 0.05f && !float.IsNaN(playbackSpeed) && !float.IsInfinity(playbackSpeed)
                ? playbackSpeed
                : 1.0;
            return (remainingFrames / fps) * 1000.0 / speed;
        }

        /// <summary>计算淡入阶段（0..fadeInMs）的透明度与中心缩放倍率（EaseOutQuad）。</summary>
        public static void ComputeFadeIn(
            double elapsedMs,
            int fadeInMs,
            float startScale,
            out float alpha,
            out float scale)
        {
            if (fadeInMs <= 0 || elapsedMs >= fadeInMs)
            {
                alpha = 1f;
                scale = 1f;
                return;
            }

            double t = elapsedMs <= 0.0 ? 0.0 : elapsedMs / fadeInMs;
            double inv = 1.0 - t;
            double eased = 1.0 - inv * inv; // EaseOutQuad
            alpha = (float)t;
            float safeStart = startScale > 0.1f && !float.IsNaN(startScale) ? startScale : 1f;
            scale = (float)(safeStart + (1.0 - safeStart) * eased);
        }

        /// <summary>计算淡出阶段（0..fadeOutMs）的透明度与中心缩放倍率（EaseInQuad），并返回是否已完全淡出。</summary>
        public static bool ComputeFadeOut(
            double fadeOutElapsedMs,
            int fadeOutMs,
            float endScale,
            out float alpha,
            out float scale)
        {
            float safeEnd = endScale > 0.1f && !float.IsNaN(endScale) ? endScale : 1f;
            if (fadeOutMs <= 0 || fadeOutElapsedMs >= fadeOutMs)
            {
                alpha = 0f;
                scale = safeEnd;
                return true;
            }

            double t = fadeOutElapsedMs <= 0.0 ? 0.0 : fadeOutElapsedMs / fadeOutMs;
            double eased = t * t; // EaseInQuad
            alpha = (float)(1.0 - t);
            scale = (float)(1.0 + (safeEnd - 1.0) * eased);
            return false;
        }
    }
}
