using System;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;

namespace CombatOddsMod
{
    /// <summary>
    /// 左上角玩家星币条正下方左侧的「剩余手牌」切角战术微标（左刃随玩家槽位色，空手牌切换暖珊瑚警示色），
    /// 与右侧技能 CD 充能微标保持 6px 透空呼吸缝；当 CD 隐藏或回放时独立停靠在头像右缘下方。
    /// </summary>
    internal sealed class HandCountOverlay
    {
        private const float TickInterval = 0.1f;

        private sealed class SlotView
        {
            public UI.UICom_PlayerInfo Info;
            public PlayerTacticalChip Chip;
            public long PlayerId;
            public int SlotIndex = -1;
            public int Shown = int.MinValue;
            public float RightX;
            public float TopY;
        }

        private readonly SlotView[] _slots = new SlotView[4];
        private UI.UIBattleInfoPanel _panel;
        private bool _enabled = true;
        private int _position = PlayerSideHudStyle.DefaultChipsPosition;
        private bool _started;
        private bool _warned;
        private bool _logDetail;

        // 仅在无法直接创建原生 Com_Icon_Card 组件时作为纹理回退
        private GObject _fallbackIconSource;
        private NTexture _fallbackIconTexture;
        private bool _fallbackIconResolved;

        internal HandCountOverlay()
        {
        }

        /// <summary>某槽位当前手牌微标的右边缘 X 与顶边 Y（供右侧 CD 充能微标紧挨齐平排布）；未显示时返回 false。</summary>
        internal bool TryGetVisibleAnchor(int index, out float rightX, out float topY)
        {
            rightX = 0f;
            topY = 0f;
            if (index < 0 || index >= _slots.Length) return false;
            var view = _slots[index];
            if (view == null || view.Chip == null || view.Chip.IsDisposed || !view.Chip.Host.visible || view.RightX <= 0f)
                return false;
            rightX = view.RightX;
            topY = view.TopY;
            return true;
        }

        /// <summary>某槽位当前手牌微标的右边缘 X（供右侧 CD 充能微标紧挨排布）；未显示时返回 0。</summary>
        internal bool TryGetVisibleRightX(int index, out float rightX)
        {
            return TryGetVisibleAnchor(index, out rightX, out _);
        }

        public void Start()
        {
            if (_started) return;
            Timers.inst.Add(TickInterval, 0, Refresh);
            _started = true;
        }

        /// <summary>开关只改标记: 配置热重载可能来自后台线程, 真正的隐藏发生在主线程刷新里。</summary>
        public void SetEnabled(bool enabled) { _enabled = enabled; }

        /// <summary>设置显示行位置（1=上方外层，2=上方贴昵称，3=下方贴星币，4=下方外层）。</summary>
        public void SetPosition(int position)
        {
            _position = PlayerSideHudStyle.NormalizePosition(position, PlayerSideHudStyle.DefaultChipsPosition);
        }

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
                if (view != null)
                {
                    view.RightX = 0f;
                    if (view.Chip != null && !view.Chip.IsDisposed)
                    {
                        view.Chip.SetVisible(false);
                    }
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
            int slotIndex = player.player.Slot;
            var view = _slots[index];
            if (view == null || view.Chip == null || view.Chip.IsDisposed ||
                !ReferenceEquals(view.Info, info) || view.Chip.Host.parent != info)
            {
                DisposeSlot(index);
                view = CreateSlot(index, info, player.player.Id);
                if (view == null) return;
            }

            bool samePlayer = view.PlayerId == player.player.Id;
            int prevShown = samePlayer ? view.Shown : int.MinValue;
            bool changed = prevShown != count || view.SlotIndex != slotIndex;

            string text = HandCountRules.Format(count);
            var palette = PlayerSideHudStyle.GetHandChipPalette(count, slotIndex);
            PlayerTacticalChip.MeasureRowAnchor(info, _position, out float startX, out float topY);
            var layout = PlayerSideHudStyle.ComputeHandChipLayout(startX, topY, text);

            view.PlayerId = player.player.Id;
            view.SlotIndex = slotIndex;
            view.Shown = count;
            view.Chip.ApplyContent(palette, layout, text);

            if (changed && _logDetail)
            {
                SdkLog.Info("CombatOdds", "[手牌] slot=" + index + " player=" + player.player.Id
                    + " 剩余=" + count);
            }

            bool show = hudVisible && slot.visible && info.visible;
            view.Chip.SetVisible(show, pulseOnReveal: true);
            view.RightX = show ? layout.Right : 0f;
            view.TopY = topY;

            if (show && changed && prevShown != int.MinValue)
            {
                view.Chip.PlayPulse(1.09f, 0.18f);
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

                var chip = PlayerTacticalChip.Create(PlayerTacticalChip.HandChipNodeName, info, cardIcon, fallbackTex,
                    baseFontSize: 18, showProgressBar: false);
                if (chip == null) return null;

                var view = new SlotView
                {
                    Info = info,
                    Chip = chip,
                    PlayerId = playerId,
                    SlotIndex = -1,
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
            if (view != null)
            {
                view.RightX = 0f;
                if (view.Chip != null && !view.Chip.IsDisposed) view.Chip.SetVisible(false);
            }
        }

        private void DisposeSlot(int index)
        {
            var view = _slots[index];
            _slots[index] = null;
            if (view != null && view.Chip != null) view.Chip.Dispose();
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
