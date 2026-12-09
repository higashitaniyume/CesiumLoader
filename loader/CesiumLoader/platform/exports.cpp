// exports.cpp - 加载器核心 (CesiumLoader.dll) 的对外导出 + DllMain
//
// 核心由薄代理 version.dll 在游戏进程里加载:
//   代理 DllMain → 后台线程 → LoadLibraryW(<代理目录>\CesiumLoader.dll)
//     → 读 CesiumLoaderAbiVersion() 比对 ABI → 调用 CesiumLoaderStart() → 引导线程
// 契约(核心文件名 / ABI 号 / 两个入口)在 loader\shared\cesium_core_abi.h, 两侧共用一份。
//
// 本文件只剩三类导出:
//   * CesiumLoaderAbiVersion / CesiumLoaderStart —— 代理层契约(见上);
//   * ap_speed_set / ap_speed_get / ap_speed_active —— 变速的旧原生接口。代理会把它们
//     桥接过去保兼容(SDK 与热更模组不走这里: 热更程序集无法 P/Invoke, 用的是 speed\ 下
//     的文件 / 本地 UDP 通道);
//   * ap_console_write / ap_console_write_w —— 定义在 platform\console.cpp。
//
// 代理层那部分(转发系统 version.dll 的 15 个导出、加载核心、写"核心没起来"的面包屑日志)
// 在 loader\CesiumLoader.Proxy\proxy.cpp, 与本文件互不依赖, 只共享上面那份契约头。

#include "platform/loader.h"
#include "cesium_core_abi.h"

#include "config/config.h"
#include "logging/logging.h"
#include "speed/speedhack.h"
#include "speed/speedctl.h"
#include "steam/steamhack.h"

#include <windows.h>

// ---------- 引导线程启动 ----------

static volatile LONG g_boot_started = 0;
static ULONGLONG g_attach_utc_ms = 0;

static ULONGLONG current_real_utc_ms()
{
    FILETIME ft{};
    GetSystemTimeAsFileTime(&ft);
    ULARGE_INTEGER v{};
    v.LowPart = ft.dwLowDateTime;
    v.HighPart = ft.dwHighDateTime;
    return v.QuadPart / 10000ULL;
}

static void raw_append_str(char* buf, size_t cap, size_t& pos, const char* s)
{
    if (s == nullptr) return;
    while (*s != '\0' && pos + 1 < cap) buf[pos++] = *s++;
    buf[pos] = '\0';
}

static void raw_append_u64(char* buf, size_t cap, size_t& pos, ULONGLONG v)
{
    char tmp[24];
    int n = 0;
    do
    {
        tmp[n++] = static_cast<char>('0' + (v % 10ULL));
        v /= 10ULL;
    } while (v > 0 && n < 24);
    while (n > 0 && pos + 1 < cap) buf[pos++] = tmp[--n];
    buf[pos] = '\0';
}

void maybe_start_boot()
{
    if (InterlockedCompareExchange(&g_boot_started, 1, 0) == 0)
    {
        const bool ok = boot_il2cpp_and_load_mods();
        log_line(ok
            ? "[lifecycle] CesiumLoaderStart invoked -> boot thread created"
            : "[lifecycle] CesiumLoaderStart invoked -> boot thread creation FAILED");
    }
}

// ---------- 代理层契约 ----------

// 代理加载本 DLL 后先读这个值, 与自己编译时的 CESIUM_CORE_ABI_VERSION 比对:
// 不一致说明代理与核心不是同一次发布的产物(手动覆盖 / 回滚 / 半装), 代理会拒绝启动并
// 在自己目录的 logs\proxy-*.log 里写清楚 —— 比"模组莫名其妙不加载"好查。
extern "C" __declspec(dllexport) unsigned int WINAPI CesiumLoaderAbiVersion()
{
    return CESIUM_CORE_ABI_VERSION;
}

// 引导入口(幂等)。代理在 ABI 比对通过后调用; 重复调用只会启动一次引导线程。
extern "C" __declspec(dllexport) BOOL WINAPI CesiumLoaderStart()
{
    maybe_start_boot();
    return TRUE;
}

// ---------- 自定义导出: 变速引擎 (原生调用方经代理 version.dll 的 ap_* 桥接进来) ----------

extern "C" __declspec(dllexport) BOOL WINAPI ap_speed_set(double speed)
{
    return speedctl_set_speed(speed) ? TRUE : FALSE;
}

extern "C" __declspec(dllexport) double WINAPI ap_speed_get()
{
    return speedhack_get_speed();
}

extern "C" __declspec(dllexport) BOOL WINAPI ap_speed_active()
{
    return speedhack_active() ? TRUE : FALSE;
}

// ---------- 版本横幅 ----------

