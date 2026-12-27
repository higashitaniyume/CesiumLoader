using System;
using System.Collections.Generic;
using System.Globalization;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using GameLogic;
using party.model;
using UI;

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
        }

        private sealed class CardVideoBinding
        {
            public string UsmPath;
            public bool FullCard;
            public bool SelfOnly;
            public string TrackingKey;
        }

        private readonly SkillVideoLayout _skillLayout = new SkillVideoLayout();
        private readonly HashSet<string> _fullscreen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Random _rng = new Random();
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
        private bool _subscribedBattleDice;
        private bool _hasDiceVariants;
        private long _nextDiscoverTicks;
        private long _nextIdleCheckTicks;

        public VideoApplier(ModLogger log)
        {
            _log = log;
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
                    float voiceVolume = p.Entry != null && p.Entry.Volume > 0f ? p.Entry.Volume : 1.0f;
                    _videoKeyOverrides[key] = new VideoKeyBinding { Choices = choices, VoiceVolume = voiceVolume };
                    if (choices.HasDiceConditions) _hasDiceVariants = true;
                    if (p.Entry != null && p.Entry.FullScreen) _fullscreen.Add(key);
                    else _fullscreen.Remove(key);
                }
                else if (enableUsmCardVideos &&
                         (p.Target.StartsWith("CardVideo:", StringComparison.OrdinalIgnoreCase) ||
                          p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase)))
                {
                    bool full = p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase) || p.Entry.FullCard;
                    bool selfOnly = cardVideoSelfOnly || (p.Entry != null && p.Entry.SelfOnly);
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
                _subVideo = AssetGateway.AddVideoInterceptor(OnVideoIntercept);
                if (_hasDiceVariants)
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
            if (isSkill || isFight)
            {
                try { _skillLayout.Begin(_fullscreen.Contains(ctx.Key), isFight, ctx.CriPlayer); }
                catch (Exception ex) { _log.Warn("Video fullscreen layout: " + ex.Message); }
            }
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
                ctx.OverrideUsmPath = selection.VideoPath;
                if (selection.VoicePath != null)
                {
                    try
                    {
                        object clip = GetOrLoadVoiceClip(selection.VoicePath);
                        float volume = selection.VolumeOverride > 0f ? selection.VolumeOverride : binding.VoiceVolume;
                        if (clip != null) AudioService.PlayVoice(clip, volume);
                    }
                    catch (Exception ex) { _log.Warn($"随机语音播放失败 ({ctx.Key}): {ex.Message}"); }
                }
                ctx.Handled = true;
                return true;
            }
            return false;
        }

        private static void OnBattleUpdateForDice(Battle battle) { }
        private static void OnBattleDiceForVariants(long playerId, int point) { }
        private static void OnBattleChoiceForVariants(long playerId, int point, bool dodge, bool existFightBack) { }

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
                if (binding.SelfOnly && (card == null || !IsSelfHandCard(card)))
                {
                    AssetGateway.ClearCustomUsmFromCard(ctx.UiComCard);
                    return;
                }
                AssetGateway.ApplyCustomUsmToCard(ctx.UiComCard, binding.UsmPath, binding.FullCard, binding.TrackingKey);
            }
        }

        private void OnHandChanged(long pid, IReadOnlyList<CardInfo> cards)
        {
            // 手牌变动时立即刷新可见卡牌列表
            _nextDiscoverTicks = 0;
        }

        public void OnSceneChanged()
        {
            try { _skillLayout.Reset(); } catch { }
            _trackedCards.Clear();
            _trackedCardSet.Clear();
            _nextDiscoverTicks = 0;
            _nextIdleCheckTicks = 0;
        }

        /// <summary>每帧轻量同步已发现卡牌；低频节流发现新卡牌与暂停空闲解码桥。</summary>
        public void StepFrame()
        {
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

                if (!string.IsNullOrEmpty(key) && _cardVideoOverrides.TryGetValue(key, out var binding)
                    && (!binding.SelfOnly || IsSelfHandCard(card)))
                {
                    activePathsOut?.Add(binding.UsmPath);
                    AssetGateway.ApplyCustomUsmToCard(card, binding.UsmPath, binding.FullCard, binding.TrackingKey);
                }
                else
                {
                    AssetGateway.ClearCustomUsmFromCard(card);
                }
            }
        }

        private static bool IsSelfHandCard(UICom_Card card)
        {
            if (card == null || card.isDisposed) return false;
            FairyGUI.GObject cursor = card.parent;
            for (int depth = 0; depth < 4 && cursor != null; depth++)
            {
                if (cursor is UIHandCard_Button_Card) return true;
                cursor = cursor.parent;
            }
            return false;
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
            try { _skillLayout.Reset(); } catch { }
            _subVideo?.Dispose();
            _subVideo = null;
            _subCardRender?.Dispose();
            _subCardRender = null;
            if (_subscribedHand)
            {
                GameEvents.HandChanged -= OnHandChanged;
                _subscribedHand = false;
            }
            if (_subscribedBattleDice)
            {
                GameEvents.BattleUpdate -= OnBattleUpdateForDice;
                GameEvents.BattleDice -= OnBattleDiceForVariants;
                GameEvents.BattleChoice -= OnBattleChoiceForVariants;
                _subscribedBattleDice = false;
            }
            _hasDiceVariants = false;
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
    }
}
