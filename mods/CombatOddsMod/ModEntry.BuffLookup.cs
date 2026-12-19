using System;
using System.Collections.Generic;
using System.Text;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Manifests;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.UserInterface;
using GameLogic;
using Tools;
using party.model;

namespace CombatOddsMod
{
    public static partial class ModEntry
    {
        /// <summary>
        /// 读目标身上的实时 buff, 换算成普通投牌战斗的受伤修正(易伤/减伤/免疫)。
        /// <paramref name="sourceHeroId"/> 是这一击的施加者角色 id(战斗里的攻方 HeroId),
        /// 供【渊蚀印记】这类只对特定来源生效的 buff 判断是否计入; 未知传 0。
        /// </summary>
        private static CombatMath.BuffAdjustment BuffAdjOf(long targetId, CombatMath.DamageContext context = CombatMath.DamageContext.NormalBattle, long causeId = 0, bool targetIsMonster = true, int sourceHeroId = 0, bool excludeOneShot = false)
        {
            // MapEvent damage (notably Garden Courtyard's Phoenix skill) is already
            // server-resolved and must not be treated as ordinary received damage.
            if (context == CombatMath.DamageContext.MapEvent)
            {
                return new CombatMath.BuffAdjustment
                {
                    Delta = 0,
                    Immune = false,
                    Applied = new List<string>(),
                    ContextOnly = new List<string>(),
                };
            }

            try
            {
                var tb = TargetBuffsOf(targetId);
                if (tb.Count > 0)
                    return CombatMath.EvaluateTargetBuffs(tb, _buffTable, context, causeId, targetIsMonster, sourceHeroId, excludeOneShot);
            }
            catch { }
            return new CombatMath.BuffAdjustment
            {
                Delta = 0,
                Immune = false,
                Applied = new List<string>(),
                ContextOnly = new List<string>(),
            };
        }

        /// <summary>
        /// 读攻方身上的实时 buff，换算成这一击的额外造成伤害修正（如艾玛【拿出勇气】、筹码【仪礼剑】/【甜点旗帜】）。
        /// </summary>
        private static CombatMath.BuffAdjustment AttackerBuffAdjOf(long attackerId,
            CombatMath.DamageContext context = CombatMath.DamageContext.NormalBattle, bool excludeOneShot = false)
        {
            if (attackerId == 0 || context == CombatMath.DamageContext.MapEvent)
            {
                return new CombatMath.BuffAdjustment
                {
                    Delta = 0,
                    Immune = false,
                    Applied = new List<string>(),
                    ContextOnly = new List<string>(),
                };
            }

            try
            {
                var ab = TargetBuffsOf(attackerId);
                if (ab.Count > 0)
                    return CombatMath.EvaluateAttackerBuffs(ab, _attackerBuffTable, context, excludeOneShot);
            }
            catch { }
            return new CombatMath.BuffAdjustment
            {
                Delta = 0,
                Immune = false,
                Applied = new List<string>(),
                ContextOnly = new List<string>(),
            };
        }

        /// <summary>
        /// 渊蚀印记“进入战斗即 +1”：本场首次见到的层数记为进入前基准，
        /// 服务器落层前面板按 基准+1 预期（每层 +1），已落层后不再重复叠加。
        /// 仅用于投牌战斗预测（非投牌/实际伤害日志），且只在赛克斯系打怪时参与。
        /// 返回需要追加到 Delta 的量（0 或 1）。
        /// </summary>
        private static int SeaxEntryMarkExtra(long targetId, int attackerHeroId, bool targetIsMonster, bool targetImmune, long battleId, CombatMath.BuffAdjustment badj, bool previewEntryMark = false)
        {
            try
            {
                if (!CombatMath.IsSeaxDamageCause(attackerHeroId)) return 0;
                if (!targetIsMonster || targetImmune) return 0;
                if (previewEntryMark)
                {
                    if (badj.Applied != null)
                        badj.Applied.Add("渊蚀印记 入战+1");
                    return 1;
                }
                if (battleId <= 0) return 0;
                int cur = 0;
                var tb = TargetBuffsOf(targetId);
                if (tb != null)
                {
                    for (int i = 0; i < tb.Count; i++)
                    {
                        if (tb[i].BuffId == CombatMath.AbyssMarkBuffId)
                        {
                            cur = Math.Max(0, tb[i].Layers);
                            break;
                        }
                    }
                }
                if (_abyssBattleId != battleId)
                {
                    _abyssBattleId = battleId;
                    _abyssBaselineLayers = cur;
                }
                int baseline = _abyssBaselineLayers < 0 ? cur : _abyssBaselineLayers;
                // 进入前（cur == baseline）：预期 baseline+1；已落层（cur > baseline）：用当前，不重复加。
                int expected = cur <= baseline ? baseline + 1 : cur;
                int extra = expected - cur;
                if (extra <= 0) return 0;
                if (badj.Applied != null)
                    badj.Applied.Add("渊蚀印记 入战+1");
                return extra;
            }
            catch { return 0; }
        }

