using System;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;

namespace CombatOddsMod
{
    /// <summary>
    /// 左上角玩家星币条正下方右侧的「主动技能冷却」切角充能微标（复用原生时钟图标与 SHOWG_TMP 字体）：
    /// 按「技能已就绪（绿）」「剩 1 回合（琥珀金）」「冷却中（珊瑚红）」给左刃、边框、图标与剩余数字分色，
    /// 并在底部内嵌实时充能进度条。紧排在左侧手牌微标右侧 6px。
    /// </summary>
    internal sealed class SkillCooldownOverlay
    {
        private readonly SkillCooldownTracker _cooldowns = new SkillCooldownTracker();
        private readonly HandCountOverlay _hand;
        private UI.UIBattleInfoPanel _panel;
        private readonly PlayerTacticalChip[] _chips = new PlayerTacticalChip[4];
        private readonly UI.UICom_PlayerInfo[] _infos = new UI.UICom_PlayerInfo[4];
        private readonly long[] _playerIds = new long[4];
        private readonly int[] _lastShown = { -1, -1, -1, -1 };
        private readonly int[] _lastTotal = { -1, -1, -1, -1 };
        private bool _enabled = true;
        private int _position = PlayerSideHudStyle.DefaultChipsPosition;
        private bool _started;
        private bool _warned;

        internal SkillCooldownOverlay(HandCountOverlay hand = null)
        {
            _hand = hand;
        }

        public void Start()
        {
            if (_started) return;
            _cooldowns.Start();
            Timers.inst.Add(0.1f, 0, Refresh);
            _started = true;
        }

        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            _cooldowns.SetEnabled(enabled);
        }

        /// <summary>设置显示行位置（1=上方外层，2=上方贴昵称，3=下方贴星币，4=下方外层）。</summary>
        public void SetPosition(int position)
        {
            _position = PlayerSideHudStyle.NormalizePosition(position, PlayerSideHudStyle.DefaultChipsPosition);
        }

        /// <summary>把每条 CD 数据与最终显示值写进日志(排查显示问题用)。</summary>
        public void SetLogDetail(bool enabled) { _cooldowns.LogDetail = enabled; }

        /// <summary>下一次刷新时向服务器查询所有人的冷却(出牌/释放技能后调用)。</summary>
        public void RequestQueryAll() { _cooldowns.RequestQueryAll(); }

        public void Dispose()
        {
            if (_started) Timers.inst.Remove(Refresh);
            _started = false;
            _cooldowns.Dispose();
            Reset();
        }

        private void Reset()
        {
            for (int i = 0; i < _chips.Length; i++)
            {
                DisposeSlot(i);
            }
            _panel = null;
        }

        private void DisposeSlot(int i)
        {
            if (_chips[i] != null)
            {
                _chips[i].Dispose();
                _chips[i] = null;
            }
            _infos[i] = null;
            _playerIds[i] = 0;
            _lastShown[i] = -1;
            _lastTotal[i] = -1;
        }

        private void HideAll()
        {
            for (int i = 0; i < _chips.Length; i++)
            {
                if (_chips[i] != null && !_chips[i].IsDisposed) _chips[i].SetVisible(false);
            }
        }

