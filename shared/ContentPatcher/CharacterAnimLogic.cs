using System;
using System.Collections.Generic;
using System.IO;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>
    /// 角色动作动画的纯逻辑工具（无 Unity 依赖，供 ContentPatcherMod 与离线单元测试共用）：
    /// - 精灵名解析（动作名 + 帧号）
    /// - 动作别名与游戏原版拼写差异归一化（如 Fight-idle-defence、Elecitricshock、多段变体后缀）
    /// - 战斗循环判定与时钟复位/帧号推进
    /// - UI 外部动画键 / AnimatorController 名称反推 CharacterLabel
    /// - 多页图集路径解析
    /// </summary>
    public static class CharacterAnimLogic
    {
        private static readonly Dictionary<string, string> KnownActionAliases =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["Fight-idle-defence"] = "Fight-idle-defense",
                ["Fight-idle-defense"] = "Fight-idle-defence",
                ["Elecitricshock"] = "Electricshock",
                ["Elecitricshoc"] = "Electricshock",
                ["Electraicshock"] = "Electricshock",
                ["Wack-back"] = "Walk-back",
                ["Walk-Back"] = "Walk-back",
            };

        private static readonly string[] ExternalAnimSuffixes =
        {
            "Walk-Back",
            "Walk-back",
            "Hospitalized",
            "Electricshock",
            "Talent",
            "Cheer",
            "Vomit",
            "Walk",
            "Idle",
            "Show",
            "Lose",
            "Die",
            "Cry",
            "Hit"
        };

        /// <summary>从游戏精灵名（如 Idle_00007 / Fight-idle-defence_00010）拆出动作名与帧序号。</summary>
        public static void ParseSpriteName(string spriteName, out string actionName, out int frameIndex)
        {
            if (string.IsNullOrEmpty(spriteName))
            {
                actionName = "";
                frameIndex = -1;
                return;
            }

            int split = spriteName.LastIndexOf('_');
            if (split <= 0 || split == spriteName.Length - 1)
            {
                actionName = spriteName;
                frameIndex = -1;
                return;
            }

            int val = 0;
            for (int i = split + 1; i < spriteName.Length; i++)
            {
                char c = spriteName[i];
                if (c < '0' || c > '9')
                {
                    actionName = spriteName;
                    frameIndex = -1;
                    return;
                }
                if (val <= 1000000) val = val * 10 + (c - '0');
            }

            actionName = spriteName.Substring(0, split);
            frameIndex = val <= 1000000 ? val : -1;
        }

        /// <summary>
        /// 按精确匹配 → 已知拼写修正 → 去尾部数字/变体后缀 → 逐级回退的顺序查找动作，未命中时返回 fallback。
        /// </summary>
        public static T ResolveAction<T>(IDictionary<string, T> actions, string rawAction, T fallback) where T : class
        {
            if (actions == null || actions.Count == 0) return fallback;
            if (string.IsNullOrEmpty(rawAction)) return fallback;

            if (TryLookupWithAliases(actions, rawAction, out var hit))
                return hit;

            // 处理尾部直接粘连数字的变体，例如 Idle2 -> Idle、Talent2 -> Talent
            string withoutDigits = StripTrailingDigits(rawAction);
            if (withoutDigits.Length > 0 && withoutDigits.Length < rawAction.Length)
            {
                if (TryLookupWithAliases(actions, withoutDigits, out hit))
                    return hit;
            }

            // 逐级剥离 '-' 变体后缀，例如 Fight-idle-attack-start -> Fight-idle-attack，
            // Fight-attack-normal / Fight-attack-a / Fight-attack-end -> Fight-attack，Walk-2 -> Walk
            string candidate = rawAction;
            while (true)
            {
                int dash = candidate.LastIndexOf('-');
                if (dash <= 0) break;
                candidate = candidate.Substring(0, dash);
                if (TryLookupWithAliases(actions, candidate, out hit))
                    return hit;
            }

            return fallback;
        }

        private static bool TryLookupWithAliases<T>(IDictionary<string, T> actions, string name, out T value) where T : class
        {
            if (actions.TryGetValue(name, out value))
                return true;

            if (KnownActionAliases.TryGetValue(name, out string alias) && actions.TryGetValue(alias, out value))
                return true;

            int defIdx = name.IndexOf("defence", StringComparison.OrdinalIgnoreCase);
            if (defIdx >= 0)
            {
                string swapped = name.Substring(0, defIdx) + "defense" + name.Substring(defIdx + 7);
                if (actions.TryGetValue(swapped, out value))
                    return true;
            }

            return false;
        }

        private static string StripTrailingDigits(string s)
        {
            int end = s.Length;
            while (end > 0 && s[end - 1] >= '0' && s[end - 1] <= '9')
                end--;
            return end == s.Length ? s : s.Substring(0, end);
        }

        /// <summary>
        /// 判定战斗动作在运行时是否应按循环播放。
        /// 游戏 BattleActor 通过 DirectorWrapMode.Loop 循环待机/移动等 Timeline，
        /// 底层 AnimationClip 的 m_LoopTime 常为 false，导出后若按非循环截断会导致小人定格在最后一帧。
        /// </summary>
        public static bool ResolveEffectiveLoop(bool clipLoop, bool isBattleActor, bool isDirectorLooping, string actionName)
        {
            if (clipLoop) return true;
            if (isBattleActor && isDirectorLooping) return true;
            if (!isBattleActor || string.IsNullOrEmpty(actionName)) return false;

            if (actionName.StartsWith("Fight-idle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Fight-move", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Fight-dead", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Fight-win", StringComparison.OrdinalIgnoreCase)
                || actionName.StartsWith("Idle", StringComparison.OrdinalIgnoreCase)
                || actionName.StartsWith("Walk", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// 判断是否应把自定义动画时钟重置回第 0 帧：
        /// 切换动作时必重置；循环动作不因原版帧号回绕而强行截断（避免不同周期导致闪跳回第 0 帧）；
        /// 非循环动作仅在同动作帧号回退时重置（表示游戏重播了一次该一次性动作）。
        /// </summary>
        public static bool ShouldResetClock(bool sameAction, bool effectiveLoop, int origIdx, int lastOrigIdx)
        {
            if (!sameAction) return true;
            if (effectiveLoop) return false;
            return origIdx >= 0 && lastOrigIdx >= 0 && origIdx < lastOrigIdx;
        }

        /// <summary>计算当前应显示的自定义帧下标。</summary>
        public static int ComputeFrameIndex(
            int frameCount,
            float fps,
            bool effectiveLoop,
            bool fixFlicker,
            int origIdx,
            double elapsedSec)
        {
            if (frameCount <= 0) return -1;
            if (frameCount == 1) return 0;

            if (origIdx >= 0 && !fixFlicker)
                return Math.Min(origIdx, frameCount - 1);

            double safeFps = fps > 0f ? fps : 30.0;
            double totalSec = frameCount / safeFps;
            double safeElapsed = elapsedSec < 0.0 ? 0.0 : elapsedSec;
            double t = effectiveLoop ? (safeElapsed % totalSec) : Math.Min(safeElapsed, Math.Max(0.0, totalSec - 0.0001));
            int idx = (int)(t * safeFps);
            if (idx < 0) return 0;
            if (idx >= frameCount) return frameCount - 1;
            return idx;
        }

        /// <summary>从 ExternalAssetManager.animationAssetDict 的键（如 Hero114_MaxWalk）提取 CharacterLabel（Hero114_Max）。</summary>
        public static bool TryExtractLabelFromExternalAnimKey(string assetKey, out string characterLabel)
        {
            characterLabel = null;
            if (string.IsNullOrEmpty(assetKey)) return false;

            for (int i = 0; i < ExternalAnimSuffixes.Length; i++)
            {
                string suffix = ExternalAnimSuffixes[i];
                if (assetKey.Length > suffix.Length && assetKey.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    characterLabel = assetKey.Substring(0, assetKey.Length - suffix.Length).TrimEnd('_');
                    return characterLabel.Length > 0;
                }
            }
            return false;
        }

        /// <summary>从运行时 AnimatorController 名称（如 Hero114_Max_Controller）提取 CharacterLabel（Hero114_Max）。</summary>
        public static bool TryExtractLabelFromControllerName(string controllerName, out string characterLabel)
        {
            characterLabel = null;
            if (string.IsNullOrEmpty(controllerName)) return false;

            const string suffix = "_Controller";
            if (controllerName.Length > suffix.Length && controllerName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                characterLabel = controllerName.Substring(0, controllerName.Length - suffix.Length);
                return characterLabel.Length > 0;
            }
            return false;
        }

        /// <summary>
        /// 返回动作的分帧预热优先级（越小越早预热）：
        /// 0 = 进图与选人最先播出的动作（Show/Idle/Walk/Walk-back）
        /// 1 = 核心战斗动作（Fight-fanfare/Fight-idle/Fight-attack/Fight-hit/Fight-dodge/Fight-move）
        /// 2 = 其余地图状态与交互动作
        /// </summary>
        public static int GetActionPrewarmPriority(string actionName)
        {
            if (string.IsNullOrEmpty(actionName)) return 2;

            if (string.Equals(actionName, "Show", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Idle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Walk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(actionName, "Walk-back", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (actionName.StartsWith("Fight-", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            return 2;
        }

        /// <summary>
        /// 判断切场时是否应当释放已加载的动作纹理与精灵：
        /// 仅在确实进入过对局（hasEnteredBattle=true）且已切回非对局场景（大厅/登录）且无存活角色时释放；
        /// 从选人/加载界面（Home）进入对局（Battle）期间保留在选人期预热好的纹理，避免进地图二次解码卡顿。
        /// </summary>
        public static bool ShouldReleaseGraphicsOnSceneChange(
            bool unloaded,
            bool inBattle,
            bool hasEnteredBattle,
            int activeActorCount)
        {
            return hasEnteredBattle && !inBattle && activeActorCount == 0;
        }

        /// <summary>解析多页图集中某帧对应的归一化相对路径（单页返回 primaryAtlasRelPath）。</summary>
        public static string ResolveAtlasPagePath(
            string primaryAtlasRelPath,
            IList<string> pageImages,
            int pageIndex,
            string frameImageOverride = null)
        {
            string primaryNorm = ContentPackRules.NormalizeRelativePath(primaryAtlasRelPath);
            string chosenFile = null;
            if (!string.IsNullOrEmpty(frameImageOverride))
                chosenFile = frameImageOverride;
            else if (pageImages != null && pageIndex >= 0 && pageIndex < pageImages.Count)
                chosenFile = pageImages[pageIndex];

            if (string.IsNullOrEmpty(chosenFile))
                return primaryNorm;

            // 如果 JSON 中给的是相对文件名（如 114_Fight_p1.png），拼到主图集同目录下
            if (chosenFile.IndexOf('/') < 0 && chosenFile.IndexOf('\\') < 0)
            {
                int lastSlash = primaryNorm.LastIndexOf('/');
                string dir = lastSlash >= 0 ? primaryNorm.Substring(0, lastSlash + 1) : "";
                return ContentPackRules.NormalizeRelativePath(dir + chosenFile);
            }
            return ContentPackRules.NormalizeRelativePath(chosenFile);
        }
    }
}
