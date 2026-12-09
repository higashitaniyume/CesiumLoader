// config.cpp - Doorstop 式配置解析 (doorstop_config.json)
//
// 解析用 nlohmann/json(统一封装见 jsonc.h), 不再手写 JSON 扫描器:
//   - 接受 JSONC 注释 —— 本配置实测就是带 // 注释的(见 jsonc.h 的说明);
//   - 剥离 UTF-8 BOM;
//   - 解析失败/键缺失/类型不符一律退回默认值, 绝不中断进程。
//
// 各字段的默认值取自 LoaderConfig 的成员初始值(config.h), 不再在调用处重复字面量。

#include "config/config.h"

#include "config/jsonc.h"       // JSONC 读取(nlohmann/json 封装: 允许注释、剥离 BOM、失败不抛异常)
#include "platform/loader.h"
#include "speed/speedhack.h"   // kSpeedMin / kSpeedMax: 倍率区间与引擎共用一份定义

#include <cctype>
#include <fstream>

// 本文件的 LoaderConfig / load_config 在全局作用域(config.h 未开命名空间),
// 而取值助手都在 cesium::jsonc 下, 这里给个短别名。
namespace jsonc = cesium::jsonc;

namespace
{

std::string read_file(const std::wstring& path)
{
    std::ifstream in(path, std::ios::binary);
    if (!in) return "";
    return std::string((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
}

// 超时(秒): 超出 [1, 3600] 视为非法, 退回默认值(与旧实现一致)。
unsigned read_timeout_sec(const jsonc::Json& j, const char* key, unsigned def)
{
    const int64_t v = jsonc::integer(j, key, def);
    if (v < 1 || v > 3600) return def;   // 防御: 超时范围 [1, 3600]
    return static_cast<unsigned>(v);
}

// 倍率: 超出 [kSpeedMin, kSpeedMax] 视为非法, 退回默认值(与旧实现一致)。
// 低于 1 倍(减速)被硬性禁止 —— 见 speedhack.h 的 kSpeedMin。
double read_speed(const jsonc::Json& j, const char* key, double def)
{
    const double v = jsonc::number(j, key, def);
    if (!(v >= kSpeedMin && v <= kSpeedMax)) return def;
    return v;
}

std::string read_env_utf8(const wchar_t* name)
{
    wchar_t buf[512] = {};
    const DWORD n = GetEnvironmentVariableW(name, buf, 512);
    if (n == 0 || n >= 512) return "";

    const int len = WideCharToMultiByte(CP_UTF8, 0, buf, (int)n, nullptr, 0, nullptr, nullptr);
    if (len <= 0) return "";
    std::string s((size_t)len, '\0');
    WideCharToMultiByte(CP_UTF8, 0, buf, (int)n, s.data(), len, nullptr, nullptr);
    return s;
}

// 解析可选的布尔环境变量("1"/"true" -> true, "0"/"false" -> false; 未设置/空/非法返回 false 并保持 out 不变)。
bool read_env_bool_override(const wchar_t* name, const char* narrowName, bool& out)
{
    const std::string raw = read_env_utf8(name);
    if (raw.empty()) return false;

    std::string trimmed;
    trimmed.reserve(raw.size());
    for (char c : raw)
    {
        if (!std::isspace(static_cast<unsigned char>(c)))
            trimmed.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(c))));
    }
    if (trimmed.empty()) return false;

    if (trimmed == "1" || trimmed == "true")
    {
        out = true;
        return true;
    }
    if (trimmed == "0" || trimmed == "false")
    {
        out = false;
        return true;
    }

    log_line(std::string("[config] warning: ") + narrowName + "=\"" + raw +
             "\" is not one of 1/0/true/false; ignoring");
    return false;
}

