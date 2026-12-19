using System;
using System.Collections.Generic;
using System.Reflection;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace CombatOddsMod
{
    public static partial class ModEntry
    {
        private static HandCardOddsOverlay _handOdds;

        private sealed class HandCardOddsOverlay : IDisposable
        {
            private const string BadgeName = "combat_odds_hand_preview";
            private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly FieldInfo WindowField = typeof(UIManager).GetField("_cachedFightWindow", PrivateInstance);
            private static readonly FieldInfo CardsField = typeof(FightWindow).GetField("cardItemList", PrivateInstance);
            private static readonly FieldInfo CardActionField = typeof(FightWindow).GetField("useBattleCardSn", PrivateInstance);
            private readonly List<GTextField> _badges = new List<GTextField>();
            private readonly HashSet<GTextField> _current = new HashSet<GTextField>();
            private readonly Dictionary<int, string> _textByCard = new Dictionary<int, string>();
            private string _lastError;

            public void Start() => Timers.inst.Add(0.15f, 0, Refresh);

            public void Dispose()
            {
                Timers.inst.Remove(Refresh);
                _current.Clear();
                RemoveUnused();
            }

            private void Refresh(object unused)
            {
                _current.Clear();
                try
                {
                    UpdateCards();
                    _lastError = null;
                }
                catch (Exception e)
                {
                    _current.Clear();
                    if (_lastError != e.Message)
                        SdkLog.Warn("CombatOdds", "手牌概率刷新失败: " + e.Message);
                    _lastError = e.Message;
                }
                finally { RemoveUnused(); }
            }

            private void UpdateCards()
            {
                if (_cfg == null || !_cfg.Enabled || !_cfg.InGameOverlay) return;
                var fight = SimpleSingletonProvider<GameLogicManager>.inst?.fight;
                var live = fight?.battleFightData;
                if (fight == null || !fight.fightStatus || live == null || live.isEnd) return;
                var atk = live.attackerInfo;
                var def = live.defenderInfo;
                if (atk == null || def == null) return;
                bool attacking = Players.IsSelf(atk.PlayerId);
                if (!attacking && !Players.IsSelf(def.PlayerId)) return;
                var self = attacking ? atk : def;
                if (live.isFinishCard != null && live.isFinishCard.TryGetValue(self.PlayerId, out bool ready) && ready) return;

                var ui = UIManager.inst;
                if (ui == null) return;
                var window = WindowField != null ? WindowField.GetValue(ui) as FightWindow : ui.Fight;
                if (window == null || !window.isShowing) return;
                if (CardActionField?.GetValue(window) is long actionSn && actionSn == 0) return;
                var cards = CardsField?.GetValue(window) as List<UIHandCard_Button_Card>;
                if (cards == null || cards.Count == 0) return;

                var atkRolled = _lastBattle?.BattleId == live.battleId
                    && BattleRollState.IsAttackerRollSynced(GameEvents.AttackerPoint, SafeInt(() => atk.Point));
                if (attacking && atkRolled) return;
                bool powerfulAttackActive = !atkRolled && CardPointHelper.HasPlayedCard(atk, CombatMath.PowerfulAttackCardId);
                int hp = HpOf(def.PlayerId);
                if (hp <= 0) return;

                CardPointHelper.TryNarrowPlayedRange(atk, true, out int minAtk, out int maxAtk);
                CardPointHelper.TryNarrowPlayedRange(def, false, out int minDef, out int maxDef);
                bool handAtkIsMonster = IsMonster(atk.PlayerId);
                bool handDefIsMonster = IsMonster(def.PlayerId);
                int handAtkHeroId = HeroIdOf(atk);
                int handDefHeroId = HeroIdOf(def);
                var adjust = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.NormalBattle, 0, handDefIsMonster, handAtkHeroId);
                int seaxExtra = SeaxEntryMarkExtra(def.PlayerId, handAtkHeroId, handDefIsMonster, adjust.Immune, live.battleId, adjust);
                var atkBuffs = TargetBuffsOf(atk.PlayerId);
                var defBuffs = TargetBuffsOf(def.PlayerId);
                var atkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.NormalBattle);
                int handAdjustDelta = adjust.Delta + seaxExtra + atkAdj.Delta;
                bool thorny = CombatMath.HasThornyIgnoreDefense(atkBuffs);
                int faces = JudgeFaces();
                bool monsterMarkedVsMoses = BattleRollState.IsMonsterWithMosesMarkAttackingMoses(
                    handAtkIsMonster, handDefHeroId, ContainsBuff(atkBuffs, CombatMath.MosesPveFlawBuffId));
                bool mosesVsMarkedMonster = BattleRollState.IsMosesAttackingMonsterWithMosesMark(
                    handAtkHeroId, handDefIsMonster, ContainsBuff(defBuffs, CombatMath.MosesPveFlawBuffId));
                bool atkHasMosesPvpFlaw = ContainsBuff(atkBuffs, CombatMath.MosesPvpFlawBuffId);
                bool defHasMosesPvpFlaw = ContainsBuff(defBuffs, CombatMath.MosesPvpFlawBuffId);
                bool atkHasTwinKoi = !handAtkIsMonster && HasRelicOrBuff(atk.PlayerId, CombatMath.TwinKoiRelicId, CombatMath.TwinKoiBuffId, atkBuffs);
                bool atkHasSoup = !handAtkIsMonster && HasRelicOrBuff(atk.PlayerId, CombatMath.PsychedelicSoupRelicId, CombatMath.PsychedelicSoupBuffId, atkBuffs);
                bool defHasSoup = !handDefIsMonster && HasRelicOrBuff(def.PlayerId, CombatMath.PsychedelicSoupRelicId, CombatMath.PsychedelicSoupBuffId, defBuffs);
                bool defHasAirbag = !handDefIsMonster && EnergyOf(def.PlayerId) >= CombatMath.AirbagEnergyCost &&
                    HasRelicOrBuff(def.PlayerId, CombatMath.AirbagRelicId, CombatMath.AirbagBuffId, defBuffs);
                int targetGoldenScales = attacking ? CountBuffLayers(defBuffs, CombatMath.GoldenScaleBuffId) : 0;
                int attackerAwakening = attacking ? CountBuffLayers(atkBuffs, CombatMath.AwakeningBuffId) : 0;

                int? atkKnownDie = monsterMarkedVsMoses ? 0 : (int?)null;
                int atkDieFaces = atkHasMosesPvpFlaw ? Math.Min(faces, 3) : faces;
                int? defKnownDie = mosesVsMarkedMonster ? 0 : (int?)null;
                int defDieFaces = defHasMosesPvpFlaw ? Math.Min(faces, 3) : faces;
                int[] atkDieOutcomes = CombatMath.ResolveJudgeDieOutcomes(faces, atkHasTwinKoi, isAttacking: true, atkHasSoup, atkKnownDie, atkHasMosesPvpFlaw ? 3 : 0);
                int[] defDieOutcomes = CombatMath.ResolveJudgeDieOutcomes(faces, false, isAttacking: false, defHasSoup, defKnownDie, defHasMosesPvpFlaw ? 3 : 0);
                int[] defDodgeDieOutcomes = defHasSoup
                    ? CombatMath.ResolveJudgeDieOutcomes(faces, false, isAttacking: false, true, null, 0)
                    : null;
                int aFlat = atk.Atk;
                int[] aDice = Array.Empty<int>();
                if (!atkRolled)
                    CombatMath.RangeWithOptionalCustomDie(minAtk, maxAtk, out aFlat, out aDice, atkDieFaces, atkKnownDie, atkDieOutcomes);
                int dFlat; int[] dDice;
                if (thorny)
                {
                    dFlat = 0;
                    dDice = (defDieOutcomes != null || defKnownDie.HasValue) ? Array.Empty<int>() : new[] { defDieFaces };
                }
                else CombatMath.RangeWithOptionalCustomDie(minDef, maxDef, out dFlat, out dDice, defDieFaces, defKnownDie, defDieOutcomes);
                int previewBaseDef = thorny ? 0 : def.InitDef;

                int zhaoAtk = 0;
                int rawFox = 0;
                bool hasZhaoPursuit = attacking && _cfg.ShowZhaoPursuit &&
                    CombatMath.HasDivineDescent(atkBuffs) &&
                    FindActiveZhao(out _, out zhaoAtk, out rawFox);
                int fox = 0;
                int targetPanelDef = 0;
                int pAdjDelta = 0;
                bool pImmune = false;
                int pMaxDmg = 0;
                if (hasZhaoPursuit)
                {
                    fox = EffectiveFoxLightInBattle(live.battleId, atk, rawFox);
                    targetPanelDef = PanelDefOf(def.PlayerId, SafeInt(() => def.InitDef));
                    if (!atkRolled && CardPointHelper.HasPlayedCard(atk, CombatMath.DragonRoarCardId) &&
                        !ContainsBuff(defBuffs, CombatMath.DragonRoarDebuffId))
                        targetPanelDef -= Math.Min(3, targetPanelDef);
                    var pAdj = BuffAdjOf(def.PlayerId, CombatMath.DamageContext.NormalBattle, 0, handDefIsMonster, handAtkHeroId, excludeOneShot: true);
                    var pAtkAdj = CombatMath.EvaluateAttackerBuffs(atkBuffs, _attackerBuffTable, CombatMath.DamageContext.NormalBattle, excludeOneShot: true);
                    pAdjDelta = pAdj.Delta + (pAdj.Immune ? 0 : seaxExtra + pAtkAdj.Delta);
                    pImmune = pAdj.Immune;
                    pMaxDmg = pAdj.MaxDamagePerHit;
                }

                int existingDodgeBonus = !attacking ? CardPointHelper.EffectiveDodgeBonus(def) : 0;
                int mosesStacks = !attacking ? ReadMosesDodgeInfo(def, out _) : 0;
                int dodgeMinPoint = mosesStacks > 0 ? mosesStacks + 1 : 0;
                int dodgeFailBaseDef = !attacking && _cfg.DodgeKeepsBaseDefense ? (thorny ? 0 : def.InitDef) : 0;

                int fontSize = _cfg.HandOddsFontSize;
                Color color = attacking ? new Color32(181, 26, 36, 255) : new Color32(16, 82, 159, 255);
                _textByCard.Clear();
                foreach (var item in cards)
                {
                    if (item == null || item.isDisposed || !item.visible || !item.touchable || !item.draggable) continue;
                    var card = item.com_Card;
                    var data = item.CardData;
                    var config = data?.Config;
                    if (card == null || card.isDisposed || !card.visible || config == null ||
                        self.UseCards.Contains(data.Guid)) continue;
                    bool isValidType = attacking
                        ? config.EffectType == EffectType.Attack
                        : (config.EffectType == EffectType.Defense || config.EffectType == EffectType.Dodge);
                    if (!isValidType) continue;

                    bool isDodgeCard = !attacking && config.EffectType == EffectType.Dodge;
                    int cardDodgeBonus = isDodgeCard ? CardPointHelper.GetDodgeBonus(config.Id, config) : 0;
                    CardPointHelper.PointRange range = default;
                    if (isDodgeCard)
                    {
                        if (cardDodgeBonus <= 0) continue;
                    }
                    else
                    {
                        range = CardPointHelper.GetPointRange(config.Id);
                        if (!range.IsValid || range.IsAttack != attacking) continue;
                    }

                    int cardCost = data.BattleCost >= 0 ? data.BattleCost : config.Cost;
                    if (cardCost < 0) cardCost = 0;
                    int cacheKey = (config.Id << 8) ^ (hasZhaoPursuit && cardCost >= 2 ? 1 : 0);
                    if (!_textByCard.TryGetValue(cacheKey, out var label))
                    {
                        double odds = isDodgeCard
                            ? CombatMath.PreviewDodgeCardOdds(cardDodgeBonus, existingDodgeBonus,
                                minAtk, maxAtk, hp, faces, dodgeFailBaseDef,
                                handAdjustDelta, adjust.Immune, adjust.MaxDamagePerHit,
                                dodgeMinPoint, powerfulAttackActive,
                                atkRolled || monsterMarkedVsMoses,
                                monsterMarkedVsMoses ? 0 : GameEvents.AttackerPoint,
                                atkRolled ? atk.Atk : maxAtk,
                                atkDieFaces,
                                (atkRolled || monsterMarkedVsMoses) ? null : atkDieOutcomes,
                                defDodgeDieOutcomes, defHasAirbag)
                            : CombatMath.PreviewCardOdds(attacking, range.Min, range.Max, aFlat, aDice, dFlat, dDice,
                                hp, handAdjustDelta, adjust.Immune, adjust.MaxDamagePerHit, config.Id, previewBaseDef, powerfulAttackActive,
                                hasZhaoPursuit, zhaoAtk, fox, cardCost, targetPanelDef, pAdjDelta, pImmune, pMaxDmg,
                                atkRolled ? null : atkDieOutcomes, defDieOutcomes, defHasAirbag,
                                targetGoldenScales, attackerAwakening);
                        label = PctPlain(odds);
                        _textByCard.Add(cacheKey, label);
                    }

                    var badge = card.GetChild(BadgeName) as GTextField;
                    if (badge == null)
                    {
                        badge = new GTextField
                        {
                            name = BadgeName, touchable = false, autoSize = AutoSizeType.Both,
                            stroke = 2f, strokeColor = UnityEngine.Color.white
                        };
                        badge.textFormat.bold = true;
                        card.AddChild(badge);
                        _badges.Add(badge);
                    }
                    var format = badge.textFormat;
                    if (format.size != fontSize || !format.color.Equals(color))
                    {
                        format.size = fontSize;
                        format.color = color;
                        badge.textFormat = format;
                    }
                    if (badge.text != label) badge.text = label;
                    badge.SetXY((card.width - badge.width) * 0.5f + _cfg.HandOddsOffsetX,
                        -badge.height - 4f + _cfg.HandOddsOffsetY);
                    _current.Add(badge);
                }
            }

            private void RemoveUnused()
            {
                for (int i = _badges.Count - 1; i >= 0; i--)
                {
                    var badge = _badges[i];
                    if (_current.Contains(badge)) continue;
                    if (!badge.isDisposed) badge.Dispose();
                    _badges.RemoveAt(i);
                }
            }
        }
    }
}
