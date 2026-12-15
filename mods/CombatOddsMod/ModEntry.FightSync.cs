using System;
using System.Reflection;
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

                bool defIsMonster = defData.characterType == CharacterType.Monster || IsMonster(defId);
                int atkPanel = atkData.Property?.ATK != null ? Math.Max(0, atkData.Property.ATK.Value) : PanelAtkOf(atkId);
                int relicAtkBonus = atkData.characterType != CharacterType.Monster
                    ? BattleRollState.EvaluateChallengeRelicAtkBonus(ReadAtkInput(atkData), defIsMonster)
                    : 0;
                int atkBase = atkPanel + relicAtkBonus;
                int defBase = defData.Property?.DEF != null ? Math.Max(0, defData.Property.DEF.Value) : PanelDefOf(defId, 0);
                int defHp = defData.Property?.HP != null ? defData.Property.HP.Value : HpOf(defId);
                bool cannotFightBack = defIsMonster && defData.Property?.Counter != null && !defData.Property.Counter.Value;

                int atkHeroId = atkData.player.Hero != null ? atkData.player.Hero.HeroId : 0;
                int defHeroId = defData.player.Hero != null ? defData.player.Hero.HeroId : 0;

                string defBuffFp = BuffFingerprint(defId);
                string atkBuffFp = BuffFingerprint(atkId);
                string zhaoKey = FindActiveZhao(out long zhaoId, out int zhaoAtk, out int rawFox)
                    ? (zhaoId + ":" + zhaoAtk + ":" + rawFox)
                    : string.Empty;

                string key = atkId + "|" + defId + "|" + atkBase + "|" + defBase + "|" + defHp + "|"
                    + cannotFightBack + "|" + defBuffFp + "|" + atkBuffFp + "|" + zhaoKey + "|"
                    + _cfg.ShowForOthers + "|" + _cfg.ShowBuffBreakdown + "|" + _cfg.ShowMosesDodge + "|"
                    + _cfg.ShowZhaoPursuit + "|" + _cfg.ShowMonsterKillGold;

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
                        InitAtk = atkBase,
                        Atk = atkBase,
                        MinAtk = atkBase,
                        MaxAtk = atkBase,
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
                        CanNotFightBack = cannotFightBack,
                    },
                    IsEnd = false,
                };

                RenderBattle(synthetic, isChallengePreview: true);
                _challengePreviewActive = !string.IsNullOrEmpty(_lastOverlayText);
                // 尊重 ShowForOthers=false：若 RenderBattle 跳过并清掉了 _challengePreviewKey，重新记下指纹避免每 0.15s 重跑。
                if (!_challengePreviewActive) _challengePreviewKey = key;
            }
        }
    }
}
