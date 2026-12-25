// loader.cpp - 引导线程 (Doorstop 式薄引导)
//
// 本文件属于加载器核心(CesiumLoader.dll)。引导线程由代理层 version.dll 经
// CesiumLoaderStart() 启动(见 platform\exports.cpp 与 loader\shared\cesium_core_abi.h),
// 不在 DllMain 里创建 —— DllMain 可能在 loader lock 下被调用。
//
// 原生层只负责:
//   1. 读取 doorstop_config.json(enabled 开关 / 超时 / 控制台)
//   2. 等待 GameAssembly.dll 加载(超时)
//   3. 解析 il2cpp_* 导出函数                                   -> runtime/il2cpp_boot.cpp
//   4. 等待 il2cpp domain 就绪 + thread_attach                  -> 本文件(调用 il2cpp_boot)
//   5. 等待 HybridCLR 热更(AstralParty.Runtime 出现)            -> runtime/il2cpp_boot.cpp
//   6. 设置环境变量 CESIUM_* 目录 + 本次启动的日志文件路径(每次启动一套)
//   7. 通过 Assembly.Load(byte[]) 加载托管引导程序 (CesiumLoader.Bootstrap.dll)
//      并调用其入口 —— SDK 加载 / mod 枚举 / 入口调用 全部在托管层完成(本文件编排,
//      Assembly.Load/入口调用本身在 runtime/il2cpp_boot.cpp)
//   8. 启动 activity-mod-<会话>.log -> 控制台 转发线程          -> runtime/activity_forward.cpp
//
// 这样 native 保持薄引导, mod 编排逻辑在 C# 里(可脱离游戏单元测试)。
// 内部接口(IL2CPP 函数表 / 转发线程)见 runtime/loader_internal.h; 对外仍是 platform/loader.h。

#include "platform/loader.h"

#include "config/config.h"
#include "fsredir/fsredir.h"
#include "profile/profile.h"
#include "speed/speedhack.h"
#include "speed/speedctl.h"
#include "window/windowctl.h"
#include "window/windowtitle.h"
#include "audio/audioctl.h"
#include "assets/assethooks.h"
#include "mods/modmeta.h"
#include "logging/logging.h"
#include "runtime/crashdump.h"
#include "runtime/flight_recorder.h"
#include "runtime/module_monitor.h"
#include "runtime/shutdown_guard.h"
#include "runtime/watchdog.h"
#include "runtime/loader_internal.h"
#include "runtime/state.h"
#include "shell/shell.h"
#include "shell/shell_ipc.h"
#include "steam/steamhack.h"
#include "taptap/taptaphack.h"
#include "update/update.h"

#include <tlhelp32.h>
#include <vector>
#include <filesystem>
#include <fstream>
#include <cstring>
#include <cstdio>
#include <cwchar>
#include <exception>
#include <string>
#include <system_error>
#include <map>

namespace fs = std::filesystem;

namespace boot = cesium::runtime::boot;
namespace forward = cesium::runtime::forward;

// 原生音频服务未启动时清理遗留的状态文件(编译期常量或配置把通道关掉了):
// 上一轮运行可能留下 port.txt / state.txt(写着 available=1 + 旧端口), 托管侧
// (NativeAudioBackend)会据此误判"服务还在跑", 把音效请求静默丢弃 —— 启动时一并清掉。
static void purge_audio_state_files()
{
    std::vector<std::wstring> dirs{ audioctl_dir() };
    wchar_t buf[MAX_PATH] = {};
    DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, MAX_PATH);
    if (n > 0 && n < MAX_PATH)
        dirs.push_back(std::wstring(buf) + L"\\AstralParty_ModLoader\\audio");

    for (const auto& d : dirs)
    {
        for (const wchar_t* name : { L"port.txt", L"state.txt" })
        {
            std::error_code ec;
            fs::remove(fs::path(d) / name, ec);   // 不存在/被占用都忽略
        }
    }
}

// 宽字符 → UTF-8
static std::string utf8_from_wide(const wchar_t* w)
{
    if (!w) return "";
    int len = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
    if (len <= 1) return "";
    std::string s(len - 1, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w, -1, s.data(), len, nullptr, nullptr);
    return s;
}

// UTF-8 → 宽字符(配置里的字符串字段写进环境变量用)
static std::wstring wide_from_utf8(const std::string& s)
{
    if (s.empty()) return std::wstring();
    const int len = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), nullptr, 0);
    if (len <= 0) return std::wstring();
    std::wstring w((size_t)len, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), w.data(), len);
    return w;
}

// 耗时的展示文本: "12 ms" / "0.9s"(ms 级给整数, 秒级给一位小数)
static std::string fmt_ms(ULONGLONG ms)
{
    char buf[32] = {};
    std::snprintf(buf, sizeof buf, "%llu ms", static_cast<unsigned long long>(ms));
    return buf;
}

static std::string fmt_seconds(ULONGLONG ms)
{
    char buf[32] = {};
    std::snprintf(buf, sizeof buf, "%.1fs", static_cast<double>(ms) / 1000.0);
    return buf;
}

// ---------- 展示辅助: 路径 / 版本 ----------

static std::wstring parent_dir(const std::wstring& path)
{
    const size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? std::wstring() : path.substr(0, pos);
}

static std::wstring file_name_of(const std::wstring& path)
{
    const size_t pos = path.find_last_of(L"\\/");
    return pos == std::wstring::npos ? path : path.substr(pos + 1);
}

// ---------- 引导线程 ----------

// 故障体验: 把 mod 加载/入口失败写入本次启动的 logs\mod-errors-<会话>.log(与 SDK ReportCrash 同一文件)。
// 即使 mod 自身崩溃抛异常, 这里也能记录"哪个 mod 失败 + 原因", 方便定位。
// 具体写盘由 spdlog 负责(见 logging.cpp): 行格式 [时间] [mod] 原因 + 分隔线保持不变。
static void write_mod_error(const std::wstring& logs_dir, const std::string& mod_name, const std::string& reason)
{
    cesium::log::mod_error(logs_dir, mod_name, reason);
}

