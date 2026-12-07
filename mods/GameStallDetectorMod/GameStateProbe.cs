using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using CesiumLoader.SDK.Engine;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.UserInterface;
using Core.Net;
using Cysharp.Threading.Tasks;
using GameLogic;
using Tools;
using UI;
using UnityEngine;

namespace GameStallDetectorMod
{
    /// <summary>
    /// 只读游戏状态探针与 Unity/UniTask 异常捕获桥。
    /// 所有 Unity ECall 与外部事件挂钩都隔离在 NoInlining 私有方法内，外层 try/catch 兜底，
    /// 确保在热更环境与离线单测中都不会抛出未处理异常或触发 JIT 崩溃。
    /// </summary>
    internal sealed class GameStateProbe
    {
        private const int MaxPushPreview = 12;
        private const int MaxPendingPreview = 10;

        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private FieldInfo _rpcLockField;
        private FieldInfo _rpcPushListField;
        private FieldInfo _rpcReconnectListField;
        private FieldInfo _rpcCallbackDictField;
        private FieldInfo _netReconnectingField;
        private FieldInfo _opTimerDictField;
        private bool _reflectionInitialized;

        // OnPushRPCMsgData 成员缓存
        private Type _pushItemType;
        private PropertyInfo _pushCmdProp;
        private PropertyInfo _pushDownSnProp;
        private PropertyInfo _pushUpSnProp;
        private PropertyInfo _pushErrProp;

        // RPCAsyncResult 成员缓存
        private FieldInfo _resCmdField;
        private FieldInfo _resUpSnField;
        private FieldInfo _resCompletedField;
        private FieldInfo _resTimeOutField;
        private FieldInfo _resSendTimeField;

        private Action<string, string, string> _onExceptionCaptured;
        private Action<string, string> _onDebugLogCaptured;
        private bool _captureAllUnityLogs;
        private bool _unityLogHooked;
        private bool _uniTaskHooked;
        private MethodInfo _uniTaskAddMethod;
        private MethodInfo _uniTaskRemoveMethod;
        private Action<Exception> _uniTaskHandler;

        public void InstallExceptionHooks(
            Action<string, string, string> onExceptionCaptured,
            Action<string, string> onDebugLogCaptured = null,
            bool captureAllUnityLogs = false)
        {
            _onExceptionCaptured = onExceptionCaptured;
            _onDebugLogCaptured = onDebugLogCaptured;
            _captureAllUnityLogs = captureAllUnityLogs;
            if (!_unityLogHooked)
            {
                try
                {
                    RawSubscribeUnityLog();
                    _unityLogHooked = true;
                }
                catch { }
            }

            if (!_uniTaskHooked)
            {
                try
                {
                    RawSubscribeUniTask();
                }
                catch { }
            }
        }

