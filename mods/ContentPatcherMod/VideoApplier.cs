using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using GameLogic;
using party.model;
using UI;
using UnityEngine;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 .usm 视频替换：
    /// 1) Video:&lt;VideoKey&gt;（替换游戏既有视频，如 VHandCard_* / VKVLoop_* / VAccountBackground_* / VSkill_*）；
    /// 2) CardVideo:&lt;CardId&gt; / CardVideoFull:&lt;CardId&gt;（将任意普通静态卡牌替换为原生 .usm 动态卡面）。
    ///
    /// 性能策略：
    /// - 仅在手牌变化、切场、卡牌渲染回调或每 250ms 扫描一次舞台发现 UICom_Card，避免每帧深度遍历整棵 FairyGUI 节点树；
    /// - 每帧仅对已追踪的少量可见卡牌同步解码桥材质；
    /// - 无人展示的常驻 USM 解码桥空闲超过 1.5s 自动暂停解码，切回展示时零黑屏即时恢复。
    /// </summary>
    internal sealed class VideoApplier : IDisposable
    {
        private sealed class VideoKeyBinding
        {
            public VideoChoices Choices;
            public float VoiceVolume;
            public bool Foreground;
            public int SortingOrder;
            public bool RespectBattleSpeed;
            public bool RespectTimeScale;
            public bool WaitForPhaseAnim;
            public long MaxWaitTicks;
            public bool OncePerAttack;
            public bool DedupePerAttack;
            public int FadeInMs;
            public int FadeOutMs;
            public float FadeInScale;
            public float FadeOutScale;
            public int? MaxFrameDrop;
        }

        private sealed class PendingForegroundPlay
        {
            public string VideoKey;
            public string UsmPath;
            public string VoicePath;
            public float VoiceVolume;
            public VideoKeyBinding Binding;
            public long QueuedUtcTicks;
            public int AttackEpoch;
        }

        private sealed class CardVideoBinding
        {
            public string UsmPath;
            public bool FullCard;
            public bool SelfOnly;
            public string TrackingKey;
        }

        private readonly SkillVideoLayout _skillLayout = new SkillVideoLayout();
        private readonly ForegroundVideoOverlay _foregroundOverlay;
        private readonly ForegroundVideoGuard _fgGuard = new ForegroundVideoGuard();
        private readonly SelfCardOwnershipTracker _selfCardOwnership = new SelfCardOwnershipTracker();
        private readonly HashSet<string> _fullscreen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _protectedVideoKeys = new List<string>();
        private readonly System.Random _rng = new System.Random();
        private readonly Dictionary<string, VideoKeyBinding> _videoKeyOverrides = new Dictionary<string, VideoKeyBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, object> _voiceClipCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CardVideoBinding> _cardVideoOverrides = new Dictionary<string, CardVideoBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly List<UICom_Card> _trackedCards = new List<UICom_Card>(16);
        private readonly HashSet<UICom_Card> _trackedCardSet = new HashSet<UICom_Card>();
        private readonly HashSet<string> _activeUsmPathsScratch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly ModLogger _log;

        private IDisposable _subVideo;
        private IDisposable _subCardRender;
        private bool _subscribedHand;
        private bool _subscribedCardPlays;
        private bool _subscribedBattleDice;
        private bool _hasDiceVariants;
        private bool _hasForegroundVideos;
        private bool _hasSelfOnlyCards;
        private PendingForegroundPlay _pendingForeground;
        private long _nextDiscoverTicks;
        private long _nextIdleCheckTicks;

        public Func<bool> HasBlockingPhaseAnim;
        public Action<string> OnForegroundVideoEnded;

        public VideoApplier(ModLogger log)
        {
            _log = log;
            _foregroundOverlay = new ForegroundVideoOverlay(log);
            _foregroundOverlay.OnVideoCompleted = HandleForegroundVideoCompleted;
        }

        public void Install(IList<PlannedPatch> plan, bool enableUsmCardVideos, bool cardVideoSelfOnly = false)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(p.Target) || (p.Choices == null && string.IsNullOrEmpty(p.FromFile))) continue;

                if (p.Target.StartsWith("Video:", StringComparison.OrdinalIgnoreCase))
                {
                    string key = p.Target.Substring("Video:".Length).Trim();
                    if (string.IsNullOrEmpty(key)) continue;
                    var choices = p.Choices;
                    if (choices == null)
                    {
                        if (!p.FromFile.EndsWith(".usm", StringComparison.OrdinalIgnoreCase)) continue;
                        string physical = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                        if (string.IsNullOrEmpty(physical)) continue;
                        choices = new VideoChoices(physical);
                    }
                    bool isSkillKey = key.StartsWith("VSkill_", StringComparison.OrdinalIgnoreCase);
                    float voiceVolume = p.Entry != null && p.Entry.Volume > 0f ? p.Entry.Volume : 1.0f;
                    bool foreground = p.Entry != null && p.Entry.Foreground;
                    int sortingOrder = p.Entry != null && p.Entry.SortingOrder.HasValue
                        ? p.Entry.SortingOrder.Value
                        : ForegroundVideoOverlay.DefaultSortingOrder;
                    // 自定义 VSkill_* 默认免受 SpeedHackMod 加速与 maxFrameDrop=Ten 丢帧（可显式设 RespectBattleSpeed / RespectTimeScale: true 放开）
                    bool respectSpeed = ForegroundVideoTransition.ResolveRespectTimeScale(
                        p.Entry?.UseUnscaledTime,
                        p.Entry?.RespectTimeScale,
                        p.Entry?.RespectBattleSpeed,
                        defaultValue: !isSkillKey);
                    bool waitForPhaseAnim = p.Entry == null || p.Entry.WaitForPhaseAnim;
                    double maxWaitSec = ForegroundVideoTransition.ResolveMaxWaitSec(p.Entry?.MaxWaitSec);
                    bool oncePerAttack = p.Entry != null && p.Entry.OncePerAttack.HasValue && p.Entry.OncePerAttack.Value;
                    bool dedupePerAttack = p.Entry == null || p.Entry.DedupePerAttack;
                    int fadeInMs = ForegroundVideoTransition.ResolveFadeDurationMs(
                        p.Entry?.FadeInMs,
                        p.Entry?.FadeInSec,
                        ForegroundVideoTransition.DefaultFadeInMs);
                    int fadeOutMs = ForegroundVideoTransition.ResolveFadeDurationMs(
                        p.Entry?.FadeOutMs,
                        p.Entry?.FadeOutSec,
                        ForegroundVideoTransition.DefaultFadeOutMs);
                    float fadeInScale = p.Entry != null && p.Entry.FadeInScale.HasValue
                        ? p.Entry.FadeInScale.Value
                        : ForegroundVideoTransition.DefaultFadeInScale;
                    float fadeOutScale = p.Entry != null && p.Entry.FadeOutScale.HasValue
                        ? p.Entry.FadeOutScale.Value
                        : ForegroundVideoTransition.DefaultFadeOutScale;
                    int? maxFrameDrop = p.Entry?.MaxFrameDrop;

                    _videoKeyOverrides[key] = new VideoKeyBinding
                    {
                        Choices = choices,
                        VoiceVolume = voiceVolume,
                        Foreground = foreground,
                        SortingOrder = sortingOrder,
                        RespectBattleSpeed = respectSpeed,
                        RespectTimeScale = respectSpeed,
                        WaitForPhaseAnim = waitForPhaseAnim,
                        MaxWaitTicks = (long)(maxWaitSec * TimeSpan.TicksPerSecond),
                        OncePerAttack = oncePerAttack,
                        DedupePerAttack = dedupePerAttack,
                        FadeInMs = fadeInMs,
                        FadeOutMs = fadeOutMs,
                        FadeInScale = fadeInScale,
                        FadeOutScale = fadeOutScale,
                        MaxFrameDrop = maxFrameDrop
                    };
                    if (choices.HasDiceConditions) _hasDiceVariants = true;
                    if (foreground) _hasForegroundVideos = true;
                    if (p.Entry != null && (p.Entry.FullScreen || (foreground && isSkillKey)))
                        _fullscreen.Add(key);
                    else
                        _fullscreen.Remove(key);
                }
                else if (enableUsmCardVideos &&
                         (p.Target.StartsWith("CardVideo:", StringComparison.OrdinalIgnoreCase) ||
                          p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase)))
                {
                    bool full = p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase) || p.Entry.FullCard;
                    bool selfOnly = cardVideoSelfOnly || (p.Entry != null && p.Entry.SelfOnly);
                    if (selfOnly) _hasSelfOnlyCards = true;
                    string rawId = p.Target.Substring(p.Target.IndexOf(':') + 1).Trim();
                    string physical = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                    if (string.IsNullOrEmpty(rawId) || string.IsNullOrEmpty(physical)) continue;

                    string assetKey = rawId.StartsWith("UT_", StringComparison.OrdinalIgnoreCase) ? rawId : "UT_HandCard_" + rawId;
                    var binding = new CardVideoBinding
                    {
                        UsmPath = physical,
                        FullCard = full,
                        SelfOnly = selfOnly,
                        TrackingKey = "CP_USM:" + p.Pack.Manifest.Id + ":" + assetKey
                    };
                    _cardVideoOverrides[assetKey] = binding;
                    _cardVideoOverrides[rawId] = binding;
                    // 仅非 SelfOnly 时同步保护原生动态卡面视频 Key，避免全局覆盖其他玩家打出的原生动态卡
                    if (!selfOnly)
                    {
                        _videoKeyOverrides[assetKey] = new VideoKeyBinding { Choices = new VideoChoices(physical), VoiceVolume = 1.0f };
                        _fullscreen.Remove(assetKey);
                    }
                }
            }

            if (_videoKeyOverrides.Count == 0 && _cardVideoOverrides.Count == 0) return;

            if (_videoKeyOverrides.Count > 0)
            {
                foreach (var kv in _videoKeyOverrides)
                {
                    if (!kv.Value.RespectTimeScale)
                    {
                        AssetGateway.SetVideoSpeedProtected(kv.Key, true);
                        _protectedVideoKeys.Add(kv.Key);
                    }
                }
                _subVideo = AssetGateway.AddVideoInterceptor(OnVideoIntercept);
                if (_hasDiceVariants || _hasForegroundVideos)
                {
                    GameEvents.BattleUpdate += OnBattleUpdateForDice;
                    GameEvents.BattleDice += OnBattleDiceForVariants;
                    GameEvents.BattleChoice += OnBattleChoiceForVariants;
                    _subscribedBattleDice = true;
                    GameEvents.StartAutoHook();
                }
            }

            if (_cardVideoOverrides.Count > 0)
            {
                _subCardRender = AssetGateway.AddCardRenderInterceptor(OnCardRendered);
                GameEvents.HandChanged += OnHandChanged;
                _subscribedHand = true;
                if (_hasSelfOnlyCards)
                {
                    GameEvents.EffectCardUsed += OnEffectCardUsed;
                    GameEvents.QuickCardUsed += OnQuickCardUsed;
                    _subscribedCardPlays = true;
                    GameEvents.StartAutoHook();
                }
                // 预热少量自定义动态卡面解码桥（首帧就绪后若无人使用会自动暂停，避免空转）
                var warmed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var b in _cardVideoOverrides.Values)
                {
                    if (warmed.Count >= 8) break;
                    if (!string.IsNullOrEmpty(b.UsmPath) && warmed.Add(b.UsmPath))
                        AssetGateway.PrewarmCustomUsm(b.UsmPath);
                }
            }

            _log.Info($"VideoApplier 就绪: {_videoKeyOverrides.Count} 项视频 Key, {_cardVideoOverrides.Count} 项动态卡面");
        }

        private bool OnVideoIntercept(VideoAssetContext ctx)
        {
            if (ctx == null || string.IsNullOrEmpty(ctx.Key)) return false;
            bool isSkill = ctx.Key.StartsWith("VSkill_", StringComparison.OrdinalIgnoreCase);
            bool isFight = !isSkill && ctx.Key.StartsWith("VFight_", StringComparison.OrdinalIgnoreCase);

            if (_videoKeyOverrides.TryGetValue(ctx.Key, out VideoKeyBinding binding))
            {
                VideoSelection selection;
                if (binding.Choices.HasDiceConditions)
                {
                    ReadCurrentBattleDice(isFight, out int attackerDice, out int defenderDice);
                    selection = binding.Choices.Pick(_rng, attackerDice, defenderDice);
                }
                else
                {
                    selection = binding.Choices.Pick(_rng);
                }

                float voiceVolume = selection.VolumeOverride > 0f ? selection.VolumeOverride : binding.VoiceVolume;

                // 仅 VFight_* 允许脱离原版 3D 背景 Quad 走 FairyGUI 顶层独立完整播放；
                // VSkill_* 的 SkillWindow 会 await 原播放器 OnVideoFinished 才关闭窗口，因此安全退化为原窗口 FullScreen。
                if (binding.Foreground && isFight && !string.IsNullOrEmpty(selection.VideoPath))
                {
                    SyncForegroundBattleState();

                    // 单次攻击防重入与防腰斩：当前已有顶层闪图排队/播放中或本轮攻击已播过时静默吞掉后续触发
                    if (!_fgGuard.TryAcceptTrigger(
                            ctx.Key,
                            binding.DedupePerAttack,
                            _foregroundOverlay.IsActive || _pendingForeground != null,
                            binding.OncePerAttack))
                    {
                        ctx.OverrideUsmPath = null;
                        ctx.Handled = true;
                        return true;
                    }

                    // 若攻方正处于 CompleteBeforeYield 阶段起手动作（如投骰拔刀）且尚未播完，延后到起手结束同帧再弹闪图与配套语音
                    if (binding.WaitForPhaseAnim && HasBlockingPhaseAnim != null && HasBlockingPhaseAnim())
                    {
                        try { _skillLayout.Reset(); } catch { }
                        _pendingForeground = new PendingForegroundPlay
                        {
                            VideoKey = ctx.Key,
                            UsmPath = selection.VideoPath,
                            VoicePath = selection.VoicePath,
                            VoiceVolume = voiceVolume,
                            Binding = binding,
                            QueuedUtcTicks = DateTime.UtcNow.Ticks,
                            AttackEpoch = _fgGuard.AttackEpoch
                        };
                        ctx.OverrideUsmPath = null;
                        ctx.Handled = true;
                        return true;
                    }

                    try { _skillLayout.Reset(); } catch { }
                    if (LaunchForegroundNow(ctx.Key, selection.VideoPath, selection.VoicePath, voiceVolume, binding))
                    {
                        ctx.OverrideUsmPath = null;
                        ctx.Handled = true;
                        return true;
                    }
                }

                PlayVoiceIfAny(ctx.Key, selection.VoicePath, voiceVolume);

                if (isSkill || isFight)
                {
                    try
                    {
                        _skillLayout.Begin(
                            _fullscreen.Contains(ctx.Key),
                            isFight,
                            ctx.CriPlayer,
                            lockSpeedToOne: !binding.RespectTimeScale,
                            maxFrameDrop: binding.MaxFrameDrop);
                    }
                    catch (Exception ex) { _log.Warn("Video fullscreen layout: " + ex.Message); }
                }

                ctx.OverrideUsmPath = selection.VideoPath;
                ctx.Handled = true;
                return true;
            }

            if (isSkill || isFight)
            {
                try { _skillLayout.Begin(_fullscreen.Contains(ctx.Key), isFight, ctx.CriPlayer); }
                catch (Exception ex) { _log.Warn("Video fullscreen layout: " + ex.Message); }
            }
            return false;
        }

        private static void OnBattleUpdateForDice(Battle battle) { }

        private void OnBattleDiceForVariants(long playerId, int point)
        {
            _fgGuard.BeginNewAttackEpoch();
        }

        private static void OnBattleChoiceForVariants(long playerId, int point, bool dodge, bool existFightBack) { }

        private void HandleForegroundVideoCompleted(string videoKey)
        {
            try { OnForegroundVideoEnded?.Invoke(videoKey); }
            catch { }
        }

        private bool LaunchForegroundNow(string videoKey, string usmPath, string voicePath, float voiceVolume, VideoKeyBinding binding)
        {
            bool ok = _foregroundOverlay.Play(
                videoKey,
                usmPath,
                binding.SortingOrder,
                binding.RespectBattleSpeed,
                binding.FadeInMs,
                binding.FadeOutMs,
                binding.FadeInScale,
                binding.FadeOutScale);
            if (ok)
                PlayVoiceIfAny(videoKey, voicePath, voiceVolume);
            return ok;
        }

        private void PlayVoiceIfAny(string videoKey, string voicePath, float volume)
        {
            if (string.IsNullOrEmpty(voicePath)) return;
            try
            {
                object clip = GetOrLoadVoiceClip(voicePath);
                if (clip != null) AudioService.PlayVoice(clip, volume);
            }
            catch (Exception ex) { _log.Warn($"随机语音播放失败 ({videoKey}): {ex.Message}"); }
        }

        private void SyncForegroundBattleState()
        {
            bool active = TryReadActiveBattleDirector(out long atkId, out long defId);
            bool changed = _fgGuard.SyncBattleState(active, atkId, defId);
            if (changed && !active)
                _pendingForeground = null;
        }

        private static bool TryReadActiveBattleDirector(out long attackerId, out long defenderId)
        {
            attackerId = 0;
            defenderId = 0;
            try
            {
                var sceneCtrl = Core.Scene.BattleSceneController.inst;
                if (!IsUnityObjectAlive(sceneCtrl)) return false;
                var director = sceneCtrl.directorManager;
                if (!IsUnityObjectAlive(director)) return false;
                var go = GetGameObjectSafe(director);
                if (!IsUnityObjectAlive(go) || !IsGameObjectActiveSafe(go)) return false;
                attackerId = director.attackerId;
                defenderId = director.defendeId;
                return true;
            }
            catch { return false; }
        }

        private static void ReadCurrentBattleDice(bool isFightVideo, out int attackerDice, out int defenderDice)
        {
            attackerDice = -1;
            defenderDice = -1;

            bool inActiveFight = false;
            BattleFightData fightData = null;
            try
            {
                if (Tools.SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var fight = Tools.SimpleSingletonProvider<GameLogicManager>.inst?.fight;
                    if (fight != null)
                    {
                        inActiveFight = fight.fightStatus;
                        fightData = fight.battleFightData;
                    }
                }
            }
            catch { }

            // 仅在战斗台激活期间（含 PK_SHow 播 VFight_*）读取本次战斗骰点，
            // 避免大厅预览或棋盘放技能时误用上一场战斗残留的骰点。
            if (!inActiveFight)
                return;

            attackerDice = GameEvents.AttackerPoint;
            defenderDice = GameEvents.DefenderPoint;

            if (fightData != null)
            {
                if (attackerDice < 0 && fightData.attackerInfo != null)
                {
                    int pt = fightData.attackerInfo.Point;
                    if (pt > 0 || fightData.isEnd) attackerDice = pt;
                }
                if (defenderDice < 0 && fightData.defenderInfo != null)
                {
                    int pt = fightData.defenderInfo.Point;
                    if (pt > 0 || fightData.isEnd) defenderDice = pt;
                }
            }
        }

        private object GetOrLoadVoiceClip(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (_voiceClipCache.TryGetValue(path, out object cached) && cached != null)
                return cached;
            object clip = AudioService.LoadAudioFile(path, AudioChannel.Voice);
            if (clip != null) _voiceClipCache[path] = clip;
            return clip;
        }

        private void OnCardRendered(CardRenderContext ctx)
        {
            if (ctx == null || ctx.UiComCard == null) return;
            var card = ctx.UiComCard as UICom_Card;
            if (card != null && _trackedCardSet.Add(card))
                _trackedCards.Add(card);
            if (TryFindCardBinding(ctx, out var binding))
            {
                if (binding.SelfOnly && (card == null || !IsSelfOwnedCard(card, out _)))
                {
                    AssetGateway.ClearCustomUsmFromCard(ctx.UiComCard);
                    return;
                }
                if (card != null && card.showFront != null && card.showFront.selectedIndex != 0 && IsInsideCardResult(card))
                    return;
                AssetGateway.ApplyCustomUsmToCard(ctx.UiComCard, binding.UsmPath, binding.FullCard, binding.TrackingKey);
            }
        }

        private void OnHandChanged(long pid, IReadOnlyList<CardInfo> cards)
        {
            // 手牌变动时立即刷新可见卡牌列表
            _nextDiscoverTicks = 0;
        }

        private void OnEffectCardUsed(long playerId, int cardId, int remain)
        {
            _selfCardOwnership.ObserveEffectCard(playerId, cardId);
            _nextDiscoverTicks = 0;
        }

        private void OnQuickCardUsed(long playerId, int cardId, int originalCardId)
        {
            _selfCardOwnership.ObserveQuickCard(playerId, cardId, originalCardId);
            _nextDiscoverTicks = 0;
        }

        public void OnSceneChanged()
        {
            try { _skillLayout.Reset(); } catch { }
            try { _foregroundOverlay.StopAndCleanup(); } catch { }
            _pendingForeground = null;
            _fgGuard.Reset();
            _selfCardOwnership.Reset();
            _trackedCards.Clear();
            _trackedCardSet.Clear();
            _nextDiscoverTicks = 0;
            _nextIdleCheckTicks = 0;
        }

        /// <summary>每帧轻量同步已发现卡牌；低频节流发现新卡牌与暂停空闲解码桥。</summary>
        public void StepFrame()
        {
            if (_hasForegroundVideos)
            {
                SyncForegroundBattleState();
                var pending = _pendingForeground;
                if (pending != null)
                {
                    if (pending.AttackEpoch != _fgGuard.AttackEpoch)
                    {
                        _pendingForeground = null;
                    }
                    else
                    {
                        bool blocked = HasBlockingPhaseAnim != null && HasBlockingPhaseAnim();
                        bool timedOut = (DateTime.UtcNow.Ticks - pending.QueuedUtcTicks) >= pending.Binding.MaxWaitTicks;
                        if (!blocked || timedOut)
                        {
                            _pendingForeground = null;
                            LaunchForegroundNow(pending.VideoKey, pending.UsmPath, pending.VoicePath, pending.VoiceVolume, pending.Binding);
                        }
                    }
                }
            }
            try { _foregroundOverlay.Update(); }
            catch (Exception ex)
            {
                _log.Warn("Foreground video: " + ex.Message);
                try { _foregroundOverlay.StopAndCleanup(); } catch { }
            }
            try { _skillLayout.Update(); }
            catch (Exception ex)
            {
                _log.Warn("Skill layout: " + ex.Message);
                try { _skillLayout.Reset(); } catch { }
            }
            if (_cardVideoOverrides.Count == 0) return;

            long nowTicks = DateTime.UtcNow.Ticks;
            if (nowTicks >= _nextDiscoverTicks)
            {
                _nextDiscoverTicks = nowTicks + TimeSpan.TicksPerMillisecond * 250;
                DiscoverVisibleCards();
            }

            bool checkIdle = nowTicks >= _nextIdleCheckTicks;
            if (checkIdle)
            {
                _nextIdleCheckTicks = nowTicks + TimeSpan.TicksPerMillisecond * 500;
                _activeUsmPathsScratch.Clear();
            }

            if (_trackedCards.Count > 0)
            {
                try
                {
                    SyncTrackedCards(checkIdle ? _activeUsmPathsScratch : null);
                }
                catch { }
            }

            if (checkIdle)
            {
                AssetGateway.PauseIdleCustomUsmBridges(_activeUsmPathsScratch, idleMs: 1500);
            }
        }

        /// <summary>立即执行一次舞台卡牌扫描并同步（供切场/外部触发使用）。</summary>
        public void ScanVisibleCards()
        {
            if (_cardVideoOverrides.Count == 0) return;
            _nextDiscoverTicks = DateTime.UtcNow.Ticks + TimeSpan.TicksPerMillisecond * 250;
            DiscoverVisibleCards();
            try
            {
                SyncTrackedCards(null);
            }
            catch { }
        }

        private void DiscoverVisibleCards()
        {
            try
            {
                var root = FairyGUI.GRoot.inst;
                if (root == null) return;
                _trackedCards.Clear();
                _trackedCardSet.Clear();
                VisitCards(root, 0);
            }
            catch { }
        }

        private void VisitCards(FairyGUI.GObject node, int depth)
        {
            if (node == null || node.isDisposed || !node.visible || depth > 24) return;
            if (node is UICom_Card card)
            {
                if (_trackedCardSet.Add(card))
                    _trackedCards.Add(card);
                return;
            }
            if (node is FairyGUI.GComponent comp)
            {
                int count = comp.numChildren;
                for (int i = 0; i < count; i++) VisitCards(comp.GetChildAt(i), depth + 1);
            }
        }

        private void SyncTrackedCards(HashSet<string> activePathsOut)
        {
            for (int i = _trackedCards.Count - 1; i >= 0; i--)
            {
                var card = _trackedCards[i];
                if (card == null || card.isDisposed || !card.visible || !card.onStage)
                {
                    _trackedCards.RemoveAt(i);
                    if (card != null) _trackedCardSet.Remove(card);
                    continue;
                }

                string key = card.frontState?.selectedIndex == 2 ? card.loader_FullCard?.url : card.loader_FrontCard?.url;
                if (string.IsNullOrEmpty(key)) key = card.loader_FrontCard?.url ?? card.loader_FullCard?.url;

                if (!string.IsNullOrEmpty(key) && _cardVideoOverrides.TryGetValue(key, out var binding))
                {
                    bool isCardResult = false;
                    if (!binding.SelfOnly || IsSelfOwnedCard(card, out isCardResult))
                    {
                        activePathsOut?.Add(binding.UsmPath);
                        // 屏幕正中打牌展示卡在入场翻转前为背面（showFront=1），待翻到正面瞬间零延迟切入已预热视频
                        if (isCardResult && card.showFront != null && card.showFront.selectedIndex != 0)
                            continue;
                        AssetGateway.ApplyCustomUsmToCard(card, binding.UsmPath, binding.FullCard, binding.TrackingKey);
                        continue;
                    }
                }
                AssetGateway.ClearCustomUsmFromCard(card);
            }
        }

        private bool IsSelfOwnedCard(UICom_Card card, out bool isCardResult)
        {
            isCardResult = false;
            if (card == null || card.isDisposed) return false;
            FairyGUI.GObject cursor = card.parent;
            for (int depth = 0; depth < 6 && cursor != null; depth++)
            {
                if (cursor is UIHandCard_Button_Card
                    || cursor is UICardWin_Com_UseCard
                    || cursor is UICard_Com_ChooseCard
                    || cursor is UILoseCard_Button_Large)
                {
                    return true;
                }

                if (cursor is UICardWin_Com_CardResult cardResult)
                {
                    isCardResult = true;
                    bool isShow = ReferenceEquals(card, cardResult.com_ShowCard);
                    bool isReverse = !isShow && ReferenceEquals(card, cardResult.com_reverseCard);
                    if (!isShow && !isReverse) return false;

                    ReadSelfIdentity(out long selfId, out int selfSlot);
                    bool hasTargetRelation = cardResult.targetState != null && cardResult.targetState.selectedIndex == 1;
                    int displayedSlot = cardResult.com_Self?.playerOrder?.selectedIndex ?? -1;
                    return _selfCardOwnership.IsCardResultOwnedBySelf(
                        isReverse,
                        selfId,
                        hasTargetRelation,
                        selfSlot,
                        displayedSlot);
                }

                if (cursor is UIFight_Com_Value_Card valueCard)
                {
                    return IsSelfFightValueCard(valueCard);
                }

                cursor = cursor.parent;
            }
            return false;
        }

        private static bool IsInsideCardResult(UICom_Card card)
        {
            if (card == null || card.isDisposed) return false;
            FairyGUI.GObject cursor = card.parent;
            for (int depth = 0; depth < 4 && cursor != null; depth++)
            {
                if (cursor is UICardWin_Com_CardResult) return true;
                cursor = cursor.parent;
            }
            return false;
        }

        private static bool IsSelfFightValueCard(UIFight_Com_Value_Card valueCard)
        {
            if (valueCard == null || valueCard.isDisposed) return false;
            FairyGUI.GObject listCandidate = valueCard.parent;
            FairyGUI.GObject cursor = listCandidate;
            for (int depth = 0; depth < 6 && cursor != null; depth++)
            {
                if (cursor is UIFight_Com_Value fightValue)
                {
                    bool isAtk = IsSameOrDescendant(valueCard, fightValue.list_atk);
                    bool isDef = !isAtk && IsSameOrDescendant(valueCard, fightValue.list_def);
                    if (!isAtk && !isDef) return false;

                    ReadSelfIdentity(out long selfId, out _);
                    ReadFightCampIds(out long attackerId, out long defenderId);
                    return SelfCardOwnershipTracker.IsFightValueCardOwnedBySelf(isAtk, selfId, attackerId, defenderId);
                }
                cursor = cursor.parent;
            }
            return false;
        }

        private static bool IsSameOrDescendant(FairyGUI.GObject node, FairyGUI.GObject ancestor)
        {
            if (node == null || ancestor == null) return false;
            FairyGUI.GObject cur = node;
            for (int d = 0; d < 6 && cur != null; d++)
            {
                if (ReferenceEquals(cur, ancestor)) return true;
                cur = cur.parent;
            }
            return false;
        }

        private static void ReadSelfIdentity(out long selfId, out int selfSlot)
        {
            selfId = 0;
            selfSlot = -1;
            try
            {
                if (!Tools.SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = Tools.SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null) return;
                if (gm.account != null)
                    selfId = gm.account.GetPlayerID();
                var selfData = gm.battle?.GetSelfPlayerData();
                if (selfData?.player != null)
                {
                    if (selfId == 0) selfId = selfData.player.Id;
                    selfSlot = selfData.player.Slot;
                }
            }
            catch { }
        }

        private static void ReadFightCampIds(out long attackerId, out long defenderId)
        {
            attackerId = 0;
            defenderId = 0;
            try
            {
                var director = Core.Scene.BattleSceneController.inst?.directorManager;
                if (director != null)
                {
                    attackerId = director.attackerId;
                    defenderId = director.defendeId;
                }
                if ((attackerId == 0 || defenderId == 0) && Tools.SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    var fightData = Tools.SimpleSingletonProvider<GameLogicManager>.inst?.fight?.battleFightData;
                    if (fightData != null)
                    {
                        if (attackerId == 0 && fightData.attackerInfo != null) attackerId = fightData.attackerInfo.PlayerId;
                        if (defenderId == 0 && fightData.defenderInfo != null) defenderId = fightData.defenderInfo.PlayerId;
                    }
                }
            }
            catch { }
        }

        private bool TryFindCardBinding(CardRenderContext ctx, out CardVideoBinding binding)
        {
            binding = null;
            if (!string.IsNullOrEmpty(ctx.CardKey) && _cardVideoOverrides.TryGetValue(ctx.CardKey, out binding))
                return true;
            if (ctx.CardId > 0 && _cardVideoOverrides.TryGetValue(ctx.CardId.ToString(CultureInfo.InvariantCulture), out binding))
                return true;
            return false;
        }

        public void Dispose()
        {
            _fullscreen.Clear();
            for (int i = 0; i < _protectedVideoKeys.Count; i++)
                AssetGateway.SetVideoSpeedProtected(_protectedVideoKeys[i], false);
            _protectedVideoKeys.Clear();
            _pendingForeground = null;
            _fgGuard.Reset();
            try { _skillLayout.Reset(); } catch { }
            try { _foregroundOverlay.StopAndCleanup(); } catch { }
            _selfCardOwnership.Reset();
            _subVideo?.Dispose();
            _subVideo = null;
            _subCardRender?.Dispose();
            _subCardRender = null;
            if (_subscribedHand)
            {
                GameEvents.HandChanged -= OnHandChanged;
                _subscribedHand = false;
            }
            if (_subscribedCardPlays)
            {
                GameEvents.EffectCardUsed -= OnEffectCardUsed;
                GameEvents.QuickCardUsed -= OnQuickCardUsed;
                _subscribedCardPlays = false;
            }
            if (_subscribedBattleDice)
            {
                GameEvents.BattleUpdate -= OnBattleUpdateForDice;
                GameEvents.BattleDice -= OnBattleDiceForVariants;
                GameEvents.BattleChoice -= OnBattleChoiceForVariants;
                _subscribedBattleDice = false;
            }
            _hasDiceVariants = false;
            _hasForegroundVideos = false;
            _hasSelfOnlyCards = false;
            for (int i = 0; i < _trackedCards.Count; i++)
            {
                try
                {
                    var c = _trackedCards[i];
                    if (c != null && !c.isDisposed) AssetGateway.ClearCustomUsmFromCard(c);
                }
                catch { }
            }
            _trackedCards.Clear();
            _trackedCardSet.Clear();
            _activeUsmPathsScratch.Clear();
            _videoKeyOverrides.Clear();
            _voiceClipCache.Clear();
            _cardVideoOverrides.Clear();
            AssetGateway.ReleaseAllCustomUsmBridges();
        }

        private static bool IsUnityObjectAlive(UnityEngine.Object obj)
        {
            if (ReferenceEquals(obj, null)) return false;
            try { return IsUnityObjectAliveRaw(obj); }
            catch { return false; }
        }

        private static GameObject GetGameObjectSafe(Component c)
        {
            try { return GetGameObjectRaw(c); }
            catch { return null; }
        }

        private static bool IsGameObjectActiveSafe(GameObject go)
        {
            try { return IsGameObjectActiveRaw(go); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsUnityObjectAliveRaw(UnityEngine.Object obj) => obj != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static GameObject GetGameObjectRaw(Component c) => c.gameObject;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsGameObjectActiveRaw(GameObject go) => go.activeInHierarchy;
    }
}
