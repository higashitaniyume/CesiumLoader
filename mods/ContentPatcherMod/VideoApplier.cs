using System;
using System.Collections.Generic;
using System.Globalization;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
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
    /// </summary>
    internal sealed class VideoApplier : IDisposable
    {
        private sealed class CardVideoBinding
        {
            public string UsmPath;
            public bool FullCard;
            public string TrackingKey;
        }

        private readonly Dictionary<string, string> _videoKeyOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CardVideoBinding> _cardVideoOverrides = new Dictionary<string, CardVideoBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly ModLogger _log;

        private IDisposable _subVideo;
        private IDisposable _subCardRender;
        private bool _subscribedHand;

        public VideoApplier(ModLogger log)
        {
            _log = log;
        }

        public void Install(IList<PlannedPatch> plan, bool enableUsmCardVideos)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(p.Target) || string.IsNullOrEmpty(p.FromFile)) continue;

                if (p.Target.StartsWith("Video:", StringComparison.OrdinalIgnoreCase))
                {
                    string key = p.Target.Substring("Video:".Length).Trim();
                    string physical = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                    if (!string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(physical))
                        _videoKeyOverrides[key] = physical;
                }
                else if (enableUsmCardVideos &&
                         (p.Target.StartsWith("CardVideo:", StringComparison.OrdinalIgnoreCase) ||
                          p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase)))
                {
                    bool full = p.Target.StartsWith("CardVideoFull:", StringComparison.OrdinalIgnoreCase) || p.Entry.FullCard;
                    string rawId = p.Target.Substring(p.Target.IndexOf(':') + 1).Trim();
                    string physical = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                    if (string.IsNullOrEmpty(rawId) || string.IsNullOrEmpty(physical)) continue;

                    string assetKey = rawId.StartsWith("UT_", StringComparison.OrdinalIgnoreCase) ? rawId : "UT_HandCard_" + rawId;
                    var binding = new CardVideoBinding
                    {
                        UsmPath = physical,
                        FullCard = full,
                        TrackingKey = "CP_USM:" + p.Pack.Manifest.Id + ":" + assetKey
                    };
                    _cardVideoOverrides[assetKey] = binding;
                    _cardVideoOverrides[rawId] = binding;
                    // 同时保护对应的原生视频 Key（若该 ID 本来有动态版）
                    _videoKeyOverrides[assetKey] = physical;
                }
            }

            if (_videoKeyOverrides.Count == 0 && _cardVideoOverrides.Count == 0) return;

            if (_videoKeyOverrides.Count > 0)
                _subVideo = AssetGateway.AddVideoInterceptor(OnVideoIntercept);

            if (_cardVideoOverrides.Count > 0)
            {
                _subCardRender = AssetGateway.AddCardRenderInterceptor(OnCardRendered);
                GameEvents.HandChanged += OnHandChanged;
                _subscribedHand = true;
                // 预热少量自定义动态卡面解码桥（最多预热前 8 个，避免初次抽卡/翻图鉴时出现首帧等待）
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
            if (_videoKeyOverrides.TryGetValue(ctx.Key, out string usmPath))
            {
                ctx.OverrideUsmPath = usmPath;
                ctx.Handled = true;
                return true;
            }
            return false;
        }

        private void OnCardRendered(CardRenderContext ctx)
        {
            if (ctx == null || ctx.UiComCard == null) return;
            if (TryFindCardBinding(ctx, out var binding))
                AssetGateway.ApplyCustomUsmToCard(ctx.UiComCard, binding.UsmPath, binding.FullCard, binding.TrackingKey);
        }

        private void OnHandChanged(long pid, IReadOnlyList<CardInfo> cards)
        {
            ScanVisibleCards();
        }

        /// <summary>供 Windows 端周期扫描界面上的卡牌并挂接 .usm 视频播放。</summary>
        public void ScanVisibleCards()
        {
            if (_cardVideoOverrides.Count == 0) return;
            try
            {
                var root = FairyGUI.GRoot.inst;
                if (root == null) return;
                VisitCards(root, 0);
            }
            catch { }
        }

        private void VisitCards(FairyGUI.GObject node, int depth)
        {
            if (node == null || node.isDisposed || !node.visible || depth > 24) return;
            if (node is UICom_Card card)
            {
                string key = card.frontState?.selectedIndex == 2 ? card.loader_FullCard?.url : card.loader_FrontCard?.url;
                if (string.IsNullOrEmpty(key)) key = card.loader_FrontCard?.url ?? card.loader_FullCard?.url;
                if (!string.IsNullOrEmpty(key) && _cardVideoOverrides.TryGetValue(key, out var binding))
                {
                    AssetGateway.ApplyCustomUsmToCard(card, binding.UsmPath, binding.FullCard, binding.TrackingKey);
                }
                else
                {
                    AssetGateway.ClearCustomUsmFromCard(card);
                }
            }
            if (node is FairyGUI.GComponent comp)
            {
                int count = comp.numChildren;
                for (int i = 0; i < count; i++) VisitCards(comp.GetChildAt(i), depth + 1);
            }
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
            _subVideo?.Dispose();
            _subVideo = null;
            _subCardRender?.Dispose();
            _subCardRender = null;
            if (_subscribedHand)
            {
                GameEvents.HandChanged -= OnHandChanged;
                _subscribedHand = false;
            }
            _videoKeyOverrides.Clear();
            _cardVideoOverrides.Clear();
            AssetGateway.ReleaseAllCustomUsmBridges();
        }
    }
}
