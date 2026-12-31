using System;
using System.Collections.Generic;
using FairyGUI;
using GameLogic;
using UI;

namespace PinnedRelicsMod
{
    internal sealed class RelicOverlay : IDisposable
    {
        /// <summary>Single HUD search node cap.</summary>
        private const int SearchLimit = 4096;
        /// <summary>Icons built per tick, so a fresh scene never builds every row in one frame.</summary>
        private const int IconsPerTick = 2;
        /// <summary>Give up on a relic whose icon keeps failing (the game may have changed its config).</summary>
        private const int MaxIconFailures = 3;

        private sealed class Slot
        {
            internal UICom_PlayerInfo Info;
            internal GComponent Row;
            internal readonly GameRelicIcon[] Icons;
            internal Slot(int count)
            {
                Icons = new GameRelicIcon[count];
            }
            internal long PlayerId;
            internal bool ReportedShown;
        }

        private readonly Slot[] _slots = new Slot[4];
        private readonly List<GComponent> _search = new List<GComponent>();
        /// <summary>Last logged diagnostic state per slot, so a steady frame logs nothing.</summary>
        private readonly long[] _diag = new long[4];
        private UIBattleInfoPanel _panel;
        private float _nextSearch, _nextProblem, _nextPanelDiag;
        private int _iconBudget, _searches, _visited;
        private long _panelDiag = -1;
        private bool _reportedDetail;
        private bool _cleared;
        private RelicIcon[] _selection;
        private bool[] _owned;
        private int[] _iconFailures;
        internal Action<string> OnShown;
        internal Action<string> OnProblem;
        internal Action<string> OnDiag;


        internal void Tick(float now, Settings settings)
        {
            if (!ReferenceEquals(_selection, settings.Selection))
            {
                Reset();
                _selection = settings.Selection;
                _owned = new bool[_selection.Length];
                _iconFailures = new int[_selection.Length];
            }
            if (!settings.Enabled) { HideAll(); return; }
            if (_panel == null || _panel.isDisposed || _panel.parent == null)
            {
                // The HUD appears a moment after the scene load and is rebuilt on re-entry:
                // keep looking at 1 Hz while it is missing (a full GRoot walk is cheap).
                if (now < _nextSearch) return;
                _nextSearch = now + 1;
                _searches++;
                _visited = 0;
                _panel = FindPanel();
                if (_panel != null)
                {
                    if (_panelDiag != 1)
                    {
                        _panelDiag = 1;
                        OnDiag?.Invoke("已定位战斗 HUD（第 " + _searches + " 次搜索，访问 " + _visited + " 个节点）");
                    }
                }
                else if (_panelDiag != 0 || now >= _nextPanelDiag)
                {
                    // One line when it goes missing, then every 30 s so the lobby stays quiet.
                    _panelDiag = 0;
                    _nextPanelDiag = now + 30;
                    OnDiag?.Invoke("未定位战斗 HUD（第 " + _searches + " 次搜索，访问 " + _visited + " 个节点）");
                }
            }
            var players = _panel?.com_BattlePlayer;
            var container = players?.com_Container;
            if (container == null)
            {
                HideAll();
                for (int i = 0; i < _slots.Length; i++) Diag(i, 2, now);
                return;
            }
            if (!Visible(_panel))
            {
                HideAll();
                for (int i = 0; i < _slots.Length; i++) Diag(i, 3, now);
                return;
            }
            if (!Visible(players))
            {
                HideAll();
                for (int i = 0; i < _slots.Length; i++) Diag(i, 4, now);
                return;
            }
            // One slot must never take the other three (and the whole row set) down with it.
            _iconBudget = IconsPerTick;
            RefreshSlot(0, container.com_Player_1, settings, now);
            RefreshSlot(1, container.com_Player_2, settings, now);
            RefreshSlot(2, container.com_Player_3, settings, now);
            RefreshSlot(3, container.com_Player_4, settings, now);
        }

        private void RefreshSlot(int index, UIBattleInfo_Button_PlayerInfo button, Settings settings, float now)
        {
            try { RefreshSlotCore(index, button, settings, now); }
            catch (Exception exception)
            {
                Hide(index);
                Report(now, "玩家栏 " + (index + 1) + " 刷新失败", exception);
            }
        }

