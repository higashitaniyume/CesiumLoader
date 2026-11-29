using System.Runtime.CompilerServices;
using Core.Scene;
using GameLogic;
using Tools;
using UI;

namespace CesiumLoader.SDK.Mods
{
    internal enum GameBootStatus
    {
        NotProbed,
        SceneManagerMissing,
        NoScene,
        Login,
        NonPlayableScene,
        UiManagerMissing,
        NoPanel,
        ProbeError,
        Ready
    }

    /// <summary>
    /// "游戏是否已经启动完成"的只读探测。
    ///
    /// 硬性约束: <b>只读, 绝不触发懒构造</b>。
    ///  - <see cref="SimpleSingletonProvider{T}"/> 的 <c>inst</c> 是懒构造: 取不到就 <c>new T()</c>,
    ///    启动早期调用会造出一个游戏自己都不认识的半成品单例, 之后游戏按自己的实例继续跑,
    ///    结果是原生段直接终止(0x80000003 / 0xC0000005), 托管侧 try/catch 救不回来。
    ///    所以这里一律先用 <c>hasInstance</c>(纯静态字段判空)确认游戏已经自己建好, 再读实例。
    ///  - 所有成员都在主线程被调用(由 <see cref="StartupGate"/> 的 UniTask 续体保证)。
    ///
    /// 判定为"已就绪"的条件: 已经进入可玩场景(不是 None/Login) 且 已经有一个面板打开。
    /// 这两条一起排除了"场景正在切、面板刚被卸掉"的中间态 —— 旧实现里那 30 秒同时覆盖了这两个阶段。
    /// </summary>
    internal static class GameBootProbe
    {
        /// <summary>读取游戏是否已就绪以及尚未满足的条件。</summary>
        internal static GameBootStatus ReadStatus()
        {
            if (!SimpleSingletonProvider<SceneManager>.hasInstance) return GameBootStatus.SceneManagerMissing;

            SceneManager scenes = SimpleSingletonProvider<SceneManager>.inst;
            SceneType? scene = scenes?.currentType?.Value;
            if (!scene.HasValue || scene.Value == SceneType.None) return GameBootStatus.NoScene;
            if (scene.Value == SceneType.Login) return GameBootStatus.Login;
            if (!IsPlayableScene(scene.Value)) return GameBootStatus.NonPlayableScene;

            if (!SimpleSingletonProvider<UIManager>.hasInstance) return GameBootStatus.UiManagerMissing;
            UIManager ui = SimpleSingletonProvider<UIManager>.inst;
            if (ui == null) return GameBootStatus.UiManagerMissing;
            return ui.currentPanel == null ? GameBootStatus.NoPanel : GameBootStatus.Ready;
        }

        /// <summary>
        /// 游戏是否已开始从登录页切入可玩场景(如 Home / Battle)。
        /// 在登录回包 InitAccount、播放过场 SceneCutIn(loading.isShowing) 或切场景 Begin 时即返回 true,
        /// 从而在游戏自带 LoadingWindow 画出前抢先覆盖; 停留在登录页未点进入时始终为 false。
        /// </summary>
        internal static bool IsTransitioningToPlayableScene()
        {
            try { return IsTransitioningCore(); }
            catch { return false; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsTransitioningCore()
        {
            if (SimpleSingletonProvider<GameLogicManager>.hasInstance)
            {
                var glm = SimpleSingletonProvider<GameLogicManager>.inst;
                if (glm != null && glm.initialize) return true;
            }

            if (SimpleSingletonProvider<UIManager>.hasInstance)
            {
                var ui = SimpleSingletonProvider<UIManager>.inst;
                if (ui != null && ui.loading != null && ui.loading.isShowing)
                    return true;
            }

            if (!SimpleSingletonProvider<SceneManager>.hasInstance) return false;

            SceneManager scenes = SimpleSingletonProvider<SceneManager>.inst;
            if (scenes == null) return false;

            if (scenes.currentType != null && IsPlayableScene(scenes.currentType.Value))
                return true;

            Scene loading = scenes.loadingScene != null ? scenes.loadingScene.Value : null;
            return loading != null
                && loading.stateType == SceneStateType.Begin
                && IsPlayableScene(loading.sceneType);
        }

        /// <summary>
        /// 只读读取当前登录玩家昵称(未登录、未加载游戏程序集或单例未初始化时返回 null)。
        /// </summary>
        internal static string TryReadPlayerNick()
        {
            try { return ReadPlayerNickCore(); }
            catch { return null; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ReadPlayerNickCore()
        {
            if (!SimpleSingletonProvider<GameLogicManager>.hasInstance) return null;
            var glm = SimpleSingletonProvider<GameLogicManager>.inst;
            var nick = glm?.account?.GetPlayerInfo()?.Nick;
            return string.IsNullOrWhiteSpace(nick) ? null : nick.Trim();
        }

        /// <summary>当前场景类型是否已经过了启动阶段(登录/无场景都算没就绪)。</summary>
        private static bool IsPlayableScene(SceneType type)
        {
            switch (type)
            {
                case SceneType.Home:
                case SceneType.Battle:
                case SceneType.SinglePlayer:
                case SceneType.SelectMusic:
                case SceneType.Music:
                    return true;
                default:
                    return false;
            }
        }
    }
}
