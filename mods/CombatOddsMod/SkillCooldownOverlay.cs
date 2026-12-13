using System;
using CesiumLoader.SDK.Logging;
using FairyGUI;
using GameLogic;
using Tools;

namespace CombatOddsMod
{
    /// <summary>
    /// 左上角玩家头像卡片右侧的主动技能冷却胶囊（复用游戏原生灰底/黑边/时间图标与 SHOWG_TMP 字体），
    /// 并以不同颜色直观区分「技能已就绪（绿）」「下回合就绪（琥珀金）」「冷却中（珊瑚红）」。
    /// </summary>
    internal sealed class SkillCooldownOverlay
    {
        private readonly SkillCooldownTracker _cooldowns = new SkillCooldownTracker();
        private UI.UIBattleInfoPanel _panel;
        private readonly PlayerSidePill[] _pills = new PlayerSidePill[4];
        private readonly UI.UICom_PlayerInfo[] _infos = new UI.UICom_PlayerInfo[4];
        private readonly long[] _playerIds = new long[4];
        private readonly int[] _lastShown = { -1, -1, -1, -1 };
        private readonly int[] _lastTotal = { -1, -1, -1, -1 };
        private readonly float[] _pillRightX = new float[4];
        private bool _enabled = true;
        private bool _started;
        private bool _warned;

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

        /// <summary>某槽位当前 CD 胶囊的右边缘 X（供手牌胶囊紧挨在其右侧）；未显示时返回 0。</summary>
        internal bool TryGetVisibleRightX(int index, out float rightX)
        {
            rightX = 0f;
            if (index < 0 || index >= _pills.Length) return false;
            var pill = _pills[index];
            if (pill == null || pill.IsDisposed || !pill.Host.visible || _pillRightX[index] <= 0f) return false;
            rightX = _pillRightX[index];
            return true;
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
            for (int i = 0; i < _pills.Length; i++)
            {
                DisposeSlot(i);
            }
            _panel = null;
        }

        private void DisposeSlot(int i)
        {
            if (_pills[i] != null)
            {
                _pills[i].Dispose();
                _pills[i] = null;
            }
            _infos[i] = null;
            _playerIds[i] = 0;
            _lastShown[i] = -1;
            _lastTotal[i] = -1;
            _pillRightX[i] = 0f;
        }

        private void HideAll()
        {
            for (int i = 0; i < _pills.Length; i++)
            {
                if (_pills[i] != null && !_pills[i].IsDisposed) _pills[i].SetVisible(false);
                _pillRightX[i] = 0f;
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
                        if (_pills[i] != null && !_pills[i].IsDisposed) _pills[i].SetVisible(false);
                        _pillRightX[i] = 0f;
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
            var pill = _pills[index];

            if (player == null || player.player == null || player.Property == null ||
                info == null || info.isDisposed)
            {
                if (pill != null && !pill.IsDisposed) pill.SetVisible(false);
                _pillRightX[index] = 0f;
                return;
            }

            int skillId = player.player.GetBattleActiveSkillId();
            SkillInfoConfigure skill;
            if (skillId == 0 || StaticConfigure.Skill == null ||
                !StaticConfigure.Skill.InfoDict.TryGetValue(skillId, out skill))
            {
                if (pill != null && !pill.IsDisposed) pill.SetVisible(false);
                _pillRightX[index] = 0f;
                return;
            }

            // 冷却只认服务器查询的结果: 没有查到过就宁可不显示, 也不显示一个错误的数字。
            int remaining;
            if (!_cooldowns.TryGetRemaining(player.player.Id, out remaining) ||
                !SkillCooldownRules.IsPlausible(remaining))
            {
                if (pill != null && !pill.IsDisposed) pill.SetVisible(false);
                _pillRightX[index] = 0f;
                return;
            }
            remaining = Math.Max(0, remaining);

            // 分母优先取该玩家这次实际施加的冷却上限(强化/天赋/遗物会让它和配表不同), 没有时用配表值。
            int total = skill.Round;
            if (_cooldowns.TryGetCap(player.player.Id, skillId, out int trackedCap)) total = trackedCap;
            if (total < remaining) total = remaining;

            if (pill == null || pill.IsDisposed || !ReferenceEquals(info, _infos[index]) || pill.Host.parent != info)
            {
                DisposeSlot(index);
                var clockIcon = PlayerSidePill.TryCreateImage(PlayerSidePill.NativeClockUrl);
                pill = PlayerSidePill.Create("cesium-skill-cooldown", info, clockIcon, null, baseFontSize: 30);
                if (pill == null) return;
                _pills[index] = pill;
                _infos[index] = info;
                _playerIds[index] = player.player.Id;
            }

            bool samePlayer = _playerIds[index] == player.player.Id;
            int prevShown = samePlayer ? _lastShown[index] : -1;
            int prevTotal = samePlayer ? _lastTotal[index] : -1;
            bool valueChanged = prevShown != remaining || prevTotal != total;
            bool justBecameReady = prevShown > 0 && remaining == 0;

            string text = SkillCooldownText.FormatCompact(remaining, total);
            var state = PlayerSideHudStyle.ClassifyCooldown(remaining);
            var palette = PlayerSideHudStyle.GetCooldownPalette(state);

            if (valueChanged)
            {
                _playerIds[index] = player.player.Id;
                _lastShown[index] = remaining;
                _lastTotal[index] = total;
                pill.ApplyStyle(palette, text);
                _cooldowns.Log("CD显示 slot=" + index + " player=" + player.player.Id + " skill=" + skillId +
                    " value=" + remaining + "/" + total + " state=" + state);
            }

            PlayerSidePill.MeasureHeaderRowAnchor(info, out float startX, out float topY);
            var layout = PlayerSideHudStyle.ComputeCooldownLayout(startX, topY, text);
            pill.ApplyLayout(layout, palette);

            bool show = hudVisible && slot.visible && info.visible;
            pill.SetVisible(show, pulseOnReveal: true);
            _pillRightX[index] = show ? layout.Right : 0f;

            if (show && valueChanged && prevShown >= 0)
            {
                // 技能转好时播放更明显的弹跳提示，其它 CD 变化播放轻脉冲
                pill.PlayPulse(justBecameReady ? 1.14f : 1.07f, justBecameReady ? 0.24f : 0.16f);
            }
        }
    }
}
