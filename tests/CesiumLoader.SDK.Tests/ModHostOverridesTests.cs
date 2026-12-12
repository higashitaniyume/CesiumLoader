using UnityEngine.SceneManagement;
using Xunit;
using CesiumLoader.SDK.Mods;

namespace CesiumLoader.SDK.Tests
{
    public sealed class ModHostOverridesTests
    {
        private sealed class EmptyMod : ModBase { }

        private sealed class SceneAndUpdateMod : ModBase
        {
            public override void OnUpdate() { }
            public override void OnSceneLoaded(Scene scene, LoadSceneMode mode) { }
            public override void OnSceneUnloaded(Scene scene) { }
        }

        [Fact]
        public void Overrides_DetectsParameterizedSceneCallbacks()
        {
            Assert.False(ModHost.Overrides(typeof(EmptyMod), "OnUpdate"));
            Assert.False(ModHost.Overrides(typeof(EmptyMod), "OnSceneLoaded", typeof(Scene), typeof(LoadSceneMode)));
            Assert.False(ModHost.Overrides(typeof(EmptyMod), "OnSceneUnloaded", typeof(Scene)));

            Assert.True(ModHost.Overrides(typeof(SceneAndUpdateMod), "OnUpdate"));
            Assert.False(ModHost.Overrides(typeof(SceneAndUpdateMod), "OnLateUpdate"));
            Assert.True(ModHost.Overrides(typeof(SceneAndUpdateMod), "OnSceneLoaded", typeof(Scene), typeof(LoadSceneMode)));
            Assert.True(ModHost.Overrides(typeof(SceneAndUpdateMod), "OnSceneUnloaded", typeof(Scene)));
        }
    }
}
