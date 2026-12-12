// schema.cpp - 加载器配置字段元数据(见 schema.h)

#include "shell/schema.h"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <vector>

namespace
{

const char* const kTaskCtorModes[] = { "auto", "direct", "invoke", nullptr };
const char* const kLogLevels[] = { "inherit", "Debug", "Info", "Warn", "Error", "Fatal", nullptr };

using cesium::shell::Apply;
using cesium::shell::Field;
using cesium::shell::ValueType;

// 顺序即 ls 的展示顺序, 按"用户最常改的在前"排:
// 变速 -> 控制台 -> 转发 -> 通道 -> 引导/超时 -> Steam -> 其它。
const Field kFields[] = {
    { "speedhackBaseSpeed", ValueType::Double, 1.0, 100.0, nullptr, Apply::Immediate,
      "启动时的基础倍率; 1 为正常速度, 禁止低于 1" },
    { "consoleTopmost", ValueType::Bool, 0, 0, nullptr, Apply::Immediate,
      "控制台窗口置顶(会一直压着游戏)" },
    { "forwardActivityLog", ValueType::Bool, 0, 0, nullptr, Apply::Immediate,
      "把 mod 行为日志转发到控制台" },
    { "debugShell", ValueType::Bool, 0, 0, nullptr, Apply::Immediate,
      "CesiumLoader Debug Shell(默认开启; 关闭立即生效, 打开需重启)" },

    { "speedControlEnabled", ValueType::Bool, 0, 0, nullptr, Apply::StartOnly,
      "变速文件通道(<loader>\\speed); 只能从关到开" },
    { "windowControlEnabled", ValueType::Bool, 0, 0, nullptr, Apply::StartOnly,
      "窗口置前 UDP 通道(127.0.0.1 动态端口, 每进程隔离); 只能从关到开" },
    { "audioControlEnabled", ValueType::Bool, 0, 0, nullptr, Apply::StartOnly,
      "原生音频控制通道(UDP + <loader>\\audio); 只能从关到开" },

    { "enabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "加载器总开关; false 时完全不加载" },
    { "profile", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "多 profile: 账号/存档目录重定向到 <LocalLow>\\<产品>_profiles\\<名>; 空=不重定向" },
    { "profileWindowTitle", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "多 profile: 游戏窗口标题后追加 profile 名, 方便区分多开实例" },
    { "useManagedBootstrap", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "实验特性: 由托管 Bootstrap 编排加载" },
    { "consoleEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "启动时分配控制台窗口" },

    { "gameAssemblyTimeoutSec", ValueType::Int, 1, 3600, nullptr, Apply::Restart,
      "等待 GameAssembly.dll 的秒数" },
    { "domainTimeoutSec", ValueType::Int, 1, 3600, nullptr, Apply::Restart,
      "等待 il2cpp domain 的秒数" },
    { "hybridclrTimeoutSec", ValueType::Int, 1, 3600, nullptr, Apply::Restart,
      "等待 HybridCLR 热更程序集的秒数" },

    { "steamBypassEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "Steam 自杀门绕过(非 Steam 客户端启动不退出)" },
    { "steamBypassRestartCheck", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "让 SteamAPI_RestartAppIfNecessary 恒返回 0" },
    { "steamBypassMatchmaking", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "Steam 大厅匹配绕过(创建/加入房间返回空 Task)" },
    { "steamBypassLobbyHasValue", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "Nullable<Lobby>.HasValue 恒 false(阶段3)" },
    { "steamBypassTaskCtorMode", ValueType::Enum, 0, 0, kTaskCtorModes, Apply::Restart,
      "Task<Lobby?> 构造方式 auto/direct/invoke" },
    { "steamBypassLobbyMethods", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "备用安全网(实测会导致启动崩溃, 默认关闭)" },
    { "steamBypassLobbyQuery", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "LobbyQuery.RequestAsync 恒返回空数组" },
    { "tapTapBypassEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "TapTap 自杀门绕过(IsLaunchedFromTapTapPC 恒真; TapTap 版专用, 默认关闭)" },
    { "tapTapBypassRestartCheck", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "让 TapSDK_RestartAppIfNecessary 恒返回 0(附加保险, 默认关闭)" },
    { "tapTapBypassLogin", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "TapTap 登录链 stub(Init/Authorize/GetClientID/GetOpenID 空成功, 默认关闭)" },

    { "sdkVersion", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "用于校验 mod 声明的 SDK 版本" },
    // 调试辅助(见 config.h): 等调试器附加、SDK/mod 日志级别、崩溃转储。
    { "debugWaitForDebugger", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "引导线程等调试器附加后再开跑(steam 启动时附加常常赶不上; 默认关闭)" },
    { "debugWaitTimeoutSec", ValueType::Int, 1, 3600, nullptr, Apply::Restart,
      "等调试器的超时秒数(debugWaitForDebugger 打开时)" },
    { "logLevel", ValueType::Enum, 0, 0, kLogLevels, Apply::Restart,
      "SDK/mod 日志级别; inherit=沿用环境变量 CESIUM_LOG_LEVEL" },
    { "crashDumpEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "致命原生异常时在 <logs>\\crash 下写 dump 与同名环境说明(可用 VS 打开)" },
    { "crashDumpFullMemory", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "崩溃转储包含完整内存(文件可能几 GB, 默认只导线程栈)" },
    { "nativeWatchdogEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "主线程停滞 N 秒时自动写 hang dump(0.5-2 MB/次; 已强制开启, 不可关闭)" },
    { "nativeWatchdogTimeoutSec", ValueType::Int, 10, 600, nullptr, Apply::Restart,
      "停滞判定阈值秒数(看门狗强制开启)" },
    { "bootstrapAssembly", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "托管引导程序文件名" },
    { "bootstrapType", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "托管引导程序入口类型" },
    { "bootstrapMethod", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "托管引导程序入口方法" },

    // 更新检查(update/update.h)。没有时间冷却: 每次启动都检查一次, 所以只有"开关"和
    // 地址/镜像/超时这些不会被"后台线程已经跑过"影响太大、但仍算重启后生效的字段。
    { "updateCheckEnabled", ValueType::Bool, 0, 0, nullptr, Apply::Restart,
      "每次启动时联网检查加载器新版本(结果写 <loader>\\update, 控制台打 [update]); false=完全不查" },
    { "updateCheckUrl", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "版本清单地址(默认 GitHub Release 的 version.json)" },
    { "updateCheckMirror", ValueType::String, 0, 0, nullptr, Apply::Restart,
      "镜像策略 auto/off/前缀 URL; auto=直连失败后走 gh-proxy" },
    { "updateCheckTimeoutSec", ValueType::Int, 2, 60, nullptr, Apply::Restart,
      "单条请求的超时秒数" },
};

constexpr size_t kFieldCount = sizeof(kFields) / sizeof(kFields[0]);

std::string lower(std::string s)
{
    std::transform(s.begin(), s.end(), s.begin(), [](unsigned char c) { return (char)std::tolower(c); });
    return s;
}

bool parse_bool(const std::string& text, bool& out)
{
    const std::string v = lower(text);
    if (v == "true" || v == "1" || v == "on" || v == "yes" || v == "y") { out = true; return true; }
    if (v == "false" || v == "0" || v == "off" || v == "no" || v == "n") { out = false; return true; }
    return false;
}

// 严格十进制: 不接受 0x / 指数 / 尾随垃圾(与 speedctl 的解析口径一致)。
bool parse_number(const std::string& text, bool integer_only, double& out, std::string& err)
{
    size_t i = 0;
    const size_t n = text.size();
    while (i < n && std::isspace((unsigned char)text[i])) ++i;
    const size_t start = i;

    if (i < n && (text[i] == '+' || text[i] == '-')) ++i;

    int digits = 0, dots = 0;
    while (i < n && (std::isdigit((unsigned char)text[i]) || text[i] == '.'))
    {
        if (text[i] == '.') ++dots; else ++digits;
        ++i;
    }
    if (digits == 0 || dots > (integer_only ? 0 : 1))
    {
        err = integer_only ? "需要一个整数" : "需要一个数字";
        return false;
    }
    while (i < n && std::isspace((unsigned char)text[i])) ++i;
    if (i != n) { err = "数字后面有多余字符"; return false; }

    const double v = std::strtod(text.c_str() + start, nullptr);
    if (!std::isfinite(v)) { err = "不是有限数字"; return false; }
    out = v;
    return true;
}

std::string format_double(double v)
{
    // %g 去掉无意义尾零: 2.0 -> "2", 0.15 -> "0.15"; 最多 10 位有效数字足够配置用。
    char buf[64];
    std::snprintf(buf, sizeof(buf), "%.10g", v);
    return buf;
}

std::string quote(const std::string& s)
{
    std::string out = "\"";
    for (unsigned char c : s)
    {
        switch (c)
        {
        case '"': out += "\\\""; break;
        case '\\': out += "\\\\"; break;
        case '\b': out += "\\b"; break;
        case '\f': out += "\\f"; break;
        case '\n': out += "\\n"; break;
        case '\r': out += "\\r"; break;
        case '\t': out += "\\t"; break;
        default:
            if (c < 0x20)
            {
                char buf[8];
                std::snprintf(buf, sizeof(buf), "\\u%04x", static_cast<unsigned>(c));
                out += buf;
            }
            else
            {
                out += static_cast<char>(c);
            }
            break;
        }
    }
    out += '"';
    return out;
}

// 归一化: 把用户输入变成该字段的规范文本; 失败给 err。
bool normalize(const Field& f, const std::string& text, std::string& value, std::string& err)
{
    switch (f.type)
    {
    case ValueType::Bool:
    {
        bool b = false;
        if (!parse_bool(text, b)) { err = "需要 true/false(也接受 1/0、on/off)"; return false; }
        value = b ? "true" : "false";
        return true;
    }
    case ValueType::Int:
    {
        double v = 0;
        if (!parse_number(text, true, v, err)) return false;
        if (v < f.min_value || v > f.max_value)
        {
            err = "超出范围 [" + format_double(f.min_value) + ", " + format_double(f.max_value) + "]";
            return false;
        }
        value = std::to_string(static_cast<long long>(v));
        return true;
    }
    case ValueType::Double:
    {
        double v = 0;
        if (!parse_number(text, false, v, err)) return false;
        if (v < f.min_value || v > f.max_value)
        {
            err = "超出范围 [" + format_double(f.min_value) + ", " + format_double(f.max_value) + "]";
            return false;
        }
        value = format_double(v);
        return true;
    }
    case ValueType::Enum:
    {
        for (const char* const* p = f.enum_values; p && *p; ++p)
        {
            if (lower(text) == lower(*p)) { value = *p; return true; }
        }
        err = "取值必须是:";
        for (const char* const* p = f.enum_values; p && *p; ++p) err += std::string(" ") + *p;
        return false;
    }
    case ValueType::String:
    {
        for (unsigned char c : text)
        {
            if (c < 0x20 || c == 0x7F)
            {
                err = "字符串不能包含控制字符";
                return false;
            }
        }
        if (std::strcmp(f.name, "profile") == 0 && !text.empty())
        {
            if (text.find("..") != std::string::npos)
            {
                err = "profile 不能包含 .. 路径遍历段";
                return false;
            }
        }
        else if (std::strcmp(f.name, "updateCheckUrl") == 0 && !text.empty())
        {
            const std::string low = lower(text);
            if (low.rfind("https://", 0) != 0)
            {
                err = "updateCheckUrl 必须是 https:// 地址（或置空使用默认地址）";
                return false;
            }
        }
        value = text;
        return true;
    }
    }
    err = "未知类型";
    return false;
}

} // namespace

namespace cesium::shell
{

const Field* loader_fields(size_t& count)
{
    count = kFieldCount;
    return kFields;
}

const Field* find_loader_field(const std::string& name)
{
    for (size_t i = 0; i < kFieldCount; ++i)
        if (name == kFields[i].name) return &kFields[i];
    return nullptr;
}

std::string field_value(const LoaderConfig& cfg, const Field& f)
{
    const std::string n = f.name;
    if (n == "enabled") return cfg.enabled ? "true" : "false";
    if (n == "profile") return cfg.profile;
    if (n == "profileWindowTitle") return cfg.profileWindowTitle ? "true" : "false";
    if (n == "useManagedBootstrap") return cfg.useManagedBootstrap ? "true" : "false";
    if (n == "consoleEnabled") return cfg.consoleEnabled ? "true" : "false";
    if (n == "consoleTopmost") return cfg.consoleTopmost ? "true" : "false";
    if (n == "forwardActivityLog") return cfg.forwardActivityLog ? "true" : "false";
    if (n == "debugShell") return cfg.debugShell ? "true" : "false";
    if (n == "speedControlEnabled") return cfg.speedControlEnabled ? "true" : "false";
    if (n == "windowControlEnabled") return cfg.windowControlEnabled ? "true" : "false";
    if (n == "audioControlEnabled") return cfg.audioControlEnabled ? "true" : "false";
    if (n == "steamBypassEnabled") return cfg.steamBypassEnabled ? "true" : "false";
    if (n == "steamBypassRestartCheck") return cfg.steamBypassRestartCheck ? "true" : "false";
    if (n == "steamBypassMatchmaking") return cfg.steamBypassMatchmaking ? "true" : "false";
    if (n == "steamBypassLobbyHasValue") return cfg.steamBypassLobbyHasValue ? "true" : "false";
    if (n == "steamBypassLobbyMethods") return cfg.steamBypassLobbyMethods ? "true" : "false";
    if (n == "steamBypassLobbyQuery") return cfg.steamBypassLobbyQuery ? "true" : "false";
    if (n == "tapTapBypassEnabled") return cfg.tapTapBypassEnabled ? "true" : "false";
    if (n == "tapTapBypassRestartCheck") return cfg.tapTapBypassRestartCheck ? "true" : "false";
    if (n == "tapTapBypassLogin") return cfg.tapTapBypassLogin ? "true" : "false";

    if (n == "speedhackBaseSpeed") return format_double(cfg.speedhackBaseSpeed);
    if (n == "gameAssemblyTimeoutSec") return std::to_string(cfg.gameAssemblyTimeoutSec);
    if (n == "domainTimeoutSec") return std::to_string(cfg.domainTimeoutSec);
    if (n == "hybridclrTimeoutSec") return std::to_string(cfg.hybridclrTimeoutSec);

    if (n == "steamBypassTaskCtorMode") return cfg.steamBypassTaskCtorMode;
    if (n == "sdkVersion") return cfg.sdkVersion;
    if (n == "debugWaitForDebugger") return cfg.debugWaitForDebugger ? "true" : "false";
    if (n == "debugWaitTimeoutSec") return std::to_string(cfg.debugWaitTimeoutSec);
    if (n == "logLevel") return cfg.logLevel;
    if (n == "crashDumpEnabled") return cfg.crashDumpEnabled ? "true" : "false";
    if (n == "crashDumpFullMemory") return cfg.crashDumpFullMemory ? "true" : "false";
    if (n == "nativeWatchdogEnabled") return cfg.nativeWatchdogEnabled ? "true" : "false";
    if (n == "nativeWatchdogTimeoutSec") return std::to_string(cfg.nativeWatchdogTimeoutSec);
    if (n == "bootstrapAssembly") return cfg.bootstrapAssembly;
    if (n == "bootstrapType") return cfg.bootstrapType;
    if (n == "bootstrapMethod") return cfg.bootstrapMethod;
    if (n == "updateCheckEnabled") return cfg.updateCheckEnabled ? "true" : "false";
    if (n == "updateCheckUrl") return cfg.updateCheckUrl;
    if (n == "updateCheckMirror") return cfg.updateCheckMirror;
    if (n == "updateCheckTimeoutSec") return std::to_string(cfg.updateCheckTimeoutSec);
    return "";
}

std::string field_type_text(const Field& f)
{
    switch (f.type)
    {
    case ValueType::Bool: return "bool";
    case ValueType::Int:
        return "int " + format_double(f.min_value) + ".." + format_double(f.max_value);
    case ValueType::Double:
        return "number " + format_double(f.min_value) + ".." + format_double(f.max_value);
    case ValueType::String: return "string";
    case ValueType::Enum:
    {
        std::string s = "enum";
        for (const char* const* p = f.enum_values; p && *p; ++p) s += std::string(" ") + *p;
        return s;
    }
    }
    return "?";
}

std::string field_apply_text(const Field& f)
{
    switch (f.apply)
    {
    case Apply::Immediate: return "立即生效";
    case Apply::StartOnly: return "只能开启";
    case Apply::Restart: return "重启后生效";
    }
    return "";
}

bool field_assign(LoaderConfig& cfg, const Field& f, const std::string& text, std::string& err)
{
    std::string v;
    if (!normalize(f, text, v, err)) return false;

    const std::string n = f.name;
    if (n == "enabled") cfg.enabled = (v == "true");
    else if (n == "profile") cfg.profile = v;
    else if (n == "profileWindowTitle") cfg.profileWindowTitle = (v == "true");
    else if (n == "useManagedBootstrap") cfg.useManagedBootstrap = (v == "true");
    else if (n == "consoleEnabled") cfg.consoleEnabled = (v == "true");
    else if (n == "consoleTopmost") cfg.consoleTopmost = (v == "true");
    else if (n == "forwardActivityLog") cfg.forwardActivityLog = (v == "true");
    else if (n == "debugShell") cfg.debugShell = (v == "true");
    else if (n == "speedControlEnabled") cfg.speedControlEnabled = (v == "true");
    else if (n == "windowControlEnabled") cfg.windowControlEnabled = (v == "true");
    else if (n == "audioControlEnabled") cfg.audioControlEnabled = (v == "true");
    else if (n == "steamBypassEnabled") cfg.steamBypassEnabled = (v == "true");
    else if (n == "steamBypassRestartCheck") cfg.steamBypassRestartCheck = (v == "true");
    else if (n == "steamBypassMatchmaking") cfg.steamBypassMatchmaking = (v == "true");
    else if (n == "steamBypassLobbyHasValue") cfg.steamBypassLobbyHasValue = (v == "true");
    else if (n == "steamBypassLobbyMethods") cfg.steamBypassLobbyMethods = (v == "true");
    else if (n == "steamBypassLobbyQuery") cfg.steamBypassLobbyQuery = (v == "true");
    else if (n == "tapTapBypassEnabled") cfg.tapTapBypassEnabled = (v == "true");
    else if (n == "tapTapBypassRestartCheck") cfg.tapTapBypassRestartCheck = (v == "true");
    else if (n == "tapTapBypassLogin") cfg.tapTapBypassLogin = (v == "true");
    else if (n == "speedhackBaseSpeed") cfg.speedhackBaseSpeed = std::strtod(v.c_str(), nullptr);
    else if (n == "gameAssemblyTimeoutSec") cfg.gameAssemblyTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else if (n == "domainTimeoutSec") cfg.domainTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else if (n == "hybridclrTimeoutSec") cfg.hybridclrTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else if (n == "steamBypassTaskCtorMode") cfg.steamBypassTaskCtorMode = v;
    else if (n == "sdkVersion") cfg.sdkVersion = v;
    else if (n == "debugWaitForDebugger") cfg.debugWaitForDebugger = (v == "true");
    else if (n == "debugWaitTimeoutSec") cfg.debugWaitTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else if (n == "logLevel") cfg.logLevel = v;
    else if (n == "crashDumpEnabled") cfg.crashDumpEnabled = (v == "true");
    else if (n == "crashDumpFullMemory") cfg.crashDumpFullMemory = (v == "true");
    else if (n == "nativeWatchdogEnabled")
    {
        if (v != "true")
        {
            err = "nativeWatchdogEnabled 已强制开启，不可关闭";
            return false;
        }
        cfg.nativeWatchdogEnabled = true;
    }
    else if (n == "nativeWatchdogTimeoutSec") cfg.nativeWatchdogTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else if (n == "bootstrapAssembly") cfg.bootstrapAssembly = v;
    else if (n == "bootstrapType") cfg.bootstrapType = v;
    else if (n == "bootstrapMethod") cfg.bootstrapMethod = v;
    else if (n == "updateCheckEnabled") cfg.updateCheckEnabled = (v == "true");
    else if (n == "updateCheckUrl") cfg.updateCheckUrl = v;
    else if (n == "updateCheckMirror") cfg.updateCheckMirror = v;
    else if (n == "updateCheckTimeoutSec") cfg.updateCheckTimeoutSec = (unsigned)std::strtoul(v.c_str(), nullptr, 10);
    else { err = "未知字段"; return false; }
    return true;
}

std::string field_json_literal(const Field& f, const std::string& text)
{
    std::string v, err;
    if (!normalize(f, text, v, err)) return "";
    switch (f.type)
    {
    case ValueType::Bool:
    case ValueType::Int:
    case ValueType::Double:
        return v;
    case ValueType::String:
    case ValueType::Enum:
        return quote(v);
    }
    return "";
}

} // namespace cesium::shell
