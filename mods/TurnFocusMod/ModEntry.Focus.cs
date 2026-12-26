using System;
using System.IO;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Windowing;
using Core.Net;
using GameLogic;
using party.protocol;
using Tools;

namespace TurnFocusMod
{
    public sealed partial class TurnFocus : ModBase
    {
        private void OnRawAction(RawActionEvent action)
        {
            if (!_enabled || action == null) return;
            if (!TurnFocusPolicy.IsFocusAction(action.Id)) return;
            if (!IsActionOfferReady(action)) return;
            FocusFor(TurnFocusPolicy.ActionName(action.Id), action.PlayerId, action.Sn);
        }

        private void OnActionStart(ActionStartNotifyS2C model, int errId)
        {
            if (errId != 0 || model == null) return;
            FocusFor("回合开始", model.PlayerId);
        }

        /// <summary>
        /// 校验动作 payload 是否对应一次真正需要打开窗口的新询问。
        /// 投票类动作（5309 地图投票 / 5413 筹码争夺）请求与应答共用消息类，
        /// 仅在 Info.Sn == 0 且候选列表非空时客户端才会弹出投票窗口。
        /// </summary>
        private static bool IsActionOfferReady(RawActionEvent action)
        {
            if (action == null) return false;
            if (!TurnFocusPolicy.RequiresVoteOfferPayload(action.Id)) return true;
            if (action.Data == null || action.Data.Length == 0) return false;

            try
            {
                if (action.Id == TurnFocusPolicy.ActionAssistVote)
                {
                    var vote = ByteBuf.ReadObject<VoteC2S>(action.Data);
                    if (vote == null) return false;
                    long answerSn = vote.Info != null ? vote.Info.Sn : 0;
                    int optionCount = vote.VoteIds != null ? vote.VoteIds.Count : 0;
                    return TurnFocusPolicy.IsVoteOffer(answerSn, optionCount);
                }

                if (action.Id == TurnFocusPolicy.ActionRelicContend)
                {
                    var contend = ByteBuf.ReadObject<RelicContendC2S>(action.Data);
                    if (contend == null) return false;
                    long answerSn = contend.Info != null ? contend.Info.Sn : 0;
                    int optionCount = contend.RelicIds != null ? contend.RelicIds.Count : 0;
                    return TurnFocusPolicy.IsVoteOffer(answerSn, optionCount);
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        /// <summary>所有触发点共用: 校验上下文/身份/去重/冷却, 再写一条置前请求。</summary>
        private void FocusFor(string reason, long playerId, long actionSn = 0)
        {
            if (!_enabled) return;

            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (!IsLiveBattle(gm)) return;

                long selfPlayerId = gm.account.GetPlayerID();
                if (!TurnFocusPolicy.IsMyTurn(playerId, selfPlayerId)) return;

                object roomScope = gm.room.curRoomInfo;
                long now = DateTime.UtcNow.Ticks;
                bool available = WindowFocus.IsAvailable;
                bool shouldRequest;
                lock (_focusLock)
                {
                    if (actionSn > 0 && _focusedActionSns.Contains(roomScope, actionSn))
                        return;

                    shouldRequest = TurnFocusPolicy.ShouldRequest(playerId, selfPlayerId, true, false,
                        available, now, _lastRequestTicks, _cooldownSeconds);
                    if (shouldRequest)
                    {
                        _lastRequestTicks = now;
                        if (actionSn > 0) _focusedActionSns.Record(roomScope, actionSn);
                    }
                }

                if (!shouldRequest)
                {
                    if (!available) WarnThrottled("窗口置前通道不可用：" + (WindowFocus.UnavailableReason ?? "原因未知"));
                    return;
                }

                RequestFocus("轮到我" + reason);
            }
            catch (Exception e)
            {
                WarnThrottled("窗口置前执行失败：" + e.Message);
            }
        }

        /// <summary>
        /// 匹配成功触发点: 游戏刚匹配到对局、准备创建房间时置前。
        /// 这条通知到达时房间还没建好, 所以不检查房间状态, 只排除回放/观战。
        /// </summary>
        private void FocusForMatchSuccess()
        {
            if (!_enabled || !_matchSuccessFocus) return;

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    ? SimpleSingletonProvider<GameLogicManager>.inst
                    : null;
                long now = DateTime.UtcNow.Ticks;
                bool available = WindowFocus.IsAvailable;
                bool replayOrWatcher = IsReplayOrWatcher(gm);
                bool shouldRequest;
                lock (_focusLock)
                {
                    shouldRequest = TurnFocusPolicy.ShouldRequestMatchSuccess(_enabled, _matchSuccessFocus,
                        replayOrWatcher, available, now, _lastRequestTicks, _cooldownSeconds);
                    if (shouldRequest) _lastRequestTicks = now;
                }

                if (!shouldRequest)
                {
                    if (!available) WarnThrottled("窗口置前通道不可用：" + (WindowFocus.UnavailableReason ?? "原因未知"));
                    return;
                }

                RequestFocus("匹配成功");
            }
            catch (Exception e)
            {
                WarnThrottled("窗口置前执行失败：" + e.Message);
            }
        }

        /// <summary>
        /// 房间邀请触发点: 好友邀请你加入房间时, 游戏在主界面右上角显示邀请按钮。
        /// 按游戏同一套条件判断按钮会不会出现(不在房间里、不在组队里), 避免在
        /// 按钮本就不显示的场合抢焦点; 回放、观战不触发。
        /// </summary>
        private void FocusForRoomInvite()
        {
            if (!_enabled || !_roomInviteFocus) return;

            try
            {
                var gm = SimpleSingletonProvider<GameLogicManager>.hasInstance
                    ? SimpleSingletonProvider<GameLogicManager>.inst
                    : null;
                long now = DateTime.UtcNow.Ticks;
                bool available = WindowFocus.IsAvailable;
                bool canShow = CanShowInviteSignal(gm);
                bool replayOrWatcher = IsReplayOrWatcher(gm);
                bool shouldRequest;
                lock (_focusLock)
                {
                    shouldRequest = TurnFocusPolicy.ShouldRequestRoomInvite(_enabled, _roomInviteFocus,
                        canShow, replayOrWatcher, available, now, _lastRequestTicks, _cooldownSeconds);
                    if (shouldRequest) _lastRequestTicks = now;
                }

                if (!shouldRequest)
                {
                    if (!available) WarnThrottled("窗口置前通道不可用：" + (WindowFocus.UnavailableReason ?? "原因未知"));
                    return;
                }

                RequestFocus("收到房间邀请");
            }
            catch (Exception e)
            {
                WarnThrottled("窗口置前执行失败：" + e.Message);
            }
        }

        /// <summary>
        /// 房间快捷消息触发点: 匹配成功开房后, 其他玩家发"准备"之类的消息时置前。
        /// 只处理房间等待阶段, 战斗内的快捷消息不抢焦点。
        /// </summary>
        private void FocusForRoomChat(long senderPlayerId, int index)
        {
            if (!_enabled || !_roomChatFocus || senderPlayerId <= 0) return;

            try
            {
                if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return;
                var gm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (!IsRoomWaiting(gm)) return;

                long selfPlayerId = gm.account.GetPlayerID();
                long now = DateTime.UtcNow.Ticks;
                bool available = WindowFocus.IsAvailable;
                bool otherPlayer = TurnFocusPolicy.IsOtherPlayer(senderPlayerId, selfPlayerId);
                bool replayOrWatcher = IsReplayOrWatcher(gm);
                bool shouldRequest;
                lock (_focusLock)
                {
                    shouldRequest = TurnFocusPolicy.ShouldRequestRoomChat(_enabled, _roomChatFocus, true,
                        otherPlayer, replayOrWatcher, available, now, _lastRequestTicks, _cooldownSeconds);
                    if (shouldRequest) _lastRequestTicks = now;
                }

                if (!shouldRequest)
                {
                    if (!available) WarnThrottled("窗口置前通道不可用：" + (WindowFocus.UnavailableReason ?? "原因未知"));
                    return;
                }

                RequestFocus("房间里有人发送快捷消息(Index=" + index + ")");
            }
            catch (Exception e)
            {
                WarnThrottled("窗口置前执行失败：" + e.Message);
            }
        }

    }
}
