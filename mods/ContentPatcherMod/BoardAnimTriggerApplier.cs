using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using Core.Unit;
using GameLogic;
using party.model;
using Tools;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 BoardAnimTrigger:&lt;HeroId&gt;[:&lt;SkinId&gt;|*]/&lt;EventName&gt;：
    /// 监听棋盘事件（HandGained / CardUsed / ShopBought / RewardSelected / BoardHeal / BoardHurt），
    /// 在主线程且角色处于 Idle 状态、非战斗演出且通过墙钟 CooldownSec 冷却时调用 CharacterAnimator.TriggerAnime(...)。
    /// </summary>
    internal sealed class BoardAnimTriggerApplier : IDisposable
    {
        private sealed class TriggerRule
        {
            public int HeroId;
            public int SkinId;
            public bool IsWildcard;
            public BoardAnimEventKind EventKind;
            public string AnimeName;
            public double CooldownSec;
            public bool SelfOnly;
            public Dictionary<string, string> RuntimeWhen;
        }

        private readonly struct PendingBoardEvent
        {
            public readonly BoardAnimEventKind Kind;
            public readonly long PlayerId;

            public PendingBoardEvent(BoardAnimEventKind kind, long playerId)
            {
                Kind = kind;
                PlayerId = playerId;
            }
        }

        private readonly List<TriggerRule> _rules = new List<TriggerRule>();
        private readonly object _queueLock = new object();
        private readonly Queue<PendingBoardEvent> _pending = new Queue<PendingBoardEvent>();
        private readonly Dictionary<long, int> _lastHandCount = new Dictionary<long, int>();
        private readonly Dictionary<string, long> _lastFireTicks = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;

        private bool _subscribed;

        public BoardAnimTriggerApplier(ModLogger log, Func<BattleRuntimeContext> battleContextProvider = null)
        {
            _log = log;
            _battleContextProvider = battleContextProvider;
        }

        public bool HasRules => _rules.Count > 0;

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(p.Action, "Trigger", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!BoardAnimTriggerLogic.TryParseTarget(p.Target, p.Entry?.BoardEvent, out int heroId, out int skinId, out bool isWildcard, out var kind))
                    continue;

                string animeName = (p.Entry?.AnimeName ?? "").Trim();
                if (animeName.Length == 0)
                {
                    _log.Warn($"BoardAnimTrigger 缺少 AnimeName，已跳过 ({p.Target})");
                    continue;
                }

                _rules.Add(new TriggerRule
                {
                    HeroId = heroId,
                    SkinId = skinId,
                    IsWildcard = isWildcard,
                    EventKind = kind,
                    AnimeName = animeName,
                    CooldownSec = BoardAnimTriggerLogic.ResolveCooldownSec(p.Entry?.CooldownSec),
                    SelfOnly = p.Entry != null && p.Entry.SelfOnly,
                    RuntimeWhen = p.RuntimeWhen
                });
            }

            if (!HasRules) return;

            GameEvents.HandChanged += OnHandChanged;
            GameEvents.EffectCardUsed += OnEffectCardUsed;
            GameEvents.QuickCardUsed += OnQuickCardUsed;
            GameEvents.ShopSettled += OnShopSettled;
            GameEvents.RelicSelected += OnRelicSelected;
            GameEvents.RewardCardSelected += OnRewardCardSelected;
            GameEvents.HeroHpChanged += OnHeroHpChanged;
            _subscribed = true;
            GameEvents.StartAutoHook();

            _log.Info($"BoardAnimTriggerApplier 就绪: {_rules.Count} 条棋盘事件动作规则");
        }

        public void OnSceneChanged(bool unloaded)
        {
            if (!unloaded) return;
            lock (_queueLock)
            {
                _pending.Clear();
                _lastHandCount.Clear();
            }
            _lastFireTicks.Clear();
        }

        public void StepFrame()
        {
            if (!HasRules) return;

            List<PendingBoardEvent> batch = null;
            lock (_queueLock)
            {
                if (_pending.Count == 0) return;
                batch = new List<PendingBoardEvent>(_pending.Count);
                while (_pending.Count > 0)
                    batch.Add(_pending.Dequeue());
            }

            if (BattleContextTracker.TryGetActiveBattleDirector(out _))
                return;

            long nowTicks = DateTime.UtcNow.Ticks;
            var battleCtx = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;

            for (int i = 0; i < batch.Count; i++)
            {
                ProcessBoardEvent(batch[i], nowTicks, battleCtx);
            }
        }

        private void ProcessBoardEvent(PendingBoardEvent evt, long nowTicks, BattleRuntimeContext battleCtx)
        {
            try
            {
                if (evt.PlayerId == 0) return;
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm?.battle;
                if (battle?.PlayerDatas == null) return;

                BattlePlayerData targetPd = null;
                for (int i = 0; i < battle.PlayerDatas.Count; i++)
                {
                    var pd = battle.PlayerDatas[i];
                    if (pd?.player != null && pd.player.Id == evt.PlayerId)
                    {
                        targetPd = pd;
                        break;
                    }
                }
                if (targetPd?.player?.Hero == null) return;

                int heroId = targetPd.player.Hero.HeroId;
                int skinId = targetPd.player.standingPainting?.ItemID ?? 0;
                long selfId = gm.account != null ? gm.account.GetPlayerID() : 0;

                var rule = SelectRule(evt.Kind, heroId, skinId, evt.PlayerId == selfId, battleCtx);
                if (rule == null) return;

                string cdKey = evt.PlayerId + "|" + (int)evt.Kind + "|" + rule.AnimeName;
                if (_lastFireTicks.TryGetValue(cdKey, out long lastTicks)
                    && !BoardAnimTriggerLogic.CanFireAfterCooldown(lastTicks, nowTicks, rule.CooldownSec))
                {
                    return;
                }

                var anim = targetPd.CharacterInst?.characterAnimator;
                if (!SpriteSequenceLoader.IsUnityObjectAlive(anim) || !IsActiveInHierarchySafe(anim))
                    return;

                bool isWalking = anim.GetAnimeStatus("Walk") || anim.GetAnimeStatus("Walk-Back");
                bool isDead = anim.GetDieAnimeStatus();
                bool isHosp = anim.GetAnimeStatus("Hospitalized");
                bool isSleep = anim.GetAnimeStatus("Sleep");

                string currentAction = ReadSpriteActionName(anim);
                if (!BoardAnimTriggerLogic.IsBoardActorIdle(isWalking, isDead, isHosp, isSleep, isInBattleDirector: false, currentAction))
                    return;

                _lastFireTicks[cdKey] = nowTicks;
                anim.TriggerAnime(rule.AnimeName);
            }
            catch { }
        }

        private TriggerRule SelectRule(BoardAnimEventKind kind, int heroId, int skinId, bool isSelf, BattleRuntimeContext battleCtx)
        {
            TriggerRule best = null;
            int bestSpec = -1;
            for (int i = 0; i < _rules.Count; i++)
            {
                var r = _rules[i];
                if (r.EventKind != kind) continue;
                if (r.SelfOnly && !isSelf) continue;
                if (!r.IsWildcard && r.HeroId != heroId) continue;
                if (r.SkinId > 0 && r.SkinId != skinId) continue;
                if (!RuntimeConditionLogic.MatchesBattleContext(r.RuntimeWhen, battleCtx)) continue;

                int spec = (r.IsWildcard ? 0 : 10) + (r.SkinId > 0 ? 5 : 0) + (r.SelfOnly ? 2 : 0);
                if (spec >= bestSpec)
                {
                    bestSpec = spec;
                    best = r;
                }
            }
            return best;
        }

        private void Enqueue(BoardAnimEventKind kind, long playerId)
        {
            if (playerId == 0) return;
            lock (_queueLock)
            {
                if (_pending.Count < 64)
                    _pending.Enqueue(new PendingBoardEvent(kind, playerId));
            }
        }

        private void OnHandChanged(long playerId, IReadOnlyList<CardInfo> cards)
        {
            if (playerId == 0 || cards == null) return;
            int count = cards.Count;
            bool gained;
            lock (_queueLock)
            {
                int prev = _lastHandCount.TryGetValue(playerId, out int p) ? p : -1;
                _lastHandCount[playerId] = count;
                gained = BoardAnimTriggerLogic.IsHandGain(prev, count);
            }
            if (gained)
                Enqueue(BoardAnimEventKind.HandGained, playerId);
        }

        private void OnEffectCardUsed(long playerId, int cardId, int remain) =>
            Enqueue(BoardAnimEventKind.CardUsed, playerId);

        private void OnQuickCardUsed(long playerId, int cardId, int originalCardId) =>
            Enqueue(BoardAnimEventKind.CardUsed, playerId);

        private void OnShopSettled(ShopSettlement s)
        {
            if (s != null && s.BuyCards != null && s.BuyCards.Length > 0)
                Enqueue(BoardAnimEventKind.ShopBought, s.PlayerId);
        }

        private void OnRelicSelected(long playerId, int relicId) =>
            Enqueue(BoardAnimEventKind.RewardSelected, playerId);

        private void OnRewardCardSelected(long playerId, int cardId) =>
            Enqueue(BoardAnimEventKind.RewardSelected, playerId);

        private void OnHeroHpChanged(long playerId, int changeHp, int maxHp)
        {
            if (changeHp > 0) Enqueue(BoardAnimEventKind.BoardHeal, playerId);
            else if (changeHp < 0) Enqueue(BoardAnimEventKind.BoardHurt, playerId);
        }

        private static string ReadSpriteActionName(CharacterAnimator anim)
        {
            try
            {
                var sr = GetSpriteRendererSafe(anim);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(sr)) return "";
                var sp = GetSpriteSafe(sr);
                if (!SpriteSequenceLoader.IsUnityObjectAlive(sp)) return "";
                string name = GetUnityNameSafe(sp);
                if (name.StartsWith("CP_", StringComparison.Ordinal)) return "";
                CharacterAnimLogic.ParseSpriteName(name, out string action, out _);
                return action ?? "";
            }
            catch { return ""; }
        }

        public void Dispose()
        {
            if (_subscribed)
            {
                GameEvents.HandChanged -= OnHandChanged;
                GameEvents.EffectCardUsed -= OnEffectCardUsed;
                GameEvents.QuickCardUsed -= OnQuickCardUsed;
                GameEvents.ShopSettled -= OnShopSettled;
                GameEvents.RelicSelected -= OnRelicSelected;
                GameEvents.RewardCardSelected -= OnRewardCardSelected;
                GameEvents.HeroHpChanged -= OnHeroHpChanged;
                _subscribed = false;
            }
            lock (_queueLock)
            {
                _pending.Clear();
                _lastHandCount.Clear();
            }
            _lastFireTicks.Clear();
            _rules.Clear();
        }

        private static bool IsActiveInHierarchySafe(Component c)
        {
            try { return IsActiveInHierarchyRaw(c); }
            catch { return false; }
        }

        private static SpriteRenderer GetSpriteRendererSafe(Component c)
        {
            try { return GetSpriteRendererRaw(c); }
            catch { return null; }
        }

        private static Sprite GetSpriteSafe(SpriteRenderer sr)
        {
            try { return GetSpriteRaw(sr); }
            catch { return null; }
        }

        private static string GetUnityNameSafe(UnityEngine.Object obj)
        {
            try { return GetUnityNameRaw(obj) ?? ""; }
            catch { return ""; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsActiveInHierarchyRaw(Component c) => c.gameObject.activeInHierarchy;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static SpriteRenderer GetSpriteRendererRaw(Component c) => c.GetComponent<SpriteRenderer>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Sprite GetSpriteRaw(SpriteRenderer sr) => sr.sprite;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GetUnityNameRaw(UnityEngine.Object obj) => obj.name;
    }
}
