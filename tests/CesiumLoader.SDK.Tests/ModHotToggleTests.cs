using System;
using System.IO;
using System.Threading;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.Scheduling;
using Xunit;

namespace CesiumLoader.SDK.Tests
{
    public sealed class ModHotToggleTests : IDisposable
    {
        private readonly ModContext _ctx;
        private readonly ModConfig _config;
        private readonly WatchMod _mod = new WatchMod();

        private sealed class WatchMod : ModBase
        {
            public int Notifications;
            public override void OnConfigChanged() { Notifications++; }
        }

        private sealed class ExplicitMod : ModBase, IModHotToggle
        {
            public bool IsEnabled { get; private set; } = true;
            public bool Reentered;
            public void SetEnabled(bool enabled)
            {
                Reentered = ModHotToggle.TrySet(Context, !enabled);
                IsEnabled = enabled;
            }
        }

        public ModHotToggleTests()
        {
            MainThread.SetMainThreadIdForTesting(Thread.CurrentThread.ManagedThreadId);
            string id = "HotToggle" + Guid.NewGuid().ToString("N");
            _config = ModConfig.ForModId(id, TestEnv.NewTempDir("hot_toggle"));
            _ctx = ModRegistry.Register(id, assembly: typeof(WatchMod).Assembly);
            _ctx.Mod = _mod;
            _ctx.State = ModLifecycleState.Initialized;
        }

        public void Dispose() { ModRegistry.Unregister(_ctx.ModId); }

        [Theory]
        [InlineData("Enabled")]
        [InlineData("enabled")]
        public void SwitchNotifiesOnceAndPreservesUnrelatedSettings(string key)
        {
            _config.Set(key, true);
            _config.Set("pageSize", 7);
            Assert.True(_config.Save());
            int changed = 0;
            _config.Changed += _ => changed++;

            Assert.True(ModHotToggle.TrySet(_ctx, false));
            Assert.False(_config.GetBool(key));
            Assert.Contains("false", File.ReadAllText(_config.Path));
            Assert.True(ModHotToggle.TrySet(_ctx, false));
            Assert.Equal(1, changed);
            Assert.Equal(1, _mod.Notifications);
            Assert.True(ModHotToggle.TrySet(_ctx, true));
            Assert.True(_config.GetBool(key));
            Assert.Equal(7, _config.GetInt("pageSize"));
            Assert.Equal(2, changed);
            Assert.Equal(2, _mod.Notifications);
            Assert.Equal(ModLifecycleState.Initialized, _ctx.State);
            Assert.False(_ctx.IsCleaned);
        }

        [Fact]
        public void MissingAmbiguousAndNonBooleanKeysAreNotChanged()
        {
            Assert.False(ModHotToggle.TrySet(_ctx, true));
            _config.Set("Enabled", "true");
            Assert.False(ModHotToggle.TrySet(_ctx, false));
            _config.Set("Enabled", true);
            _config.Set("enabled", true);
            Assert.False(ModHotToggle.TrySet(_ctx, false));
            Assert.False(File.Exists(_config.Path));
            Assert.Equal(0, _mod.Notifications);
        }

        [Fact]
        public void ExternalChangesAreNotLostOrReplayedAfterSaving()
        {
            _config.Set("Enabled", true);
            Assert.True(_config.Save());
            File.WriteAllText(_config.Path, "{\"Enabled\":true,\"other\":42}");
            ModHost.PollConfigsOnceOffMainThread();
            Assert.False(ModHotToggle.TrySet(_ctx, false));
            Assert.True(_config.GetBool("Enabled"));
            ModHost.CheckConfigsOnMainThread(force: true);
            Assert.True(ModHotToggle.TrySet(_ctx, false));
            ModHost.CheckConfigsOnMainThread();
            Assert.False(_config.GetBool("Enabled"));
            Assert.Equal(42, _config.GetInt("other"));
            Assert.Equal(2, _mod.Notifications);
        }

        [Fact]
        public void SupportsPollingModsAndRejectsInactiveContexts()
        {
            _ctx.Mod = null;
            _config.Set("Enabled", true);
            Assert.True(ModHotToggle.TrySet(_ctx, false));
            _ctx.State = ModLifecycleState.Initializing;
            Assert.False(ModHotToggle.TrySet(_ctx, true));
            _ctx.State = ModLifecycleState.Initialized;
            _ctx.Cleanup();
            Assert.False(ModHotToggle.TrySet(_ctx, true));
        }

        [Fact]
        public void ExplicitSwitchTakesPrecedenceAndGuardsReentry()
        {
            var custom = new ExplicitMod();
            _ctx.Mod = custom;
            Assert.True(ModHotToggle.TrySet(_ctx, false));
            Assert.False(custom.IsEnabled);
            Assert.False(custom.Reentered);
            Assert.False(File.Exists(_config.Path));
        }

        [Fact]
        public void FailedSaveRestoresPreviousValueWithoutNotifying()
        {
            _config.Set("Enabled", true);
            Directory.CreateDirectory(_config.Path);
            Assert.False(ModHotToggle.TrySet(_ctx, false));
            Assert.True(_config.GetBool("Enabled"));
            Assert.True(_config.IsDirty);
            Assert.Equal(0, _mod.Notifications);
        }

        [Fact]
        public void RejectsBackgroundThread()
        {
            _config.Set("Enabled", true);
            bool changed = true;
            var worker = new Thread(() => changed = ModHotToggle.TrySet(_ctx, false));
            worker.Start();
            Assert.True(worker.Join(3000));
            Assert.False(changed);
            Assert.True(_config.GetBool("Enabled"));
        }

        [Fact]
        public void ClosedPanelDoesNotRequireGameAssemblies()
        {
            CesiumLoader.SDK.UserInterface.ModSwitchPanel.Close();
            UpdateService.RaiseUpdate();
        }
    }
}
