using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Gameplay;
using Google.Protobuf;
using party.model;
using party.protocol;

namespace CesiumLoader.SDK.Testing
{
    /// <summary>
    /// 离线协议与回放事件模拟器：在不启动 Unity 或游戏客户端的单元测试中，
    /// 直接将合成 S2C 消息或真实 <c>.replay</c> 回放帧流喂给 <see cref="GameEvents"/>，
    /// 验证模组订阅的事件处理、状态机与统计口径。
    /// </summary>
    public static class GameEventSimulator
    {
        /// <summary>清空 <see cref="GameEvents"/> 内部去重缓存（商店/筹码 Sn、战斗去重与阶段），隔离测试用例。</summary>
        public static void Reset()
        {
            GameEvents.ResetForTesting();
        }

        // ---------- 强类型喂入 ----------

        public static void Feed(PredictActionS2C msg)
        {
            if (msg != null) GameEvents.DispatchPredictActionsForTesting(msg.Actions);
        }

        /// <summary>快捷构造单条 1002 动作广播（例如 5211 筹码候选、5215 PVE 商店报价、5029 PVP 商店报价）。</summary>
        public static void FeedAction(int actionId, long playerId, long sn, IMessage actionPayload = null)
        {
            var action = new party.model.Action
            {
                Id = actionId,
                PlayerId = playerId,
                Sn = sn
            };
            if (actionPayload != null)
            {
                byte[] bytes = actionPayload.ToByteArray();
                action.Data = ByteString.CopyFrom(bytes, 0, bytes.Length);
            }

            var msg = new PredictActionS2C();
            msg.Actions.Add(action);
            Feed(msg);
        }

        public static void Feed(BattleUseCardS2C msg, int errId = 0) => GameEvents.DispatchBattleUseCardForTesting(msg, errId);
        public static void Feed(UseEffectCardS2C msg, int errId = 0) => GameEvents.DispatchEffectCardForTesting(msg, errId);
        public static void Feed(UseQuickCardS2C msg, int errId = 0) => GameEvents.DispatchQuickCardForTesting(msg, errId);
        public static void Feed(SelectRelicS2C msg, int errId = 0) => GameEvents.DispatchSelectRelicForTesting(msg, errId);
        public static void Feed(RoomHeroCardChangeS2C msg, int errId = 0) => GameEvents.DispatchHeroCardChangeForTesting(msg, errId);
        public static void Feed(ThrowDiceResultS2C msg, int errId = 0) => GameEvents.DispatchDiceResultForTesting(msg, errId);
        public static void Feed(SelectRewardCardS2C msg, int errId = 0) => GameEvents.DispatchRewardCardForTesting(msg, errId);
        public static void Feed(SyncRelicsS2C msg, int errId = 0) => GameEvents.DispatchSyncRelicsForTesting(msg, errId);
        public static void Feed(UpdateHeroAttrS2C msg, int errId = 0) => GameEvents.DispatchHeroAttrForTesting(msg, errId);
        public static void Feed(BattleS2C msg, int errId = 0) => GameEvents.DispatchBattleForTesting(msg, errId);
        public static void Feed(BattleThrowDiceS2C msg, int errId = 0) => GameEvents.DispatchBattleDiceForTesting(msg, errId);
        public static void Feed(BattleChoiceS2C msg, int errId = 0) => GameEvents.DispatchBattleChoiceForTesting(msg, errId);
        public static void Feed(MoveS2C msg, int errId = 0) => GameEvents.DispatchMoveForTesting(msg, errId);
        public static void Feed(PVEShopBuyS2C msg, int errId = 0) => GameEvents.DispatchPveShopBuyForTesting(msg, errId);
        public static void Feed(ShopBuyS2C msg, int errId = 0) => GameEvents.DispatchPvpShopBuyForTesting(msg, errId);
        public static void Feed(KillMessageS2C msg, int errId = 0) => GameEvents.DispatchKillForTesting(msg, errId);
        public static void Feed(MatchSuccessS2C msg, int errId = 0) => GameEvents.DispatchMatchSuccessForTesting(msg, errId);
        public static void Feed(StartGameS2C msg, int errId = 0) => GameEvents.DispatchStartGameForTesting(msg, errId);
        public static void Feed(AffirmHeroS2C msg, int errId = 0) => GameEvents.DispatchAffirmHeroForTesting(msg, errId);
        public static void Feed(GameFinishS2C msg, int errId = 0) => GameEvents.DispatchGameFinishForTesting(msg, errId);

