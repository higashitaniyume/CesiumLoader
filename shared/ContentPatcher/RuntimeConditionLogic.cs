using System;
using System.Collections.Generic;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>
    /// 战斗期实时上下文快照（不可变对象，可经 volatile 引用安全跨线程读取，零 Unity 依赖）。
    /// 用于在 Audio / VfxTexture / VfxAnim / BattleStage / KoVfx 的运行期 When 条件中限定参战英雄或皮肤。
    /// </summary>
    public sealed class BattleRuntimeContext
    {
        public static readonly BattleRuntimeContext Inactive = new BattleRuntimeContext(
            active: false,
            battleId: 0,
            attackerPlayerId: 0,
            attackerHeroId: 0,
            attackerSkinId: 0,
            defenderPlayerId: 0,
            defenderHeroId: 0,
            defenderSkinId: 0);

        public bool Active { get; }
        public long BattleId { get; }
        public long AttackerPlayerId { get; }
        public int AttackerHeroId { get; }
        public int AttackerSkinId { get; }
        public long DefenderPlayerId { get; }
        public int DefenderHeroId { get; }
        public int DefenderSkinId { get; }

        public BattleRuntimeContext(
            bool active,
            long battleId,
            long attackerPlayerId,
            int attackerHeroId,
            int attackerSkinId,
            long defenderPlayerId,
            int defenderHeroId,
            int defenderSkinId)
        {
            Active = active;
            BattleId = battleId;
            AttackerPlayerId = attackerPlayerId;
            AttackerHeroId = attackerHeroId;
            AttackerSkinId = attackerSkinId;
            DefenderPlayerId = defenderPlayerId;
            DefenderHeroId = defenderHeroId;
            DefenderSkinId = defenderSkinId;
        }

        public bool InvolvesHero(int heroId)
        {
            return Active && heroId > 0 && (AttackerHeroId == heroId || DefenderHeroId == heroId);
        }

        public bool InvolvesSkin(int skinId)
        {
            return Active && skinId > 0 && (AttackerSkinId == skinId || DefenderSkinId == skinId);
        }

        public bool MatchesHeroAndSkin(int heroId, int skinId, BattleAnimRole role = BattleAnimRole.Auto)
        {
            if (!Active) return false;
            bool matchAnyHero = heroId <= 0;
            bool checkAtk = role != BattleAnimRole.Defender;
            bool checkDef = role != BattleAnimRole.Attacker;

            if (checkAtk && (matchAnyHero || AttackerHeroId == heroId) && (skinId <= 0 || AttackerSkinId == skinId))
                return true;
            if (checkDef && (matchAnyHero || DefenderHeroId == heroId) && (skinId <= 0 || DefenderSkinId == skinId))
                return true;
            return false;
        }

        public bool SameParticipants(BattleRuntimeContext other)
        {
            if (other == null) return false;
            return Active == other.Active
                && BattleId == other.BattleId
                && AttackerPlayerId == other.AttackerPlayerId
                && AttackerHeroId == other.AttackerHeroId
                && AttackerSkinId == other.AttackerSkinId
                && DefenderPlayerId == other.DefenderPlayerId
                && DefenderHeroId == other.DefenderHeroId
                && DefenderSkinId == other.DefenderSkinId;
        }
    }

    /// <summary>
    /// 拆分与求值运行期 When 条件（静态规划期不丢弃含有运行期战斗键的规则）。
    /// 支持键（忽略大小写，支持 ! 前缀取反及逗号多值匹配）：
    /// - BattleActive: true/false
    /// - BattleHero: 攻方或守方英雄 ID（任一匹配即通过）
    /// - BattleAttackerHero: 攻方英雄 ID
    /// - BattleDefenderHero: 守方英雄 ID
    /// - BattleHeroSkin: 攻方或守方皮肤 ItemID（任一匹配即通过）
    /// - BattleAttackerSkin: 攻方皮肤 ItemID
    /// - BattleDefenderSkin: 守方皮肤 ItemID
    /// </summary>
    public static class RuntimeConditionLogic
    {
        private static readonly HashSet<string> RuntimeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "BattleActive",
            "BattleHero",
            "BattleAttackerHero",
            "BattleDefenderHero",
            "BattleHeroSkin",
            "BattleAttackerSkin",
            "BattleDefenderSkin",
        };

        public static bool IsRuntimeWhenKey(string rawKey)
        {
            if (string.IsNullOrWhiteSpace(rawKey)) return false;
            string key = rawKey.Trim();
            if (key.StartsWith("!", StringComparison.Ordinal))
                key = key.Substring(1).Trim();
            return RuntimeKeys.Contains(key);
        }

        /// <summary>将条目 When 条件拆分为规划期静态条件与运行期动态条件。</summary>
        public static void SplitWhenConditions(
            IDictionary<string, string> source,
            out Dictionary<string, string> staticWhen,
            out Dictionary<string, string> runtimeWhen)
        {
            staticWhen = null;
            runtimeWhen = null;
            if (source == null || source.Count == 0) return;

            foreach (var kv in source)
            {
                if (string.IsNullOrWhiteSpace(kv.Key)) continue;
                if (IsRuntimeWhenKey(kv.Key))
                {
                    if (runtimeWhen == null)
                        runtimeWhen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    runtimeWhen[kv.Key.Trim()] = kv.Value ?? "";
                }
                else
                {
                    if (staticWhen == null)
                        staticWhen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    staticWhen[kv.Key.Trim()] = kv.Value ?? "";
                }
            }
        }

        /// <summary>对运行期动态 When 字典解析 {{Token}} 后返回副本；无动态键返回 null。</summary>
        public static Dictionary<string, string> ResolveRuntimeWhen(
            IDictionary<string, string> runtimeWhen,
            ContentTokenContext ctx)
        {
            if (runtimeWhen == null || runtimeWhen.Count == 0) return null;
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in runtimeWhen)
            {
                string resolvedVal = ContentConditionEvaluator.ResolveTokens(kv.Value ?? "", ctx).Trim();
                res[kv.Key] = resolvedVal;
            }
            return res.Count > 0 ? res : null;
        }

        /// <summary>
        /// 按当前战斗上下文快照求值运行期 When 条件（无条件返回 true）。
        /// BattleHero 与 BattleHeroSkin 满足攻方或守方任一匹配即算命中（取反时则要求双方都不命中）。
        /// </summary>
        public static bool MatchesBattleContext(
            IDictionary<string, string> runtimeWhen,
            BattleRuntimeContext battle)
        {
            if (runtimeWhen == null || runtimeWhen.Count == 0) return true;
            var ctx = battle ?? BattleRuntimeContext.Inactive;

            foreach (var pair in runtimeWhen)
            {
                if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                string key = pair.Key.Trim();
                bool negate = false;
                if (key.StartsWith("!", StringComparison.Ordinal))
                {
                    negate = true;
                    key = key.Substring(1).Trim();
                }

                string expected = pair.Value ?? "";
                bool matched;
                if (string.Equals(key, "BattleActive", StringComparison.OrdinalIgnoreCase))
                {
                    matched = EvaluateSingle(ctx.Active ? "true" : "false", expected);
                }
                else if (string.Equals(key, "BattleHero", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && EvaluateAnyOfTwo(
                        ctx.AttackerHeroId > 0 ? ctx.AttackerHeroId.ToString() : "",
                        ctx.DefenderHeroId > 0 ? ctx.DefenderHeroId.ToString() : "",
                        expected);
                }
                else if (string.Equals(key, "BattleAttackerHero", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && ctx.AttackerHeroId > 0
                        && EvaluateSingle(ctx.AttackerHeroId.ToString(), expected);
                }
                else if (string.Equals(key, "BattleDefenderHero", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && ctx.DefenderHeroId > 0
                        && EvaluateSingle(ctx.DefenderHeroId.ToString(), expected);
                }
                else if (string.Equals(key, "BattleHeroSkin", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && EvaluateAnyOfTwo(
                        ctx.AttackerSkinId > 0 ? ctx.AttackerSkinId.ToString() : "",
                        ctx.DefenderSkinId > 0 ? ctx.DefenderSkinId.ToString() : "",
                        expected);
                }
                else if (string.Equals(key, "BattleAttackerSkin", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && ctx.AttackerSkinId > 0
                        && EvaluateSingle(ctx.AttackerSkinId.ToString(), expected);
                }
                else if (string.Equals(key, "BattleDefenderSkin", StringComparison.OrdinalIgnoreCase))
                {
                    matched = ctx.Active && ctx.DefenderSkinId > 0
                        && EvaluateSingle(ctx.DefenderSkinId.ToString(), expected);
                }
                else
                {
                    matched = false;
                }

                if (negate) matched = !matched;
                if (!matched) return false;
            }
            return true;
        }

        private static bool EvaluateSingle(string actual, string expectedExpr)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["v"] = expectedExpr };
            var tokenCtx = new ContentTokenContext();
            tokenCtx.Set("v", actual);
            return ContentConditionEvaluator.MatchesWhen(dict, tokenCtx);
        }

        private static bool EvaluateAnyOfTwo(string first, string second, string expectedExpr)
        {
            if (string.IsNullOrEmpty(expectedExpr))
                return string.IsNullOrEmpty(first) && string.IsNullOrEmpty(second);

            // 若表达式只含否定项（如 "!120"），要求攻守双方都不等于被排除项
            bool hasPositive = false;
            string[] parts = expectedExpr.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim();
                if (t.Length > 0 && !t.StartsWith("!", StringComparison.Ordinal))
                {
                    hasPositive = true;
                    break;
                }
            }

            if (!hasPositive)
            {
                return EvaluateSingle(first, expectedExpr) && EvaluateSingle(second, expectedExpr);
            }

            return (!string.IsNullOrEmpty(first) && EvaluateSingle(first, expectedExpr))
                || (!string.IsNullOrEmpty(second) && EvaluateSingle(second, expectedExpr));
        }
    }
}
