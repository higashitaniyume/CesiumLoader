// speedhack.cpp - 变速引擎实现
//
// 借鉴 speedhack-rs (https://github.com/Hirtol/speedhack-rs) 的设计:
//   - hook 4 个系统时间函数: GetTickCount / GetTickCount64 / timeGetTime /
//     QueryPerformanceCounter, 按倍率缩放返回值, 让游戏感知的时间变快/变慢
//   - hook 机制用 MinHook (微软生态事实标准的 inline hook 库, CE/BepInEx 同款):
//     自动处理 x64 指令重定位 / 指令边界解码 / 多线程安全, 避免自研 hook 的坑
//   - 缩放算法与 speedhack-rs 的 TimeState 等价: 每个 API 记录 basetime/offset,
//     虚拟 = offset + (real - basetime) * speed; 切换倍率时重设 basetime/offset
//     保证时间连续不跳变
//
// 与 CheatEngine/speedhack 相同的效果。变速会影响游戏感知的所有时间
// (动画/回合/网络超时), 倍率别调太高; 倍率下限硬性为 1.0(不允许减速, 见 speedhack.h)。

#include "speed/speedhack.h"

#include "platform/loader.h"

#include <atomic>
#include <cstdint>
#include <cstdio>
#include <mutex>
#include <string>

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <mmsystem.h>   // timeGetTime

#include <MinHook.h>

// ---------- 缩放状态 (与 speedhack-rs TimeState 等价) ----------

namespace
{

// 每个 API 独立记录: basetime(最近一次设速时的真实时间) + offset(当时的虚拟时间)
struct TimeState
{
    double speed;

    uint32_t gtc_basetime;
    uint32_t gtc_offset;

    uint64_t gtc64_basetime;
    uint64_t gtc64_offset;

    uint32_t tgt_basetime;
    uint32_t tgt_offset;

