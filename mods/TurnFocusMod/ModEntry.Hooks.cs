using System;
using System.IO;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Networking;
using CesiumLoader.SDK.Windowing;
using Core.Net;
using GameLogic;
using party.protocol;
using Tools;

namespace TurnFocusMod
{
    public sealed partial class TurnFocus : ModBase
    {
        /// <summary>
        /// 通过 SDK 的 <see cref="RpcCallbackHub"/> 统一订阅 ActionStartNotifyS2C、房间邀请与房间/组队快捷消息，
        /// 避免直接覆写单槽位 RPC 回调导致与其它模组互相抢占或循环递归。
        /// </summary>
        private void EnsureRpcSubscriptions()
        {
            try
            {
                if (_actionStartSub == null)
                {
                    _actionStartSub = RpcCallbackHub.Subscribe<ActionStartNotifyS2CRPC, ActionStartNotifyS2C>(
                        (model, errId, isDispatch) =>
                        {
                            try { OnActionStart(model, errId); }
                            catch (Exception e) { WarnThrottled("处理行动开始通知失败：" + e.Message); }
                        },
                        "TurnFocusMod/ActionStart");
                }

                if (_inviteSub == null)
                {
                    _inviteSub = RpcCallbackHub.Subscribe<FriendInviteNotifyS2CRPC, FriendInviteNotifyS2C>(
                        (model, errId, isDispatch) =>
                        {
                            try
                            {
                                if (errId == 0 && model != null) FocusForRoomInvite();
                            }
                            catch (Exception e) { WarnThrottled("处理房间邀请失败：" + e.Message); }
                        },
                        "TurnFocusMod/FriendInvite");
                    Log.Info("已挂钩房间邀请通知。");
                }

                if (_roomChatSub == null)
                {
                    _roomChatSub = RpcCallbackHub.Subscribe<RoomShortChatS2CRPC, RoomShortChatS2C>(
                        (model, errId, isDispatch) =>
                        {
                            try
                            {
                                if (errId == 0 && model != null) FocusForRoomChat(model.PlayerId, model.Index);
                            }
                            catch (Exception e) { WarnThrottled("处理房间快捷消息失败：" + e.Message); }
                        },
                        "TurnFocusMod/RoomChat");
                    Log.Info("已挂钩房间快捷消息。");
                }

                if (_teamChatSub == null)
                {
                    _teamChatSub = RpcCallbackHub.Subscribe<MatchTeamChatS2CRPC, MatchTeamChatS2C>(
                        (model, errId, isDispatch) =>
                        {
                            try
                            {
                                if (errId == 0 && model != null) FocusForRoomChat(model.PlayerId, model.Index);
                            }
                            catch (Exception e) { WarnThrottled("处理组队快捷消息失败：" + e.Message); }
                        },
                        "TurnFocusMod/TeamChat");
                    Log.Info("已挂钩组队快捷消息。");
                }

                RpcCallbackHub.EnsureAllHooked();
            }
            catch (Exception e)
            {
                WarnThrottled("安装通知挂钩失败：" + e.Message);
            }
        }

        private static bool IsLiveBattle(GameLogicManager gm)
        {
            if (gm?.room?.curRoomInfo == null || gm.account == null || gm.battle == null) return false;
            if (!gm.room.IsInRoom || gm.room.roomController == null) return false;
            if (gm.room.roomController.roomStateType != RoomStateType.RUNNING) return false;
            if (!gm.battle.clientFinishReady) return false;
            if (gm.battle.PlayerDatas == null || gm.battle.PlayerDatas.Count == 0) return false;

            // 回放与观战不是"轮到玩家操作", 不抢焦点。
            if (IsReplayOrWatcher(gm)) return false;

            return true;
        }

        /// <summary>匹配成功开房后、游戏开始前的房间等待阶段(选人/准备)。</summary>
        private static bool IsRoomWaiting(GameLogicManager gm)
        {
            if (gm?.room?.curRoomInfo == null || gm.account == null) return false;
            if (!gm.room.IsInRoom || gm.room.roomController == null) return false;

            var state = gm.room.roomController.roomStateType;
            return state == RoomStateType.WAIT || state == RoomStateType.CHOICE || state == RoomStateType.READY;
        }

        /// <summary>
        /// 房间邀请的右上角按钮会不会出现: 游戏只在不在房间、也不在组队时显示,
        /// 这里按同样的条件判断, 免得按钮本就不显示时还把窗口拉到前台。
        /// </summary>
        private static bool CanShowInviteSignal(GameLogicManager gm)
        {
            if (gm == null) return false;

            try { if (gm.room != null && gm.room.IsInRoom) return false; }
            catch { }

            try
            {
                if (gm.match != null && gm.match.matchData != null && gm.match.matchData.InTeam) return false;
            }
            catch { }

            return true;
        }

        private static bool IsReplayOrWatcher(GameLogicManager gm)
        {
            if (gm == null) return false;
            try { if (gm.replay != null && gm.replay.Session != null && gm.replay.Session.IsReplay) return true; }
            catch { }
            try { if (gm.watch != null && gm.watch.PlayerIsWatcher()) return true; }
            catch { }

            return false;
        }

        /// <summary>SDK 的匹配成功事件(MatchSuccessS2C 由 SDK 统一包装)。</summary>
        private void OnMatchSuccess(party.model.Room room)
        {
            try { FocusForMatchSuccess(); }
            catch (Exception e) { WarnThrottled("处理匹配成功通知失败：" + e.Message); }
        }

        private void WarnThrottled(string message)
        {
            long now = DateTime.UtcNow.Ticks;
            if (now < _nextWarnTicks) return;
            _nextWarnTicks = now + WarnIntervalTicks;
            Log.Warn(message);
        }

        private void Unhook()
        {
            if (_subscribed)
            {
                _subscribed = false;
                try { GameEvents.RawAction -= OnRawAction; } catch { }
                try { GameEvents.MatchSuccess -= OnMatchSuccess; } catch { }
            }

            try { _actionStartSub?.Dispose(); } catch { }
            try { _roomChatSub?.Dispose(); } catch { }
            try { _teamChatSub?.Dispose(); } catch { }
            try { _inviteSub?.Dispose(); } catch { }

            _actionStartSub = null;
            _roomChatSub = null;
            _teamChatSub = null;
            _inviteSub = null;

            lock (_focusLock)
            {
                _focusedActionSns.Reset();
            }
        }
    }
}