        private void Refresh(object unused)
        {
            try
            {
                _cooldowns.Poll();
                // 仅本地回放隐藏（回放无法向服务端发 GetHeroInfoC2S）；实时观战正常查询并显示 CD。
                if (SkillCooldownTracker.IsReplay()) { HideAll(); return; }
                if (!_enabled) { HideAll(); return; }
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    Reset();
                    return;
                }
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null || gm.battle == null)
                {
                    Reset();
                    return;
                }
                if (_panel == null || _panel.isDisposed || _panel.parent == null)
                {
                    SharedPanelLocator.Invalidate();
                    Reset();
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
                        if (_chips[i] != null && !_chips[i].IsDisposed) _chips[i].SetVisible(false);
                        WarnOnce(e);
                    }
                }
            }
            catch (Exception e) { HideAll(); WarnOnce(e); }
        }

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "技能 CD 显示失败: " + e.Message);
        }

        private void RefreshSlot(int index, UI.UIBattleInfo_Button_PlayerInfo slot, bool hudVisible)
        {
            var player = slot != null ? slot.PlayerData : null;
            var info = slot != null ? slot.com_player as UI.UICom_PlayerInfo : null;
            var chip = _chips[index];

            if (player == null || player.player == null || player.Property == null ||
                info == null || info.isDisposed)
            {
                if (chip != null && !chip.IsDisposed) chip.SetVisible(false);
                return;
            }

            int skillId = player.player.GetBattleActiveSkillId();
            SkillInfoConfigure skill;
            if (skillId == 0 || StaticConfigure.Skill == null ||
                !StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out skill))
            {
                if (chip != null && !chip.IsDisposed) chip.SetVisible(false);
                return;
            }

            // 冷却只认服务器查询的结果: 没有查到过就宁可不显示, 也不显示一个错误的数字。
            int remaining;
            if (!_cooldowns.TryGetRemaining(player.player.Id, out remaining) ||
                !SkillCooldownRules.IsPlausible(remaining))
            {
                if (chip != null && !chip.IsDisposed) chip.SetVisible(false);
                return;
            }
            remaining = Math.Max(0, remaining);

            // 分母优先取该玩家这次实际施加的冷却上限(强化/天赋/遗物会让它和配表不同), 没有时用配表值。
            int total = skill.Round;
            if (_cooldowns.TryGetCap(player.player.Id, skillId, out int trackedCap)) total = trackedCap;
            if (total < remaining) total = remaining;

            if (chip == null || chip.IsDisposed || !ReferenceEquals(info, _infos[index]) || chip.Host.parent != info)
            {
                DisposeSlot(index);
                var clockIcon = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeClockUrl);
                chip = PlayerTacticalChip.Create(PlayerTacticalChip.CooldownChipNodeName, info, clockIcon, null,
                    baseFontSize: 18, showProgressBar: true);
                if (chip == null) return;
                _chips[index] = chip;
                _infos[index] = info;
                _playerIds[index] = player.player.Id;
            }

            bool samePlayer = _playerIds[index] == player.player.Id;
            int prevShown = samePlayer ? _lastShown[index] : -1;
            int prevTotal = samePlayer ? _lastTotal[index] : -1;
            bool valueChanged = prevShown != remaining || prevTotal != total;
            bool justBecameReady = prevShown > 0 && remaining == 0;

            string text = SkillCooldownText.FormatCompact(remaining, total);
            string primary = remaining.ToString();
            string secondary = "/" + Math.Max(0, total);
            var state = PlayerSideHudStyle.ClassifyCooldown(remaining);
            var palette = PlayerSideHudStyle.GetCooldownChipPalette(state);
            float progress = PlayerSideHudStyle.ComputeCooldownProgress(remaining, total);

            PlayerTacticalChip.MeasureRowAnchor(info, _position, out float startX, out float topY);
            float handRightX = 0f;
            float handTopY = 0f;
            bool hasVisibleHand = _hand != null && _hand.TryGetVisibleAnchor(index, out handRightX, out handTopY);
            if (hasVisibleHand)
            {
                // 同帧对齐手牌微标的垂直位置，避免切换瞬间错行
                topY = handTopY;
            }
            var layout = PlayerSideHudStyle.ComputeCooldownChipLayout(startX, topY, hasVisibleHand, handRightX, text);

            _playerIds[index] = player.player.Id;
            _lastShown[index] = remaining;
            _lastTotal[index] = total;
            chip.ApplyContent(palette, layout, primary, secondary, progress);

            if (valueChanged)
            {
                _cooldowns.Log("CD显示 slot=" + index + " player=" + player.player.Id + " skill=" + skillId +
                    " value=" + remaining + "/" + total + " state=" + state);
            }

            bool show = hudVisible && slot.visible && info.visible;
            chip.SetVisible(show, pulseOnReveal: true);

            if (show && valueChanged && prevShown >= 0)
            {
                // 技能转好时播放更明显的弹跳提示，其它 CD 变化播放轻脉冲
                chip.PlayPulse(justBecameReady ? 1.14f : 1.07f, justBecameReady ? 0.24f : 0.16f);
            }
        }
    }
}
