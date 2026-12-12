using System;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Runtime;

namespace CesiumLoader.SDK.Mods
{
    /// <summary>
    /// mod 生命周期基座。
    ///
    /// 两种用法, 可共存:
    ///
    /// 1) 旧式(保持完全兼容, 现有 mod 无需改动):
    ///    <code>ModBase.Run(init: OnInit, tick: OnTick, tag: "MyMod");</code>
    ///    等 delayMs(默认 30 秒)后执行 init; 传了 tick 则每秒执行一次, 不传则纯事件驱动不空转。
    ///
    /// 2) 新式(面向对象生命周期, 推荐新 mod 使用):
    ///    <code>
    ///    public sealed class MyMod : ModBase
    ///    {
    ///        public override void OnInitialize() { }
    ///        public override void OnUpdate() { }
    ///        public override void OnUnload() { }
    ///    }
    ///    // ModEntry.Main():
    ///    ModBase.Run(new MyMod());
    ///    </code>
    ///    新式会自动: 注册 ModContext / 主线程回调 / 场景事件, 并在卸载时自动退订全部订阅。
    ///
    /// 关键: <c>delayMs</c> 是<b>启动上限</b>而不是固定等待 —— 游戏一就绪就初始化,
    /// 最坏情况才等满这个时长(游戏启动早期访问 NetManager/UIManager 等会触发 0x80000003
    /// 崩溃, 所以必须有上限兜底, 见 <see cref="StartupGate"/>)。
    /// </summary>
    public abstract class ModBase : IMod
    {
        // =====================================================================
        // 旧 API —— 签名与行为保持不变, 保证已编译的 mod 继续工作
        // =====================================================================

        /// <summary>
        /// 启动 mod: 等游戏就绪(最多 delayMs)后执行 init。若传了 tick, 之后每秒执行一次;
        /// 否则 init 完成后结束(事件驱动模式, 无轮询开销)。
        /// </summary>
        /// <param name="init">初始化(订阅事件/读配置)。可为 null。</param>
        /// <param name="tick">可选每秒轮询。null = 纯事件驱动, 无轮询。</param>
        /// <param name="delayMs">启动上限, 默认 30 秒: 游戏就绪即初始化, 最坏才等满(兜底防启动早期崩溃)。</param>
        /// <param name="tag">日志来源标签。</param>
        public static void Run(Action init, Action tick = null, int delayMs = 30000, string tag = "MOD")
        {
            if (ModHost.IsQuitting) return;
            ModHost.EnsureQuitHookInstalled();
            ModContext ctx = null;
            try { ctx = RegisterLegacyCallbacks(init, tick); } catch { }
            string bootId = ctx != null ? ctx.ModId : (string.IsNullOrEmpty(tag) ? "MOD" : tag);
            string displayName = !string.IsNullOrEmpty(tag) && !string.Equals(tag, "MOD", StringComparison.Ordinal)
                ? tag
                : bootId;
            BootCoordinator.RegisterMod(bootId, displayName);
            RunAsync(init, tick, delayMs, tag, ctx, bootId).Forget();
        }

        internal static ModContext RegisterLegacyCallbacks(Action init, Action tick)
        {
            return ModRegistry.GetOrRegister(init?.Method.DeclaringType?.Assembly ?? tick?.Method.DeclaringType?.Assembly);
        }

        private static async UniTaskVoid RunAsync(Action init, Action tick, int delayMs, string tag,
            ModContext ctx, string bootId)
        {
            SdkLog.Write(tag, "=== Main 被调用 ===");
            try
            {
                // 启动门: 游戏就绪即初始化, 最坏等满 delayMs —— 保证不会在启动早期碰单例
                if (delayMs > 0)
                {
                    try { await StartupGate.WaitAndSettleAsync(delayMs, tag); }
                    catch (Exception e) { SdkLog.Write(tag, "启动门异常(继续初始化): " + e.Message); }
                }
                else
                {
                    BootCoordinator.NotifyModsInitializing();
                }
                if (ModHost.IsQuitting)
                {
                    BootCoordinator.MarkModInitialized(bootId);
                    return;
                }
                SdkLog.Write(tag, "启动门结束, 开始初始化");

                // 新式路径依赖 ModContext; 旧式路径也顺带登记上下文, 让 Logger/Config 可用
                // 异步恢复后的调用者属于 SDK/UniTask，不能用 GetCallingAssembly 找 mod。
                // init 的声明类型始终属于实际 mod，反射调用与解释器执行也不依赖调用栈。
                if (ctx == null)
                {
                    try { ctx = RegisterLegacyCallbacks(init, tick); } catch { }
                }
                if (ctx != null) ctx.State = ModLifecycleState.Initializing;
                BootCoordinator.MarkModInitializing(bootId);

                Exception initError = null;
                MainThread.Run(() =>
                {
                    try { init?.Invoke(); }
                    catch (Exception e) { initError = e; }
                });
                if (initError != null)
                {
                    if (ctx != null)
                    {
                        ctx.LastError = initError;
                        ctx.State = ModLifecycleState.Failed;
                    }
                    SdkLog.Write(tag, "init 异常: " + initError);
                }
                else if (ctx != null)
                {
                    ctx.State = ModLifecycleState.Initialized;
                }
                BootCoordinator.MarkModInitialized(bootId, initError);

                // 事件驱动: 无 tick = init 完成后结束, 不空转
                if (tick == null) return;

                while (!ModHost.IsQuitting)
                {
                    try { tick(); }
                    catch (Exception e) { SdkLog.Write(tag, "tick 异常: " + e.Message); }
                    await UniTask.Delay(1000, ignoreTimeScale: true);
                }
            }
            catch (Exception e)
            {
                SdkLog.Write(tag, "运行循环异常: " + e);
            }
        }

