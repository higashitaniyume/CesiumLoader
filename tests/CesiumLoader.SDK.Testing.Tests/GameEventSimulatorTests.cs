using System;
using System.Collections.Generic;
using CesiumLoader.SDK.Gameplay;
using CesiumLoader.SDK.Testing;
using Google.Protobuf;
using party.model;
using party.protocol;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class GameEventSimulatorTests
    {
        [Fact]
        public void ReplayFrameReader_RoundTripsBigEndianFrames()
        {
            var dice = new ThrowDiceResultS2C { PlayerId = 1001, Point = 5, MaxPoint = 6 };
            var relic = new SelectRelicS2C { PlayerId = 1001, RelicId = 301, IsReroll = false };

            byte[] stream = ReplayFrameReader.EncodeFrames(new[]
            {
                new ReplayFrame(GameCommands.ThrowDiceResult, dice.ToByteArray()),
                new ReplayFrame(GameCommands.SelectRelic, relic.ToByteArray())
            });

            var parsed = ReplayFrameReader.ReadFrames(stream);
            Assert.Equal(2, parsed.Count);
            Assert.Equal(GameCommands.ThrowDiceResult, parsed[0].CommandId);
            Assert.Equal(GameCommands.SelectRelic, parsed[1].CommandId);
        }

        [Fact]
        public void FeedReplay_DispatchesMultipleGameEventsInOrder()
        {
            GameEventSimulator.Reset();

            var diceEvents = new List<(long Pid, int Point, int Max)>();
            var shopOffers = new List<ShopOffer>();
            var shopSettlements = new List<ShopSettlement>();
            var relicOffers = new List<RelicOffer>();
            var relicSelected = new List<(long Pid, int RelicId)>();
            var settled = new List<IReadOnlyList<PlayerFinalStats>>();

            Action<long, int, int> onDice = (p, pt, mx) => diceEvents.Add((p, pt, mx));
            Action<ShopOffer> onShopOffer = o => shopOffers.Add(o);
            Action<ShopSettlement> onShopSettled = s => shopSettlements.Add(s);
            Action<RelicOffer> onRelicOffer = r => relicOffers.Add(r);
            Action<long, int> onRelicSel = (p, r) => relicSelected.Add((p, r));
            Action<IReadOnlyList<PlayerFinalStats>> onSettled = list => settled.Add(list);

            GameEvents.DiceResult += onDice;
            GameEvents.ShopOffered += onShopOffer;
            GameEvents.ShopSettled += onShopSettled;
            GameEvents.RelicOffered += onRelicOffer;
            GameEvents.RelicSelected += onRelicSel;
            GameEvents.MatchSettled += onSettled;

            try
            {
                // 1. ThrowDiceResultS2C (5068)
                var diceMsg = new ThrowDiceResultS2C { PlayerId = 42, Point = 6, MaxPoint = 6 };

                // 2. PredictActionS2C (1002): 5215 PVE Shop Offer + 5211 Relic Offer
                var pveOfferPayload = new PVEShopBuyC2S { Gold = 10 };
                pveOfferPayload.Cards.Add(1001);
                pveOfferPayload.Cards.Add(1002);

                var relicOfferPayload = new SelectRelicC2S { Lv = 2, SupLv = 1 };
                relicOfferPayload.Relics.Add(501);
                relicOfferPayload.Relics.Add(502);
                relicOfferPayload.Relics.Add(503);

                byte[] pveBytes = pveOfferPayload.ToByteArray();
                byte[] relicBytes = relicOfferPayload.ToByteArray();

                var predict = new PredictActionS2C();
                predict.Actions.Add(new party.model.Action
                {
                    Id = 5215,
                    PlayerId = 42,
                    Sn = 10001,
                    Data = ByteString.CopyFrom(pveBytes, 0, pveBytes.Length)
                });
                predict.Actions.Add(new party.model.Action
                {
                    Id = 5211,
                    PlayerId = 42,
                    Sn = 10002,
                    Data = ByteString.CopyFrom(relicBytes, 0, relicBytes.Length)
                });

                // 3. PVEShopBuyS2C (5216)
                var shopBuy = new PVEShopBuyS2C { PlayerId = 42, IsClose = true };
                shopBuy.Cards.Add(1001);
                shopBuy.BuyCards.Add(0);

                // 4. SelectRelicS2C (5212)
                var selectRelic = new SelectRelicS2C { PlayerId = 42, RelicId = 502, IsReroll = false };

                // 5. GameFinishS2C (1016)
                var finish = new GameFinishS2C();
                finish.NewAchieve[42] = new PlayerFinishAchieve { KillCount = 3, TotalDamage = 55, TotalGold = 120 };

                byte[] replay = ReplayFrameReader.EncodeFrames(new[]
                {
                    new ReplayFrame(GameCommands.ThrowDiceResult, diceMsg.ToByteArray()),
                    new ReplayFrame(GameCommands.PredictAction, predict.ToByteArray()),
                    new ReplayFrame(GameCommands.PveShopBuy, shopBuy.ToByteArray()),
                    new ReplayFrame(GameCommands.SelectRelic, selectRelic.ToByteArray()),
                    new ReplayFrame(GameCommands.GameFinish, finish.ToByteArray()),
                    new ReplayFrame(9999, Array.Empty<byte>()) // 未知帧应静默忽略
                });

                int hit = GameEventSimulator.FeedReplay(replay);
                Assert.Equal(5, hit);

                Assert.Single(diceEvents);
                Assert.Equal((42L, 6, 6), diceEvents[0]);

                Assert.Single(shopOffers);
                Assert.Equal(new[] { 1001, 1002 }, shopOffers[0].CardIds);
                Assert.True(shopOffers[0].IsPve);

                Assert.Single(shopSettlements);
                Assert.True(shopSettlements[0].IsClose);
                Assert.Equal(new[] { 0 }, shopSettlements[0].BuyCards);

                Assert.Single(relicOffers);
                Assert.Equal(new[] { 501, 502, 503 }, relicOffers[0].RelicIds);

                Assert.Single(relicSelected);
                Assert.Equal((42L, 502), relicSelected[0]);

                Assert.Single(settled);
                Assert.Equal(42L, settled[0][0].PlayerId);
                Assert.Equal(55, settled[0][0].TotalDamage);
            }
            finally
            {
                GameEvents.DiceResult -= onDice;
                GameEvents.ShopOffered -= onShopOffer;
                GameEvents.ShopSettled -= onShopSettled;
                GameEvents.RelicOffered -= onRelicOffer;
                GameEvents.RelicSelected -= onRelicSel;
                GameEvents.MatchSettled -= onSettled;
                GameEventSimulator.Reset();
            }
        }

        [Fact]
        public void BattleChoiceFrame_DispatchesEventAndTracksDefenderState()
        {
            GameEventSimulator.Reset();
            var choices = new List<(long pid, int val, bool dodge, bool counter)>();
            Action<long, int, bool, bool> onChoice = (pid, val, dodge, counter) => choices.Add((pid, val, dodge, counter));
            GameEvents.BattleChoice += onChoice;
            try
            {
                byte[] stream = ReplayFrameReader.EncodeFrames(new[]
                {
                    new ReplayFrame(GameCommands.Battle, new BattleS2C
                    {
                        Battle = new Battle
                        {
                            BattleId = 77,
                            Attacker = new BattleRole { PlayerId = 101 },
                            Defender = new BattleRole { PlayerId = 202 },
                            IsEnd = false
                        }
                    }.ToByteArray()),
                    new ReplayFrame(GameCommands.BattleThrowDice, new BattleThrowDiceS2C { PlayerId = 101, Val = 5 }.ToByteArray()),
                    new ReplayFrame(GameCommands.BattleChoice, new BattleChoiceS2C { PlayerId = 202, Val = 4, Dodge = true, ExistFightBack = true }.ToByteArray()),
                });

                int count = GameEventSimulator.FeedReplay(stream);
                Assert.Equal(3, count);
                Assert.Equal(5, GameEvents.AttackerPoint);
                Assert.True(GameEvents.DefenderHasChosen);
                Assert.Equal(4, GameEvents.DefenderPoint);
                Assert.True(GameEvents.DefenderDodged);
                Assert.Single(choices);
                Assert.Equal((202L, 4, true, true), choices[0]);
            }
            finally
            {
                GameEvents.BattleChoice -= onChoice;
                GameEventSimulator.Reset();
            }
        }
    }
}
