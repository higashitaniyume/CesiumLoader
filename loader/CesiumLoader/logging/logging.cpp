// logging.cpp - 加载器日志实现(spdlog)
//
// ★ 关于本文件的两个编译期开关(改之前请先读完)★
//
// 1) **header-only**(不定义 SPDLOG_COMPILED_LIB):
//    spdlog 的 common.h 在未定义 COMPILED_LIB 时会自动启用 SPDLOG_HEADER_ONLY, 于是所有模板
//    都在本 TU 内实例化。这一点是下面第 2 条的前提 —— SPDLOG_WCHAR_FILENAMES 会改变
//    spdlog::filename_t 与 basic_file_sink/file_helper 的布局, 若与"用别的宏配置编译出来的
//    spdlog 目标文件/预编译库"混在一起, 就是 ODR / 对象布局冲突(可能直接内存损坏)。
//    所以**不要**在工程属性里加 SPDLOG_COMPILED_LIB, 也不要链接任何预编译的 spdlog 库。
//
// 2) **SPDLOG_WCHAR_FILENAMES**:
//    让 file_helper 走 _wfopen 而不是 fopen。加载器日志路径可能是中文(游戏装在中文目录, 或
//    CESIUM_LOG_DIR 指向中文路径), 旧的 CreateFileW 本来就是宽字符 API, 一旦换成窄字符 fopen
//    就会**直接写不出日志** —— 那是功能倒退。spdlog 默认不定义这个宏, 必须显式打开。
#define SPDLOG_WCHAR_FILENAMES 1

#include "logging/logging.h"

#include "platform/loader.h"   // logs_dir()

#include <spdlog/sinks/basic_file_sink.h>
#include <spdlog/spdlog.h>

#include <windows.h>

#include <atomic>
#include <cstdio>
#include <cstring>
#include <memory>
#include <mutex>
#include <string>

namespace
{

// 行格式: [本地时间.毫秒] 消息。
// 旧实现写的是**不带时间戳**的纯文本; 这里补上时间戳 —— 排查启动时序问题时没有时间戳基本没法用。
// (%e = 毫秒, spdlog 的本地时间格式化)
constexpr const char* kLinePattern = "[%Y-%m-%d %H:%M:%S.%e] %v";

struct State
{
    std::mutex mtx;
    std::wstring session;                     // 本次启动的会话标识(首次用时定下, 之后恒定)
    std::shared_ptr<spdlog::logger> loader;   // cesium-loader-<sid>.log
    std::shared_ptr<spdlog::logger> errors;   // mod-errors-<sid>.log
    std::wstring errors_path;                 // errors 当前对应路径(避免重复建 sink)
    bool loader_failed = false;               // 建 sink 失败后不再反复重试
    bool errors_failed = false;
    std::wstring profile_label;               // 当前 profile 显示名(用于文件名尾缀, 空=无)
    bool profile_applied = false;
};

// 卸载期无锁直写用的只读路径快照(由 ensure_loader_locked / set_profile_name 在持 s.mtx 时写入)。
// DllMain(DLL_PROCESS_DETACH, reserved!=null) 期间绝不碰 State::mtx / spdlog / 堆分配,
// 只凭这份固定静态缓冲区做 CreateFileW(FILE_APPEND_DATA) + WriteFile + CloseHandle。
constexpr size_t kDetachPathChars = 1024;
wchar_t           g_detach_log_path[kDetachPathChars] = {};
std::atomic<bool> g_detach_log_ready{ false };

void publish_detach_log_path_locked(const std::wstring& path)
{
    if (path.empty() || path.size() >= kDetachPathChars) return;
    // 先置 false 再改缓冲, 最后 release 发布 true; 正常期只有启动/改名时写一次。
    g_detach_log_ready.store(false, std::memory_order_relaxed);
    std::memcpy(g_detach_log_path, path.c_str(), (path.size() + 1) * sizeof(wchar_t));
    g_detach_log_ready.store(true, std::memory_order_release);
}

void append_raw_char(char* buf, size_t cap, size_t& pos, char c)
{
    if (pos + 1 < cap) buf[pos++] = c;
}

void append_raw_str(char* buf, size_t cap, size_t& pos, const char* s)
{
    if (s == nullptr) return;
    while (*s != '\0' && pos + 1 < cap) buf[pos++] = *s++;
}

void append_raw_u32_pad(char* buf, size_t cap, size_t& pos, unsigned value, int width)
{
    char tmp[16];
    int n = 0;
    do
    {
        tmp[n++] = static_cast<char>('0' + (value % 10u));
        value /= 10u;
    } while (value > 0 && n < 16);
    while (n < width && n < 16) tmp[n++] = '0';
    while (n > 0) append_raw_char(buf, cap, pos, tmp[--n]);
}

// 故意 new 出来且不 delete: 进程/DLL 退出时其它线程(如 mod 日志转发线程)可能仍在写日志,
// 让静态析构与它们竞争会崩。泄漏几十字节换"退出期不崩"是划算的。
State& state()
{
    static State* s = new State();
    return *s;
}

std::string to_utf8(const std::wstring& w)
{
    if (w.empty()) return std::string();
    const int len = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()),
                                       nullptr, 0, nullptr, nullptr);
    if (len <= 0) return std::string();
    std::string out(static_cast<size_t>(len), '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), static_cast<int>(w.size()),
                        out.data(), len, nullptr, nullptr);
    return out;
}

