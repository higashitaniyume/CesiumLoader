using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>CharacterAnim 规则可选的战斗阶段触发点。</summary>
    public enum BattleAnimTriggerPhase
    {
        None = 0,
        /// <summary>攻方投出战斗骰子（BattleThrowDiceS2C）。</summary>
        AttackerRolled = 1,
        /// <summary>守方完成防御或闪避选择（BattleChoiceS2C，通配防御与闪避）。</summary>
        DefenderChosen = 2,
        /// <summary>守方选择防御（BattleChoiceS2C, Dodge=false）。</summary>
        DefenderDefend = 3,
        /// <summary>守方选择闪避（BattleChoiceS2C, Dodge=true）。</summary>
        DefenderDodge = 4,
    }

    /// <summary>CharacterAnim 战斗阶段覆写限定的阵营角色。</summary>
    public enum BattleAnimRole
    {
        Auto = 0,
        Attacker = 1,
        Defender = 2,
    }

    /// <summary>单条阶段触发规则的不可变匹配规格（供离线单测与运行时共用）。</summary>
    public readonly struct BattleAnimTriggerSpec
    {
        public BattleAnimTriggerPhase Phase { get; }
        public BattleAnimRole Role { get; }
        public int? MinDice { get; }
        public int? MaxDice { get; }

        public BattleAnimTriggerSpec(
            BattleAnimTriggerPhase phase,
            BattleAnimRole role,
            int? minDice = null,
            int? maxDice = null)
        {
            Phase = phase;
            Role = role;
            MinDice = minDice;
            MaxDice = maxDice;
        }
    }

    /// <summary>
    /// 战斗阶段角色动作覆写的纯逻辑引擎（无 Unity 依赖，供 ContentPatcherMod 与离线单元测试共用）。
    /// </summary>
    public static class BattleAnimTriggerLogic
    {
        public static bool TryParseTriggerPhase(string raw, out BattleAnimTriggerPhase phase)
        {
            phase = BattleAnimTriggerPhase.None;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string token = raw.Trim();
            if (string.Equals(token, "AttackerRolled", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.AttackerRolled;
                return true;
            }
            if (string.Equals(token, "DefenderChosen", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.DefenderChosen;
                return true;
            }
            if (string.Equals(token, "DefenderDefend", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "DefenderGuard", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "DefenderBlock", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.DefenderDefend;
                return true;
            }
            if (string.Equals(token, "DefenderDodge", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "DefenderEvade", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.DefenderDodge;
                return true;
            }
            return false;
        }

        public static bool TryParseBattleRole(string raw, out BattleAnimRole role)
        {
            role = BattleAnimRole.Auto;
            if (string.IsNullOrWhiteSpace(raw)) return true;

            string token = raw.Trim();
            if (string.Equals(token, "Attacker", StringComparison.OrdinalIgnoreCase))
            {
                role = BattleAnimRole.Attacker;
                return true;
            }
            if (string.Equals(token, "Defender", StringComparison.OrdinalIgnoreCase))
            {
                role = BattleAnimRole.Defender;
                return true;
            }
            if (string.Equals(token, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                role = BattleAnimRole.Auto;
                return true;
            }
            return false;
        }

        public static BattleAnimRole ResolveEffectiveRole(BattleAnimRole configured, BattleAnimTriggerPhase phase)
        {
            if (configured != BattleAnimRole.Auto) return configured;
            return phase == BattleAnimTriggerPhase.AttackerRolled
                ? BattleAnimRole.Attacker
                : BattleAnimRole.Defender;
        }

        public static bool IsValidDiceRange(int? minDice, int? maxDice)
        {
            if (minDice.HasValue && minDice.Value < 0) return false;
            if (maxDice.HasValue && maxDice.Value < 0) return false;
            if (minDice.HasValue && maxDice.HasValue && minDice.Value > maxDice.Value) return false;
            return true;
        }

        /// <summary>原版战斗小人是否仍处于战斗待机状态（非待机时阶段覆写应立刻让出控制权）。</summary>
        public static bool IsBattleIdleAction(string vanillaAction)
        {
            return string.IsNullOrEmpty(vanillaAction)
                || vanillaAction.StartsWith("Fight-idle", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>原版战斗小人是否处于冲锋/接近动作（Fight-move / Fight-movestart）。</summary>
        public static bool IsBattleMoveAction(string vanillaAction)
        {
            return !string.IsNullOrEmpty(vanillaAction)
                && vanillaAction.StartsWith("Fight-move", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>原版战斗小人是否已进入终态动作（阵亡/胜利），任何阶段覆写都应立刻让出控制权。</summary>
        public static bool IsBattleTerminalAction(string vanillaAction)
        {
            return !string.IsNullOrEmpty(vanillaAction)
                && (vanillaAction.StartsWith("Fight-dead", StringComparison.OrdinalIgnoreCase)
                    || vanillaAction.StartsWith("Fight-win", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 判定单条阶段覆写规则是否命中本次战斗事件，并返回特异度分数（越高越优先）：
        /// 精确阶段 (+10) > 通配 DefenderChosen (+5)；带骰点条件 (+2) > 无骰点条件 (+0)。
        /// </summary>
        public static bool MatchesTrigger(
            BattleAnimTriggerSpec spec,
            BattleAnimTriggerPhase incomingPhase,
            BattleAnimRole actorRole,
            int dice,
            out int specificity)
        {
            specificity = 0;
            if (spec.Phase == BattleAnimTriggerPhase.None || incomingPhase == BattleAnimTriggerPhase.None)
                return false;

            BattleAnimRole effectiveRole = ResolveEffectiveRole(spec.Role, spec.Phase);
            if (effectiveRole != actorRole)
                return false;

            if (spec.Phase == incomingPhase)
            {
                specificity += 10;
            }
            else if (spec.Phase == BattleAnimTriggerPhase.DefenderChosen
                     && (incomingPhase == BattleAnimTriggerPhase.DefenderDefend
                         || incomingPhase == BattleAnimTriggerPhase.DefenderDodge))
            {
                specificity += 5;
            }
            else
            {
                return false;
            }

            if (spec.MinDice.HasValue || spec.MaxDice.HasValue)
            {
                if (dice < 0) return false;
                if (spec.MinDice.HasValue && dice < spec.MinDice.Value) return false;
                if (spec.MaxDice.HasValue && dice > spec.MaxDice.Value) return false;
                specificity += 2;
            }

            return true;
        }

        /// <summary>从候选规则列表中挑选最匹配的阶段覆写（特异度高者胜出；同特异度后来者胜出）。</summary>
        public static T SelectPhaseTrigger<T>(
            IList<T> rules,
            Func<T, BattleAnimTriggerSpec> getSpec,
            BattleAnimTriggerPhase incomingPhase,
            BattleAnimRole actorRole,
            int dice) where T : class
        {
            if (rules == null || rules.Count == 0 || getSpec == null) return null;

            T best = null;
            int bestSpecificity = -1;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule == null) continue;
                if (!MatchesTrigger(getSpec(rule), incomingPhase, actorRole, dice, out int spec))
                    continue;
                if (spec >= bestSpecificity)
                {
                    bestSpecificity = spec;
                    best = rule;
                }
            }
            return best;
        }

        /// <summary>
        /// 判定当前正在播放的阶段覆写是否应结束并交回原版动作状态机（默认 completeBeforeYield=false）。
        /// </summary>
        public static bool ShouldEndPhaseOverride(
            bool isBattleActor,
            string vanillaAction,
            bool clipLoop,
            bool holdAfter,
            int frameCount,
            float fps,
            double elapsedSec)
        {
            return ShouldEndPhaseOverride(
                isBattleActor,
                vanillaAction,
                clipLoop,
                holdAfter,
                completeBeforeYield: false,
                frameCount,
                fps,
                elapsedSec);
        }

        /// <summary>
        /// 判定当前正在播放的阶段覆写是否应结束并交回原版动作状态机：
        /// - 默认（completeBeforeYield=false）：离开 Fight-idle-* 立刻让出；非循环且非 HoldAfter 播完即让出。
        /// - completeBeforeYield=true：
        ///   - 终态（Fight-dead* / Fight-win*）或不再是战斗角色时立刻让出；
        ///   - 循环动作（Loop=true）：允许跨过 Fight-idle* 与 Fight-move*，切入出招/受击/闪避等动作时让出；
        ///   - 非循环动作（Loop=false）：未播满一遍前不被 Fight-move* / Fight-attack* 掐断，播完一遍后：
        ///     - HoldAfter=false 立刻让出；
        ///     - HoldAfter=true 在 Fight-idle* 与 Fight-move* 期间保持尾帧，进入出招/受击/闪避等动作时让出。
        /// </summary>
        public static bool ShouldEndPhaseOverride(
            bool isBattleActor,
            string vanillaAction,
            bool clipLoop,
            bool holdAfter,
            bool completeBeforeYield,
            int frameCount,
            float fps,
            double elapsedSec)
        {
            if (!isBattleActor) return true;
            if (frameCount <= 0) return true;

            double safeFps = fps > 0f ? fps : 30.0;
            double totalSec = frameCount / safeFps;

            if (!completeBeforeYield)
            {
                if (!IsBattleIdleAction(vanillaAction)) return true;
                if (clipLoop || holdAfter) return false;
                return elapsedSec >= totalSec;
            }

            if (IsBattleTerminalAction(vanillaAction)) return true;

            bool inIdleOrMove = IsBattleIdleAction(vanillaAction) || IsBattleMoveAction(vanillaAction);
            if (clipLoop)
                return !inIdleOrMove;

            bool finished = elapsedSec >= totalSec;
            if (!finished)
                return false;

            return holdAfter ? !inIdleOrMove : true;
        }
    }
}
