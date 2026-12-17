using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using GameLogic;
using Tools;

namespace CesiumLoader.SDK.Gameplay
{
    /// <summary>
    /// 局内交互窗口与候选状态的只读探针（同时提供操作倒计时管理）。
    ///
    /// 封装客户端 <c>OperationTimer</c>、<c>ActionLogic</c>、<c>BattleLogic</c>、<c>FightLogic</c>、
    /// <c>RoomInfo</c> 与配表查询，供模组与外部桥接在不直接依赖内部反射细节的情况下读取合法候选。
    /// 必须在主线程调用。
    /// </summary>
    public static class GameOperationProbe
    {
        private static bool _timerInitAttempted;
        private static Type _operationTimerType;
        private static FieldInfo _operationTimeField;
        private static FieldInfo _downtimeField;
        private static FieldInfo _timerDictField;
        private static MethodInfo _getOperateTimerMethod;
        private static MethodInfo _cancelOperateTimerMethod;
        private static MethodInfo _timerGetRemainingMethod;

        private static void EnsureTimerInit()
        {
            if (_timerInitAttempted) return;
            _timerInitAttempted = true;
            try
            {
                // 直接使用编译期 typeof(OperationTimer)，避免两参 Assembly.GetType(..., bool) 在 HybridCLR 下被裁剪。
                _operationTimerType = typeof(OperationTimer);
                const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                _operationTimeField = _operationTimerType.GetField("operationTime", StaticFlags);
                _downtimeField = _operationTimerType.GetField("downtime", StaticFlags);
                _timerDictField = _operationTimerType.GetField("timerDict", StaticFlags)
                                  ?? _operationTimerType.GetField("_timerDict", StaticFlags);
                _getOperateTimerMethod = _operationTimerType.GetMethod("GetOperateTimer", StaticFlags);
                _cancelOperateTimerMethod = _operationTimerType.GetMethod("CancelOperatTimer", StaticFlags);
            }
            catch { }
        }

        /// <summary>操作倒计时探针是否可用（不可用时 <see cref="GetRemainingMs"/> 返回 -1）。</summary>
        public static bool IsOperationTimerAvailable
        {
            get
            {
                EnsureTimerInit();
                return _operationTimerType != null;
            }
        }

