using System;
using System.Collections.Generic;

namespace GameStallDetectorMod
{
    public enum StallKind
    {
        None = 0,
        PushQueueBlocked = 1,
        PushQueueHeadSlow = 2,
        PendingRpcTimeout = 3,
        SelfTurnZombie = 4,
        MatchSilence = 5,
        FightStateStuck = 6,
    }

    public sealed class PushQueueEntrySnapshot
    {
        public int CmdId { get; set; }
        public long DownSn { get; set; }
        public long UpSn { get; set; }
        public int ErrId { get; set; }

        public bool SameHeadAs(PushQueueEntrySnapshot other)
        {
            if (other == null) return false;
            return CmdId == other.CmdId && DownSn == other.DownSn && UpSn == other.UpSn;
        }
    }

    public sealed class PendingRpcSnapshot
    {
        public int CmdId { get; set; }
        public long UpSn { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsTimeOut { get; set; }
        public long SendTimeRaw { get; set; }
        public double TrackedSeconds { get; set; }
    }

    public sealed class GameRuntimeSnapshot
    {
        public DateTime UtcNow { get; set; }

        // 对局上下文
        public bool InMatch { get; set; }
        public long RoomId { get; set; }
        public int MapType { get; set; }
        public bool IsPve { get; set; }
        public long SelfPlayerId { get; set; }
        public long CurPlayerId { get; set; }
        public string CurPlayerNick { get; set; } = "";
        public string SelfPlayerNick { get; set; } = "";
        public bool IsSelfTurn => SelfPlayerId > 0 && CurPlayerId == SelfPlayerId;

        // 网络与 RPC 队列
        public bool NetAvailable { get; set; }
        public bool IsConnected { get; set; }
        public bool IsReconnecting { get; set; }
        public string PingState { get; set; } = "";
        public bool PushQueueLockContended { get; set; }
        public int PushQueueCount { get; set; }
        public PushQueueEntrySnapshot PushQueueHead { get; set; }
        public List<PushQueueEntrySnapshot> PushQueuePreview { get; set; } = new List<PushQueueEntrySnapshot>();
        public int ReconnectCacheCount { get; set; }
        public int PendingCallCount { get; set; }
        public List<PendingRpcSnapshot> PendingCalls { get; set; } = new List<PendingRpcSnapshot>();

        // 行动、战斗与操作计时器
        public string PlayerAction { get; set; } = "";
        public long ThrowDiceSn { get; set; }
        public long CardSn { get; set; }
        public bool FightStatus { get; set; }
        public string FightType { get; set; } = "";
        public string BattlePhase { get; set; } = "";
        public int ActiveTimerCount { get; set; }
        public string ActiveTimerSummary { get; set; } = "";

        // 引擎与界面状态
        public float TimeScale { get; set; } = 1f;
        public string TopUiSummary { get; set; } = "";
    }

    public sealed class RecordedGameEvent
    {
        public DateTime UtcTime { get; set; }
        public string Kind { get; set; } = "";
        public string Detail { get; set; } = "";
    }

    public sealed class CapturedExceptionRecord
    {
        public DateTime UtcTime { get; set; }
        public string Source { get; set; } = "";
        public string Message { get; set; } = "";
        public string StackTrace { get; set; } = "";
        public string SuspectOrigin { get; set; } = "";
        public int ActivePushHeadCmdId { get; set; }
        public int ActivePushQueueCount { get; set; }
    }

    public sealed class StallDetectorOptions
    {
        public int PushQueueStallSeconds { get; set; } = GameStallConfigDocs.DefaultPushQueueStallSeconds;
        public int PendingRpcTimeoutSeconds { get; set; } = GameStallConfigDocs.DefaultPendingRpcTimeoutSeconds;
        public int MatchSilenceSeconds { get; set; } = GameStallConfigDocs.DefaultMatchSilenceSeconds;
        public int SelfTurnZombieSeconds { get; set; } = GameStallConfigDocs.DefaultSelfTurnZombieSeconds;
        public int AlertCooldownSeconds { get; set; } = GameStallConfigDocs.DefaultAlertCooldownSeconds;
        public int MaxRecentEvents { get; set; } = GameStallConfigDocs.DefaultMaxRecentEvents;
    }

    public sealed class StallAlert
    {
        public StallKind Kind { get; set; }
        public string Title { get; set; } = "";
        public string Summary { get; set; } = "";
        public double StalledSeconds { get; set; }
        public DateTime UtcTime { get; set; }
        public GameRuntimeSnapshot Snapshot { get; set; }
        public CapturedExceptionRecord CorrelatedException { get; set; }
    }

    public sealed class StallRecovery
    {
        public StallKind PreviousKind { get; set; }
        public double TotalStalledSeconds { get; set; }
        public DateTime UtcTime { get; set; }
    }

    public sealed class StallEvaluationResult
    {
        public List<StallAlert> Alerts { get; } = new List<StallAlert>();
        public List<StallRecovery> Recoveries { get; } = new List<StallRecovery>();
    }
}
