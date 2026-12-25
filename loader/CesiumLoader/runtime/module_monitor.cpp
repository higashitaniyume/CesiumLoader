// module_monitor.cpp - 全量模块快照、运行期增量监控与时间钩子篡改检测
//
// 见 module_monitor.h 头部设计说明。

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif

#include "runtime/module_monitor.h"

#include "logging/logging.h"
#include "platform/loader.h"
#include "runtime/flight_recorder.h"

#include <windows.h>
#include <tlhelp32.h>
#include <winver.h>

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <utility>
#include <vector>

namespace cesium::module_monitor
{

namespace
{

constexpr DWORD kPollIntervalMs = 5000;
constexpr int   kSnapshotRetryCount = 5;
constexpr DWORD kSnapshotRetryDelayMs = 20;
constexpr int   kFileShareRetryCount = 3;
constexpr DWORD kFileShareRetryDelayMs = 15;
constexpr size_t kMaxMetadataCacheEntries = 4096;

struct ApiTargetSpec
{
    const char* display_name;
    const wchar_t* module_name;
    const char* export_name;
};

constexpr ApiTargetSpec kTimeApiSpecs[] = {
    { "kernel32!GetTickCount",            L"kernel32.dll",   "GetTickCount" },
    { "kernelbase!GetTickCount",          L"kernelbase.dll", "GetTickCount" },
    { "kernel32!GetTickCount64",          L"kernel32.dll",   "GetTickCount64" },
    { "kernelbase!GetTickCount64",        L"kernelbase.dll", "GetTickCount64" },
    { "winmm!timeGetTime",                L"winmm.dll",      "timeGetTime" },
    { "kernel32!QueryPerformanceCounter", L"kernel32.dll",   "QueryPerformanceCounter" },
    { "ntdll!RtlQueryPerformanceCounter", L"ntdll.dll",      "RtlQueryPerformanceCounter" },
};
constexpr size_t kTimeApiCount = sizeof(kTimeApiSpecs) / sizeof(kTimeApiSpecs[0]);

struct CachedVersionMeta
{
    std::string version;
    std::string company;
};

struct MonitorState
{
    std::mutex mtx;
    Summary summary;
    std::vector<ModuleEntry> current_modules;
    std::vector<HookTamperEvent> tamper_events;

