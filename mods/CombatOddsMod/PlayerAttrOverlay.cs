using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CesiumLoader.SDK.Events;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;
using Core;
using FairyGUI;
using GameLogic;
using Tools;
using UnityEngine;

namespace CombatOddsMod
{
    /// <summary>
    /// 棋盘上所有角色（含自己）复用游戏原生怪物头顶信息条 <c>UI.UICom_AttrInfo</c>：
    ///   - 原生托管：通过 <c>ShowAttrInfo</c> 注册到 <c>UIBattleInfoPanel.com_AttrInfos</c>，
    ///     自动获得屏幕投影、左右避让、玩家与怪物彼此防重叠分离、引导线、移动箭头半透让位、
    ///     自身 Buff 图标栏（<c>list_Buff</c>）以及点击打开原生 Buff 详情浮窗（<c>RefreshMonsterInfo</c>）；
    ///   - 常显攻防：在 <c>LateUpdate</c> 维持 <c>ShowInfo = 1</c>，防止长按松开后收起攻防；
    ///   - 实时数值：不写入 <c>character.window.Com_AttrInfo</c>（避免干扰怪物逻辑），
    ///     按 0.2s 节流同步 HP、含筹码加成的实时 ATK（有加成时蓝色高亮，悬停显示明细）、DEF 与额外移动力；
    ///   - 安全清理：运行期关闭开关仅从容器摘除并隐藏（不销毁，规避 <c>UIButton_Buff.UpdateValue</c>
    ///     未判 <c>isDisposed</c> 的风险），仅在切局、重连重建或模组卸载时安全 <c>Dispose()</c>。
    /// </summary>
    internal sealed class PlayerAttrOverlay
    {
        private const int TipSortingOrder = 30000;
        private const int TipFontSize = 22;
        private const float DataRefreshInterval = 0.2f;

        private static readonly Color FinalAtkColor = new Color32(0x5A, 0xA9, 0xFF, 0xFF);
        private static readonly Color TipBg = new Color(0.05f, 0.05f, 0.08f, 0.94f);
        private static readonly Color TipBorder = new Color(1f, 1f, 1f, 0.3f);

        private sealed class Entry
        {
            public long Id;
            public UI.UICom_AttrInfo Attr;
            public Core.Unit.Character CharacterInst;
            public Color BaseAtkColor = Color.white;
            public bool Detached;
            public bool ForceDataRefresh = true;
            public int LastSlot = -1;
            public int LastHp = int.MinValue;
            public int LastMaxHp = int.MinValue;
            public int LastBaseAtk = int.MinValue;
            public int LastFinalAtk = int.MinValue;
            public int LastDef = int.MinValue;
            public int LastExtraMove = int.MinValue;
            public RelicAtkBonus.Input Input;
            public bool HasInput;
            public List<RelicAtkBonus.Bonus> Bonuses;
            public string TipText;
            public string FallbackNick;
        }

        private readonly Dictionary<long, Entry> _entries = new Dictionary<long, Entry>();
        private readonly HashSet<long> _active = new HashSet<long>();
        private readonly List<long> _stale = new List<long>();
        private readonly ClassicPlayerAttrOverlay _classic = new ClassicPlayerAttrOverlay();

        private BattleLogic _battle;
        private UI.UIBattleInfoPanel _panel;
        private GComponent _tip;
        private GGraph _tipBg;
        private GTextField _tipText;
        private long _hoverId;
        private bool _polling;
        private bool _enabled = true;
        private bool _useClassic;
        private bool _warned;
        private float _nextDataAt;

        private static PropertyInfo _mousePosition;
        private static Func<Vector3> _readMousePosition;
        private static bool _mouseProbeDone;

        public void Start()
        {
            if (_polling) return;
            try
            {
                UpdateEvents.LateUpdate += Poll;
                _polling = true;
            }
            catch (Exception e) { SdkLog.Warn("CombatOdds", "玩家原生头顶信息条轮询启动失败: " + e.Message); }
        }

        public void Dispose()
        {
            UpdateEvents.LateUpdate -= Poll;
            _polling = false;
            _classic.Dispose();
            ClearEntries();
            HideTip();
            try { _tip?.Dispose(); } catch { }
            _tip = null;
            _tipBg = null;
            _tipText = null;
            _panel = null;
            _battle = null;
        }

