// shutdown_guard.cpp - il2cpp_shutdown 退出超时守护实现
//
// 关键约束:
//   - 计时必须使用 GetSystemTimeAsFileTime(真实墙钟)，绝不能用 GetTickCount64/QPC
//     (speedhack 挂钩了时钟，开启高倍速时会导致超时被提前数倍触发)。
//   - 退出期日志只写文件(cesium::log::write + flush)，不碰控制台写锁，避免 QuickEdit 阻塞。
//   - 不在 DLL_PROCESS_DETACH 期间卸载 MinHook 钩子，避免 Loader Lock 死锁。

#include "runtime/shutdown_guard.h"

#include "fsredir/fsredir.h"
#include "logging/logging.h"
#include "platform/loader.h"

#include <MinHook.h>

#include <atomic>
#include <cstdio>
#include <string>

namespace cesium::shutdown_guard
{

namespace
{

using Il2CppShutdownFn = void (*)();

std::atomic<bool> g_installed{ false };
std::atomic<bool> g_entered{ false };
std::atomic<bool> g_completed{ false };
Il2CppShutdownFn  g_orig_shutdown = nullptr;
DWORD             g_timeout_ms = 5000;
ULONGLONG         g_start_ms = 0;

ULONGLONG real_now_ms()
{
    FILETIME ft{};
    GetSystemTimeAsFileTime(&ft);
    ULARGE_INTEGER v{};
    v.LowPart = ft.dwLowDateTime;
    v.HighPart = ft.dwHighDateTime;
    return v.QuadPart / 10000ULL;
}

DWORD WINAPI guard_thread_proc(LPVOID)
{
    const ULONGLONG start_ms = g_start_ms;
    const ULONGLONG limit_ms = static_cast<ULONGLONG>(g_timeout_ms);

    while (!g_completed.load(std::memory_order_acquire))
    {
        const ULONGLONG now = real_now_ms();
        const ULONGLONG elapsed = (now >= start_ms) ? (now - start_ms) : 0ULL;
        if (elapsed >= limit_ms)
        {
            if (g_completed.load(std::memory_order_acquire)) return 0;

            if (IsDebuggerPresent())
            {
                cesium::log::write("[lifecycle] il2cpp_shutdown exceeded " + std::to_string(elapsed) +
                                   "ms (debugger attached, skipping TerminateProcess)");
                cesium::log::flush();
                return 0;
            }

            // 强杀兜底绝不争抢 logging::State::mtx(卡死线程可能正持有日志锁), 改走无锁直写。
            char raw_msg[256] = {};
            sprintf_s(raw_msg,
                      "[lifecycle] il2cpp_shutdown timed out after %llums (a managed thread is likely blocked in native I/O); calling TerminateProcess(0)",
                      static_cast<unsigned long long>(elapsed));
            cesium::log::write_detach_raw(raw_msg);
            TerminateProcess(GetCurrentProcess(), 0);
            return 0;
        }
        Sleep(50);
    }
    return 0;
}

void hook_il2cpp_shutdown()
{
    const bool first_entry = !g_entered.exchange(true, std::memory_order_acq_rel);
    const ULONGLONG start_ms = real_now_ms();

    if (first_entry)
    {
        g_start_ms = start_ms;
        // 退出期断开控制台写钩子，后续日志仅落盘，不碰控制台写锁。
        console_set_write_hooks(nullptr, nullptr);
        cesium::log::write("[lifecycle] il2cpp_shutdown entered (tid=" +
                           std::to_string(GetCurrentThreadId()) +
                           ", timeout=" + std::to_string(g_timeout_ms) + "ms)");
        cesium::log::flush();

        HANDLE h = CreateThread(nullptr, 64 * 1024, guard_thread_proc, nullptr, 0, nullptr);
        if (h != nullptr)
        {
            CloseHandle(h);
        }
        else
        {
            cesium::log::write("[lifecycle] il2cpp_shutdown guard thread creation failed (error " +
                               std::to_string(GetLastError()) + ")");
            cesium::log::flush();
        }
    }

    if (g_orig_shutdown != nullptr)
    {
        g_orig_shutdown();
    }

    if (first_entry)
    {
        g_completed.store(true, std::memory_order_release);
        const ULONGLONG now = real_now_ms();
        const ULONGLONG elapsed = (now >= start_ms) ? (now - start_ms) : 0ULL;
        if (cesium::fsredir::bundle_shield_active())
        {
            const auto st = cesium::fsredir::stats();
            cesium::log::write("[fsredir] bundle shield summary: infoSuppressed=" +
                               std::to_string(st.info_writes_suppressed) +
                               ", infoRecovered=" + std::to_string(st.info_read_recovered) +
                               ", dataRecovered=" + std::to_string(st.data_recovered) +
                               ", deletesBlocked=" + std::to_string(st.intact_deletes_blocked) +
                               ", openFailures=" + std::to_string(st.bundle_open_failures) +
                               ", unityTempRewrites=" + std::to_string(st.unity_temp_rewrites));
        }
        cesium::fsredir::cleanup_temp_dir();
        cesium::log::write("[lifecycle] il2cpp_shutdown completed in " + std::to_string(elapsed) + "ms");
        cesium::log::flush();
    }
}

} // namespace

bool install(HMODULE game_assembly, DWORD timeout_ms)
{
    if (game_assembly == nullptr) return false;
    if (g_installed.exchange(true, std::memory_order_acq_rel)) return true;

    if (timeout_ms < 1000) timeout_ms = 1000;
    if (timeout_ms > 30000) timeout_ms = 30000;
    g_timeout_ms = timeout_ms;

    void* target = reinterpret_cast<void*>(GetProcAddress(game_assembly, "il2cpp_shutdown"));
    if (target == nullptr)
    {
        g_installed.store(false, std::memory_order_release);
        log_line("[lifecycle] il2cpp_shutdown export not found; shutdown guard skipped");
        return false;
    }

    MH_STATUS mh = MH_Initialize();
    if (mh != MH_OK && mh != MH_ERROR_ALREADY_INITIALIZED)
    {
        g_installed.store(false, std::memory_order_release);
        log_line("[lifecycle] il2cpp_shutdown guard MH_Initialize failed: " + std::to_string(static_cast<int>(mh)));
        return false;
    }

    mh = MH_CreateHook(target, reinterpret_cast<LPVOID>(&hook_il2cpp_shutdown),
                       reinterpret_cast<LPVOID*>(&g_orig_shutdown));
    if (mh != MH_OK)
    {
        g_installed.store(false, std::memory_order_release);
        log_line("[lifecycle] il2cpp_shutdown guard MH_CreateHook failed: " + std::to_string(static_cast<int>(mh)));
        return false;
    }

    mh = MH_EnableHook(target);
    if (mh != MH_OK)
    {
        MH_RemoveHook(target);
        g_installed.store(false, std::memory_order_release);
        log_line("[lifecycle] il2cpp_shutdown guard MH_EnableHook failed: " + std::to_string(static_cast<int>(mh)));
        return false;
    }

    log_line("[lifecycle] il2cpp_shutdown guard installed (timeout=" + std::to_string(g_timeout_ms) + "ms)");
    return true;
}

} // namespace cesium::shutdown_guard