        private void RefreshSlotCore(int index, UIBattleInfo_Button_PlayerInfo button, Settings settings, float now)
        {
            var player = button?.PlayerData;
            var info = button?.com_player as UICom_PlayerInfo;
            var gold = info?.txt_Gold;
            if (player == null) { Hide(index); Diag(index, 10, now); return; }
            if (player.player == null) { Hide(index); Diag(index, 11, now); return; }
            if (player.player.Id == 0) { Hide(index); Diag(index, 12, now); return; }
            if (!Visible(button)) { Hide(index); Diag(index, 15, now); return; }
            if (!Visible(info)) { Hide(index); Diag(index, 16, now); return; }
            if (gold != null && !gold.isDisposed && !Visible(gold)) { Hide(index); Diag(index, 17, now); return; }

            // Same public inventory used by the game's own relic information window.
            int count = RelicCatalog.FillOwned(_selection, player.GetRelicIds(), _owned);
            if (count == 0) { Hide(index); Diag(index, 18, now); return; }
            var slot = _slots[index];
            if (slot == null || slot.Row.isDisposed || slot.Row.parent != info ||
                !ReferenceEquals(slot.Info, info) || slot.PlayerId != player.player.Id)
            {
                Remove(index);
                slot = new Slot(_selection.Length) { Info = info, PlayerId = player.player.Id,
                    Row = new GComponent { name = "PinnedRelicsMod.Row", touchable = false, sortingOrder = 100 } };
                _slots[index] = slot;
                info.AddChild(slot.Row);
            }

            // Anchor on the selected row (1–4) with one-way collision avoidance against CombatOddsMod chips.
            // Com_PlayerInfo baseline (290×118, pitch 141px): com_Head right=137, name bar top=25, coin bar bottom=107, right=308.
            MeasureAnchors(info, out float headRight, out float nameBarTop, out float coinBarBottom);
            int visibleChipsSlot = FindVisibleChipsSlot(info, settings.Position, nameBarTop, coinBarBottom);
            int effectiveSlot = RelicRowLayout.ResolveEffectiveSlot(settings.Position, visibleChipsSlot);
            bool hasSameSideChips = RelicRowLayout.IsSameSide(effectiveSlot, visibleChipsSlot);
            float effectiveSize = RelicRowLayout.ResolveEffectiveIconSize(settings.Size, effectiveSlot, hasSameSideChips);

            float startX = RelicRowLayout.ResolveStartX(headRight);
            float x = Math.Max(0f, startX + settings.X);
            float y = RelicRowLayout.ResolveRowTopY(effectiveSlot, nameBarTop, coinBarBottom, effectiveSize, settings.Y);
            float maxRight = Math.Max(info.width, 308f);
            float available = Math.Max(0f, maxRight - x - 4f);
            float scale = RelicCatalog.FitScale(count, effectiveSize, settings.Gap, available);
            slot.Row.SetXY(x, y);
            slot.Row.SetScale(scale, scale);
            slot.Row.SetSize(count * effectiveSize + (count - 1) * settings.Gap, effectiveSize);
            _cleared = false;
            // Nothing fits: no point building icons that would render at zero size.
            if (scale <= 0f) { slot.Row.visible = false; DiagRow(index, slot, now, count, 0, false, scale, available, false); return; }

            // Read live values only when an owned pinned relic actually has a condition.
            var state = RelicState.Unknown;
            if (settings.GrayInactive)
                for (int i = 0; i < _selection.Length; i++)
                    if (_owned[i] && RelicConditions.IsConditional(_selection[i].Id))
                    {
                        // A missing field fails when ReadState is compiled, i.e. at this call:
                        // fall back to "active" instead of hiding the whole row.
                        try { state = ReadState(player); } catch { state = RelicState.Unknown; }
                        break;
                    }

            int column = 0;
            bool loaded = true;
            for (int i = 0; i < _selection.Length; i++)
            {
                bool owned = _owned[i];
                if (!owned) { if (slot.Icons[i] != null) slot.Icons[i].View.visible = false; continue; }
                if (!HasIcon(slot, i))
                {
                    // Skip before spending the budget, otherwise one dead relic starves the rest.
                    if (_iconFailures[i] >= MaxIconFailures) { loaded = false; continue; }
                    if (_iconBudget <= 0) { loaded = false; continue; }
                    _iconBudget--;
                    if (!EnsureIcon(slot, i, now)) { loaded = false; continue; }
                }
                slot.Icons[i].View.visible = true;
                slot.Icons[i].View.SetXY(column++ * (effectiveSize + settings.Gap), 0);
                slot.Icons[i].Layout(effectiveSize);
                slot.Icons[i].SetActive(!settings.GrayInactive || RelicConditions.IsActive(_selection[i].Id, state));
                if (!slot.Icons[i].IsLoaded) loaded = false;
            }
            slot.Row.visible = true;
            DiagRow(index, slot, now, count, column, loaded, scale, available, true);
            if (column > 0 && loaded && !slot.ReportedShown)
            {
                slot.ReportedShown = true;
                OnShown?.Invoke("玩家栏 " + (index + 1) + " 已创建并显示 " + column + " 个持有筹码图标（游戏原生资源）。");
            }
        }