    // 7 个时间 API 基线: 在 start() 内同步初始化, 由后台监控线程每 5 秒检查一次。
    std::vector<TimeHookBaseline> hook_baselines;
    // 尚未在启动时加载的 DLL 对应的 spec 索引(极罕见情况的延迟补采)。
    std::vector<size_t> pending_api_specs;
};

// 故意不析构: 进程退出期后台线程可能尚未结束, 避免静态析构竞争。
MonitorState& state()
{
    static MonitorState* s = new MonitorState();
    return *s;
}

volatile LONG g_started = 0;

// ---------- 字符串与路径辅助 ----------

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

std::wstring ascii_lower_w(std::wstring s)
{
    for (wchar_t& c : s)
    {
        if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
    }
    return s;
}

bool starts_with_w(const std::wstring& s, const wchar_t* prefix)
{
    const size_t n = std::wcslen(prefix);
    return s.size() >= n && s.compare(0, n, prefix) == 0;
}

bool ends_with_w(const std::wstring& s, const wchar_t* suffix)
{
    const size_t n = std::wcslen(suffix);
    return s.size() >= n && s.compare(s.size() - n, n, suffix) == 0;
}

std::wstring normalize_path_for_compare(const std::wstring& raw)
{
    std::wstring s = raw;
    for (wchar_t& c : s)
    {
        if (c == L'/') c = L'\\';
    }
    if (starts_with_w(s, L"\\\\?\\") || starts_with_w(s, L"\\??\\"))
    {
        s.erase(0, 4);
    }
    while (s.size() > 2 && s.back() == L'\\')
    {
        // 保留形如 "C:\\" 的根路径判断前, 去掉普通目录末尾反斜杠
        if (s.size() == 3 && s[1] == L':') break;
        s.pop_back();
    }
    return s;
}

std::wstring normalize_dir_for_prefix(const std::wstring& raw)
{
    std::wstring s = normalize_path_for_compare(raw);
    while (!s.empty() && s.back() == L'\\') s.pop_back();
    return s;
}

bool path_in_dir(const std::wstring& path, const std::wstring& dir)
{
    const std::wstring norm_dir = normalize_dir_for_prefix(dir);
    if (norm_dir.empty()) return false;
    const std::wstring norm_path = normalize_path_for_compare(path);
    if (norm_path.size() < norm_dir.size()) return false;

    const int cmp = CompareStringOrdinal(
        norm_path.c_str(), static_cast<int>(norm_dir.size()),
        norm_dir.c_str(), static_cast<int>(norm_dir.size()),
        TRUE);
    if (cmp != CSTR_EQUAL) return false;
    if (norm_path.size() == norm_dir.size()) return true;
    return norm_path[norm_dir.size()] == L'\\';
}

std::wstring basename_of(const std::wstring& path)
{
    const size_t pos = path.find_last_of(L"\\/");
    return (pos == std::wstring::npos) ? path : path.substr(pos + 1);
}

std::wstring parent_dir_of(const std::wstring& path)
{
    const size_t pos = path.find_last_of(L"\\/");
    return (pos == std::wstring::npos) ? std::wstring() : path.substr(0, pos);
}

std::wstring get_exe_dir()
{
    wchar_t buf[1024] = {};
    const DWORD n = GetModuleFileNameW(nullptr, buf, 1024);
    if (n == 0 || n >= 1024) return std::wstring();
    return parent_dir_of(std::wstring(buf, n));
}

std::wstring get_windows_dir()
{
    wchar_t buf[1024] = {};
    const UINT n = GetWindowsDirectoryW(buf, 1024);
    if (n == 0 || n >= 1024) return std::wstring();
    return std::wstring(buf, n);
}

std::string format_local_timestamp()
{
    SYSTEMTIME st{};
    GetLocalTime(&st);
    char buf[32] = {};
    sprintf_s(buf, "%04u-%02u-%02u %02u:%02u:%02u.%03u",
              st.wYear, st.wMonth, st.wDay,
              st.wHour, st.wMinute, st.wSecond, st.wMilliseconds);
    return std::string(buf);
}

std::string format_hex64(uint64_t v)
{
    char buf[24] = {};
    sprintf_s(buf, "0x%016llX", static_cast<unsigned long long>(v));
    return std::string(buf);
}

std::string format_hex32(uint32_t v)
{
    char buf[16] = {};
    sprintf_s(buf, "0x%08X", static_cast<unsigned int>(v));
    return std::string(buf);
}

std::string format_bytes_hex(const uint8_t* data, size_t len)
{
    if (data == nullptr || len == 0) return std::string();
    std::string out;
    out.reserve(len * 3);
    char part[4] = {};
    for (size_t i = 0; i < len; ++i)
    {
        if (i > 0) out.push_back(' ');
        sprintf_s(part, "%02X", static_cast<unsigned int>(data[i]));
        out.append(part);
    }
    return out;
}

std::string sanitize_tsv_field(const std::string& raw)
{
    std::string out;
    out.reserve(raw.size());
    for (char c : raw)
    {
        if (c == '\0') break;
        if (c == '\t' || c == '\r' || c == '\n')
            out.push_back(' ');
        else
            out.push_back(c);
    }
    size_t b = 0;
    size_t e = out.size();
    while (b < e && out[b] == ' ') ++b;
    while (e > b && out[e - 1] == ' ') --e;
    if (b >= e) return "-";
    return out.substr(b, e - b);
}

std::wstring make_module_key(uint64_t base, uint32_t size, const std::wstring& path)
{
    wchar_t prefix[48] = {};
    swprintf_s(prefix, L"%016llx|%08x|",
               static_cast<unsigned long long>(base),
               static_cast<unsigned int>(size));
    std::wstring key(prefix);
    std::wstring norm = normalize_path_for_compare(path);
    // 统一大写/小写供哈希键使用(ASCII 路径常见, 非 ASCII 路径靠 LCMapStringEx 规范化)
    if (!norm.empty())
    {
        const int need = LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_LOWERCASE,
                                       norm.c_str(), static_cast<int>(norm.size()),
                                       nullptr, 0, nullptr, nullptr, 0);
        if (need > 0)
        {
            std::wstring lower(static_cast<size_t>(need), L'\0');
            LCMapStringEx(LOCALE_NAME_INVARIANT, LCMAP_LOWERCASE,
                          norm.c_str(), static_cast<int>(norm.size()),
                          lower.data(), need, nullptr, nullptr, 0);
            key += lower;
        }
        else
        {
            key += ascii_lower_w(norm);
        }
    }
    return key;
}

int category_sort_rank(ModuleCategory cat) noexcept
{
    switch (cat)
    {
    case ModuleCategory::Risk:       return 0;
    case ModuleCategory::ThirdParty: return 1;
    case ModuleCategory::Game:       return 2;
    case ModuleCategory::System:     return 3;
    default:                         return 4;
    }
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

// ---------- 系统 version.dll 元数据读取(绝不链接 version.lib) ----------

struct SystemVersionApi
{
    using SizeFn = DWORD(WINAPI*)(LPCWSTR, LPDWORD);
    using InfoFn = BOOL(WINAPI*)(LPCWSTR, DWORD, DWORD, LPVOID);
    using QueryFn = BOOL(WINAPI*)(LPCVOID, LPCWSTR, LPVOID*, PUINT);

    SizeFn size = nullptr;
    InfoFn info = nullptr;
    QueryFn query = nullptr;
};

const SystemVersionApi& system_version_api()
{
    static const SystemVersionApi api = []
    {
        SystemVersionApi a;
        HMODULE mod = nullptr;
        wchar_t sys_dir[1024] = {};
        const UINT n = GetSystemDirectoryW(sys_dir, 1024);
        if (n > 0 && n < 1000)
        {
            std::wstring path(sys_dir, n);
            if (!path.empty() && path.back() != L'\\' && path.back() != L'/') path.push_back(L'\\');
            path += L"version.dll";
            mod = LoadLibraryW(path.c_str());
        }
        if (mod == nullptr) mod = LoadLibraryExW(L"version.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (mod == nullptr) return a;
        a.size = reinterpret_cast<SystemVersionApi::SizeFn>(GetProcAddress(mod, "GetFileVersionInfoSizeW"));
        a.info = reinterpret_cast<SystemVersionApi::InfoFn>(GetProcAddress(mod, "GetFileVersionInfoW"));
        a.query = reinterpret_cast<SystemVersionApi::QueryFn>(GetProcAddress(mod, "VerQueryValueW"));
        return a;
    }();
    return api;
}

bool is_unc_path(const std::wstring& raw)
{
    if (raw.size() < 2) return false;
    std::wstring s = raw;
    for (wchar_t& c : s)
    {
        if (c == L'/') c = L'\\';
    }
    const std::wstring lower = ascii_lower_w(s);
    if (starts_with_w(lower, L"\\\\?\\unc\\") || starts_with_w(lower, L"\\??\\unc\\"))
        return true;
    if (starts_with_w(lower, L"\\\\?\\") || starts_with_w(lower, L"\\\\.\\") || starts_with_w(lower, L"\\??\\"))
        return false;
    return lower.size() >= 2 && lower[0] == L'\\' && lower[1] == L'\\';
}

bool has_cheat_engine_dir_segment(const std::wstring& raw)
{
    const std::wstring norm = ascii_lower_w(normalize_path_for_compare(raw));
    const size_t last_slash = norm.find_last_of(L'\\');
    if (last_slash == std::wstring::npos) return false;

    size_t start = 0;
    while (start < last_slash)
    {
        size_t end = norm.find(L'\\', start);
        if (end == std::wstring::npos || end > last_slash) end = last_slash;
        if (end > start)
        {
            const std::wstring seg = norm.substr(start, end - start);
            if (seg == L"cheat engine" ||
                starts_with_w(seg, L"cheat engine ") ||
                starts_with_w(seg, L"cheat engine-") ||
                starts_with_w(seg, L"cheat engine_") ||
                starts_with_w(seg, L"cheatengine"))
            {
                return true;
            }
        }
        start = end + 1;
    }
    return false;
}

CachedVersionMeta read_pe_version_meta(const std::wstring& path)
{
    CachedVersionMeta meta{ "-", "-" };
    if (path.empty() || is_unc_path(path)) return meta;

    const SystemVersionApi& api = system_version_api();
    if (api.size == nullptr || api.info == nullptr || api.query == nullptr) return meta;

    DWORD handle = 0;
    const DWORD size = api.size(path.c_str(), &handle);
    if (size == 0) return meta;

    std::vector<BYTE> data(size);
    if (!api.info(path.c_str(), 0, size, data.data())) return meta;

    // 1) 收集字符串表语言/代码页候选: 优先 VarFileInfo\Translation, 兜底常见英语/中立代码页
    std::vector<std::wstring> blocks;
    struct LangAndCodePage
    {
        WORD language;
        WORD codepage;
    };
    LangAndCodePage* trans = nullptr;
    UINT trans_bytes = 0;
    if (api.query(data.data(), L"\\VarFileInfo\\Translation",
                  reinterpret_cast<LPVOID*>(&trans), &trans_bytes) &&
        trans != nullptr && trans_bytes >= sizeof(LangAndCodePage))
    {
        const size_t count = trans_bytes / sizeof(LangAndCodePage);
        for (size_t i = 0; i < count && i < 8; ++i)
        {
            wchar_t code[16] = {};
            swprintf_s(code, L"%04X%04X", trans[i].language, trans[i].codepage);
            blocks.emplace_back(code);
        }
    }
    static const wchar_t* kFallbackBlocks[] = { L"040904B0", L"000004B0", L"040904E4" };
    for (const wchar_t* fb : kFallbackBlocks)
    {
        if (std::find(blocks.begin(), blocks.end(), fb) == blocks.end())
            blocks.emplace_back(fb);
    }

    auto query_string = [&](const wchar_t* key) -> std::string {
        for (const std::wstring& block : blocks)
        {
            const std::wstring sub = L"\\StringFileInfo\\" + block + L"\\" + key;
            wchar_t* val = nullptr;
            UINT len = 0;
            if (!api.query(data.data(), sub.c_str(), reinterpret_cast<LPVOID*>(&val), &len))
                continue;
            if (val == nullptr || len == 0) continue;
            // VerQueryValueW 返回的长度通常包含结尾 NUL
            size_t actual_len = 0;
            while (actual_len < len && val[actual_len] != L'\0') ++actual_len;
            if (actual_len == 0) continue;
            const std::string sanitized = sanitize_tsv_field(to_utf8(std::wstring(val, actual_len)));
            if (sanitized != "-") return sanitized;
        }
        return "-";
    };

    meta.version = query_string(L"FileVersion");
    if (meta.version == "-")
    {
        VS_FIXEDFILEINFO* fixed = nullptr;
        UINT fixed_len = 0;
        if (api.query(data.data(), L"\\", reinterpret_cast<LPVOID*>(&fixed), &fixed_len) &&
            fixed != nullptr && fixed_len >= sizeof(VS_FIXEDFILEINFO))
        {
            char buf[64] = {};
            sprintf_s(buf, "%u.%u.%u.%u",
                      HIWORD(fixed->dwFileVersionMS), LOWORD(fixed->dwFileVersionMS),
                      HIWORD(fixed->dwFileVersionLS), LOWORD(fixed->dwFileVersionLS));
            meta.version = buf;
        }
    }

    meta.company = query_string(L"CompanyName");
    return meta;
}

// ---------- 安全内存读取与跳转目标解析 ----------

bool is_readable_range(uint64_t addr, size_t len) noexcept
{
    if (addr == 0 || len == 0) return false;
    uint64_t cur = addr;
    const uint64_t end = addr + len;
    if (end < addr) return false;

    while (cur < end)
    {
        MEMORY_BASIC_INFORMATION mbi{};
        if (VirtualQuery(reinterpret_cast<LPCVOID>(cur), &mbi, sizeof(mbi)) != sizeof(mbi))
            return false;
        if (mbi.State != MEM_COMMIT) return false;
        const DWORD prot = mbi.Protect;
        if ((prot & PAGE_GUARD) != 0 || (prot & PAGE_NOACCESS) != 0) return false;
        const DWORD base_prot = prot & 0xFF;
        const bool readable =
            base_prot == PAGE_READONLY ||
            base_prot == PAGE_READWRITE ||
            base_prot == PAGE_WRITECOPY ||
            base_prot == PAGE_EXECUTE_READ ||
            base_prot == PAGE_EXECUTE_READWRITE ||
            base_prot == PAGE_EXECUTE_WRITECOPY;
        if (!readable) return false;

        const uint64_t region_end = reinterpret_cast<uint64_t>(mbi.BaseAddress) + mbi.RegionSize;
        if (region_end <= cur) return false;
        cur = region_end;
    }
    return true;
}

bool safe_read_self_memory(uint64_t addr, void* dst, size_t len) noexcept
{
    if (dst == nullptr || len == 0) return false;
    // 先用 VirtualQuery 过滤 PAGE_GUARD / PAGE_NOACCESS / 仅执行页(XOM),
    // 绝不误触安全软件/调试器埋设的 PAGE_GUARD 一次性保护位。
    if (!is_readable_range(addr, len)) return false;

    // 再通过内核态 ReadProcessMemory(GetCurrentProcess(), ...) 安全读取:
    // 即使存在极窄 TOCTOU 并发改权限/VirtualFree, 也只返回 FALSE,
    // 不抛出 0xC0000005(不会触发 crashdump VEH 也不会崩游戏);
    // 目标为当前进程伪句柄(-1), 不触发跨进程 EDR/ETW-Ti 告警。
    SIZE_T bytes_read = 0;
    const BOOL ok = ReadProcessMemory(
        GetCurrentProcess(),
        reinterpret_cast<LPCVOID>(static_cast<uintptr_t>(addr)),
        dst,
        len,
        &bytes_read);
    return ok != FALSE && bytes_read == len;
}

bool try_describe_in_module(uint64_t addr, std::string& out_desc)
{
    if (addr == 0) return false;
    HMODULE mod = nullptr;
    if (!GetModuleHandleExW(
            GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
            reinterpret_cast<LPCWSTR>(static_cast<uintptr_t>(addr)),
            &mod) ||
        mod == nullptr)
    {
        return false;
    }

    wchar_t path_buf[1024] = {};
    const DWORD n = GetModuleFileNameW(mod, path_buf, 1024);
    const std::string name = (n > 0 && n < 1024)
        ? to_utf8(basename_of(std::wstring(path_buf, n)))
        : std::string("unknown");
    const uint64_t base = reinterpret_cast<uint64_t>(mod);
    const uint64_t rva = (addr >= base) ? (addr - base) : 0;

    char rva_buf[32] = {};
    sprintf_s(rva_buf, "+0x%llX", static_cast<unsigned long long>(rva));
    out_desc = name + rva_buf;
    return true;
}

void resolve_tamper_target(uint64_t code_addr, const uint8_t* bytes, size_t len,
                           uint64_t& out_target, std::string& out_desc)
{
    out_target = 0;
    out_desc = "unknown";

    uint64_t target = 0;
    if (!decode_x64_jump_target(code_addr, bytes, len, target) || target == 0)
        return;

    out_target = target;
    if (try_describe_in_module(target, out_desc))
        return;

    // 常见情况: Cheat Engine / MinHook 将 E9 rel32 指向 2GB 内的匿名中继页(MEM_PRIVATE),
    // 中继页再以 FF 25 00 00 00 00 <abs64> 或 48 B8 <abs64> FF E0 跳进真正注入的 DLL。
    // 若第一跳不在任何模块内且地址可读, 追一跳尝试反查真正所属 DLL。
    uint8_t relay[16] = {};
    if (safe_read_self_memory(target, relay, sizeof(relay)))
    {
        uint64_t hop2 = 0;
        if (decode_x64_jump_target(target, relay, sizeof(relay), hop2) && hop2 != 0)
        {
            std::string hop2_desc;
            if (try_describe_in_module(hop2, hop2_desc))
            {
                out_target = hop2;
                out_desc = hop2_desc;
                return;
            }
        }
    }

    out_desc = format_hex64(target);
}

// ---------- 模块枚举(带元数据缓存) ----------

std::vector<ModuleEntry> enumerate_modules_with_cache(
    const std::wstring& game_dir,
    const std::wstring& windows_dir,
    std::unordered_map<std::wstring, CachedVersionMeta>& cache)
{
    HANDLE snap = INVALID_HANDLE_VALUE;
    for (int attempt = 0; attempt < kSnapshotRetryCount; ++attempt)
    {
        snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE, 0);
        if (snap != INVALID_HANDLE_VALUE) break;
        if (GetLastError() != ERROR_BAD_LENGTH) break;
        Sleep(kSnapshotRetryDelayMs);
    }
    if (snap == INVALID_HANDLE_VALUE) return {};

    struct RawModule
    {
        uint64_t base = 0;
        uint32_t size = 0;
        std::wstring path;
        std::wstring key;
    };

    std::vector<RawModule> raw_modules;
    std::unordered_set<std::wstring> seen_keys;

    MODULEENTRY32W me{};
    me.dwSize = sizeof(me);
    if (Module32FirstW(snap, &me))
    {
        do
        {
            RawModule rm;
            rm.base = reinterpret_cast<uint64_t>(me.modBaseAddr);
            rm.size = static_cast<uint32_t>(me.modBaseSize);
            rm.path = (me.szExePath[0] != L'\0') ? std::wstring(me.szExePath)
                                                 : std::wstring(me.szModule);
            rm.key = make_module_key(rm.base, rm.size, rm.path);
            if (!seen_keys.insert(rm.key).second) continue;
            raw_modules.push_back(std::move(rm));
        } while (Module32NextW(snap, &me));
    }
    // 立刻关闭 Toolhelp 快照句柄(释放 4 MB 临时映射区), 之后再做磁盘 PE 版本信息读取。
    CloseHandle(snap);

    std::vector<ModuleEntry> result;
    result.reserve(raw_modules.size());

    for (auto& rm : raw_modules)
    {
        ModuleEntry entry;
        entry.base = rm.base;
        entry.size = rm.size;
        entry.path = std::move(rm.path);
        entry.path_utf8 = to_utf8(entry.path);
        entry.category = classify_module(entry.path, game_dir, windows_dir, &entry.risk_reason);

        auto it = cache.find(rm.key);
        if (it != cache.end())
        {
            entry.version = it->second.version;
            entry.company = it->second.company;
        }
        else
        {
            CachedVersionMeta meta = read_pe_version_meta(entry.path);
            entry.version = meta.version;
            entry.company = meta.company;
            if (cache.size() >= kMaxMetadataCacheEntries) cache.clear();
            cache.emplace(std::move(rm.key), std::move(meta));
        }

        result.push_back(std::move(entry));
    }

    std::sort(result.begin(), result.end(), [](const ModuleEntry& a, const ModuleEntry& b) {
        const int ra = category_sort_rank(a.category);
        const int rb = category_sort_rank(b.category);
        if (ra != rb) return ra < rb;
        if (a.base != b.base) return a.base < b.base;
        return a.path < b.path;
    });

    return result;
}

void compute_counts(const std::vector<ModuleEntry>& modules, Summary& s)
{
    s.total = modules.size();
    s.sys_count = 0;
    s.game_count = 0;
    s.third_party_count = 0;
    s.risk_count = 0;
    for (const auto& m : modules)
    {
        switch (m.category)
        {
        case ModuleCategory::System:     ++s.sys_count; break;
        case ModuleCategory::Game:       ++s.game_count; break;
        case ModuleCategory::ThirdParty: ++s.third_party_count; break;
        case ModuleCategory::Risk:       ++s.risk_count; break;
        }
    }
}

void warn_risk_module(const ModuleEntry& m, std::unordered_set<std::wstring>& warned_paths)
{
    const std::wstring norm_key = make_module_key(0, 0, m.path);
    if (!warned_paths.insert(norm_key).second) return;

    const std::string fname = to_utf8(basename_of(m.path));
    const std::string reason = m.risk_reason.empty() ? std::string("known-risk") : m.risk_reason;

    console_set_color(LOG_YELLOW);
    log_line("[modules] [WRN] high-risk module detected: " + fname +
             " (reason=" + reason + ", base=" + format_hex64(m.base) +
             ", path=" + m.path_utf8 +
             ") — external speedhack/debugger hooks can deadlock Unity Boehm GC; prefer built-in SpeedHackMod");
    console_set_color(LOG_DEFAULT);

    const std::string flight_msg = fname + " (" + reason + ")";
    cesium::flight::record(cesium::flight::Category::Lifecycle,
                           cesium::flight::Level::Warn,
                           "risk_module",
                           flight_msg.c_str(),
                           m.base,
                           m.size);
}

void warn_hook_tamper(const HookTamperEvent& ev)
{
    console_set_color(LOG_YELLOW);
    log_line("[modules] [WRN] time API prologue modified: " + ev.api_name +
             " @ " + format_hex64(ev.address) + " -> " + ev.target_module +
             " — external time-hook tools can deadlock Unity Boehm GC; prefer built-in SpeedHackMod");
    console_set_color(LOG_DEFAULT);

    const std::string flight_msg = ev.api_name + " -> " + ev.target_module;
    cesium::flight::record(cesium::flight::Category::Hook,
                           cesium::flight::Level::Warn,
                           "time_hook_tamper",
                           flight_msg.c_str(),
                           ev.address,
                           ev.jump_target);
}

void init_time_hook_baselines_locked(MonitorState& st)
{
    st.hook_baselines.clear();
    st.pending_api_specs.clear();

    for (size_t i = 0; i < kTimeApiCount; ++i)
    {
        const ApiTargetSpec& spec = kTimeApiSpecs[i];
        HMODULE mod = GetModuleHandleW(spec.module_name);
        if (mod == nullptr)
        {
            st.pending_api_specs.push_back(i);
            continue;
        }
        FARPROC proc = GetProcAddress(mod, spec.export_name);
        if (proc == nullptr) continue;

        const uint64_t addr = reinterpret_cast<uint64_t>(proc);

        // 若多个导出转发到同一实际地址(如部分 Windows 版本下的 API-Set 转发), 合并名称避免重复告警。
        bool merged = false;
        for (auto& existing : st.hook_baselines)
        {
            if (existing.address == addr)
            {
                existing.api_name += " / ";
                existing.api_name += spec.display_name;
                merged = true;
                break;
            }
        }
        if (merged) continue;

        TimeHookBaseline b;
        if (capture_prologue_baseline(spec.display_name, addr, b))
        {
            st.hook_baselines.push_back(std::move(b));
        }
    }

    st.summary.monitored_hooks = st.hook_baselines.size();
}

void try_capture_pending_baselines_locked(MonitorState& st)
{
    if (st.pending_api_specs.empty()) return;

    std::vector<size_t> still_pending;
    for (size_t idx : st.pending_api_specs)
    {
        const ApiTargetSpec& spec = kTimeApiSpecs[idx];
        HMODULE mod = GetModuleHandleW(spec.module_name);
        if (mod == nullptr)
        {
            still_pending.push_back(idx);
            continue;
        }
        FARPROC proc = GetProcAddress(mod, spec.export_name);
        if (proc == nullptr) continue;

        const uint64_t addr = reinterpret_cast<uint64_t>(proc);
        bool merged = false;
        for (auto& existing : st.hook_baselines)
        {
            if (existing.address == addr)
            {
                existing.api_name += " / ";
                existing.api_name += spec.display_name;
                merged = true;
                break;
            }
        }
        if (merged) continue;

        TimeHookBaseline b;
        if (capture_prologue_baseline(spec.display_name, addr, b))
        {
            st.hook_baselines.push_back(std::move(b));
        }
    }
    st.pending_api_specs.swap(still_pending);
    st.summary.monitored_hooks = st.hook_baselines.size();
}

DWORD WINAPI monitor_thread(LPVOID)
{
    const std::wstring game_dir = get_exe_dir();
    const std::wstring windows_dir = get_windows_dir();
    const std::wstring log_path = cesium::log::modules_log_path(logs_dir());
    const std::string session = to_utf8(cesium::log::session_id());
    const uint32_t pid = static_cast<uint32_t>(GetCurrentProcessId());

    std::unordered_map<std::wstring, CachedVersionMeta> meta_cache;
    std::unordered_set<std::wstring> warned_risk_paths;

    // 1) 启动期全量快照
    std::vector<ModuleEntry> prev_modules = enumerate_modules_with_cache(game_dir, windows_dir, meta_cache);
    const std::string captured_at = format_local_timestamp();
    const bool written = write_snapshot_file(log_path, session, pid, prev_modules, captured_at);

    Summary snap_summary;
    {
        MonitorState& st = state();
        std::lock_guard<std::mutex> lock(st.mtx);
        st.current_modules = prev_modules;
        st.summary.ready = true;
        st.summary.log_path = log_path;
        compute_counts(prev_modules, st.summary);
        snap_summary = st.summary;
    }

    // 主日志仅打一行摘要(控制台不刷屏)
    {
        char buf[384] = {};
        sprintf_s(buf,
                  "[modules] snapshot: %zu loaded (sys %zu · game %zu · third-party %zu · risk %zu) -> %s%s",
                  snap_summary.total,
                  snap_summary.sys_count,
                  snap_summary.game_count,
                  snap_summary.third_party_count,
                  snap_summary.risk_count,
                  to_utf8(short_path(log_path)).c_str(),
                  written ? "" : " (write failed)");
        console_set_color(snap_summary.risk_count > 0 ? LOG_YELLOW : LOG_DIM);
        log_line(buf);
        console_set_color(LOG_DEFAULT);
    }

    for (const auto& m : prev_modules)
    {
        if (m.category == ModuleCategory::Risk)
        {
            warn_risk_module(m, warned_risk_paths);
        }
    }

    // 2) 运行期每 5 秒增量 diff + 7 个时间 API 只读篡改检测
    for (;;)
    {
        Sleep(kPollIntervalMs);

        std::vector<ModuleEntry> curr_modules = enumerate_modules_with_cache(game_dir, windows_dir, meta_cache);
        std::string event_batch;
        std::vector<ModuleEntry> newly_loaded_risk;

        if (!curr_modules.empty())
        {
            const ModuleDiff diff = diff_modules(prev_modules, curr_modules);
            if (!diff.loaded.empty() || !diff.unloaded.empty())
            {
                const std::string ts = format_local_timestamp();
                for (const auto& m : diff.loaded)
                {
                    event_batch += format_load_event_line(ts, m);
                    if (m.category == ModuleCategory::Risk) newly_loaded_risk.push_back(m);
                }
                for (const auto& m : diff.unloaded)
                {
                    event_batch += format_unload_event_line(ts, m);
                }

                MonitorState& st = state();
                std::lock_guard<std::mutex> lock(st.mtx);
                st.current_modules = curr_modules;
                compute_counts(curr_modules, st.summary);
                st.summary.loaded_events += diff.loaded.size();
                st.summary.unloaded_events += diff.unloaded.size();
            }
            prev_modules.swap(curr_modules);
        }

        // 时间 API 入口只读篡改检测
        std::vector<HookTamperEvent> new_tampers;
        {
            MonitorState& st = state();
            std::lock_guard<std::mutex> lock(st.mtx);
            try_capture_pending_baselines_locked(st);
            for (auto& b : st.hook_baselines)
            {
                HookTamperEvent ev;
                if (check_prologue_tamper(b, ev))
                {
                    st.tamper_events.push_back(ev);
                    st.summary.tampered_hooks = st.tamper_events.size();
                    new_tampers.push_back(std::move(ev));
                }
            }
        }

        for (const auto& ev : new_tampers)
        {
            event_batch += format_tamper_event_line(ev);
        }

        if (!event_batch.empty())
        {
            append_events_file(log_path, event_batch);
        }

        for (const auto& m : newly_loaded_risk)
        {
            warn_risk_module(m, warned_risk_paths);
        }
        for (const auto& ev : new_tampers)
        {
            warn_hook_tamper(ev);
        }
    }
}

} // namespace

// ---------- 公共接口与纯逻辑实现 ----------

const char* category_name(ModuleCategory cat) noexcept
{
    switch (cat)
    {
    case ModuleCategory::System:     return "sys";
    case ModuleCategory::Game:       return "game";
    case ModuleCategory::ThirdParty: return "third-party";
    case ModuleCategory::Risk:       return "risk";
    default:                         return "unknown";
    }
}

ModuleCategory classify_module(const std::wstring& path,
                               const std::wstring& game_dir,
                               const std::wstring& windows_dir,
                               std::string* out_risk_reason)
{
    if (out_risk_reason != nullptr) out_risk_reason->clear();

    const std::wstring fname = ascii_lower_w(basename_of(path));

    // 1) 高危注入/冲突名单(优先级最高, 即使放在游戏目录或系统目录也标 risk)
    if (fname == L"speedhack-x86_64.dll" || fname == L"speedhack-i386.dll")
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-speedhack";
        return ModuleCategory::Risk;
    }
    if (starts_with_w(fname, L"openspeedy") && ends_with_w(fname, L".dll"))
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "external-speedhack";
        return ModuleCategory::Risk;
    }
    if (fname == L"vehdebug-x86_64.dll" || fname == L"vehdebug-i386.dll")
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-vehdebug";
        return ModuleCategory::Risk;
    }
    if (fname == L"luaclient-x86_64.dll" || fname == L"luaclient-i386.dll")
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-luaclient";
        return ModuleCategory::Risk;
    }
    if ((starts_with_w(fname, L"ced3d9hook") ||
         starts_with_w(fname, L"ced3d10hook") ||
         starts_with_w(fname, L"ced3d11hook") ||
         starts_with_w(fname, L"d3dhook")) &&
        ends_with_w(fname, L".dll"))
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-d3dhook";
        return ModuleCategory::Risk;
    }
    if (starts_with_w(fname, L"monodatacollector") && ends_with_w(fname, L".dll"))
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-mono";
        return ModuleCategory::Risk;
    }
    if (starts_with_w(fname, L"dotnetdatacollector") && ends_with_w(fname, L".dll"))
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-dotnet";
        return ModuleCategory::Risk;
    }
    if (fname == L"allochook-x86_64.dll" || fname == L"allochook-i386.dll")
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-allochook";
        return ModuleCategory::Risk;
    }
    if (fname == L"winhook-x86_64.dll" || fname == L"winhook-i386.dll")
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-winhook";
        return ModuleCategory::Risk;
    }
    if (ends_with_w(fname, L".dll") && has_cheat_engine_dir_segment(path))
    {
        if (out_risk_reason != nullptr) *out_risk_reason = "cheat-engine-component";
        return ModuleCategory::Risk;
    }

    // 2) 游戏目录(含 AstralParty_ModLoader\ 与 *_Data\ 子树)
    if (path_in_dir(path, game_dir))
        return ModuleCategory::Game;

    // 3) 系统目录(%SystemRoot% 及其全部子目录)
    if (path_in_dir(path, windows_dir))
        return ModuleCategory::System;

    // 4) 其余全部归为第三方模块
    return ModuleCategory::ThirdParty;
}

