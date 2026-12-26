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
        private static string _lastOverlayText;
        private static bool _challengePreviewActive;
        private static string _challengePreviewKey;

        private static void OnBattlePhaseChanged(Battle b, BattlePhase phase)
        {
            // 攻方刚投骰: 投出 0 点时 Atk/Point 都不变, BattleUpdate 会被去重, 这里补一次重算。
            // 若投出 1..6 点且当前快照的 Attacker.Point 仍为 0（5038 先到、1007 尚未到达的动画期），
            // 不能拿未加骰点的旧快照重算，否则会把攻方当成 0 骰点导致概率暴跌、动画结束后再回弹。
            if (phase != BattlePhase.AttackerRolled || b?.Attacker == null) return;
            if (!BattleRollState.IsAttackerRollSynced(GameEvents.AttackerPoint, SafeInt(() => b.Attacker.Point))) return;
            OnBattleUpdate(b);
        }

        private static void OnBattleUpdate(Battle b)
        {
            try
            {
                if (b == null || b.Attacker == null || b.Defender == null) return;
                if (b.IsEnd) { _lastBattle = null; _abyssBattleId = -1; _abyssBaselineLayers = -1; _foxBattleId = -1; _foxBaselineLayers = -1; Clear(); return; }

                _lastBattle = b;
                _challengePreviewActive = false;
                _challengePreviewKey = null;
                RenderBattle(b, isChallengePreview: false);
            }
            catch (Exception e)
            {
                SdkLog.Warn("CombatOdds", "战斗计算异常(已跳过本次): " + e.Message);
            }
        }

        private static void RenderBattle(Battle b, bool isChallengePreview, PreBattleSimResult preBattleSim = null)
        {
            var atk = b.Attacker;
            var def = b.Defender;

            bool iAmDefender = Players.IsSelf(def.PlayerId);
            bool iAmAttacker = Players.IsSelf(atk.PlayerId);
            bool involved = iAmDefender || iAmAttacker;
            if (!involved && !_cfg.ShowForOthers)
            {
                if (isChallengePreview) Clear();
                return;
            }

            // 别人打怪/防御时也要有显示: 攻、守两个视角都放出来(观战)。
            //   · 我在场: 只显示我这一侧(攻或防)。
            //   · 别人的战斗(观战): 攻击方击杀率 + 防守方该防/该闪, 两块都给。
            // 怪物作为防守方时不具备防/闪决策机制(无法闪避), 排除怪物的防守方提示。
            bool showDefender = CombatOddsPerspective.ShouldShowDefender(iAmDefender, iAmAttacker, _cfg.ShowForOthers, IsMonster(def.PlayerId));
            bool showAttacker = CombatOddsPerspective.ShouldShowAttacker(iAmDefender, iAmAttacker, _cfg.ShowForOthers);
            if (!showDefender && !showAttacker)
            {
                if (!isChallengePreview) _lastBattle = null;
                Clear();
                return;
            }

            var sb = new StringBuilder();
            string atkName = SafeName(atk);
            string defName = SafeName(def);
            // 结构化结果（给外部面板，见 BattleOddsFeed）：和下面拼文字用的是同一批数
            var feed = new BattleOddsSnapshot
            {
                BattleId = b.BattleId, AttackerName = atkName, DefenderName = defName,
                SelfIsAttacker = iAmAttacker, SelfIsDefender = iAmDefender,
                ShowDefender = showDefender, ShowAttacker = showAttacker,
            };

            // 观战(非自己参战): 顶部一行小字标注谁打谁。
            if (!involved) sb.Append(Dim("👁 " + atkName + " ⚔ " + defName)).Append('\n');

            // 攻方骰点: 未投骰 = -1(此时 Point 固定为 0, 不代表点数), 已投骰 = 0..6。
            // 0 是有效点数(摩西【破绽】可把怪物战斗骰点压到 0), 不能用 Point > 0 判断是否投过；
            // 投出 1..6 点时还需确认当前 Battle 快照里的 Attacker.Point 已同步为 > 0（最终 Atk 已含骰点），
            // 避免 5038 先于 1007 到达的播骰动画期间误用未加骰点的旧 Atk 按 0 骰点计算。
            // 未确认战斗预览（STEP_CHALLENGE）强制按未投骰算，不受上一场残留 AttackerPoint 影响。
            int atkPoint = isChallengePreview ? -1 : GameEvents.AttackerPoint;
            int snapshotAtkPoint = SafeInt(() => atk.Point);
            int finalAtk = SafeInt(() => atk.Atk);
            int minAtk, maxAtk, minDef, maxDef;
            bool lockedAttackCards, lockedDefenseCards;
            if (isChallengePreview)
            {
                lockedAttackCards = false;
                lockedDefenseCards = false;
                minAtk = SafeInt(() => atk.MinAtk);
                maxAtk = SafeInt(() => atk.MaxAtk);
                minDef = SafeInt(() => def.MinDef);
                maxDef = SafeInt(() => def.MaxDef);
            }
            else
            {
                lockedAttackCards = CardPointHelper.TryNarrowPlayedRange(atk, true, out minAtk, out maxAtk);
                lockedDefenseCards = CardPointHelper.TryNarrowPlayedRange(def, false, out minDef, out maxDef);
            }
            int previewMarkDmgDelta = isChallengePreview && preBattleSim != null ? preBattleSim.ExtraMarkDamageDelta : 0;
            // 正式战斗中服务器下发的 BattleRole.Atk/MinAtk/MaxAtk 已包含邦妮标记+3 与各类筹码/被动进战加攻；
            // 确认前预览（isChallengePreview）已由 BattleRollState.SimulatePreBattle 统一算入 SimulatedAtk。
            bool attackerThrew = !isChallengePreview && BattleRollState.IsAttackerRollSynced(atkPoint, snapshotAtkPoint);

            // 目标(防守方/被击中者)身上的实时 buff → 受伤修正(易伤/减伤/免疫)。
            // 攻、守两个视角命中的都是同一个"被击中者"= 防守方, 故只求一次。
            // 攻方 HeroId 一并传进去: 渊蚀印记只对赛克斯(129)打出的伤害生效。
            int attackerHeroId = HeroIdOf(atk);
            int defenderHeroId = HeroIdOf(def);
            bool attackerIsMonster = IsMonster(atk.PlayerId);
            bool defenderIsMonster = IsMonster(def.PlayerId);
            var badj = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.NormalBattle, 0, defenderIsMonster, attackerHeroId);
