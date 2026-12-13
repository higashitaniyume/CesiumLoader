using System.Collections.Generic;

namespace CombatOddsMod
{
    /// <summary>服务器冷却消息与查询策略的纯函数规则(无游戏/SDK 依赖, 可离线单测)。</summary>
    internal static class SkillCooldownRules
    {
        internal const int MaxPlausible = 30;
        internal const int GuideMapType = 2;
        internal const int TutorialMapType = 10;
        internal const long QueryBatchIntervalMs = 200;
        internal const long EmptyWatchRetryIntervalMs = 500;
        internal const int MaxEmptyWatchRetries = 20;

        internal static int Clamp(int remaining)
        {
            return remaining < 0 ? 0 : remaining;
        }

        /// <summary>
        /// 服务器给的是可显示的真实剩余冷却。实测决赛轮会给每名玩家推送 98,
        /// 那是结束标记而不是冷却回合, 超出这个范围的数值一律不显示。
        /// </summary>
        internal static bool IsPlausible(int remaining)
        {
            return remaining >= 0 && remaining <= MaxPlausible;
        }

        /// <summary>是否为本地新手引导/教学模式（MapType=2/10，无服务器对局房间）。</summary>
        internal static bool IsOfflineTutorialMap(int mapType)
        {
            return mapType == GuideMapType || mapType == TutorialMapType;
        }

        /// <summary>
        /// 是否允许向服务器发 <c>GetHeroInfoC2S</c>（口径对齐游戏原版 <c>BattlePlayerInfoWindow.IsVailGetInfo</c>）：
        /// 仅限联机进行中房间（含实时观战），排除本地回放、单机教学局（MapType=2/10）及非运行态房间。
        /// </summary>
        internal static bool CanQueryServer(bool isReplay, bool isRunningRoom, int mapType)
        {
            if (isReplay) return false;
            if (IsOfflineTutorialMap(mapType)) return false;
            return isRunningRoom;
        }

        /// <summary>
        /// 观战刚进入时玩家列表或房间状态可能尚未就绪，或首轮只拿到部分玩家数据；
        /// 在尚未集齐全部目标玩家的服务器 CD 前按间隔补查，并设最大重试上限确保收敛。
        /// </summary>
        internal static bool ShouldRetryWatchQuery(
            bool isLiveWatcher,
            bool canQuery,
            int sessionCount,
            int expectedHeroCount,
            int retryCount,
            long elapsedMs)
        {
            if (!isLiveWatcher || !canQuery) return false;
            if (expectedHeroCount > 0 && sessionCount >= expectedHeroCount) return false;
            if (expectedHeroCount <= 0 && sessionCount > 0) return false;
            if (retryCount >= MaxEmptyWatchRetries) return false;
            return elapsedMs >= EmptyWatchRetryIntervalMs;
        }

        /// <summary>
        /// 构造本批待查询的玩家 ID 列表：优先取 <c>battle.PlayerDatas</c> 里的英雄，
        /// 观战刚进尚未就绪时回退到 <c>RoomInfo.Players</c>；自动过滤 0 并去重。
        /// </summary>
        internal static List<long> ResolveQueryPlayerIds(IEnumerable<long> battleHeroIds, IEnumerable<long> roomPlayerIds)
        {
            var result = new List<long>(4);
            AppendUniqueNonZero(result, battleHeroIds);
            if (result.Count == 0)
            {
                AppendUniqueNonZero(result, roomPlayerIds);
            }
            return result;
        }

        private static void AppendUniqueNonZero(List<long> target, IEnumerable<long> source)
        {
            if (source == null) return;
            foreach (long id in source)
            {
                if (id != 0 && !target.Contains(id))
                {
                    target.Add(id);
                }
            }
        }
    }

    /// <summary>按玩家维护的主动技能剩余冷却(只保存服务器给出的绝对值)。</summary>
    internal sealed class SkillCooldownTable
    {
        private readonly Dictionary<long, int> _remaining = new Dictionary<long, int>();

        internal int Count => _remaining.Count;

        internal void Clear()
        {
            _remaining.Clear();
        }

        internal bool TryGet(long playerId, out int remaining)
        {
            return _remaining.TryGetValue(playerId, out remaining);
        }

        internal void SetExact(long playerId, int remaining)
        {
            _remaining[playerId] = SkillCooldownRules.Clamp(remaining);
        }
    }
}