ModuleDiff diff_modules(const std::vector<ModuleEntry>& prev,
                        const std::vector<ModuleEntry>& curr)
{
    ModuleDiff diff;

    std::unordered_set<std::wstring> prev_keys;
    prev_keys.reserve(prev.size());
    for (const auto& m : prev) prev_keys.insert(make_module_key(m.base, m.size, m.path));

    std::unordered_set<std::wstring> curr_keys;
    curr_keys.reserve(curr.size());
    for (const auto& m : curr) curr_keys.insert(make_module_key(m.base, m.size, m.path));

    for (const auto& m : curr)
    {
        if (prev_keys.find(make_module_key(m.base, m.size, m.path)) == prev_keys.end())
            diff.loaded.push_back(m);
    }
    for (const auto& m : prev)
    {
        if (curr_keys.find(make_module_key(m.base, m.size, m.path)) == curr_keys.end())
            diff.unloaded.push_back(m);
    }

    return diff;
}

bool decode_x64_jump_target(uint64_t code_addr, const uint8_t* bytes, size_t len,
                            uint64_t& out_target) noexcept
{
    out_target = 0;
    if (bytes == nullptr || len < 2) return false;

    // 1) E9 <rel32>: jmp rel32
    if (bytes[0] == 0xE9 && len >= 5)
    {
        int32_t rel = 0;
        std::memcpy(&rel, bytes + 1, sizeof(rel));
        out_target = static_cast<uint64_t>(static_cast<int64_t>(code_addr + 5) + static_cast<int64_t>(rel));
        return true;
    }

    // 2) EB <rel8>: jmp short rel8
    if (bytes[0] == 0xEB && len >= 2)
    {
        const int8_t rel = static_cast<int8_t>(bytes[1]);
        out_target = static_cast<uint64_t>(static_cast<int64_t>(code_addr + 2) + static_cast<int64_t>(rel));
        return true;
    }

    // 3) FF 25 <rel32>: jmp qword ptr [rip + rel32]
    if (bytes[0] == 0xFF && bytes[1] == 0x25 && len >= 6)
    {
        int32_t rel = 0;
        std::memcpy(&rel, bytes + 2, sizeof(rel));
        // 常见 14 字节远跳: FF 25 00 00 00 00 <abs64>
        if (rel == 0 && len >= 14)
        {
            uint64_t abs64 = 0;
            std::memcpy(&abs64, bytes + 6, sizeof(abs64));
            out_target = abs64;
            return true;
        }
        const uint64_t slot = static_cast<uint64_t>(static_cast<int64_t>(code_addr + 6) + static_cast<int64_t>(rel));
        uint64_t ptr = 0;
        if (safe_read_self_memory(slot, &ptr, sizeof(ptr)))
        {
            out_target = ptr;
            return true;
        }
        return false;
    }

    // 4) 48 B8 <abs64> FF E0 (mov rax, abs64; jmp rax)
    //    48 B8 <abs64> 50 C3 (mov rax, abs64; push rax; ret)
    if (len >= 12 && bytes[0] == 0x48 && bytes[1] == 0xB8 &&
        ((bytes[10] == 0xFF && bytes[11] == 0xE0) ||
         (bytes[10] == 0x50 && bytes[11] == 0xC3)))
    {
        uint64_t abs64 = 0;
        std::memcpy(&abs64, bytes + 2, sizeof(abs64));
        out_target = abs64;
        return true;
    }

    // 5) 49 BA <abs64> 41 FF E2 (mov r10, abs64; jmp r10)
    //    49 BB <abs64> 41 FF E3 (mov r11, abs64; jmp r11)
    if (len >= 13 && bytes[0] == 0x49 &&
        ((bytes[1] == 0xBA && bytes[10] == 0x41 && bytes[11] == 0xFF && bytes[12] == 0xE2) ||
         (bytes[1] == 0xBB && bytes[10] == 0x41 && bytes[11] == 0xFF && bytes[12] == 0xE3)))
    {
        uint64_t abs64 = 0;
        std::memcpy(&abs64, bytes + 2, sizeof(abs64));
        out_target = abs64;
        return true;
    }

    // 6) 68 <lo32> C7 44 24 04 <hi32> C3 (push lo32; mov [rsp+4], hi32; ret)
    if (len >= 14 && bytes[0] == 0x68 &&
        bytes[5] == 0xC7 && bytes[6] == 0x44 && bytes[7] == 0x24 && bytes[8] == 0x04 &&
        bytes[13] == 0xC3)
    {
        uint32_t lo = 0;
        uint32_t hi = 0;
        std::memcpy(&lo, bytes + 1, sizeof(lo));
        std::memcpy(&hi, bytes + 9, sizeof(hi));
        out_target = (static_cast<uint64_t>(hi) << 32) | static_cast<uint64_t>(lo);
        return true;
    }

    return false;
}

