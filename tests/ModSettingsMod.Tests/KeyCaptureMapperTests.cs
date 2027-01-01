using System;
using System.IO;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;
using ModSettingsMod.Core;
using UnityEngine;
using Xunit;

namespace ModSettingsMod.Tests
{
    public class KeyCaptureMapperTests
    {
        [Fact]
        public void TryClassifyKey_HandlesCancelClearMouseSideAndRejectsPrimaryClicks()
        {
            Assert.True(KeyCaptureMapper.TryClassifyKey(KeyCode.Escape, out _, out bool isCancel, out bool isClear));
            Assert.True(isCancel);
            Assert.False(isClear);

            Assert.True(KeyCaptureMapper.TryClassifyKey(KeyCode.Backspace, out string cleared, out isCancel, out isClear));
            Assert.False(isCancel);
            Assert.True(isClear);
            Assert.Equal("None", cleared);

            Assert.True(KeyCaptureMapper.TryClassifyKey(KeyCode.Delete, out cleared, out _, out isClear));
            Assert.True(isClear);
            Assert.Equal("None", cleared);

            Assert.False(KeyCaptureMapper.TryClassifyKey(KeyCode.Mouse0, out _, out _, out _));
            Assert.False(KeyCaptureMapper.TryClassifyKey(KeyCode.Mouse1, out _, out _, out _));
            Assert.False(KeyCaptureMapper.TryClassifyKey(KeyCode.Mouse2, out _, out _, out _));

            Assert.True(KeyCaptureMapper.TryClassifyKey(KeyCode.Mouse4, out string side, out isCancel, out isClear));
            Assert.Equal("Mouse4", side);
            Assert.False(isCancel);
            Assert.False(isClear);

            Assert.True(KeyCaptureMapper.TryClassifyKey(KeyCode.F7, out string f7, out _, out _));
            Assert.Equal("F7", f7);
        }

        [Fact]
        public void FindConflicts_DetectsOtherModBindingsAndExcludesSelf()
        {
            string root = Path.Combine(Path.GetTempPath(), "keyconflict-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Environment.SetEnvironmentVariable("CESIUM_LOADER_DIR", root);
            ModConfig.ClearCache();

            var a = ModRegistry.Register("KeyConflictA", "1.0.0");
            a.Config.SetDefault("toggleKey", "F7");
            var b = ModRegistry.Register("KeyConflictB", "1.0.0");
            b.Config.SetDefault("openKey", "F7");
            var c = ModRegistry.Register("KeyConflictC", "1.0.0");
            c.Config.SetDefault("clearKey", "None");

            var conflicts = KeyCaptureMapper.FindConflicts("KeyConflictA", "toggleKey", "F7", new[] { a, b, c }, "zh-Hans");
            Assert.Single(conflicts);
            Assert.Equal("KeyConflictB", conflicts[0].ModId);
            Assert.Equal("openKey", conflicts[0].FieldKey);

            // "None" never conflicts
            Assert.Empty(KeyCaptureMapper.FindConflicts("KeyConflictA", "toggleKey", "None", new[] { a, b, c }, "zh-Hans"));

            ModRegistry.Unregister("KeyConflictA");
            ModRegistry.Unregister("KeyConflictB");
            ModRegistry.Unregister("KeyConflictC");
        }
    }
}
