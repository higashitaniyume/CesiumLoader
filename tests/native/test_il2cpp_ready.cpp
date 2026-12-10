// test_il2cpp_ready.cpp - IL2CPP 启动就绪状态机单元测试
//
// 覆盖 2026-12-10 慢盘启动竞态崩溃(0xC0000005 @ Class::Init(NULL) via il2cpp_domain_get)及
// Runtime::Init 尾声阶段的完整路径:
//   1. 慢盘未完成(corlib == nullptr): 绝不放行, 即使提前触发 post_init_hook 也不误判;
//   2. 慢盘中途错过 il2cpp_init 入口, 命中后置哨兵 il2cpp_set_config: 立即放行;
//   3. 慢盘中途翻转 corlib + is_vm_thread(nullptr), 无后置哨兵时经过 500ms 尾声保护放行;
//   4. 已完成初始化的快机(首轮即就绪): 经过 150ms 短尾声保护放行(期间命中后置哨兵则立即放行);
//   5. 钩子已观察到 il2cpp_init 进入但尚未返回: 即使探针全真且 post_init 置位也严守 NotReady;
//   6. 兼容兜底: is_vm_thread(nullptr) 恒 false 或导出缺失时, 在稳定窗口后降级放行避免死锁;
//   7. corlib 异常归零重置稳定计时器。

#include "runtime/il2cpp_ready.h"

#include <cstdio>
#include <cstdlib>

using cesium::runtime::il2cpp_ready::ProbeState;
using cesium::runtime::il2cpp_ready::ReadyGate;
using cesium::runtime::il2cpp_ready::ReadyReason;

#define CHECK(cond, msg)                                                           \
    do                                                                             \
    {                                                                              \
        if (!(cond))                                                               \
        {                                                                          \
            std::fprintf(stderr, "[FAIL] %s:%d: %s\n", __FILE__, __LINE__, (msg)); \
            std::exit(1);                                                          \
        }                                                                          \
    } while (0)

static void test_slow_boot_blocks_and_releases_on_post_init_sentinel()
{
    ReadyGate gate;
    ProbeState s;
    s.has_corlib_export = true;
    s.has_is_vm_thread = true;

    // 模拟本次崩溃现场: 主线程在 MetadataCache::Initialize() 中耗时 5 秒, corlib 仍为空。
    // 即使某版本在 il2cpp_init 之前就调过 set_config, corlib==null 硬门禁也必须拦住。
    s.post_init_hook_seen = true;
    CHECK(gate.evaluate(s, 0) == ReadyReason::NotReady,
          "corlib==null 时即便 post_init_hook_seen 为真也绝不能放行");
    s.post_init_hook_seen = false;

    for (uint64_t t = 50; t <= 10000; t += 50)
    {
        CHECK(gate.evaluate(s, t) == ReadyReason::NotReady,
              "corlib==null 时绝不能放行 il2cpp_domain_get");
    }

    // 主线程刚写完 corlib 与 s_FinalizerThread, 但还在 Runtime::Init 尾声跑模块初始化器。
    s.corlib_ready = true;
    CHECK(gate.evaluate(s, 10050) == ReadyReason::NotReady,
          "corlib 刚非空但 is_vm_thread(nullptr)==false 时不应放行");

    s.is_vm_thread_null = true;
    CHECK(gate.evaluate(s, 10100) == ReadyReason::NotReady,
          "观测到中途翻转时应进入 500ms 尾声保护, 不得 0ms 放行");

    // 20ms 后主线程从 il2cpp_init 返回并调用 UnityPlayer 的 il2cpp_set_config。
    s.post_init_hook_seen = true;
    CHECK(gate.evaluate(s, 10120) == ReadyReason::PostInitHookCompleted,
          "命中后置哨兵且 corlib 非空时应立即放行");
}

static void test_slow_boot_without_post_init_waits_transition_tail_guard()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.has_corlib_export = true;
    s.has_is_vm_thread = true;

    CHECK(gate.evaluate(s, 1000) == ReadyReason::NotReady, "初始未就绪");

    s.corlib_ready = true;
    s.is_vm_thread_null = true;
    CHECK(gate.evaluate(s, 2000) == ReadyReason::NotReady, "中途翻转进入 500ms 尾声保护起点");
    CHECK(gate.evaluate(s, 2499) == ReadyReason::NotReady, "未满 500ms 尾声保护不放行");
    CHECK(gate.evaluate(s, 2500) == ReadyReason::ReadonlyProbeReady, "满 500ms 后通过只读探针放行");
}