        private static void MeasureAnchors(UICom_PlayerInfo info, out float headRight, out float nameBarTop, out float coinBarBottom)
        {
            headRight = 0f;
            nameBarTop = 0f;
            coinBarBottom = 0f;
            if (info == null || info.isDisposed) return;
            try
            {
                if (info.com_Head != null && info.com_Head.width > 0f)
                {
                    headRight = info.com_Head.x + info.com_Head.width;
                }
            }
            catch { }
            try
            {
                int n = info.numChildren;
                for (int i = 0; i < n; i++)
                {
                    var child = info.GetChildAt(i);
                    if (child == null || !child.visible) continue;
                    if (child.width >= 150f && child.height >= 26f && child.height <= 52f
                        && child.y >= 15f && child.y <= 45f
                        && (child is GImage || child is GGraph))
                    {
                        if (nameBarTop <= 0f || child.y < nameBarTop) nameBarTop = child.y;
                    }
                    if (child is GImage img
                        && img.width > 180f && img.height >= 35f && img.height <= 65f
                        && img.y >= 40f && img.y <= 75f)
                    {
                        float bottom = img.y + img.height;
                        if (bottom > coinBarBottom) coinBarBottom = bottom;
                    }
                }
                if (nameBarTop <= 0f && info.txt_PlayerName != null && !info.txt_PlayerName.isDisposed && info.txt_PlayerName.y > 0f)
                {
                    nameBarTop = info.txt_PlayerName.y;
                }
                if (coinBarBottom <= 0f && info.txt_Gold != null && info.txt_Gold.height > 0f)
                {
                    coinBarBottom = info.txt_Gold.y + info.txt_Gold.height + 6f;
                }
            }
            catch { }
            nameBarTop = RelicRowLayout.ResolveNameBarTopY(nameBarTop);
            coinBarBottom = RelicRowLayout.ResolveCoinBarBottomY(coinBarBottom);
        }

        private static int FindVisibleChipsSlot(UICom_PlayerInfo info, int configuredSlot, float nameBarTop, float coinBarBottom)
        {
            if (info == null || info.isDisposed) return 0;
            int foundSlot = 0;
            try
            {
                int n = info.numChildren;
                for (int i = 0; i < n; i++)
                {
                    var child = info.GetChildAt(i);
                    if (child == null || child.isDisposed || !child.visible) continue;
                    if (!string.Equals(child.name, RelicRowLayout.HandChipNodeName, StringComparison.Ordinal)
                        && !string.Equals(child.name, RelicRowLayout.CooldownChipNodeName, StringComparison.Ordinal))
                        continue;
                    float visualW = Math.Abs(child.width * child.scaleX);
                    float visualH = Math.Abs(child.height * child.scaleY);
                    if (visualW <= 0.5f || visualH <= 0.5f) continue;
                    float centerY = child.pivotAsAnchor
                        ? child.y + (0.5f - child.pivotY) * child.height * child.scaleY
                        : child.y + child.height * child.scaleY * 0.5f;
                    int slot = RelicRowLayout.ClassifyRowSlot(centerY, nameBarTop, coinBarBottom);
                    if (slot == configuredSlot) return slot;
                    if (foundSlot == 0 || RelicRowLayout.IsSameSide(configuredSlot, slot))
                    {
                        foundSlot = slot;
                    }
                }
            }
            catch { }
            return foundSlot;
        }

        private static bool HasIcon(Slot slot, int index)
        {
            var icon = slot.Icons[index];
            return icon != null && !icon.View.isDisposed;
        }

