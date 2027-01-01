using System.Collections.Generic;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace CesiumLoader.SDK.Mods
{
    public abstract class ModBase
    {
        public TestConfig Config { get; set; } = new();
        public TestLog Log { get; } = new();
        public abstract string Name { get; }
        public abstract string Version { get; }
        public abstract string Author { get; }
        public abstract string Description { get; }
        public virtual void OnInitialize() { }
        public virtual void OnUpdate() { }
        public virtual void OnConfigChanged() { }
        public virtual void OnUnload() { }
        public static void Run(ModBase mod) => mod.OnInitialize();
    }
    public sealed class TestConfig
    {
        private readonly Dictionary<string, object> _values = new();
        public int SaveCount, LoadCount;
        public bool Has(string key) => _values.ContainsKey(key);
        public void Set(string key, object value) => _values[key] = value;
        public bool GetBool(string key, bool fallback) => _values.TryGetValue(key, out var value) ? (bool)value : fallback;
        public int GetInt(string key, int fallback) => _values.TryGetValue(key, out var value) ? (int)value : fallback;
        public string GetString(string key, string fallback) => _values.TryGetValue(key, out var value) ? (string)value : fallback;
        public void Save() => SaveCount++;
        public bool SaveIfDirty() { SaveCount++; return true; }
        public void Load() => LoadCount++;
    }
    public sealed class TestLog
    {
        public readonly List<string> InfoMessages = new();
        public readonly List<string> Warnings = new();
        public void Info(string message) => InfoMessages.Add(message);
        public void Warn(string message) => Warnings.Add(message);
    }
    public static class ModCallbackGuard
    {
        public static void Run(string tag, System.Action action)
        {
            try { action(); }
            catch { }
        }
    }
}
namespace CesiumLoader.SDK.Manifests
{
    public enum ModPermission { GameActions }
    public static class Permissions
    {
        public static bool Allowed = true;
        public static int Checks;
        public static bool Require(ModPermission permission, string action)
        {
            Assert.Equal(ModPermission.GameActions, permission);
            Assert.Equal("AutoThanksMod.SendShortChat", action);
            Checks++;
            return Allowed;
        }
    }
}
namespace Tools
{
    public static class SimpleSingletonProvider<T> { public static T inst; }
    public sealed class ReadOnlyReactiveProperty<T>
    {
        public T Value { get; private set; }
        public ReadOnlyReactiveProperty(T initial) => Value = initial;
        public void SetValue(T value) => Value = value;
    }
}
namespace CesiumLoader.SDK.Networking
{
    public static class RpcCallbackHub
    {
        public static System.IDisposable Subscribe<TRpc, TModel>(System.Action<TModel, int, bool> observer, string label = null)
            where TRpc : class
            where TModel : class
        {
            var rpc = Core.MonoSingletonProvider<Core.Net.NetManager>.inst?.RPC?.SayPhraseNotifyS2C;
            if (rpc == null || rpc.OnSayPhraseNotifyS2CServerCallBackAsync == null || observer == null)
                return Noop.Instance;

            var original = rpc.OnSayPhraseNotifyS2CServerCallBackAsync;
            Core.Net.SayPhraseNotifyS2CRPC.OnSayPhraseNotifyS2CServerDelegate wrapped = (model, errId, isDispatch) =>
            {
                CesiumLoader.SDK.Mods.ModCallbackGuard.Run(label ?? "RPCHUB", () =>
                {
                    if (model is TModel typed) observer(typed, errId, isDispatch);
                });
                return original(model, errId, isDispatch);
            };
            rpc.OnSayPhraseNotifyS2CServerCallBackAsync = wrapped;
            return new Sub(rpc, original, wrapped);
        }

        public static void EnsureAllHooked() { }

