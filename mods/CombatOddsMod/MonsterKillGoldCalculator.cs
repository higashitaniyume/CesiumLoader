using System;
using System.Collections.Generic;

namespace CombatOddsMod
{
    /// <summary>怪物击败星币奖励的拆分结果（纯数据，便于棋盘胶囊、战斗面板与单元测试复用）。</summary>
    internal readonly struct MonsterKillGoldResult
    {
        public MonsterKillGoldResult(
            int totalGold,
            int baseGold,
            int extraGold,
            int stolenGold,
            int banditBonus,
            bool isThiefOrBandit)
        {
            TotalGold = totalGold;
            BaseGold = baseGold;
            ExtraGold = extraGold;
            StolenGold = stolenGold;
            BanditBonus = banditBonus;
            IsThiefOrBandit = isThiefOrBandit;
        }

        public int TotalGold { get; }
        public int BaseGold { get; }
        public int ExtraGold { get; }
        public int StolenGold { get; }
        public int BanditBonus { get; }
        public bool IsThiefOrBandit { get; }
        public bool HasBonus => ExtraGold > 0;
    }

    /// <summary>
    /// 怪物被击倒时的星币奖励计算（纯逻辑，零游戏/UI 依赖）。
    ///
    /// 依据 3.3.0 GameData_CN 配表、反编译逻辑与实机回放核对：
    ///   - 普通/精英怪物：击倒掉落实时 <c>Property.gold</c>（开局由服务器初始化为 <c>MonsterInfoConfigure.Gold</c>，
    ///     例如闹钟猫头鹰 6、采集小熊 8、玩具恐龙 13、Boss 0；1002 等偷币怪也会直接累加进自身 <c>Property.gold</c>）。
    ///   - 小偷（HeroId = 1001，基础 5 星币，被动 100111【偷窃】）：
    ///     经过角色夺取 4 星币并直接加到自身 <c>Property.gold</c>，被击倒时掉落自身携带的全部星币。
    ///     （<c>Buff 10011101</c> 为隐藏被动光环，并非偷币计数器，不能把它的层数当星币加进去。）
    ///   - 大盗（HeroId = 1070，基础 6 星币，被动 107011【盗亦有道】，Buff 10701102【意外之财】记录累计夺取星币）：
    ///     被击倒时给予基础星币 + 累计夺取星币；若未夺取过星币（0）或累计夺取 ≥ 12 星币，额外再给予 6 星币。
    /// </summary>
    internal static class MonsterKillGoldCalculator
    {
        public const int ThiefHeroId = 1001;
        public const int BanditHeroId = 1070;

        public const int BanditStolenBuffId = 10701102; // 【意外之财】：累计夺取星币

        public const int BanditExtraBonus = 6;
        public const int BanditHighBonusThreshold = 12;

        public static MonsterKillGoldResult Calculate(
            int heroId,
            int configGold,
            int liveHeroGold,
            IReadOnlyList<CombatMath.TargetBuff> buffs)
        {
            int cfg = Math.Max(0, configGold);
            int live = Math.Max(0, liveHeroGold);

            if (heroId == BanditHeroId)
            {
                int buffStolen = SumBuffProgress(buffs, BanditStolenBuffId);
                int liveExtra = Math.Max(0, live - cfg);
                // 无论服务器是否同步把偷取星币加进 Hero.Gold，都不重复计算
                int stolen = Math.Max(buffStolen, liveExtra);
                int carried = Math.Max(live, cfg + stolen);
                int banditBonus = (stolen == 0 || stolen >= BanditHighBonusThreshold) ? BanditExtraBonus : 0;
                int total = carried + banditBonus;
                int extra = Math.Max(0, total - cfg);
                return new MonsterKillGoldResult(
                    totalGold: total,
                    baseGold: cfg,
                    extraGold: extra,
                    stolenGold: stolen,
                    banditBonus: banditBonus,
                    isThiefOrBandit: true);
            }

            if (heroId == ThiefHeroId)
            {
                int carried = live > 0 ? live : cfg;
                int stolen = Math.Max(0, carried - cfg);
                return new MonsterKillGoldResult(
                    totalGold: carried,
                    baseGold: cfg,
                    extraGold: stolen,
                    stolenGold: stolen,
                    banditBonus: 0,
                    isThiefOrBandit: true);
            }

            // 其它怪物：实时 Hero.Gold 优先，若为 0 则回退配表基础值（Boss 两者均为 0，返回 0 不显示）
            int normalTotal = live > 0 ? live : cfg;
            int normalExtra = Math.Max(0, normalTotal - cfg);
            return new MonsterKillGoldResult(
                totalGold: normalTotal,
                baseGold: cfg,
                extraGold: normalExtra,
                stolenGold: normalExtra,
                banditBonus: 0,
                isThiefOrBandit: false);
        }

        public static string FormatPillText(int totalGold)
        {
            return totalGold > 0 ? ("+" + totalGold) : string.Empty;
        }

        public static string FormatCombatSummary(MonsterKillGoldResult r)
        {
            if (r.TotalGold <= 0) return string.Empty;
            if (!r.HasBonus)
            {
                return "🪙 击倒奖励 +" + r.TotalGold + " 星币";
            }

            var parts = new List<string>(3);
            if (r.BaseGold > 0) parts.Add("基础 " + r.BaseGold);
            if (r.StolenGold > 0)
            {
                parts.Add((r.BanditBonus > 0 || r.IsThiefOrBandit ? "偷取 " : "额外 ") + r.StolenGold);
            }
            if (r.BanditBonus > 0)
            {
                parts.Add("盗亦有道 +" + r.BanditBonus);
            }
            if (parts.Count <= 1)
            {
                return "🪙 击倒奖励 +" + r.TotalGold + " 星币";
            }
            return "🪙 击倒奖励 +" + r.TotalGold + " 星币（" + string.Join(" + ", parts.ToArray()) + "）";
        }

        private static int SumBuffProgress(IReadOnlyList<CombatMath.TargetBuff> buffs, int buffId)
        {
            if (buffs == null || buffs.Count == 0) return 0;
            int sum = 0;
            for (int i = 0; i < buffs.Count; i++)
            {
                if (buffs[i].BuffId == buffId && buffs[i].Layers > 0)
                {
                    sum += buffs[i].Layers;
                }
            }
            return sum;
        }
    }
}