static void set_env_w(const wchar_t* name, const std::wstring& value)
{
    SetEnvironmentVariableW(name, value.c_str());
}

// 共享 AssetBundles 缓存护盾紧急关闭口: CESIUM_BUNDLE_SHIELD=0|false|off|no 时关闭, 默认开启。
static bool bundle_shield_env_enabled()
{
    wchar_t buf[32] = {};
    const DWORD n = GetEnvironmentVariableW(L"CESIUM_BUNDLE_SHIELD", buf, 32);
    if (n == 0 || n >= 32) return true;
    std::wstring v(buf, n);
    while (!v.empty() && (v.front() == L' ' || v.front() == L'\t')) v.erase(v.begin());
    while (!v.empty() && (v.back() == L' ' || v.back() == L'\t' || v.back() == L'\r' || v.back() == L'\n')) v.pop_back();
    if (_wcsicmp(v.c_str(), L"0") == 0 || _wcsicmp(v.c_str(), L"false") == 0 ||
        _wcsicmp(v.c_str(), L"off") == 0 || _wcsicmp(v.c_str(), L"no") == 0)
        return false;
    return true;
}

// 启动环境: 游戏 / 引擎 / 进程。放在 mod 报告之前, 只打印一次。
//   - 游戏版本 = Unity 的 Application.version(bundleVersion), 取不到就省略;
//   - 引擎版本 = UnityPlayer.dll 的版本资源(不依赖 il2cpp, 兜底信息);
//   - 进程号 = 用来和 Windows 任务管理器/崩溃转储对上号。
// 这里任何一项取不到都只少一个字段, 不影响引导。
static void log_environment(Il2CppDomain* domain)
{
    std::wstring unity = file_version(parent_dir(loader_root()) + L"\\UnityPlayer.dll");
    const size_t cut = unity.find(L" (");   // "2022.3.62f3 (96770f904ca7)" → 只留版本号
    if (cut != std::wstring::npos) unity = unity.substr(0, cut);

    const std::string app_version = boot::application_version(domain);

    wchar_t exe[MAX_PATH] = {};
    GetModuleFileNameW(nullptr, exe, MAX_PATH);
    const std::string exe_name = utf8_from_wide(file_name_of(exe).c_str());

    // shell 的 status/env 要复用这两个版本号与 exe 路径, 存进运行期快照。
    cesium::runtime::set_versions(app_version, utf8_from_wide(unity.c_str()));
    cesium::runtime::set_exe_path(exe);

    std::string line = "[loader] ";
    if (!app_version.empty()) line += exe_name + " " + app_version + " · ";
    line += "engine Unity " + (unity.empty() ? std::string("unknown") : utf8_from_wide(unity.c_str()));
    line += " · pid " + std::to_string(GetCurrentProcessId()) + " (x64)";

    console_set_color(LOG_MAGENTA);
    log_line(line);
    console_set_color(LOG_DEFAULT);
}

// 4.0.0 起 mod 配置只有一处: mods\<ModId>\config.json。旧版集中目录 <loader>\configs 里的
// 玩家改动不会再被任何 mod 读取, 留着只会让人以为改了会生效 —— 启动时整目录改名 configs.bak
// (保留内容便于找回, 绝不删除用户数据)。
static void retire_legacy_configs_dir()
{
    const std::wstring legacy = loader_root() + L"\\configs";
    const std::wstring retired = loader_root() + L"\\configs.bak";

    if (GetFileAttributesW(legacy.c_str()) == INVALID_FILE_ATTRIBUTES) return;

    if (GetFileAttributesW(retired.c_str()) != INVALID_FILE_ATTRIBUTES)
    {
        log_line("[loader] 废弃的 configs 目录仍在(已有 configs.bak, 不改名也不删除); "
                 "配置现在只在 mods\\<ModId>\\config.json");
        return;
    }

    if (MoveFileExW(legacy.c_str(), retired.c_str(), 0))
    {
        log_line("[loader] 旧配置目录已退休: configs -> configs.bak "
                 "(4.0.0 起配置在 mods\\<ModId>\\config.json)");
        return;
    }

    log_line("[loader] 旧配置目录 configs 改名 configs.bak 失败 (error " +
             std::to_string(GetLastError()) + "); 它不会被读取, 可手动删除");
}

// 可选阶段异常隔离: 任何独立绕过/插件阶段抛出 C++ 异常都不应阻断后续引导或带崩游戏进程。
template <typename Fn>
static void run_optional_stage(const char* stage_name, Fn&& fn)
{
    try
    {
        fn();
    }
    catch (const std::exception& ex)
    {
        console_set_color(LOG_RED);
        log_line(std::string("[loader] optional stage '") + stage_name +
                 "' threw C++ exception: " + ex.what() + " (continuing boot)");
        console_set_color(LOG_DEFAULT);
    }
    catch (...)
    {
        console_set_color(LOG_RED);
        log_line(std::string("[loader] optional stage '") + stage_name +
                 "' threw unknown C++ exception (continuing boot)");
        console_set_color(LOG_DEFAULT);
    }
}

