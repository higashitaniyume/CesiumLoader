using System;
using CesiumLoader.SDK.Gameplay;

namespace AstralParty.Toys.MCP.Mod.Bridge
{
    /// <summary>
    /// 倒计时 / 棋盘 / 用牌窗口的桥接探针：直接复用 SDK 的 <see cref="GameOperationProbe"/>。
    /// 全部只在主线程调用。
    /// </summary>
    internal static class GameProbe
    {
        public static bool Available => GameOperationProbe.IsOperationTimerAvailable;

        public static long RemainingMs(long sn) => GameOperationProbe.GetRemainingMs(sn);

        public static long[] ActiveOperationSns() => GameOperationProbe.GetActiveOperationSns();

        public static void CancelOperationTimer(long sn) => GameOperationProbe.CancelOperationTimer(sn);

        public static bool TryReadCardWindow(out long cardSn, out int[] usableCards, out bool notMove)
            => GameOperationProbe.TryReadCardWindow(out cardSn, out usableCards, out notMove);

        public static int[] SelfMoveTargets() => GameOperationProbe.GetMovableLandIds();

        public static bool TrySelfFightCards(out int[] cardUids, out int[] costs, out int residueCost, out bool isAttacker)
            => GameOperationProbe.TryGetFightCards(out cardUids, out costs, out residueCost, out isAttacker);

        public static bool TrySelfPursuitMonsters(out long[] monsterIds)
            => GameOperationProbe.TryGetPursuitMonsters(out monsterIds);

        public static bool TryBatteryTargets(Func<long, bool> isCandidate, out long[] playerIds)
            => GameOperationProbe.TryGetBatteryTargets(isCandidate, out playerIds);

        public static bool TrySelfGambleHall(out bool inHall, out bool canAct)
            => GameOperationProbe.TryGetGambleHallState(out inHall, out canAct);

        public static bool TrySelfLottery(out int numbLimit, out int[] ownedNumbers)
            => GameOperationProbe.TryGetLotteryState(out numbLimit, out ownedNumbers);

        public static bool TrySelfPursuitPlayers(out long[] playerIds)
            => GameOperationProbe.TryGetPursuitPlayers(out playerIds);

        public static bool TrySelfAssistVote(out int rightId, out int leftId, out int centerId)
            => GameOperationProbe.TryGetAssistVoteSlots(out rightId, out leftId, out centerId);

        public static string SelfStandLand() => GameOperationProbe.GetStandLandKind();
    }
}
