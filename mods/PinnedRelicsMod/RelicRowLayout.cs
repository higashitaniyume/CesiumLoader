using System;

namespace PinnedRelicsMod
{
    /// <summary>
    /// 左侧玩家信息栏（UICom_PlayerInfo）的 4 行垂直槽位计算与与 CombatOddsMod（手牌/CD 微标）的单向避让。
    ///
    /// 槽位编号（默认 2，保持贴昵称条上缘）：
    ///   1 = 名字上方（上层，距上一槽星币条下缘 1px）
    ///   2 = 名字上方（下层，贴昵称条上缘）
    ///   3 = 名字下方（上层，贴星币条下缘）
    ///   4 = 名字下方（下层，距下一槽昵称条上缘 1px）
    ///
    /// 冲突规则（与 CombatOddsMod 互补，单向收敛无乒乓）：
    ///   - 筹码仅在自身配置内层 2/3 且检测到手牌/CD 实际占据同号时，向外退至 1/4；
    ///   - 自身配置外层 1/4 时不动（此时若同号，由 CombatOddsMod 退至内层 2/3）。
    /// </summary>
    internal static class RelicRowLayout
    {
        internal const int DefaultPosition = 2;
        internal const float DefaultNameBarTopY = 25f;
        internal const float DefaultCoinBarBottomY = 107f;
        internal const float DefaultStartX = 136f;
        internal const float ChipRowHeight = 27f;
        internal const float RowGap = 2f;
        internal const float NameBarGap = 1f;
        internal const float MaxSharedSideIconSize = 28f;
        internal const string HandChipNodeName = "cesium-hand-count";
        internal const string CooldownChipNodeName = "cesium-skill-cooldown";

        internal static int NormalizePosition(int value, int fallback = DefaultPosition)
        {
            return value >= 1 && value <= 4 ? value : fallback;
        }

        internal static int ParsePosition(double rawValue, int fallback = DefaultPosition)
        {
            if (double.IsNaN(rawValue) || double.IsInfinity(rawValue)) return fallback;
            int rounded = (int)Math.Round(rawValue, MidpointRounding.AwayFromZero);
            return NormalizePosition(rounded, fallback);
        }

        internal static float ResolveNameBarTopY(float measuredNameBarTopY)
        {
            return measuredNameBarTopY > 15f && measuredNameBarTopY < 50f
                ? measuredNameBarTopY
                : DefaultNameBarTopY;
        }

        internal static float ResolveCoinBarBottomY(float measuredCoinBarBottomY)
        {
            return measuredCoinBarBottomY > 85f && measuredCoinBarBottomY < 120f
                ? measuredCoinBarBottomY
                : DefaultCoinBarBottomY;
        }

        internal static float ResolveStartX(float headRight)
        {
            return headRight > 120f ? Math.Max(DefaultStartX, headRight - 1f) : DefaultStartX;
        }

        internal static int ClassifyRowSlot(float centerY, float measuredNameBarTopY, float measuredCoinBarBottomY)
        {
            float nameTop = ResolveNameBarTopY(measuredNameBarTopY);
            float coinBottom = ResolveCoinBarBottomY(measuredCoinBarBottomY);
            float aboveSplit = nameTop - NameBarGap - ChipRowHeight - RowGap * 0.5f; // 默认 -4
            float midSplit = (nameTop + coinBottom) * 0.5f;                          // 默认 66
            float belowSplit = coinBottom + RowGap + ChipRowHeight + RowGap * 0.5f;  // 默认 137
            if (centerY < aboveSplit) return 1;
            if (centerY < midSplit) return 2;
            if (centerY < belowSplit) return 3;
            return 4;
        }

        internal static bool IsSameSide(int slotA, int slotB)
        {
            if (slotA < 1 || slotA > 4 || slotB < 1 || slotB > 4) return false;
            return (slotA <= 2) == (slotB <= 2);
        }

        internal static int ResolveEffectiveSlot(int configuredSlot, int visibleChipsSlot)
        {
            int slot = NormalizePosition(configuredSlot, DefaultPosition);
            if (slot == 2 && visibleChipsSlot == 2) return 1;
            if (slot == 3 && visibleChipsSlot == 3) return 4;
            return slot;
        }

        internal static float ResolveEffectiveIconSize(float configuredSize, int effectiveSlot, bool hasSameSideChips)
        {
            int slot = NormalizePosition(effectiveSlot, DefaultPosition);
            if (slot == 1 || slot == 4 || hasSameSideChips)
            {
                return Math.Min(configuredSize, MaxSharedSideIconSize);
            }
            return configuredSize;
        }

        internal static float ResolveRowTopY(
            int effectiveSlot,
            float measuredNameBarTopY,
            float measuredCoinBarBottomY,
            float effectiveSize,
            float offsetY)
        {
            int slot = NormalizePosition(effectiveSlot, DefaultPosition);
            float nameTop = ResolveNameBarTopY(measuredNameBarTopY);
            float coinBottom = ResolveCoinBarBottomY(measuredCoinBarBottomY);
            // 默认 offsetY = -1 在位置 2 保留原公式 nameTop - size - 1；其余行以 offsetAdjust = offsetY + 1 对齐到默认 0 微调。
            float offsetAdjust = offsetY + 1f;
            switch (slot)
            {
                case 1:
                    return (nameTop - NameBarGap - ChipRowHeight - RowGap) - effectiveSize + offsetAdjust;
                case 3:
                    return coinBottom + RowGap + offsetAdjust;
                case 4:
                    float outerStart = coinBottom + RowGap + ChipRowHeight + RowGap; // 默认 138
                    float nextSlotLimit = coinBottom + RowGap + ChipRowHeight + RowGap + ChipRowHeight - effectiveSize; // 默认 165 - size
                    return Math.Min(outerStart, nextSlotLimit) + offsetAdjust;
                default:
                    return nameTop - effectiveSize + offsetY;
            }
        }
    }
}