        private sealed class Sub : System.IDisposable
        {
            private Core.Net.SayPhraseNotifyS2CRPC _rpc;
            private readonly Core.Net.SayPhraseNotifyS2CRPC.OnSayPhraseNotifyS2CServerDelegate _original;
            private readonly Core.Net.SayPhraseNotifyS2CRPC.OnSayPhraseNotifyS2CServerDelegate _wrapped;

            public Sub(
                Core.Net.SayPhraseNotifyS2CRPC rpc,
                Core.Net.SayPhraseNotifyS2CRPC.OnSayPhraseNotifyS2CServerDelegate original,
                Core.Net.SayPhraseNotifyS2CRPC.OnSayPhraseNotifyS2CServerDelegate wrapped)
            {
                _rpc = rpc;
                _original = original;
                _wrapped = wrapped;
            }

            public void Dispose()
            {
                if (_rpc != null && ReferenceEquals(_rpc.OnSayPhraseNotifyS2CServerCallBackAsync, _wrapped))
                    _rpc.OnSayPhraseNotifyS2CServerCallBackAsync = _original;
                _rpc = null;
            }
        }

        private sealed class Noop : System.IDisposable
        {
            public static readonly Noop Instance = new Noop();
            public void Dispose() { }
        }
    }
}
namespace Core.Unit
{
    public sealed class BattleProperty
    {
        public readonly Tools.ReadOnlyReactiveProperty<bool> Online = new(true);
    }
}
namespace Core
{
    public static class MonoSingletonProvider<T> { public static T inst; }
}
namespace Core.Scene
{
    public enum SceneType { Battle, Home }
    public sealed class SceneValue { public SceneType Value = SceneType.Battle; }
    public sealed class SceneManager { public SceneValue currentType = new(); }
}
namespace party.model
{
    public sealed class TriggerPhrase
    {
        public static class Types { public enum Type { None, TransferGold, GiveCard, CureFriend } }
        public Types.Type TriggerType;
        public long ActivePlayerId, PassivePlayerId;
    }
}
namespace party.protocol
{
    public sealed class SayPhraseNotifyS2C { public party.model.TriggerPhrase Phrase; }
}
namespace Core.Net
{
    public sealed class SayPhraseNotifyS2CRPC
    {
        public delegate object OnSayPhraseNotifyS2CServerDelegate(party.protocol.SayPhraseNotifyS2C model, int errId, bool isDispatch);
        public OnSayPhraseNotifyS2CServerDelegate OnSayPhraseNotifyS2CServerCallBackAsync;
    }
    public sealed class RPCManager { public SayPhraseNotifyS2CRPC SayPhraseNotifyS2C = new(); }
    public sealed class NetManager { public RPCManager RPC = new(); }
}
namespace GameLogic
{
    public enum RoomStateType { WAITING, RUNNING, SETTLEMENT }
    public sealed class RoomPlayer { public long Id, TeamId; }
    public sealed class BattlePlayerData
    {
        public RoomPlayer player;
        public Core.Unit.BattleProperty Property = new();
    }
    public sealed class RoomInfo { }
    public sealed class RoomController { public RoomStateType roomStateType = RoomStateType.RUNNING; }
    public sealed class RoomLogic
    {
        public bool IsInRoom = true;
        public RoomInfo curRoomInfo = new();
        public RoomController roomController = new();
    }
    public sealed class AccountLogic
    {
        public long Id = 1;
        public long GetPlayerID() => Id;
    }
    public sealed class BattleLogic
    {
        public bool clientFinishReady = true;
        public readonly Dictionary<long, BattlePlayerData> Players = new()
        {
            [1] = new() { player = new RoomPlayer { Id = 1, TeamId = 10 } },
            [2] = new() { player = new RoomPlayer { Id = 2, TeamId = 10 } },
            [3] = new() { player = new RoomPlayer { Id = 3, TeamId = 10 } }
        };
        public BattlePlayerData GetPlayerDataById(long id) => Players.TryGetValue(id, out var player) ? player : null;
    }
    public enum MessageType { SHORTINFO }
    public sealed class BattleMessage
    {
        public readonly MessageType Type;
        public readonly BattlePlayerData Self;
        public readonly int ChatId;
        public BattleMessage(MessageType type, BattlePlayerData self, int chatId) { Type = type; Self = self; ChatId = chatId; }
    }
    public sealed class MessageSignal
    {
        public readonly List<BattleMessage> Messages = new();
        public void Dispatch(BattleMessage message) => Messages.Add(message);
    }
    public sealed class CommunicateSignal { public MessageSignal battleMessage = new(); }
    public sealed class CommunicateLogic
    {
        public readonly List<int> ChatRequests = new();
        public CommunicateSignal Signal = new();
        public object RequestRoomShortChatC2S(int chatId) { ChatRequests.Add(chatId); return new object(); }
    }
    public sealed class ReplaySession { public bool IsReplay; }
    public sealed class ReplayLogic { public ReplaySession Session = new(); }
    public sealed class WatchLogic
    {
        public bool Watching;
        public bool PlayerIsWatcher() => Watching;
    }
    public sealed class GameLogicManager
    {
        public RoomLogic room = new();
        public AccountLogic account = new();
        public BattleLogic battle = new();
        public CommunicateLogic communicate = new();
        public ReplayLogic replay = new();
        public WatchLogic watch = new();
        public readonly HashSet<long> lockExpressionPlayerID = new();
    }
}
namespace UI
{
    public sealed class BattleSettlementPanel { }
    public sealed class UIManager { public object currentPanel = new BattleSettlementPanel(); }
}
namespace AutoThanksMod
{
    // 说明写入由真实 ModConfig/SDK 覆盖; 这个生命周期测试只验证初始化的默认值与保存时机,
    // 因此把 Apply 换成不触碰配置的占位实现。
    internal static class AutoThanksConfigDocs
    {
        internal static bool Apply(CesiumLoader.SDK.Mods.TestConfig config) => false;
    }

