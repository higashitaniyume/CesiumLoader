using System;
using System.Reflection;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;
using UI;
using party.model;

namespace CombatOddsMod
{
    public static partial class ModEntry
    {
        private static FightWindowSync _fightSync;

        /// <summary>
        /// 高频（0.15s）同步 FightWindow 覆盖层与「确认战斗（STEP_CHALLENGE）」预估读数：
        ///   1. 正式战斗期间，若 BattleS2C 早于 FightWindow.ShowWin() 到达导致首帧漏显，
        ///      窗口一旦可见立刻自动挂上覆层；外部面板停止接管时亦自动恢复。
        ///   2. 自己或队友触发发起战斗弹窗、尚未点击「战斗」确认（服务器尚未下发 BattleS2C）时，
        ///      直接基于 FightWindow._AttackerData/_DefenderData 的实时面板、条件筹码加攻与 Buff
        ///      渲染开战前胜率预估；点击「离开」关窗后立刻清空，点「战斗」后无缝过渡至正式 BattleS2C。
        /// </summary>
        private sealed class FightWindowSync : IDisposable
        {
            private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            private static readonly FieldInfo CachedFightWindowField = typeof(UIManager).GetField("_cachedFightWindow", PrivateInstance);
            private static readonly FieldInfo AttackerDataField = typeof(FightWindow).GetField("_AttackerData", PrivateInstance);
            private static readonly FieldInfo DefenderDataField = typeof(FightWindow).GetField("_DefenderData", PrivateInstance);

            private string _lastError;

            public void Start() => Timers.inst.Add(0.15f, 0, OnTimer);

            public void Dispose()
            {
                Timers.inst.Remove(OnTimer);
            }

            private void OnTimer(object unused)
            {
                try
                {
                    Poll();
                    _lastError = null;
                }
                catch (Exception e)
                {
                    if (_lastError != e.Message)
                    {
                        _lastError = e.Message;
                        SdkLog.Warn("CombatOdds", "战斗窗口覆盖层同步异常: " + e.Message);
                    }
                }
            }

            private static void Poll()
            {
                if (_disposed || _cfg == null || !_cfg.Enabled) return;
                if (!SimpleSingletonProvider<UIManager>.hasInstance) return;
                var ui = UIManager.inst;
                if (ui == null) return;

                var window = CachedFightWindowField != null ? CachedFightWindowField.GetValue(ui) as FightWindow : null;
                bool showing = window != null && window.isShowing;

                if (_lastBattle != null)
                {
                    if (showing)
                    {
                        SyncFightOverlayVisibility();
                    }
                    else if (IsLiveBattleEndedOrAbsent())
                    {
                        _lastBattle = null;
                        Clear();
                    }
                    else
                    {
                        SyncFightOverlayVisibility(temporarilyHidden: true);
                    }
                    return;
                }

                var uiWin = showing ? window.contentPane as UIFightWindow : null;
                int step = uiWin?.step != null ? uiWin.step.selectedIndex : 0;
                bool hiddenByUser = uiWin?.com_LaunchPK?.Hide != null && uiWin.com_LaunchPK.Hide.selectedIndex != 0;

                var mode = BattleRollState.ResolveChallengePreviewMode(
                    previewEnabled: _cfg.ShowPreBattlePreview,
                    hasActiveBattle: false,
                    fightWindowShowing: showing,
                    fightStep: step,
                    challengeWindowHiddenByUser: hiddenByUser);

                switch (mode)
                {
                    case ChallengePreviewMode.Clear:
                        if (_challengePreviewActive || _challengePreviewKey != null) Clear();
                        return;

                    case ChallengePreviewMode.HideTemporarily:
                        SyncFightOverlayVisibility(temporarilyHidden: true);
                        return;

                    case ChallengePreviewMode.Hold:
                        if (_challengePreviewActive) SyncFightOverlayVisibility();
                        return;

                    case ChallengePreviewMode.Show:
                        RefreshChallengePreview(window);
                        return;
                }
            }

