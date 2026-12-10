// il2cpp_ready.h - IL2CPP 初始化就绪判定状态机(纯逻辑, 无 Win32/MinHook 依赖)
//
// 背景(实机崩溃转储定位, 2026-12-10):
//   il2cpp_domain_get() (il2cpp::vm::Domain::GetCurrent) 并不是无副作用的只读查询:
//   当全局 S_domain 仍为 nullptr 时, 它会主动尝试分配 Il2CppDomain 并调用
//   Object::New(il2cpp_defaults.appdomain_class)。
//   在慢盘/冷启动/杀软扫描等场景下, 主线程在 il2cpp_init() (Runtime::Init) 内耗时数秒,
//   如果引导线程此时直接轮询 il2cpp_domain_get(), 会把尚未赋值的 appdomain_class (NULL)
//   传给 Class::Init(NULL), 在 [rcx+0x135] 触发 0xC0000005 崩溃。
//
// 本状态机把"何时可以安全首次调用 il2cpp_domain_get()"收口为可独立单测的纯决策逻辑:
//   1. 权威路径 A (InitHookCompleted): 通过 MinHook 挂钩 il2cpp_init / il2cpp_init_utf16。
//      只要观察到进入, 就严格等待最外层成功返回; 期间绝不提前放行。
//   2. 权威路径 B (PostInitHookCompleted): 同时挂钩 UnityPlayer 在 il2cpp_init() 返回后
//      立刻调用的 il2cpp_set_config / il2cpp_set_config_utf16。
//      即使装钩时主线程已进入 il2cpp_init() 中途(错过入口), 只要它尚未返回, 退出后的下一瞬
//      必命中该哨兵(要求同时满足 corlib_ready 且非 init_hook_entered, 防前置调用误判)。
//   3. 只读探针路径 (ReadonlyProbeReady): 当上述两类钩子均在调用之后才装上(例如快机早已
//      完成初始化, 或某版本引擎不调用 il2cpp_set_config):
//      - 硬门禁: 必须先观察到 il2cpp_get_corlib() != nullptr(纯读全局变量, 零副作用)。
//      - 二级门禁: il2cpp_is_vm_thread(nullptr) == true(比较 s_FinalizerThread != thread,
//        仅在 Domain::GetCurrent()、主线程 Thread::Attach() 与 Finalizer 启动之后才为 true)。
//      - 尾声保护: Finalizer 线程写 s_FinalizerThread 后, 主线程在 Runtime::Init 尾部
//        仍有 String.Empty / Domain::ContextInit / 模块初始化器收尾; 因此对只读探针再施加
//        短尾声保护窗口(首轮即就绪 150ms, 观测到中途翻转 500ms; 期间若命中后置哨兵则立即放行)。
//   4. 兼容兜底 (FallbackAfterCorlibStable): 若未来某版 Unity 改变 il2cpp_is_vm_thread(nullptr)
//      语义恒返回 false(或该导出缺失), 在 corlib 已非空并持续经过稳定窗口后降级放行, 避免死锁。

#pragma once

#include <cstdint>

namespace cesium::runtime::il2cpp_ready
{

enum class ReadyReason
{
    NotReady = 0,
    InitHookCompleted,          // il2cpp_init / il2cpp_init_utf16 钩子观测到最外层成功返回
    PostInitHookCompleted,      // il2cpp_set_config* 后置哨兵观测到 il2cpp_init 已返回(且 corlib 非空)
    ReadonlyProbeReady,         // 未命中钩子, 但 corlib 与 is_vm_thread(nullptr) 就绪且通过尾声保护
    FallbackAfterCorlibStable,  // 未命中钩子且 is_vm_thread 不可用/恒 false, corlib 持续稳定后降级放行
};

inline const char* reason_name(ReadyReason r)
{
    switch (r)
    {
    case ReadyReason::InitHookCompleted:         return "init-hook";
    case ReadyReason::PostInitHookCompleted:     return "post-init-hook";
    case ReadyReason::ReadonlyProbeReady:        return "readonly-probe";
    case ReadyReason::FallbackAfterCorlibStable: return "corlib-fallback";
    case ReadyReason::NotReady:
    default:                                     return "not-ready";
    }
}

struct ProbeState
{
    bool init_hook_entered = false;   // il2cpp_init / il2cpp_init_utf16 已进入
    bool init_hook_completed = false; // il2cpp_init / il2cpp_init_utf16 最外层已成功返回
    bool post_init_hook_seen = false; // il2cpp_set_config / il2cpp_set_config_utf16 已被调用
    bool has_corlib_export = false;   // 是否解析到 il2cpp_get_corlib
    bool corlib_ready = false;        // il2cpp_get_corlib() != nullptr
    bool has_is_vm_thread = false;    // 是否解析到 il2cpp_is_vm_thread
    bool is_vm_thread_null = false;   // il2cpp_is_vm_thread(nullptr) == true
};

class ReadyGate
{
public:
    static constexpr uint64_t kDefaultTailGuardInitialMs = 150;
    static constexpr uint64_t kDefaultTailGuardTransitionMs = 500;
    static constexpr uint64_t kDefaultFallbackWithVmThreadMs = 2500;
    static constexpr uint64_t kDefaultFallbackWithoutVmThreadMs = 1000;