    int64_t qpc_basetime;
    int64_t qpc_offset;
};

// ★ 无锁 Seqlock 快照 ★
// 既避免 std::atomic<TimeState> 56B 自旋锁导致的高频 QPC 争抢, 又彻底消除多原子散装读取时的
// (speed, basetime, offset) 撕裂读与时间倒跳:
//   - 写者(极低频, 仅在切换倍率时)持 g_write_mtx: seq 置奇数 -> 写 g_state -> seq 置偶数(release);
//   - 读者(高频 QPC/GTC)无锁自旋重试: 读偶数 seq1(acquire) -> 拷贝 g_state -> acquire fence -> 读 seq2,
//     直到 seq1 == seq2。常态下零争抢、单次通过, 保证 100% 一致快照。
std::atomic<uint64_t> g_seq{ 0 };
TimeState g_state{ 1.0, 0, 0, 0, 0, 0, 0, 0, 0 };
std::mutex g_write_mtx;
std::atomic<bool> g_enabled{ false };

inline TimeState load_state()
{
    for (;;)
    {
        const uint64_t s1 = g_seq.load(std::memory_order_acquire);
        if ((s1 & 1ULL) != 0ULL)
        {
            YieldProcessor();
            continue;
        }
        TimeState snap = g_state;
        std::atomic_thread_fence(std::memory_order_acquire);
        const uint64_t s2 = g_seq.load(std::memory_order_relaxed);
        if (s1 == s2)
        {
            if (snap.speed <= 0.0) snap.speed = 1.0;
            return snap;
        }
    }
}

inline void store_state_locked(const TimeState& st)
{
    const uint64_t s = g_seq.load(std::memory_order_relaxed);
    g_seq.store(s + 1ULL, std::memory_order_relaxed);
    std::atomic_thread_fence(std::memory_order_release);
    g_state = st;
    g_seq.store(s + 2ULL, std::memory_order_release);
}

// 计算当前"虚拟时间"(用旧 state), 供切换倍率时保持连续
//
// ⚠️ 1.0 倍**必须也走这条公式**, 不能"直接返回 real"!!
// 同时必须防 real < basetime(多线程并发或刚切倍率时)触发无符号下溢:
//   - 32 位时钟按有符号差值判定(兼容 49.7 天自然回绕), 负差钳制为 0; 缩放先转 uint64_t 再截断 uint32_t 避开 UB;
//   - 64 位时钟按 real > basetime 保护, 负差钳制为 0。
inline uint32_t virt_gtc(const TimeState& st, uint32_t real)
{
    const int32_t diff = static_cast<int32_t>(real - st.gtc_basetime);
    const uint64_t delta = diff > 0 ? static_cast<uint64_t>(diff) : 0ULL;
    if (st.speed == 1.0) return st.gtc_offset + static_cast<uint32_t>(delta);
    const uint64_t scaled = static_cast<uint64_t>(static_cast<double>(delta) * st.speed);
    return st.gtc_offset + static_cast<uint32_t>(scaled);
}
inline uint64_t virt_gtc64(const TimeState& st, uint64_t real)
{
    const uint64_t delta = real > st.gtc64_basetime ? (real - st.gtc64_basetime) : 0ULL;
    if (st.speed == 1.0) return st.gtc64_offset + delta;
    return st.gtc64_offset + static_cast<uint64_t>(static_cast<double>(delta) * st.speed);
}
inline uint32_t virt_tgt(const TimeState& st, uint32_t real)
{
    const int32_t diff = static_cast<int32_t>(real - st.tgt_basetime);
    const uint64_t delta = diff > 0 ? static_cast<uint64_t>(diff) : 0ULL;
    if (st.speed == 1.0) return st.tgt_offset + static_cast<uint32_t>(delta);
    const uint64_t scaled = static_cast<uint64_t>(static_cast<double>(delta) * st.speed);
    return st.tgt_offset + static_cast<uint32_t>(scaled);
}
inline int64_t virt_qpc(const TimeState& st, int64_t real)
{
    const int64_t delta = real > st.qpc_basetime ? (real - st.qpc_basetime) : 0LL;
    if (st.speed == 1.0) return st.qpc_offset + delta;
    return st.qpc_offset + static_cast<int64_t>(static_cast<double>(delta) * st.speed);
}

// ---------- hook 回调 (先读快照再取真实时间, 避免 real < basetime) ----------

// 真实函数指针 (由 MinHook 填充 trampoline)
using Fn_GetTickCount = ULONG(WINAPI*)();
using Fn_GetTickCount64 = ULONGLONG(WINAPI*)();
using Fn_timeGetTime = DWORD(WINAPI*)();
using Fn_QPC = BOOL(WINAPI*)(LARGE_INTEGER*);

ULONG(WINAPI* Real_GetTickCount)() = nullptr;
ULONGLONG(WINAPI* Real_GetTickCount64)() = nullptr;
DWORD(WINAPI* Real_timeGetTime)() = nullptr;
BOOL(WINAPI* Real_QPC)(LARGE_INTEGER*) = nullptr;

LPVOID g_target_gtc = nullptr;
LPVOID g_target_gtc64 = nullptr;
LPVOID g_target_tgt = nullptr;
LPVOID g_target_qpc = nullptr;

ULONG WINAPI Hook_GetTickCount()
{
    const TimeState st = load_state();
    const ULONG real = Real_GetTickCount();
    return virt_gtc(st, real);
}

ULONGLONG WINAPI Hook_GetTickCount64()
{
    const TimeState st = load_state();
    const ULONGLONG real = Real_GetTickCount64();
    return virt_gtc64(st, real);
}

DWORD WINAPI Hook_timeGetTime()
{
    const TimeState st = load_state();
    const DWORD real = Real_timeGetTime();
    return virt_tgt(st, real);
}

BOOL WINAPI Hook_QPC(LARGE_INTEGER* lpCount)
{
    if (!lpCount) return Real_QPC(lpCount);
    const TimeState st = load_state();
    const BOOL ok = Real_QPC(lpCount);
    if (!ok) return ok;
    lpCount->QuadPart = virt_qpc(st, lpCount->QuadPart);
    return ok;
}

// ---------- MinHook 生命周期 ----------

bool g_hooked = false;
int g_hook_count = 0;   // 成功 EnableHook 的数量(0 表示变速不可用)
// MinHook 是进程级单例: fsredir / steamhack 可能先一步 MH_Initialize()。
// 只有本次调用真正完成初始化时才由变速模块负责 MH_Uninitialize()。
bool g_owns_minhook = false;

} // namespace