void ensure_parent_dir(const std::wstring& path)
{
    const size_t pos = path.find_last_of(L"\\/");
    if (pos == std::wstring::npos) return;
    const std::wstring dir = path.substr(0, pos);
    for (size_t i = 1; i < dir.size(); ++i)
    {
        if (dir[i] != L'\\' && dir[i] != L'/') continue;
        const std::wstring sub = dir.substr(0, i);
        if (sub.size() <= 2 && sub.back() == L':') continue;
        CreateDirectoryW(sub.c_str(), nullptr);
    }
    CreateDirectoryW(dir.c_str(), nullptr);
}

std::shared_ptr<spdlog::logger> make_file_logger(const std::wstring& path)
{
    ensure_parent_dir(path);
    auto sink = std::make_shared<spdlog::sinks::basic_file_sink_mt>(path, /*truncate=*/false);
    sink->set_pattern(kLinePattern);
    auto lg = std::make_shared<spdlog::logger>("cesium", sink);
    lg->set_level(spdlog::level::trace);    // 全部记录, 不做级别过滤
    lg->flush_on(spdlog::level::trace);     // 每条都落盘: 启动期崩溃时不能丢日志
    return lg;
}

// ---------- 本次启动的日志文件(一次启动一套) ----------

// 同一次启动产生的四个日志文件名(都在同一个目录下), 共用会话标识。改前缀要连 loader.cpp 的
// 转发线程与托管侧(SdkLog/Bootstrap, 通过环境变量拿完整路径)一起改。
constexpr const wchar_t* kLoaderPrefix = L"cesium-loader-";
constexpr const wchar_t* kActivityPrefix = L"activity-mod-";
constexpr const wchar_t* kErrorsPrefix = L"mod-errors-";
constexpr const wchar_t* kModulesPrefix = L"modules-";
constexpr const wchar_t* kLogSuffix = L".log";
constexpr const wchar_t* kTxtSuffix = L".txt";

std::wstring join_log_path(const std::wstring& dir, const wchar_t* prefix, const std::wstring& sid,
                           const wchar_t* suffix = kLogSuffix)
{
    return dir + L"\\" + prefix + sid + suffix;
}

// 该会话标识是否已经有文件落过盘(四个文件查任意一个)。用来给 pid 复用的极端情况兜底。
bool session_taken(const std::wstring& dir, const std::wstring& sid)
{
    struct Spec { const wchar_t* prefix; const wchar_t* suffix; };
    const Spec specs[4] = {
        { kLoaderPrefix, kLogSuffix },
        { kActivityPrefix, kLogSuffix },
        { kErrorsPrefix, kLogSuffix },
        { kModulesPrefix, kTxtSuffix },
    };
    for (const Spec& sp : specs)
    {
        if (GetFileAttributesW(join_log_path(dir, sp.prefix, sid, sp.suffix).c_str()) != INVALID_FILE_ATTRIBUTES)
            return true;
    }
    return false;
}

std::wstring from_utf8_local(const std::string& s)
{
    if (s.empty()) return std::wstring();
    const int len = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), nullptr, 0);
    if (len <= 0) return std::wstring();
    std::wstring w((size_t)len, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), w.data(), len);
    return w;
}