// 环境变量优先于配置文件: 同一个安装目录可以按进程传不同 profile / 绕过开关, 不必修改共享配置。
// 为什么走环境变量而不是命令行参数: UnityPlayer 对无法识别的参数会弹
// "Bad command line arguments" 对话框。
void apply_env_overrides(LoaderConfig& cfg)
{
    const std::string env_profile = read_env_utf8(L"CESIUM_PROFILE");
    if (!env_profile.empty())
    {
        cfg.profile = env_profile;
        log_line("[config] profile=" + cfg.profile + " (from CESIUM_PROFILE)");
    }

    bool steamBypass = false;
    if (read_env_bool_override(L"CESIUM_STEAM_BYPASS", "CESIUM_STEAM_BYPASS", steamBypass))
    {
        cfg.steamBypassEnabled = steamBypass;
        cfg.steamBypassMatchmaking = steamBypass;
        cfg.steamBypassLobbyQuery = steamBypass;
        log_line(std::string("[config] steamBypass=") + (steamBypass ? "true" : "false") +
                 " (from CESIUM_STEAM_BYPASS)");
    }

    bool tapTapBypass = false;
    if (read_env_bool_override(L"CESIUM_TAPTAP_BYPASS", "CESIUM_TAPTAP_BYPASS", tapTapBypass))
    {
        cfg.tapTapBypassEnabled = tapTapBypass;
        cfg.tapTapBypassRestartCheck = tapTapBypass;
        log_line(std::string("[config] tapTapBypass=") + (tapTapBypass ? "true" : "false") +
                 " (from CESIUM_TAPTAP_BYPASS)");
    }
}

// 日志级别: 大小写不敏感地归一到规范写法; 非法值退回 "inherit" 并记一条 ——
// 配置写错了必须能看见, 否则"改了没效果"又要从头查。
std::string normalize_log_level(const std::string& raw)
{
    if (raw.empty()) return "inherit";
    std::string v;
    v.reserve(raw.size());
    for (char c : raw) v.push_back(static_cast<char>(std::tolower(static_cast<unsigned char>(c))));
    if (v == "inherit") return "inherit";
    if (v == "debug") return "Debug";
    if (v == "info") return "Info";
    if (v == "warn" || v == "warning") return "Warn";
    if (v == "error") return "Error";
    if (v == "fatal") return "Fatal";
    log_line("[config] warning: logLevel=\"" + raw +
             "\" is not one of inherit/Debug/Info/Warn/Error/Fatal; using inherit");
    return "inherit";
}

} // namespace

