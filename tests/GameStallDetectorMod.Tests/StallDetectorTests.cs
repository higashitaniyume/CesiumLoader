using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using GameStallDetectorMod;
using Xunit;

namespace GameStallDetectorMod.Tests
{
    public sealed class StallDetectorTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 12, 7, 6, 0, 0, DateTimeKind.Utc);

        private static StallDetectorOptions FastOptions() => new StallDetectorOptions
        {
            PushQueueStallSeconds = 10,
            PendingRpcTimeoutSeconds = 18,
            MatchSilenceSeconds = 25,
            SelfTurnZombieSeconds = 12,
            AlertCooldownSeconds = 30,
        };

        private static GameRuntimeSnapshot BaseMatchSnapshot(DateTime utc) => new GameRuntimeSnapshot
        {
            UtcNow = utc,
            InMatch = true,
            RoomId = 537007,
            MapType = 4,
            IsPve = true,
            SelfPlayerId = 104554,
            SelfPlayerNick = "普露露特",
            CurPlayerId = 104554,
            CurPlayerNick = "普露露特",
            NetAvailable = true,
            IsConnected = true,
            IsReconnecting = false,
            PingState = "Normal",
            PlayerAction = "CARD",
            ActiveTimerCount = 1,
            TimeScale = 5f,
        };

        [Fact]
        public void PushQueueBlocked_FiresWhenHeadStuckWithBacklog_AndCorrelatesException_AndRecovers()
        {
            var engine = new StallDetectorEngine(FastOptions());

            // 初始进入队列
            var s0 = BaseMatchSnapshot(T0);
            s0.PushQueueCount = 1;
            s0.PushQueueHead = new PushQueueEntrySnapshot { CmdId = 1002, DownSn = 9001, UpSn = 0 };
            s0.PushQueuePreview.Add(s0.PushQueueHead);
            Assert.Empty(engine.Evaluate(s0).Alerts);

            // 异常刚好发生在队首处理期间
            engine.RecordException(
                T0.AddSeconds(2),
                "UniTask",
                "NullReferenceException: Object reference not set",
                "at BattleCamera.CameraHook.OnFightEnd ()\nat Core.Net.RPCMsgManager.ProcessNextPushRPCMsg ()");

            // 9 秒还不到阈值
            var s9 = BaseMatchSnapshot(T0.AddSeconds(9));
            s9.PushQueueCount = 4;
            s9.PushQueueHead = new PushQueueEntrySnapshot { CmdId = 1002, DownSn = 9001, UpSn = 0 };
            Assert.Empty(engine.Evaluate(s9).Alerts);

            // 10 秒命中推送队列阻塞，并自动关联刚刚的异常
            var s10 = BaseMatchSnapshot(T0.AddSeconds(10));
            s10.PushQueueCount = 5;
            s10.PushQueueHead = new PushQueueEntrySnapshot { CmdId = 1002, DownSn = 9001, UpSn = 0 };
            var res = engine.Evaluate(s10);
            var alert = Assert.Single(res.Alerts);
            Assert.Equal(StallKind.PushQueueBlocked, alert.Kind);
            Assert.NotNull(alert.CorrelatedException);
            Assert.Contains("BattleCamera", alert.CorrelatedException.SuspectOrigin);
            Assert.Contains("CMDID=1002", alert.Summary);

            // 冷却期内（15 秒）不重复刷屏
            var s15 = BaseMatchSnapshot(T0.AddSeconds(15));
            s15.PushQueueCount = 7;
            s15.PushQueueHead = new PushQueueEntrySnapshot { CmdId = 1002, DownSn = 9001, UpSn = 0 };
            Assert.Empty(engine.Evaluate(s15).Alerts);

            // 队列排空后报告恢复
            var s18 = BaseMatchSnapshot(T0.AddSeconds(18));
            s18.PushQueueCount = 0;
            var recRes = engine.Evaluate(s18);
            var rec = Assert.Single(recRes.Recoveries);
            Assert.Equal(StallKind.PushQueueBlocked, rec.PreviousKind);
            Assert.True(rec.TotalStalledSeconds >= 18.0);
        }

        [Fact]
        public void PendingRpcTimeout_FiresAfterThreshold_AndClearsWhenResolved()
        {
            var engine = new StallDetectorEngine(FastOptions());

            var s0 = BaseMatchSnapshot(T0);
            s0.PendingCallCount = 1;
            s0.PendingCalls.Add(new PendingRpcSnapshot { CmdId = 5027, UpSn = 105, IsCompleted = false, IsTimeOut = false });
            Assert.Empty(engine.Evaluate(s0).Alerts);

            var s19 = BaseMatchSnapshot(T0.AddSeconds(19));
            s19.PendingCallCount = 1;
            s19.PendingCalls.Add(new PendingRpcSnapshot { CmdId = 5027, UpSn = 105, IsCompleted = false, IsTimeOut = false });
            var res = engine.Evaluate(s19);
            var alert = Assert.Single(res.Alerts);
            Assert.Equal(StallKind.PendingRpcTimeout, alert.Kind);
            Assert.Contains("CMDID=5027", alert.Summary);

            var s20 = BaseMatchSnapshot(T0.AddSeconds(20));
            s20.PendingCallCount = 0;
            var recRes = engine.Evaluate(s20);
            Assert.Single(recRes.Recoveries);
        }

        [Fact]
        public void SelfTurnZombie_DetectsStuckOwnTurnWithoutTimerOrAction()
        {
            var engine = new StallDetectorEngine(FastOptions());

            // 模拟 13:53:46 战斗结束后，轮到自己（1P），但计时器=0、PlayerAction=NONE、推送队列=0
            var s0 = BaseMatchSnapshot(T0);
            s0.PlayerAction = "NONE";
            s0.ActiveTimerCount = 0;
            Assert.Empty(engine.Evaluate(s0).Alerts);

            var s1 = BaseMatchSnapshot(T0.AddSeconds(1));
            s1.PlayerAction = "NONE";
            s1.ActiveTimerCount = 0;
            Assert.Empty(engine.Evaluate(s1).Alerts);

            var s13 = BaseMatchSnapshot(T0.AddSeconds(13));
            s13.PlayerAction = "NONE";
            s13.ActiveTimerCount = 0;
            var res = engine.Evaluate(s13);
            var alert = Assert.Single(res.Alerts);
            Assert.Equal(StallKind.SelfTurnZombie, alert.Kind);
            Assert.Contains("普露露特", alert.Summary);
        }

        [Fact]
        public void MatchSilence_FiresWhenConnectedWithNoProgress_AndDoesNotFireWhenDisconnected()
        {
            var engine = new StallDetectorEngine(FastOptions());

            var s0 = BaseMatchSnapshot(T0);
            s0.CurPlayerId = 100956;
            s0.CurPlayerNick = "电脑";
            Assert.Empty(engine.Evaluate(s0).Alerts);

            // 26 秒内没有任何状态变化或事件
            var s26 = BaseMatchSnapshot(T0.AddSeconds(26));
            s26.CurPlayerId = 100956;
            s26.CurPlayerNick = "电脑";
            var res = engine.Evaluate(s26);
            var alert = Assert.Single(res.Alerts);
            Assert.Equal(StallKind.MatchSilence, alert.Kind);

            // 若期间断网，应解除局内卡死且不再误报
            var s28 = BaseMatchSnapshot(T0.AddSeconds(28));
            s28.CurPlayerId = 100956;
            s28.IsConnected = false;
            var discRes = engine.Evaluate(s28);
            Assert.Empty(discRes.Alerts);
            Assert.Single(discRes.Recoveries);
        }

        [Fact]
        public void FightStateStuck_DetectsFightStatusLeftTrueAfterQueueDrained()
        {
            var engine = new StallDetectorEngine(FastOptions());

            var s0 = BaseMatchSnapshot(T0);
            s0.CurPlayerId = 100956;
            s0.FightStatus = true;
            s0.FightType = "Normal";
            s0.ActiveTimerCount = 0;
            Assert.Empty(engine.Evaluate(s0).Alerts);

            var s1 = BaseMatchSnapshot(T0.AddSeconds(1));
            s1.CurPlayerId = 100956;
            s1.FightStatus = true;
            s1.FightType = "Normal";
            s1.ActiveTimerCount = 0;
            Assert.Empty(engine.Evaluate(s1).Alerts);

            var s14 = BaseMatchSnapshot(T0.AddSeconds(14));
            s14.CurPlayerId = 100956;
            s14.FightStatus = true;
            s14.FightType = "Normal";
            s14.ActiveTimerCount = 0;
            var res = engine.Evaluate(s14);
            var alert = Assert.Single(res.Alerts);
            Assert.Equal(StallKind.FightStateStuck, alert.Kind);
        }

        [Fact]
        public void RecordGameEvent_RefreshesMatchProgressAndPreventsFalseSilence()
        {
            var engine = new StallDetectorEngine(FastOptions());

            var s0 = BaseMatchSnapshot(T0);
            s0.CurPlayerId = 100956;
            Assert.Empty(engine.Evaluate(s0).Alerts);

            engine.RecordGameEvent(T0.AddSeconds(15), "Move", "pid=100956 steps=2");

            var s30 = BaseMatchSnapshot(T0.AddSeconds(30));
            s30.CurPlayerId = 100956;
            Assert.Empty(engine.Evaluate(s30).Alerts);
            Assert.Single(engine.GetRecentEvents());
        }

        [Fact]
        public void StackSuspectClassifier_IdentifiesModSdkAndGameOrigins()
        {
            Assert.Equal("模组(RefereeAmy.UnitSpawner)",
                StackSuspectClassifier.Classify("at RefereeAmy.UnitSpawner.Spawn ()\nat GameLogic.BattleLogic.OnUpdate ()"));
            Assert.Equal("加载器SDK(CesiumLoader.SDK)",
                StackSuspectClassifier.Classify("at CesiumLoader.SDK.Gameplay.GameEvents.Dispatch ()"));
            Assert.Equal("游戏本体(Core.Net)",
                StackSuspectClassifier.Classify("at Core.Net.RPCMsgManager.ProcessNextPushRPCMsg ()"));
            Assert.Equal("游戏本体(GameLogic.OnlineLogic)",
                StackSuspectClassifier.Classify("at DelegateList`1[T].Invoke (T res)\nat GameLogic.OnlineLogic.OnLoopNoticeS2CServerCallBackAsync ()"));
        }

        [Fact]
        public void StackSuspectClassifier_AttributesForeignRuntimePatchesAndGlobalGameTypesAccurately()
        {
            // Unity IL2CPP 冒号格式：GameLogic.BattleLogicPatch 排在正常模组回调之前时，不能跳过它去甩锅给正常模组
            string il2cppBattleStack =
                "GameLogic.BattleLogicPatch:BattleStart(Int32, Int64, Boolean)\n" +
                "GameLogic.BattleLogic:BattleStart(Int32, Int64, Boolean)\n" +
                "MonsterPathPredictor.Runtime.MonsterPathMod:OnBattleStart(Int32)";
            Assert.Equal("外来热更补丁(GameLogic.BattleLogicPatch)",
                StackSuspectClassifier.Classify(il2cppBattleStack));

            // 全局命名空间静态补丁 + (at <...>:0) 尾部
            Assert.Equal("外来热更补丁(StaticConfigurePatch)",
                StackSuspectClassifier.Classify("StaticConfigurePatch.OnConfigureLoaded () (at <00000000000000000000000000000000>:0)"));

            // 游戏命名空间下的异步状态机补丁帧
            Assert.Equal("外来热更补丁(Core.Scene.SceneManagerPatch)",
                StackSuspectClassifier.Classify("at Core.Scene.SceneManagerPatch+<LoadSceneAsync>d__4.MoveNext ()\nat UnityEngine.MonoBehaviour.StartCoroutine ()"));

            // GameLogic.Api 外来静态入口
            Assert.Equal("外来热更补丁(GameLogic.Api)",
                StackSuspectClassifier.Classify("at GameLogic.Api.GetRoomInfo ()"));

            // 忽略异步堆栈分隔线，且把全局命名空间游戏原版类正确归类为游戏本体
            string separatorAndGlobalGame =
                "--- End of stack trace from previous location where exception was thrown ---\n" +
                "at BattleShowDirector.PlayBattle ()\n" +
                "at StaticConfigure.Load ()";
            Assert.Equal("游戏本体(BattleShowDirector)",
                StackSuspectClassifier.Classify(separatorAndGlobalGame));

            // 独立命名空间的正常模组若恰巧有 *Patch 后缀类，不应误判为外来热更补丁
            Assert.Equal("模组(MyCoolMod.CardPatch)",
                StackSuspectClassifier.Classify("at MyCoolMod.CardPatch.Apply ()"));
        }

        [Fact]
        public void ReportPath_PreservesSessionTimestampPidAndProfileSuffix()
        {
            string p1 = StallReportWriter.ResolveReportPath(@"D:\Game\AstralParty_ModLoader\logs\activity-mod-20261207-135426-107260.log");
            Assert.Equal(@"D:\Game\AstralParty_ModLoader\logs\stall-detector-20261207-135426-107260.log", p1);

            string p2 = StallReportWriter.ResolveReportPath(@"D:\Game\AstralParty_ModLoader\logs\activity-mod-20261207-135508-27788-P2.log");
            Assert.Equal(@"D:\Game\AstralParty_ModLoader\logs\stall-detector-20261207-135508-27788-P2.log", p2);
        }

        [Fact]
        public void ConfigDefaults_PopulatesAllKeysAndFourLanguageComments()
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "stall-detector-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                var cfg = ModConfig.ForModId("GameStallDetectorMod", tmpDir);
                bool changed = GameStallConfigDocs.Populate(cfg);
                Assert.True(changed);
                Assert.True(cfg.GetBool("enabled", false));
                Assert.Equal(500, cfg.GetInt("pollIntervalMs", 0));
                Assert.Equal(5, cfg.GetInt("pushQueueStallSeconds", 0));
                Assert.Equal(100, cfg.GetInt("maxRecentEvents", 0));
                Assert.Equal("F9", cfg.GetString("dumpKey", ""));
                Assert.True(cfg.GetBool("captureUnityAllLogs", false));
                cfg.Save();
                string json = File.ReadAllText(Path.Combine(tmpDir, "config.json"));
                Assert.Contains("_comments", json);
                Assert.Contains("zh-Hans", json);
                Assert.Contains("zh-Hant", json);
                Assert.Contains("\"en\"", json);
                Assert.Contains("\"ja\"", json);
            }
            finally
            {
                if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
            }
        }

        [Fact]
        public void AsyncReportLogSink_CapsDebugLogsButPreservesPriorityAlerts()
        {
            string tmpFile = Path.Combine(Path.GetTempPath(), "stall-sink-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                var sink = new AsyncReportLogSink(tmpFile, debugByteCap: 100, totalByteCap: 1024);
                sink.EnqueueDebug(new string('A', 60) + "\r\n");
                sink.EnqueueDebug(new string('B', 60) + "\r\n"); // 触发 100 字节普通日志上限
                sink.EnqueuePriority("CRITICAL_STALL_ALERT\r\n");
                sink.FlushOnce();

                string content = File.ReadAllText(tmpFile);
                Assert.Contains("CRITICAL_STALL_ALERT", content);
                Assert.Contains("普通 Unity Debug 日志已达上限", content);
                Assert.DoesNotContain(new string('B', 60), content);
            }
            finally
            {
                if (File.Exists(tmpFile)) File.Delete(tmpFile);
            }
        }
    }
}