std::wstring sanitize_profile_label(const std::wstring& raw)
{
    if (raw.empty()) return std::wstring();
    // Absolute paths use basename for display (mirrors windowtitle).
    std::wstring name = raw;
    const size_t slash = name.find_last_of(L"\\/") ;
    if ((raw.size() >= 2 && raw[1] == L':') || (!raw.empty() && (raw[0] == L'\\' || raw[0] == L'/')))
    {
        if (slash != std::wstring::npos) name = name.substr(slash + 1);
    }
    // Trim trailing separators/spaces/dots
    while (!name.empty() && (name.back() == L'\\' || name.back() == L'/' || name.back() == L' ' || name.back() == L'\t')) name.pop_back();
    if (name.empty()) return std::wstring();
    // Filename-safe: replace illegal chars
    for (size_t i = 0; i < name.size(); ++i)
    {
        wchar_t c = name[i];
        if (c == L'<' || c == L'>' || c == L':' || c == L'"' || c == L'/' || c == L'\\' || c == L'|' || c == L'?' || c == L'*' || c < 0x20 || c == 0x7F)
            name[i] = L'_';
    }
    // Trim leading/trailing spaces and dots, and cap length
    size_t b = 0, e = name.size();
    while (b < e && (name[b] == L' ' || name[b] == L'.' || name[b] == L'_')) ++b;
    while (e > b && (name[e - 1] == L' ' || name[e - 1] == L'.')) --e;
    name = name.substr(b, e - b);
    if (name.size() > 48)
    {
        size_t cut = 48;
        // 避免从 UTF-16 代理对(如 Emoji)中间切断留下孤立高代理
        if (name[cut - 1] >= 0xD800 && name[cut - 1] <= 0xDBFF) --cut;
        name.resize(cut);
    }
    // Empty after sanitize -> no label
    if (name == L"." || name == L".." || name.empty()) return std::wstring();
    return name;
}

// 会话标识 = <yyyyMMdd>-<HHmmss>-<pid>[-<profile>]。
// 撞名时(极端情况, 如 pid 复用)追加 -2 / -3 … 序号, 绝不覆盖已有日志。
std::wstring make_session_id(const std::wstring& profile_label)
{
    SYSTEMTIME st{};
    GetLocalTime(&st);
    wchar_t stamp[32] = {};
    swprintf_s(stamp, L"%04d%02d%02d-%02d%02d%02d",
               st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond);

    const std::wstring dir = logs_dir();
    std::wstring base = std::wstring(stamp) + L"-" + std::to_wstring(GetCurrentProcessId());
    if (!profile_label.empty()) base += L"-" + profile_label;

    std::wstring sid = base;
    for (int i = 2; i <= 99 && session_taken(dir, sid); ++i)
        sid = base + L"-" + std::to_wstring(i);
    return sid;
}

// 调用者必须已持有 s.mtx(下面的 ensure_* 会调它, 而 std::mutex 不可重入)。
const std::wstring& session_id_locked(State& s)
{
    if (s.session.empty()) s.session = make_session_id(s.profile_label);
    return s.session;
}

void ensure_loader_locked(State& s)
{
    if (s.loader || s.loader_failed) return;
    try
    {
        const std::wstring path = join_log_path(logs_dir(), kLoaderPrefix, session_id_locked(s));
        s.loader = make_file_logger(path);
        publish_detach_log_path_locked(path);
    }
    catch (...)
    {
        s.loader_failed = true;   // 只读目录/权限不足等: 静默降级, 绝不阻止游戏启动
    }
}

void ensure_errors_locked(State& s, const std::wstring& dir)
{
    const std::wstring path = join_log_path(dir, kErrorsPrefix, session_id_locked(s));
    if (s.errors_path == path && (s.errors || s.errors_failed)) return;
    s.errors_path = path;
    s.errors_failed = false;
    s.errors.reset();
    try
    {
        s.errors = make_file_logger(path);
    }
    catch (...)
    {
        s.errors_failed = true;
    }
}

} // namespace

namespace cesium::log
{

void set_profile_name(const std::string& profile)
{
    std::wstring label = sanitize_profile_label(from_utf8_local(profile));
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    if (s.profile_applied) return;
    s.profile_applied = true;
    if (label.empty()) return;
    s.profile_label = label;
    if (s.session.empty())
    {
        return;
    }
    // Session already created (early DllMain/banner logs). Retire old files,
    // rename them to the new profile-suffixed session so one startup keeps one set.
    const std::wstring dir = logs_dir();
    const std::wstring old = s.session;
    if (old.size() >= label.size() + 1 && old.compare(old.size() - label.size(), label.size(), label) == 0
        && old[old.size() - label.size() - 1] == L'-')
        return;
    std::wstring base = old + L"-" + label;
    std::wstring candidate = base;
    for (int i = 2; i <= 99 && session_taken(dir, candidate); ++i)
        candidate = base + L"-" + std::to_wstring(i);
    if (candidate == old) return;
    if (s.loader) { try { s.loader->flush(); } catch (...) {} s.loader.reset(); }
    if (s.errors) { try { s.errors->flush(); } catch (...) {} s.errors.reset(); }
    s.errors_path.clear();
    auto try_rename = [&](const wchar_t* prefix, const wchar_t* suffix) {
        const std::wstring old_path = join_log_path(dir, prefix, old, suffix);
        const std::wstring new_path = join_log_path(dir, prefix, candidate, suffix);
        if (GetFileAttributesW(old_path.c_str()) != INVALID_FILE_ATTRIBUTES)
        {
            MoveFileW(old_path.c_str(), new_path.c_str());
        }
    };
    try_rename(kLoaderPrefix, kLogSuffix);
    try_rename(kActivityPrefix, kLogSuffix);
    try_rename(kErrorsPrefix, kLogSuffix);
    try_rename(kModulesPrefix, kTxtSuffix);
    s.session = candidate;
    publish_detach_log_path_locked(join_log_path(dir, kLoaderPrefix, candidate));
}

std::wstring session_id()
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    return session_id_locked(s);
}