        // ---------- 回放帧与文件喂入 ----------

        /// <summary>
        /// 解码单条回放帧并投递至 <see cref="GameEvents"/>。
        /// 识别并投递成功返回 true，未映射到 <see cref="GameEvents"/> 的帧返回 false（不抛异常）。
        /// </summary>
        public static bool FeedFrame(ReplayFrame frame)
        {
            byte[] payload = frame.Payload ?? Array.Empty<byte>();
            switch (frame.CommandId)
            {
                case GameCommands.PredictAction:
                    Feed(MergePayload(new PredictActionS2C(), payload)); return true;
                case GameCommands.Battle:
                    Feed(MergePayload(new BattleS2C(), payload)); return true;
                case GameCommands.GameFinish:
                    Feed(MergePayload(new GameFinishS2C(), payload)); return true;
                case GameCommands.UpdateHeroAttr:
                    Feed(MergePayload(new UpdateHeroAttrS2C(), payload)); return true;
                case GameCommands.KillMessage:
                    Feed(MergePayload(new KillMessageS2C(), payload)); return true;
                case GameCommands.RoomHeroCardChange:
                    Feed(MergePayload(new RoomHeroCardChangeS2C(), payload)); return true;
                case GameCommands.SyncRelics:
                    Feed(MergePayload(new SyncRelicsS2C(), payload)); return true;
                case GameCommands.StartGame:
                    Feed(MergePayload(new StartGameS2C(), payload)); return true;
                case GameCommands.Move:
                    Feed(MergePayload(new MoveS2C(), payload)); return true;
                case GameCommands.ShopBuy:
                    Feed(MergePayload(new ShopBuyS2C(), payload)); return true;
                case GameCommands.BattleUseCard:
                    Feed(MergePayload(new BattleUseCardS2C(), payload)); return true;
                case GameCommands.BattleThrowDice:
                    Feed(MergePayload(new BattleThrowDiceS2C(), payload)); return true;
                case GameCommands.BattleChoice:
                    Feed(MergePayload(new BattleChoiceS2C(), payload)); return true;
                case GameCommands.UseEffectCard:
                    Feed(MergePayload(new UseEffectCardS2C(), payload)); return true;
                case GameCommands.ThrowDiceResult:
                    Feed(MergePayload(new ThrowDiceResultS2C(), payload)); return true;
                case GameCommands.UseQuickCard:
                    Feed(MergePayload(new UseQuickCardS2C(), payload)); return true;
                case GameCommands.AffirmHero:
                    Feed(MergePayload(new AffirmHeroS2C(), payload)); return true;
                case GameCommands.SelectRelic:
                    Feed(MergePayload(new SelectRelicS2C(), payload)); return true;
                case GameCommands.PveShopBuy:
                    Feed(MergePayload(new PVEShopBuyS2C(), payload)); return true;
                case GameCommands.MatchSuccess:
                    Feed(MergePayload(new MatchSuccessS2C(), payload)); return true;
                case GameCommands.SelectRewardCard:
                    Feed(MergePayload(new SelectRewardCardS2C(), payload)); return true;
                default:
                    return false;
            }
        }

        /// <summary>依次投递回放字节流中的全部协议帧，返回命中并投递的帧数。</summary>
        public static int FeedReplay(byte[] replayBytes)
        {
            List<ReplayFrame> frames = ReplayFrameReader.ReadFrames(replayBytes);
            int dispatched = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                if (FeedFrame(frames[i])) dispatched++;
            }
            return dispatched;
        }

        /// <summary>从磁盘读取回放文件并依次投递全部协议帧，返回命中并投递的帧数。</summary>
        public static int FeedReplayFile(string path)
        {
            List<ReplayFrame> frames = ReplayFrameReader.ReadFramesFromFile(path);
            int dispatched = 0;
            for (int i = 0; i < frames.Count; i++)
            {
                if (FeedFrame(frames[i])) dispatched++;
            }
            return dispatched;
        }

        private static T MergePayload<T>(T msg, byte[] payload)
        {
            if (payload != null && payload.Length > 0 && msg is IMessage proto)
            {
                using (var cis = new CodedInputStream(payload))
                {
                    proto.MergeFrom(cis);
                }
            }
            return msg;
        }
    }
}
