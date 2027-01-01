using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.SceneManagement;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Diagnostics;
using CesiumLoader.SDK.Internals;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Networking;
using CesiumLoader.SDK.Runtime;
using CesiumLoader.SDK.Scenes;
using CesiumLoader.SDK.Scheduling;
using CesiumLoader.SDK.UserInterface;

namespace CesiumLoader.SDK.Mods
{
    /// <summary>
    /// 生命周期驱动器: 把一个 <see cref="IMod"/> 从 OnLoad 推进到 OnUnload,
    /// 并在这个过程中完成"主线程保证 + 订阅登记 + 卸载自动清理"。
    ///
    /// 线程约定:
    ///  - OnLoad/OnInitialize/OnUpdate/OnLateUpdate/OnSceneLoaded/OnUnload 全部在主线程执行。
    ///  - 启动门用 UniTask.Delay(与既有 ModBase.Run 相同机制)从 boot 线程切回主线程。
    ///
    /// 启动门: <c>delayMs</c> 是<b>等待上限</b>, 不是固定等待 —— 游戏一旦就绪就立即初始化,
    /// 最坏情况才等满 <c>delayMs</c>(见 <see cref="StartupGate"/>)。
    /// </summary>
    public static class ModHost
    {
        /// <summary>默认启动上限: 游戏未就绪时最多等这么久(与旧 API 的固定延迟一致)。</summary>
        public const int DefaultDelayMs = 30000;

        private static int _quitHookInstalled;
        private static int _stopAllStarted;
        private static volatile bool _quitting;

        /// <summary>游戏/宿主是否已进入退出卸载流程。</summary>
        public static bool IsQuitting { get { return _quitting; } }

        /// <summary>启动一个 mod(不阻塞调用者)。</summary>
        /// <param name="mod">mod 实例。</param>
        /// <param name="delayMs">启动上限(毫秒): 游戏就绪即初始化, 最多等到这么久; &lt;= 0 表示不等待。</param>
        /// <param name="tag">日志标签, 默认用 mod 名。</param>
        public static void Start(IMod mod, int delayMs = DefaultDelayMs, string tag = null)
        {
            if (mod == null || _quitting) return;

            EnsureQuitHookInstalled();

            Type type = mod.GetType();
            string label = string.IsNullOrEmpty(tag) ? (mod.Name ?? type.Name) : tag;

            ModContext ctx = null;
            try { ctx = ModRegistry.GetOrRegister(type.Assembly, mod.Version, mod.Author, mod.Description); }
            catch (Exception e) { SdkLog.Error(label, "注册 mod 上下文失败: " + e.Message); }

            if (ctx == null)
            {
                try { ctx = ModRegistry.Register(type.Name, mod.Version, mod.Author, mod.Description, type.Assembly); }
                catch (Exception e) { SdkLog.Error(label, "创建 mod 上下文失败: " + e.Message); }
            }

            // 注: 这里**不做**运行期的游戏程序集比对 —— 热更环境里读不到程序集身份
            // (HybridCLR 裁剪了 Assembly.ManifestModule), 一旦去读就是 JIT 期抛
            // MissingMethodException, 异常从模组入口逃出去, 模组全部起不来(3.7.2 的教训)。
            // 真正的兜底是回调护栏(ModCallbackGuard) + 每次热更重编译全部模组。

            string bootId = ctx != null ? ctx.ModId : label;
            BootCoordinator.RegisterMod(bootId, mod.Name ?? label);

            SdkLog.Info(label, "生命周期开始: " + (mod.Name ?? type.Name) +
                              " v" + mod.Version + " (启动上限 " + delayMs + "ms)");

            RunLifecycleAsync(mod, ctx, delayMs, label, bootId).Forget();
        }

