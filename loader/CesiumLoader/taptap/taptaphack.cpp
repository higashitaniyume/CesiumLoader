// taptaphack.cpp - TapTap 版绕过实现
//
// 两个 hook:
//   1. TapSDK.Core.Standalone.TapClientStandalone.IsLaunchedFromTapTapPC()
//      TapSDK.Core.Standalone.TapCoreStandalone.IsLaunchedFromTapTapPC()
//      -> 恒返回一个常驻的已完成 Task<bool> = true 的对象(构造一次, 两处复用)
//      门禁路径是 IsLaunchedFromTapTapPC -> RunClientBridgeMethod, 它要求真机启动
//      于 TapTap PC 客户端(拿不到 -> needQuitGame=true -> 对话框“获取游戏信息失败”)。
//      绕过只是让游戏按“已从 TapTap 客户端启动”继续走启动流程。
//   2. taptap_api.dll!TapSDK_RestartAppIfNecessary() -> 恒返回 0
//      (与 Steam 的 SteamAPI_RestartAppIfNecessary 是同槽位)
//
// MinHook 所有权归 speedhack.cpp, 本模块只挂自己的 hook; 任何解析/调用失败都只记日志,
// 绝不阻止游戏启动。

#include "taptap/taptaphack.h"
#include "taptap/taptap_path.h"

#include "platform/loader.h"

#include <atomic>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <exception>
#include <string>
#include <vector>
#include <filesystem>

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <MinHook.h>

namespace fs = std::filesystem;

#include "steam/steam_diagnostics.h"