bool speedhack_init()
{
    if (g_enabled.load() || g_hooked) return g_hooked;

    const MH_STATUS init = MH_Initialize();
    if (init != MH_OK && init != MH_ERROR_ALREADY_INITIALIZED)
    {
        log_line("[speedhack] MinHook init failed: " + std::to_string((int)init));
        return false;
    }
    g_owns_minhook = (init == MH_OK);

    LPVOID created_targets[4] = {};
    int created = 0;
    MH_STATUS st;

    st = MH_CreateHookApiEx(L"kernel32.dll", "GetTickCount", (LPVOID)&Hook_GetTickCount,
                            (LPVOID*)&Real_GetTickCount, &g_target_gtc);
    if (st == MH_OK && g_target_gtc != nullptr) { created_targets[created++] = g_target_gtc; }
    else { g_target_gtc = nullptr; Real_GetTickCount = nullptr; log_line("[speedhack] CreateHook GetTickCount: " + std::to_string((int)st)); }

    st = MH_CreateHookApiEx(L"kernel32.dll", "GetTickCount64", (LPVOID)&Hook_GetTickCount64,
                            (LPVOID*)&Real_GetTickCount64, &g_target_gtc64);
    if (st == MH_OK && g_target_gtc64 != nullptr) { created_targets[created++] = g_target_gtc64; }
    else { g_target_gtc64 = nullptr; Real_GetTickCount64 = nullptr; log_line("[speedhack] CreateHook GetTickCount64: " + std::to_string((int)st)); }

    st = MH_CreateHookApiEx(L"winmm.dll", "timeGetTime", (LPVOID)&Hook_timeGetTime,
                            (LPVOID*)&Real_timeGetTime, &g_target_tgt);
    if (st == MH_OK && g_target_tgt != nullptr) { created_targets[created++] = g_target_tgt; }
    else { g_target_tgt = nullptr; Real_timeGetTime = nullptr; log_line("[speedhack] CreateHook timeGetTime: " + std::to_string((int)st)); }

    st = MH_CreateHookApiEx(L"kernel32.dll", "QueryPerformanceCounter", (LPVOID)&Hook_QPC,
                            (LPVOID*)&Real_QPC, &g_target_qpc);
    if (st == MH_OK && g_target_qpc != nullptr) { created_targets[created++] = g_target_qpc; }
    else { g_target_qpc = nullptr; Real_QPC = nullptr; log_line("[speedhack] CreateHook QueryPerformanceCounter: " + std::to_string((int)st)); }

    if (created == 0)
    {
        log_line("[speedhack] all hooks failed to create, speedhack unavailable");
        if (g_owns_minhook) MH_Uninitialize();
        g_owns_minhook = false;
        return false;
    }

    // 初始化基准时间 (用真实函数, hook 尚未 enable)
    {
        std::lock_guard<std::mutex> lock(g_write_mtx);
        TimeState st0{};
        st0.speed = 1.0;
        st0.gtc_basetime = st0.gtc_offset = GetTickCount();
        st0.gtc64_basetime = st0.gtc64_offset = GetTickCount64();
        st0.tgt_basetime = st0.tgt_offset = timeGetTime();
        LARGE_INTEGER q{};
        QueryPerformanceCounter(&q);
        st0.qpc_basetime = st0.qpc_offset = q.QuadPart;
        store_state_locked(st0);
    }

    // 仅使能本模块成功创建的 target, 避免 MH_ALL_HOOKS 越权激活其它模块的钩子
    int enabled = 0;
    bool queued_ok = true;
    for (int i = 0; i < created; ++i)
    {
        if (MH_QueueEnableHook(created_targets[i]) != MH_OK) queued_ok = false;
    }
    if (queued_ok && MH_ApplyQueued() == MH_OK)
    {
        enabled = created;
    }
    else
    {
        for (int i = 0; i < created; ++i)
        {
            if (MH_EnableHook(created_targets[i]) == MH_OK)
            {
                ++enabled;
            }
            else
            {
                MH_RemoveHook(created_targets[i]);
                if (created_targets[i] == g_target_gtc) { g_target_gtc = nullptr; Real_GetTickCount = nullptr; }
                else if (created_targets[i] == g_target_gtc64) { g_target_gtc64 = nullptr; Real_GetTickCount64 = nullptr; }
                else if (created_targets[i] == g_target_tgt) { g_target_tgt = nullptr; Real_timeGetTime = nullptr; }
                else if (created_targets[i] == g_target_qpc) { g_target_qpc = nullptr; Real_QPC = nullptr; }
            }
        }
    }

    if (enabled == 0)
    {
        log_line("[speedhack] hook enable failed, speedhack unavailable");
        // 共享 MinHook 时不能 MH_Uninitialize() —— 那会把 fsredir/steamhack 的 hook 一起拆掉。
        if (g_owns_minhook) MH_Uninitialize();
        g_owns_minhook = false;
        return false;
    }

    g_hooked = true;
    g_enabled.store(true);
    g_hook_count = enabled;
    log_line("[speedhack] engine ready · hooks " + std::to_string(enabled) + "/4");
    return true;
}