    explicit ReadyGate(uint64_t tail_guard_initial_ms = kDefaultTailGuardInitialMs,
                       uint64_t tail_guard_transition_ms = kDefaultTailGuardTransitionMs,
                       uint64_t fallback_with_vm_thread_ms = kDefaultFallbackWithVmThreadMs,
                       uint64_t fallback_without_vm_thread_ms = kDefaultFallbackWithoutVmThreadMs)
        : tail_guard_initial_ms_(tail_guard_initial_ms),
          tail_guard_transition_ms_(tail_guard_transition_ms),
          fallback_with_vm_thread_ms_(fallback_with_vm_thread_ms),
          fallback_without_vm_thread_ms_(fallback_without_vm_thread_ms)
    {
    }

    ReadyReason evaluate(const ProbeState& state, uint64_t now_ms)
    {
        const bool is_first_poll = !polled_once_;
        polled_once_ = true;

        // 1. 钩子亲眼看到 il2cpp_init 最外层成功返回: 最权威信号, 立即放行。
        if (state.init_hook_completed)
        {
            return ReadyReason::InitHookCompleted;
        }

        // 2. 钩子已观察到 il2cpp_init 正在主线程执行中: 严格等待它返回,
        //    绝不走只读探针、后置哨兵或降级逻辑提前放行。
        if (state.init_hook_entered)
        {
            reset_probe_timers();
            observed_not_ready_ = true;
            return ReadyReason::NotReady;
        }

        // 3. 硬门禁: 若解析到 il2cpp_get_corlib, 必须先观测到其非空
        //    (还在 MetadataCache::Initialize 阶段时为 NULL)。
        if (state.has_corlib_export && !state.corlib_ready)
        {
            reset_probe_timers();
            observed_not_ready_ = true;
            return ReadyReason::NotReady;
        }

        // 4. 后置哨兵(il2cpp_set_config*): 仅在 corlib 与 is_vm_thread(nullptr) 均已就绪时采信,
        //    双重防止前置调用或在 S_domain 尚未创建时误判。命中说明 il2cpp_init() 已彻底返回。
        if (state.post_init_hook_seen && (!state.has_is_vm_thread || state.is_vm_thread_null))
        {
            return ReadyReason::PostInitHookCompleted;
        }

        // 5. 只读探针: corlib 非空且 il2cpp_is_vm_thread(nullptr) == true。
        //    为避开 Finalizer 启动到 Runtime::Init 释放 s_InitMutex 之间的尾声阶段
        //    (String.Empty / Domain::ContextInit / 模块初始化器), 施加短尾声保护窗口。
        if (state.has_is_vm_thread && state.is_vm_thread_null)
        {
            if (!vm_probe_first_seen_)
            {
                vm_probe_first_seen_ = true;
                vm_probe_first_seen_ms_ = now_ms;
                vm_probe_seen_on_first_poll_ = (is_first_poll && !observed_not_ready_);
            }
            const uint64_t wait_ms = vm_probe_seen_on_first_poll_
                ? tail_guard_initial_ms_
                : tail_guard_transition_ms_;
            const uint64_t elapsed = (now_ms >= vm_probe_first_seen_ms_)
                ? (now_ms - vm_probe_first_seen_ms_) : 0;
            if (elapsed >= wait_ms)
            {
                return ReadyReason::ReadonlyProbeReady;
            }
            return ReadyReason::NotReady;
        }

        // is_vm_thread(nullptr) 尚为 false 或缺失该导出: 清除 vm 探针起点并进入 corlib 稳定降级计时。
        vm_probe_first_seen_ = false;
        vm_probe_first_seen_ms_ = 0;
        observed_not_ready_ = true;

        if (!corlib_first_seen_)
        {
            corlib_first_seen_ = true;
            corlib_first_seen_ms_ = now_ms;
            return ReadyReason::NotReady;
        }

        const uint64_t elapsed = (now_ms >= corlib_first_seen_ms_) ? (now_ms - corlib_first_seen_ms_) : 0;
        const uint64_t limit = state.has_is_vm_thread
            ? fallback_with_vm_thread_ms_
            : fallback_without_vm_thread_ms_;
        if (elapsed >= limit)
        {
            return ReadyReason::FallbackAfterCorlibStable;
        }
        return ReadyReason::NotReady;
    }

private:
    void reset_probe_timers()
    {
        corlib_first_seen_ = false;
        corlib_first_seen_ms_ = 0;
        vm_probe_first_seen_ = false;
        vm_probe_first_seen_ms_ = 0;
        vm_probe_seen_on_first_poll_ = false;
    }

    uint64_t tail_guard_initial_ms_;
    uint64_t tail_guard_transition_ms_;
    uint64_t fallback_with_vm_thread_ms_;
    uint64_t fallback_without_vm_thread_ms_;

    bool     polled_once_ = false;
    bool     observed_not_ready_ = false;
    bool     corlib_first_seen_ = false;
    uint64_t corlib_first_seen_ms_ = 0;
    bool     vm_probe_first_seen_ = false;
    uint64_t vm_probe_first_seen_ms_ = 0;
    bool     vm_probe_seen_on_first_poll_ = false;
};

} // namespace cesium::runtime::il2cpp_ready