namespace
{

// ---------- 状态 ----------
bool g_installed = false;
int g_hook_count = 0;
bool g_mh_ready = false;

bool ensure_minhook()
{
    if (g_mh_ready) return true;
    MH_STATUS st = MH_Initialize();
    if (st != MH_OK && st != MH_ERROR_ALREADY_INITIALIZED)
    {
        log_line("[taptaphack] MinHook init failed: " + std::to_string((int)st));
        return false;
    }
    g_mh_ready = true;
    return true;
}

// ---------- 查找 ----------
struct MethodHit
{
    void* method = nullptr;   // MethodInfo*
    std::string image;
    std::string ns;
};

inline void* method_pointer_of(void* mi) { return mi ? *reinterpret_cast<void**>(mi) : nullptr; }
inline const char* cstr_or(const char* s, const char* fb) { return s ? s : fb; }

MethodHit find_method_anywhere(const cesium_safe::il2cpp_tbl& t,
                               const char* cls_name, const char* meth_name,
                               const std::vector<std::string>& candidate_namespaces)
{
    if (!t.domain_get_assemblies || !t.assembly_get_image || !t.image_get_name ||
        !t.domain_get || !t.class_from_name || !t.class_get_methods ||
        !t.method_get_name || !t.method_get_param_count)
        return {};

    size_t count = 0;
    void** assemblies = t.domain_get_assemblies(t.domain_get(), &count);
    if (!assemblies) return {};

    for (size_t i = 0; i < count; i++)
    {
        if (!assemblies[i]) continue;
        void* image = t.assembly_get_image(assemblies[i]);
        if (!image) continue;
        const char* image_name = t.image_get_name(image);

        for (const std::string& ns : candidate_namespaces)
        {
            void* cls = t.class_from_name(image, ns.c_str(), cls_name);
            if (!cls) continue;

            void* iter = nullptr;
            for (;;)
            {
                void* mm = t.class_get_methods(cls, &iter);
                if (!mm) break;
                const char* mn = t.method_get_name(mm);
                if (!mn || strcmp(mn, meth_name) != 0) continue;
                if (t.method_get_param_count(mm) != 0) continue;

                MethodHit hit;
                hit.method = mm;
                hit.image = image_name ? image_name : "(null)";
                hit.ns = ns;
                return hit;
            }
        }
    }
    return {};
}

// ---------- Task<bool>(true) ----------
void* g_task_true = nullptr;
void* g_task_true_class = nullptr;
uint32_t g_task_true_gchandle = 0;
bool g_task_ready = false;

void* Hook_IsLaunchedFromTapTapPC(void* /*this_ptr*/, void* /*method_info*/)
{
    return g_task_true;
}

// 按**参数类型**精确挑出 Task<bool>::.ctor(Boolean)。筛不到就放弃。
void* find_task_bool_ctor(const cesium_safe::il2cpp_tbl& t, void* cls, void* bool_cls)
{
    if (!cls || !bool_cls || !t.class_get_methods || !t.method_get_name ||
        !t.method_get_param_count || !t.method_get_param || !t.type_get_object || !t.class_from_system_type)
        return nullptr;

    void* iter = nullptr;
    for (;;)
    {
        void* m = t.class_get_methods(cls, &iter);
        if (!m) break;
        const char* n = t.method_get_name(m);
        if (!n || strcmp(n, ".ctor") != 0) continue;
        if (t.method_get_param_count(m) != 1) continue;
        void* pt = t.method_get_param(m, 0);
        if (!pt) continue;
        void* pto = t.type_get_object(pt);
        void* pcls = pto ? t.class_from_system_type(pto) : nullptr;
        if (pcls == bool_cls) return m;
    }
    return nullptr;
}

// POD + SEH 安全边界: 把 IL2CPP 构造 Task<bool>(true) 的所有调用隔离在无 C++ 析构对象的
// 函数里, 防止任何 ABI/布局异常直接带走整个游戏进程。
// 注意 IL2CPP 约定: il2cpp_runtime_invoke 对值类型参数(System.Boolean)要求传**未装箱的原始值指针**
// (&one), 而不是装箱后的 Il2CppObject*(后者会把 klass 指针低字节误读为 bool 值)。
struct PodTaskBoolResult
{
    void* obj;
    void* exc;
    uint32_t gchandle;
    unsigned long seh_code;
    int step; // 0=ok, 2=alloc_failed, 3=managed_exc, 4=probe_not_completed, 5=probe_not_true
    int probed_completed;
    int probed_result;
};

void pod_create_task_bool(const cesium_safe::il2cpp_tbl* t,
                          void* task_cls,
                          void* ctor,
                          void* get_is_completed,
                          void* get_result,
                          PodTaskBoolResult* out)
{
    out->obj = nullptr;
    out->exc = nullptr;
    out->gchandle = 0;
    out->seh_code = 0;
    out->step = 0;
    out->probed_completed = -1;
    out->probed_result = -1;

    __try
    {
        void* obj = t->object_new(task_cls);
        if (!obj)
        {
            out->step = 2;
            return;
        }

        uint8_t one = 1;
        void* args[1] = { &one };
        void* exc = nullptr;
        t->runtime_invoke(ctor, obj, args, &exc);
        if (exc)
        {
            out->exc = exc;
            out->step = 3;
            return;
        }

        // 安装期语义探针: 校验构造出的 Task<bool> 确实已完成且 Result == true
        if (get_is_completed && t->object_unbox)
        {
            void* pexc = nullptr;
            void* ret = t->runtime_invoke(get_is_completed, obj, nullptr, &pexc);
            if (!pexc && ret)
            {
                uint8_t* p = reinterpret_cast<uint8_t*>(t->object_unbox(ret));
                out->probed_completed = (p && *p != 0) ? 1 : 0;
                if (out->probed_completed != 1)
                {
                    out->step = 4;
                    return;
                }
            }
        }
        if (get_result && t->object_unbox)
        {
            void* pexc = nullptr;
            void* ret = t->runtime_invoke(get_result, obj, nullptr, &pexc);
            if (!pexc && ret)
            {
                uint8_t* p = reinterpret_cast<uint8_t*>(t->object_unbox(ret));
                out->probed_result = (p && *p == 1) ? 1 : (p ? static_cast<int>(*p) : -1);
                if (out->probed_result != 1)
                {
                    out->step = 5;
                    return;
                }
            }
        }

        if (t->gchandle_new)
        {
            out->gchandle = t->gchandle_new(obj, /*pinned=*/false);
        }
        out->obj = obj;
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        out->seh_code = GetExceptionCode();
        out->obj = nullptr;
    }
}

void* find_zero_arg_method_in_hierarchy(const cesium_safe::il2cpp_tbl& t, void* cls, const char* name)
{
    if (!cls || !name || !t.class_get_method_from_name) return nullptr;
    for (void* cur = cls; cur != nullptr; cur = (t.class_get_parent ? t.class_get_parent(cur) : nullptr))
    {
        void* m = t.class_get_method_from_name(cur, name, 0);
        if (m) return m;
        if (!t.class_get_parent) break;
    }
    return nullptr;
}

// 构造常驻的已完成 Task<bool>(true)。从目标方法的返回类型推导 Task<bool> 的 Il2CppClass,
// Task<bool> 与 Task<Lobby[]> 共用同一套语义: ctor(Boolean) 之后 await 立刻返回 true。
// 失败只记日志、返回 false, 由调用方 fail-safe。
bool ensure_task_true(const cesium_safe::il2cpp_tbl& t, void* sample_method)
{
    if (g_task_ready) return true;

    struct { const char* n; const void* p; } need[] = {
        { "method_get_return_type",     (const void*)t.method_get_return_type },
        { "type_get_object",            (const void*)t.type_get_object },
        { "class_from_system_type",     (const void*)t.class_from_system_type },
        { "object_new",                 (const void*)t.object_new },
        { "value_box",                  (const void*)t.value_box },
        { "class_get_methods",          (const void*)t.class_get_methods },
        { "method_get_name",            (const void*)t.method_get_name },
        { "method_get_param_count",     (const void*)t.method_get_param_count },
        { "method_get_param",           (const void*)t.method_get_param },
        { "runtime_invoke",             (const void*)t.runtime_invoke },
        { "get_corlib",                 (const void*)t.get_corlib },
        { "class_from_name",            (const void*)t.class_from_name },
        { "type_get_name",              (const void*)t.type_get_name },
    };
    std::string missing;
    for (auto& n : need) if (!n.p) { if (!missing.empty()) missing += ", "; missing += n.n; }
    if (!missing.empty())
    {
        log_line("[taptaphack] IL2CPP function table missing: " + missing + "; skipping IsLaunchedFromTapTapPC hook");
        return false;
    }

    void* ret = t.method_get_return_type(sample_method);
    if (!ret)
    {
        log_line("[taptaphack] method_get_return_type returned null; skipping hook");
        return false;
    }
    void* tobj = t.type_get_object(ret);
    void* task_cls = tobj ? t.class_from_system_type(tobj) : nullptr;
    const std::string ret_name = t.type_get_name ? cstr_or(t.type_get_name(ret), "(null)") : std::string("(null)");
    if (!task_cls || ret_name.find("Task") == std::string::npos)
    {
        log_line("[taptaphack] unexpected return type \"" + ret_name + "\"; skipping hook");
        return false;
    }

    void* corlib = t.get_corlib();
    void* bool_cls = corlib ? t.class_from_name(corlib, "System", "Boolean") : nullptr;
    if (!bool_cls)
    {
        log_line("[taptaphack] System.Boolean not found in corlib; skipping hook");
        return false;
    }

    void* ctor = find_task_bool_ctor(t, task_cls, bool_cls);
    if (!ctor)
    {
        log_line("[taptaphack] Task<bool>::.ctor(Boolean) not found; skipping hook");
        return false;
    }
    void* ctor_ptr = method_pointer_of(ctor);
    if (!ctor_ptr)
    {
        log_line("[taptaphack] Task<bool>::.ctor(Boolean) methodPointer is null; skipping hook");
        return false;
    }

    void* get_is_completed = find_zero_arg_method_in_hierarchy(t, task_cls, "get_IsCompleted");
    void* get_result = find_zero_arg_method_in_hierarchy(t, task_cls, "get_Result");

    PodTaskBoolResult res{};
    pod_create_task_bool(&t, task_cls, ctor, get_is_completed, get_result, &res);
    if (res.seh_code != 0)
    {
        char buf[32] = {};
        std::snprintf(buf, sizeof buf, "0x%08lX", res.seh_code);
        log_line(std::string("[taptaphack] Task<bool> construction raised SEH exception ") + buf + "; skipping hook");
        return false;
    }
    if (res.step == 3 || res.exc != nullptr)
    {
        log_line("[taptaphack] Task<bool> construction raised a managed exception");
        return false;
    }
    if (!res.obj)
    {
        log_line("[taptaphack] Task<bool> construction/probe failed (step=" + std::to_string(res.step) +
                 ", completed=" + std::to_string(res.probed_completed) +
                 ", result=" + std::to_string(res.probed_result) + ")");
        return false;
    }

    if (res.gchandle != 0) g_task_true_gchandle = res.gchandle;
    g_task_true = res.obj;
    g_task_true_class = task_cls;
    g_task_ready = true;
    return true;
}

// ---------- TapSDK_RestartAppIfNecessary ----------
using Fn_RestartApp = int (*)(unsigned int);
Fn_RestartApp g_real_restart = nullptr;
void* g_restart_target = nullptr;
bool g_restart_hooked = false;

int Hook_RestartApp(unsigned int /*appid*/)
{
    return 0;
}

std::wstring taptap_api_path()
{
    wchar_t buf[1024];
    DWORD n = GetModuleFileNameW(nullptr, buf, 1024);
    if (n == 0 || n >= 1024) return L"";
    std::wstring exe(buf, n);
    size_t pos = exe.find_last_of(L"\\/");
    std::wstring dir = (pos == std::wstring::npos) ? L"." : exe.substr(0, pos);
    return cesium::taptap::find_taptap_api_in_dir(dir);
}

bool install_restart_check()
{
    std::wstring path = taptap_api_path();
    if (path.empty())
    {
        log_line("[taptaphack] taptap_api.dll not found under *_Data\\Plugins\\x86_64, skipping TapSDK_RestartAppIfNecessary");
        return false;
    }

    HMODULE mod = LoadLibraryExW(path.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
    DWORD load_err = mod ? 0 : GetLastError();
    if (!mod) mod = GetModuleHandleW(L"taptap_api.dll");
    if (!mod)
    {
        log_line(L"[taptaphack] failed to load taptap_api.dll (" + std::to_wstring(load_err) +
                 L"), skipping TapSDK_RestartAppIfNecessary: " + path);
        return false;
    }
    log_line(L"[taptaphack] taptap_api.dll loaded: " + path);

    void* target = reinterpret_cast<void*>(GetProcAddress(mod, "TapSDK_RestartAppIfNecessary"));
    if (!target)
    {
        log_line("[taptaphack] taptap_api.dll does not export TapSDK_RestartAppIfNecessary, skipping");
        return false;
    }

    if (!ensure_minhook()) return false;

    MH_STATUS st = MH_CreateHook(target, (LPVOID)&Hook_RestartApp, (LPVOID*)&g_real_restart);
    if (st != MH_OK)
    {
        log_line("[taptaphack] MH_CreateHook(TapSDK_RestartAppIfNecessary) failed: " + std::to_string((int)st));
        return false;
    }
    st = MH_EnableHook(target);
    if (st != MH_OK)
    {
        log_line("[taptaphack] MH_EnableHook(TapSDK_RestartAppIfNecessary) failed: " + std::to_string((int)st));
        MH_RemoveHook(target);
        return false;
    }

    g_restart_target = target;
    g_restart_hooked = true;
    log_line("[taptaphack] TapSDK_RestartAppIfNecessary hook enabled (always returns 0)");
    return true;
}

// ---------- IsLaunchedFromTapTapPC 接线 ----------
void* g_launched_task_target_1 = nullptr;
void* g_launched_task_target_2 = nullptr;
void* g_launched_method_1 = nullptr;
void* g_launched_method_2 = nullptr;
bool g_launched_hooked_1 = false;
bool g_launched_hooked_2 = false;

bool install_launched_hook(const cesium_safe::il2cpp_tbl& t, const MethodHit& hit,
                           int which, void** out_target, void** out_method)
{
    if (!ensure_minhook()) return false;
    if (!ensure_task_true(t, hit.method)) return false;

    void* target = method_pointer_of(hit.method);
    if (!target) return false;

    MH_STATUS st = MH_CreateHook(target, (LPVOID)&Hook_IsLaunchedFromTapTapPC,
                                 which == 1 ? (LPVOID*)&g_launched_method_1
                                            : (LPVOID*)&g_launched_method_2);
    if (st != MH_OK) return false;
    st = MH_EnableHook(target);
    if (st != MH_OK) { MH_RemoveHook(target); return false; }

    *out_target = target;
    return true;
}

} // namespace

// =====================================================================================
// 对外接口
// =====================================================================================

bool taptaphack_install(const cesium_safe::il2cpp_tbl& t,
                        bool bypass_launched,
                        bool bypass_restart_check,
                        bool bypass_login)
{
    if (g_installed) return g_hook_count > 0;
    g_installed = true;

    log_line("[taptaphack] installing TapTap bypass ...");
    int hooks = 0;

    try
    {
        const std::vector<std::string> kCandidates = {
            "", "TapTap", "TapSDK", "TapSDK.Core", "TapSDK.Core.Standalone",
            "TapSDK.Core.Runtime", "TapSDK.Login", "TapSDK.Login.Standalone",
            "TapSDK.Login.Runtime", "BnSdk", "Platform", "Game", "Client"
        };

        // 阶段1: IsLaunchedFromTapTapPC 恒通过(两个同名同签名实现都要挂)
        if (bypass_launched)
        {
            MethodHit a = find_method_anywhere(t, "TapClientStandalone", "IsLaunchedFromTapTapPC", kCandidates);
            MethodHit b = find_method_anywhere(t, "TapCoreStandalone", "IsLaunchedFromTapTapPC", kCandidates);

            if (a.method)
            {
                if (install_launched_hook(t, a, 1, &g_launched_task_target_1, &g_launched_method_1))
                {
                    g_launched_hooked_1 = true;
                    hooks++;
                    log_line("[taptaphack] IsLaunchedFromTapTapPC hooked (class=TapClientStandalone, image=" + a.image + ", ns=\"" + a.ns + "\")");
                }
            }
            else
            {
                log_line("[taptaphack] IsLaunchedFromTapTapPC not found in TapClientStandalone");
            }

            if (b.method)
            {
                if (install_launched_hook(t, b, 2, &g_launched_task_target_2, &g_launched_method_2))
                {
                    g_launched_hooked_2 = true;
                    hooks++;
                    log_line("[taptaphack] IsLaunchedFromTapTapPC hooked (class=TapCoreStandalone, image=" + b.image + ", ns=\"" + b.ns + "\")");
                }
            }
            else
            {
                log_line("[taptaphack] IsLaunchedFromTapTapPC not found in TapCoreStandalone");
            }
        }
        else
        {
            log_line("[taptaphack] tapTapBypassEnabled=false, skipping IsLaunchedFromTapTapPC (game behaves as vanilla)");
        }

        // 阶段2: TapSDK_RestartAppIfNecessary 恒 0
        if (bypass_restart_check)
        {
            if (install_restart_check()) hooks++;
        }

        // login stubs: 签名未钉死, 仅留开关与日志(实证后实现)。
        if (bypass_login)
        {
            log_line("[taptaphack] tapTapBypassLogin=true but login stubs are not implemented yet; logged only");
        }
    }
    catch (const std::exception& ex)
    {
        log_line(std::string("[taptaphack] unexpected C++ exception while installing TapTap bypass: ") + ex.what());
    }
    catch (...)
    {
        log_line("[taptaphack] unexpected unknown C++ exception while installing TapTap bypass");
    }

    g_hook_count = hooks;
    if (hooks == 0)
    {
        log_line("[taptaphack] done: enabled 0 hook(s) (no TapTap SDK detected in this client)");
    }
    else
    {
        log_line("[taptaphack] done: enabled " + std::to_string(hooks) + " hook(s)");
    }
    return hooks > 0;
}

int taptaphack_hook_count()
{
    return g_hook_count;
}

void taptaphack_uninstall()
{
    if (!g_mh_ready) return;

    if (g_launched_hooked_1 && g_launched_task_target_1)
    {
        MH_DisableHook(g_launched_task_target_1);
        MH_RemoveHook(g_launched_task_target_1);
        g_launched_hooked_1 = false;
        g_launched_task_target_1 = nullptr;
    }
    if (g_launched_hooked_2 && g_launched_task_target_2)
    {
        MH_DisableHook(g_launched_task_target_2);
        MH_RemoveHook(g_launched_task_target_2);
        g_launched_hooked_2 = false;
        g_launched_task_target_2 = nullptr;
    }
    if (g_restart_hooked && g_restart_target)
    {
        MH_DisableHook(g_restart_target);
        MH_RemoveHook(g_restart_target);
        g_restart_hooked = false;
        g_restart_target = nullptr;
    }

    g_installed = false;
    g_hook_count = 0;
    g_mh_ready = false;
}