std::wstring loader_log_path()
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    return join_log_path(logs_dir(), kLoaderPrefix, session_id_locked(s));
}

std::wstring error_log_path(const std::wstring& dir)
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    return join_log_path(dir, kErrorsPrefix, session_id_locked(s));
}

std::wstring activity_log_path(const std::wstring& dir)
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    return join_log_path(dir, kActivityPrefix, session_id_locked(s));
}

std::wstring modules_log_path(const std::wstring& dir)
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    return join_log_path(dir, kModulesPrefix, session_id_locked(s), kTxtSuffix);
}

void write(const std::string& msg)
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    ensure_loader_locked(s);
    if (!s.loader) return;
    try
    {
        // 用 "{}" + 参数, 而不是把 msg 当格式串 —— 消息里可能含 { }(JSON 片段、异常文本),
        // 当格式串会让 fmt 抛异常。
        s.loader->info("{}", msg);
    }
    catch (...) {}
}

void write(const std::wstring& msg)
{
    write(to_utf8(msg));
}

void flush()
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    if (s.loader) { try { s.loader->flush(); } catch (...) {} }
    if (s.errors) { try { s.errors->flush(); } catch (...) {} }
}

void write_detach_raw(const char* msg)
{
    if (msg == nullptr || *msg == '\0') return;
    if (!g_detach_log_ready.load(std::memory_order_acquire)) return;

    SYSTEMTIME st{};
    GetLocalTime(&st);

    char line[512];
    size_t pos = 0;
    append_raw_char(line, sizeof(line), pos, '[');
    append_raw_u32_pad(line, sizeof(line), pos, st.wYear, 4);
    append_raw_char(line, sizeof(line), pos, '-');
    append_raw_u32_pad(line, sizeof(line), pos, st.wMonth, 2);
    append_raw_char(line, sizeof(line), pos, '-');
    append_raw_u32_pad(line, sizeof(line), pos, st.wDay, 2);
    append_raw_char(line, sizeof(line), pos, ' ');
    append_raw_u32_pad(line, sizeof(line), pos, st.wHour, 2);
    append_raw_char(line, sizeof(line), pos, ':');
    append_raw_u32_pad(line, sizeof(line), pos, st.wMinute, 2);
    append_raw_char(line, sizeof(line), pos, ':');
    append_raw_u32_pad(line, sizeof(line), pos, st.wSecond, 2);
    append_raw_char(line, sizeof(line), pos, '.');
    append_raw_u32_pad(line, sizeof(line), pos, st.wMilliseconds, 3);
    append_raw_str(line, sizeof(line), pos, "] ");
    append_raw_str(line, sizeof(line), pos, msg);
    append_raw_char(line, sizeof(line), pos, '\r');
    append_raw_char(line, sizeof(line), pos, '\n');

    HANDLE f = CreateFileW(g_detach_log_path, FILE_APPEND_DATA,
                           FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE) return;
    DWORD written = 0;
    WriteFile(f, line, static_cast<DWORD>(pos), &written, nullptr);
    CloseHandle(f);
}

void shutdown()
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    if (s.loader) { try { s.loader->flush(); } catch (...) {} }
    if (s.errors) { try { s.errors->flush(); } catch (...) {} }
    s.loader.reset();
    s.errors.reset();
    s.loader_failed = false;
    s.errors_failed = false;
    s.errors_path.clear();
    // 注意: 故意**不清** s.session —— 本次启动的日志文件在进程整个生命周期内是同一套,
    // 否则 shutdown() 之后再写日志会新建出第二套文件, "一次启动一个文件"就不成立了。
}

void mod_error(const std::wstring& dir, const std::string& mod_name, const std::string& reason)
{
    State& s = state();
    std::lock_guard<std::mutex> lock(s.mtx);
    ensure_errors_locked(s, dir);
    if (!s.errors) return;
    try
    {
        // 与旧实现完全相同的行格式: [时间] [mod] 原因 + 60 个 '-'
        s.errors->error("[{}] {}\n{}", mod_name, reason, std::string(60, '-'));
    }
    catch (...) {}
}

} // namespace cesium::log