        /// <summary>同步总开关与显示模式（原生 UICom_AttrInfo / 经典悬浮攻防标签）及经典布局参数。</summary>
        public void SetMode(bool enabled, bool useClassic, double fontSize, double offsetX, double offsetY, bool refreshBackdrop = false)
        {
            bool modeChanged = enabled != _enabled || useClassic != _useClassic;
            _enabled = enabled;
            _useClassic = useClassic;
            _classic.SetLayout(fontSize, offsetX, offsetY);
            if (!modeChanged)
            {
                if (refreshBackdrop && enabled && useClassic) _classic.InvalidateBackdrop();
                return;
            }
            if (!enabled)
            {
                DetachAll();
                HideTip();
                _classic.SetEnabled(false);
                return;
            }
            if (useClassic)
            {
                DetachAll();
                HideTip();
                _classic.SetEnabled(true);
                _classic.InvalidateBackdrop();
            }
            else
            {
                _classic.SetEnabled(false);
            }
        }

        /// <summary>同步配置开关（ShowBoardPlayerAttrs）。关闭时摘除隐藏但不销毁，避免运行期委托悬空。</summary>
        public void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            if (!enabled)
            {
                DetachAll();
                HideTip();
                _classic.SetEnabled(false);
            }
            else if (_useClassic)
            {
                _classic.SetEnabled(true);
            }
        }

        public void Update(bool enabled = true)
        {
            _enabled = enabled;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance)
                {
                    if (_entries.Count > 0) ClearEntries();
                    _battle = null;
                    _panel = null;
                    HideTip();
                    return;
                }

                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (!ReferenceEquals(battle, _battle))
                {
                    ClearEntries();
                    HideTip();
                    _battle = battle;
                    _panel = null;
                    _nextDataAt = 0f;
                }

                if (battle == null || battle.battleInfo == null)
                {
                    DetachAll();
                    HideTip();
                    return;
                }

                if (!_enabled)
                {
                    DetachAll();
                    HideTip();
                    return;
                }

                _panel = SharedPanelLocator.Get();
                var container = _panel != null ? _panel.com_AttrInfos : null;
                if (_panel == null || _panel.isDisposed || _panel.parent == null || container == null || container.isDisposed)
                {
                    HideTip();
                    return;
                }

                float nowRt = CesiumLoader.SDK.Engine.UnityTime.RealtimeSinceStartup;
                bool tickData = nowRt >= _nextDataAt;
                if (tickData) _nextDataAt = nowRt + DataRefreshInterval;

                _active.Clear();
                var players = Players.All();
                for (int index = 0; index < players.Count; index++)
                {
                    var player = players[index];
                    if (player == null || player.player == null || player.characterType == CharacterType.Monster ||
                        player.Property == null || player.CharacterInst == null ||
                        player.CharacterInst.characterObject == null)
                    {
                        continue;
                    }

                    long id = player.player.Id;
                    if (id == 0) continue;
                    _active.Add(id);

                    var entry = EnsureEntry(id, player, container);
                    if (entry == null || entry.Attr == null || entry.Attr.isDisposed) continue;

                    if (entry.Detached || entry.Attr.parent != container)
                    {
                        try
                        {
                            container.AddChild(entry.Attr);
                            entry.Detached = false;
                            entry.ForceDataRefresh = true;
                        }
                        catch { continue; }
                    }

                    // 维持常显攻防：防止长按左键松开时 BattleInfoPanel.SwitchMonsterInfo(false) 将玩家条收起
                    if (entry.Attr.ShowInfo != null && entry.Attr.ShowInfo.selectedIndex != 1)
                    {
                        try { entry.Attr.SwitchInfo(true); } catch { }
                    }

                    if (tickData || entry.ForceDataRefresh)
                    {
                        RefreshEntryData(entry, player);
                        entry.ForceDataRefresh = false;
                    }
                }

