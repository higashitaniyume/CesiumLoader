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

            // 切入可玩场景后立刻允许展示加载页面
            BootCoordinator.NotifyGameTransitioning();
            var transSnap = BootCoordinator.GetSnapshot();
            Assert.True(transSnap.ShouldShowOverlay);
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
            Assert.True(prepSnap.ShouldShowOverlay);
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
    }
}