    // The UI/event implementation is tested by the separate IntegrationTests project.
    // This recorder isolates ModEntry's real lifecycle guards from its rendering dependency.
    internal sealed class SettlementLikes
    {
        internal int ResetCount;
        internal readonly List<(UI.BattleSettlementPanel Panel, GameLogic.BattleLogic Battle, long Account, long Ticks, int Interval, System.Func<long, bool> ShouldSkip)> Calls = new();
        internal bool Tick(UI.BattleSettlementPanel panel, GameLogic.BattleLogic battle, long accountId,
            long nowTicks, int intervalMilliseconds, out long target, System.Func<long, bool> shouldSkip = null)
        {
            Calls.Add((panel, battle, accountId, nowTicks, intervalMilliseconds, shouldSkip));
            target = 2;
            return true;
        }
        internal void Reset() => ResetCount++;
    }

    internal sealed class InBattleLikeControls
    {
        internal bool HasActiveUi;
        internal int ResetCount;
        internal readonly List<(long Account, bool ShowLikeToggle, bool SkipMuted, bool SkipOffline, bool AllowOpenProfile)> Ticks = new();
        internal readonly List<int> ExternalTips = new();
        internal void Tick(
            GameLogic.GameLogicManager gm,
            UI.UIManager uiManager,
            long accountId,
            LikeExclusionPolicy exclusions,
            bool showLikeToggle,
            bool skipMutedPlayers,
            bool skipOfflinePlayers,
            bool allowOpenProfileInEscMenu,
            System.Action<string> onInfo,
            System.Action<string> onWarn)
        {
            Ticks.Add((accountId, showLikeToggle, skipMutedPlayers, skipOfflinePlayers, allowOpenProfileInEscMenu));
        }
        internal void ShowExternalTip(UI.UIManager uiManager, int tipKind) => ExternalTips.Add(tipKind);
        internal void Reset() => ResetCount++;
    }
}