static DWORD boot_thread_impl()
{
    // 若由 DllMain(DLL_PROCESS_ATTACH) 启动, 先等 loader lock 释放:
    // 进程初始化期间所有 DLL 的 DllMain 通常在几百 ms 内完成, 睡 1500ms 足够避开。
    // 若由首次转发调用触发(进程早已初始化), 这一觉无副作用。
    Sleep(1500);

    ULONGLONG started = GetTickCount64();

    // 1. 读取 Doorstop 式配置(缺失/损坏时全默认)
    LoaderConfig cfg = load_config(config_path());
    // 尽早绑定 profile 名称, 让随后安装的 crashdump 与日志会话使用一致的带 profile 后缀文件名。
    cesium::log::set_profile_name(cfg.profile);

    // 2. 控制台在引导线程(非 loader lock)里初始化,避免在 DllMain 环境分配窗口
    if (cfg.consoleEnabled)
    {
        console_init(cfg.consoleTopmost);
    }
    else
    {
        cesium::log::write("[lifecycle] console disabled (consoleEnabled=false)");
    }
    log_line("[loader] CesiumLoader.dll Doorstop boot thread started (enabled=" + std::string(cfg.enabled ? "true" : "false") + ")");
    cesium::flight::record(cesium::flight::Category::Boot, cesium::flight::Level::Info,
                           "boot_start", cfg.enabled ? "enabled=true" : "enabled=false");

    // 3. 总开关: disabled 时静默退出, 游戏原样运行
    if (!cfg.enabled)
    {
        log_line("[loader] doorstop_config.json enabled=false, skipping boot");
        return 0;
    }

    // 3.0 退休旧配置目录(见函数注释): 必须在任何 mod 加载之前完成。
    retire_legacy_configs_dir();

    // 3.1 崩溃转储(见 runtime/crashdump.h): 越早装越好 —— 后面解析 il2cpp、装 hook、
    //     走 Steam 绕过都可能崩, 而那些崩溃在游戏侧只留一行 Player.log。
    //     失败只记日志, 不影响启动。**始终初始化转储设施**: 即使 fatal 转储关掉,
    //     看门狗的 hang dump 与 Debug Shell 的 `dump` 命令也要能按需写。
    cesium::crashdump::install(cfg, cfg.crashDumpEnabled, cfg.crashDumpFullMemory);

    // 3.1b 原生看门狗(见 runtime/watchdog.h): 主线程停滞 N 秒自动写 hang dump。
    //      卡死不产生异常, 崩溃处理器抓不到 —— 这条路径专门用来拿"游戏无响应"的现场。
    //      当前版本强制开启, 不再受配置开关关闭。
    cesium::watchdog::start(cfg.nativeWatchdogTimeoutSec);

    // 3.2 调试闸门: 等调试器附加后再开跑(默认关, 见 config.h 的 debugWaitForDebugger)。
    //     Steam 启动的游戏不能由 VS 直接 F5, 而引导线程从 DllMain 之后 1.5s 就开跑,
    //     手动附加常常赶不上最早的几步。打开本开关后这里停住等 IsDebuggerPresent,
    //     检测到就主动 __debugbreak() —— 于是可以先下好断点, 再继续执行。
    if (cfg.debugWaitForDebugger)
    {
        const ULONGLONG t0 = GetTickCount64();
        const ULONGLONG limit_ms = (ULONGLONG)cfg.debugWaitTimeoutSec * 1000ULL;
        ULONGLONG next_heartbeat = 0;

        console_set_color(LOG_MAGENTA);
        log_line("[debug] debugWaitForDebugger=true: waiting up to " +
                 std::to_string(cfg.debugWaitTimeoutSec) +
                 "s for a debugger (Attach to Process -> AstralParty_CN.exe -> code type Native)");
        console_set_color(LOG_DEFAULT);

        for (;;)
        {
            if (IsDebuggerPresent())
            {
                console_set_color(LOG_GREEN);
                log_line("[debug] debugger attached, breaking now (set breakpoints, then continue)");
                console_set_color(LOG_DEFAULT);
                // 只在确认有调试器时才会走到这里, 不会把没有调试器的游戏打断。
                __debugbreak();
                break;
            }
            const ULONGLONG waited = GetTickCount64() - t0;
            if (waited >= limit_ms)
            {
                console_set_color(LOG_YELLOW);
                log_line("[debug] no debugger after " + std::to_string(cfg.debugWaitTimeoutSec) +
                         "s, continuing boot (turn debugWaitForDebugger off when done)");
                console_set_color(LOG_DEFAULT);
                break;
            }
            if (waited >= next_heartbeat)
            {
                log_line("[debug] waiting for debugger... " + std::to_string(waited / 1000) + "s");
                next_heartbeat = waited + 5000;
            }
            Sleep(100);
        }
    }

    // 运行期状态快照: shell 运行在另一个线程, 从这里读配置/版本/mod 列表。
    cesium::runtime::mark_started();
    cesium::runtime::set_config(cfg);
    cesium::runtime::set_forward_enabled(cfg.forwardActivityLog);

    // 3.4 多 profile 与共享 AssetBundles 缓存护盾(见 profile/profile.h 与 fsredir/fsredir.h):
    //     - 若配置了非默认 profile: 把游戏读写账号/存档/回放的目录重定向到 profile 目录;
    //     - 无论是否启用非默认 profile(默认档与多开档混跑时默认档也会独占写 __info), 均默认
    //       启用 AssetBundles 缓存护盾(可通过 CESIUM_BUNDLE_SHIELD=0 紧急关闭)。
    //     时机: 必须早于游戏自身的文件访问 —— 实测那批访问都在 il2cpp 就绪之后(>= 5s),
    //     这里刚过 loader lock 的 1.5s, 只有进程启动瞬间的 Player.log 会漏。
    //     失败只记日志: 不应该挡住玩家进游戏。
    run_optional_stage("profile", [&] {
        cesium::profile::ProfilePaths paths;
        const bool profile_ok = cesium::profile::prepare(cfg.profile, paths);
        const bool profile_active = profile_ok && paths.active;

        cesium::fsredir::InstallOptions opts;
        if (profile_active)
        {
            opts.profile_src = paths.source_dir;
            opts.profile_dst = paths.target_dir;
        }
        opts.bundle_shield_enabled = bundle_shield_env_enabled();
        cesium::profile::find_data_dir(opts.data_dir);

        if (profile_active || opts.bundle_shield_enabled)
        {
            if (cesium::fsredir::install(opts))
            {
                if (profile_active)
                    cesium::profile::start_seed(paths);   // 首次建 profile 时后台硬链接下载缓存
            }
            else if (profile_active)
            {
                log_line("[profile] file redirection failed to install; the game will use its own folder");
            }
        }
        else
        {
            log_line("[fsredir] bundle cache shield disabled via CESIUM_BUNDLE_SHIELD and no profile active; skipping file hooks");
        }

        if (profile_active)
        {
            // 3.3.0 窗口标题带上 profile 名(见 window/windowtitle.h): 同时开多个实例时,
            //       任务栏 / Alt+Tab 里的标题能直接看出是哪个 profile。
            //       等窗口出现后由后台线程追加, 不阻塞引导; 失败只记日志。
            if (cfg.profileWindowTitle)
                cesium::windowing::windowtitle_start(file_name_of(paths.name));
            else
                log_line("[profile] profileWindowTitle=false, game window title left unchanged");
        }
    });

    // 3.5 变速引擎: 在 loader lock 释放后安装 hook(不在 DllMain 里做, 避免
    // ERROR_DLL_INIT_FAILED / 内存竞态)。游戏进程已初始化, hook 生效后
    // 游戏感知的时间从此刻开始缩放。
    speedhack_init();

    // 3.5b 原生模块监控与时间钩子篡改检测(见 runtime/module_monitor.h):
    //      紧跟 speedhack_init() 同步记录 7 个时间 API 入口 16 字节基线,
    //      再由独立后台线程写出全量启动快照 modules-<sid>.txt 并每 5 秒增量 diff。
    cesium::module_monitor::start();

    // 3.6 基础倍率: 若配置了非 1.0 倍率, 立即应用并一直保持
    // (游戏启动即变速, 无需等 mod 初始化)。
    if (cfg.speedhackBaseSpeed > 0.0 && cfg.speedhackBaseSpeed != 1.0)
    {
        if (speedctl_set_speed(cfg.speedhackBaseSpeed))
            log_line("[loader] base speed " + speed_text(cfg.speedhackBaseSpeed) + " (kept for the whole session)");
        else
            log_line("[loader] failed to apply base speed: " + speed_text(cfg.speedhackBaseSpeed));
    }

    // 3.7 变速控制 UDP 通道(见 speedctl.h)，每进程独立回环端口。
    //     放在这里(=引擎就绪后立刻)而不是等 GameAssembly: 通道越早就绪越好, 且与加载流程解耦。
    //     必须在加载 mod 之前发布端口；清除可能从父进程继承的旧端口。
    SetEnvironmentVariableW(L"CESIUM_SPEED_PORT", nullptr);
    if (cfg.speedControlEnabled)
        speedctl_start(speedctl_dir(), cfg.speedhackBaseSpeed);
    else
        log_line("[loader] speedControlEnabled=false, skipping speed control UDP channel");

    // 3.7.1 窗口置前控制通道(见 windowctl.h): 同样因为热更程序集无法 P/Invoke,
    //       mod 通过本进程本地 UDP(127.0.0.1 动态端口)发请求, 由原生侧调用 SetForegroundWindow。
    //       每进程一个端口, 多开隔离。端口通过 CESIUM_FOCUS_PORT 告诉托管代码,
    //       由 windowctl_start 内部 bind 后写入, 这里不用再设置。
    if (cfg.windowControlEnabled)
        windowctl_start(windowctl_dir());
    else
        log_line("[loader] windowControlEnabled=false, skipping foreground control UDP channel");
    // 3.7.1b 原生音频通道(见 audioctl.h): 编译期总开关 kEnableAudioControl 与配置键
    //        audioControlEnabled 同时为真才启动; 常量留给"整包彻底关掉该通道"的场景。
    const bool audio_service_enabled = kEnableAudioControl && cfg.audioControlEnabled;
    if (kEnableAudioControl)
    {
        if (cfg.audioControlEnabled)
        {
            audioctl_start(audioctl_dir());
        }
        else
        {
            log_line("[loader] audioControlEnabled=false, skipping native audio service");
            purge_audio_state_files();
        }
    }
    else
    {
        log_line("[loader] native audio service disabled in code (kEnableAudioControl=false), "
                 "custom sound replacement unavailable");
        purge_audio_state_files();
    }

    // 3.7.2 CesiumLoader Debug Shell: 控制台交互输入 + 本地 Named Pipe IPC。
    //       IPC 管道只要 debugShell=true 就会启动(即使 consoleEnabled=false),
    //       方便 apcsm shell / MCP Server 非交互式查状态与改配置。
    if (cfg.debugShell)
    {
        if (cesium::shell::shell_ipc_start())
        {
            log_line("[shell] Named Pipe IPC ready: \\\\.\\pipe\\cesium-shell-" + std::to_string(GetCurrentProcessId()));
        }
        else
        {
            log_line("[shell] Named Pipe IPC failed to start");
        }
    }

    if (cfg.consoleEnabled && cfg.debugShell)
    {
        if (cesium::shell::shell_start())
        {
            console_set_color(LOG_CYAN);
            log_line("[shell] CesiumLoader Debug Shell ready (type 'help')");
            console_set_color(LOG_DEFAULT);
        }
        else
        {
            log_line("[shell] failed to start, running in log-only mode");
        }
    }
    else if (cfg.consoleEnabled)
    {
        log_line("[shell] debugShell=false, console input disabled");
    }

    // 3.7.3 活动日志转发线程: 常驻, 是否真正转发由 forwardActivityLog 开关控制,
    //       这样 shell 里可以随时开关(线程本身不重启)。
    forward::start_activity_forward_thread();

    // 4. 等待 GameAssembly.dll
    HMODULE ga = boot::wait_game_assembly(cfg.gameAssemblyTimeoutSec);
    if (!ga) { log_line("[loader] GameAssembly.dll timed out"); return 0; }
    log_line("[loader] GameAssembly.dll loaded");

    if (!boot::resolve_il2cpp(ga)) { log_line("[loader] failed to resolve il2cpp exports"); return 0; }

    // 4.1 挂钩 il2cpp_shutdown 退出超时守护: 防止任意第三方模组的阻塞托管线程
    //     在 Unity 退出时把主线程永久卡死在 il2cpp_shutdown() 内。
    cesium::shutdown_guard::install(ga);

    // 4.2 安全等待 IL2CPP 初始化完成并取 root domain:
    //     绝不能在 il2cpp_init() 完成前直接轮询 il2cpp_domain_get() ——
    //     当 S_domain 为空时 il2cpp_domain_get() 会主动尝试用尚未赋值的
    //     il2cpp_defaults.appdomain_class 构造 AppDomain, 在慢盘/冷启动时直接 0xC0000005。
    Il2CppDomain* domain = boot::wait_il2cpp_domain(ga, cfg.domainTimeoutSec);
    if (!domain) { log_line("[loader] il2cpp domain timed out"); return 0; }
    Il2CppThread* attached_thread = boot::thread_attach(domain);
    struct ThreadDetachGuard
    {
        Il2CppThread* thread;
        ~ThreadDetachGuard() { boot::thread_detach(thread); }
    } detach_guard{ attached_thread };
    log_line("[loader] il2cpp runtime ready, waiting for HybridCLR hot update...");

    // 3.8 Steam 绕过(见 steamhack.h)。插入点很关键: 必须在 thread_attach 之后
    //     (IL2CPP 就绪、已挂到运行时上)、wait_hybridclr 之前(此时枚举到的就是 AOT 镜像,
    //     且 AOT 的 SteamManager.Awake() 要到进程启动约 7s 后才执行, 窗口充裕)。
    //     阶段1 = 自杀门(受 steamBypassEnabled / steamBypassRestartCheck 控制),
    //     阶段2 = 大厅匹配(受 steamBypassMatchmaking 控制, 修"创建/加入房间点了没反应"),
    //     阶段3 = Nullable<Lobby>.get_HasValue 恒 false(受 steamBypassLobbyHasValue 控制)。
    //             **实测作废**: HybridCLR 解释器把 Nullable.HasValue 当内建指令内联, 这个 hook
    //             从未被命中(实机日志里没有"首次被拦截"那行)。hook 保留但无害, 它不是解法。
    //     方案C = Task<T>..ctor(T) 按**原生 ABI 直调** methodPointer, 绕过 il2cpp_runtime_invoke
    //             对 Nullable<Lobby> 的错误编组(受 steamBypassTaskCtorMode 控制, 默认 "auto")。
    //     方案B = Steamworks.Data.Lobby.SetPublic/SetJoinable 挂 no-op、Id 是属性则 get_Id 恒返回 0
    //             (受 steamBypassLobbyMethods 控制, **默认 false**) —— 备用安全网。
    //             注意: 该开关**默认必须是 false** —— 实机证明 true 会让游戏启动早期崩溃
    //             (0xC0000005 / GameAssembly.dll), 详见 config.h 里同名字段的注释。
    //     阶段5 = Steamworks.Data.LobbyQuery.RequestAsync() 恒返回"结果为空 Lobby[] 的已完成 Task"
    //             (受 steamBypassLobbyQuery 控制, **默认 true**)。实机实测: 退房/解散/被踢时 6 条 NRE
    //             抛在 `await ((LobbyQuery)(ref lobbyList)).RequestAsync()` 上(不是 LobbyList 取值本身),
    //             让 RoomLogic.cs:398/401 与 :567-573 全部被跳过 —— 本地房间状态不清、被踢提示不弹、
    //             不返回房间列表页。返回长度 0 的数组后 `array.Length > 0` 为 false, 这几段正常执行。
    //             它是**独立**的一层: 不依赖阶段2 的动态返回值工厂, 只受自己那一个开关控制。
    //     **失败只记日志, 绝不阻止游戏启动** —— 绕过没装上时游戏行为与原版一致。
    if (cfg.steamBypassEnabled || cfg.steamBypassMatchmaking || cfg.steamBypassLobbyQuery)
    {
        run_optional_stage("steamhack", [&] {
            steamhack_install(boot::safe_il2cpp(), cfg.steamBypassEnabled,
                              cfg.steamBypassRestartCheck, cfg.steamBypassMatchmaking,
                              cfg.steamBypassLobbyHasValue,
                              cfg.steamBypassTaskCtorMode, cfg.steamBypassLobbyMethods,
                              cfg.steamBypassLobbyQuery);
        });
    }
    else
    {
        log_line("[steamhack] all bypass switches off, skipping Steam bypass (vanilla behavior)");
    }

    // 3.9 TapTap 版绕过(见 taptaphack.h)。与 Steam 版平行插入同一时机点:
    //     tapTapBypassEnabled = 拦截 TapClientStandalone / TapCoreStandalone 的
    //                           IsLaunchedFromTapTapPC 并返回已完成的 Task<bool>(true);
    //     tapTapBypassRestartCheck = taptap_api.dll 的 TapSDK_RestartAppIfNecessary 恒返回 0;
    //     tapTapBypassLogin = 登录链 stub(预留开关, 目前只记日志)。
    //     **失败只记日志, 绝不阻止游戏启动**。
    if (cfg.tapTapBypassEnabled || cfg.tapTapBypassRestartCheck || cfg.tapTapBypassLogin)
    {
        run_optional_stage("taptaphack", [&] {
            taptaphack_install(boot::safe_il2cpp(), cfg.tapTapBypassEnabled,
                               cfg.tapTapBypassRestartCheck, cfg.tapTapBypassLogin);
        });
    }
    else
    {
        log_line("[taptaphack] all TapTap bypass switches off, skipping TapTap bypass");
    }

    if (!boot::wait_hybridclr(domain, cfg.hybridclrTimeoutSec)) { log_line("[loader] AstralParty.Runtime timed out"); return 0; }
    log_line("[loader] HybridCLR hot update ready");
    log_environment(domain);
    // 游戏/Unity 版本到手了: 刷新崩溃说明里的环境信息(见 runtime/crashdump.h)。
    cesium::crashdump::refresh_environment();

    // 5. 设置环境变量, 供 SDK 与 mod 读取
    std::wstring mods = mods_dir();
    std::wstring logs = logs_dir();
    std::wstring sdk = sdk_dir();
    std::wstring speed = speedctl_dir();
    std::wstring window = windowctl_dir();
    set_env_w(L"CESIUM_MODS_DIR", mods);
    set_env_w(L"CESIUM_LOG_DIR", logs);
    set_env_w(L"CESIUM_SDK_DIR", sdk);
    set_env_w(L"CESIUM_SPEED_DIR", speed);
    set_env_w(L"CESIUM_WINDOW_DIR", window);
    set_env_w(L"CESIUM_AUDIO_DIR", audioctl_dir());
    // 原生音频服务的真实状态(0 = 本次没有启动): 托管侧据此直接判定后端不可用,
    // 不去读残留的 port.txt / state.txt 猜"服务可能在跑"。
    set_env_w(L"CESIUM_AUDIO_ENABLED", audio_service_enabled ? L"1" : L"0");
    set_env_w(L"CESIUM_LOADER_DIR", loader_root());
    set_env_w(L"CESIUM_GAME_DIR", parent_dir(loader_root()));

    // 更新检查(见 update/update.h): 在后台线程拉一次版本清单, 结果写 <loader>\update\state.json
    // 并在控制台打一行 [update]。这里必须早于下面 SDK/mod 加载 ——
    //   - mod(UpdateNoticeMod)在初始化时就要能读到状态文件与 CESIUM_UPDATE_PORT;
    //   - 检查本身是 detached 线程, 不会拖慢引导。
    {
        const std::wstring update_watch_dir = cesium::update::update_dir(loader_root());
        set_env_w(L"CESIUM_UPDATE_DIR", update_watch_dir);
        log_line(L"[loader] update dir " + short_path(update_watch_dir));
    }
    cesium::update::start(loader_root(), cfg);

    // mod/SDK 日志级别: SdkLog 只读环境变量 CESIUM_LOG_LEVEL, 而 Steam 启动的游戏继承的是
    // Steam 进程的环境 —— 临时 setx 要连 Steam 一起重启才生效。所以把配置里的 logLevel
    // 在这里注入。**必须早于下面的 SDK/mod 加载**: SdkLog 在类首次被触碰时就定下最低级别。
    if (_stricmp(cfg.logLevel.c_str(), "inherit") != 0)
    {
        set_env_w(L"CESIUM_LOG_LEVEL", wide_from_utf8(cfg.logLevel));
        log_line("[loader] CESIUM_LOG_LEVEL=" + cfg.logLevel + " (from doorstop_config.json logLevel)");
    }

    // 本次启动的日志文件(**每次启动一套, 不共用**)。
    // 托管侧(SDK 的 SdkLog / SdkDiagnostics / Bootstrap)也要往"这一次"的文件里写, 而它只知道
    // 目录、推不出文件名, 所以把完整路径一起传下去 —— 只给 CESIUM_LOG_DIR 的话, 托管侧就只能
    // 写死一个固定名字, 那样几次启动又混到同一个文件里了。
    const std::wstring log_file = cesium::log::loader_log_path();
    const std::wstring activity_file = cesium::log::activity_log_path(logs);
    const std::wstring error_file = cesium::log::error_log_path(logs);
    set_env_w(L"CESIUM_LOG_FILE", log_file);
    set_env_w(L"CESIUM_ACTIVITY_LOG_FILE", activity_file);
    set_env_w(L"CESIUM_ERROR_LOG_FILE", error_file);

    // 路径只在"根"上打印一次绝对路径, 其余一律用 <loader>\ 短形式。
    // 旧实现把同一个 90 列前缀重复了 8 次, 其中"本次启动日志"一行 494 列:
    // 窄窗口里折成 4~5 行、续行没有缩进, 一条逻辑行看起来像四条。
    log_line(L"[loader] root " + loader_root());
    console_set_color(LOG_DIM);
    log_line(L"[loader] subdirs mods\\ sdk\\ logs\\ speed\\ window\\");
    console_set_color(LOG_DEFAULT);
    log_line(L"[loader] boot log " + short_path(log_file));
    log_line(L"[loader] mod log " + short_path(activity_file));
    log_line(L"[loader] error log " + short_path(error_file));

    // 6. 原生编排: 加载 sdk 依赖, 枚举 mods, 逐个 Assembly.Load + 调用入口。
    //    全部走 il2cpp 原生 API, 不受 HybridCLR AOT 反射裁剪影响。

    // 先加载 SDK 依赖(不调入口): 供 mods 引用。
    //
    // **必须按依赖顺序加载**, 不能只按文件名排序: HybridCLR 在 Assembly.Load 时就要把被加载
    // 程序集的每个 AssemblyRef 解析成"已加载的 Il2CppAssembly", 依赖缺失就直接抛异常
    // (实测: "Serilog.Sinks.File.dll" 按文件名排在 "Serilog.dll" 之前 → 前者必然加载失败)。
    // 这里改成"多轮重试, 直到某一轮没有任何进展": 每轮把能加载的加载掉, 剩下的留到下一轮,
    // 这样任意命名与依赖深度的闭包都能正确加载, 同时失败项会被逐条报告出来。
    std::string loaded_sdk_dll_version;
    std::error_code sdk_ec;
    if (fs::exists(sdk, sdk_ec) && !sdk_ec)
    {
        std::vector<fs::path> pending;
        for (fs::directory_iterator it(sdk, sdk_ec), end; !sdk_ec && it != end; it.increment(sdk_ec))
        {
            std::error_code entry_ec;
            if (!it->is_regular_file(entry_ec) || entry_ec) continue;
            if (_wcsicmp(it->path().extension().wstring().c_str(), L".dll") == 0)
                pending.push_back(it->path());
        }
        std::sort(pending.begin(), pending.end());   // 仅用于保证每轮的顺序确定

        std::map<std::string, std::string> last_error;   // 名字 -> 最近一次失败原因
        int round = 0;
        while (!pending.empty())
        {
            ++round;
            std::vector<fs::path> next;
            for (auto& dll : pending)
            {
                std::string name = utf8_from_wide(dll.stem().wstring().c_str());
                std::ifstream in(dll, std::ios::binary);
                if (!in) { log_line("[loader] SDK " + name + " read failed"); continue; }
                std::vector<uint8_t> bytes((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
                std::string err;
                if (boot::load_assembly_bytes(domain, bytes, err))
                {
                    if (_wcsicmp(dll.filename().wstring().c_str(), L"CesiumLoader.SDK.dll") == 0)
                        loaded_sdk_dll_version = utf8_from_wide(file_version(dll.wstring()).c_str());
                    log_line("[loader] SDK " + name + " loaded" + (round > 1 ? (" (round " + std::to_string(round) + ")") : ""));
                }
                else
                {
                    last_error[name] = err;
                    next.push_back(dll);
                }
            }
            // 这一轮一个都没成功 → 剩下的依赖缺口无法通过再试解决, 跳出
            if (next.size() == pending.size()) { pending.swap(next); break; }
            pending.swap(next);
        }
        for (auto& dll : pending)
        {
            std::string name = utf8_from_wide(dll.stem().wstring().c_str());
            auto it = last_error.find(name);
            log_line("[loader] SDK " + name + " load failed: " + (it == last_error.end() ? std::string("unknown") : it->second));
        }
    }

    // 防止 doorstop_config.json 因部分更新/旧配置滞后停在过期 sdkVersion 而把新版内置 mod 全部误拒:
    // 以实测加载的 CesiumLoader.SDK.dll 版本(不可读时退回加载器自身版本)作为运行期下限。
    {
        const std::string effective_sdk = cesium::resolve_effective_sdk_version(
            cfg.sdkVersion, loaded_sdk_dll_version, cesium::config::LoaderConfig::loaderVersion);
        if (!effective_sdk.empty() && effective_sdk != cfg.sdkVersion)
        {
            console_set_color(LOG_YELLOW);
            log_line("[loader] doorstop_config.json sdkVersion (" + cfg.sdkVersion +
                     ") is older than runtime SDK (" + effective_sdk + "); using " + effective_sdk);
            console_set_color(LOG_DEFAULT);
            cfg.sdkVersion = effective_sdk;
            cesium::runtime::set_config(cfg);
        }
    }

    // 安装 Windows 原生 AOT 资源拦截钩子(必须在 SDK 加载完成后、mods 入口前安装)。
    // 失败或游戏未含对应模块时只记日志, 绝不阻断后续 mod 加载。
    run_optional_stage("assets", [&] {
        cesium::assets::install(boot::safe_il2cpp());
        cesium::flight::record(cesium::flight::Category::Asset, cesium::flight::Level::Info,
                               "assets_installed", "native asset hooks initialized");
    });

    std::error_code mods_ec;
    if (!fs::exists(mods, mods_ec) || mods_ec)
    {
        log_line(L"[loader] mods dir missing/unreadable: " + short_path(mods));
        return 0;
    }

    // ---- 扫描 mod 列表 ----
    // 新布局: mods\{ModId}\{ModId}.dll (每 mod 一个文件夹, sidecar 在文件夹内 {ModId}.json)
    // 兼容旧布局: mods\{ModId}.dll 平铺(直接放 mods 根下的 dll 仍加载)
    std::map<std::string, cesium::ModLoc> mod_locs;
    for (auto& loc : cesium::scan_mods_dir(mods))
        mod_locs[loc.id] = loc;

    // 读所有 sidecar, 用于依赖解析 + SDK 版本协商
    std::map<std::string, cesium::ModMeta> metas;
    for (auto& kv : mod_locs)
    {
        const std::string& n = kv.first;
        if (!kv.second.sidecar.empty())
        {
            cesium::ModMeta m = cesium::parse_sidecar(cesium::read_sidecar_text(kv.second.sidecar));
            if (m.hasSidecar) metas[n] = m;
        }
    }

    // 按依赖拓扑排序 + SDK 版本检查 + 缺失依赖报告
    std::vector<std::string> stems;
    for (auto& kv : mod_locs) stems.push_back(kv.first);
    std::vector<std::string> rejected;
    std::map<std::string, std::string> reject_reasons;
    std::vector<std::string> ordered = cesium::sort_mods_by_deps(
        stems, metas, cfg.sdkVersion, &rejected, &reject_reasons);
    // 报告已禁用(不加载)的 mod
    std::vector<std::string> disabled;
    for (auto& kv : mod_locs)
    {
        std::string n = kv.first;
        auto it = metas.find(n);
        if (it != metas.end() && it->second.hasSidecar && !it->second.enabled)
            disabled.push_back(n);
    }
    // 按依赖序重建要加载的列表(排除禁用); 绝不对 to_load 做字典序重排, 否则会破坏依赖拓扑序!
    std::vector<std::string> to_load;
    for (auto& name : ordered)
        if (std::find(disabled.begin(), disabled.end(), name) == disabled.end())
            to_load.push_back(name);
    std::sort(disabled.begin(), disabled.end());
    std::sort(rejected.begin(), rejected.end());

    // ---- mod 报告 ----
    // 布局原则:
    //   1. 一条事实只出现一次 —— 旧实现在"发现"和"加载结果"里把 mod 名各列一遍,
    //      还带着与"发现 11 个"自相矛盾的 [1/9] 编号;
    //   2. 对齐按**显示宽度**(中文/emoji 算 2 列), 列宽取当前这批判 mod 的实际最大值;
    //   3. 每个 mod 一行: 序号 / 名字 / 版本 / 结果, 结果列直接给结论(成功带耗时)。
    auto version_of = [&](const std::string& id) -> std::string
    {
        auto it = metas.find(id);
        return (it != metas.end() && !it->second.version.empty()) ? it->second.version : "-";
    };
    auto pad_right = [](const std::string& s, int width) -> std::string
    {
        const int cur = text_width(s);
        return cur >= width ? s : s + std::string(static_cast<size_t>(width - cur), ' ');
    };

    int name_w = text_width("mod");
    int ver_w = text_width("version");
    for (auto& n : to_load)  { name_w = (std::max)(name_w, text_width(n)); ver_w = (std::max)(ver_w, text_width(version_of(n))); }
    for (auto& n : disabled) { name_w = (std::max)(name_w, text_width(n)); ver_w = (std::max)(ver_w, text_width(version_of(n))); }
    for (auto& n : rejected) { name_w = (std::max)(name_w, text_width(n)); ver_w = (std::max)(ver_w, text_width(version_of(n))); }
    name_w += 2;
    ver_w += 2;

    auto row = [&](const std::string& idx, const std::string& name, const std::string& ver,
                   const std::string& result, WORD color)
    {
        console_set_color(color);
        log_line("  " + pad_right(idx, 3) + pad_right(name, name_w) + pad_right(ver, ver_w) + result);
        console_set_color(LOG_DEFAULT);
    };

    console_set_color(LOG_CYAN);
    log_line("──────────────────────────────────────────────");
    log_line(" CesiumLoader v" + std::string(cesium::config::LoaderConfig::loaderVersion) +
             " · SDK v" + cfg.sdkVersion + " · mod load report");
    log_line("──────────────────────────────────────────────");
    console_set_color(LOG_DEFAULT);

    console_set_color(LOG_WHITE);
    log_line("▶ mod load · found " + std::to_string(mod_locs.size()) + " (enabled " +
             std::to_string(to_load.size()) + " · disabled/skipped " +
             std::to_string(disabled.size() + rejected.size()) + ")");
    console_set_color(LOG_DIM);
    log_line("  " + pad_right("#", 3) + pad_right("mod", name_w) + pad_right("version", ver_w) + "result");
    console_set_color(LOG_DEFAULT);
    int okCount = 0, failCount = 0;
    // shell 的 mods 命令要的是一份"每个 mod 一行结论"的快照(data/ 里没有现成的)。
    std::vector<cesium::runtime::ModStatus> statuses;
    for (size_t i = 0; i < to_load.size(); i++)
    {
        const std::string& name = to_load[i];
        auto it = mod_locs.find(name);
        if (it == mod_locs.end()) continue;
        fs::path dll = it->second.dll;
        const std::string idx = std::to_string(i + 1);
        const std::string ver = version_of(name);
        const ULONGLONG t0 = GetTickCount64();

        std::ifstream in(dll, std::ios::binary);
        if (!in)
        {
            row(idx, name, ver, "dll read failed", LOG_RED);
            write_mod_error(logs, name, "DLL read failed");
            statuses.push_back({ name, ver, "dll read failed", true, false });
            failCount++;
            continue;
        }
        std::vector<uint8_t> bytes((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());

        std::string err;
        Il2CppAssembly* asm_ = boot::load_assembly_bytes(domain, bytes, err);
        if (!asm_)
        {
            row(idx, name, ver, "load failed: " + err, LOG_RED);
            write_mod_error(logs, name, "Assembly.Load failed: " + err);
            statuses.push_back({ name, ver, "load failed: " + err, true, false });
            failCount++;
            continue;
        }

        std::string entry_type = name + ".ModEntry";
        if (boot::run_entry(asm_, entry_type.c_str(), "Main", err))
        {
            row(idx, name, ver, "ok  " + fmt_ms(GetTickCount64() - t0), LOG_GREEN);
            statuses.push_back({ name, ver, "ok  " + fmt_ms(GetTickCount64() - t0), true, true });
            okCount++;
        }
        else
        {
            row(idx, name, ver, "entry failed: " + err, LOG_RED);
            write_mod_error(logs, name, "entry failed: " + err);
            statuses.push_back({ name, ver, "entry failed: " + err, true, false });
            failCount++;
        }
    }

    // 没加载的也进同一张表: 用户需要知道"哪些没加载、为什么", 而不是自己去数差集。
    for (auto& n : disabled)
    {
        const std::string ver = version_of(n);
        row("-", n, ver, "disabled", LOG_DIM);
        statuses.push_back({ n, ver, "disabled", false, false });
    }
    for (auto& n : rejected)
    {
        const std::string ver = version_of(n);
        auto rit = reject_reasons.find(n);
        const std::string result = (rit != reject_reasons.end() && !rit->second.empty())
            ? ("skipped (" + rit->second + ")")
            : "skipped (missing dep / SDK version)";
        row("-", n, ver, result, LOG_YELLOW);
        statuses.push_back({ n, ver, result, true, false });
    }

    // 报告已生成, 把同一份结论交给运行期快照(shell 的 mods 命令用)。
    cesium::runtime::set_mods(std::move(statuses));
    // mod 加载结果也进崩溃说明: 崩溃发生时 .txt 里能直接看到"当时装了哪些 mod、哪些起不来"。
    cesium::crashdump::refresh_environment();

    // 警告: 声明了"操作游戏"能力(GameActions=2)的 mod —— 仅提示, 不阻止。
    // 权限机制已取消: 任何 mod 都能调用 SDK 的模拟操作 API, 此处仅告知用户。
    // 放在表格之后: 插在清单中间会把同组信息切断。
    for (auto& kv : metas)
    {
        const auto& m = kv.second;
        if (m.hasSidecar && (m.permissions & 2) != 0 && m.enabled)
        {
            console_set_color(LOG_YELLOW);
            log_line("⚠ " + kv.first + " declares the game-actions (simulated input) capability; verify the source is trusted");
            console_set_color(LOG_DEFAULT);
        }
    }

    // ---- 总结 ----
    console_set_color(LOG_WHITE);
    log_line("summary " + std::to_string(okCount) + " ok · " + std::to_string(failCount) + " failed · " +
             std::to_string(disabled.size() + rejected.size()) + " not loaded · " +
             fmt_seconds(GetTickCount64() - started));
    console_set_color(LOG_DIM);
    log_line("[loader] boot thread finished");
    console_set_color(LOG_DEFAULT);
    return 0;
}

// 引导线程顶层异常边界: Win32 CreateThread 入口绝不能让未捕获 C++ 异常逃逸到
// RtlUserThreadStart / UnhandledExceptionFilter(否则会被进程内旧 CRT 如 xinput1_3
// 接管并弹 abort MessageBox 杀死整个游戏进程)。
static DWORD WINAPI boot_thread(LPVOID)
{
    try
    {
        return boot_thread_impl();
    }
    catch (const std::exception& ex)
    {
        console_set_color(LOG_RED);
        log_line(std::string("[loader] FATAL uncaught C++ exception in boot thread: ") + ex.what());
        console_set_color(LOG_DEFAULT);
        cesium::log::flush();
        return 1;
    }
    catch (...)
    {
        console_set_color(LOG_RED);
        log_line("[loader] FATAL uncaught unknown C++ exception in boot thread");
        console_set_color(LOG_DEFAULT);
        cesium::log::flush();
        return 1;
    }
}

// ---------- 启动入口(由 exports.cpp 的 maybe_start_boot 调用) ----------

bool boot_il2cpp_and_load_mods()
{
    HANDLE h = CreateThread(nullptr, 0, boot_thread, nullptr, 0, nullptr);
    if (!h) return false;
    CloseHandle(h);
    return true;
}
