// test_module_monitor.cpp - 原生模块监控与时间钩子篡改检测单元测试
//
// 覆盖 5 组核心能力:
//   1) 分类与高危名单判定(sys / game / third-party / risk, 优先级、大小写、前缀撞名、中文路径)
//   2) 增量 diff(+LOAD / -UNLOAD / 稳态 / 同路径换基址重载)
//   3) x64 常见跳转指令目标解码(E9 / EB / FF 25 00 00 00 00 / FF 25 [rip+disp] / 48 B8 / 49 BB / push-ret)
//   4) 实机可执行页前 16 字节基线采集 + 篡改检出(含直跳与 2 跳匿名中继解析、防重复告警、PAGE_NOACCESS 容错)
//   5) 当前进程全量模块枚举 + 中文目录 modules-<sid>.txt 写盘/追加 + Toys SessionLogRegex 兼容性校验

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

#include "../../loader/CesiumLoader/logging/logging.h"
#include "../../loader/CesiumLoader/runtime/module_monitor.h"

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <iostream>
#include <regex>
#include <string>
#include <vector>

namespace
{
using namespace cesium::module_monitor;

int g_fail = 0;

void fail(const std::string& msg)
{
    ++g_fail;
    std::cout << "  [FAIL] " << msg << "\n";
}

void expect(bool cond, const std::string& msg)
{
    if (!cond) fail(msg);
}

std::string lower_ascii(std::string s)
{
    for (char& c : s)
    {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
    }
    return s;
}

std::string read_utf8_file(const std::wstring& path)
{
    std::ifstream in(path, std::ios::binary);
    if (!in) return std::string();
    return std::string((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
}

std::string to_utf8_local(const std::wstring& w)
{
    if (w.empty()) return std::string();
    const int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()),
                                      nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string();
    std::string out(static_cast<size_t>(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()),
                        out.data(), n, nullptr, nullptr);
    return out;
}

void test_classification()
{
    std::cout << "  [1] classify_module (sys/game/third-party/risk)\n";
    const std::wstring game_dir = L"E:\\游戏目录\\Astral Party";
    const std::wstring win_dir = L"C:\\Windows";
    std::string reason;

    // sys
    expect(classify_module(L"C:\\Windows\\System32\\ntdll.dll", game_dir, win_dir, &reason) == ModuleCategory::System && reason.empty(),
           "System32 ntdll.dll should be sys");
    expect(classify_module(L"c:/windows/WinSxS/amd64_foo/bar.dll", game_dir, win_dir, &reason) == ModuleCategory::System,
           "forward-slash WinSxS path should be sys");
    expect(classify_module(L"\\\\?\\C:\\WINDOWS\\SysWOW64\\kernel32.dll", game_dir, win_dir, &reason) == ModuleCategory::System,
           "extended \\\\?\\ Windows path should be sys");

    // game (中文目录 + 子树)
    expect(classify_module(L"E:\\游戏目录\\Astral Party\\AstralParty_CN.exe", game_dir, win_dir, &reason) == ModuleCategory::Game,
           "game exe in Chinese dir should be game");
    expect(classify_module(L"E:\\游戏目录\\Astral Party\\AstralParty_ModLoader\\CesiumLoader.dll", game_dir, win_dir, &reason) == ModuleCategory::Game,
           "CesiumLoader.dll inside loader subdir should be game");
    expect(classify_module(L"e:/游戏目录/astral party/AstralParty_CN_Data/Plugins/x86_64/cri_ware_unity.dll", game_dir, win_dir, &reason) == ModuleCategory::Game,
           "plugin inside _Data subdir should be game");

    // 前缀撞名不能误判
    expect(classify_module(L"C:\\Windows2\\System32\\fake.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty,
           "C:\\Windows2 must not match C:\\Windows");
    expect(classify_module(L"E:\\游戏目录\\Astral Party2\\other.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty,
           "Astral Party2 must not match Astral Party");

    // third-party
    expect(classify_module(L"D:\\Steam\\gameoverlayrenderer64.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty && reason.empty(),
           "Steam overlay should be third-party");
    expect(classify_module(L"C:\\Tools\\openspeedy.exe", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty,
           "non-dll openspeedy.exe should not match openspeedy*.dll");

    // risk (最高优先级, 即使放到 game/sys 目录里也要判 risk)
    expect(classify_module(L"C:\\Program Files\\Cheat Engine 7.5\\SpeedHack-x86_64.DLL", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-speedhack",
           "CE speedhack-x86_64.dll should be risk");
    expect(classify_module(L"E:\\游戏目录\\Astral Party\\speedhack-i386.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-speedhack",
           "risk must override game dir");
    expect(classify_module(L"C:\\Windows\\System32\\OpenSpeedy64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "external-speedhack",
           "risk must override windows dir for openspeedy*.dll");
    expect(classify_module(L"D:\\CE\\vehdebug-x86_64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-vehdebug",
           "vehdebug-x86_64.dll should be risk");
    expect(classify_module(L"D:\\CE\\luaclient-x86_64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-luaclient",
           "luaclient-x86_64.dll should be risk");
    expect(classify_module(L"D:\\CE\\ced3d11hook64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-d3dhook",
           "ced3d11hook64.dll should be risk");
    expect(classify_module(L"D:\\CE\\d3dhook64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-d3dhook",
           "d3dhook64.dll should be risk");
    expect(classify_module(L"C:\\Program Files\\Cheat Engine\\autorun\\dlls\\MonoDataCollector64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-mono",
           "MonoDataCollector64.dll should be risk");
    expect(classify_module(L"C:\\Program Files\\Cheat Engine\\DotNetDataCollector64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-dotnet",
           "DotNetDataCollector64.dll should be risk");
    expect(classify_module(L"D:\\tools\\allochook-x86_64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-allochook",
           "allochook-x86_64.dll should be risk");
    expect(classify_module(L"D:\\tools\\winhook-x86_64.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-winhook",
           "winhook-x86_64.dll should be risk");
    expect(classify_module(L"C:\\Program Files\\Cheat Engine 7.5\\autorun\\dlls\\custom_helper.dll", game_dir, win_dir, &reason) == ModuleCategory::Risk &&
           reason == "cheat-engine-component",
           "DLL under Cheat Engine directory should be risk");

    // 杀毒软件与 Windows 安全组件绝不误判为 risk
    expect(classify_module(L"C:\\ProgramData\\Microsoft\\Windows Defender\\Platform\\4.18.26110.10-0\\MpOav.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty &&
           reason.empty(),
           "Windows Defender MpOav.dll must not be misclassified as risk");
    expect(classify_module(L"C:\\Windows\\System32\\amsi.dll", game_dir, win_dir, &reason) == ModuleCategory::System &&
           reason.empty(),
           "Windows AMSI amsi.dll must be sys, not risk");
    expect(classify_module(L"C:\\Program Files\\Huorong\\Sysdiag\\bin\\usysdiag64.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty &&
           reason.empty(),
           "Huorong DLL must not be misclassified as risk");
    expect(classify_module(L"C:\\Program Files (x86)\\360\\360Safe\\safemon\\safemon64.dll", game_dir, win_dir, &reason) == ModuleCategory::ThirdParty &&
           reason.empty(),
           "360 safemon DLL must not be misclassified as risk");
}

void test_diff()
{
    std::cout << "  [2] diff_modules (+LOAD / -UNLOAD / steady / rebase)\n";

    ModuleEntry a{ 0x100000, 0x20000, ModuleCategory::System, "", "10.0", "Microsoft", L"C:\\Windows\\System32\\ntdll.dll", "C:\\Windows\\System32\\ntdll.dll" };
    ModuleEntry b{ 0x200000, 0x10000, ModuleCategory::ThirdParty, "", "1.0", "Valve", L"D:\\Steam\\overlay.dll", "D:\\Steam\\overlay.dll" };
    ModuleEntry c{ 0x300000, 0x41000, ModuleCategory::Risk, "cheat-engine-speedhack", "-", "-", L"C:\\CE\\speedhack-x86_64.dll", "C:\\CE\\speedhack-x86_64.dll" };

    // 稳态(含路径大小写与斜杠差异)
    ModuleEntry a_case = a;
    a_case.path = L"c:/windows/system32/NTDLL.DLL";
    {
        const ModuleDiff d = diff_modules({ a, b }, { a_case, b });
        expect(d.loaded.empty() && d.unloaded.empty(), "steady state with casing/slash diff should produce empty diff");
    }

    // +LOAD c, -UNLOAD b
    {
        const ModuleDiff d = diff_modules({ a, b }, { a, c });
        expect(d.loaded.size() == 1 && d.loaded[0].base == c.base, "should report +LOAD c");
        expect(d.unloaded.size() == 1 && d.unloaded[0].base == b.base, "should report -UNLOAD b");
    }

    // 同 DLL 卸载后在新基址重新加载
    ModuleEntry b_rebased = b;
    b_rebased.base = 0x550000;
    {
        const ModuleDiff d = diff_modules({ a, b }, { a, b_rebased });
        expect(d.loaded.size() == 1 && d.loaded[0].base == 0x550000, "rebased reload should report +LOAD");
        expect(d.unloaded.size() == 1 && d.unloaded[0].base == 0x200000, "rebased reload should report -UNLOAD");
    }
}

void test_x64_jump_decode()
{
    std::cout << "  [3] decode_x64_jump_target\n";
    uint64_t target = 0;

    // E9 +0x1234
    {
        const uint64_t pc = 0x00007FFB00001000ULL;
        uint8_t code[16] = { 0xE9, 0x34, 0x12, 0x00, 0x00 };
        expect(decode_x64_jump_target(pc, code, sizeof(code), target) && target == pc + 5 + 0x1234,
               "E9 positive rel32 decode failed");
    }
    // E9 -0x20
    {
        const uint64_t pc = 0x00007FFB00001000ULL;
        const int32_t neg = -0x20;
        uint8_t code[16] = { 0xE9 };
        std::memcpy(code + 1, &neg, sizeof(neg));
        expect(decode_x64_jump_target(pc, code, sizeof(code), target) && target == pc + 5 - 0x20,
               "E9 negative rel32 decode failed");
    }
    // EB -5 (hotpatch short jump)
    {
        const uint64_t pc = 0x00007FFB00001005ULL;
        uint8_t code[16] = { 0xEB, 0xF9 }; // -7 -> pc + 2 - 7 = pc - 5
        expect(decode_x64_jump_target(pc, code, sizeof(code), target) && target == pc - 5,
               "EB rel8 decode failed");
    }
    // FF 25 00 00 00 00 <abs64>
    {
        const uint64_t abs_target = 0x00007FFA80001234ULL;
        uint8_t code[16] = { 0xFF, 0x25, 0x00, 0x00, 0x00, 0x00 };
        std::memcpy(code + 6, &abs_target, sizeof(abs_target));
        expect(decode_x64_jump_target(0x1000, code, sizeof(code), target) && target == abs_target,
               "FF 25 00 00 00 00 <abs64> decode failed");
    }
    // FF 25 <rel32> pointing to readable memory slot
    {
        struct alignas(16) IndirectFixture
        {
            uint8_t code[16];
            uint64_t slot;
        } fx{};
        fx.slot = 0x00007FFA99887766ULL;
        const uint64_t pc = reinterpret_cast<uint64_t>(fx.code);
        const int32_t rel = static_cast<int32_t>(reinterpret_cast<uint64_t>(&fx.slot) - (pc + 6));
        fx.code[0] = 0xFF;
        fx.code[1] = 0x25;
        std::memcpy(fx.code + 2, &rel, sizeof(rel));
        expect(decode_x64_jump_target(pc, fx.code, sizeof(fx.code), target) && target == fx.slot,
               "FF 25 [rip+rel32] decode failed");
    }
    // 48 B8 <abs64> FF E0
    {
        const uint64_t abs_target = 0x00007FFA11223344ULL;
        uint8_t code[16] = { 0x48, 0xB8 };
        std::memcpy(code + 2, &abs_target, sizeof(abs_target));
        code[10] = 0xFF;
        code[11] = 0xE0;
        expect(decode_x64_jump_target(0x1000, code, sizeof(code), target) && target == abs_target,
               "48 B8 <abs64> FF E0 decode failed");
    }
    // 48 B8 <abs64> 50 C3
    {
        const uint64_t abs_target = 0x00007FFA55667788ULL;
        uint8_t code[16] = { 0x48, 0xB8 };
        std::memcpy(code + 2, &abs_target, sizeof(abs_target));
        code[10] = 0x50;
        code[11] = 0xC3;
        expect(decode_x64_jump_target(0x1000, code, sizeof(code), target) && target == abs_target,
               "48 B8 <abs64> 50 C3 decode failed");
    }
    // 49 BB <abs64> 41 FF E3
    {
        const uint64_t abs_target = 0x00007FFAABCDEF01ULL;
        uint8_t code[16] = { 0x49, 0xBB };
        std::memcpy(code + 2, &abs_target, sizeof(abs_target));
        code[10] = 0x41;
        code[11] = 0xFF;
        code[12] = 0xE3;
        expect(decode_x64_jump_target(0x1000, code, sizeof(code), target) && target == abs_target,
               "49 BB <abs64> 41 FF E3 decode failed");
    }
    // 68 <lo32> C7 44 24 04 <hi32> C3
    {
        const uint64_t abs_target = 0x00007FFACAFEBABEULL;
        const uint32_t lo = static_cast<uint32_t>(abs_target & 0xFFFFFFFFULL);
        const uint32_t hi = static_cast<uint32_t>(abs_target >> 32);
        uint8_t code[16] = { 0x68, 0, 0, 0, 0, 0xC7, 0x44, 0x24, 0x04, 0, 0, 0, 0, 0xC3 };
        std::memcpy(code + 1, &lo, sizeof(lo));
        std::memcpy(code + 9, &hi, sizeof(hi));
        expect(decode_x64_jump_target(0x1000, code, sizeof(code), target) && target == abs_target,
               "push/mov/ret decode failed");
    }
    // 正常函数序言不应误识别为跳转
    {
        uint8_t code[16] = { 0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83, 0xEC, 0x20, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90 };
        expect(!decode_x64_jump_target(0x1000, code, sizeof(code), target),
               "normal prologue must not decode as jump");
    }
}

void test_live_tamper_detection()
{
    std::cout << "  [4] live prologue baseline & tamper detection (direct + 2-hop relay + PAGE_NOACCESS)\n";

    void* page = VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    expect(page != nullptr, "VirtualAlloc RWX page failed");
    if (page == nullptr) return;

    auto* base = static_cast<uint8_t*>(page);
    const uint8_t orig[16] = {
        0x48, 0x89, 0x5C, 0x24, 0x08, 0x57, 0x48, 0x83,
        0xEC, 0x20, 0x33, 0xC0, 0x48, 0x8B, 0xD9, 0xC3
    };

    // Case A: 直接 14 字节远跳到 kernel32!GetTickCount
    {
        uint8_t* fn = base;
        std::memcpy(fn, orig, 16);

        TimeHookBaseline bl;
        expect(capture_prologue_baseline("synthetic!ApiA", reinterpret_cast<uint64_t>(fn), bl),
               "capture_prologue_baseline failed on RWX page");
        expect(bl.valid && !bl.tampered, "baseline should be valid and untampered");

        HookTamperEvent ev;
        expect(!check_prologue_tamper(bl, ev), "untampered prologue must not trigger");

        HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
        FARPROC gtc = k32 ? GetProcAddress(k32, "GetTickCount") : nullptr;
        expect(gtc != nullptr, "GetProcAddress(kernel32, GetTickCount) failed");
        const uint64_t dest = reinterpret_cast<uint64_t>(gtc);

        fn[0] = 0xFF;
        fn[1] = 0x25;
        fn[2] = fn[3] = fn[4] = fn[5] = 0x00;
        std::memcpy(fn + 6, &dest, sizeof(dest));

        expect(check_prologue_tamper(bl, ev), "tampered prologue must trigger");
        expect(bl.tampered, "baseline should be marked tampered");
        expect(ev.jump_target == dest, "decoded jump target mismatch");
        expect(lower_ascii(ev.target_module).find("kernel32.dll+0x") == 0,
               "target_module should resolve to kernel32.dll+0x..., got: " + ev.target_module);

        // 去重: 第二次检查不应重复触发
        HookTamperEvent ev2;
        expect(!check_prologue_tamper(bl, ev2), "already-tampered baseline must not alert twice");
    }

    // Case B: E9 跳到匿名页中继桩, 中继桩再远跳到 ntdll!RtlQueryPerformanceCounter
    {
        uint8_t* fn = base + 0x100;
        uint8_t* relay = base + 0x200;
        std::memcpy(fn, orig, 16);

        HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
        FARPROC rtl_qpc = ntdll ? GetProcAddress(ntdll, "RtlQueryPerformanceCounter") : nullptr;
        expect(rtl_qpc != nullptr, "GetProcAddress(ntdll, RtlQueryPerformanceCounter) failed");
        const uint64_t dest = reinterpret_cast<uint64_t>(rtl_qpc);

        relay[0] = 0xFF;
        relay[1] = 0x25;
        relay[2] = relay[3] = relay[4] = relay[5] = 0x00;
        std::memcpy(relay + 6, &dest, sizeof(dest));

        TimeHookBaseline bl;
        expect(capture_prologue_baseline("synthetic!ApiB", reinterpret_cast<uint64_t>(fn), bl),
               "capture_prologue_baseline failed for ApiB");

        const int32_t rel = static_cast<int32_t>(reinterpret_cast<intptr_t>(relay) - (reinterpret_cast<intptr_t>(fn) + 5));
        fn[0] = 0xE9;
        std::memcpy(fn + 1, &rel, sizeof(rel));

        HookTamperEvent ev;
        expect(check_prologue_tamper(bl, ev), "2-hop tampered prologue must trigger");
        expect(ev.jump_target == dest, "2-hop relay should resolve final target address");
        expect(lower_ascii(ev.target_module).find("ntdll.dll+0x") == 0,
               "2-hop relay should resolve to ntdll.dll+0x..., got: " + ev.target_module);
    }

    // Case C: PAGE_NOACCESS 页面不得引发访问违例
    {
        DWORD old_prot = 0;
        if (VirtualProtect(page, 4096, PAGE_NOACCESS, &old_prot))
        {
            TimeHookBaseline bl;
            expect(!capture_prologue_baseline("synthetic!NoAccess", reinterpret_cast<uint64_t>(page), bl),
                   "PAGE_NOACCESS must be rejected cleanly");
            VirtualProtect(page, 4096, old_prot, &old_prot);
        }
    }

    // Case D: PAGE_GUARD 页面必须安全跳过且**不能**破坏/消费对方埋设的 PAGE_GUARD 保护位
    {
        DWORD old_prot = 0;
        if (VirtualProtect(page, 4096, PAGE_EXECUTE_READWRITE | PAGE_GUARD, &old_prot))
        {
            TimeHookBaseline bl;
            expect(!capture_prologue_baseline("synthetic!Guard", reinterpret_cast<uint64_t>(page), bl),
                   "PAGE_GUARD must be rejected cleanly");

            MEMORY_BASIC_INFORMATION mbi{};
            const bool queried = (VirtualQuery(page, &mbi, sizeof(mbi)) == sizeof(mbi));
            expect(queried && (mbi.Protect & PAGE_GUARD) != 0,
                   "PAGE_GUARD bit must remain intact (must not trip guard page)");

            VirtualProtect(page, 4096, old_prot, &old_prot);
        }
    }

    // Case E: PAGE_EXECUTE (仅执行页 / XOM) 必须安全拒绝而不触发崩溃
    {
        DWORD old_prot = 0;
        if (VirtualProtect(page, 4096, PAGE_EXECUTE, &old_prot))
        {
            TimeHookBaseline bl;
            expect(!capture_prologue_baseline("synthetic!ExecOnly", reinterpret_cast<uint64_t>(page), bl),
                   "PAGE_EXECUTE (XOM) must be rejected cleanly");
            VirtualProtect(page, 4096, old_prot, &old_prot);
        }
    }

    VirtualFree(page, 0, MEM_RELEASE);
}

void test_live_snapshot_and_file_format()
{
    std::cout << "  [5] live capture_current_modules + Chinese-path snapshot & Toys regex\n";

    wchar_t exe_buf[1024] = {};
    const DWORD exe_n = GetModuleFileNameW(nullptr, exe_buf, 1024);
    std::wstring exe_path(exe_buf, exe_n);
    const size_t slash = exe_path.find_last_of(L"\\/");
    const std::wstring exe_dir = (slash == std::wstring::npos) ? std::wstring() : exe_path.substr(0, slash);

    wchar_t win_buf[1024] = {};
    const UINT win_n = GetWindowsDirectoryW(win_buf, 1024);
    const std::wstring win_dir(win_buf, win_n);

    const std::vector<ModuleEntry> mods = capture_current_modules(exe_dir, win_dir);
    expect(mods.size() >= 5, "current process should have at least 5 loaded modules");

    bool found_ntdll = false;
    bool found_kernel32 = false;
    bool found_self = false;
    for (const auto& m : mods)
    {
        const std::string lower_path = lower_ascii(m.path_utf8);
        if (lower_path.find("\\ntdll.dll") != std::string::npos)
        {
            found_ntdll = true;
            expect(m.category == ModuleCategory::System, "ntdll.dll must be classified as sys");
            expect(m.base != 0 && m.size > 0, "ntdll.dll must have valid base/size");
            expect(m.version != "-" && !m.version.empty(), "ntdll.dll should have FileVersion");
            expect(lower_ascii(m.company).find("microsoft") != std::string::npos,
                   "ntdll.dll company should contain Microsoft, got: " + m.company);
        }
        if (lower_path.find("\\kernel32.dll") != std::string::npos)
        {
            found_kernel32 = true;
            expect(m.category == ModuleCategory::System, "kernel32.dll must be classified as sys");
        }
        if (lower_path.find("test_module_monitor.exe") != std::string::npos)
        {
            found_self = true;
            expect(m.category == ModuleCategory::Game, "self exe in game_dir must be classified as game");
        }
    }
    expect(found_ntdll, "ntdll.dll missing from snapshot");
    expect(found_kernel32, "kernel32.dll missing from snapshot");
    expect(found_self, "self exe missing from snapshot");

    // 写盘到中文目录并验证文件名符合 Toys SessionLogRegex
    wchar_t tmp[MAX_PATH] = {};
    GetTempPathW(MAX_PATH, tmp);
    const std::wstring dir = std::wstring(tmp) + L"cesium模块监控测试";
    CreateDirectoryW(dir.c_str(), nullptr);
    SetEnvironmentVariableW(L"CESIUM_LOG_DIR", dir.c_str());

    const std::wstring mod_path = cesium::log::modules_log_path(dir);
    const std::string sid = to_utf8_local(cesium::log::session_id());

    const size_t pos = mod_path.find_last_of(L"\\/");
    const std::string filename = to_utf8_local(pos == std::wstring::npos ? mod_path : mod_path.substr(pos + 1));

    // 与 replaytool/src/AstralParty.Toys/Services/Modding/ModLogExportService.cs 的 SessionLogRegex 完全一致
    const std::regex toys_regex(R"(^[A-Za-z0-9_.-]+?-(\d{8})-(\d{6})-(\d+)(?:-[A-Za-z0-9_]+)?\.(?:log|txt)$)");
    expect(std::regex_match(filename, toys_regex),
           "modules filename must match Toys SessionLogRegex, got: " + filename);

    expect(write_snapshot_file(mod_path, sid, GetCurrentProcessId(), mods, "2026-12-25 19:30:01.520"),
           "write_snapshot_file failed on Chinese directory");

    // 追加 +LOAD / !TAMPER / -UNLOAD 事件
    ModuleEntry fake_risk;
    fake_risk.base = 0x00007FFA80000000ULL;
    fake_risk.size = 0x00041000U;
    fake_risk.category = ModuleCategory::Risk;
    fake_risk.risk_reason = "cheat-engine-speedhack";
    fake_risk.version = "-";
    fake_risk.company = "-";
    fake_risk.path = L"C:\\Program Files\\Cheat Engine 7.5\\speedhack-x86_64.dll";
    fake_risk.path_utf8 = "C:\\Program Files\\Cheat Engine 7.5\\speedhack-x86_64.dll";

    HookTamperEvent fake_tamper;
    fake_tamper.api_name = "ntdll!RtlQueryPerformanceCounter";
    fake_tamper.address = 0x00007FFB04DDB230ULL;
    fake_tamper.old_bytes[0] = 0x48;
    fake_tamper.new_bytes[0] = 0xE9;
    fake_tamper.target_module = "speedhack-x86_64.dll+0x1234";
    fake_tamper.detected_at = "2026-12-25 19:35:12.409";

    std::string events;
    events += format_load_event_line("2026-12-25 19:35:12.408", fake_risk);
    events += format_tamper_event_line(fake_tamper);
    events += format_unload_event_line("2026-12-25 19:41:02.115", fake_risk);
    expect(append_events_file(mod_path, events), "append_events_file failed");

    // 验证 Toys 运行期共享读打开不会被锁
    HANDLE reader = CreateFileW(mod_path.c_str(), GENERIC_READ,
                                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    expect(reader != INVALID_HANDLE_VALUE, "shared read open of modules file failed");
    if (reader != INVALID_HANDLE_VALUE) CloseHandle(reader);

    const std::string text = read_utf8_file(mod_path);
    expect(text.find("# CesiumLoader module snapshot | session=" + sid) != std::string::npos,
           "missing snapshot header");
    expect(text.find("[SNAPSHOT]\r\ncategory\tbase\tsize\tversion\tcompany\tpath\r\n") != std::string::npos,
           "missing TSV column header");
    expect(lower_ascii(text).find("ntdll.dll") != std::string::npos,
           "snapshot text missing ntdll.dll");
    expect(text.find("[EVENTS]\r\n") != std::string::npos, "missing [EVENTS] section");
    expect(text.find("+LOAD\trisk\t0x00007FFA80000000\t0x00041000\t-\t-\tC:\\Program Files\\Cheat Engine 7.5\\speedhack-x86_64.dll\treason=cheat-engine-speedhack") != std::string::npos,
           "missing +LOAD event row");
    expect(text.find("!TAMPER\tntdll!RtlQueryPerformanceCounter\t0x00007FFB04DDB230\told=") != std::string::npos &&
           text.find("\ttarget=speedhack-x86_64.dll+0x1234") != std::string::npos,
           "missing !TAMPER event row");
    expect(text.find("-UNLOAD\trisk\t0x00007FFA80000000\t0x00041000\t-\t-\tC:\\Program Files\\Cheat Engine 7.5\\speedhack-x86_64.dll") != std::string::npos,
           "missing -UNLOAD event row");

    DeleteFileW(mod_path.c_str());
    RemoveDirectoryW(dir.c_str());
}

} // namespace

int main()
{
    std::cout << "== module_monitor 原生单元测试 ==\n";
    test_classification();
    test_diff();
    test_x64_jump_decode();
    test_live_tamper_detection();
    test_live_snapshot_and_file_format();

    std::cout << "  失败: " << g_fail << "\n";
    if (g_fail == 0) std::cout << "== 全部通过 ==\n";
    return g_fail == 0 ? 0 : 1;
}
