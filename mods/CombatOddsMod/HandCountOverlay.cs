using System;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;

namespace CombatOddsMod
{
    /// <summary>
    /// 左上角玩家头像卡片右侧的「剩余手牌」原生胶囊（复用游戏原生灰底/黑边/Com_Icon_Card 图标与 SHOWG_TMP 字体），
    /// 紧排在技能 CD 胶囊右侧形成横向并排栏；当未开启 CD 显示或处于观战/回放模式时自动左对齐贴靠头像边缘。
    /// </summary>
    internal sealed class HandCountOverlay
    {
        private const float TickInterval = 0.1f;

        private sealed class SlotView
        {
            public UI.UICom_PlayerInfo Info;
            public PlayerSidePill Pill;
            public long PlayerId;
            public int Shown = int.MinValue;
        }

        private readonly SlotView[] _slots = new SlotView[4];
        private readonly SkillCooldownOverlay _cd;
        private UI.UIBattleInfoPanel _panel;
        private bool _enabled = true;
        private bool _started;
        private bool _warned;
        private bool _logDetail;

        // 仅在无法直接创建原生 Com_Icon_Card 组件时作为纹理回退
        private GObject _fallbackIconSource;
        private NTexture _fallbackIconTexture;
        private bool _fallbackIconResolved;

        internal HandCountOverlay(SkillCooldownOverlay cd)
        {
            _cd = cd;
        }

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        /// <summary>开关只改标记: 配置热重载可能来自后台线程, 真正的隐藏发生在主线程刷新里。</summary>
        public void SetEnabled(bool enabled) { _enabled = enabled; }

        /// <summary>把每次数量变化写进加载器日志(排查显示问题用)。</summary>
        public void SetLogDetail(bool enabled) { _logDetail = enabled; }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            Reset();
        }

        private void Reset()
        {
            for (int i = 0; i < _slots.Length; i++) DisposeSlot(i);
            _panel = null;
            if (_fallbackIconSource != null)
            {
                try { _fallbackIconSource.Dispose(); } catch { }
                _fallbackIconSource = null;
            }
            _fallbackIconTexture = null;
            _fallbackIconResolved = false;
        }