std::string describe_address_module(uint64_t addr)
{
    if (addr == 0) return "unknown";
    std::string desc;
    if (try_describe_in_module(addr, desc)) return desc;
    return format_hex64(addr);
}

bool capture_prologue_baseline(const std::string& api_name, uint64_t address,
                               TimeHookBaseline& out)
{
    out = TimeHookBaseline{};
    uint8_t buf[16] = {};
    if (!safe_read_self_memory(address, buf, sizeof(buf))) return false;
    out.api_name = api_name;
    out.address = address;
    std::memcpy(out.baseline, buf, sizeof(out.baseline));
    out.valid = true;
    out.tampered = false;
    return true;
}

bool check_prologue_tamper(TimeHookBaseline& baseline, HookTamperEvent& out_event)
{
    if (!baseline.valid || baseline.tampered) return false;

    uint8_t current[16] = {};
    if (!safe_read_self_memory(baseline.address, current, sizeof(current))) return false;

    if (std::memcmp(current, baseline.baseline, sizeof(current)) == 0)
        return false;

    baseline.tampered = true;

    out_event = HookTamperEvent{};
    out_event.api_name = baseline.api_name;
    out_event.address = baseline.address;
    std::memcpy(out_event.old_bytes, baseline.baseline, sizeof(out_event.old_bytes));
    std::memcpy(out_event.new_bytes, current, sizeof(out_event.new_bytes));
    out_event.detected_at = format_local_timestamp();
    resolve_tamper_target(baseline.address, current, sizeof(current),
                          out_event.jump_target, out_event.target_module);
    return true;
}