        /// <summary>读取指定操作序列号 <paramref name="sn"/> 的剩余倒计时毫秒数（-1 表示无倒计时或不可用）。</summary>
        public static long GetRemainingMs(long sn)
        {
            EnsureTimerInit();
            if (_operationTimerType == null) return -1;

            if (sn != 0 && _getOperateTimerMethod != null)
            {
                try
                {
                    object timer = _getOperateTimerMethod.Invoke(null, new object[] { sn });
                    if (timer != null)
                    {
                        if (_timerGetRemainingMethod == null)
                            _timerGetRemainingMethod = timer.GetType().GetMethod("GetTimeRemaining",
                                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (_timerGetRemainingMethod != null)
                        {
                            object v = _timerGetRemainingMethod.Invoke(timer, null);
                            double sec = Convert.ToDouble(v);
                            if (!double.IsNaN(sec) && sec >= 0) return (long)(sec * 1000.0);
                        }
                    }
                }
                catch { }
            }

            try
            {
                if (_operationTimeField == null || _downtimeField == null) return -1;
                object total = _operationTimeField.GetValue(null);
                object elapsed = _downtimeField.GetValue(null);
                if (total == null || elapsed == null) return -1;
                double t = Convert.ToDouble(total);
                double d = Convert.ToDouble(elapsed);
                if (double.IsNaN(t) || double.IsNaN(d) || t <= 0) return -1;
                double left = t - d;
                if (left < 0) left = 0;
                return (long)(left * 1000.0);
            }
            catch { return -1; }
        }

        /// <summary>读取当前所有处于倒计时中的操作序列号。</summary>
        public static long[] GetActiveOperationSns()
        {
            EnsureTimerInit();
            if (_timerDictField == null) return Array.Empty<long>();
            try
            {
                object dict = _timerDictField.GetValue(null);
                if (dict == null) return Array.Empty<long>();
                var result = new List<long>();
                if (dict is IDictionary idict)
                {
                    foreach (object key in idict.Keys)
                    {
                        if (key is long l) result.Add(l);
                        else
                        {
                            try { result.Add(Convert.ToInt64(key)); } catch { }
                        }
                    }
                    return result.ToArray();
                }
                if (dict is IEnumerable enumerable)
                {
                    foreach (object item in enumerable)
                    {
                        if (item is long l) result.Add(l);
                        else
                        {
                            try { result.Add(Convert.ToInt64(item)); } catch { }
                        }
                    }
                }
                return result.ToArray();
            }
            catch { return Array.Empty<long>(); }
        }

        /// <summary>取消指定操作序列号 <paramref name="sn"/> 的客户端超时自动代答计时器。</summary>
        public static void CancelOperationTimer(long sn)
        {
            EnsureTimerInit();
            if (sn == 0 || _cancelOperateTimerMethod == null) return;
            try { _cancelOperateTimerMethod.Invoke(null, new object[] { sn }); } catch { }
        }

        /// <summary>读取当前行动用牌窗口状态（<c>ActionLogic.CardSN</c> / <c>UsableCards</c> / <c>NotMove</c>）。</summary>
        public static bool TryReadCardWindow(out long cardSn, out int[] usableCards, out bool notMove)
        {
            cardSn = 0;
            usableCards = null;
            notMove = false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var action = gm != null ? gm.action : null;
                if (action == null) return false;

                cardSn = action.CardSN;
                notMove = action.NotMove;
                var usable = action.UsableCards;
                if (usable != null && usable.Count > 0)
                {
                    var list = new List<int>();
                    var e = ((IEnumerable)usable).GetEnumerator();
                    while (e.MoveNext())
                    {
                        try { list.Add(Convert.ToInt32(e.Current)); } catch { }
                    }
                    usableCards = list.ToArray();
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>计算当前角色按棋盘拓扑可移动到的下一步地块 ID 列表；不可读取时返回 null。</summary>
        public static int[] GetMovableLandIds()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (battle == null) return null;

                var selfData = battle.GetSelfPlayerData();
                var ch = selfData != null ? selfData.CharacterInst : null;
                if (ch == null) return null;

                var land = ch.standLand;
                if (land == null) return null;

                var lands = land.CanSelectedLandId(ch.fromLandId);
                if (lands == null) return null;

                var result = new List<int>();
                var e = ((IEnumerable)lands).GetEnumerator();
                while (e.MoveNext())
                {
                    try
                    {
                        int id = Convert.ToInt32(e.Current);
                        if (id != 0) result.Add(id);
                    }
                    catch { }
                }
                return result.ToArray();
            }
            catch { return null; }
        }

        /// <summary>
        /// 获取当前战斗出牌窗口（5035）可用手牌（手牌 <c>Guid</c> 与战斗消耗、剩余点数及是否攻方）。
        /// </summary>
        public static bool TryGetFightCards(out int[] cardUids, out int[] costs, out int residueCost, out bool isAttacker)
        {
            cardUids = null;
            costs = null;
            residueCost = -1;
            isAttacker = false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var fight = gm != null ? gm.fight : null;
                if (fight == null) return false;

                var attacker = fight.attackData;
                var defender = fight.defendData;
                if (attacker == null || defender == null) return false;

                long self = 0;
                try { self = gm.account.GetPlayerID(); } catch { }
                if (self == 0) return false;

                bool iAmAttacker = attacker.PlayerId == self;
                bool iAmDefender = defender.PlayerId == self;
                if (!iAmAttacker && !iAmDefender) return false;
                isAttacker = iAmAttacker;
                residueCost = iAmAttacker ? attacker.Cost : defender.Cost;

                var hand = Players.MyHandCards();
                if (hand == null) return false;

                var uids = new List<int>();
                var cs = new List<int>();
                for (int i = 0; i < hand.Count; i++)
                {
                    var hc = hand[i];
                    if (hc == null) continue;
                    try
                    {
                        var cfg = hc.Config;
                        if (cfg == null) continue;
                        // 与原版 FightWindow.GetVailCard() 一致：攻方仅 Attack，守方包含 Defense 与 Dodge
                        bool matched = iAmAttacker
                            ? cfg.EffectType == EffectType.Attack
                            : (cfg.EffectType == EffectType.Defense || cfg.EffectType == EffectType.Dodge);
                        if (!matched) continue;
                    }
                    catch { continue; }
                    if (hc.Guid == 0) continue;
                    uids.Add(hc.Guid);
                    cs.Add(SafeCardCost(gm, self, hc));
                }
                cardUids = uids.ToArray();
                costs = cs.ToArray();
                return true;
            }
            catch { return false; }
        }