        /// <summary>
        /// 防守方 buff/标记指纹，仅用于刷新判定（进去重键）。
        /// 攻防/牌点不变、只有 buff/标记单独变更时用它触发重算，
        /// 覆盖易伤/标记/摩西等一切影响击倒判定的 buff。
        /// </summary>
        private static string BuffFingerprint(long targetId)
        {
            try
            {
                var tb = TargetBuffsOf(targetId);
                if (tb == null || tb.Count == 0) return string.Empty;
                var sb = new StringBuilder();
                foreach (var b in tb)
                {
                    sb.Append(b.BuffId);
                    sb.Append(':');
                    sb.Append(b.Layers);
                    sb.Append(',');
                }
                return sb.ToString();
            }
            catch { return string.Empty; }
        }

        /// <summary>
        /// 读取目标身上的 buff 与<b>原始进度</b>。SDK 的 <see cref="Players.BuffsOf"/> 会把进度 0
        /// 兜底成 1 层(方便展示), 但游戏在层数归零后仍可能保留该条目: 幽魂暗巷的科学怪人初始
        /// 3 层【深度改造】, 三个人工生命体被击倒各移除 1 层后只剩 0 层图标, 而 BOSS 已经可以
        /// 被攻击。照兜底层数算会一直显示"目标免疫这一击", 所以这里直接读 <c>Buff.Progress</c>。
        /// 数据源顺序与 SDK 一致: 实时容器 → Hero 快照 → SDK 列表(最后兜底)。
        /// </summary>
        internal static List<CombatMath.TargetBuff> TargetBuffsOf(long targetId)
        {
            var list = new List<CombatMath.TargetBuff>();
            bool found = false;
            try
            {
                // 与游戏 buff 界面同源的实时容器优先; 容器存在但为空 = 真的没有 buff(不能回退旧快照)。
                var live = Players.Get(targetId)?.buffContainer?._buffDict;
                if (live != null)
                {
                    foreach (var pair in live)
                    {
                        var b = pair.Value;
                        if (b == null) continue;
                        list.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                    }
                    found = true;
                }
            }
            catch { }

            if (!found)
            {
                try
                {
                    var hero = Players.Get(targetId)?.player?.Hero ?? RoomHeroOf(targetId);
                    if (hero?.Buffs != null)
                    {
                        foreach (var pair in hero.Buffs)
                        {
                            var b = pair.Value;
                            if (b == null) continue;
                            list.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                        }
                        found = true;
                    }
                }
                catch { }
            }

            if (!found)
            {
                // 两条路都取不到时退回 SDK 列表(层数已兜底 ≥1)。
                try
                {
                    foreach (var b in Players.BuffsOf(targetId))
                        list.Add(new CombatMath.TargetBuff(b.BuffId, b.Layers));
                }
                catch { }
            }

            // 标记(10006)不在 buff 容器里, 单独从 MarkNum/MarkCount 补一条。
            return CombatMath.WithMarkLayers(list, MarkLayersOf(targetId));
        }

        /// <summary>
        /// 标记层数。游戏把标记存在 <c>Hero.MarkNum</c>, 战斗内实时值为
        /// <c>BattleProperty.MarkCount</c>(buff 10006 的进度), 不在 buffContainer / Hero.Buffs 里。
        /// 读不到时返回 0, 不影响其他 buff。
        /// </summary>
        private static int MarkLayersOf(long unitId)
        {
            try
            {
                var pd = Players.Get(unitId);
                if (pd?.Property?.MarkCount != null)
                {
                    // 实时属性是权威值：标记被消耗后这里是 0，不能再回退到 Hero.MarkNum 的旧快照。
                    return Math.Max(0, pd.Property.MarkCount.property.Value);
                }
            }
            catch { }
            try
            {
                var hero = Players.Get(unitId)?.player?.Hero ?? RoomHeroOf(unitId);
                if (hero != null) return Math.Max(0, hero.MarkNum);
            }
            catch { }
            return 0;
        }