        // =====================================================================
        // 新 API —— 面向对象生命周期
        // =====================================================================

        /// <summary>
        /// 启动一个 <see cref="ModBase"/> 子类实例(新式生命周期)。
        /// 返回同一实例便于链式使用。
        /// </summary>
        /// <param name="mod">mod 实例。</param>
        /// <param name="delayMs">启动上限, 默认 30 秒(游戏就绪即提前初始化)。</param>
        /// <param name="tag">日志标签, 默认用 mod 名。</param>
        public static T Run<T>(T mod, int delayMs = 30000, string tag = null) where T : ModBase
        {
            ModHost.Start(mod, delayMs, tag);
            return mod;
        }

        /// <summary>本 mod 的上下文(由程序集自动解析, 从未注册时为 null)。</summary>
        public ModContext Context
        {
            get
            {
                try { return ModRegistry.ForAssembly(GetType().Assembly) ?? ModRegistry.GetOrRegister(GetType().Assembly); }
                catch { return null; }
            }
        }

        /// <summary>当前生命周期状态。</summary>
        public ModLifecycleState State
        {
            get { var c = Context; return c != null ? c.State : ModLifecycleState.None; }
        }

        /// <summary>本 mod 的日志器(自动带上 mod 标签)。</summary>
        public ModLogger Log
        {
            get { var c = Context; return c != null ? c.Logger : new ModLogger(GetType().Name); }
        }

        /// <summary>本 mod 的配置(自动落盘到 mods\{ModId}\config.json)。</summary>
        public ModConfig Config
        {
            get { var c = Context; return c != null ? c.Config : null; }
        }

        /// <summary>显示名(默认类型名)。</summary>
        public virtual string Name { get { return GetType().Name; } }

        /// <summary>版本(默认 1.0.0; 若程序集带 [ModManifest] 建议与之一致)。</summary>
        public virtual string Version { get { return "1.0.0"; } }

        /// <summary>作者。</summary>
        public virtual string Author { get { return ""; } }

        /// <summary>描述。</summary>
        public virtual string Description { get { return ""; } }

        /// <summary>程序集加载后、启动门前(主线程)。此阶段不要访问游戏单例。</summary>
        public virtual void OnLoad() { }

        /// <summary>初始化(游戏就绪后, 主线程执行; 最晚在启动上限到点时执行)。</summary>
        public virtual void OnInitialize() { }

        /// <summary>场景加载完成(主线程)。</summary>
        public virtual void OnSceneLoaded(Scene scene, LoadSceneMode mode) { }

        /// <summary>场景卸载(主线程)。</summary>
        public virtual void OnSceneUnloaded(Scene scene) { }

        /// <summary>每帧(主线程)。仅当子类覆写时才注册, 不覆写则无开销。</summary>
        public virtual void OnUpdate() { }

        /// <summary>每帧 LateUpdate(主线程)。仅当子类覆写时才注册。</summary>
        public virtual void OnLateUpdate() { }

        /// <summary>IMGUI 绘制时机。仅当 UI 渲染后端可用时才会被调用。</summary>
        public virtual void OnGUI() { }

        /// <summary>配置发生变化且已重载后调用(主线程)。</summary>
        public virtual void OnConfigChanged() { }

        /// <summary>卸载。SDK 已在调用前清理该 mod 的订阅/协程/UI。</summary>
        public virtual void OnUnload() { }
    }
}
