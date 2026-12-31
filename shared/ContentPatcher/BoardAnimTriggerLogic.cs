using System;
using System.Collections.Generic;
using System.Globalization;

namespace CesiumLoader.ContentPatcher
{
    /// <summary>棋盘事件声明式角色动作触发种类（BoardAnimTrigger）。</summary>
    public enum BoardAnimEventKind
    {
        None = 0,
        HandGained = 1,
        CardUsed = 2,
        ShopBought = 3,
        RewardSelected = 4,
        BoardHeal = 5,
        BoardHurt = 6,
    }

    /// <summary>棋盘事件声明式动作触发的纯逻辑解析、冷却与 Idle 安全判定工具。</summary>
    public static class BoardAnimTriggerLogic
    {
        private const string Prefix = "BoardAnimTrigger:";
        public const float DefaultCooldownSec = 1.5f;

        public static bool TryParseTarget(
            string target,
            string fallbackEventRaw,
            out int heroId,
            out int skinId,
            out bool isWildcard,
            out BoardAnimEventKind eventKind)
        {
            heroId = 0;
            skinId = 0;
            isWildcard = false;
            eventKind = BoardAnimEventKind.None;

            if (string.IsNullOrWhiteSpace(target) || !target.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string spec = target.Substring(Prefix.Length).Trim();
            if (spec.Length == 0) return false;

            int slash = spec.IndexOf('/');
            string left = slash >= 0 ? spec.Substring(0, slash).Trim() : spec;
            string right = slash >= 0 ? spec.Substring(slash + 1).Trim() : (fallbackEventRaw ?? "").Trim();

            if (!TryParseEventKind(right, out eventKind))
                return false;

            if (string.Equals(left, "*", StringComparison.Ordinal) || string.Equals(left, "Any", StringComparison.OrdinalIgnoreCase))
            {
                isWildcard = true;
                return true;
            }

            int colon = left.IndexOf(':');
            if (colon > 0)
            {
                if (!int.TryParse(left.Substring(0, colon).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                    return false;
                string sStr = left.Substring(colon + 1).Trim();
                if (sStr.Length > 0 && !int.TryParse(sStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out skinId))
                    return false;
                if (skinId < 0) return false;
                return true;
            }

            if (!int.TryParse(left, NumberStyles.Integer, CultureInfo.InvariantCulture, out heroId) || heroId <= 0)
                return false;
            return true;
        }

        public static bool TryParseEventKind(string raw, out BoardAnimEventKind kind)
        {
            kind = BoardAnimEventKind.None;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            string t = raw.Trim();
            if (EqualsCI(t, "HandGained") || EqualsCI(t, "DrawCard") || EqualsCI(t, "CardDrawn") || EqualsCI(t, "HandIncreased"))
            {
                kind = BoardAnimEventKind.HandGained;
                return true;
            }
            if (EqualsCI(t, "CardUsed") || EqualsCI(t, "UseCard") || EqualsCI(t, "EffectCardUsed") || EqualsCI(t, "QuickCardUsed"))
            {
                kind = BoardAnimEventKind.CardUsed;
                return true;
            }
            if (EqualsCI(t, "ShopBought") || EqualsCI(t, "ShopPurchase") || EqualsCI(t, "BuyCard"))
            {
                kind = BoardAnimEventKind.ShopBought;
                return true;
            }
            if (EqualsCI(t, "RewardSelected") || EqualsCI(t, "RelicSelected") || EqualsCI(t, "RewardCardSelected"))
            {
                kind = BoardAnimEventKind.RewardSelected;
                return true;
            }
            if (EqualsCI(t, "BoardHeal") || EqualsCI(t, "Heal") || EqualsCI(t, "HpGained"))
            {
                kind = BoardAnimEventKind.BoardHeal;
                return true;
            }
            if (EqualsCI(t, "BoardHurt") || EqualsCI(t, "Hurt") || EqualsCI(t, "BoardDamage") || EqualsCI(t, "Damage"))
            {
                kind = BoardAnimEventKind.BoardHurt;
                return true;
            }
            return false;
        }

        public static double ResolveCooldownSec(float? configured)
        {
            if (!configured.HasValue) return DefaultCooldownSec;
            float v = configured.Value;
            if (float.IsNaN(v) || float.IsInfinity(v) || v < 0f) return 0.0;
            return Math.Min(v, 300.0);
        }

        public static bool CanFireAfterCooldown(long lastFireUtcTicks, long nowUtcTicks, double cooldownSec)
        {
            if (cooldownSec <= 0.0 || lastFireUtcTicks <= 0) return true;
            long requiredTicks = (long)(cooldownSec * TimeSpan.TicksPerSecond);
            return nowUtcTicks - lastFireUtcTicks >= requiredTicks;
        }

        /// <summary>检测手牌数量变化是否为严格增加（忽略首帧同步 prevCount &lt; 0）。</summary>
        public static bool IsHandGain(int previousCount, int newCount)
        {
            return previousCount >= 0 && newCount > previousCount;
        }

        /// <summary>仅当角色处于棋盘 Idle 状态（未行走、非阵亡/住院/睡眠、非战斗演出）时允许触发。</summary>
        public static bool IsBoardActorIdle(bool isWalking, bool isDead, bool isHospitalized, bool isSleeping, bool isInBattleDirector, string currentSpriteAction)
        {
            if (isInBattleDirector || isWalking || isDead || isHospitalized || isSleeping)
                return false;
            if (string.IsNullOrEmpty(currentSpriteAction))
                return true;
            return currentSpriteAction.StartsWith("Idle", StringComparison.OrdinalIgnoreCase);
        }

        private static bool EqualsCI(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