        /// <summary>获取怪物追击窗口（5213）的合法怪物玩家 ID 候选。</summary>
        public static bool TryGetPursuitMonsters(out long[] monsterIds)
        {
            monsterIds = null;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (battle == null) return false;

                var self = battle.GetSelfPlayerData();
                if (self == null) return false;

                var list = battle.PlayerDatas;
                if (list == null) return false;

                var ids = new List<long>();
                for (int i = 0; i < list.Count; i++)
                {
                    var pd = list[i];
                    if (pd == null || pd.player == null) continue;
                    try
                    {
                        if (pd.characterType != CharacterType.Monster) continue;
                        if (pd.Property != null && pd.Property.NotSelect != null && pd.Property.NotSelect.Value) continue;
                        if (pd.Property == null || pd.Property.HP == null || pd.Property.HP.Value <= 0) continue;
                        var inst = pd.CharacterInst;
                        if (inst == null) continue;
                        var land = inst.standLand;
                        if (land == null || land.LandType == LandType.Hospital) continue;
                        if (self.player != null && self.player.TeamId == pd.player.TeamId) continue;
                    }
                    catch { continue; }
                    if (pd.player.Id != 0) ids.Add(pd.player.Id);
                }
                monsterIds = ids.ToArray();
                return true;
            }
            catch { return false; }
        }

        /// <summary>获取炮台选目标窗口（5063）的合法英雄玩家 ID 候选。</summary>
        public static bool TryGetBatteryTargets(Func<long, bool> isCandidate, out long[] playerIds)
        {
            playerIds = null;
            try
            {
                if (isCandidate == null || !SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (battle == null) return false;
                var list = battle.PlayerDatas;
                if (list == null) return false;

                var ids = new List<long>();
                for (int i = 0; i < list.Count; i++)
                {
                    var pd = list[i];
                    if (pd == null || pd.player == null) continue;
                    try
                    {
                        if (pd.characterType != CharacterType.Hero) continue;
                        if (!isCandidate(pd.player.Id)) continue;
                    }
                    catch { continue; }
                    if (pd.player.Id != 0) ids.Add(pd.player.Id);
                }
                playerIds = ids.ToArray();
                return true;
            }
            catch { return false; }
        }

        /// <summary>获取当前玩家在赌场大厅（5083）的参与态与可操作态。</summary>
        public static bool TryGetGambleHallState(out bool inHall, out bool canAct)
        {
            inHall = false;
            canAct = false;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryGetGambleHallStateCore(out inHall, out canAct);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryGetGambleHallStateCore(out bool inHall, out bool canAct)
        {
            inHall = false;
            canAct = false;
            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            if (gm == null) return false;
            var room = gm.room;
            var info = room != null ? room.curRoomInfo : null;
            var hall = info != null ? info.Hall : null;
            if (hall == null || hall.Roles == null) return false;
            var battle = gm.battle;
            var self = battle != null ? battle.GetSelfPlayerData() : null;
            if (self == null || self.player == null) return false;
            long selfId = self.player.Id;
            for (int i = 0; i < hall.Roles.Count; i++)
            {
                var r = hall.Roles[i];
                if (r == null || r.PlayerId != selfId) continue;
                inHall = true;
                canAct = !(r.IsDie || r.GoldLack);
                return true;
            }
            return true;
        }

        /// <summary>获取抽奖窗口（5041）号码上限与自己已占号码。</summary>
        public static bool TryGetLotteryState(out int numberLimit, out int[] ownedNumbers)
        {
            numberLimit = 0;
            ownedNumbers = null;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                int limit = StaticGlobalData.GAME_LAND_LOTTERY_NUMB_LIMIT;
                if (limit <= 0) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                var self = battle != null ? battle.GetSelfPlayerData() : null;
                if (self == null || self.player == null || self.player.Hero == null) return false;
                var map = self.player.Hero.Lotterys;

                var owned = new List<int>();
                if (map != null)
                {
                    for (int n = 1; n <= limit; n++)
                    {
                        bool v;
                        if (map.TryGetValue(n, out v) && v) owned.Add(n);
                    }
                }
                numberLimit = limit;
                ownedNumbers = owned.ToArray();
                return true;
            }
            catch { return false; }
        }

        /// <summary>获取追击地块窗口（5033）的合法敌方英雄玩家 ID 候选。</summary>
        public static bool TryGetPursuitPlayers(out long[] playerIds)
        {
            playerIds = null;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (battle == null) return false;
                var self = battle.GetSelfPlayerData();
                if (self == null || self.player == null) return false;
                var list = battle.PlayerDatas;
                if (list == null) return false;

                var ids = new List<long>();
                for (int i = 0; i < list.Count; i++)
                {
                    var pd = list[i];
                    if (pd == null || pd.player == null) continue;
                    try
                    {
                        if (pd.characterType != CharacterType.Hero) continue;
                        if (pd.player.Id == self.player.Id) continue;
                        if (pd.player.TeamId == self.player.TeamId) continue;
                        if (pd.Property != null && pd.Property.NotSelect != null && pd.Property.NotSelect.Value) continue;
                        if (pd.Property == null || pd.Property.HP == null || pd.Property.HP.Value <= 0) continue;
                        var inst = pd.CharacterInst;
                        if (inst != null)
                        {
                            var land = inst.standLand;
                            if (land != null && land.LandType == LandType.Hospital) continue;
                        }
                    }
                    catch { continue; }
                    if (pd.player.Id != 0) ids.Add(pd.player.Id);
                }
                playerIds = ids.ToArray();
                return true;
            }
            catch { return false; }
        }

