using System;
using System.Collections.Generic;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;
using ModSettingsMod.Core;
using Xunit;

namespace ModSettingsMod.Tests
{
    public class SessionEditTrackerTests
    {
        private static ModContext MakeContext(string modId, out string root)
        {
            root = Path.Combine(Path.GetTempPath(), "tracker-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "mods", modId));
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", root);
            ModConfig.ClearCache();
            ModRegistry.Unregister(modId);
            var ctx = ModRegistry.Register(modId, "1.0.0");
            ctx.Config.SetDefault("enabled", true);
            ctx.Config.SetDefault("opacity", 0.5);
            ctx.Config.SetDefault("fontSize", 20);
            ctx.Config.Save();
            return ctx;
        }

        [Fact]
        public void DebounceBatching_Waits500msAndMergesMultipleKeys()
        {
            var ctx = MakeContext("DebounceMod", out _);
            DateTime now = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);

            var persistCalls = new List<Dictionary<string, object>>();
            var tracker = new SessionEditTracker(
                () => now,
                (c, updates, persist) =>
                {
                    if (persist)
                        persistCalls.Add(new Dictionary<string, object>(updates));
                    return c.Config.ApplyExternalValues(updates, persist, invokeChanged: true);
                });

            tracker.ApplyEdit(ctx, "opacity", 0.75, deferDiskSave: true);
            tracker.ApplyEdit(ctx, "fontSize", 28, deferDiskSave: true);

            // Immediate memory preview, no disk persist yet
            Assert.Empty(persistCalls);
            Assert.Equal(0.75, ctx.Config.GetDouble("opacity"));
            Assert.Equal(28, ctx.Config.GetInt("fontSize"));
            Assert.True(tracker.HasPendingFlush);

            // At +400ms, still debounced
            now = now.AddMilliseconds(400);
            Assert.Null(tracker.TickDebounce());
            Assert.Empty(persistCalls);

            // At +550ms, flushes single merged batch
            now = now.AddMilliseconds(150);
            var flushed = tracker.TickDebounce();
            Assert.NotNull(flushed);
            Assert.Single(flushed);
            Assert.Single(persistCalls);
            Assert.Equal(0.75, Convert.ToDouble(persistCalls[0]["opacity"]));
            Assert.Equal(28, Convert.ToInt32(persistCalls[0]["fontSize"]));
            Assert.False(tracker.HasPendingFlush);

            ModRegistry.Unregister("DebounceMod");
        }

        [Fact]
        public void UndoAndResetDefaults_RestoreExpectedValues()
        {
            var ctx = MakeContext("UndoMod", out _);
            var tracker = new SessionEditTracker();

            Assert.False(tracker.HasUndo(ctx));
            tracker.ApplyEdit(ctx, "opacity", 0.9, deferDiskSave: false);
            tracker.ApplyEdit(ctx, "fontSize", 32, deferDiskSave: false);
            Assert.True(tracker.HasUndo(ctx));

            Assert.Equal(ConfigApplyOutcome.AppliedAndSaved, tracker.UndoSession(ctx));
            Assert.Equal(0.5, ctx.Config.GetDouble("opacity"));
            Assert.Equal(20, ctx.Config.GetInt("fontSize"));
            Assert.False(tracker.HasUndo(ctx));

            tracker.ApplyEdit(ctx, "enabled", false, deferDiskSave: false);
            tracker.ApplyEdit(ctx, "fontSize", 44, deferDiskSave: false);
            Assert.Equal(ConfigApplyOutcome.AppliedAndSaved, tracker.ResetFieldToDefault(ctx, "fontSize"));
            Assert.Equal(20, ctx.Config.GetInt("fontSize"));
            Assert.False(ctx.Config.GetBool("enabled"));

            Assert.Equal(ConfigApplyOutcome.AppliedAndSaved, tracker.ResetAllToDefaults(ctx));
            Assert.True(ctx.Config.GetBool("enabled"));
            Assert.Equal(0.5, ctx.Config.GetDouble("opacity"));

            ModRegistry.Unregister("UndoMod");
        }
    }
}