        /// <summary>手动卸载一个已启动的 mod。</summary>
        public static void Stop(IMod mod, string tag = null)
        {
            if (mod == null) return;
            string label = string.IsNullOrEmpty(tag) ? (mod.Name ?? mod.GetType().Name) : tag;

            var ctx = mod.Context;
            if (ctx != null && ctx.State == ModLifecycleState.Stopped)
            {
                SdkLog.Debug(label, "已卸载, 忽略重复 Stop");
                return;
            }

            SdkLog.Info(label, "开始卸载");
            if (ctx != null) ctx.Cleanup();          // 自动退订事件/Update/协程/UI/对象
            SafeOnMain(label, "OnUnload", mod.OnUnload);
            if (ctx != null)
            {
                ctx.Mod = null;
                ctx.State = ModLifecycleState.Stopped;
            }
            SdkLog.Info(label, "卸载完成");
        }

        /// <summary>
        /// 卸载全部已注册 mod(幂等, 逆序执行)。
        /// 游戏正常退出时由 <c>Application.quitting</c> 在主线程自动触发,
        /// 让每个 mod 的 <see cref="IMod.OnUnload"/> 能在 <c>il2cpp_shutdown</c> 等待托管线程前完成清理。
        /// </summary>
        public static void StopAll(string reason = null)
        {
            _quitting = true;
            if (Interlocked.Exchange(ref _stopAllStarted, 1) != 0) return;

            var startedAt = DateTime.UtcNow;
            string suffix = string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")";
            SdkLog.Info("ModHost", "开始卸载全部模组" + suffix);

            var contexts = ModRegistry.All;
            int unloaded = 0;
            for (int i = contexts.Count - 1; i >= 0; i--)
            {
                var ctx = contexts[i];
                if (ctx == null || ctx.State == ModLifecycleState.Stopped) continue;

                var mod = ctx.Mod;
                string label = !string.IsNullOrEmpty(ctx.ModId)
                    ? ctx.ModId
                    : (mod != null ? (mod.Name ?? mod.GetType().Name) : "Unknown");

                try { ctx.Cleanup(); }
                catch (Exception e) { SdkLog.ReportCrash(label, "Cleanup", e); }

                if (mod != null)
                {
                    try { mod.OnUnload(); }
                    catch (Exception e) { SdkLog.ReportCrash(label, "OnUnload", e); }
                    unloaded++;
                }

                ctx.Mod = null;
                ctx.State = ModLifecycleState.Stopped;
            }

            try { MainThread.Shutdown(); } catch { }

            long elapsedMs = (long)(DateTime.UtcNow - startedAt).TotalMilliseconds;
            SdkLog.Info("ModHost", "全部模组卸载完成: " + unloaded + " 个已调用 OnUnload, 共 " + contexts.Count + " 个上下文 (" + elapsedMs + " ms)");
        }

        internal static void EnsureQuitHookInstalled()
        {
            if (Interlocked.CompareExchange(ref _quitHookInstalled, 1, 0) != 0) return;

            if (UnityCall.HookApplicationQuitting(OnApplicationQuitting))
            {
                SdkLog.Info("ModHost", "已挂钩 Application.quitting，游戏退出时将自动触发模组 OnUnload");
                RpcCallbackGuard.StartAutoWatch();
            }
        }

        private static void OnApplicationQuitting()
        {
            MainThread.ConfirmMainThread();
            StopAll("Application.quitting");
        }

        internal static void ResetQuitStateForTesting()
        {
            _quitting = false;
            Interlocked.Exchange(ref _stopAllStarted, 0);
        }