                _stale.Clear();
                foreach (var pair in _entries)
                {
                    if (!_active.Contains(pair.Key)) _stale.Add(pair.Key);
                }
                for (int i = 0; i < _stale.Count; i++)
                {
                    long staleId = _stale[i];
                    if (_hoverId == staleId) HideTip();
                    if (_entries.TryGetValue(staleId, out var staleEntry))
                    {
                        DisposeEntry(staleEntry);
                        _entries.Remove(staleId);
                    }
                }
            }
            catch (Exception e) { WarnOnce(e); }
        }

        private Entry EnsureEntry(long id, BattlePlayerData player, GComponent container)
        {
            if (_entries.TryGetValue(id, out var existing))
            {
                if (existing.Attr != null && !existing.Attr.isDisposed &&
                    ReferenceEquals(existing.CharacterInst, player.CharacterInst))
                {
                    return existing;
                }
                if (_hoverId == id) HideTip();
                DisposeEntry(existing);
                _entries.Remove(id);
            }

            UI.UICom_AttrInfo attr = null;
            try
            {
                attr = UI.UICom_AttrInfo.CreateInstance();
                if (attr == null) return null;
                attr.name = "cesium-player-attr-info";
                attr.ShowAttrInfo(player.player);

                // 确保确实已注册进 com_AttrInfos
                if (attr.parent == null)
                {
                    container.AddChild(attr);
                }

                attr.SwitchInfo(true);
                Color baseAtkColor = Color.white;
                try
                {
                    if (attr.txt_ATK != null && !attr.txt_ATK.isDisposed) baseAtkColor = attr.txt_ATK.color;
                }
                catch { }

                var entry = new Entry
                {
                    Id = id,
                    Attr = attr,
                    CharacterInst = player.CharacterInst,
                    BaseAtkColor = baseAtkColor,
                    Detached = false,
                    ForceDataRefresh = true
                };
                ApplySlotHeader(entry, player.player.Slot);
                _entries[id] = entry;
                return entry;
            }
            catch (Exception e)
            {
                if (attr != null) SafeDisposeAttrInfo(attr);
                WarnOnce(e);
                return null;
            }
        }

        private static void ApplySlotHeader(Entry entry, int slot)
        {
            if (entry.Attr == null || entry.Attr.isDisposed) return;
            entry.LastSlot = slot;
            try
            {
                if (entry.Attr.txt_Number != null && !entry.Attr.txt_Number.isDisposed)
                {
                    // 用纯数字槽位号（1..4）+ 槽位色，避免位图数字字体缺字母 'P'，同时一眼区分玩家与怪物
                    entry.Attr.txt_Number.text = (slot + 1).ToString();
                    entry.Attr.txt_Number.color = ResolveSlotColor(slot);
                    entry.Attr.txt_Number.visible = true;
                }
            }
            catch { }
        }

        private static void RefreshEntryData(Entry entry, BattlePlayerData player)
        {
            var attr = entry.Attr;
            var prop = player.Property;
            if (attr == null || attr.isDisposed || prop == null) return;

            int slot = player.player != null ? player.player.Slot : -1;
            if (slot != entry.LastSlot && slot >= 0) ApplySlotHeader(entry, slot);

            int hp = prop.HP != null ? prop.HP.Value : 0;
            int maxHp = prop.maxHP;
            if (hp != entry.LastHp || maxHp != entry.LastMaxHp)
            {
                entry.LastHp = hp;
                entry.LastMaxHp = maxHp;
                try { attr.UpdateHP(hp, maxHp); } catch { }
            }

            int baseAtk = prop.ATK != null ? prop.ATK.Value : 0;
            var input = ModEntry.ReadAtkInput(player);
            bool inputChanged = !entry.HasInput || !RelicAtkBonus.SameInput(entry.Input, input);
            if (inputChanged)
            {
                entry.Bonuses = RelicAtkBonus.Evaluate(input);
                entry.Input = input;
                entry.HasInput = true;
            }
            int bonusTotal = RelicAtkBonus.Total(entry.Bonuses);
            int finalAtk = baseAtk + bonusTotal;

            if (finalAtk != entry.LastFinalAtk || baseAtk != entry.LastBaseAtk || inputChanged)
            {
                entry.LastBaseAtk = baseAtk;
                entry.LastFinalAtk = finalAtk;
                try
                {
                    attr.UpdateATK(finalAtk);
                    if (attr.txt_ATK != null && !attr.txt_ATK.isDisposed)
                    {
                        attr.txt_ATK.color = bonusTotal > 0 ? FinalAtkColor : entry.BaseAtkColor;
                    }
                }
                catch { }

                if (bonusTotal > 0)
                {
                    string nick = Players.SafeNick(player);
                    if (nick == null)
                    {
                        if (entry.FallbackNick == null) entry.FallbackNick = "P" + entry.Id;
                        nick = entry.FallbackNick;
                    }
                    int defVal = prop.DEF != null ? prop.DEF.Value : 0;
                    entry.TipText = BuildTip(nick, baseAtk, finalAtk, defVal, hp, entry.Bonuses);
                }
                else
                {
                    entry.TipText = null;
                }
            }

            int def = prop.DEF != null ? prop.DEF.Value : 0;
            if (def != entry.LastDef)
            {
                entry.LastDef = def;
                try { attr.UpdateDEF(def); } catch { }
            }

            int extraMove = prop.ExtraMovePoint;
            if (extraMove != entry.LastExtraMove)
            {
                entry.LastExtraMove = extraMove;
                try { attr.UpdateExtraMovePoint(extraMove); } catch { }
            }
        }

        private void Poll()
        {
            try
            {
                if (!_enabled)
                {
                    DetachAll();
                    HideTip();
                    _classic.SetEnabled(false);
                    return;
                }
                if (_useClassic)
                {
                    DetachAll();
                    HideTip();
                    _classic.Poll();
                    return;
                }
                _classic.SetEnabled(false);
                Update(_enabled);
                if (!_enabled || _panel == null || !_panel.visible || _panel.scaleX == 0f || _panel.scaleY == 0f)
                {
                    HideTip();
                    return;
                }

                var point = Pointer();
                Entry hit = null;
                foreach (var entry in _entries.Values)
                {
                    if (entry.Detached || entry.Attr == null || entry.Attr.isDisposed || !entry.Attr.visible) continue;
                    if (string.IsNullOrEmpty(entry.TipText)) continue;
                    var atkField = entry.Attr.txt_ATK;
                    if (atkField == null || atkField.isDisposed || !atkField.visible) continue;
                    var p = atkField.GlobalToLocal(point);
                    float w = Math.Max(atkField.width, atkField.textWidth);
                    float h = Math.Max(atkField.height, atkField.textHeight);
                    if (p.x >= -6f && p.y >= -4f && p.x <= w + 6f && p.y <= h + 4f)
                    {
                        hit = entry;
                        break;
                    }
                }
                if (hit != null) ShowTip(hit);
                else HideTip();
            }
            catch { }
        }

        private void DetachAll()
        {
            foreach (var entry in _entries.Values)
            {
                if (entry?.Attr == null || entry.Attr.isDisposed) continue;
                try
                {
                    if (entry.Attr.parent != null) entry.Attr.parent.RemoveChild(entry.Attr, false);
                    entry.Attr.visible = false;
                    entry.Detached = true;
                }
                catch { }
            }
        }

        private void ClearEntries()
        {
            foreach (var entry in _entries.Values) DisposeEntry(entry);
            _entries.Clear();
            _active.Clear();
            _stale.Clear();
        }

        private static void DisposeEntry(Entry entry)
        {
            if (entry?.Attr == null) return;
            SafeDisposeAttrInfo(entry.Attr);
            entry.Attr = null;
        }

        private static void SafeDisposeAttrInfo(UI.UICom_AttrInfo attr)
        {
            try
            {
                if (attr.parent != null) attr.parent.RemoveChild(attr, false);
            }
            catch { }

            try
            {
                // UICom_AttrInfo.Dispose() 内部会访问 GameLogicManager.inst.buff / battle；仅在实例仍存活时调用
                bool canCallGameDispose = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    && SimpleSingletonProvider<GameLogicManager>.inst?.battle != null
                    && SimpleSingletonProvider<GameLogicManager>.inst?.buff != null;
                if (canCallGameDispose && !attr.isDisposed)
                {
                    attr.Dispose();
                }
            }
            catch { }
        }

        private static Color ResolveSlotColor(int slot)
        {
            try
            {
                var colors = GameConfig.slotColor;
                if (colors != null && colors.Count > 0)
                {
                    int idx = Math.Max(0, Math.Min(slot, colors.Count - 1));
                    return colors[idx];
                }
            }
            catch { }
            var accent = PlayerSideHudStyle.GetSlotAccentColor(slot);
            return new Color32(accent.R, accent.G, accent.B, accent.A);
        }

        private static string BuildTip(string name, int baseAtk, int finalAtk, int def, int hp,
            List<RelicAtkBonus.Bonus> bonuses)
        {
            var text = "[b]" + name + "[/b]\n[color=#5AA9FF]攻击 " + finalAtk + "[/color]";
            if (bonuses != null && bonuses.Count > 0)
            {
                text += "\n[color=#D9E2F2]基础攻击 " + baseAtk + "[/color]";
                for (int i = 0; i < bonuses.Count; i++)
                {
                    var bonus = bonuses[i];
                    string color = bonus.Color == RelicAtkBonus.Tint.Green ? "#6DE0A2" : "#FFD24A";
                    text += "  [color=" + color + "]+" + bonus.Value + " " + bonus.Name + "[/color]";
                }
            }
            text += "\n[color=#6DE0A2]防御 " + def + "[/color]   [color=#FFCF66]生命 " + hp + "[/color]";
            return text;
        }

        private void ShowTip(Entry entry)
        {
            if (entry?.Attr?.txt_ATK == null || string.IsNullOrEmpty(entry.TipText)) return;
            try
            {
                EnsureTip();
                if (_tip == null) return;
                _tipText.text = entry.TipText;
                float w = _tipText.textWidth + 20f;
                float h = _tipText.textHeight + 16f;
                _tipBg.DrawRect(w, h, 1, TipBorder, TipBg);
                _tip.SetSize(w, h);
                _tipText.SetXY(10f, 8f);
                var root = GRoot.inst;
                var owner = root.GlobalToLocal(entry.Attr.txt_ATK.LocalToGlobal(Vector2.zero));
                float x = Math.Min(Math.Max(4f, owner.x), root.width - w - 4f);
                float y = owner.y - h - 8f;
                if (y < 4f) y = Math.Min(root.height - h - 4f, owner.y + entry.Attr.txt_ATK.height + 8f);
                _tip.SetXY(x, y);
                _tip.visible = true;
                _tip.sortingOrder = TipSortingOrder;
                root.SetChildIndex(_tip, root.numChildren - 1);
                _hoverId = entry.Id;
            }
            catch { }
        }

        private void EnsureTip()
        {
            if (_tip != null && _tip.parent != null) return;
            _tip = new GComponent { touchable = false };
            _tipBg = new GGraph { touchable = false };
            _tipText = new GTextField { autoSize = AutoSizeType.Both, touchable = false, UBBEnabled = true };
            var tf = new TextFormat { size = TipFontSize, color = Color.white };
            try
            {
                if (_panel != null && _panel.txt_BuffTitle != null && _panel.txt_BuffTitle.textFormat != null &&
                    !string.IsNullOrEmpty(_panel.txt_BuffTitle.textFormat.font))
                {
                    tf.font = _panel.txt_BuffTitle.textFormat.font;
                }
                else
                {
                    tf.font = UIConfig.defaultFont;
                }
            }
            catch { }
            _tipText.textFormat = tf;
            _tip.AddChild(_tipBg);
            _tip.AddChild(_tipText);
            GRoot.inst.AddChild(_tip);
            _tip.sortingOrder = TipSortingOrder;
            _tip.visible = false;
        }

        private void HideTip()
        {
            try { if (_tip != null) _tip.visible = false; } catch { }
            _hoverId = 0;
        }

        private static Vector2 Pointer()
        {
            try
            {
                if (!_mouseProbeDone)
                {
                    _mouseProbeDone = true;
                    var type = RuntimeAssemblyService.FindType("UnityEngine.Input") ?? RuntimeAssemblyService.FindTypeBySimpleName("Input");
                    _mousePosition = type?.GetProperty("mousePosition", BindingFlags.Public | BindingFlags.Static);
                    try
                    {
                        var getter = _mousePosition?.GetGetMethod();
                        if (getter != null) _readMousePosition = (Func<Vector3>)getter.CreateDelegate(typeof(Func<Vector3>));
                    }
                    catch { }
                }
                if (_readMousePosition != null)
                {
                    try
                    {
                        var point = _readMousePosition();
                        return new Vector2(point.x, ReadScreenHeight() - point.y);
                    }
                    catch { }
                }
                var raw = _mousePosition?.GetValue(null);
                if (raw is Vector3 p)
                {
                    return new Vector2(p.x, ReadScreenHeight() - p.y);
                }
            }
            catch { }
            return Stage.inst.touchPosition;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ReadScreenHeight() => Screen.height;

        private void WarnOnce(Exception e)
        {
            if (_warned) return;
            _warned = true;
            SdkLog.Warn("CombatOdds", "玩家原生头顶信息条显示失败: " + e.Message);
        }
    }
}