        /// <summary>不在战斗玩家表里的单位(怪物/观战对象)从房间花名册取 Hero 快照。</summary>
        private static Hero RoomHeroOf(long unitId)
        {
            try
            {
                var room = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo;
                if (room == null) return null;
                if (room.Players != null)
                    foreach (var p in room.Players)
                        if (p != null && p.Id == unitId && p.Hero != null) return p.Hero;
                if (room.Monsters != null)
                    foreach (var m in room.Monsters)
                        if (m != null && m.Id == unitId && m.Hero != null) return m.Hero;
            }
            catch { }
            return null;
        }


        private static int HpOf(long playerId)
        {
            try
            {
                var pd = Players.Get(playerId);
                if (pd != null && pd.Property != null && pd.Property.HP != null)
                    return pd.Property.HP.Value;
            }
            catch { }
            // 回退: 观战他人战斗时, 对手/怪物可能不在 battle.PlayerDatas 里,
            // 从房间花名册(含 Players + Monsters)按 id 找当前血量。
            try
            {
                foreach (var s in Players.Roster())
                    if (s.Id == playerId) return s.Hp;
            }
            catch { }
            return 0;
        }

        /// <summary>读取单位的面板攻击力（不含筹码战斗临时加攻，供照【降神】追击使用）。</summary>
        internal static int PanelAtkOf(long unitId)
        {
            try
            {
                var pd = Players.Get(unitId);
                if (pd != null && pd.Property != null && pd.Property.ATK != null)
                    return Math.Max(0, pd.Property.ATK.Value);
            }
            catch { }
            try
            {
                var hero = Players.Get(unitId)?.player?.Hero ?? RoomHeroOf(unitId);
                if (hero != null) return Math.Max(0, hero.Attack);
            }
            catch { }
            return 0;
        }

        /// <summary>读取单位的面板防御力（不含防御骰，供照【降神】追击使用）。</summary>
        private static int PanelDefOf(long unitId, int fallbackInitDef)
        {
            try
            {
                var pd = Players.Get(unitId);
                if (pd != null && pd.Property != null && pd.Property.DEF != null)
                    return Math.Max(0, pd.Property.DEF.Value);
            }
            catch { }
            try
            {
                var hero = Players.Get(unitId)?.player?.Hero ?? RoomHeroOf(unitId);
                if (hero != null) return Math.Max(0, hero.Defense);
            }
            catch { }
            return Math.Max(0, fallbackInitDef);
        }

        private static bool ContainsBuff(List<CombatMath.TargetBuff> buffs, int buffId)
        {
            if (buffs == null || buffs.Count == 0) return false;
            for (int i = 0; i < buffs.Count; i++)
                if (buffs[i].BuffId == buffId) return true;
            return false;
        }

        private static bool HasBuffId(long unitId, int buffId)
        {
            try { return ContainsBuff(TargetBuffsOf(unitId), buffId); }
            catch { return false; }
        }

        private static int CountBuffLayers(List<CombatMath.TargetBuff> buffs, int buffId)
        {
            if (buffs == null || buffs.Count == 0) return 0;
            int sum = 0;
            for (int i = 0; i < buffs.Count; i++)
                if (buffs[i].BuffId == buffId && buffs[i].Layers > 0) sum += buffs[i].Layers;
            return sum;
        }

        /// <summary>读取单位实时充能层数（BattleProperty.EnergyNum 优先，回退 Hero.EnergyNum）。</summary>
        private static int EnergyOf(long unitId)
        {
            try
            {
                var pd = Players.Get(unitId);
                if (pd?.Property?.EnergyNum != null)
                    return Math.Max(0, pd.Property.EnergyNum.property.Value);
            }
            catch { }
            try
            {
                var hero = Players.Get(unitId)?.player?.Hero ?? RoomHeroOf(unitId);
                if (hero != null) return Math.Max(0, hero.EnergyNum);
            }
            catch { }
            return 0;
        }

        /// <summary>判断单位是否持有指定筹码（同时检查筹码列表与关联 Buff，兼顾自己/队友/观战）。</summary>
        private static bool HasRelicOrBuff(long unitId, int relicId, int buffId, List<CombatMath.TargetBuff> cachedBuffs = null)
        {
            try
            {
                var pd = Players.Get(unitId);
                var ids = pd?.GetRelicIds();
                if (ids != null)
                {
                    for (int i = 0; i < ids.Count; i++)
                        if (ids[i] == relicId) return true;
                }
            }
            catch { }
            var buffs = cachedBuffs ?? TargetBuffsOf(unitId);
            return ContainsBuff(buffs, buffId);
        }