        /// <summary>
        /// Client-synced values: the same BattleProperty counters the game's own HUD updates from
        /// S2C changes. Each read is isolated so one renamed field only disables its own conditions.
        /// </summary>
        private static RelicState ReadState(BattlePlayerData player)
        {
            var s = RelicState.Unknown;
            var p = player.Property;
            if (p == null) return s;
            try { s.Hp = p.HP.Value; s.MaxHp = p.maxHP; } catch { s.Hp = -1; s.MaxHp = -1; }
            try { s.Gold = p.gold.Value; } catch { }
            try { s.Salary = p.SalaryCount.property.Value; } catch { }
            try { s.Energy = p.EnergyNum.property.Value; } catch { }
            try { s.Crime = p.CrimeNum.property.Value; } catch { }
            return s;
        }

        private bool EnsureIcon(Slot slot, int index, float now)
        {
            if (_iconFailures[index] >= MaxIconFailures) return false;
            GameRelicIcon icon = null;
            try
            {
                icon = new GameRelicIcon(_selection[index].Id, _selection[index].Name);
                slot.Row.AddChild(icon.View);
                slot.Icons[index] = icon;
                _iconFailures[index] = 0;
                return true;
            }
            catch (Exception exception)
            {
                if (icon != null) icon.Dispose();
                slot.Icons[index] = null;
                int failures = ++_iconFailures[index];
                if (failures == 1)
                    Report(now, "筹码「" + _selection[index].Name + "」图标创建失败，稍后重试", exception);
                else if (failures == MaxIconFailures)
                    Report(now, "筹码「" + _selection[index].Name + "」图标创建失败，本次对局跳过", exception);
                return false;
            }
        }

        /// <summary>Row state, logged only when it changes.</summary>
        private void DiagRow(int index, Slot slot, float now, int owned, int shown, bool loaded, float scale, float available, bool visible)
        {
            long state = 17;
            state = state * 31 + owned;
            state = state * 31 + shown;
            state = state * 31 + (loaded ? 1 : 0);
            state = state * 31 + (visible ? 1 : 0);
            state = state * 31 + (int)(scale * 1000);
            state = state * 31 + (int)available;
            if (state == _diag[index]) return;
            _diag[index] = state;
            OnDiag?.Invoke("玩家栏 " + (index + 1) + "：匹配 " + owned + "，图标 " + shown + "，" +
                (loaded ? "纹理就绪" : "纹理未就绪") + "，行缩放 " + scale.ToString("F2") +
                "，可用宽 " + available.ToString("F0") + "，行可见 " + (visible ? "是" : "否"));
        }

        /// <summary>Hidden-slot reason, logged only when it changes.</summary>
        private void Diag(int index, long code, float now)
        {
            if (_diag[index] == code) return;
            _diag[index] = code;
            string reason;
            switch (code)
            {
                case 2: reason = "未取到玩家栏容器"; break;
                case 3: reason = "HUD 面板不可见"; break;
                case 4: reason = "玩家栏容器不可见"; break;
                case 10: reason = "没有玩家数据"; break;
                case 11: reason = "玩家对象为空"; break;
                case 12: reason = "玩家 Id 为 0"; break;
                case 13: reason = "星币文本为空"; break;
                case 14: reason = "星币文本已销毁"; break;
                case 15: reason = "玩家栏按钮不可见"; break;
                case 16: reason = "玩家信息组件不可见"; break;
                case 17: reason = "星币文本不可见"; break;
                case 18: reason = "持有筹码中没有名单内的项"; break;
                default: reason = "跳过(" + code + ")"; break;
            }
            OnDiag?.Invoke("玩家栏 " + (index + 1) + "：" + reason);
        }

        private void Report(float now, string what, Exception exception)
        {
            if (now < _nextProblem) return;
            _nextProblem = now + 15;
            var error = exception.GetBaseException();
            // The first report keeps the stack; later ones stay short so the log does not flood.
            OnProblem?.Invoke(what + "：" + (_reportedDetail ? error.Message : error.ToString()));
            _reportedDetail = true;
        }