        private static async UniTaskVoid RunLifecycleAsync(IMod mod, ModContext ctx, int delayMs, string label, string bootId)
        {
            // ---- OnLoad: 主线程, 立即执行(不等待启动门) ----
            // 提前绑定 ctx.Mod，确保若在启动门等待期间退出，StopAll() 仍能调用 OnUnload()；
            // NotifyConfigChanged 仅在 ctx.State == Initialized 时派发，不会提前触发 OnConfigChanged。
            if (ctx != null)
            {
                ctx.Mod = mod;
                ctx.State = ModLifecycleState.Loaded;
            }
            SafeOnMain(label, "OnLoad", mod.OnLoad);

            // ---- 启动门: 游戏就绪即初始化; 最坏等到 delayMs(旧实现是固定等满 delayMs) ----
            if (delayMs > 0)
            {
                try { await StartupGate.WaitAndSettleAsync(delayMs, label); }
                catch (Exception e) { SdkLog.Warn(label, "启动门异常(继续初始化): " + e.Message); }
            }
            else
            {
                BootCoordinator.NotifyModsInitializing();
            }

            if (_quitting || (ctx != null && ctx.State == ModLifecycleState.Stopped))
            {
                BootCoordinator.MarkModInitialized(bootId);
                return;
            }

            // 首次进入模组初始化阶段时执行一次运行时兼容性探针（检测外来静态补丁 / 共存框架 / 关键反射接口）
            RuntimeCompatibilityProbe.RunOnce();

            // ---- OnInitialize: 主线程 ----
            if (ctx != null) ctx.State = ModLifecycleState.Initializing;
            BootCoordinator.MarkModInitializing(bootId);

            Exception initError = null;
            MainThread.Run(() =>
            {
                try { mod.OnInitialize(); }
                catch (Exception e) { initError = e; }
            });

            if (initError != null)
            {
                if (ctx != null)
                {
                    ctx.LastError = initError;
                    ctx.State = ModLifecycleState.Failed;
                    ctx.Cleanup();
                }
                BootCoordinator.MarkModInitialized(bootId, initError);
                SdkLog.ReportCrash(label, "OnInitialize", initError);
                SafeOnMain(label, "OnUnload(初始化失败)", mod.OnUnload);
                return;
            }

            // ---- 注册每帧回调 / 场景事件 / GUI(只注册真正覆写了的) ----
            try
            {
                Type type = mod.GetType();

                if (Overrides(type, "OnUpdate"))
                    UpdateService.SubscribeUpdate(mod.OnUpdate, ctx, label + ".OnUpdate");

                if (Overrides(type, "OnLateUpdate"))
                    UpdateService.SubscribeLateUpdate(mod.OnLateUpdate, ctx, label + ".OnLateUpdate");

                bool wantSceneLoaded = Overrides(type, "OnSceneLoaded", typeof(Scene), typeof(LoadSceneMode));
                bool wantSceneUnloaded = Overrides(type, "OnSceneUnloaded", typeof(Scene));
                if (wantSceneLoaded)
                    SceneService.SubscribeSceneLoaded(mod.OnSceneLoaded, ctx);
                if (wantSceneUnloaded)
                    SceneService.SubscribeSceneUnloaded(mod.OnSceneUnloaded, ctx);

                if (Overrides(type, "OnGUI"))
                    UiService.RegisterGuiCallback(mod.OnGUI, ctx, label + ".OnGUI");
            }
            catch (Exception e)
            {
                if (ctx != null)
                {
                    ctx.LastError = e;
                    ctx.State = ModLifecycleState.Failed;
                    ctx.Cleanup();
                }
                BootCoordinator.MarkModInitialized(bootId, e);
                SdkLog.ReportCrash(label, "注册回调", e);
                return;
            }

            // 初始化完成后才挂上实例: 启动延迟/初始化期间外部改配置时,
            // CheckConfigsOnMainThread 不会提前调用 OnConfigChanged。
            if (ctx != null)
            {
                ctx.Mod = mod;
                ctx.State = ModLifecycleState.Initialized;
            }
            BootCoordinator.MarkModInitialized(bootId);
            SdkLog.Info(label, "初始化完成 (状态: Initialized)");
        }