static void test_fast_boot_already_initialized_uses_short_tail_guard()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.has_corlib_export = true;
    s.corlib_ready = true;
    s.has_is_vm_thread = true;
    s.is_vm_thread_null = true;

    CHECK(gate.evaluate(s, 1000) == ReadyReason::NotReady, "首轮即就绪时记录 150ms 短尾声保护起点");
    CHECK(gate.evaluate(s, 1149) == ReadyReason::NotReady, "未满 150ms 不放行");
    CHECK(gate.evaluate(s, 1150) == ReadyReason::ReadonlyProbeReady, "满 150ms 后放行");
}

static void test_init_hook_entered_strictly_waits_for_completion()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.init_hook_entered = true;
    s.init_hook_completed = false;
    s.post_init_hook_seen = true;
    s.has_corlib_export = true;
    s.corlib_ready = true;
    s.has_is_vm_thread = true;
    s.is_vm_thread_null = true;

    // 即使只读探针与 post_init 全为 true 且等待很久, 只要 init_hook 未返回就必须死守。
    CHECK(gate.evaluate(s, 1000) == ReadyReason::NotReady,
          "init_hook_entered 未完成前不可提前放行");
    CHECK(gate.evaluate(s, 15000) == ReadyReason::NotReady,
          "init_hook_entered 不得被尾声窗口或 fallback 绕过");

    s.init_hook_completed = true;
    CHECK(gate.evaluate(s, 15050) == ReadyReason::InitHookCompleted,
          "init_hook_completed 置位后应立即返回 InitHookCompleted");
}

static void test_fallback_when_is_vm_thread_always_false()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.has_corlib_export = true;
    s.corlib_ready = true;
    s.has_is_vm_thread = true;
    s.is_vm_thread_null = false;

    CHECK(gate.evaluate(s, 5000) == ReadyReason::NotReady, "首次看到 corlib 只记录起点");
    CHECK(gate.evaluate(s, 7499) == ReadyReason::NotReady, "未满 2500ms 不应降级放行");
    CHECK(gate.evaluate(s, 7500) == ReadyReason::FallbackAfterCorlibStable,
          "满 2500ms 后应降级放行以兼容未来 Unity 变更");
}

static void test_fallback_when_is_vm_thread_export_missing()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.has_corlib_export = true;
    s.corlib_ready = true;
    s.has_is_vm_thread = false;

    CHECK(gate.evaluate(s, 1000) == ReadyReason::NotReady, "缺失 is_vm_thread 时先进入 1000ms 稳定窗口");
    CHECK(gate.evaluate(s, 1999) == ReadyReason::NotReady, "未满 1000ms 不应放行");
    CHECK(gate.evaluate(s, 2000) == ReadyReason::FallbackAfterCorlibStable,
          "满 1000ms 后应降级放行");
}

static void test_corlib_reset_clears_stability_timer()
{
    ReadyGate gate(150, 500, 2500, 1000);
    ProbeState s;
    s.has_corlib_export = true;
    s.corlib_ready = true;
    s.has_is_vm_thread = false;

    CHECK(gate.evaluate(s, 1000) == ReadyReason::NotReady, "记录 t=1000");
    s.corlib_ready = false;
    CHECK(gate.evaluate(s, 1200) == ReadyReason::NotReady, "corlib 归零重置计时");
    s.corlib_ready = true;
    CHECK(gate.evaluate(s, 1400) == ReadyReason::NotReady, "重新从 t=1400 起算");
    CHECK(gate.evaluate(s, 2399) == ReadyReason::NotReady, "距离 t=1400 未满 1000ms");
    CHECK(gate.evaluate(s, 2400) == ReadyReason::FallbackAfterCorlibStable, "距离 t=1400 满 1000ms 放行");
}

int main()
{
    test_slow_boot_blocks_and_releases_on_post_init_sentinel();
    test_slow_boot_without_post_init_waits_transition_tail_guard();
    test_fast_boot_already_initialized_uses_short_tail_guard();
    test_init_hook_entered_strictly_waits_for_completion();
    test_fallback_when_is_vm_thread_always_false();
    test_fallback_when_is_vm_thread_export_missing();
    test_corlib_reset_clears_stability_timer();
    std::printf("test_il2cpp_ready: all 7 tests passed\n");
    return 0;
}