        /// <summary>获取助力投票（5309）三路怪物 ID（0 表示当前地图无该路）。</summary>
        public static bool TryGetAssistVoteSlots(out int rightId, out int leftId, out int centerId)
        {
            rightId = 0;
            leftId = 0;
            centerId = 0;
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return false;
                return TryGetAssistVoteSlotsCore(out rightId, out leftId, out centerId);
            }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool TryGetAssistVoteSlotsCore(out int rightId, out int leftId, out int centerId)
        {
            rightId = 0;
            leftId = 0;
            centerId = 0;
            var gm = SimpleSingletonProvider<GameLogicManager>.inst;
            var room = gm != null ? gm.room : null;
            var info = room != null ? room.curRoomInfo : null;
            if (info == null) return false;

            var pve = StaticConfigure.PVEMission;
            var votes = pve != null ? pve.Votes : null;
            if (votes == null || votes.Count == 0) return false;

            int mapId = info.MapId;
            int hit = -1;
            for (int i = 0; i < votes.Count; i++)
            {
                var v = votes[i];
                if (v != null && v.MapId == mapId) { hit = i; break; }
            }
            if (hit < 0) return false;

            rightId = VoteIdAt(votes, hit + 0);
            leftId = VoteIdAt(votes, hit + 1);
            centerId = VoteIdAt(votes, hit + 2);
            return true;
        }

        /// <summary>读取自己当前脚下地块类型：<c>"born"</c> / <c>"fillingStation"</c> / <c>"other"</c>，不可读返回 null。</summary>
        public static string GetStandLandKind()
        {
            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                var battle = gm != null ? gm.battle : null;
                if (battle == null) return null;
                var self = battle.GetSelfPlayerData();
                if (self == null || self.CharacterInst == null) return null;
                var land = self.CharacterInst.standLand;
                if (land == null) return null;
                var t = land.LandType;
                if (t == LandType.Born) return "born";
                if (t == LandType.FillingStation) return "fillingStation";
                return "other";
            }
            catch { return null; }
        }

        private static int VoteIdAt(IList votes, int index)
        {
            try
            {
                if (votes == null || index < 0 || index >= votes.Count) return 0;
                var v = votes[index] as PVEMissionVoteConfigure;
                return v != null ? v.Id : 0;
            }
            catch { return 0; }
        }

        private static int SafeCardCost(GameLogicManager gm, long self, HandCardData hc)
        {
            try
            {
                var card = gm != null ? gm.card : null;
                var actions = card != null ? card.cardActions : null;
                if (actions != null && actions.TryGetValue(hc.CardId, out var act) && act != null)
                    return act.GetCostValue(self, hc);
            }
            catch { }
            try { return hc.BattleCost; } catch { return 0; }
        }
    }
}
