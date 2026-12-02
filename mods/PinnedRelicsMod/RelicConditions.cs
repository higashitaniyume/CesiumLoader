namespace PinnedRelicsMod
{
    /// <summary>
    /// Live values a relic condition may depend on. -1 means the value could not be read;
    /// a condition that depends on an unknown value is treated as met (never grey by guess).
    /// </summary>
    internal struct RelicState
    {
        internal int Hp, MaxHp, Gold, Salary, Energy, Crime;

        internal static RelicState Unknown => new RelicState { Hp = -1, MaxHp = -1, Gold = -1, Salary = -1, Energy = -1, Crime = -1 };
    }

    /// <summary>
    /// Whether a relic's effect is currently in force, judged only from values the client already has.
    /// Pure logic with no game references, so it is covered by the offline checks.
    /// Conditions follow the game's own relic descriptions (Relic + STRRelic tables).
    /// Relics without a state condition (flat stats, on-hit/on-turn triggers) always count as active.
    /// </summary>
    internal static class RelicConditions
    {
        internal const int KnifeBasic = 50010;      // 美工刀-初级：生命值为满时
        internal const int KnifeSharp = 50011;      // 美工刀-锋利：生命值为满时
        internal const int Flashlight = 50013;      // 手电筒-强光：每 4 层星光攻击力 +1
        internal const int Adrenaline = 50024;      // 肾上腺素-高效：生命值不超过上限 50% 时
        internal const int CoinHammer = 50043;      // 星币锤：持有星币大于 20 时
        internal const int BrokenWatch = 50080;     // 时间怀表(破碎)：已失去功能
        internal const int Whetstone = 50082;       // 磨刀石：生命值不超过上限 50% 时
        internal const int EnergyRecycle = 50084;   // 能量回收：充能大于 5 时移速 +1
        internal const int ElectricSword = 50085;   // 电流剑：充能大于 7 时攻击力 +2
        internal const int Airbag = 50086;          // 安全气囊：消耗 6 层充能抵挡致命伤害
        internal const int ElectricCore = 50089;    // 电流核心：消耗 5 层充能缩减冷却
        internal const int Railgun = 50091;         // 电磁炮：消耗 4 层充能造成范围伤害
        internal const int Magnifier = 50092;       // 放大镜：每层罪证攻击力、防御力 +1

        /// <summary>True when the relic has a condition this mod can evaluate.</summary>
        internal static bool IsConditional(int relicId)
        {
            switch (relicId)
            {
                case KnifeBasic: case KnifeSharp: case Flashlight: case Adrenaline: case CoinHammer:
                case BrokenWatch: case Whetstone: case EnergyRecycle: case ElectricSword: case Airbag:
                case ElectricCore: case Railgun: case Magnifier:
                    return true;
                default:
                    return false;
            }
        }

        internal static bool IsActive(int relicId, RelicState s)
        {
            switch (relicId)
            {
                case KnifeBasic:
                case KnifeSharp:
                    return HpKnown(s) ? s.Hp > 0 && s.Hp >= s.MaxHp : true;
                case Adrenaline:
                case Whetstone:
                    // "不超过 50%": hp <= maxHp / 2 without rounding (hp * 2 <= maxHp).
                    return HpKnown(s) ? s.Hp > 0 && s.Hp * 2 <= s.MaxHp : true;
                case CoinHammer: return AtLeast(s.Gold, 21);
                case Flashlight: return AtLeast(s.Salary, 4);
                case EnergyRecycle: return AtLeast(s.Energy, 6);
                case ElectricSword: return AtLeast(s.Energy, 8);
                case Airbag: return AtLeast(s.Energy, 6);
                case ElectricCore: return AtLeast(s.Energy, 5);
                case Railgun: return AtLeast(s.Energy, 4);
                case Magnifier: return AtLeast(s.Crime, 1);
                case BrokenWatch: return false;
                default: return true;
            }
        }

        private static bool HpKnown(RelicState s) { return s.Hp >= 0 && s.MaxHp > 0; }

        private static bool AtLeast(int value, int threshold) { return value < 0 || value >= threshold; }
    }
}
