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
        /// <summary>战斗顶层闪图（Foreground: true）结束/开始淡出时触发（用于衔接收刀等收尾动作）。</summary>
        ForegroundVideoEnded = 5,
        /// <summary>进入战斗（BattleShowDirector 激活 / 攻守换边）时触发一次性入场演出。</summary>
        BattleEntered = 6,
        /// <summary>战斗斩杀结算（BattleShowDirector._pkShowProcess == DefenderDead）时触发。</summary>
        DefenderDead = 7,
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
        public string TriggerVideoKey { get; }

        public BattleAnimTriggerSpec(
            BattleAnimTriggerPhase phase,
            BattleAnimRole role,
            int? minDice = null,
            int? maxDice = null,
            string triggerVideoKey = "")
        {
            Phase = phase;
            Role = role;
            MinDice = minDice;
            MaxDice = maxDice;
            TriggerVideoKey = (triggerVideoKey ?? "").Trim();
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
            if (string.Equals(token, "ForegroundVideoEnded", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "VideoEnded", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "AfterForegroundVideo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "AfterVideo", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.ForegroundVideoEnded;
                return true;
            }
            if (string.Equals(token, "BattleEntered", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "EnterBattle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "BattleEnter", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "BattleStart", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.BattleEntered;
                return true;
            }
            if (string.Equals(token, "DefenderDead", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "Ko", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "Kill", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "DefenderKo", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "PkDefenderDead", StringComparison.OrdinalIgnoreCase))
            {
                phase = BattleAnimTriggerPhase.DefenderDead;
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
            return (phase == BattleAnimTriggerPhase.AttackerRolled
                    || phase == BattleAnimTriggerPhase.ForegroundVideoEnded
                    || phase == BattleAnimTriggerPhase.BattleEntered
                    || phase == BattleAnimTriggerPhase.DefenderDead)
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

        /// <summary>原版战斗小人是否处于战斗入场或待机状态（允许 BattleEntered 在 Fight-fanfare* 期间完整播放）。</summary>
        public static bool IsBattleEntryOrIdleAction(string vanillaAction)
        {
            return IsBattleIdleAction(vanillaAction)
                || vanillaAction.StartsWith("Fight-fanfare", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>原版战斗小人是否处于冲锋/接近动作（Fight-move / Fight-movestart）。</summary>
        public static bool IsBattleMoveAction(string vanillaAction)
        {
            return !string.IsNullOrEmpty(vanillaAction)
                && vanillaAction.StartsWith("Fight-move", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>原版战斗小人是否处于阵亡动作。</summary>
        public static bool IsBattleDeadAction(string vanillaAction)
        {
            return !string.IsNullOrEmpty(vanillaAction)
                && vanillaAction.StartsWith("Fight-dead", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>原版战斗小人是否已进入终态动作（阵亡/胜利），常规阶段覆写应立刻让出控制权。</summary>
        public static bool IsBattleTerminalAction(string vanillaAction)
        {
            return !string.IsNullOrEmpty(vanillaAction)
                && (vanillaAction.StartsWith("Fight-dead", StringComparison.OrdinalIgnoreCase)
                    || vanillaAction.StartsWith("Fight-win", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 判定单条阶段覆写规则是否命中本次战斗事件，并返回特异度分数（越高越优先）：
        /// 精确阶段 (+10) > 通配 DefenderChosen (+5)；指定视频 Key (+4) > 通配视频 (+0)；带骰点条件 (+2) > 无骰点条件 (+0)。
        /// </summary>
        public static bool MatchesTrigger(
            BattleAnimTriggerSpec spec,
            BattleAnimTriggerPhase incomingPhase,
            BattleAnimRole actorRole,
            int dice,
            out int specificity,
            string triggerVideoKey = null)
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

            if (!string.IsNullOrEmpty(spec.TriggerVideoKey))
            {
                if (string.IsNullOrEmpty(triggerVideoKey)
                    || !string.Equals(spec.TriggerVideoKey, triggerVideoKey.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                specificity += 4;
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
            int dice,
            string triggerVideoKey = null) where T : class
        {
            if (rules == null || rules.Count == 0 || getSpec == null) return null;

            T best = null;
            int bestSpecificity = -1;
            for (int i = 0; i < rules.Count; i++)
            {
                var rule = rules[i];
                if (rule == null) continue;
                if (!MatchesTrigger(getSpec(rule), incomingPhase, actorRole, dice, out int spec, triggerVideoKey))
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
            return ShouldEndPhaseOverride(
                isBattleActor,
                vanillaAction,
                BattleAnimTriggerPhase.AttackerRolled,
                clipLoop,
                holdAfter,
                completeBeforeYield,
                frameCount,
                fps,
                elapsedSec);
        }

        /// <summary>
        /// 判定当前正在播放的阶段覆写是否应结束并交回原版动作状态机：
        /// - 默认（completeBeforeYield=false）：离开 Fight-idle-* 立刻让出；非循环且非 HoldAfter 播完即让出。
        /// - completeBeforeYield=true（或 ForegroundVideoEnded 闪图后收刀动作，天然在攻击/收招期间播完一遍）：
        ///   - 常规阶段遇到终态（Fight-dead* / Fight-win*）立刻让出；ForegroundVideoEnded 未播完时仅阵亡（Fight-dead*）打断，
        ///     让胜利时的收刀动作完整播完后再衔接 Fight-win；
        ///   - 循环动作（Loop=true）：允许跨过 Fight-idle* 与 Fight-move*，切入出招/受击/闪避等动作时让出；
        ///   - 非循环动作（Loop=false）：未播满一遍前不被 Fight-move* / Fight-attack* 掐断，播完一遍后：
        ///     - HoldAfter=false 立刻让出；
        ///     - HoldAfter=true 在允许的保持态（常规为 Fight-idle* / Fight-move*，ForegroundVideoEnded 为 Fight-idle*）保持尾帧。
        /// </summary>
        public static bool ShouldEndPhaseOverride(
            bool isBattleActor,
            string vanillaAction,
            BattleAnimTriggerPhase phase,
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

            bool isPostVideo = phase == BattleAnimTriggerPhase.ForegroundVideoEnded;
            bool isBattleEntered = phase == BattleAnimTriggerPhase.BattleEntered;
            bool isDefenderDead = phase == BattleAnimTriggerPhase.DefenderDead;
            bool effectiveComplete = completeBeforeYield || isPostVideo || isDefenderDead;

            if (!effectiveComplete)
            {
                bool allowed = isBattleEntered
                    ? IsBattleEntryOrIdleAction(vanillaAction)
                    : IsBattleIdleAction(vanillaAction);
                if (!allowed) return true;
                if (clipLoop || holdAfter) return false;
                return elapsedSec >= totalSec;
            }

            if (isDefenderDead)
            {
                if (clipLoop || holdAfter) return false;
                return elapsedSec >= totalSec;
            }

            if (isPostVideo)
            {
                if (IsBattleDeadAction(vanillaAction)) return true;
            }
            else if (IsBattleTerminalAction(vanillaAction))
            {
                return true;
            }

            bool inHoldWindow = isPostVideo
                ? IsBattleIdleAction(vanillaAction)
                : (IsBattleIdleAction(vanillaAction) || IsBattleMoveAction(vanillaAction));

            if (clipLoop)
                return !inHoldWindow;

            bool finished = elapsedSec >= totalSec;
            if (!finished)
                return false;

            return holdAfter ? !inHoldWindow : true;
        }

        /// <summary>
        /// 判断非循环阶段覆写播完时是否应零毫秒无缝衔接 NextLoopAction 活循环，而非定格或退回待机。
        /// 仅在仍然处于允许的保持窗口（非受击/闪避/攻击/终态）时才接续活循环；一旦离开窗口第 0 帧立刻让位。
        /// </summary>
        public static bool ShouldChainToNextLoop(
            bool isBattleActor,
            string vanillaAction,
            BattleAnimTriggerPhase originPhase,
            bool clipLoop,
            bool completeBeforeYield,
            string nextLoopAction,
            int frameCount,
            float fps,
            double elapsedSec,
            out double overflowSec)
        {
            overflowSec = 0.0;
            if (!isBattleActor || clipLoop || string.IsNullOrWhiteSpace(nextLoopAction) || frameCount <= 0)
                return false;

            double safeFps = fps > 0f ? fps : 30.0;
            double totalSec = frameCount / safeFps;
            if (elapsedSec < totalSec)
                return false;

            if (originPhase == BattleAnimTriggerPhase.DefenderDead)
            {
                overflowSec = elapsedSec - totalSec;
                return true;
            }

            bool isPostVideo = originPhase == BattleAnimTriggerPhase.ForegroundVideoEnded;
            bool isBattleEntered = originPhase == BattleAnimTriggerPhase.BattleEntered;
            if (isPostVideo)
            {
                if (IsBattleDeadAction(vanillaAction)) return false;
            }
            else if (IsBattleTerminalAction(vanillaAction))
            {
                return false;
            }

            bool inHoldWindow;
            if (completeBeforeYield)
                inHoldWindow = IsBattleIdleAction(vanillaAction) || IsBattleMoveAction(vanillaAction);
            else if (isBattleEntered)
                inHoldWindow = IsBattleEntryOrIdleAction(vanillaAction);
            else
                inHoldWindow = IsBattleIdleAction(vanillaAction);

            if (!inHoldWindow)
                return false;

            overflowSec = elapsedSec - totalSec;
            return true;
        }

        /// <summary>判断一条 CompleteBeforeYield 阶段覆写动作是否尚未完成首遍播放（用于顶层战斗闪图等待拔刀起手播完）。</summary>
        public static bool IsIncompleteBlockingPhaseOverride(
            BattleAnimTriggerPhase phase,
            bool clipLoop,
            bool completeBeforeYield,
            int frameCount,
            float fps,
            double elapsedSec)
        {
            if (!completeBeforeYield || clipLoop) return false;
            if (phase == BattleAnimTriggerPhase.None
                || phase == BattleAnimTriggerPhase.ForegroundVideoEnded
                || phase == BattleAnimTriggerPhase.DefenderDead)
                return false;
            if (frameCount <= 0) return false;
            double safeFps = fps > 0f ? fps : 30.0;
            return elapsedSec < (frameCount / safeFps);
        }
    }
}
