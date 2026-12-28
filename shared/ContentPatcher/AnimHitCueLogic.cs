using System;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>归一化后的单条动作打击反馈节点（无 Unity 依赖，供运行时与单元测试共用）。</summary>
    public readonly struct CompiledAnimHitCue
    {
        public double TimeSec { get; }
        public string SfxPath { get; }
        public float Volume { get; }
        public bool IsVoiceChannel { get; }
        public bool VictimPlayHit { get; }
        public float VictimKnockback { get; }
        public float KnockbackDurationSec { get; }
        public bool VictimFlash { get; }
        public float FlashR { get; }
        public float FlashG { get; }
        public float FlashB { get; }
        public float FlashDurationSec { get; }
        public float CameraShake { get; }
        public float ShakeDurationSec { get; }

        public bool HasSfx => !string.IsNullOrEmpty(SfxPath) && Volume > 0f;
        public bool HasKnockback => Math.Abs(VictimKnockback) > 1e-4f;
        public bool HasCameraShake => CameraShake > 1e-4f;
        public bool HasAnyEffect => HasSfx || VictimPlayHit || HasKnockback || VictimFlash || HasCameraShake;

        public CompiledAnimHitCue(
            double timeSec,
            string sfxPath,
            float volume,
            bool isVoiceChannel,
            bool victimPlayHit,
            float victimKnockback,
            float knockbackDurationSec,
            bool victimFlash,
            float flashR,
            float flashG,
            float flashB,
            float flashDurationSec,
            float cameraShake,
            float shakeDurationSec)
        {
            TimeSec = timeSec;
            SfxPath = sfxPath ?? "";
            Volume = volume;
            IsVoiceChannel = isVoiceChannel;
            VictimPlayHit = victimPlayHit;
            VictimKnockback = victimKnockback;
            KnockbackDurationSec = knockbackDurationSec;
            VictimFlash = victimFlash;
            FlashR = flashR;
            FlashG = flashG;
            FlashB = flashB;
            FlashDurationSec = flashDurationSec;
            CameraShake = cameraShake;
            ShakeDurationSec = shakeDurationSec;
        }
    }

    /// <summary>
    /// CharacterAnim 打击反馈（HitCues / FrameEvents）的纯逻辑引擎：
    /// 负责节点编译排序、时间轴触发判定（含非循环与循环动作）、击退/闪色/镜头微震曲线求值与颜色解析。
    /// </summary>
    public static class AnimHitCueLogic
    {
        public const float DefaultKnockbackDurationSec = 0.22f;
        public const float DefaultFlashDurationSec = 0.14f;
        public const float DefaultShakeDurationSec = 0.16f;
        public const float DefaultFlashR = 1.0f;
        public const float DefaultFlashG = 0.40f;
        public const float DefaultFlashB = 0.40f;

        private const float MinEffectDurationSec = 0.03f;
        private const float MaxKnockbackDurationSec = 1.5f;
        private const float MaxFlashDurationSec = 1.0f;
        private const float MaxShakeDurationSec = 1.0f;
        private const float MaxKnockbackMagnitude = 5.0f;
        private const float MaxCameraShakeMagnitude = 2.0f;
        private const float MaxVolume = 2.0f;

        private readonly struct IndexedCue
        {
            public readonly int Order;
            public readonly CompiledAnimHitCue Cue;

            public IndexedCue(int order, CompiledAnimHitCue cue)
            {
                Order = order;
                Cue = cue;
            }
        }

        /// <summary>
        /// 合并并规范化 HitCues 与 FrameEvents，按触发时间升序稳定排序（同时间点保留声明顺序）。
        /// </summary>
        public static List<CompiledAnimHitCue> CompileCues(
            IList<AnimHitCueEntry> hitCues,
            IList<AnimHitCueEntry> frameEvents,
            float fps,
            Action<string> onWarning = null)
        {
            int rawTotal = (hitCues?.Count ?? 0) + (frameEvents?.Count ?? 0);
            if (rawTotal == 0) return null;

            double safeFps = fps > 0f && !float.IsNaN(fps) && !float.IsInfinity(fps) ? fps : 30.0;
            var indexed = new List<IndexedCue>(rawTotal);
            int order = 0;

            CompileList(hitCues, safeFps, indexed, ref order, onWarning);
            CompileList(frameEvents, safeFps, indexed, ref order, onWarning);

            if (indexed.Count == 0) return null;

            indexed.Sort((a, b) =>
            {
                int cmp = a.Cue.TimeSec.CompareTo(b.Cue.TimeSec);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });

            var result = new List<CompiledAnimHitCue>(indexed.Count);
            for (int i = 0; i < indexed.Count; i++)
                result.Add(indexed[i].Cue);
            return result;
        }

        private static void CompileList(
            IList<AnimHitCueEntry> list,
            double safeFps,
            List<IndexedCue> output,
            ref int order,
            Action<string> onWarning)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var raw = list[i];
                if (raw == null) continue;

                double timeSec;
                if (raw.TimeSec.HasValue)
                {
                    double t = raw.TimeSec.Value;
                    if (double.IsNaN(t) || double.IsInfinity(t) || t < 0.0)
                    {
                        onWarning?.Invoke($"HitCue TimeSec 非法，已跳过: {t}");
                        continue;
                    }
                    timeSec = t;
                }
                else if (raw.Frame.HasValue)
                {
                    int f = raw.Frame.Value;
                    if (f < 0)
                    {
                        onWarning?.Invoke($"HitCue Frame 不能为负，已跳过: {f}");
                        continue;
                    }
                    timeSec = f / safeFps;
                }
                else
                {
                    timeSec = 0.0;
                }

                string sfxPath = "";
                if (!string.IsNullOrWhiteSpace(raw.Sfx))
                {
                    try
                    {
                        sfxPath = ContentPackRules.NormalizeRelativePath(raw.Sfx);
                    }
                    catch (ArgumentException ex)
                    {
                        onWarning?.Invoke($"HitCue Sfx 路径非法，已忽略音效 ({raw.Sfx}): {ex.Message}");
                    }
                }

                float volume = raw.Volume.HasValue
                    ? ClampFinite(raw.Volume.Value, 0f, MaxVolume, 1.0f)
                    : 1.0f;
                bool isVoice = string.Equals((raw.Channel ?? "").Trim(), "Voice", StringComparison.OrdinalIgnoreCase);

                float knockback = ClampFinite(raw.VictimKnockback, -MaxKnockbackMagnitude, MaxKnockbackMagnitude, 0f);
                float kbDur = raw.KnockbackDuration.HasValue && raw.KnockbackDuration.Value > 0f
                    ? ClampFinite(raw.KnockbackDuration.Value, MinEffectDurationSec, MaxKnockbackDurationSec, DefaultKnockbackDurationSec)
                    : DefaultKnockbackDurationSec;

                float flashR = DefaultFlashR;
                float flashG = DefaultFlashG;
                float flashB = DefaultFlashB;
                if (!string.IsNullOrWhiteSpace(raw.FlashColor))
                {
                    if (!TryParseHexColor(raw.FlashColor, out flashR, out flashG, out flashB))
                    {
                        onWarning?.Invoke($"HitCue FlashColor 格式非法，回退默认受击色 ({raw.FlashColor})");
                        flashR = DefaultFlashR;
                        flashG = DefaultFlashG;
                        flashB = DefaultFlashB;
                    }
                }
                float flashDur = raw.FlashDuration.HasValue && raw.FlashDuration.Value > 0f
                    ? ClampFinite(raw.FlashDuration.Value, MinEffectDurationSec, MaxFlashDurationSec, DefaultFlashDurationSec)
                    : DefaultFlashDurationSec;

                float rawShake = ClampFinite(raw.CameraShake, -MaxCameraShakeMagnitude, MaxCameraShakeMagnitude, 0f);
                float shake = Math.Abs(rawShake);
                float shakeDur = raw.ShakeDuration.HasValue && raw.ShakeDuration.Value > 0f
                    ? ClampFinite(raw.ShakeDuration.Value, MinEffectDurationSec, MaxShakeDurationSec, DefaultShakeDurationSec)
                    : DefaultShakeDurationSec;

                var compiled = new CompiledAnimHitCue(
                    timeSec,
                    sfxPath,
                    volume,
                    isVoice,
                    raw.VictimPlayHit,
                    knockback,
                    kbDur,
                    raw.VictimFlash,
                    flashR,
                    flashG,
                    flashB,
                    flashDur,
                    shake,
                    shakeDur);

                if (compiled.HasAnyEffect)
                    output.Add(new IndexedCue(order++, compiled));
            }
        }

        /// <summary>
        /// 收集 (previousElapsedSec, currentElapsedSec] 窗口内到达的所有节点。
        /// 首次播放传入 previousElapsedSec &lt; 0（如 -1.0），确保 TimeSec == 0 的起手节点在首帧立刻触发。
        /// 循环动作在跨周期时按周期取模并自动衔接收尾与新周期起点。
        /// </summary>
        public static void CollectTriggeredCues(
            IList<CompiledAnimHitCue> sortedCues,
            double previousElapsedSec,
            double currentElapsedSec,
            bool loop,
            double clipDurationSec,
            List<CompiledAnimHitCue> output)
        {
            if (sortedCues == null || sortedCues.Count == 0 || output == null) return;
            if (double.IsNaN(currentElapsedSec) || double.IsInfinity(currentElapsedSec) || currentElapsedSec < 0.0)
                return;

            if (!loop || clipDurationSec <= 0.0 || double.IsNaN(clipDurationSec) || double.IsInfinity(clipDurationSec))
            {
                double prev = previousElapsedSec > currentElapsedSec ? -1.0 : previousElapsedSec;
                CollectRange(sortedCues, prev, currentElapsedSec, output);
                return;
            }

            if (previousElapsedSec < 0.0 || previousElapsedSec > currentElapsedSec)
            {
                double curInCycle = currentElapsedSec % clipDurationSec;
                CollectRange(sortedCues, -1.0, curInCycle, output);
                return;
            }

            long prevCycle = (long)Math.Floor(previousElapsedSec / clipDurationSec);
            long curCycle = (long)Math.Floor(currentElapsedSec / clipDurationSec);
            double prevMod = previousElapsedSec - prevCycle * clipDurationSec;
            double curMod = currentElapsedSec - curCycle * clipDurationSec;

            if (curCycle == prevCycle)
            {
                CollectRange(sortedCues, prevMod, curMod, output);
            }
            else
            {
                // 跨循环周期：补齐上一周期尾段，再触发新周期起段（单帧超大卡顿也只补播 1 轮避免爆音）
                CollectRange(sortedCues, prevMod, clipDurationSec, output);
                CollectRange(sortedCues, -1.0, curMod, output);
            }
        }

        private static void CollectRange(
            IList<CompiledAnimHitCue> sortedCues,
            double exclusiveLower,
            double inclusiveUpper,
            List<CompiledAnimHitCue> output)
        {
            if (inclusiveUpper < exclusiveLower) return;
            for (int i = 0; i < sortedCues.Count; i++)
            {
                var cue = sortedCues[i];
                if (cue.TimeSec > inclusiveUpper) break;
                if (cue.TimeSec > exclusiveLower)
                    output.Add(cue);
            }
        }

        /// <summary>按对手与施术者世界 X 坐标自动推导击退正负方向（换边自动翻转）。</summary>
        public static float ResolveKnockbackDirection(float victimWorldX, float attackerWorldX)
        {
            return victimWorldX >= attackerWorldX ? 1.0f : -1.0f;
        }

        /// <summary>
        /// 计算击退/受击微抖动在当前时刻的目标世界偏移（dx, dy）：
        /// 前 16% 快速弹出至峰值并叠加衰减受击震颤，后 84% 平滑回弹至精确 0（到达 durationSec 时严格返回 (0, 0)）。
        /// </summary>
        public static void EvaluateKnockbackOffset(
            float elapsedSec,
            float durationSec,
            float amplitude,
            float directionSign,
            out float dx,
            out float dy)
        {
            dx = 0f;
            dy = 0f;
            if (elapsedSec < 0f || durationSec <= 0f || elapsedSec >= durationSec || Math.Abs(amplitude) <= 1e-5f)
                return;

            float t = elapsedSec / durationSec;
            const float peakPoint = 0.16f;
            float push;
            if (t < peakPoint)
            {
                float u = t / peakPoint;
                float inv = 1f - u;
                push = 1f - inv * inv;
            }
            else
            {
                float u = (t - peakPoint) / (1f - peakPoint);
                float inv = 1f - u;
                push = inv * inv;
            }

            float decay = (1f - t) * (1f - t);
            float jitter = (float)Math.Sin(t * Math.PI * 7.0) * decay * 0.14f;
            float dir = directionSign >= 0f ? 1f : -1f;

            dx = dir * amplitude * (push + jitter);
            dy = Math.Abs(amplitude) * 0.08f * (float)Math.Sin(t * Math.PI) * (1f - t);
        }

        /// <summary>
        /// 计算镜头微震在当前时刻的目标世界偏移（dx, dy）：
        /// 二次衰减包络 × 多频确定性振子，到达 durationSec 时严格返回 (0, 0)。
        /// </summary>
        public static void EvaluateCameraShakeOffset(
            float elapsedSec,
            float durationSec,
            float amplitude,
            int seed,
            out float dx,
            out float dy)
        {
            dx = 0f;
            dy = 0f;
            if (elapsedSec < 0f || durationSec <= 0f || elapsedSec >= durationSec || amplitude <= 1e-5f)
                return;

            float t = elapsedSec / durationSec;
            float env = (1f - t) * (1f - t);
            float p1 = seed * 1.6180339f;
            float p2 = seed * 2.7182818f;

            dx = amplitude * env * (0.65f * (float)Math.Sin(t * 47.0 + p1) + 0.35f * (float)Math.Cos(t * 83.0 + p2));
            dy = amplitude * env * (0.65f * (float)Math.Cos(t * 53.0 + p2) + 0.35f * (float)Math.Sin(t * 79.0 + p1));
        }

        /// <summary>
        /// 计算受击闪色混合强度（0~1）：前 25% 保持峰值避免高帧率闪漏，后 75% 线性衰减至精确 0。
        /// </summary>
        public static float EvaluateFlashStrength(float elapsedSec, float durationSec)
        {
            if (elapsedSec < 0f || durationSec <= 0f || elapsedSec >= durationSec)
                return 0f;

            float t = elapsedSec / durationSec;
            const float holdFraction = 0.25f;
            if (t <= holdFraction) return 1f;
            return (1f - t) / (1f - holdFraction);
        }

        /// <summary>解析 #RGB / #RRGGBB / #RRGGBBAA 十六进制颜色（忽略 alpha，保留精灵原 alpha）。</summary>
        public static bool TryParseHexColor(string raw, out float r, out float g, out float b)
        {
            r = 0f;
            g = 0f;
            b = 0f;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string s = raw.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal))
                s = s.Substring(1);

            if (s.Length == 3)
            {
                if (!TryParseHexNibble(s[0], out int rn)
                    || !TryParseHexNibble(s[1], out int gn)
                    || !TryParseHexNibble(s[2], out int bn))
                    return false;
                r = (rn * 17) / 255f;
                g = (gn * 17) / 255f;
                b = (bn * 17) / 255f;
                return true;
            }

            if (s.Length == 6 || s.Length == 8)
            {
                if (!byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte rb)
                    || !byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte gb)
                    || !byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte bb))
                    return false;
                r = rb / 255f;
                g = gb / 255f;
                b = bb / 255f;
                return true;
            }

            return false;
        }

        private static bool TryParseHexNibble(char c, out int value)
        {
            if (c >= '0' && c <= '9') { value = c - '0'; return true; }
            if (c >= 'a' && c <= 'f') { value = 10 + (c - 'a'); return true; }
            if (c >= 'A' && c <= 'F') { value = 10 + (c - 'A'); return true; }
            value = 0;
            return false;
        }

        private static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