            private static bool IsLiveBattleEndedOrAbsent()
            {
                try
                {
                    if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return true;
                    var live = SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData;
                    return live == null || live.isEnd;
                }
                catch { return false; }
            }

            private static void RefreshChallengePreview(FightWindow window)
            {
                var atkData = AttackerDataField?.GetValue(window) as BattlePlayerData;
                var defData = DefenderDataField?.GetValue(window) as BattlePlayerData;
                if (atkData?.player == null || defData?.player == null) return;

                long atkId = atkData.player.Id;
                long defId = defData.player.Id;
                if (atkId == 0 || defId == 0) return;

                bool atkIsMonster = atkData.characterType == CharacterType.Monster || IsMonster(atkId);
                bool defIsMonster = defData.characterType == CharacterType.Monster || IsMonster(defId);
                int atkPanel = atkData.Property?.ATK != null ? Math.Max(0, atkData.Property.ATK.Value) : PanelAtkOf(atkId);
                int defBase = defData.Property?.DEF != null ? Math.Max(0, defData.Property.DEF.Value) : PanelDefOf(defId, 0);
                int defHp = defData.Property?.HP != null ? defData.Property.HP.Value : HpOf(defId);
                bool baseCannotFightBack = defIsMonster && defData.Property?.Counter != null && !defData.Property.Counter.Value;

                int atkHeroId = atkData.player.Hero != null ? atkData.player.Hero.HeroId : 0;
                int defHeroId = defData.player.Hero != null ? defData.player.Hero.HeroId : 0;

                var simInput = BuildPreBattleSimInput(atkData, defData, atkId, defId, atkHeroId, defHeroId,
                    atkIsMonster, defIsMonster, atkPanel, baseCannotFightBack);
                var sim = BattleRollState.SimulatePreBattle(simInput);

                string defBuffFp = BuffFingerprint(defId);
                string atkBuffFp = BuffFingerprint(atkId);
                string zhaoKey = FindActiveZhao(out long zhaoId, out int zhaoAtk, out int rawFox)
                    ? (zhaoId + ":" + zhaoAtk + ":" + rawFox + ":" + BuffFingerprint(zhaoId))
                    : string.Empty;

                string key = atkId + "|" + defId + "|" + sim.SimulatedAtk + "|" + sim.ExtraMarkLayers + "|"
                    + sim.ExtraMarkDamageDelta + "|" + EnergyOf(atkId) + "|" + EnergyOf(defId) + "|"
                    + defBase + "|" + defHp + "|" + sim.CannotFightBack + "|"
                    + string.Join(",", sim.BonusItems) + "|" + defBuffFp + "|" + atkBuffFp + "|" + zhaoKey + "|"
                    + _cfg.ShowForOthers + "|" + _cfg.ShowPreBattlePreview + "|" + _cfg.ShowBuffBreakdown + "|"
                    + _cfg.ShowMosesDodge + "|" + _cfg.ShowZhaoPursuit + "|" + _cfg.ShowMonsterKillGold + "|"
                    + _cfg.ColorHighlight + "|" + _cfg.DodgeKeepsBaseDefense;

                if (string.Equals(key, _challengePreviewKey, StringComparison.Ordinal))
                {
                    if (_challengePreviewActive) SyncFightOverlayVisibility();
                    return;
                }

                _challengePreviewKey = key;
                var synthetic = new Battle
                {
                    BattleId = 0,
                    Attacker = new BattleRole
                    {
                        PlayerId = atkId,
                        HeroId = atkHeroId,
                        InitAtk = sim.SimulatedAtk,
                        Atk = sim.SimulatedAtk,
                        MinAtk = sim.SimulatedAtk,
                        MaxAtk = sim.SimulatedAtk,
                        Point = 0,
                    },
                    Defender = new BattleRole
                    {
                        PlayerId = defId,
                        HeroId = defHeroId,
                        InitDef = defBase,
                        Def = defBase,
                        MinDef = defBase,
                        MaxDef = defBase,
                        Point = 0,
                        CanNotFightBack = sim.CannotFightBack,
                    },
                    IsEnd = false,
                };

                RenderBattle(synthetic, isChallengePreview: true, preBattleSim: sim);
                _challengePreviewActive = !string.IsNullOrEmpty(_lastOverlayText);
                // 尊重 ShowForOthers=false：若 RenderBattle 跳过并清掉了 _challengePreviewKey，重新记下指纹避免每 0.15s 重跑。
                if (!_challengePreviewActive) _challengePreviewKey = key;
            }