void speedhack_shutdown()
{
    if (!g_hooked) return;
    // 只有自己初始化的 MinHook 才能在这里整体卸载；共享时 fsredir/steamhack
    // 仍可能持有 hook，进程退出交给系统回收。
    if (g_owns_minhook)
    {
        MH_DisableHook(MH_ALL_HOOKS);
        MH_Uninitialize();
    }
    g_owns_minhook = false;
    g_hooked = false;
    g_hook_count = 0;
    g_enabled.store(false);
}

bool speedhack_set_speed(double speed)
{
    // 硬下限 1.0: 低于 1 倍一律拒绝(见 speedhack.h 的说明), 且不改动任何状态。
    if (!g_enabled.load() || !(speed >= kSpeedMin && speed <= kSpeedMax)) return false;

    std::lock_guard<std::mutex> lock(g_write_mtx);

    // 先取当前真实时间与旧虚拟时间, 更新 basetime/offset;
    // 若某个时钟挂钩失败(Real_* 为空), 回退直接调原 API, 绝不空指针崩溃。
    TimeState oldSt = g_state;
    TimeState newSt{};
    newSt.speed = speed;
    newSt.gtc_basetime = Real_GetTickCount ? Real_GetTickCount() : GetTickCount();
    newSt.gtc64_basetime = Real_GetTickCount64 ? Real_GetTickCount64() : GetTickCount64();
    newSt.tgt_basetime = Real_timeGetTime ? Real_timeGetTime() : timeGetTime();
    LARGE_INTEGER q{};
    if (Real_QPC) Real_QPC(&q);
    else QueryPerformanceCounter(&q);
    newSt.qpc_basetime = q.QuadPart;

    // offset = 旧虚拟时间 (保证切换倍率不跳变)
    newSt.gtc_offset = virt_gtc(oldSt, newSt.gtc_basetime);
    newSt.gtc64_offset = virt_gtc64(oldSt, newSt.gtc64_basetime);
    newSt.tgt_offset = virt_tgt(oldSt, newSt.tgt_basetime);
    newSt.qpc_offset = virt_qpc(oldSt, newSt.qpc_basetime);

    store_state_locked(newSt);
    log_line("[speedhack] speed -> " + speed_text(speed));
    return true;
}

double speedhack_get_speed()
{
    return g_enabled.load() ? load_state().speed : 1.0;
}

std::string speed_text(double speed)
{
    char buf[32] = {};
    std::snprintf(buf, sizeof buf, "%.2f", speed);
    std::string text(buf);
    const size_t dot = text.find('.');
    if (dot != std::string::npos)
    {
        // 至少保留一位小数("2.00" -> "2.0"), 免得日志里出现光秃秃的 "2x"
        while (text.size() > dot + 2 && text.back() == '0') text.pop_back();
    }
    return text + "x";
}

bool speedhack_active()
{
    return g_enabled.load() && g_hooked;
}

int speedhack_hook_count()
{
    return g_hooked ? g_hook_count : 0;
}