#if COMBATODDS_DEBUG_PROBES
            LogAshDiagnostic(def.PlayerId, badj);
#endif
            int defDmgAdjust = badj.Delta;
            bool targetImmune = badj.Immune;
            int dmgCap = badj.MaxDamagePerHit;   // 单次受伤上限(0=无)
            // 赛克斯进入战斗立即 +1 层渊蚀（按层数 +1）：进入前基准已在容器里，
            // 进入叠层还没落盘时按 baseline+1 预期，不重复叠加。
            int seaxExtra = SeaxEntryMarkExtra(def.PlayerId, attackerHeroId, defenderIsMonster, targetImmune, b.BattleId, badj, previewEntryMark: isChallengePreview);
            defDmgAdjust += seaxExtra;
            if (previewMarkDmgDelta > 0 && !targetImmune)
            {
                defDmgAdjust += previewMarkDmgDelta;
                if (badj.Applied != null) badj.Applied.Add("瞄具标记 +" + previewMarkDmgDelta);
            }

            // 攻方身上的实时 buff：造成伤害+N（艾玛【拿出勇气】/ 筹码【仪礼剑】/【甜点旗帜】）、
            // 森秋幻境【多刺】(8000501)、照 PVE【降神】(1240202) 与摩西【破绽】(1250201/1250101)。
            var atkBuffs = TargetBuffsOf(atk.PlayerId);
            var defBuffs = TargetBuffsOf(def.PlayerId);
            var atkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.NormalBattle);
            int dmgAdjust = defDmgAdjust + atkAdj.Delta;
            bool thorny = CombatMath.HasThornyIgnoreDefense(atkBuffs);
            bool atkHasMosesPveFlaw = ContainsBuff(atkBuffs, CombatMath.MosesPveFlawBuffId);
            bool defHasMosesPveFlaw = ContainsBuff(defBuffs, CombatMath.MosesPveFlawBuffId);
            bool atkHasMosesPvpFlaw = ContainsBuff(atkBuffs, CombatMath.MosesPvpFlawBuffId);
            bool defHasMosesPvpFlaw = ContainsBuff(defBuffs, CombatMath.MosesPvpFlawBuffId);
            bool monsterMarkedVsMoses = BattleRollState.IsMonsterWithMosesMarkAttackingMoses(attackerIsMonster, defenderHeroId, atkHasMosesPveFlaw);
            bool mosesVsMarkedMonster = BattleRollState.IsMosesAttackingMonsterWithMosesMark(attackerHeroId, defenderIsMonster, defHasMosesPveFlaw);

            bool atkHasTwinKoi = !attackerIsMonster && HasRelicOrBuff(atk.PlayerId, CombatMath.TwinKoiRelicId, CombatMath.TwinKoiBuffId, atkBuffs);
            bool atkHasSoup = !attackerIsMonster && HasRelicOrBuff(atk.PlayerId, CombatMath.PsychedelicSoupRelicId, CombatMath.PsychedelicSoupBuffId, atkBuffs);
            bool defHasSoup = !defenderIsMonster && HasRelicOrBuff(def.PlayerId, CombatMath.PsychedelicSoupRelicId, CombatMath.PsychedelicSoupBuffId, defBuffs);
            int atkEnergy = !attackerIsMonster ? EnergyOf(atk.PlayerId) : 0;
            int defEnergy = !defenderIsMonster ? EnergyOf(def.PlayerId) : 0;
            bool defHasAirbag = !defenderIsMonster && defEnergy >= CombatMath.AirbagEnergyCost &&
                HasRelicOrBuff(def.PlayerId, CombatMath.AirbagRelicId, CombatMath.AirbagBuffId, defBuffs);

            int baseFaces = JudgeFaces();
            int? atkKnownDie = monsterMarkedVsMoses ? 0 : (int?)null;
            int atkDieFaces = atkHasMosesPvpFlaw ? Math.Min(baseFaces, 3) : baseFaces;
            int? defKnownDie = mosesVsMarkedMonster ? 0 : (int?)null;
            int defDieFaces = defHasMosesPvpFlaw ? Math.Min(baseFaces, 3) : baseFaces;
            int[] atkDieOutcomes = CombatMath.ResolveJudgeDieOutcomes(baseFaces, atkHasTwinKoi, isAttacking: true, atkHasSoup, atkKnownDie, atkHasMosesPvpFlaw ? 3 : 0);
            int[] defDieOutcomes = CombatMath.ResolveJudgeDieOutcomes(baseFaces, false, isAttacking: false, defHasSoup, defKnownDie, defHasMosesPvpFlaw ? 3 : 0);
            // 摩西 PVP【破绽】(1250101)仅限制攻击与防御骰点上限为 3，不限制闪避骰；迷幻海鲜汤(50057)同时作用于防御与闪避骰。
            int[] defDodgeDieOutcomes = defHasSoup
                ? CombatMath.ResolveJudgeDieOutcomes(baseFaces, false, isAttacking: false, true, null, 0)
                : null;
            string mosesFlawBanner = monsterMarkedVsMoses
                ? (attackerThrew ? "🎯 怪物带摩西【破绽】：攻骰为0（必闪）· 摩西将反击" : "🎯 怪物带摩西【破绽】：攻骰必为0（必闪）· 摩西将反击")
                : (mosesVsMarkedMonster ? "🎯 目标带摩西【破绽】：怪物防骰为0" : null);
            bool mosesFlawShown = false;

            int defenderDodgeBonus = isChallengePreview ? 0 : CardPointHelper.EffectiveDodgeBonus(def);
            string dodgeBonusLine = defenderDodgeBonus > 0 ? ("💨 闪避点数 +" + defenderDodgeBonus) : null;

            // --------- 防守方视角: 一眼看该防还是该闪 ---------
            if (showDefender)
            {
                int hp = HpOf(def.PlayerId);
                int initDef = SafeInt(() => def.InitDef);


                // 摩西 PVE 被动【精密技巧】: 每层使闪避最小骰点 +1。层数从目标 buff 读取,
                // 队友/观战对象的摩西同样适用(ShowForOthers 控制是否显示别人的战斗)。
                // 有层数时显示骰面范围; 0 层时也显示一行, 避免看起来像功能没生效。
                // 只在能看到 1251201 这个 PVE buff 时显示: PVP 摩西的被动不同, 不套用。
                int mosesStacks = ReadMosesDodgeInfo(def, out bool mosesHasPrecision);
                string mosesLine = null;
                if (mosesStacks > 0)
                    mosesLine = "🔫 精密技巧×" + mosesStacks + " → 闪避骰 " + (mosesStacks + 1) + "~" + baseFaces;
                else if (mosesHasPrecision)
                    mosesLine = "🔫 精密技巧×0（无闪避加成）";
                int dodgeMinPoint = mosesStacks > 0 ? mosesStacks + 1 : 0;
                feed.DefenderHp = hp;
                feed.DefenderDodgeBonus = defenderDodgeBonus;
                if (mosesLine != null) feed.Notes.Add(mosesLine);
                if (dodgeBonusLine != null) feed.Notes.Add(dodgeBonusLine);

                // 防御 = MinDef..MaxDef 的范围随机值 + 一颗判定骰。
                // 若攻方带有【多刺】(8000501)，无视防御力且只保留一颗判定骰；若摩西打带【破绽】怪则防骰为 0。
                int flat; int[] dice;
                if (thorny)
                {
                    flat = 0;
                    dice = (defDieOutcomes != null || defKnownDie.HasValue) ? Array.Empty<int>() : new[] { defDieFaces };
                }
                else CombatMath.RangeWithOptionalCustomDie(minDef, maxDef, out flat, out dice, defDieFaces, defKnownDie, defDieOutcomes);

                if (attackerThrew)
                {
                    var d = CombatMath.Defend(finalAtk, hp, flat, dice, 1, dmgAdjust, targetImmune, dmgCap, defDieOutcomes, defHasAirbag);
                    int effInitDef = thorny ? 0 : initDef;
                    int dodgeFailDmg = _cfg.DodgeKeepsBaseDefense ? Math.Max(1, finalAtk - effInitDef) : Math.Max(1, finalAtk);
                    var dodge = CombatMath.Dodge(finalAtk, hp, atkPoint, baseFaces, dodgeFailDmg, dmgAdjust, targetImmune, dmgCap, dodgeMinPoint, defenderDodgeBonus, defDodgeDieOutcomes, defHasAirbag);
                    bool dodgeSure = dodge.SuccessProb >= 1.0 - 1e-9;

                    bool defBetter = d.KnockdownProb < dodge.KnockdownProb - 1e-4;
                    bool dodgeBetter = d.KnockdownProb > dodge.KnockdownProb + 1e-4;
                    feed.AttackerRolled = true;
                    feed.AttackerFinalAtk = finalAtk;
                    feed.DefendKnockProb = d.KnockdownProb;
                    feed.DodgeKnockProb = dodge.KnockdownProb;
                    feed.DefendBetter = defBetter;
                    feed.DodgeBetter = dodgeBetter;
                    feed.DodgeSure = dodgeSure;

                    // 第 1 行: 一眼看懂的大字结论(带颜色)。
                    if (defBetter) sb.Append(Big(C("🛡 该防御", Blue)));
                    else if (dodgeBetter) sb.Append(Big(C(dodgeSure ? "💨 必闪" : "💨 该闪避", Green)));
                    else sb.Append(Big(C("⚖ 防闪都行", Gray)));

                    // 第 2 行: 两个被击倒率, 推荐项加 ★, 颜色按危险度。
                    sb.Append('\n').Append("🛡防 ").Append(KnockChip(d.KnockdownProb, defBetter))
                      .Append("    💨闪 ").Append(KnockChip(dodge.KnockdownProb, dodgeBetter));

                    // 第 3 行: 摩西的精技巧层数与闪避骰范围(单行, 只在有层数时出现)及闪避点数加成。
                    if (mosesLine != null) sb.Append('\n').Append(C(mosesLine, Yellow));
                    if (dodgeBonusLine != null) sb.Append('\n').Append(C(dodgeBonusLine, Yellow));
                    if (monsterMarkedVsMoses && mosesFlawBanner != null)
                    {
                        mosesFlawShown = true;
                        feed.Notes.Add(mosesFlawBanner);
                        sb.Append('\n').Append(C(mosesFlawBanner, Orange));
                    }

                    // 第 4 行: 情境小字。
                    sb.Append('\n').Append(Dim(defName + " " + hp + "血  <  " + atkName + " " + finalAtk + "攻"));
                }
                else
                {
                    // 攻方未投：最大范围值 + 判定骰上限（带摩西 PVE 破绽时攻骰必为 0），作为最坏攻击。
                    // 蓄力一击(10010)已确认时，最终攻击再 ×1.5 向上取整，
                    // 口径与 CombatMath.Attack 的 finalAttackBonusPercent 一致。
                    int atkDieMax = atkDieOutcomes != null
                        ? CombatMath.MaxOutcome(atkDieOutcomes, atkDieFaces)
                        : (atkKnownDie.HasValue ? atkKnownDie.Value : atkDieFaces);
                    int atkMax = maxAtk + atkDieMax;
                    if (!isChallengePreview && CardPointHelper.HasPlayedCard(atk, CombatMath.PowerfulAttackCardId))
                        atkMax += (int)Math.Ceiling(atkMax * (50 / 100.0));
                    var d = CombatMath.Defend(atkMax, hp, flat, dice, 1, dmgAdjust, targetImmune, dmgCap, defDieOutcomes, defHasAirbag);
                    feed.WorstKnockProb = d.KnockdownProb;
                    sb.Append(Big(C(isChallengePreview ? "⏳ 等确认战斗" : (monsterMarkedVsMoses ? "💨 必闪（破绽0点）" : "⏳ 等对方投骰"), monsterMarkedVsMoses && !isChallengePreview ? Green : Gray)));
                    if (monsterMarkedVsMoses && mosesFlawBanner != null)
                    {
                        mosesFlawShown = true;
                        feed.Notes.Add(mosesFlawBanner);
                        sb.Append('\n').Append(C(mosesFlawBanner, Orange));
                    }
                    if (isChallengePreview)
                        sb.Append('\n').Append(Dim(defName + " " + hp + "血 " + minDef + "防  <  " + atkName + " " + minAtk + "攻 · 最坏被击倒 " + PctPlain(d.KnockdownProb)));
                    else
                        sb.Append('\n').Append(Dim(defName + " " + hp + "血, 最坏被击倒 " + PctPlain(d.KnockdownProb)));
                    if (mosesLine != null) sb.Append('\n').Append(C(mosesLine, Yellow));
                    if (dodgeBonusLine != null) sb.Append('\n').Append(C(dodgeBonusLine, Yellow));
                }
                if (thorny)
                {
                    const string thornyDefNote = "🌵 对方多刺：无视你的防御力（仅留防御骰）";
                    feed.Notes.Add(thornyDefNote);
                    sb.Append('\n').Append(C(thornyDefNote, Orange));
                }
                if (SafeBool(() => def.CanNotFightBack)) { feed.CannotFightBack = true; sb.Append('\n').Append(Dim("(本场无法反击)")); }
            }

            // --------- 攻击方视角: 头行=击杀率(我方攻击 / 观战他人打怪都显示) ---------
            if (showDefender && showAttacker) sb.Append("\n─────────");
            if (showAttacker)
            {
                int targetHp = HpOf(def.PlayerId);


                // 未投：攻击范围随机值 + 单颗判定骰；已投：最终攻击锁定，不能再加骰点。
                int aFlat; int[] aDice;
                if (attackerThrew) { aFlat = finalAtk; aDice = Array.Empty<int>(); }
                else
                {
                    CombatMath.RangeWithOptionalCustomDie(minAtk,
                        maxAtk, out aFlat, out aDice, atkDieFaces, atkKnownDie, atkDieOutcomes);
                }

                // 目标选择防御：防御范围随机值 + 单颗判定骰；攻方【多刺】时无视防御力，只留防御骰。
                int dFlat; int[] dDice;
                if (thorny)
                {
                    dFlat = 0;
                    dDice = (defDieOutcomes != null || defKnownDie.HasValue) ? Array.Empty<int>() : new[] { defDieFaces };
                }
                else CombatMath.RangeWithOptionalCustomDie(minDef, maxDef, out dFlat, out dDice, defDieFaces, defKnownDie, defDieOutcomes);

                // 照 PVE【降神】(1240202)追击：主攻未击杀时，照以 面板攻击 + 狐光层数 - 目标面板防御 追击一次。
                // 实机回放与日志确认追击与主攻同帧下发，DamageType=NormalBattle、Cause=Battle#、Killer=主攻方，
                // 故沿用 NormalBattle 语境（不吃果冻大法师法术反制 -3），来源角色与攻方增伤按主攻方口径估算。
                int pursuitDmg = 0;
                string zhaoLine = null;
                bool zhaoHasFox = false;
                if (_cfg.ShowZhaoPursuit && CombatMath.HasDivineDescent(atkBuffs) &&
                    FindActiveZhao(out _, out int zhaoAtk, out int rawFox))
                {
                    int fox = EffectiveFoxLightInBattle(b.BattleId, atk, rawFox);
                    int targetPanelDef = PanelDefOf(def.PlayerId, SafeInt(() => def.InitDef));
                    if (!isChallengePreview && !attackerThrew && CardPointHelper.HasPlayedCard(atk, CombatMath.DragonRoarCardId) &&
                        !ContainsBuff(defBuffs, CombatMath.DragonRoarDebuffId))
                        targetPanelDef -= Math.Min(3, targetPanelDef);
                    var pursuitBadj = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.NormalBattle, 0, defenderIsMonster, attackerHeroId, excludeOneShot: true);
                    var pursuitAtkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.NormalBattle, excludeOneShot: true);
                    int pursuitAdjDelta = pursuitBadj.Delta + (pursuitBadj.Immune ? 0 : seaxExtra + previewMarkDmgDelta + pursuitAtkAdj.Delta);
                    pursuitDmg = CombatMath.ZhaoPursuitDamage(zhaoAtk, fox, targetPanelDef, pursuitAdjDelta, pursuitBadj.Immune, pursuitBadj.MaxDamagePerHit);
                    zhaoHasFox = fox > 0;
                    if (zhaoHasFox)
                    {
                        if (pursuitBadj.Immune)
                            zhaoLine = "🦊 降神追击 +0（目标免疫追击）";
                        else
                            zhaoLine = "🦊 降神追击 +" + pursuitDmg + "（照" + zhaoAtk + "攻+狐光" + fox + "-" + targetPanelDef + "防" +
                                (pursuitAdjDelta != 0 ? (pursuitAdjDelta > 0 ? "+" + pursuitAdjDelta : pursuitAdjDelta.ToString()) : string.Empty) +
                                (pursuitBadj.MaxDamagePerHit > 0 ? ",上限" + pursuitBadj.MaxDamagePerHit : string.Empty) + "）";
                    }
                    else
                    {
                        zhaoLine = "🦊 降神：狐光0层（≥2费攻牌可触发追击）";
                    }
                }

                // 蓄力一击(10010)已确认、尚未投骰时接入最终攻击 +50%；
                // 落骰后沿用服务器已结算的最终攻击，不再加乘区，避免重复计算。
                bool powerfulActive = !isChallengePreview && !attackerThrew && CardPointHelper.HasPlayedCard(atk, CombatMath.PowerfulAttackCardId);
                int powerfulBonus = powerfulActive ? 50 : 0;
                var r = CombatMath.Attack(aFlat, aDice, dFlat, dDice, targetHp, 1, dmgAdjust, targetImmune, dmgCap, powerfulBonus, pursuitDmg,
                    attackerThrew ? null : atkDieOutcomes, defDieOutcomes, defHasAirbag);
                feed.KillProb = r.KillProb;
                feed.TargetHp = targetHp;
                feed.TypicalDamage = r.TypicalDamage;
                if (SafeBool(() => def.CanNotFightBack)) feed.CannotFightBack = true;
                if (powerfulActive) { feed.Notes.Add("蓄力一击 最终攻击+50%"); sb.Append('\n').Append(C("蓄力一击 最终攻击+50%", Orange)); }
                if (thorny)
                {
                    const string thornyAtkNote = "🌵 多刺：无视目标防御力（仅留防御骰）";
                    feed.Notes.Add(thornyAtkNote);
                    sb.Append('\n').Append(C(thornyAtkNote, Orange));
                }
                if (showDefender) sb.Append('\n');
                sb.Append(Big("🎯 击杀 " + C(PctPlain(r.KillProb), KillColor(r.KillProb))));
                sb.Append(Dim("（目标防御）"));
                if (isChallengePreview)
                    sb.Append('\n').Append(Dim(atkName + " " + minAtk + "攻 > " + defName + " " + targetHp + "血 " + minDef + "防 · 预计伤害 " + r.TypicalDamage));
                else
                    sb.Append('\n').Append(Dim(atkName + " > " + defName + " " + targetHp + "血 · 预计伤害 " + r.TypicalDamage));
                if (SafeBool(() => def.CanNotFightBack)) sb.Append(Dim("  (无法反击)"));
                if (zhaoLine != null)
                {
                    feed.Notes.Add(zhaoLine);
                    sb.Append('\n').Append(C(zhaoLine, zhaoHasFox ? Yellow : Gray));
                }
                // 电磁炮(50091)：仅在主动挑战怪物（含怪物反击）结束后消耗 4 充能造成 ceil(面板攻击/2) 伤害，
                // 玩家反击(FightBack)不触发；独立于单次挥刀击杀率展示，避免把受反击生死影响的战后伤害混入主概率。
                if (!attackerIsMonster && defenderIsMonster && !SafeBool(() => b.FightBack) &&
                    atkEnergy >= CombatMath.RailgunEnergyCost &&
                    HasRelicOrBuff(atk.PlayerId, CombatMath.RailgunRelicId, CombatMath.RailgunBuffId, atkBuffs))
                {
                    int atkPanel = PanelAtkOf(atk.PlayerId);
                    var rgBadj = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.Relic, CombatMath.RailgunRelicId, true, attackerHeroId, excludeOneShot: true);
                    var rgAtkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.Relic, excludeOneShot: true);
                    int rgSeax = CombatMath.IsSeaxDamageCause(attackerHeroId) && !rgBadj.Immune ? seaxExtra : 0;
                    int rgAdjDelta = rgBadj.Delta + (rgBadj.Immune ? 0 : rgSeax + previewMarkDmgDelta + rgAtkAdj.Delta);
                    int rgDmg = CombatMath.RailgunDamage(atkPanel, rgAdjDelta, rgBadj.Immune, rgBadj.MaxDamagePerHit);
                    bool canCounter = !SafeBool(() => def.CanNotFightBack);
                    string railgunLine = rgBadj.Immune
                        ? "⚡ 电磁炮战后补刀 +0（目标免疫，耗4充能，当前" + atkEnergy + "）"
                        : "⚡ 电磁炮战后补刀 +" + rgDmg + "（面板" + atkPanel + "攻÷2" +
                            (rgAdjDelta != 0 ? (rgAdjDelta > 0 ? "+" + rgAdjDelta : rgAdjDelta.ToString()) : string.Empty) +
                            "，耗4充能，当前" + atkEnergy + (canCounter ? "，需存活" : string.Empty) + "）";
                    feed.Notes.Add(railgunLine);
                    sb.Append('\n').Append(C(railgunLine, Yellow));
                }
                if (!showDefender && defenderDodgeBonus > 0)
                {
                    string oppDodgeLine = "💨 对方闪避点数 +" + defenderDodgeBonus;
                    feed.Notes.Add(oppDodgeLine);
                    sb.Append('\n').Append(C(oppDodgeLine, Yellow));
                }
                if (defenderIsMonster && _cfg.ShowMonsterKillGold)
                {
                    var killGold = MonsterKillGoldOf(def);
                    string goldLine = MonsterKillGoldCalculator.FormatCombatSummary(killGold);
                    if (!string.IsNullOrEmpty(goldLine))
                    {
                        feed.Notes.Add(goldLine);
                        sb.Append('\n').Append(C(goldLine, Yellow));
                    }
                }
            }

            if (mosesFlawBanner != null && !mosesFlawShown)
            {
                feed.Notes.Add(mosesFlawBanner);
                sb.Append('\n').Append(C(mosesFlawBanner, Orange));
            }
            if (atkHasMosesPvpFlaw && !attackerThrew)
            {
                const string pvpAtkFlaw = "🎯 攻方【破绽】：攻骰上限3";
                feed.Notes.Add(pvpAtkFlaw);
                sb.Append('\n').Append(C(pvpAtkFlaw, Yellow));
            }
            if (defHasMosesPvpFlaw)
            {
                const string pvpDefFlaw = "🎯 守方【破绽】：防骰上限3";
                feed.Notes.Add(pvpDefFlaw);
                sb.Append('\n').Append(C(pvpDefFlaw, Yellow));
            }
            if (!attackerThrew && !atkKnownDie.HasValue)
            {
                if (atkHasTwinKoi)
                {
                    string koiNote = "🎲 攻方交错双鲤：攻骰必" + CombatMath.MaxOutcome(atkDieOutcomes, atkDieFaces);
                    feed.Notes.Add(koiNote);
                    sb.Append('\n').Append(C(koiNote, Yellow));
                }
                else if (atkHasSoup)
                {
                    string soupNote = "🎲 攻方迷幻海鲜汤：攻骰仅 1/" + CombatMath.MaxOutcome(atkDieOutcomes, atkDieFaces);
                    feed.Notes.Add(soupNote);
                    sb.Append('\n').Append(C(soupNote, Yellow));
                }
            }
            if (defHasSoup && !defKnownDie.HasValue)
            {
                int defSoupMax = CombatMath.MaxOutcome(defDieOutcomes, defDieFaces);
                int defDodgeSoupMax = CombatMath.MaxOutcome(defDodgeDieOutcomes, baseFaces);
                string defSoupNote = defSoupMax == defDodgeSoupMax
                    ? "🎲 守方迷幻海鲜汤：防/闪骰仅 1/" + defSoupMax
                    : "🎲 守方迷幻海鲜汤：防骰仅 1/" + defSoupMax + "，闪骰仅 1/" + defDodgeSoupMax;
                feed.Notes.Add(defSoupNote);
                sb.Append('\n').Append(C(defSoupNote, Yellow));
            }
            if (defHasAirbag)
            {
                string airbagNote = "🦺 安全气囊：致死伤害归零（耗" + CombatMath.AirbagEnergyCost + "充能，当前" + defEnergy + "）";
                feed.Notes.Add(airbagNote);
                sb.Append('\n').Append(C(airbagNote, Green));
            }

            // --------- buff: 一行短句说清"攻方增伤 / 目标更容易或更难被打死"(数值已计入上面) ---------
            if (_cfg.ShowBuffBreakdown)
            {
                if (!targetImmune && atkAdj.Delta > 0)
                {
                    feed.Notes.Add("攻方增伤 伤害+" + atkAdj.Delta + StripUbb(BuffTail(atkAdj.Applied)));
                    sb.Append('\n').Append(C("⚡ 攻方增伤 伤害+" + atkAdj.Delta, Yellow)).Append(Dim(BuffTail(atkAdj.Applied)));
                }
                else if (!targetImmune && atkAdj.Delta < 0)
                {
                    feed.Notes.Add("攻方减伤 伤害" + atkAdj.Delta + StripUbb(BuffTail(atkAdj.Applied)));
                    sb.Append('\n').Append(C("🛡 攻方减伤 伤害" + atkAdj.Delta, Green)).Append(Dim(BuffTail(atkAdj.Applied)));
                }
                if (targetImmune) feed.Notes.Add("目标免疫这一击");
                else if (defDmgAdjust > 0) feed.Notes.Add("目标易伤 受伤+" + defDmgAdjust + StripUbb(BuffTail(badj.Applied)));
                else if (defDmgAdjust < 0) feed.Notes.Add("目标减伤 受伤" + defDmgAdjust + StripUbb(BuffTail(badj.Applied)));
                if (!targetImmune && dmgCap > 0) feed.Notes.Add("目标每击最多受伤" + dmgCap + StripUbb(BuffTail(badj.Applied)));
                if (targetImmune)
                    sb.Append('\n').Append(C("🛡 目标免疫这一击", Green));
                else if (defDmgAdjust > 0)
                    sb.Append('\n').Append(C("⚠ 目标易伤 受伤+" + defDmgAdjust, Orange)).Append(Dim(BuffTail(badj.Applied)));
                else if (defDmgAdjust < 0)
                    sb.Append('\n').Append(C("🛡 目标减伤 受伤" + defDmgAdjust, Green)).Append(Dim(BuffTail(badj.Applied)));
                if (!targetImmune && dmgCap > 0)
                    sb.Append('\n').Append(C("🛡 目标每击最多受伤" + dmgCap, Green)).Append(Dim(BuffTail(badj.Applied)));
            }

            if (lockedAttackCards || lockedDefenseCards) { feed.Notes.Add("已计入实际牌点"); sb.Append("\n").Append(Dim("已计入实际牌点")); }
            if (isChallengePreview)
            {
                if (preBattleSim != null && preBattleSim.BonusItems.Count > 0)
                {
                    string simLine = "⚡ 模拟进战加成：" + string.Join(" / ", preBattleSim.BonusItems.ToArray());
                    feed.Notes.Add(simLine);
                    sb.Append('\n').Append(C(simLine, Yellow));
                }
                const string previewNote = "尚未确认战斗（未计入战斗牌）";
                feed.Notes.Add(previewNote);
                sb.Append('\n').Append(Dim(previewNote));
            }
            BattleOddsFeed.Publish(feed);
            Publish(sb.ToString());
        }

        /// <summary>
        /// 为防御选择界面（<c>UIFightWindow.step == 5</c>）的双按钮上方提示计算实时防御/闪避分析。
        /// 与 <see cref="RenderBattle"/> 保持完全一致的 Buff、筹码、骰面与基础防御口径。
        /// </summary>
        internal static bool TryEvaluateSelfDefenseChoice(
            bool dodgeAvailable,
            out CombatMath.DefendChoiceAnalysis defend,
            out CombatMath.DodgeChoiceAnalysis dodge,
            out bool defendBetter,
            out bool dodgeBetter)
        {
            defend = default;
            dodge = default;
            defendBetter = false;
            dodgeBetter = false;

            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
            var fight = SimpleSingletonProvider<GameLogicManager>.inst?.fight;
            var live = fight?.battleFightData;
            if (fight == null || !fight.fightStatus || live == null || live.isEnd) return false;

            var atk = live.attackerInfo;
            var def = live.defenderInfo;
            if (atk == null || def == null || !Players.IsSelf(def.PlayerId)) return false;

            int hp = HpOf(def.PlayerId);
            if (hp <= 0) return false;

            int attackerHeroId = HeroIdOf(atk);
            int defenderHeroId = HeroIdOf(def);
            bool attackerIsMonster = IsMonster(atk.PlayerId);
            bool defenderIsMonster = IsMonster(def.PlayerId);
            var atkBuffs = TargetBuffsOf(atk.PlayerId);
            var defBuffs = TargetBuffsOf(def.PlayerId);
            bool atkHasMosesPveFlaw = ContainsBuff(atkBuffs, CombatMath.MosesPveFlawBuffId);
            bool monsterMarkedVsMoses = BattleRollState.IsMonsterWithMosesMarkAttackingMoses(
                attackerIsMonster, defenderHeroId, atkHasMosesPveFlaw);

            int trackedAtkPoint = GameEvents.AttackerPoint;
            int snapshotAtkPoint = SafeInt(() => atk.Point);
            int atkPoint;
            if (BattleRollState.IsAttackerRollSynced(trackedAtkPoint, snapshotAtkPoint))
                atkPoint = trackedAtkPoint;
            else if (snapshotAtkPoint > 0)
                atkPoint = snapshotAtkPoint;
            else if (monsterMarkedVsMoses)
                atkPoint = 0;
            else
                return false;

            int finalAtk = SafeInt(() => atk.Atk);
            int initDef = SafeInt(() => def.InitDef);
            CardPointHelper.TryNarrowPlayedRange(def, false, out int minDef, out int maxDef);

            var badj = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.NormalBattle, 0, defenderIsMonster, attackerHeroId);
            int seaxExtra = SeaxEntryMarkExtra(def.PlayerId, attackerHeroId, defenderIsMonster, badj.Immune, live.battleId, badj);
            var atkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.NormalBattle);
            int dmgAdjust = badj.Delta + seaxExtra + atkAdj.Delta;
            bool targetImmune = badj.Immune;
            int dmgCap = badj.MaxDamagePerHit;

            bool thorny = CombatMath.HasThornyIgnoreDefense(atkBuffs);
            bool defHasMosesPveFlaw = ContainsBuff(defBuffs, CombatMath.MosesPveFlawBuffId);
            bool defHasMosesPvpFlaw = ContainsBuff(defBuffs, CombatMath.MosesPvpFlawBuffId);
            bool mosesVsMarkedMonster = BattleRollState.IsMosesAttackingMonsterWithMosesMark(
                attackerHeroId, defenderIsMonster, defHasMosesPveFlaw);
            bool defHasSoup = !defenderIsMonster && HasRelicOrBuff(def.PlayerId, CombatMath.PsychedelicSoupRelicId, CombatMath.PsychedelicSoupBuffId, defBuffs);
            int defEnergy = !defenderIsMonster ? EnergyOf(def.PlayerId) : 0;
            bool defHasAirbag = !defenderIsMonster && defEnergy >= CombatMath.AirbagEnergyCost &&
                HasRelicOrBuff(def.PlayerId, CombatMath.AirbagRelicId, CombatMath.AirbagBuffId, defBuffs);

            int baseFaces = JudgeFaces();
            int? defKnownDie = mosesVsMarkedMonster ? 0 : (int?)null;
            int defDieFaces = defHasMosesPvpFlaw ? Math.Min(baseFaces, 3) : baseFaces;
            int[] defDieOutcomes = CombatMath.ResolveJudgeDieOutcomes(
                baseFaces, false, isAttacking: false, defHasSoup, defKnownDie, defHasMosesPvpFlaw ? 3 : 0);
            int[] defDodgeDieOutcomes = defHasSoup
                ? CombatMath.ResolveJudgeDieOutcomes(baseFaces, false, isAttacking: false, true, null, 0)
                : null;

            int defCardMin = thorny ? 0 : minDef;
            int defCardMax = thorny ? 0 : maxDef;
            defend = CombatMath.EvaluateDefendChoice(
                finalAtk, hp, defCardMin, defCardMax,
                defDieFaces, 1, dmgAdjust, targetImmune, dmgCap, defDieOutcomes, defHasAirbag);

            int mosesStacks = ReadMosesDodgeInfo(def, out _);
            int dodgeMinPoint = mosesStacks > 0 ? mosesStacks + 1 : 0;
            int defenderDodgeBonus = CardPointHelper.EffectiveDodgeBonus(def);
            int effInitDef = thorny ? 0 : initDef;
            int dodgeFailDmg = _cfg != null && _cfg.DodgeKeepsBaseDefense
                ? Math.Max(1, finalAtk - effInitDef)
                : Math.Max(1, finalAtk);

            dodge = CombatMath.EvaluateDodgeChoice(
                dodgeAvailable, finalAtk, hp, atkPoint, baseFaces,
                dodgeFailDmg, dmgAdjust, targetImmune, dmgCap,
                dodgeMinPoint, defenderDodgeBonus, defDodgeDieOutcomes, defHasAirbag);

            CombatMath.CompareDefenseChoices(defend, dodge, out defendBetter, out dodgeBetter);
            return true;
        }

        // ============================== 显示 ==============================

        private static void Publish(string text)
        {
            // text 可能含 UBB 颜色标签(供 FightWindow 覆盖层); 控制台/通知用去标签的纯文本。
            string plain = StripUbb(text);
            _hud = plain;
            _lastOverlayText = text;
            if (plain != _lastLogged)
            {
                _lastLogged = plain;
                // 控制台输出(带边框, 便于在滚动日志里一眼看到)。默认关闭: 这些读数已经显示在
                // 战斗窗口面板与通知里, 每次都写日志会把控制台刷满。
                if (_cfg.LogBattleOdds)
                    SdkLog.Info("CombatOdds", "\n┌─ 战斗胜率 ─────────────\n" + Indent(plain) + "\n└───────────────────────");
                // 通知只在真有 UI 渲染后端时弹。没有后端时 SDK 会把通知文本镜像进日志
                // ("无渲染后端时也保证可观察"), 而战斗读数已经显示在 FightWindow 覆盖层里,
                // 这个镜像只会把控制台刷满 —— 所以这里先判断 IsRenderingAvailable。
                if (_cfg.PopupNotification && UiService.IsRenderingAvailable)
                {
                    try { UiService.Notify(plain, UiNotificationLevel.Info, _cfg.NotificationTtl, _ctx); } catch { }
                }
            }
            // FightWindow 内嵌覆盖层(带颜色的富文本; 反射失败自动降级, 不影响上面的控制台/通知输出)。
            SyncFightOverlayVisibility();
        }

        private static void SyncFightOverlayVisibility(bool temporarilyHidden = false)
        {
            if (_overlay == null) return;
            if (temporarilyHidden || _cfg == null || !_cfg.Enabled || !_cfg.InGameOverlay ||
                string.IsNullOrEmpty(_lastOverlayText) || BattleOddsFeed.ExternallyDisplayed)
            {
                try { _overlay.Hide(); } catch { }
                return;
            }
            try { _overlay.Update(true, _lastOverlayText); } catch { }
        }

        private static void Clear()
        {
            BattleOddsFeed.Clear();
            _hud = null;
            _lastOverlayText = null;
            _lastLogged = null;
            _challengePreviewActive = false;
            _challengePreviewKey = null;
            if (_overlay != null) { try { _overlay.Hide(); } catch { } }
        }

        /// <summary>OnGUI 绘制(仅当安装了 UI 渲染后端时才会被 SDK 调用)。</summary>
        private static void DrawHud()
        {
            // 预留: 有 IMGUI/FairyGUI 后端时在此用 GUI.Label 画 _hud。
            // 本阶段无渲染后端, 此回调不会被调用; 保留以便后端就位后零改动生效。
        }

        // ============================== 辅助 ==============================

        private static int JudgeFaces()
        {
            try
            {
                int f = global::StaticGlobalData.GAME_JUDGE_DICE_LIMIT;
                return f > 0 ? f : CombatMath.DefaultJudgeDiceFaces;
            }
            catch { return CombatMath.DefaultJudgeDiceFaces; }
        }

        private static bool IsMonster(long playerId)
        {
            try
            {
                var pd = Players.Get(playerId);
                if (pd != null) return pd.characterType == CharacterType.Monster;
                foreach (var stat in Players.Roster())
                    if (stat.Id == playerId) return stat.IsMonster;
            }
            catch { }
            return false;
        }

        /// <summary>
        /// 战斗角色的角色 id。优先用服务器下发的 <c>BattleRole.HeroId</c>；
        /// 取不到时回退到战斗玩家表里的 Hero 快照, 供【渊蚀印记】这类按来源判定的 buff 使用。
        /// 房间花名册同步回退：观战/怪物在战斗玩家表中缺失时也能读到宿主的 HeroId。
        /// </summary>
        private static int HeroIdOf(BattleRole role)
        {
            if (role == null) return 0;
            int id = SafeInt(() => role.HeroId);
            if (id > 0) return id;
            try
            {
                var hero = Players.Get(role.PlayerId)?.player?.Hero;
                if (hero != null) return hero.HeroId;
            }
            catch { }
            try
            {
                var roomHero = RoomHeroOf(role.PlayerId);
                if (roomHero != null) return roomHero.HeroId;
            }
            catch { }
            return 0;
        }

        private static MonsterKillGoldResult MonsterKillGoldOf(BattleRole role)
        {
            if (role == null) return default(MonsterKillGoldResult);
            int heroId = HeroIdOf(role);
            int configGold = 0;
            if (heroId > 0)
            {
                try { configGold = CharacterHandle.TryGetCharacterGold(heroId); }
                catch
                {
                    try
                    {
                        MonsterInfoConfigure info;
                        if (StaticConfigure.Monster != null && StaticConfigure.Monster.InfoDict.TryGetValue(heroId, out info))
                            configGold = info.Gold;
                    }
                    catch { }
                }
            }

            int liveGold = 0;
            try
            {
                var pd = Players.Get(role.PlayerId);
                if (pd?.Property?.gold != null) liveGold = Math.Max(0, pd.Property.gold.Value);
                else if (pd?.player?.Hero != null) liveGold = Math.Max(0, pd.player.Hero.Gold);
                else
                {
                    var roomHero = RoomHeroOf(role.PlayerId);
                    if (roomHero != null) liveGold = Math.Max(0, roomHero.Gold);
                }
            }
            catch { }

            var rawBuffs = ReadRawUnitBuffs(role.PlayerId);
            return MonsterKillGoldCalculator.Calculate(heroId, configGold, liveGold, rawBuffs);
        }

        /// <summary>只读原始 Buff.Progress（不做 0 → 1 兜底），避免大盗 0 层【意外之财】被误算成 1 星币。</summary>
        private static List<CombatMath.TargetBuff> ReadRawUnitBuffs(long unitId)
        {
            var list = new List<CombatMath.TargetBuff>();
            try
            {
                var live = Players.Get(unitId)?.buffContainer?._buffDict;
                if (live != null)
                {
                    foreach (var pair in live)
                    {
                        var b = pair.Value;
                        if (b == null) continue;
                        list.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                    }
                    return list;
                }
            }
            catch { }

            try
            {
                var hero = Players.Get(unitId)?.player?.Hero ?? RoomHeroOf(unitId);
                if (hero?.Buffs != null)
                {
                    foreach (var pair in hero.Buffs)
                    {
                        var b = pair.Value;
                        if (b == null) continue;
                        list.Add(new CombatMath.TargetBuff(b.BuffId, b.Progress));
                    }
                }
            }
            catch { }

            return list;
        }

    }
}