        private UIBattleInfoPanel FindPanel()
        {
            _search.Clear();
            var root = GRoot.inst;
            if (root == null) return null;
            _search.Add(root);
            int visited = 0;
            while (_search.Count > 0 && visited++ < SearchLimit)
            {
                int last = _search.Count - 1;
                var node = _search[last];
                _search.RemoveAt(last);
                if (node == null || node.isDisposed) continue;
                var panel = node as UIBattleInfoPanel;
                if (panel != null) { _visited = visited; _search.Clear(); return panel; }
                int remaining = SearchLimit - visited - _search.Count;
                for (int i = node.numChildren - 1; i >= 0 && remaining-- > 0; i--)
                {
                    var child = node.GetChildAt(i) as GComponent;
                    if (child != null) _search.Add(child);
                }
            }
            _visited = visited;
            _search.Clear();
            return null;
        }

        private readonly RelicTooltip _tooltip = new RelicTooltip();

        /// <summary>Polled faster than Tick: while the mouse is over an icon, a window fixed under that icon shows its name, plus a note when it is grey.</summary>
        internal void Hover(float now, bool enabled)
        {
            GameRelicIcon hit = null;
            UnityEngine.Vector2 mouse;
            if (enabled && RelicTooltip.TryMouse(out mouse)) hit = HitTest(mouse);
            _tooltip.Update(hit?.View, hit == null ? null : TipText(hit), hit == null ? null : TipFont());
        }

        internal void HideTooltip() { _tooltip.Hide(); }

        /// <summary>The HUD's own Chinese text format, as ToysBadgeMod uses for its tooltip.</summary>
        private TextFormat TipFont()
        {
            try { if (_panel != null && !_panel.isDisposed && _panel.txt_BuffTitle != null) return _panel.txt_BuffTitle.textFormat; } catch { }
            try
            {
                for (int s = 0; s < _slots.Length; s++)
                    if (_slots[s]?.Info?.txt_PlayerName != null) return _slots[s].Info.txt_PlayerName.textFormat;
            }
            catch { }
            return null;
        }

        internal static string TipText(GameRelicIcon icon)
        {
            string text = "[b]" + icon.Name + "[/b]";
            return icon.IsGray ? text + "\n[color=#FF9C8C]未满足生效条件[/color]" : text;
        }

        private GameRelicIcon HitTest(UnityEngine.Vector2 mouse)
        {
            for (int s = 0; s < _slots.Length; s++)
            {
                var slot = _slots[s];
                if (slot == null || slot.Row.isDisposed || !Visible(slot.Row)) continue;
                for (int i = 0; i < slot.Icons.Length; i++)
                {
                    var icon = slot.Icons[i];
                    if (icon == null || icon.View.isDisposed || !icon.View.visible) continue;
                    // GlobalToLocal includes the row's fit-to-width scale and the avatar's motion.
                    var p = icon.View.GlobalToLocal(mouse);
                    // 2 px of slack like ToysBadgeMod, so the edge of a small icon does not flicker.
                    if (p.x >= -2f && p.y >= -2f && p.x <= icon.View.width + 2f && p.y <= icon.View.height + 2f) return icon;
                }
            }
            return null;
        }

        private static bool Visible(GObject obj)
        {
            // Also checks an avatar reparented to the target-selection container.
            int depth = 0;
            for (var current = obj; current != null && depth++ < 32; current = current.parent)
                if (current.isDisposed || !current.visible || current.scaleX == 0 || current.scaleY == 0) return false;
            return obj != null && obj.parent != null;
        }

        internal void HideAll()
        {
            if (_cleared) return;
            for (int i = 0; i < _slots.Length; i++) Hide(i);
            _cleared = true;
        }

        private void Hide(int index)
        {
            var row = _slots[index]?.Row;
            if (row != null && !row.isDisposed) row.visible = false;
        }

        private void Remove(int index)
        {
            var slot = _slots[index];
            _slots[index] = null;
            if (slot != null && !slot.Row.isDisposed) slot.Row.Dispose();
        }

        /// <summary>A new scene gets a fresh search budget and drops per-scene state.</summary>
        internal void OnSceneChanged()
        {
            Reset();
            _nextSearch = 0f;
            _nextPanelDiag = 0f;
            _searches = 0;
            _panelDiag = -1;
        }

        internal void Reset()
        {
            for (int i = 0; i < _slots.Length; i++) Remove(i);
            for (int i = 0; i < _diag.Length; i++) _diag[i] = -1;
            if (_iconFailures != null)
                for (int i = 0; i < _iconFailures.Length; i++) _iconFailures[i] = 0;
            _panel = null;
            _cleared = false;
        }

        public void Dispose() { Reset(); _tooltip.Dispose(); }
    }
}
