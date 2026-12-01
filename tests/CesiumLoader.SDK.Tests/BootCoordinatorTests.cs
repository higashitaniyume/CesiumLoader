using System;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.UserInterface;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    [Collection("BootCoordinator")]
    public sealed class BootCoordinatorTests : IDisposable
    {
        private long _clockMs;

        public BootCoordinatorTests()
        {
            _clockMs = 1000;
            BootLoadingOverlay.ResetForTesting();
            BootCoordinator.ResetForTesting(() => _clockMs);
            BootCoordinator.OverlayEnabled = false;
        }

        public void Dispose()
        {
            BootLoadingOverlay.ResetForTesting();
            BootCoordinator.ResetForTesting();
        }

        [Fact]
        public void FullLifecycle_WithoutAsyncTasks_TransitionsSmoothlyToCompleted()
        {
            BootCoordinator.OverlayEnabled = true;
            BootCoordinator.RegisterMod("ModA", "模组A");
            BootCoordinator.RegisterMod("ModB", "模组B");

            var waitSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.WaitingForGame, waitSnap.Phase);
            Assert.True(waitSnap.IsActive);
            // 登录页阶段不遮挡玩家点击
            Assert.False(waitSnap.ShouldShowOverlay);
            Assert.Equal(2, waitSnap.TotalMods);

            // 加载界面已在代码中硬编码禁用: 即使切入可玩场景也不展示遮罩
            BootCoordinator.NotifyGameTransitioning();
            var transSnap = BootCoordinator.GetSnapshot();
            Assert.False(BootCoordinator.OverlayEnabled);
            Assert.False(transSnap.ShouldShowOverlay);
            Assert.True(transSnap.GameTransitionStarted);

            BootCoordinator.NotifySettling();
            Assert.Equal(BootPhase.Settling, BootCoordinator.Phase);

            BootCoordinator.NotifyModsInitializing();
            Assert.Equal(BootPhase.InitializingMods, BootCoordinator.Phase);

            BootCoordinator.MarkModInitializing("ModA");
            BootCoordinator.MarkModInitialized("ModA");
            var midSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.InitializingMods, midSnap.Phase);
            Assert.Equal(1, midSnap.CompletedMods);
            Assert.True(midSnap.Progress > transSnap.Progress && midSnap.Progress < 1f);

            BootCoordinator.MarkModInitializing("ModB");
            BootCoordinator.MarkModInitialized("ModB");

            var doneSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.Completed, doneSnap.Phase);
            Assert.False(doneSnap.IsActive);
            Assert.False(doneSnap.ShouldShowOverlay);
            Assert.Equal(1f, doneSnap.Progress);
            Assert.Equal(2, doneSnap.CompletedMods);
        }

        [Fact]
        public void AsyncBootTasks_KeepBarrierInPreparingAssets_UntilCompleted()
        {
            BootCoordinator.OverlayEnabled = true;
            BootCoordinator.RegisterMod("CardSkinMod", "手牌卡面皮肤");
            BootCoordinator.NotifyModsInitializing();
            BootCoordinator.MarkModInitializing("CardSkinMod");

            var task = BootCoordinator.RegisterTask("card-skins", "卡面纹理预热", timeoutMs: 10000);
            BootCoordinator.MarkModInitialized("CardSkinMod");

            var prepSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.PreparingAssets, prepSnap.Phase);
            Assert.True(prepSnap.IsActive);
            Assert.False(prepSnap.ShouldShowOverlay);
            Assert.Equal(1, prepSnap.TotalTasks);
            Assert.Equal(0, prepSnap.CompletedTasks);

            task.ReportProgress(0.5f, "99/198");
            var halfSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.PreparingAssets, halfSnap.Phase);
            Assert.Contains("99/198", halfSnap.DetailText);
            Assert.True(halfSnap.Progress > prepSnap.Progress);

            task.Complete();
            var doneSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.Completed, doneSnap.Phase);
            Assert.Equal(1, doneSnap.CompletedTasks);
            Assert.Equal(1f, doneSnap.Progress);
        }

        [Fact]
        public void TaskTimeout_ReleasesBarrierInsteadOfLockingGame()
        {
            BootCoordinator.RegisterMod("SlowMod", "慢速模组");
            BootCoordinator.NotifyModsInitializing();
            BootCoordinator.MarkModInitializing("SlowMod");

            var task = BootCoordinator.RegisterTask("slow-task", "慢速预热", timeoutMs: 2000);
            BootCoordinator.MarkModInitialized("SlowMod");
            Assert.Equal(BootPhase.PreparingAssets, BootCoordinator.Phase);

            _clockMs += 2500;
            var snap = BootCoordinator.TickAndGetSnapshot();
            Assert.Equal(BootPhase.Completed, snap.Phase);
            Assert.Equal(BootTaskState.TimedOut, task.State);
            Assert.Equal(1, snap.TimedOutCount);
            Assert.NotEmpty(snap.Warnings);
        }

        [Fact]
        public void BarrierTimeout_CompletesOverdueModsAndTasks()
        {
            BootCoordinator.BarrierTimeoutMs = 3000;
            BootCoordinator.RegisterMod("HungMod", "卡住的模组");
            BootCoordinator.NotifyModsInitializing();
            BootCoordinator.MarkModInitializing("HungMod");
            Assert.Equal(BootPhase.InitializingMods, BootCoordinator.Phase);

            _clockMs += 3100;
            var snap = BootCoordinator.TickAndGetSnapshot();
            Assert.Equal(BootPhase.Completed, snap.Phase);
            Assert.Equal(1, snap.FailedMods);
            Assert.NotEmpty(snap.Warnings);
        }

        [Fact]
        public void ModContextCleanup_CompletesOwnedBootTask()
        {
            var ctx = ModRegistry.Register("TempBootTaskMod", "1.0.0");
            try
            {
                BootCoordinator.RegisterMod(ctx.ModId, "临时模组");
                BootCoordinator.NotifyModsInitializing();
                BootCoordinator.MarkModInitializing(ctx.ModId);

                var task = ctx.BeginBootTask("临时资源预热");
                BootCoordinator.MarkModInitialized(ctx.ModId);
                Assert.Equal(BootPhase.PreparingAssets, BootCoordinator.Phase);
                Assert.True(task.IsPending);

                ctx.Cleanup();
                Assert.False(task.IsPending);
                Assert.Equal(BootTaskState.Completed, task.State);
                Assert.Equal(BootPhase.Completed, BootCoordinator.Phase);
            }
            finally
            {
                ModRegistry.Unregister("TempBootTaskMod");
            }
        }

        [Fact]
        public void RegisterTask_AfterCompleted_ReturnsInertCompletedHandle()
        {
            BootCoordinator.RegisterMod("FastMod", "快速模组");
            BootCoordinator.NotifyModsInitializing();
            BootCoordinator.MarkModInitialized("FastMod");
            Assert.Equal(BootPhase.Completed, BootCoordinator.Phase);

            var lateTask = BootCoordinator.RegisterTask("late", "迟到任务");
            Assert.False(lateTask.IsPending);
            Assert.Equal(BootTaskState.Completed, lateTask.State);
            Assert.Equal(BootPhase.Completed, BootCoordinator.Phase);
        }

        [Fact]
        public void OverlayDisabled_NeverShowsOverlay_ButStillTracksPhase()
        {
            BootCoordinator.OverlayEnabled = false;
            BootCoordinator.RegisterMod("ModA", "模组A");
            BootCoordinator.NotifyGameTransitioning();
            BootCoordinator.NotifyModsInitializing();

            var snap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.InitializingMods, snap.Phase);
            Assert.False(snap.ShouldShowOverlay);
        }

        [Fact]
        public void LoadingOverlay_WithoutUGui_DegradesSafelyAndDoesNotBlockInput()
        {
            if (WidgetService.IsAvailable) return;

            BootCoordinator.OverlayEnabled = true;
            BootCoordinator.RegisterMod("ModA", "模组A");
            BootCoordinator.NotifyGameTransitioning();
            BootLoadingOverlay.EnsureInstalled();

            BootLoadingOverlay.Tick();
            Assert.False(BootLoadingOverlay.IsVisible);
            Assert.False(BootLoadingOverlay.IsBlockingInput);
            Assert.False(UiService.ShouldBlockGameInput);

            BootCoordinator.NotifyModsInitializing();
            BootCoordinator.MarkModInitialized("ModA");
            BootLoadingOverlay.Tick();
            Assert.Equal(BootPhase.Completed, BootCoordinator.Phase);
            Assert.False(BootLoadingOverlay.IsVisible);
        }

        [Fact]
        public void Timeline_IncludesEveryModAndFinalWelcomeHighlight()
        {
            BootCoordinator.OverlayEnabled = true;
            BootCoordinator.RegisterMod("AlphaMod", "测试模组甲");
            BootCoordinator.RegisterMod("BetaMod", "测试模组乙");
            BootCoordinator.NotifyGameTransitioning();
            BootCoordinator.NotifySettling();
            BootCoordinator.NotifyModsInitializing();

            BootCoordinator.MarkModInitializing("AlphaMod");
            _clockMs += 120;
            BootCoordinator.MarkModInitialized("AlphaMod");

            BootCoordinator.MarkModInitializing("BetaMod");
            _clockMs += 80;
            BootCoordinator.MarkModInitialized("BetaMod", new InvalidOperationException("boom"));

            BootCoordinator.UpdatePlayerNick("TenkinMori");
            var snap = BootCoordinator.GetSnapshot();

            Assert.Equal(BootPhase.Completed, snap.Phase);
            Assert.NotNull(snap.Timeline);
            Assert.Contains(snap.Timeline, e => e.Id == "mod:AlphaMod" && e.Status == BootTimelineStatus.Succeeded && e.DurationMs == 120);
            Assert.Contains(snap.Timeline, e => e.Id == "mod:BetaMod" && e.Status == BootTimelineStatus.Warning && e.DurationMs == 80);
            Assert.Contains(snap.Timeline, e => e.Id == "__welcome__" && e.Status == BootTimelineStatus.Highlight && e.Title.Contains("TenkinMori"));
        }

        [Fact]
        public void ModTask_UpdatesOwnedModTimelineRowWithoutDuplicating()
        {
            var ctx = ModRegistry.Register("SkinModTest", "1.0.0");
            try
            {
                BootCoordinator.RegisterMod(ctx.ModId, "皮肤测试");
                BootCoordinator.NotifyModsInitializing();
                BootCoordinator.MarkModInitializing(ctx.ModId);

                var task = ctx.BeginBootTask("预热卡图");
                _clockMs += 50;
                BootCoordinator.MarkModInitialized(ctx.ModId);

                task.ReportProgress(0.5f, "50/100");
                var midSnap = BootCoordinator.GetSnapshot();
                Assert.Single(midSnap.Timeline, e => e.Id == "mod:" + ctx.ModId);
                var rowMid = System.Linq.Enumerable.First(midSnap.Timeline, e => e.Id == "mod:" + ctx.ModId);
                Assert.Equal(BootTimelineStatus.Active, rowMid.Status);
                Assert.Equal("50/100", rowMid.SubText);

                _clockMs += 150;
                task.Complete();
                var endSnap = BootCoordinator.GetSnapshot();
                var rowEnd = System.Linq.Enumerable.First(endSnap.Timeline, e => e.Id == "mod:" + ctx.ModId);
                Assert.Equal(BootTimelineStatus.Succeeded, rowEnd.Status);
                Assert.Equal(200, rowEnd.DurationMs);
            }
            finally
            {
                ModRegistry.Unregister("SkinModTest");
            }
        }

        [Fact]
        public void WaitForClickEnabled_CanBeToggledViaPropertyAndSnapshot()
        {
            // 默认自动进入(false); 打开后要等点击, 关回去又恢复自动进入
            Assert.False(BootCoordinator.WaitForClickEnabled);
            BootCoordinator.WaitForClickEnabled = true;
            Assert.True(BootCoordinator.WaitForClickEnabled);

            BootCoordinator.RegisterMod("ModA", "模组A");
            var snap = BootCoordinator.GetSnapshot();
            Assert.True(snap.WaitForClick);

            BootCoordinator.WaitForClickEnabled = false;
            Assert.False(BootCoordinator.WaitForClickEnabled);
            Assert.False(BootCoordinator.GetSnapshot().WaitForClick);
        }

        [Fact]
        public void LoginTimeout_WithoutTransition_NeverShowsOverlayAndCompletesCleanly()
        {
            BootCoordinator.OverlayEnabled = true;
            BootCoordinator.RegisterMod("ModA", "模组A");
            BootCoordinator.RegisterMod("ModB", "模组B");

            // 停留在登录页超过 30 秒: 启动门超时触发各模组初始化, 但并未切入可玩场景
            BootCoordinator.MarkModInitializing("ModA");
            var midSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.InitializingMods, midSnap.Phase);
            Assert.False(midSnap.ShouldShowOverlay);

            BootCoordinator.MarkModInitialized("ModA");
            BootCoordinator.MarkModInitializing("ModB");
            BootCoordinator.MarkModInitialized("ModB");

            // 即使启动门未放行(_gateReleased == false), 所有模组完成时也应干净结束, 不卡在 95%
            var doneSnap = BootCoordinator.GetSnapshot();
            Assert.Equal(BootPhase.Completed, doneSnap.Phase);
            Assert.False(doneSnap.ShouldShowOverlay);
            Assert.Equal(1f, doneSnap.Progress);
        }

        [Fact]
        public void BootMascotPlayer_OfflineEnvironment_DegradesSafelyAndUsesOfficialKeys()
        {
            Assert.Equal("Hero107_04_Walk_PC", BootMascotPool.DefaultMascotKey);

            var settings = new BootOverlaySettings();
            settings.Normalize();

            using (var player = new BootMascotPlayer(null, null, settings))
            {
                player.StartLoad();
                player.Tick(0.016f);
                player.Tick(0.5f);
            }
        }
    }
}
