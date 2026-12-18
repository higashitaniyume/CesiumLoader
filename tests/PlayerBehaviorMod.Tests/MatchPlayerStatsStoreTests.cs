using Xunit;

namespace PlayerBehaviorMod.Tests
{
    public sealed class MatchPlayerStatsStoreTests
    {
        [Fact]
        public void TracksEffectiveAndRawDamageAndFiltersSharedHpMirrorsAndSelfDamage()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterHero(102, isAlive: true);
            store.RegisterMonster(9001);
            store.RegisterMonster(9002);

            // 1. 溢伤：怪物剩 4 HP 受到 9 点伤害 -> 有效伤害 4、原始伤害 9，并击倒怪物 +1
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 500, 9001, oriHp: 4, currHp: 0, realHp: 0, realChangeHp: -9, killerId: 101);

            // 2. 共享血量 Boss 镜像伤害（Buff 10131102 / 10141201）必须同时从有效/原始伤害中排除
            store.RegisterBuff(uniqueId: 77701, buffId: MatchPlayerStatsStore.SharedHpBuffLion);
            store.RegisterBuff(uniqueId: 77702, buffId: MatchPlayerStatsStore.SharedHpBuffPlatform);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseHeroBuff, 77701, 9002, oriHp: 30, currHp: 21, realHp: 21, realChangeHp: -9, killerId: 101);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseHeroBuff, 77702, 9002, oriHp: 21, currHp: 12, realHp: 12, realChangeHp: -9, killerId: 101);

            // 3. 自伤不计入输出伤害
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseSkill, 10001, 101, oriHp: 10, currHp: 7, realHp: 7, realChangeHp: -3, killerId: 101);

            PlayerMatchStats s101 = store.GetPlayerStats(101);
            Assert.Equal(4, s101.EffectiveDamage);
            Assert.Equal(9, s101.RawDamage);
            Assert.Equal(1, s101.MonstersKilled);
            Assert.Equal(0, s101.TimesKnockedDown);
        }

        [Fact]
        public void AttributesBattleChainAttackDamageAndFallbackInitiator()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterHero(102, isAlive: true);
            store.RegisterMonster(9001);

            // 101 发起战斗，102 触发照【降神】追击伤害 -6
            store.RecordBattleSnapshot(
                battleId: 8001,
                attackerId: 101,
                defenderId: 9001,
                attackerChainAttacker: 0,
                attackerChainDamage: 0,
                defenderChainAttacker: 102,
                defenderChainDamage: -6,
                isEnd: true);

            // 主攻击：Killer 未填时回退至战斗发起者 101
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 8001, 9001, oriHp: 15, currHp: 10, realHp: 10, realChangeHp: -5, killerId: 0);
            // 追击伤害：尽管消息里 Killer=101，仍正确归属给追击者 102
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 8001, 9001, oriHp: 10, currHp: 4, realHp: 4, realChangeHp: -6, killerId: 101);

            PlayerMatchStats s101 = store.GetPlayerStats(101);
            PlayerMatchStats s102 = store.GetPlayerStats(102);
            Assert.Equal(5, s101.EffectiveDamage);
            Assert.Equal(5, s101.RawDamage);
            Assert.Equal(6, s102.EffectiveDamage);
            Assert.Equal(6, s102.RawDamage);
        }

        [Fact]
        public void TracksGoldEarnedAndTransfersBothSentAndReceived()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterHero(102, isAlive: true);

            // 回合奖励 +12，普通商店买卡 -3（无后续紧邻 ShopBuy 加钱，不计入转出）
            store.RecordGoldChange(101, causeSource: 11, causeId: 0, targetId: 101, changeGold: 12);
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 101, changeGold: -3);

            // 真实协议格式的 PVE 商店 ATM 转账（两条独立包，actorId 均等于各自 targetId）：101 转给 102 5 星币
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 101, changeGold: -5);
            store.RecordGoldChange(102, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 102, changeGold: 5);

            // 兼容显式 actor!=target 格式的 PVE 商店 ATM 转账：101 转给 102 10 星币
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 102, changeGold: 10);

            // 汉娜技能 30512 转账：102 给 101 转 7 星币
            store.RecordGoldChange(102, MatchPlayerStatsStore.CauseSkill, MatchPlayerStatsStore.SkillHannahTransfer, targetId: 101, changeGold: 7);

            PlayerMatchStats s101 = store.GetPlayerStats(101);
            PlayerMatchStats s102 = store.GetPlayerStats(102);

            Assert.Equal(19, s101.TotalGoldEarned); // 12 + 7
            Assert.Equal(15, s101.TransferGoldSent); // 5 (paired) + 10 (explicit actor)
            Assert.Equal(7, s101.TransferGoldReceived);

            Assert.Equal(15, s102.TotalGoldEarned); // 5 + 10
            Assert.Equal(7, s102.TransferGoldSent);
            Assert.Equal(15, s102.TransferGoldReceived);
        }

        [Fact]
        public void DeduplicatesMonsterKillsAcrossHpZeroAndKillMessage()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterHero(102, isAlive: true);
            store.RegisterMonster(9001);
            store.RegisterMonster(9002);

            // 情况 A：HP 归零已带 Killer=101，随后 KillMessageS2C 再次到达 -> 只计 1 次
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 1, 9001, oriHp: 5, currHp: 0, realHp: 0, realChangeHp: -5, killerId: 101);
            store.RecordKillMessage(attackerId: 101, victimId: 9001);

            // 情况 B：HP 归零时 Killer=0，随后 KillMessageS2C 补全 Attacker=102 -> 补计 1 次给 102
            store.RecordHpChange(0, MatchPlayerStatsStore.CauseHeroBuff, 999, 9002, oriHp: 2, currHp: 0, realHp: 0, realChangeHp: -2, killerId: 0);
            store.RecordKillMessage(attackerId: 102, victimId: 9002);
            // 重复 KillMessage 不再递增
            store.RecordKillMessage(attackerId: 102, victimId: 9002);

            Assert.Equal(1, store.GetPlayerStats(101).MonstersKilled);
            Assert.Equal(1, store.GetPlayerStats(102).MonstersKilled);
        }

        [Fact]
        public void CountsHeroKnockdownsAccuratelyWithReviveAndLockHpGuards()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterMonster(9001);

            // 非致死伤害（RealHp=0 未提供，但 CurrHp=6）：不计倒地
            store.RecordHpChange(9001, MatchPlayerStatsStore.CauseBattle, 1, 101, oriHp: 10, currHp: 6, realHp: 0, realChangeHp: -4, killerId: 9001);
            // 锁血残 1 血（CurrHp=1）：不计倒地
            store.RecordHpChange(9001, MatchPlayerStatsStore.CauseBattle, 2, 101, oriHp: 6, currHp: 1, realHp: 1, realChangeHp: -8, killerId: 9001);
            Assert.Equal(0, store.GetPlayerStats(101).TimesKnockedDown);

            // 第 1 次击倒 + KillMessage + 重复 0 血通知 -> 仅计 1 次
            store.RecordHpChange(9001, MatchPlayerStatsStore.CauseBattle, 3, 101, oriHp: 1, currHp: 0, realHp: 0, realChangeHp: -5, killerId: 9001);
            store.RecordKillMessage(attackerId: 9001, victimId: 101);
            store.RecordHpChange(9001, MatchPlayerStatsStore.CauseHeroBuff, 888, 101, oriHp: 0, currHp: 0, realHp: 0, realChangeHp: -1, killerId: 0);
            Assert.Equal(1, store.GetPlayerStats(101).TimesKnockedDown);

            // 复活后再被地形/毒倒地（无 KillMessageS2C）-> 计第 2 次
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseUnknown, 0, 101, oriHp: 0, currHp: 8, realHp: 8, realChangeHp: 8, killerId: 0);
            store.RecordHpChange(0, MatchPlayerStatsStore.CauseHeroBuff, 888, 101, oriHp: 2, currHp: 0, realHp: 0, realChangeHp: -2, killerId: 0);
            Assert.Equal(2, store.GetPlayerStats(101).TimesKnockedDown);
        }

        [Fact]
        public void SeedsBaselineOnReconnectOnlyBeforeLiveEventsArrive()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);

            store.TrySeedFromCond(101, condTotalDamage: 88, condGoldEarned: 120, condTransferSent: 25, condMonsterKills: 4, condDeaths: 1);
            // 二次调用不会重复覆盖
            store.TrySeedFromCond(101, condTotalDamage: 999, condGoldEarned: 999, condTransferSent: 999, condMonsterKills: 99, condDeaths: 9);

            // 之后到达的实时增量继续累加
            store.RegisterMonster(9001);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 1, 9001, oriHp: 5, currHp: 0, realHp: 0, realChangeHp: -7, killerId: 101);

            PlayerMatchStats st = store.GetPlayerStats(101);
            Assert.Equal(93, st.EffectiveDamage); // 88 + 5
            Assert.Equal(95, st.RawDamage);       // 88 + 7
            Assert.Equal(120, st.TotalGoldEarned);
            Assert.Equal(25, st.TransferGoldSent);
            Assert.Equal(5, st.MonstersKilled);   // 4 + 1
            Assert.Equal(1, st.TimesKnockedDown);
        }

        [Fact]
        public void ReconcilesMissedOfflineStatsOnReconnectAfterLiveEvents()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterMonster(9001);

            // 断线前已有实时事件：有效伤害 4 / 原始伤害 9，星币 20，转出 5 / 收到 10
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 1, 9001, oriHp: 4, currHp: 0, realHp: 0, realChangeHp: -9, killerId: 101);
            store.RecordGoldChange(101, causeSource: 11, causeId: 0, targetId: 101, changeGold: 20);
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 101, changeGold: 0);
            store.RegisterHero(102, isAlive: true);
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 102, changeGold: 5);
            store.RecordGoldChange(102, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 101, changeGold: 10);

            // 断线期间发生了额外伤害 (+30)、星币 (+40)、转出 (+15)、击杀怪物 (+2)、倒地 (+1)
            // 重连 SyncRoomS2C 到达，即使 HasLiveEvent == true 也必须补齐缺口，同时保留本地收到转账 10
            store.ReconcileFromServerStats(
                playerId: 101,
                serverTotalDamage: 39,
                serverGoldEarned: 70,
                serverTransferSent: 20,
                serverMonsterKills: 3,
                serverDeaths: 1);

            PlayerMatchStats st = store.GetPlayerStats(101);
            Assert.Equal(34, st.EffectiveDamage);      // 4 + (39 - 9)
            Assert.Equal(39, st.RawDamage);
            Assert.Equal(70, st.TotalGoldEarned);
            Assert.Equal(20, st.TransferGoldSent);
            Assert.Equal(10, st.TransferGoldReceived); // 保留本地收到转账
            Assert.Equal(3, st.MonstersKilled);
            Assert.Equal(1, st.TimesKnockedDown);
        }

        [Fact]
        public void FallsBackToActorIdForSkillCardAndBombDamageWhenKillerZero()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterMonster(9001);

            store.RecordHpChange(101, MatchPlayerStatsStore.CauseCard, 20001, 9001, oriHp: 20, currHp: 16, realHp: 16, realChangeHp: -4, killerId: 0);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseSkill, 30001, 9001, oriHp: 16, currHp: 11, realHp: 11, realChangeHp: -5, killerId: 0);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBombDie, 40001, 9001, oriHp: 11, currHp: 8, realHp: 8, realChangeHp: -3, killerId: 0);

            PlayerMatchStats st = store.GetPlayerStats(101);
            Assert.Equal(12, st.EffectiveDamage);
            Assert.Equal(12, st.RawDamage);
        }

        [Fact]
        public void SnapshotCacheRoundTripsSameMatchAndRejectsDifferentMatch()
        {
            var store = new MatchPlayerStatsStore();
            store.RegisterHero(101, isAlive: true);
            store.RegisterHero(102, isAlive: true);
            store.RegisterMonster(9001);
            store.RecordHpChange(101, MatchPlayerStatsStore.CauseBattle, 1, 9001, oriHp: 6, currHp: 0, realHp: 0, realChangeHp: -10, killerId: 101);
            store.RecordGoldChange(101, MatchPlayerStatsStore.CauseShopBuy, 0, targetId: 102, changeGold: 12);

            string serialized = MatchStatsSnapshotCache.Serialize("999001:1700000000", store.ExportAllStats());

            Assert.False(MatchStatsSnapshotCache.TryDeserialize(serialized, "999002:1700000000", out _));
            Assert.True(MatchStatsSnapshotCache.TryDeserialize(serialized, "999001:1700000000", out var restored));

            var reconnected = new MatchPlayerStatsStore();
            reconnected.RestoreSnapshot(restored);
            PlayerMatchStats s101 = reconnected.GetPlayerStats(101);
            PlayerMatchStats s102 = reconnected.GetPlayerStats(102);

            Assert.Equal(6, s101.EffectiveDamage);
            Assert.Equal(10, s101.RawDamage);
            Assert.Equal(12, s101.TransferGoldSent);
            Assert.Equal(1, s101.MonstersKilled);
            Assert.Equal(12, s102.TransferGoldReceived);
            Assert.Equal(12, s102.TotalGoldEarned);
        }
    }
}