        /// <summary>
        /// 判断子类是否覆写了某个生命周期方法(避免给空实现装每帧回调)。
        /// 非 ModBase 的 IMod 实现一律视为已覆写。
        /// </summary>
        internal static bool Overrides(Type type, string methodName, params Type[] parameterTypes)
        {
            try
            {
                var sig = parameterTypes ?? Type.EmptyTypes;
                var method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance,
                    null, sig, null);
                if (method == null) return false;
                return method.DeclaringType != typeof(ModBase);
            }
            catch { return true; }
        }

        private const int ConfigPollIntervalMs = 1000;
        private static readonly object _pendingConfigLock = new object();
        private static readonly Dictionary<ModConfig, PendingConfigReload> _pendingConfigReloads =
            new Dictionary<ModConfig, PendingConfigReload>();
        private static volatile int _pendingConfigCount;
        private static volatile bool _configPollerStarted;

        private struct PendingConfigReload
        {
            public ModContext Context;
            public ModConfig Config;
            public string Text;
        }

        /// <summary>
        /// 轮询所有活跃 mod 的配置, 若文件修改则热重载并在主线程调用 OnConfigChanged。
        /// 正常路径(force=false)由后台线程每秒完成磁盘读取与比对, 主线程仅在确实有变更时
        /// 零阻塞地消费队列并派发 Changed / OnConfigChanged, 避免每秒主线程同步 I/O 卡顿。
        /// force=true 时在当前线程立即同步检查(供壳命令与单元测试使用)。
        /// </summary>
        public static void CheckConfigsOnMainThread(bool force = false)
        {
            if (force)
            {
                var contexts = ModRegistry.All;
                for (int i = 0; i < contexts.Count; i++)
                {
                    var ctx = contexts[i];
                    if (ctx == null || ctx.State == ModLifecycleState.Stopped) continue;

                    var cfg = ctx.Config;
                    if (cfg == null) continue;

                    // 启动延迟/初始化期间也刷新 ModConfig, 这样 OnInitialize 读到的是最新值;
                    // 但只有初始化完成后才回调实例, 避免提前访问未初始化字段。
                    if (cfg.ReloadIfChanged())
                    {
                        NotifyConfigChanged(ctx);
                    }
                }
                return;
            }

            if (!_configPollerStarted) EnsureConfigPollerStarted();
            if (_pendingConfigCount == 0) return;

            PendingConfigReload[] batch;
            lock (_pendingConfigLock)
            {
                if (_pendingConfigReloads.Count == 0)
                {
                    _pendingConfigCount = 0;
                    return;
                }
                batch = new PendingConfigReload[_pendingConfigReloads.Count];
                int idx = 0;
                foreach (var entry in _pendingConfigReloads.Values)
                {
                    batch[idx++] = entry;
                }
                _pendingConfigReloads.Clear();
                _pendingConfigCount = 0;
            }

            for (int i = 0; i < batch.Length; i++)
            {
                var item = batch[i];
                if (item.Context == null || item.Context.State == ModLifecycleState.Stopped) continue;
                if (item.Config != null && item.Config.ApplyExternalText(item.Text))
                {
                    NotifyConfigChanged(item.Context);
                }
            }
        }

        private static void RunOnMainOrOffline(Action action)
        {
            if (action == null) return;
            if (MainThread.IsMainThread || !MainThread.IsPumpRunning)
            {
                action();
                return;
            }
            MainThread.Run(action);
        }

        private static void NotifyConfigChanged(ModContext ctx)
        {
            if (ctx.State == ModLifecycleState.Initialized && ctx.Mod is ModBase mb)
            {
                RunOnMainOrOffline(() =>
                {
                    try { mb.OnConfigChanged(); }
                    catch (Exception e) { SdkLog.ReportCrash(ctx.ModId, "OnConfigChanged", e); }
                });
            }
        }

        /// <summary>检查指定 mod 是否覆写了 <see cref="ModBase.OnConfigChanged"/>。</summary>
        public static bool OverridesConfigChanged(ModContext ctx)
        {
            if (ctx == null) return false;
            if (ctx.Mod is ModBase mb)
                return Overrides(mb.GetType(), "OnConfigChanged");
            return false;
        }

