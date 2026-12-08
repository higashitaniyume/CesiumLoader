using CesiumLoader.SDK.Gameplay;
using Xunit;

namespace CesiumLoader.SDK.Testing.Tests
{
    public sealed class GameActionsAndProbeTests
    {
        [Fact]
        public void GameActions_离线调用全部安全降级为False_不抛异常()
        {
            Assert.False(GameActions.CanThrowDice);
            Assert.False(GameActions.CanSelectHero);
            Assert.Equal(0, GameActions.CurrentSn);

            Assert.False(GameActions.ThrowDice());
            Assert.False(GameActions.BattleThrowDice());
            Assert.False(GameActions.Move(1));
            Assert.False(GameActions.AskBattle(true));
            Assert.False(GameActions.BattleChoice(false));
            Assert.False(GameActions.UseCard(123));
            Assert.False(GameActions.UseEffectCard(1001, new long[] { 1 }, new[] { 2 }, new[] { 3 }, 0));
            Assert.False(GameActions.ReleaseSkill(101, new long[] { 1 }));
            Assert.False(GameActions.BombThrowDice());
            Assert.False(GameActions.UseQuickCard(1001, 1));
            Assert.False(GameActions.AbandonCard(1001));
            Assert.False(GameActions.SelectRewardCard(new[] { 1, 2 }, 0));
            Assert.False(GameActions.SelectRelic(new[] { 1, 2 }, 0));
            Assert.False(GameActions.RerollRelic());
            Assert.False(GameActions.SelectEvent(new[] { 1, 2 }, 0));

            // 本轮新增的商店 / ATM / 筹码 / 建筑 / 通用选卡 / 筹码争夺 / 地块 / 房间操作
            Assert.False(GameActions.ShopBuy(new[] { 0 }));
            Assert.False(GameActions.PveShopBuy(new[] { 0 }, isClose: false));
            Assert.False(GameActions.PveShopLeave());
            Assert.False(GameActions.AtmTransfer(2001));
            Assert.False(GameActions.BuyRelic(true));
            Assert.False(GameActions.BuyPlant(true));
            Assert.False(GameActions.SelectPlantCard(new[] { 1, 2 }, 0));
            Assert.False(GameActions.SelectCard(new[] { 1, 2 }, 0));
            Assert.False(GameActions.MoveAgain());
            Assert.False(GameActions.RollGold());
            Assert.False(GameActions.TriggerEvent());
            Assert.False(GameActions.TriggerDestiny());
            Assert.False(GameActions.RelicContendSelect(5001));
            Assert.False(GameActions.RelicContendConfirm());
            Assert.False(GameActions.AssistVoteSelect(8201301));
            Assert.False(GameActions.AssistVoteSure());
            Assert.False(GameActions.RoomReady(true));
            Assert.False(GameActions.StartGame());
            Assert.False(GameActions.ChooseSkin(101, 0, true));
        }

        [Fact]
        public void GameOperationProbe_离线调用安全降级_不抛异常()
        {
            Assert.True(GameOperationProbe.IsOperationTimerAvailable);
            Assert.Equal(-1, GameOperationProbe.GetRemainingMs(1));
            Assert.Empty(GameOperationProbe.GetActiveOperationSns());
            GameOperationProbe.CancelOperationTimer(1);

            Assert.False(GameOperationProbe.TryReadCardWindow(out _, out _, out _));
            Assert.Null(GameOperationProbe.GetMovableLandIds());
            Assert.False(GameOperationProbe.TryGetFightCards(out _, out _, out _, out _));
            Assert.False(GameOperationProbe.TryGetPursuitMonsters(out _));
            Assert.False(GameOperationProbe.TryGetBatteryTargets(_ => true, out _));
            Assert.False(GameOperationProbe.TryGetGambleHallState(out _, out _));
            Assert.False(GameOperationProbe.TryGetLotteryState(out _, out _));
            Assert.False(GameOperationProbe.TryGetPursuitPlayers(out _));
            Assert.False(GameOperationProbe.TryGetAssistVoteSlots(out _, out _, out _));
            Assert.Null(GameOperationProbe.GetStandLandKind());
        }

        [Fact]
        public void GameCommands_新增命令号常量与反编译协议一致()
        {
            Assert.Equal(5044, GameCommands.MoveAgain);
            Assert.Equal(5050, GameCommands.RollGold);
            Assert.Equal(5060, GameCommands.BombThrowDice);
            Assert.Equal(5072, GameCommands.TriggerDestiny);
            Assert.Equal(5250, GameCommands.BuyRelic);
            Assert.Equal(5400, GameCommands.BuyPlant);
            Assert.Equal(5402, GameCommands.SelectPlantCard);
            Assert.Equal(5404, GameCommands.SelectCard);
            Assert.Equal(5414, GameCommands.RelicContend);
        }
    }
}