        /// <summary>
        /// 查找场上存活的照（HeroId=124），优先匹配带有施放标记(1240201)的那位。
        /// 实测追击只吃照的实时面板攻击(Property.ATK)与【狐光】层数，不叠加筹码加攻。
        /// </summary>
        private static bool FindActiveZhao(out long zhaoId, out int zhaoPanelAtk, out int rawFoxLight)
        {
            zhaoId = 0;
            zhaoPanelAtk = 0;
            rawFoxLight = 0;
            long fallbackId = 0;
            try
            {
                foreach (var pd in Players.All())
                {
                    if (pd?.player?.Hero == null) continue;
                    if (pd.characterType == CharacterType.Monster) continue;
                    if (pd.player.Hero.HeroId != CombatMath.ZhaoHeroId) continue;
                    long id = pd.player.Id;
                    if (HpOf(id) <= 0) continue;
                    if (CombatMath.HasZhaoCasterBuff(TargetBuffsOf(id)))
                    {
                        zhaoId = id;
                        break;
                    }
                    if (fallbackId == 0) fallbackId = id;
                }
            }
            catch { }

            if (zhaoId == 0 && fallbackId == 0)
            {
                try
                {
                    var roomPlayers = SimpleSingletonProvider<GameLogicManager>.inst?.room?.curRoomInfo?.Players;
                    if (roomPlayers != null)
                    {
                        foreach (var p in roomPlayers)
                        {
                            if (p?.Hero == null || p.Hero.HeroId != CombatMath.ZhaoHeroId) continue;
                            long id = p.Id;
                            if (HpOf(id) <= 0) continue;
                            if (CombatMath.HasZhaoCasterBuff(TargetBuffsOf(id)))
                            {
                                zhaoId = id;
                                break;
                            }
                            if (fallbackId == 0) fallbackId = id;
                        }
                    }
                }
                catch { }
            }

            if (zhaoId == 0) zhaoId = fallbackId;
            if (zhaoId == 0) return false;
            zhaoPanelAtk = PanelAtkOf(zhaoId);
            rawFoxLight = CombatMath.FoxLightStacks(TargetBuffsOf(zhaoId));
            return true;
        }

        /// <summary>
        /// 计算当前战斗内有效的【狐光】层数：若在攻方尚未出牌时即观测到本场战斗，
        /// 则以入战基准 + 本场已打出的 ≥2 费攻击牌张数兜底，避免服务器落层延迟导致漏算；
        /// 已落层时取两者较大值，不重复叠加。
        /// </summary>
        private static int EffectiveFoxLightInBattle(long battleId, BattleRole atk, int curFoxLight)
        {
            if (battleId <= 0 || atk == null) return curFoxLight;
            try
            {
                if (_foxBattleId != battleId)
                {
                    _foxBattleId = battleId;
                    _foxBaselineLayers = (atk.UseCards != null && atk.UseCards.Count == 0) ? curFoxLight : -1;
                }
                if (_foxBaselineLayers < 0) return curFoxLight;
                int highCost = CardPointHelper.CountPlayedHighCostAttackCards(atk, 2);
                return Math.Max(curFoxLight, _foxBaselineLayers + highCost);
            }
            catch { return curFoxLight; }
        }

        private static string SafeName(BattleRole role)
        {
            try { return Names.BattleRole(role); }
            catch { return role != null ? ("P" + role.PlayerId) : "?"; }
        }

        /// <summary>读取防守方摩西 PVE 被动【精密技巧】层数及闪避最小骰点。</summary>
        private static int ReadMosesDodgeInfo(BattleRole def, out bool hasPrecision)
        {
            hasPrecision = false;
            if (def == null || _cfg == null || !_cfg.ShowMosesDodge) return 0;
            if (SafeInt(() => def.HeroId) != CombatMath.MosesHeroId) return 0;
            var mosesBuffs = TargetBuffsOf(def.PlayerId);
            int stacks = CombatMath.MosesDodgeStacks(CombatMath.MosesHeroId, mosesBuffs);
            for (int i = 0; i < mosesBuffs.Count; i++)
            {
                if (mosesBuffs[i].BuffId != CombatMath.PrecisionBuffId) continue;
                hasPrecision = true;
                break;
            }
            return stacks;
        }

        private static int SafeInt(Func<int> f) { try { return f(); } catch { return 0; } }
        private static bool SafeBool(Func<bool> f) { try { return f(); } catch { return false; } }
    }
}