            private static PreBattleSimInput BuildPreBattleSimInput(
                BattlePlayerData atkData, BattlePlayerData defData,
                long atkId, long defId, int atkHeroId, int defHeroId,
                bool atkIsMonster, bool defIsMonster, int atkPanel, bool baseCannotFightBack)
            {
                var input = new PreBattleSimInput
                {
                    AttackerPanelAtk = atkPanel,
                    AttackerHeroId = atkHeroId,
                    AttackerIsMonster = atkIsMonster,
                    AttackerHp = atkData.Property?.HP != null ? atkData.Property.HP.Value : HpOf(atkId),
                    AttackerMaxHp = atkData.Property != null ? atkData.Property.maxHP : 0,
                    AttackerHandCount = atkIsMonster ? 0 : Math.Max(0, Players.HandCount(atkId)),

                    DefenderHeroId = defHeroId,
                    DefenderIsMonster = defIsMonster,
                    DefenderHandCount = defIsMonster ? 0 : Math.Max(0, Players.HandCount(defId)),
                    DefenderMarkLayers = MarkLayersOf(defId),
                    DefenderMoveSpeedAffected = IsMoveSpeedAffected(defData),
                    DefenderCannotFightBack = baseCannotFightBack,

                    AttackerHasBonnieStealth = HasBuffId(atkId, CombatMath.BonnieStealthBuffId),
                    AttackerHasMosesPrecisionAtk = HasBuffId(atkId, CombatMath.MosesPrecisionAtkBuffId),
                    AttackerHasChaoFanDebuff = HasBuffId(atkId, BattleRollState.ChaoFanBuff1Id) || HasBuffId(atkId, BattleRollState.ChaoFanBuff2Id),
                    DefenderHasHero307PvpMark = HasBuffId(defId, BattleRollState.Hero307PvpMarkBuffId),
                    DefenderHasHero307PveMark = HasBuffId(defId, BattleRollState.Hero307PveMarkBuffId),
                };

                if (!atkIsMonster)
                {
                    input.AttackerRelicInput = ReadAtkInput(atkData);
                    try
                    {
                        var ids = atkData.GetRelicIds();
                        if (ids != null)
                        {
                            for (int i = 0; i < ids.Count; i++)
                            {
                                switch (ids[i])
                                {
                                    case BattleRollState.NormalScopeRelicId: input.HasNormalScope = true; break;
                                    case BattleRollState.HawkScopeRelicId: input.HasHawkScope = true; break;
                                    case BattleRollState.SportBandRelicId: input.HasSportBand = true; break;
                                    case BattleRollState.TeaCakeRelicId: input.HasTeaCake = true; break;
                                    case BattleRollState.AdrenalineHighRelicId: input.HasAdrenalineHigh = true; break;
                                    case CombatMath.TwinKoiRelicId: input.HasTwinKoi = true; break;
                                }
                            }
                        }
                    }
                    catch { }
                    if (!input.HasTwinKoi && HasBuffId(atkId, CombatMath.TwinKoiBuffId))
                        input.HasTwinKoi = true;
                }

                return input;
            }

            private static bool IsMoveSpeedAffected(BattlePlayerData pd)
            {
                try
                {
                    if (pd?.Property == null) return false;
                    int add = pd.Property.ExtraAddMovePoint != null ? pd.Property.ExtraAddMovePoint.Value : 0;
                    int minus = pd.Property.ExtraMinusMovePoint != null ? pd.Property.ExtraMinusMovePoint.Value : 0;
                    return add != 0 || minus != 0;
                }
                catch { return false; }
            }
        }
    }
}