std::vector<ModuleEntry> capture_current_modules(const std::wstring& game_dir,
                                                 const std::wstring& windows_dir)
{
    std::unordered_map<std::wstring, CachedVersionMeta> cache;
    return enumerate_modules_with_cache(game_dir, windows_dir, cache);
}

namespace
{
bool write_file_with_av_retry(const std::wstring& path, DWORD access, DWORD creation,
                              const std::string& data)
{
    HANDLE h = INVALID_HANDLE_VALUE;
    for (int attempt = 0; attempt < kFileShareRetryCount; ++attempt)
    {
        h = CreateFileW(path.c_str(), access,
                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                        nullptr, creation, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (h != INVALID_HANDLE_VALUE) break;
        // 杀毒软件实时监控短暂占用新生成日志时可能返回 ERROR_SHARING_VIOLATION, 短重试即可
        if (GetLastError() != ERROR_SHARING_VIOLATION) break;
        Sleep(kFileShareRetryDelayMs);
    }
    if (h == INVALID_HANDLE_VALUE) return false;

    const char* ptr = data.data();
    size_t remaining = data.size();
    bool ok = true;
    while (remaining > 0)
    {
        const DWORD chunk = static_cast<DWORD>((std::min)(remaining, static_cast<size_t>(1024 * 1024)));
        DWORD written = 0;
        if (!WriteFile(h, ptr, chunk, &written, nullptr) || written == 0)
        {
            ok = false;
            break;
        }
        ptr += written;
        remaining -= written;
    }
    CloseHandle(h);
    return ok;
}
} // namespace

bool write_snapshot_file(const std::wstring& path,
                         const std::string& session,
                         uint32_t pid,
                         const std::vector<ModuleEntry>& modules,
                         const std::string& captured_at)
{
    if (path.empty()) return false;
    ensure_parent_dir(path);

    Summary counts;
    compute_counts(modules, counts);

    std::string out;
    out.reserve(modules.size() * 140 + 512);

    char header[512] = {};
    sprintf_s(header,
              "# CesiumLoader module snapshot | session=%s | pid=%u | captured=%s\r\n"
              "# total=%zu (sys=%zu, game=%zu, third-party=%zu, risk=%zu)\r\n"
              "[SNAPSHOT]\r\n"
              "category\tbase\tsize\tversion\tcompany\tpath\r\n",
              session.c_str(),
              static_cast<unsigned int>(pid),
              captured_at.c_str(),
              counts.total,
              counts.sys_count,
              counts.game_count,
              counts.third_party_count,
              counts.risk_count);
    out.append(header);

    for (const auto& m : modules)
    {
        out.append(category_name(m.category));
        out.push_back('\t');
        out.append(format_hex64(m.base));
        out.push_back('\t');
        out.append(format_hex32(m.size));
        out.push_back('\t');
        out.append(m.version.empty() ? "-" : m.version);
        out.push_back('\t');
        out.append(m.company.empty() ? "-" : m.company);
        out.push_back('\t');
        out.append(m.path_utf8.empty() ? to_utf8(m.path) : m.path_utf8);
        if (!m.risk_reason.empty())
        {
            out.append("\treason=");
            out.append(m.risk_reason);
        }
        out.append("\r\n");
    }

    out.append("\r\n[EVENTS]\r\n");
    return write_file_with_av_retry(path, GENERIC_WRITE, CREATE_ALWAYS, out);
}

bool append_events_file(const std::wstring& path, const std::string& lines_utf8)
{
    if (path.empty() || lines_utf8.empty()) return false;
    ensure_parent_dir(path);
    return write_file_with_av_retry(path, FILE_APPEND_DATA, OPEN_ALWAYS, lines_utf8);
}

std::string format_load_event_line(const std::string& timestamp, const ModuleEntry& entry)
{
    std::string line;
    line.reserve(256);
    line.push_back('[');
    line.append(timestamp);
    line.append("] +LOAD\t");
    line.append(category_name(entry.category));
    line.push_back('\t');
    line.append(format_hex64(entry.base));
    line.push_back('\t');
    line.append(format_hex32(entry.size));
    line.push_back('\t');
    line.append(entry.version.empty() ? "-" : entry.version);
    line.push_back('\t');
    line.append(entry.company.empty() ? "-" : entry.company);
    line.push_back('\t');
    line.append(entry.path_utf8.empty() ? to_utf8(entry.path) : entry.path_utf8);
    if (!entry.risk_reason.empty())
    {
        line.append("\treason=");
        line.append(entry.risk_reason);
    }
    line.append("\r\n");
    return line;
}

std::string format_unload_event_line(const std::string& timestamp, const ModuleEntry& entry)
{
    std::string line;
    line.reserve(256);
    line.push_back('[');
    line.append(timestamp);
    line.append("] -UNLOAD\t");
    line.append(category_name(entry.category));
    line.push_back('\t');
    line.append(format_hex64(entry.base));
    line.push_back('\t');
    line.append(format_hex32(entry.size));
    line.push_back('\t');
    line.append(entry.version.empty() ? "-" : entry.version);
    line.push_back('\t');
    line.append(entry.company.empty() ? "-" : entry.company);
    line.push_back('\t');
    line.append(entry.path_utf8.empty() ? to_utf8(entry.path) : entry.path_utf8);
    line.append("\r\n");
    return line;
}

std::string format_tamper_event_line(const HookTamperEvent& ev)
{
    std::string line;
    line.reserve(320);
    line.push_back('[');
    line.append(ev.detected_at);
    line.append("] !TAMPER\t");
    line.append(ev.api_name);
    line.push_back('\t');
    line.append(format_hex64(ev.address));
    line.append("\told=");
    line.append(format_bytes_hex(ev.old_bytes, sizeof(ev.old_bytes)));
    line.append("\tnew=");
    line.append(format_bytes_hex(ev.new_bytes, sizeof(ev.new_bytes)));
    line.append("\ttarget=");
    line.append(ev.target_module.empty() ? "unknown" : ev.target_module);
    line.append("\r\n");
    return line;
}

void start()
{
    if (InterlockedCompareExchange(&g_started, 1, 0) != 0) return;

    // 同步采集 7 个时间 API 入口 16 字节基线(此时刚完成 speedhack_init(), 耗时 < 10us, 无锁无 I/O)
    {
        MonitorState& st = state();
        std::lock_guard<std::mutex> lock(st.mtx);
        init_time_hook_baselines_locked(st);
    }

    // 初始提交 64 KB 栈, 保留默认 1 MB 虚拟地址空间, 兼顾低内存与 Win32 API 安全栈深。
    HANDLE h = CreateThread(nullptr, 64 * 1024, monitor_thread, nullptr, 0, nullptr);
    if (h != nullptr)
    {
        CloseHandle(h);
    }
    else
    {
        log_line("[modules] failed to spawn monitor thread (error " +
                 std::to_string(GetLastError()) + ")");
    }
}

Summary summary()
{
    MonitorState& st = state();
    std::lock_guard<std::mutex> lock(st.mtx);
    return st.summary;
}

std::vector<ModuleEntry> modules_snapshot()
{
    MonitorState& st = state();
    std::lock_guard<std::mutex> lock(st.mtx);
    return st.current_modules;
}

std::vector<HookTamperEvent> tamper_snapshot()
{
    MonitorState& st = state();
    std::lock_guard<std::mutex> lock(st.mtx);
    return st.tamper_events;
}

} // namespace cesium::module_monitor