        private void HideAll()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                var view = _slots[i];
                if (view != null && view.Pill != null && !view.Pill.IsDisposed)
                {
                    view.Pill.SetVisible(false);
                }
            }
        }

        private void Refresh(object unused)
        {
            try
            {
                if (!_enabled) { HideAll(); return; }
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || gm.battle == null)
                {
                    Reset();
                    return;
                }
                if (_panel == null || _panel.isDisposed || _panel.parent == null)
                {
                    SharedPanelLocator.Invalidate();
                    _panel = SharedPanelLocator.Get();
                }
                if (_panel == null) return;

                var container = _panel.com_BattlePlayer != null ? _panel.com_BattlePlayer.com_Container : null;
                if (container == null) return;

                bool hudVisible = _panel.visible && _panel.scaleX != 0f && _panel.scaleY != 0f
                    && _panel.com_BattlePlayer.visible
                    && _panel.com_BattlePlayer.scaleX != 0f && _panel.com_BattlePlayer.scaleY != 0f
                    && container.scaleX != 0f && container.scaleY != 0f;

                var slots = new[] { container.com_Player_1, container.com_Player_2,
                    container.com_Player_3, container.com_Player_4 };
                for (int i = 0; i < slots.Length; i++)
                {
                    try { RefreshSlot(i, slots[i], hudVisible); }
                    catch (Exception e)
                    {
                        HideSlot(i);
                        WarnOnce(e);
                    }
                }
            }
            catch (Exception e) { HideAll(); WarnOnce(e); }
        }

        private void RefreshSlot(int index, UI.UIBattleInfo_Button_PlayerInfo slot, bool hudVisible)
        {
            var player = slot != null ? slot.PlayerData : null;
            var info = slot != null ? slot.com_player as UI.UICom_PlayerInfo : null;
            if (player == null || player.player == null || player.player.Id == 0 || player.cardContainer == null ||
                info == null || info.isDisposed)
            {
                HideSlot(index);
                return;
            }

            int count = ReadCount(player);
            var view = _slots[index];
            if (view == null || view.Pill == null || view.Pill.IsDisposed ||
                !ReferenceEquals(view.Info, info) || view.Pill.Host.parent != info)
            {
                DisposeSlot(index);
                view = CreateSlot(index, info, player.player.Id);
                if (view == null) return;
            }

            bool samePlayer = view.PlayerId == player.player.Id;
            int prevShown = samePlayer ? view.Shown : int.MinValue;
            bool changed = prevShown != count;

            string text = HandCountRules.Format(count);
            var palette = PlayerSideHudStyle.GetHandCountPalette(count);

            if (changed)
            {
                view.PlayerId = player.player.Id;
                view.Shown = count;
                view.Pill.ApplyStyle(palette, text);
                if (_logDetail)
                {
                    SdkLog.Info("CombatOdds", "[手牌] slot=" + index + " player=" + player.player.Id
                        + " 剩余=" + count);
                }
            }

            PlayerSidePill.MeasureHeaderRowAnchor(info, out float startX, out float topY);
            float cdRightX = 0f;
            bool hasVisibleCd = _cd != null && _cd.TryGetVisibleRightX(index, out cdRightX);
            var layout = PlayerSideHudStyle.ComputeHandLayout(startX, topY, hasVisibleCd, cdRightX, text);
            view.Pill.ApplyLayout(layout, palette);

            bool show = hudVisible && slot.visible && info.visible;
            view.Pill.SetVisible(show, pulseOnReveal: true);

            if (show && changed && prevShown != int.MinValue)
            {
                view.Pill.PlayPulse(1.09f, 0.18f);
            }
        }

        private static int ReadCount(BattlePlayerData player)
        {
            int server = 0;
            try { server = player.cardContainer.CardCount; } catch { }
            bool isSelf = false;
            try { isSelf = SimpleSingletonProvider<GameLogicManager>.inst.account.IsSelf(player.player.Id); } catch { }
            int selfHand = -1;
            if (isSelf)
            {
                try
                {
                    var hand = player.cardContainer._HandCards;
                    if (hand != null) selfHand = hand.Count;
                }
                catch { }
            }
            return HandCountRules.Resolve(server, selfHand, isSelf);
        }

        private SlotView CreateSlot(int index, UI.UICom_PlayerInfo info, long playerId)
        {
            try
            {
                // 优先直接实例化与玩家信息弹窗同源的原生卡牌图标 Com_Icon_Card
                GObject cardIcon = PlayerSidePill.TryCreateObject(PlayerSidePill.NativeCardUrl);
                NTexture fallbackTex = null;
                if (cardIcon == null)
                {
                    ResolveFallbackIconTexture();
                    fallbackTex = _fallbackIconTexture;
                }

                var pill = PlayerSidePill.Create("cesium-hand-count", info, cardIcon, fallbackTex, baseFontSize: 30);
                if (pill == null) return null;

                var view = new SlotView
                {
                    Info = info,
                    Pill = pill,
                    PlayerId = playerId,
                    Shown = int.MinValue
                };
                _slots[index] = view;
                return view;
            }
            catch (Exception e)
            {
                WarnOnce(e);
                return null;
            }
        }

        private void HideSlot(int index)
        {
            var view = _slots[index];
            if (view != null && view.Pill != null && !view.Pill.IsDisposed) view.Pill.SetVisible(false);
        }

        private void DisposeSlot(int index)
        {
            var view = _slots[index];
            _slots[index] = null;
            if (view != null && view.Pill != null) view.Pill.Dispose();
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "手牌计数显示失败: " + e.Message);
        }

        // ---------- 图标回退 ----------

        private void ResolveFallbackIconTexture()
        {
            if (_fallbackIconResolved) return;
            _fallbackIconResolved = true;
            try
            {
                string url = ReadHandStateIconUrl();
                if (!string.IsNullOrEmpty(url)) _fallbackIconTexture = TextureFromUrl(url);
            }
            catch { }
            if (_fallbackIconTexture == null)
            {
                try { _fallbackIconTexture = TextureFromPackage("Common", "Com_Icon_Card"); } catch { }
            }
            if (_fallbackIconTexture == null)
            {
                SdkLog.Warn("CombatOdds", "[手牌] 取不到游戏卡牌图标, 只显示数字");
            }
        }

        private static string ReadHandStateIconUrl()
        {
            try
            {
                var battle = SimpleSingletonProvider<GameLogicManager>.inst?.battle;
                var panel = battle != null && battle.handCard != null ? battle.handCard.UIObject : null;
                var text = panel != null ? panel.txt_CardState : null;
                if (text != null && !text.isDisposed)
                {
                    return HandCountRules.ExtractIconUrl(text.text);
                }
            }
            catch { }
            return null;
        }

        private NTexture TextureFromUrl(string url)
        {
            try
            {
                var obj = UIPackage.CreateObjectFromURL(url);
                if (obj == null) return null;
                var texture = FindTexture(obj, 0);
                if (texture == null) { obj.Dispose(); return null; }
                _fallbackIconSource = obj;
                return texture;
            }
            catch { return null; }
        }

        private NTexture TextureFromPackage(string package, string item)
        {
            try
            {
                var obj = UIPackage.CreateObject(package, item);
                if (obj == null) return null;
                var texture = FindTexture(obj, 0);
                if (texture == null) { obj.Dispose(); return null; }
                _fallbackIconSource = obj;
                return texture;
            }
            catch { return null; }
        }

        private static NTexture FindTexture(GObject obj, int depth)
        {
            if (obj == null || depth > 4) return null;
            if (obj is GImage image) return image.texture;
            if (obj is GLoader loader && loader.texture != null) return loader.texture;
            if (obj is GComponent component)
            {
                for (int i = 0; i < component.numChildren; i++)
                {
                    var found = FindTexture(component.GetChildAt(i), depth + 1);
                    if (found != null) return found;
                }
            }
            return null;
        }
    }
}
