using System;

using CesiumLoader.SDK.Gameplay;


namespace CombatOddsMod
{
    internal static class CardPointHelper
    {
        public struct PointRange
        {
            public int Min;
            public int Max;
            public bool IsAttack;
            public bool IsValid;

        }

        public static PointRange GetPointRange(int cardId)
        {
            if (cardId < 10001) return default;

            // CardInfoConfigure.Params 的直接攻防加点范围。额外效果不属于牌点。
            switch (cardId)
            {
                case 10001: return new PointRange { Min = 1, Max = 3, IsAttack = true, IsValid = true };
                case 10002: return new PointRange { Min = 1, Max = 3, IsAttack = false, IsValid = true };
                case 10003: return new PointRange { Min = 2, Max = 6, IsAttack = true, IsValid = true };
                case 10004: return new PointRange { Min = 2, Max = 6, IsAttack = false, IsValid = true };
                case 10005: return new PointRange { Min = 3, Max = 10, IsAttack = true, IsValid = true };
                case 10006: return new PointRange { Min = 3, Max = 10, IsAttack = false, IsValid = true };
                case 10007: return new PointRange { Min = 4, Max = 20, IsAttack = true, IsValid = true };
                case 10008: return new PointRange { Min = 3, Max = 3, IsAttack = true, IsValid = true }; // 暗影突袭
                case 10009: return new PointRange { Min = 5, Max = 5, IsAttack = true, IsValid = true }; // 蓄力
                case CombatMath.PowerfulAttackCardId: return new PointRange { Min = 6, Max = 6, IsAttack = true, IsValid = true };
                case CombatMath.FangCardId: return new PointRange { Min = 0, Max = 0, IsAttack = true, IsValid = true }; // 毒牙(移除目标最多2层金鳞)
                case CombatMath.BiteCardId: return new PointRange { Min = 0, Max = 0, IsAttack = true, IsValid = true }; // 撕咬(按觉醒层数最多+4攻)
                case CombatMath.DragonRoarCardId: return new PointRange { Min = 3, Max = 3, IsAttack = true, IsValid = true };
                default: return default;
            }
        }

        internal static int GetDodgeBonus(int cardId, global::CardInfoConfigure config = null)
        {
            if (cardId == CombatMath.EvadeCounterCardId) return CombatMath.EvadeCounterDodgeBonus;
            if (config != null && config.EffectType == global::EffectType.Dodge &&
                config.Params != null && config.Params.Count >= 3 && config.Params[2] > 0)
            {
                return config.Params[2];
            }
            return 0;
        }

        internal static int EffectiveDodgeBonus(party.model.BattleRole role)
        {
            if (role == null) return 0;
            int serverDodge = 0;
            try { serverDodge = role.DodgePoint; } catch { }

            int cardDodge = 0;
            try
            {
                int bonusCount = role.CardCombatBonus != null ? role.CardCombatBonus.Count : 0;
                int useCount = role.UseCards != null ? role.UseCards.Count : 0;
                var used = new bool[bonusCount];
                for (int i = 0; i < useCount; i++)
                {
                    int id = bonusCount == useCount
                        ? role.CardCombatBonus[i].CardId
                        : ResolvePlayedCardId(role.PlayerId, role.UseCards[i]);
                    int b = GetDodgeBonus(id);
                    if (b <= 0) continue;
                    int index = TakeBonus(role, id, used);
                    if (index >= 0 && role.CardCombatBonus[index].CardBonus > 0)
                        cardDodge += role.CardCombatBonus[index].CardBonus;
                    else
                        cardDodge += b;
                }
                if (useCount == 0 && bonusCount > 0)
                {
                    for (int i = 0; i < bonusCount; i++)
                    {
                        var cb = role.CardCombatBonus[i];
                        int b = GetDodgeBonus(cb.CardId);
                        if (b > 0) cardDodge += cb.CardBonus > 0 ? cb.CardBonus : b;
                    }
                }
            }
            catch { }

            return Math.Max(serverDodge, cardDodge);
        }

        internal static int ResolvePlayedCardId(long playerId, int cardGuid)
        {
            // Use the same retained hand-card table as the game's GetCardCost.
            var cards = Players.Get(playerId)?.cardContainer?._HandCardData;
            return cards != null && cards.TryGetValue(cardGuid, out var card) && card != null
                ? card.CardId
                : 0;
        }

        internal static bool HasPlayedCard(party.model.BattleRole role, int cardId)
        {
            foreach (var bonus in role.CardCombatBonus)
                if (bonus.CardId == cardId) return true;
            foreach (int guid in role.UseCards)
                if (ResolvePlayedCardId(role.PlayerId, guid) == cardId) return true;
            return false;
        }