        /// <summary>
        /// 从外部控制面板实时应用多个配置项并立即同步通知目标 mod（同时触发 <see cref="ModConfig.Changed"/> 与 <see cref="ModBase.OnConfigChanged"/>）。
        /// </summary>
        public static ConfigApplyOutcome ApplyExternalConfig(
            ModContext ctx,
            IReadOnlyDictionary<string, object> updates,
            bool persist = true)
        {
            if (ctx == null || ctx.Config == null || updates == null || updates.Count == 0)
                return ConfigApplyOutcome.Failed;

            ConfigApplyOutcome outcome = ConfigApplyOutcome.Failed;
            RunOnMainOrOffline(() =>
            {
                outcome = ctx.Config.ApplyExternalValues(updates, persist, invokeChanged: true);
                if (outcome != ConfigApplyOutcome.Failed)
                {
                    NotifyConfigChanged(ctx);
                }
            });
            return outcome;
        }

        /// <summary>从外部控制面板实时应用单个配置项并立即同步通知目标 mod。</summary>
        public static ConfigApplyOutcome ApplyExternalConfig(
            ModContext ctx,
            string key,
            object value,
            bool persist = true)
        {
            if (string.IsNullOrEmpty(key)) return ConfigApplyOutcome.Failed;
            var updates = new Dictionary<string, object>(1, StringComparer.Ordinal) { { key, value } };
            return ApplyExternalConfig(ctx, updates, persist);
        }

        /// <summary>强制从磁盘重读指定 mod 的配置并通知 <see cref="ModBase.OnConfigChanged"/>。</summary>
        public static bool ReloadModConfig(ModContext ctx)
        {
            if (ctx == null || ctx.Config == null) return false;
            bool ok = false;
            RunOnMainOrOffline(() =>
            {
                ok = ctx.Config.Reload();
                if (ok)
                {
                    NotifyConfigChanged(ctx);
                }
            });
            return ok;
        }

        private static void EnsureConfigPollerStarted()
        {
            lock (_pendingConfigLock)
            {
                if (_configPollerStarted) return;
                _configPollerStarted = true;
                try
                {
                    var worker = new Thread(PollConfigsInBackground);
                    worker.IsBackground = true;
                    worker.Name = "CesiumConfigPoller";
                    worker.Start();
                }
                catch (Exception e)
                {
                    _configPollerStarted = false;
                    SdkLog.Warn("ModHost", "启动配置后台轮询线程失败: " + e.Message);
                }
            }
        }

        private static void PollConfigsInBackground()
        {
            while (!_quitting)
            {
                try { Thread.Sleep(ConfigPollIntervalMs); }
                catch { }

                if (_quitting) break;

                try { PollConfigsOnceOffMainThread(); }
                catch { }
            }
        }

        /// <summary>单次后台磁盘探测(供后台轮询线程与离线单测复用)。</summary>
        internal static void PollConfigsOnceOffMainThread()
        {
            var contexts = ModRegistry.All;
            for (int i = 0; i < contexts.Count; i++)
            {
                var ctx = contexts[i];
                if (ctx == null || ctx.State == ModLifecycleState.Stopped) continue;

                var cfg = ctx.Config;
                if (cfg == null) continue;

                string text;
                if (cfg.TryReadPendingExternalChange(out text))
                {
                    lock (_pendingConfigLock)
                    {
                        _pendingConfigReloads[cfg] = new PendingConfigReload
                        {
                            Context = ctx,
                            Config = cfg,
                            Text = text
                        };
                        _pendingConfigCount = _pendingConfigReloads.Count;
                    }
                }
            }
        }

        private static void SafeOnMain(string label, string what, Action action)
        {
            if (action == null) return;
            MainThread.Run(() =>
            {
                try { action(); }
                catch (Exception e) { SdkLog.ReportCrash(label, what, e); }
            });
        }
    }
}
