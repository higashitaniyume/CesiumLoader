using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using CesiumLoader.SDK.Configuration;
using CesiumLoader.SDK.Mods;

namespace CesiumLoader.SDK.Manifests
{
    /// <summary>
    /// 当前 mod 的信息: 从调用 ModBase.Run / SdkConfig 的 mod 程序集读取 [ModManifest]。
    /// 未声明时回退到程序集名。
    /// </summary>
    public static class SdkInfo
    {
        /// <summary>
        /// 尝试读取指定程序集上真实声明的 <see cref="ModManifestAttribute"/>；
        /// 未声明或运行时反射受限（例如安卓 IL2CPP/HybridCLR 裁剪了 netstandard 的
        /// <c>TargetFrameworkAttribute</c>，导致程序集级特性反射抛 <see cref="TypeLoadException"/>）
        /// 时返回 <c>null</c>，不会伪造默认 <c>1.0.0</c> 元数据。
        /// </summary>
        public static ModManifestAttribute TryManifestOf(Assembly assembly)
        {
            if (assembly == null) return null;

            // ① 程序集级(权威; 不触发类型加载)
            try
            {
                var attr = ManifestFromAssembly(assembly);
                if (attr != null) return attr;
            }
            catch { }

            // ② 类级(兼容旧 mod; 遍历失败时回退)
            try
            {
                var attr = ManifestFromTypes(assembly);
                if (attr != null) return attr;
            }
            catch { }

            return null;
        }

        /// <summary>读取指定程序集上声明的 mod 元数据; 未声明或读取失败时返回基于程序集名的默认值。
        ///
        /// 权威位置: **程序集级** [assembly: ModManifest(...)] —— 读取不触发类型加载,
        /// 在 HybridCLR 解释器 / 引用缺失环境下可靠。
        /// 兼容: 也尝试类级(ModEntry 上的声明), 但类级遍历可能因引用程序集缺失失败,
        /// 失败时静默回退 —— 因此新 mod 请声明在程序集级。
        /// </summary>
        public static ModManifestAttribute ManifestOf(Assembly assembly)
        {
            var declared = TryManifestOf(assembly);
            if (declared != null) return declared;

            var name = assembly?.GetName().Name ?? "Unknown";
            return new ModManifestAttribute(name);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ModManifestAttribute ManifestFromAssembly(Assembly assembly)
        {
            return assembly.GetCustomAttribute<ModManifestAttribute>();
        }

        /// <summary>
        /// 遍历程序集里的类型找类级声明。
        ///
        /// <c>Assembly.GetTypes()</c> 是"游戏自己没用过"的成员, 热更环境里可能被裁剪:
        /// 一旦被裁剪, <b>调用它的那个方法根本编译不出来</b>, 异常在调用点抛出 ——
        /// 所以它必须单独成一个方法, 由调用方的 try/catch 包住"调用"这一步
        /// (写在同一个方法里的 try/catch 接不住, 见 3.7.2 的事故)。
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static ModManifestAttribute ManifestFromTypes(Assembly assembly)
        {
            foreach (var t in assembly.GetTypes())
            {
                var a = t.GetCustomAttribute<ModManifestAttribute>(false);
                if (a != null) return a;
            }
            return null;
        }

        /// <summary>调用者程序集(一般就是 mod 自己的程序集)。</summary>
        public static Assembly CallingAssembly()
        {
            // 风险调用放在单独的方法里(理由同 MainThread.SafeStackTrace): 热更环境里
            // 这些 API 可能被裁剪, 失败发生在"调用它"的那一刻, 只有外层 try/catch 接得住。
            try { return CallingAssemblyCore(); }
            catch { return null; }
        }

        private static Assembly CallingAssemblyCore()
        {
            // 优先 GetCallingAssembly()(轻量, 不受解释器栈遍历影响);
            // 兜底: 找第一个非 SDK 程序集(可能包含 SDK 自身帧, 用 StackTrace 补充)
            try
            {
                var calling = Assembly.GetCallingAssembly();
                if (calling != null && calling != typeof(SdkInfo).Assembly)
                    return calling;
            }
            catch { }

            try
            {
                var stack = new System.Diagnostics.StackTrace();
                for (int i = 0; i < stack.FrameCount; i++)
                {
                    var method = stack.GetFrame(i)?.GetMethod();
                    var asm = method?.DeclaringType?.Assembly;
                    if (asm != null && asm != typeof(SdkInfo).Assembly)
                        return asm;
                }
            }
            catch { }
            return Assembly.GetCallingAssembly();
        }
    }
}