LoaderConfig load_config(const std::wstring& config_path)
{
    LoaderConfig cfg;

    const std::string text = read_file(config_path);
    if (text.empty())   // 无配置文件 = 全默认(加载器启用)
    {
        apply_env_overrides(cfg);
        return cfg;
    }

    const jsonc::Json j = jsonc::parse(text);
    if (j.is_discarded())
    {
        // 文件存在但解析失败 → 整体退回默认值, 并且**必须大声记一条**:
        // 否则用户改坏了配置(少个逗号/引号不配对)却只看到"设置没生效", 完全无从下手。
        // 注意与旧实现的差别: 旧的手写扫描器是"能扫到哪个键就用哪个键", 语法错误只影响局部;
        // 新实现一旦语法不合法就整体用默认值。等价性测试里对此有专门的用例(见 tests\native)。
        log_line("[config] warning: failed to parse doorstop_config.json, using ALL defaults; "
                 "check JSON syntax (// comments are allowed; trailing commas, single quotes and unbalanced quotes fail)");
        apply_env_overrides(cfg);
        return cfg;
    }

    cfg.enabled = jsonc::boolean(j, "enabled", cfg.enabled);
    cfg.useManagedBootstrap = jsonc::boolean(j, "useManagedBootstrap", cfg.useManagedBootstrap);
    cfg.bootstrapAssembly = jsonc::str(j, "bootstrapAssembly", cfg.bootstrapAssembly);
    cfg.bootstrapType = jsonc::str(j, "bootstrapType", cfg.bootstrapType);
    cfg.bootstrapMethod = jsonc::str(j, "bootstrapMethod", cfg.bootstrapMethod);
    cfg.gameAssemblyTimeoutSec = read_timeout_sec(j, "gameAssemblyTimeoutSec", cfg.gameAssemblyTimeoutSec);
    cfg.domainTimeoutSec = read_timeout_sec(j, "domainTimeoutSec", cfg.domainTimeoutSec);
    cfg.hybridclrTimeoutSec = read_timeout_sec(j, "hybridclrTimeoutSec", cfg.hybridclrTimeoutSec);
    cfg.consoleEnabled = jsonc::boolean(j, "consoleEnabled", cfg.consoleEnabled);
    // 注意: 默认值取自 config.h 的 consoleTopmost(= false, "置顶会一直压着游戏")。
    // 旧实现这里硬编码传了 true, 与头文件默认值相反, 导致配置里缺该键时控制台会置顶 ——
    // 已按头文件承诺修正。实测仓内与实机 4 份配置都显式写了 consoleTopmost=false,
    // 因此该修正对现有配置**没有任何行为变化**。
    cfg.consoleTopmost = jsonc::boolean(j, "consoleTopmost", cfg.consoleTopmost);
    // CesiumLoader Debug Shell: 缺失/损坏走默认(开启); 关掉只影响控制台命令输入。
    cfg.debugShell = jsonc::boolean(j, "debugShell", cfg.debugShell);
    cfg.forwardActivityLog = jsonc::boolean(j, "forwardActivityLog", cfg.forwardActivityLog);
    // 调试辅助(见 config.h 同名注释)。三类都"缺失/损坏走默认", 绝不阻止启动:
    //   debugWaitForDebugger -> 让引导线程等调试器附加后再开跑
    //   logLevel             -> 加载 SDK/mod 前注入 CESIUM_LOG_LEVEL
    //   crashDump*           -> 致命原生异常时落 minidump
    cfg.debugWaitForDebugger = jsonc::boolean(j, "debugWaitForDebugger", cfg.debugWaitForDebugger);
    cfg.debugWaitTimeoutSec = read_timeout_sec(j, "debugWaitTimeoutSec", cfg.debugWaitTimeoutSec);
    cfg.logLevel = normalize_log_level(jsonc::str(j, "logLevel", cfg.logLevel));
    cfg.crashDumpEnabled = jsonc::boolean(j, "crashDumpEnabled", cfg.crashDumpEnabled);
    cfg.crashDumpFullMemory = jsonc::boolean(j, "crashDumpFullMemory", cfg.crashDumpFullMemory);
    // 原生看门狗: 主线程停滞时主动写 hang dump(见 runtime/watchdog.h)。
    // 当前版本强制开启, 忽略旧配置中的 false, 确保每次卡死都能留下现场。
    const bool configured_watchdog = jsonc::boolean(j, "nativeWatchdogEnabled", true);
    cfg.nativeWatchdogEnabled = true;
    if (!configured_watchdog)
        log_line("[config] nativeWatchdogEnabled=false ignored (watchdog is forced on)");
    cfg.nativeWatchdogTimeoutSec = read_timeout_sec(j, "nativeWatchdogTimeoutSec", cfg.nativeWatchdogTimeoutSec);
    cfg.speedhackBaseSpeed = read_speed(j, "speedhackBaseSpeed", cfg.speedhackBaseSpeed);
    cfg.speedControlEnabled = jsonc::boolean(j, "speedControlEnabled", cfg.speedControlEnabled);
    // 窗口置前控制文件通道: 缺失/损坏走默认(启用), 关掉只影响该功能。
    cfg.windowControlEnabled = jsonc::boolean(j, "windowControlEnabled", cfg.windowControlEnabled);
    // 原生音频控制通道: 缺失/损坏走默认(启用), 关掉只影响该功能。
    cfg.audioControlEnabled = jsonc::boolean(j, "audioControlEnabled", cfg.audioControlEnabled);
    // Steam 自杀门绕过: 缺失/损坏走默认(启用), 绝不阻止启动(见 steamhack.h)。
    cfg.steamBypassEnabled = jsonc::boolean(j, "steamBypassEnabled", cfg.steamBypassEnabled);
    cfg.steamBypassRestartCheck = jsonc::boolean(j, "steamBypassRestartCheck", cfg.steamBypassRestartCheck);
    // TapTap 版绕过: 缺失/损坏走默认(关闭), 绝不阻止启动(见 taptaphack.h)。
    cfg.tapTapBypassEnabled = jsonc::boolean(j, "tapTapBypassEnabled", cfg.tapTapBypassEnabled);
    cfg.tapTapBypassRestartCheck = jsonc::boolean(j, "tapTapBypassRestartCheck", cfg.tapTapBypassRestartCheck);
    cfg.tapTapBypassLogin = jsonc::boolean(j, "tapTapBypassLogin", cfg.tapTapBypassLogin);
    // 阶段2: 大厅匹配绕过(CreateLobbyAsync/JoinLobbyAsync -> 已完成的空 Task)。
    // 同样缺失/损坏走默认(启用), 绝不阻止启动。
    cfg.steamBypassMatchmaking = jsonc::boolean(j, "steamBypassMatchmaking", cfg.steamBypassMatchmaking);
    // 阶段3: Nullable<Lobby>.get_HasValue 恒返回 false(修 val.HasValue 误判 -> SetPublic NRE)。
    // 同样缺失/损坏走默认(启用), 绝不阻止启动。
    cfg.steamBypassLobbyHasValue = jsonc::boolean(j, "steamBypassLobbyHasValue", cfg.steamBypassLobbyHasValue);
    // 方案C: Task<T>..ctor(T) 的调用方式 "auto"(默认) / "direct" / "invoke"。
    // 字符串原样读入, 合法性校验与降级日志在 steamhack_install 里做(非法值按 "auto")。
    cfg.steamBypassTaskCtorMode = jsonc::str(j, "steamBypassTaskCtorMode", cfg.steamBypassTaskCtorMode);
    // 方案B(备用安全网): Lobby.SetPublic/SetJoinable/Id 挂成无害。
    // **缺失/损坏走默认 false, 不要改回 true**: 实机证明 true 会让游戏启动早期崩溃
    // (0xC0000005 / GameAssembly.dll, 崩溃前最后一条日志是方案B 的 "Lobby.get_Id 首次被拦截");
    // 改回 false 后同样配置完全正常。现在也不需要它 —— 方案C 已把 Task 结果构造成真正的空
    // Nullable(HasValue=false), SetPublic/SetJoinable 不会被调用; 它只是"hasValue 若又变 true"
    // 时的备用安全网, 启用前需自行实机验证。详见 config.h 同名字段的注释。
    cfg.steamBypassLobbyMethods = jsonc::boolean(j, "steamBypassLobbyMethods", cfg.steamBypassLobbyMethods);
    // 阶段5: LobbyQuery.RequestAsync 恒返回"结果为空 Lobby[] 的已完成 Task"。
    // 同样缺失/损坏走默认(启用), 绝不阻止启动。独立开关, 与上面几个互不影响。
    cfg.steamBypassLobbyQuery = jsonc::boolean(j, "steamBypassLobbyQuery", cfg.steamBypassLobbyQuery);
    cfg.sdkVersion = jsonc::str(j, "sdkVersion", cfg.sdkVersion);
    // 更新检查(见 update/update.h): 缺失/损坏走默认(启用), 关掉就完全不联网查。
    // 已取消 updateCheckIntervalHours(时间冷却): 每次启动都会检查一次, 旧配置里残留这个键
    // 会被安全忽略(jsonc 只取已知键)。超时仍做范围裁剪 —— 写 99999 会让坏网络拖住后台线程很久。
    cfg.updateCheckEnabled = jsonc::boolean(j, "updateCheckEnabled", cfg.updateCheckEnabled);
    cfg.updateCheckUrl = jsonc::str(j, "updateCheckUrl", cfg.updateCheckUrl);
    cfg.updateCheckMirror = jsonc::str(j, "updateCheckMirror", cfg.updateCheckMirror);
    {
        const int64_t timeout = jsonc::integer(j, "updateCheckTimeoutSec", cfg.updateCheckTimeoutSec);
        if (timeout >= 2 && timeout <= 60) cfg.updateCheckTimeoutSec = static_cast<unsigned>(timeout);
    }
    // 多 profile: 目录重定向(见 profile/profile.h)。空 = 不重定向。
    cfg.profile = jsonc::str(j, "profile", cfg.profile);
    // 多 profile: 是否在游戏窗口标题后追加 profile 名。缺失/损坏走默认(开启)。
    cfg.profileWindowTitle = jsonc::boolean(j, "profileWindowTitle", cfg.profileWindowTitle);
    apply_env_overrides(cfg);

    // 记录加载到的配置, 便于排查
    log_line("[config] enabled=" + std::string(cfg.enabled ? "true" : "false"));
    log_line("[config] bootstrap=" + cfg.bootstrapAssembly);
    if (cfg.debugWaitForDebugger)
        log_line("[config] debugWaitForDebugger=true (" + std::to_string(cfg.debugWaitTimeoutSec) + "s)");
    if (cfg.logLevel != "inherit")
        log_line("[config] logLevel=" + cfg.logLevel);
    return cfg;
}