        public void UninstallExceptionHooks()
        {
            if (_unityLogHooked)
            {
                try { RawUnsubscribeUnityLog(); }
                catch { }
                _unityLogHooked = false;
            }

            if (_uniTaskHooked)
            {
                try { RawUnsubscribeUniTask(); }
                catch { }
                _uniTaskHooked = false;
                _uniTaskAddMethod = null;
                _uniTaskRemoveMethod = null;
                _uniTaskHandler = null;
            }

            _onExceptionCaptured = null;
            _onDebugLogCaptured = null;
            _captureAllUnityLogs = false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RawSubscribeUnityLog()
        {
            Application.logMessageReceivedThreaded += HandleUnityLog;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RawUnsubscribeUnityLog()
        {
            Application.logMessageReceivedThreaded -= HandleUnityLog;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RawSubscribeUniTask()
        {
            var t = typeof(UniTaskScheduler);
            var addMethod = t.GetMethod("add_UnobservedTaskException", AnyStatic);
            if (addMethod == null) return;
            _uniTaskAddMethod = addMethod;
            _uniTaskRemoveMethod = t.GetMethod("remove_UnobservedTaskException", AnyStatic);
            _uniTaskHandler = HandleUniTaskException;
            _uniTaskAddMethod.Invoke(null, new object[] { _uniTaskHandler });
            _uniTaskHooked = true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void RawUnsubscribeUniTask()
        {
            if (_uniTaskRemoveMethod != null && _uniTaskHandler != null)
                _uniTaskRemoveMethod.Invoke(null, new object[] { _uniTaskHandler });
        }

        [ThreadStatic]
        private static bool _inLogCallback;

        private void HandleUnityLog(string condition, string stackTrace, LogType type)
        {
            // 防重入守卫：确保任何日志回调内部绝不会形成递归死循环
            if (_inLogCallback) return;
            _inLogCallback = true;
            try
            {
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                {
                    var cb = _onExceptionCaptured;
                    if (cb != null)
                        cb("Unity." + type, condition ?? "", stackTrace ?? "");
                    return;
                }

                if (_captureAllUnityLogs && (type == LogType.Log || type == LogType.Warning))
                {
                    var dbg = _onDebugLogCaptured;
                    if (dbg != null)
                        dbg("Unity." + type, condition ?? "");
                }
            }
            catch { }
            finally
            {
                _inLogCallback = false;
            }
        }

        private void HandleUniTaskException(Exception ex)
        {
            if (ex == null) return;
            var cb = _onExceptionCaptured;
            if (cb == null) return;
            try
            {
                cb("UniTask", ex.GetType().Name + ": " + ex.Message, ex.StackTrace ?? ex.ToString());
            }
            catch { }
        }

        public GameRuntimeSnapshot Capture(bool includeTopUi)
        {
            var snap = new GameRuntimeSnapshot
            {
                UtcNow = DateTime.UtcNow,
                TimeScale = SafeGetTimeScale(),
            };

            EnsureReflection();
            CaptureMatchAndGameplay(snap);
            CaptureNetAndRpcQueues(snap);
            CaptureOperationTimers(snap);

            if (includeTopUi)
                snap.TopUiSummary = CaptureTopUiSummary();

            return snap;
        }

        private void EnsureReflection()
        {
            if (_reflectionInitialized) return;
            _reflectionInitialized = true;

            try
            {
                var rpcType = typeof(RPCMsgManager);
                _rpcLockField = rpcType.GetField("_lockObj", AnyInstance);
                _rpcPushListField = rpcType.GetField("_OnPushRPCMsg", AnyInstance);
                _rpcReconnectListField = rpcType.GetField("_ReconnectCacheRPCMsg", AnyInstance);
                _rpcCallbackDictField = rpcType.GetField("callBackList", AnyInstance);
            }
            catch { }

            try
            {
                var netType = typeof(NetManager);
                _netReconnectingField = netType.GetField("_Reconnecting", AnyInstance);
            }
            catch { }

            try
            {
                var opType = typeof(OperationTimer);
                _opTimerDictField = opType.GetField("timerDict", AnyStatic);
            }
            catch { }

            try
            {
                var resType = typeof(RPCAsyncResult);
                _resCmdField = resType.GetField("CMDID", AnyInstance);
                _resUpSnField = resType.GetField("UPSN", AnyInstance);
                _resCompletedField = resType.GetField("isCompleted", AnyInstance);
                _resTimeOutField = resType.GetField("isTimeOut", AnyInstance);
                _resSendTimeField = resType.GetField("sendTime", AnyInstance);
            }
            catch { }
        }

        private void CaptureMatchAndGameplay(GameRuntimeSnapshot snap)
        {
            try
            {
                Players.MatchInfo match;
                if (Players.TryGetMatch(out match))
                {
                    snap.InMatch = true;
                    snap.RoomId = match.RoomId;
                    snap.MapType = match.MapType;
                    snap.IsPve = match.IsPve;
                }
            }
            catch { }

            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (gm == null) return;

                try
                {
                    var selfData = gm.battle != null ? gm.battle.GetSelfPlayerData() : null;
                    if (selfData != null && selfData.player != null)
                    {
                        snap.SelfPlayerId = selfData.player.Id;
                        snap.SelfPlayerNick = Players.Nick(snap.SelfPlayerId) ?? "";
                    }
                }
                catch { }

                try
                {
                    if (gm.battle != null)
                    {
                        snap.CurPlayerId = gm.battle.curPlayerId;
                        if (snap.CurPlayerId > 0)
                            snap.CurPlayerNick = Players.Nick(snap.CurPlayerId) ?? "";
                    }
                }
                catch { }

                try
                {
                    if (gm.action != null)
                    {
                        snap.PlayerAction = gm.action.playerAction.ToString();
                        snap.ThrowDiceSn = gm.action.throwDiceSn;
                        snap.CardSn = gm.action.CardSN;
                    }
                }
                catch { }

                try
                {
                    if (gm.fight != null)
                    {
                        snap.FightStatus = gm.fight.fightStatus;
                        snap.FightType = gm.fight.fightType.ToString();
                    }
                }
                catch { }

                try
                {
                    snap.BattlePhase = GameEvents.CurrentBattlePhase.ToString();
                }
                catch { }
            }
            catch { }
        }

        private void CaptureNetAndRpcQueues(GameRuntimeSnapshot snap)
        {
            try
            {
                if (!MonoSingletonProvider<NetManager>.hasInstance) return;
                var net = MonoSingletonProvider<NetManager>.inst;
                if (net == null) return;

                snap.NetAvailable = true;
                try { snap.IsConnected = net.IsConnected; } catch { }
                try { snap.PingState = NetManager.currentPingState.ToString(); } catch { }
                try
                {
                    if (_netReconnectingField != null)
                    {
                        object v = _netReconnectingField.GetValue(net);
                        if (v is bool b) snap.IsReconnecting = b;
                    }
                }
                catch { }

                var rpc = net.RPC;
                if (rpc == null) return;

                // 读取推送队列：锁内只做微秒级引用浅拷贝，释放锁后再反射解析，绝不长时间占用游戏网络锁
                object[] pushRawCopy = null;
                int pushCopyLen = 0;
                int pushTotal = 0;
                int reconnectTotal = 0;
                object lockObj = _rpcLockField != null ? _rpcLockField.GetValue(rpc) : null;
                if (lockObj != null)
                {
                    lock (lockObj)
                    {
                        CopyPushRefsLocked(rpc, out pushRawCopy, out pushCopyLen, out pushTotal, out reconnectTotal);
                    }
                }
                else
                {
                    CopyPushRefsLocked(rpc, out pushRawCopy, out pushCopyLen, out pushTotal, out reconnectTotal);
                }

                snap.PushQueueCount = pushTotal;
                snap.ReconnectCacheCount = reconnectTotal;
                if (pushRawCopy != null)
                {
                    for (int i = 0; i < pushCopyLen; i++)
                    {
                        var item = ReadPushItem(pushRawCopy[i]);
                        if (item != null)
                        {
                            if (i == 0) snap.PushQueueHead = item;
                            snap.PushQueuePreview.Add(item);
                        }
                    }
                }

                // 读取上行回调表 callBackList
                if (_rpcCallbackDictField != null)
                {
                    var dict = _rpcCallbackDictField.GetValue(rpc) as IDictionary;
                    if (dict != null)
                    {
                        snap.PendingCallCount = dict.Count;
                        int count = 0;
                        foreach (DictionaryEntry entry in dict)
                        {
                            if (count >= MaxPendingPreview) break;
                            var p = ReadPendingRpc(entry.Key, entry.Value);
                            if (p != null)
                            {
                                snap.PendingCalls.Add(p);
                                count++;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void CopyPushRefsLocked(
            RPCMsgManager rpc,
            out object[] copy,
            out int copyLen,
            out int totalCount,
            out int reconnectCount)
        {
            copy = null;
            copyLen = 0;
            totalCount = 0;
            reconnectCount = 0;

            if (_rpcPushListField != null)
            {
                var list = _rpcPushListField.GetValue(rpc) as IList;
                if (list != null)
                {
                    totalCount = list.Count;
                    int limit = Math.Min(totalCount, MaxPushPreview);
                    if (limit > 0)
                    {
                        copy = new object[limit];
                        for (int i = 0; i < limit; i++)
                            copy[i] = list[i];
                        copyLen = limit;
                    }
                }
            }

            if (_rpcReconnectListField != null)
            {
                var rlist = _rpcReconnectListField.GetValue(rpc) as IList;
                if (rlist != null) reconnectCount = rlist.Count;
            }
        }

        private PushQueueEntrySnapshot ReadPushItem(object raw)
        {
            if (raw == null) return null;
            try
            {
                var t = raw.GetType();
                if (_pushItemType != t)
                {
                    _pushItemType = t;
                    _pushCmdProp = t.GetProperty("CMDID", AnyInstance);
                    _pushDownSnProp = t.GetProperty("DOWNSN", AnyInstance);
                    _pushUpSnProp = t.GetProperty("UPSN", AnyInstance);
                    _pushErrProp = t.GetProperty("errId", AnyInstance);
                }

                return new PushQueueEntrySnapshot
                {
                    CmdId = _pushCmdProp != null ? Convert.ToInt32(_pushCmdProp.GetValue(raw, null)) : 0,
                    DownSn = _pushDownSnProp != null ? Convert.ToInt64(_pushDownSnProp.GetValue(raw, null)) : 0,
                    UpSn = _pushUpSnProp != null ? Convert.ToInt64(_pushUpSnProp.GetValue(raw, null)) : 0,
                    ErrId = _pushErrProp != null ? Convert.ToInt32(_pushErrProp.GetValue(raw, null)) : 0,
                };
            }
            catch
            {
                return null;
            }
        }

        private PendingRpcSnapshot ReadPendingRpc(object keyObj, object valObj)
        {
            if (valObj == null) return null;
            try
            {
                long upsn = keyObj != null ? Convert.ToInt64(keyObj) : 0;
                if (_resUpSnField != null)
                {
                    object v = _resUpSnField.GetValue(valObj);
                    if (v != null) upsn = Convert.ToInt64(v);
                }

                int cmd = _resCmdField != null ? Convert.ToInt32(_resCmdField.GetValue(valObj)) : 0;
                bool completed = _resCompletedField != null && Convert.ToBoolean(_resCompletedField.GetValue(valObj));
                bool timedOut = _resTimeOutField != null && Convert.ToBoolean(_resTimeOutField.GetValue(valObj));
                long sendTime = _resSendTimeField != null ? Convert.ToInt64(_resSendTimeField.GetValue(valObj)) : 0;

                return new PendingRpcSnapshot
                {
                    CmdId = cmd,
                    UpSn = upsn,
                    IsCompleted = completed,
                    IsTimeOut = timedOut,
                    SendTimeRaw = sendTime,
                };
            }
            catch
            {
                return null;
            }
        }

        private void CaptureOperationTimers(GameRuntimeSnapshot snap)
        {
            try
            {
                if (_opTimerDictField == null) return;
                var dict = _opTimerDictField.GetValue(null) as IDictionary;
                if (dict == null || dict.Count == 0)
                {
                    snap.ActiveTimerCount = 0;
                    snap.ActiveTimerSummary = "";
                    return;
                }

                var sb = new StringBuilder();
                int active = 0;
                foreach (DictionaryEntry kv in dict)
                {
                    active++;
                    if (active <= 4)
                    {
                        if (sb.Length > 0) sb.Append(", ");
                        sb.Append("sn=").Append(kv.Key);
                    }
                }
                snap.ActiveTimerCount = active;
                snap.ActiveTimerSummary = sb.Length > 0 ? "(" + sb + ")" : "";
            }
            catch { }
        }

        private static string CaptureTopUiSummary()
        {
            var names = new List<string>();
            try
            {
                if (SimpleSingletonProvider<UIManager>.hasInstance)
                {
                    var ui = SimpleSingletonProvider<UIManager>.inst;
                    if (ui != null && ui.propUpWindows != null)
                    {
                        foreach (var w in ui.propUpWindows)
                        {
                            if (w != null) names.Add(w.GetType().Name);
                            if (names.Count >= 6) break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                var tree = FairyGuiHelper.InspectTree(maxDepth: 2, maxNodes: 24);
                if (tree != null && tree.Roots != null)
                {
                    for (int i = 0; i < tree.Roots.Count && names.Count < 14; i++)
                    {
                        var n = tree.Roots[i];
                        if (n != null && n.Visible && !string.IsNullOrEmpty(n.Name))
                        {
                            string tag = "FGUI:" + n.Name;
                            if (!names.Contains(tag)) names.Add(tag);
                        }
                    }
                }
            }
            catch { }

            return names.Count > 0 ? string.Join(" | ", names.ToArray()) : "";
        }

        private static float SafeGetTimeScale()
        {
            try
            {
                float ts = UnityTime.TimeScale;
                return ts > 0f ? ts : 1f;
            }
            catch
            {
                return 1f;
            }
        }
    }
}