// 日志文件的第一段: 打印加载器/SDK 版本与两个项目的 GitHub 地址,
// 让用户在日志头就能确认装的是哪一版、去哪里看更新。
// 版本全部取自 config/config.h 的编译期常量(发布时与 tag 一起更新),
// 不依赖 doorstop_config.json —— DllMain 时尚未加载配置。
// 注意: 这里只写文件日志(控制台尚未初始化), 且只做字符串拼接, 不读任何外部文件。
static void log_version_banner()
{
    const std::string loader_version = LoaderConfig::loaderVersion;
    const LoaderConfig defaults;  // 只读编译期默认值里的 sdkVersion(与分发布局 doorstop_config.json 同源)
    const std::string sdk_version = defaults.sdkVersion;

    console_set_color(LOG_CYAN);
    log_line("[loader] ──────────────────────────────────────────────");
    log_line("[loader] CesiumLoader v" + loader_version + " (version.dll -> CesiumLoader.dll, native) · SDK v" + sdk_version);
    log_line("[loader] CesiumLoader: https://github.com/higashitaniyume/CesiumLoader");
    log_line("[loader] CesiumLoader Releases: https://github.com/higashitaniyume/CesiumLoader/releases");
    log_line("[loader] AstralParty.Toys: https://github.com/higashitaniyume/AstralParty.Toys");
    log_line("[loader] AstralParty.Toys Releases: https://github.com/higashitaniyume/AstralParty.Toys/releases");
    log_line("[loader] ──────────────────────────────────────────────");
    console_set_color(LOG_DEFAULT);
}

// ---------- DllMain ----------

BOOL WINAPI DllMain(HINSTANCE, DWORD reason, LPVOID reserved)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_attach_utc_ms = current_real_utc_ms();
        // 只写版本横幅。这里可能在 loader lock 下被调用(由代理的加载线程 LoadLibrary 而来),
        // 所以不做任何重活: 控制台 / hook / 目录扫描全部留给引导线程(见 runtime\loader.cpp)。
        log_version_banner();
        log_line("[loader] core CesiumLoader.dll loaded (DLL_PROCESS_ATTACH) · pid " +
                 std::to_string(GetCurrentProcessId()) + " · tid " +
                 std::to_string(GetCurrentThreadId()));
    }
    else if (reason == DLL_PROCESS_DETACH)
    {
        // 用纯栈缓冲 + 无锁直写记录卸载事件(不碰 mutex / 堆 / CRT 格式化 / 控制台锁)。
        const ULONGLONG now_ms = current_real_utc_ms();
        const ULONGLONG uptime_ms = (g_attach_utc_ms > 0 && now_ms >= g_attach_utc_ms)
            ? (now_ms - g_attach_utc_ms) : 0ULL;

        char msg[256] = {};
        size_t pos = 0;
        raw_append_str(msg, sizeof(msg), pos, "[lifecycle] core CesiumLoader.dll detaching (DLL_PROCESS_DETACH, mode=");
        raw_append_str(msg, sizeof(msg), pos, reserved != nullptr ? "process-exit" : "free-library");
        raw_append_str(msg, sizeof(msg), pos, ", pid=");
        raw_append_u64(msg, sizeof(msg), pos, GetCurrentProcessId());
        raw_append_str(msg, sizeof(msg), pos, ", tid=");
        raw_append_u64(msg, sizeof(msg), pos, GetCurrentThreadId());
        raw_append_str(msg, sizeof(msg), pos, ", uptime=");
        raw_append_u64(msg, sizeof(msg), pos, uptime_ms);
        raw_append_str(msg, sizeof(msg), pos, "ms)");
        cesium::log::write_detach_raw(msg);

        // 进程终止(reserved != nullptr)时不要在 loader lock 下摘 MinHook 或销毁堆:
        // Windows 此时已强杀其它线程, MH_DisableHook/MH_Uninitialize 里的
        // CreateToolhelp32Snapshot / SuspendThread / HeapAlloc / VirtualProtect 在退出期
        // 不仅无意义(内核随即回收整个地址空间), 还可能因锁状态损坏或 GameAssembly.dll
        // 已被卸载而在 LdrShutdownProcess 中死锁, 导致窗口已关但进程残留、Steam 一直显示"正在运行"。
        // 仅在动态 FreeLibrary 卸载(reserved == nullptr)时摘钩收尾。
        if (reserved == nullptr)
        {
            // 先摘掉 steamhack 自己的 hook, 再交给 speedhack 收尾 ——
            // speedhack_shutdown() 会 MH_Uninitialize(), 卸载整个 MinHook(speedhack 拥有它)。
            steamhack_uninstall();
            speedhack_shutdown();
            cesium::log::write_detach_raw("[lifecycle] dynamic unload cleanup complete (steamhack + speedhack), detach finished");
        }
        else
        {
            cesium::log::write_detach_raw("[lifecycle] process terminating (reserved!=null); skipped MinHook uninstall, detach finished");
        }
    }
    return TRUE;
}