        internal static int GetKnownAttackCardBaseCost(int cardId)
        {
            // 与 Card.bin 3.3.0-2.0.0 实际费用严格一致（供队友/观战手牌缓存不可用时回退）。
            switch (cardId)
            {
                case 10001: // 攻击(中)
                    return 1;
                case 10003: // 攻击(大)
                case 10008: // 暗影突袭
                case CombatMath.FangCardId: // 毒牙
                case CombatMath.BiteCardId: // 撕咬
                    return 2;
                case 10005: // 攻击(特大)
                case CombatMath.PowerfulAttackCardId: // 全力攻击
                case CombatMath.DragonRoarCardId: // 龙之咆哮
                    return 3;
                case 10007: // 名刀：嘎呜切
                    return 4;
                case 10009: // 蓄力
                    return 5;
                default:
                    return -1;
            }
        }

        /// <summary>
        /// 统计攻方本场已打出的高费攻击牌数量（费用 &gt;= <paramref name="minCost"/>），
        /// 供照【狐火】在服务器尚未落层时预估当前战斗新增的【狐光】层数。
        /// </summary>
        internal static int CountPlayedHighCostAttackCards(party.model.BattleRole role, int minCost = 2)
        {
            if (role == null || role.UseCards == null || role.UseCards.Count == 0) return 0;
            int count = 0;
            try
            {
                var handData = Players.Get(role.PlayerId)?.cardContainer?._HandCardData;
                bool bonusMatches = role.CardCombatBonus != null && role.CardCombatBonus.Count == role.UseCards.Count;
                for (int i = 0; i < role.UseCards.Count; i++)
                {
                    int guid = role.UseCards[i];
                    if (handData != null && handData.TryGetValue(guid, out var card) && card != null)
                    {
                        bool isAtk = card.Config != null
                            ? card.Config.EffectType == global::EffectType.Attack
                            : GetPointRange(card.CardId).IsAttack;
                        if (!isAtk) continue;
                        int cost = card.BattleCost >= 0
                            ? card.BattleCost
                            : (card.Config != null ? card.Config.Cost : GetKnownAttackCardBaseCost(card.CardId));
                        if (cost >= minCost) count++;
                        continue;
                    }
                    if (bonusMatches)
                    {
                        int id = role.CardCombatBonus[i].CardId;
                        var range = GetPointRange(id);
                        if (range.IsValid && range.IsAttack && GetKnownAttackCardBaseCost(id) >= minCost)
                            count++;
                    }
                }
            }
            catch { }
            return count;
        }

        // Match by ID and occurrence, never by the position of the server's bonus list.
        public static int TakeBonus(party.model.BattleRole role, int cardId, bool[] used)
        {
            for (int i = 0; i < used.Length; i++)
            {
                if (!used[i] && role.CardCombatBonus[i].CardId == cardId)
                {
                    used[i] = true;
                    return i;
                }
            }
            return -1;
        }

        // Replace only the randomness that can be attributed to recognised cards.
        // An unexpected range or unmatched bonus leaves the server bounds intact.
        public static bool TryNarrowPlayedRange(party.model.BattleRole role, bool attack, out int min, out int max)
        {
            min = attack ? role.MinAtk : role.MinDef;
            max = attack ? role.MaxAtk : role.MaxDef;
            int count = role.CardCombatBonus.Count;
            if (count == 0 || count > role.UseCards.Count) return false;
            var used = new bool[count];
            long width = 0, lowDelta = 0, highDelta = 0;
            int matched = 0;
            for (int i = 0; i < role.UseCards.Count; i++)
            {
                // Once all bonuses arrive, the result list supplies the real card IDs.
                int id = count == role.UseCards.Count
                    ? role.CardCombatBonus[i].CardId
                    : ResolvePlayedCardId(role.PlayerId, role.UseCards[i]);
                if (!attack && GetDodgeBonus(id) > 0)
                {
                    int dodgeIndex = TakeBonus(role, id, used);
                    if (dodgeIndex >= 0)
                    {
                        if (role.CardCombatBonus[dodgeIndex].CardBonus < 0) return false;
                        matched++;
                    }
                    continue;
                }
                var range = GetPointRange(id);
                if (!range.IsValid || range.IsAttack != attack) return false;
                width += range.Max - range.Min;
                int index = TakeBonus(role, id, used);
                if (index < 0) continue;
                int bonus = role.CardCombatBonus[index].CardBonus;
                if (bonus < range.Min || bonus > range.Max) return false;
                matched++;
                lowDelta += bonus - range.Min;
                highDelta += range.Max - bonus;
            }
            if (matched != count || (long)max - min != width) return false;
            min = (int)(min + lowDelta);
            max = (int)(max - highDelta);
            return true;
        }
    }
}
