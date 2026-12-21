// fsredir.cpp - 文件 API 前缀重定向与多开 AssetBundles 缓存护盾(说明见 fsredir.h)
//
// 实现要点:
//   1. MinHook 是**进程级单例**(speedhack.cpp 的 speedhack_init() 可能先或后调用
//      MH_Initialize()), 因此 MH_ERROR_ALREADY_INITIALIZED 必须当成成功;
//      本模块**不**调用 MH_Uninitialize() —— 那是 speedhack 的所有权。
//   2. hook 里绝不能调用被 hook 的 API: 所有真实函数指针在安装时缓存到 Real_* 与 g_real_fs。
//   3. 双前缀重定向规则互不重叠: 规则 1 = profile (<LocalLow>\<company>\<product>),
//      规则 2 = Unity 下载临时目录 (<LocalLow>\Unity\Temp -> 同卷 .cesium-temp\pid_<pid>)。
//   4. 写打开时补建父目录(按命中的规则 dst_len 补建 target 之下的层级)。
//   5. 诊断日志有预算: profile 改写与 bundle 异常各用独立预算, 避免刷屏阻塞热路径。
//   6. AssetBundles 缓存护盾(见 bundle_cache_guard.h):
//      - 热缓存命中时 UnityPlayer.dll 会用 dwShareMode=0 原地 CREATE_ALWAYS 覆写 __info,
//        引发兄弟进程误判缓存未命中 -> 重下 -> 删共享目录 -> 其它进程 __data error 2 卡死 90%;
//      - 护盾将已有有效 __info + __data 的冗余写旁路至 NUL, __info 读补齐共享位与瞬时重试,
//        __data 只读收紧为 FILE_SHARE_READ(内核防删)并补 error 2 短重试, 多开态拦截完整包删除
//        以触发 Unity 原生 mem:/ 回退, 同时单开与坏包自愈完全放行。

#include "fsredir/fsredir.h"

#include "fsredir/bundle_cache_guard.h"
#include "platform/loader.h"

#include <MinHook.h>

#include <atomic>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <string>

namespace
{

using cesium::fsredir::BundlePathInfo;
using cesium::fsredir::BundlePathKind;
using cesium::fsredir::PeerRegistry;
using cesium::fsredir::RealFsApi;
using cesium::fsredir::ShieldStats;
using cesium::fsredir::UnityTempPlan;
using cesium::fsredir::default_real_fs_api;
using cesium::fsredir::dir_exists_real;
using cesium::fsredir::file_exists_min_size;
using cesium::fsredir::is_intact_bundle_entry;
using cesium::fsredir::parse_bundle_path;
using cesium::fsredir::prepare_unity_temp_plan;
using cesium::fsredir::remove_dir_recursive_safe;
using cesium::fsredir::should_suppress_entry_info_write;

// ---------- 重定向前缀(安装后只读, 可被任意线程并发读) ----------

constexpr size_t kMaxPrefixChars = 1024;

struct PrefixRule
{
    bool active = false;
    wchar_t src[kMaxPrefixChars] = {};        // source 原样(展示用)
    wchar_t src_lower[kMaxPrefixChars] = {};  // source 小写 + 统一反斜杠(匹配用)
    wchar_t dst[kMaxPrefixChars] = {};        // target 原样
    size_t src_len = 0;
    size_t dst_len = 0;
};

enum class RewriteKind
{
    None,
    Profile,
    UnityTemp,
};

struct RewriteResult
{
    RewriteKind kind = RewriteKind::None;
    size_t dst_len = 0;
};

PrefixRule g_profile_rule;
PrefixRule g_unity_temp_rule;
std::wstring g_unity_temp_dst_owned;

std::atomic<bool> g_hooks_installed{ false };
std::atomic<bool> g_profile_active{ false };
std::atomic<bool> g_bundle_shield{ false };
std::atomic<bool> g_temp_cleaned{ false };

PeerRegistry g_peers;
RealFsApi g_real_fs;

// 诊断计数
std::atomic<long> g_rewrites{ 0 };
std::atomic<long> g_open_failures{ 0 };
std::atomic<int> g_log_budget{ 60 };
std::atomic<long> g_failures{ 0 };
std::atomic<int> g_fail_budget{ 24 };

// bundle 缓存护盾专项计数
std::atomic<uint64_t> g_info_writes_suppressed{ 0 };
std::atomic<uint64_t> g_info_read_recovered{ 0 };
std::atomic<uint64_t> g_bundle_retries{ 0 };
std::atomic<uint64_t> g_bundle_recovered{ 0 };
std::atomic<uint64_t> g_intact_deletes_blocked{ 0 };
std::atomic<uint64_t> g_bundle_open_failures{ 0 };
std::atomic<uint64_t> g_unity_temp_rewrites{ 0 };
std::atomic<int> g_bundle_log_budget{ 24 };

// ---------- 真实函数 ----------

typedef HANDLE(WINAPI* Fn_CreateFileW)(LPCWSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE);
typedef BOOL(WINAPI* Fn_CreateDirectoryW)(LPCWSTR, LPSECURITY_ATTRIBUTES);
typedef BOOL(WINAPI* Fn_RemoveDirectoryW)(LPCWSTR);
typedef BOOL(WINAPI* Fn_DeleteFileW)(LPCWSTR);
typedef DWORD(WINAPI* Fn_GetFileAttributesW)(LPCWSTR);
typedef BOOL(WINAPI* Fn_GetFileAttributesExW)(LPCWSTR, GET_FILEEX_INFO_LEVELS, LPVOID);
typedef HANDLE(WINAPI* Fn_FindFirstFileW)(LPCWSTR, LPWIN32_FIND_DATAW);
typedef HANDLE(WINAPI* Fn_FindFirstFileExW)(LPCWSTR, FINDEX_INFO_LEVELS, LPVOID, FINDEX_SEARCH_OPS, LPVOID, DWORD);
typedef BOOL(WINAPI* Fn_MoveFileW)(LPCWSTR, LPCWSTR);
typedef BOOL(WINAPI* Fn_MoveFileExW)(LPCWSTR, LPCWSTR, DWORD);
typedef BOOL(WINAPI* Fn_CopyFileW)(LPCWSTR, LPCWSTR, BOOL);
typedef BOOL(WINAPI* Fn_CopyFileExW)(LPCWSTR, LPCWSTR, LPPROGRESS_ROUTINE, LPVOID, LPBOOL, DWORD);
typedef BOOL(WINAPI* Fn_ReplaceFileW)(LPCWSTR, LPCWSTR, LPCWSTR, DWORD, LPVOID, LPVOID);
typedef BOOL(WINAPI* Fn_SetFileAttributesW)(LPCWSTR, DWORD);

Fn_CreateFileW Real_CreateFileW = nullptr;
Fn_CreateDirectoryW Real_CreateDirectoryW = nullptr;
Fn_RemoveDirectoryW Real_RemoveDirectoryW = nullptr;
Fn_DeleteFileW Real_DeleteFileW = nullptr;
Fn_GetFileAttributesW Real_GetFileAttributesW = nullptr;
Fn_GetFileAttributesExW Real_GetFileAttributesExW = nullptr;
Fn_FindFirstFileW Real_FindFirstFileW = nullptr;
Fn_FindFirstFileExW Real_FindFirstFileExW = nullptr;
Fn_MoveFileW Real_MoveFileW = nullptr;
Fn_MoveFileExW Real_MoveFileExW = nullptr;
Fn_CopyFileW Real_CopyFileW = nullptr;
Fn_CopyFileExW Real_CopyFileExW = nullptr;
Fn_ReplaceFileW Real_ReplaceFileW = nullptr;
Fn_SetFileAttributesW Real_SetFileAttributesW = nullptr;

// ---------- 工具 ----------

std::string to_utf8(const wchar_t* p, size_t len)
{
    if (!p || len == 0) return "";
    const int n = WideCharToMultiByte(CP_UTF8, 0, p, static_cast<int>(len), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return "";
    std::string s(static_cast<size_t>(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, p, static_cast<int>(len), s.data(), n, nullptr, nullptr);
    return s;
}

std::string to_utf8_cstr(const wchar_t* p)
{
    return p ? to_utf8(p, std::wcslen(p)) : "";
}

inline wchar_t norm_lower(wchar_t c) noexcept
{
    return (c >= L'A' && c <= L'Z') ? static_cast<wchar_t>(c + (L'a' - L'A')) : c;
}

inline wchar_t norm_sep(wchar_t c) noexcept
{
    return c == L'/' ? L'\\' : c;
}

std::wstring trim_trailing_seps(const std::wstring& s)
{
    std::wstring r = s;
    while (r.size() > 3 && (r.back() == L'\\' || r.back() == L'/')) r.pop_back();
    return r;
}

bool init_prefix_rule(PrefixRule& rule, const std::wstring& src_in, const std::wstring& dst_in)
{
    rule = PrefixRule{};
    const std::wstring src = trim_trailing_seps(src_in);
    const std::wstring dst = trim_trailing_seps(dst_in);
    if (src.empty() || dst.empty()) return false;
    if (src.size() >= kMaxPrefixChars || dst.size() >= kMaxPrefixChars) return false;

    wcscpy_s(rule.src, kMaxPrefixChars, src.c_str());
    wcscpy_s(rule.dst, kMaxPrefixChars, dst.c_str());
    rule.src_len = src.size();
    rule.dst_len = dst.size();
    for (size_t i = 0; i < rule.src_len; ++i) rule.src_lower[i] = norm_sep(norm_lower(src[i]));
    rule.src_lower[rule.src_len] = 0;
    rule.active = true;
    return true;
}

bool match_rule(const PrefixRule& rule, const wchar_t* p, size_t len, const wchar_t* keep, std::wstring& out)
{
    if (!rule.active || len < rule.src_len) return false;
    for (size_t i = 0; i < rule.src_len; ++i)
    {
        if (norm_sep(norm_lower(p[i])) != rule.src_lower[i]) return false;
    }
    if (len > rule.src_len && p[rule.src_len] != L'\\' && p[rule.src_len] != L'/') return false;

    out.clear();
    if (keep) out.append(keep);
    out.append(rule.dst, rule.dst_len);
    out.append(p + rule.src_len, len - rule.src_len);
    return true;
}

// 双前缀改写: 依次尝试 Profile 规则与 Unity\Temp 规则(二者路径正交, 互不重叠)。
RewriteResult rewrite_path(const wchar_t* in, std::wstring& out)
{
    if (!g_hooks_installed.load(std::memory_order_acquire) || !in || !*in) return {};
    if (!g_profile_rule.active && !g_unity_temp_rule.active) return {};

    const wchar_t* p = in;
    const wchar_t* keep = nullptr;   // 长路径前缀原样保留

    if (p[0] == L'\\' && p[1] == L'\\' && p[2] == L'?' && p[3] == L'\\')
    {
        // \\?\UNC\... 是网络路径, 不在重定向范围(不能只看 p[4]=='U', 否则会误杀 \\?\U:\ 盘符!)
        if (_wcsnicmp(p + 4, L"UNC\\", 4) == 0) return {};
        keep = L"\\\\?\\";
        p += 4;
    }
    else if (p[0] == L'\\' && p[1] == L'?' && p[2] == L'?' && p[3] == L'\\')
    {
        keep = L"\\??\\";
        p += 4;
    }

    // 只处理 "X:\..." 形式的绝对路径
    if (!p[0] || p[1] != L':') return {};

    const size_t len = std::wcslen(p);
    if (match_rule(g_profile_rule, p, len, keep, out))
        return { RewriteKind::Profile, g_profile_rule.dst_len };
    if (match_rule(g_unity_temp_rule, p, len, keep, out))
        return { RewriteKind::UnityTemp, g_unity_temp_rule.dst_len };
    return {};
}

void note(const char* api, const std::wstring& path, const char* suffix = "")
{
    const long total = g_rewrites.fetch_add(1, std::memory_order_relaxed) + 1;

    if (g_log_budget.load(std::memory_order_relaxed) > 0)
    {
        if (g_log_budget.fetch_sub(1, std::memory_order_relaxed) > 0)
        {
            std::string line = std::string("[fsredir] ") + api + " -> " + to_utf8(path.c_str(), path.size());
            line += suffix;
            log_line(line);
            return;
        }
        g_log_budget.fetch_add(1, std::memory_order_relaxed);   // 抢输了, 还回去
        return;
    }

    if (total % 1000 == 0)
    {
        log_line("[fsredir] " + std::to_string(total) + " path rewrites so far (" +
                 std::to_string(g_open_failures.load(std::memory_order_relaxed)) + " failed opens, " +
                 std::to_string(g_info_writes_suppressed.load(std::memory_order_relaxed)) + " info writes suppressed, " +
                 std::to_string(g_intact_deletes_blocked.load(std::memory_order_relaxed)) + " intact deletes blocked)");
    }
}

void note_failure(const char* api, const std::wstring& path, DWORD error)
{
    g_failures.fetch_add(1, std::memory_order_relaxed);

    if (g_fail_budget.load(std::memory_order_relaxed) <= 0) return;
    if (g_fail_budget.fetch_sub(1, std::memory_order_relaxed) <= 0)
    {
        g_fail_budget.fetch_add(1, std::memory_order_relaxed);
        return;
    }

    log_line(std::string("[fsredir] ") + api + " failed (error " + std::to_string(error) + ") -> " +
             to_utf8(path.c_str(), path.size()));
}

void note_bundle(const std::string& detail, const wchar_t* path)
{
    if (g_bundle_log_budget.load(std::memory_order_relaxed) <= 0) return;
    if (g_bundle_log_budget.fetch_sub(1, std::memory_order_relaxed) <= 0)
    {
        g_bundle_log_budget.fetch_add(1, std::memory_order_relaxed);
        return;
    }
    log_line(std::string("[fsredir] bundle ") + detail + " -> " + to_utf8_cstr(path));
}

// 写打开时补建父目录(只补 target 之下的层级)
thread_local std::wstring tl_last_parent;
thread_local bool tl_has_last_parent = false;

void invalidate_parent_cache()
{
    tl_has_last_parent = false;
    tl_last_parent.clear();
}

// 保存并恢复线程 GetLastError(): hook 内写日志(spdlog/WriteFile/控制台)会覆盖 LastError,
// 导致调用方拿不到真实的失败码或成功态的 ERROR_ALREADY_EXISTS。
struct LastErrorGuard
{
    DWORD saved;
    explicit LastErrorGuard(DWORD err) noexcept : saved(err) {}
    ~LastErrorGuard() noexcept { SetLastError(saved); }
    LastErrorGuard(const LastErrorGuard&) = delete;
    LastErrorGuard& operator=(const LastErrorGuard&) = delete;
};

void ensure_parent_dir(const std::wstring& path, size_t rule_dst_len)
{
    const size_t prefix_len =
        (path.size() >= 4 && ((path[0] == L'\\' && path[1] == L'\\' && path[2] == L'?' && path[3] == L'\\') ||
                              (path[0] == L'\\' && path[1] == L'?' && path[2] == L'?' && path[3] == L'\\')))
            ? 4u
            : 0u;
    const size_t dst_end = prefix_len + rule_dst_len;

    const size_t slash = path.find_last_of(L"\\/");
    if (slash == std::wstring::npos || slash <= dst_end) return;

    const std::wstring parent = path.substr(0, slash);
    if (tl_has_last_parent && parent == tl_last_parent) return;
    tl_last_parent = parent;
    tl_has_last_parent = true;

    for (size_t i = dst_end + 1; i <= parent.size(); ++i)
    {
        if (i != parent.size() && parent[i] != L'\\' && parent[i] != L'/') continue;
        const std::wstring sub = parent.substr(0, i);
        if (Real_CreateDirectoryW) Real_CreateDirectoryW(sub.c_str(), nullptr);
    }
}

bool wants_write(DWORD access, DWORD disposition) noexcept
{
    constexpr DWORD kWriteAccess = GENERIC_WRITE | FILE_WRITE_DATA | FILE_APPEND_DATA | FILE_WRITE_EA |
                                   FILE_WRITE_ATTRIBUTES | WRITE_DAC | WRITE_OWNER;
    if (access & kWriteAccess) return true;
    return disposition == CREATE_ALWAYS || disposition == CREATE_NEW || disposition == OPEN_ALWAYS ||
           disposition == TRUNCATE_EXISTING;
}

// 内容写/截断判定: 仅针对实际写数据或创建/截断文件; 放过纯属性操作(例如 OPEN_EXISTING + FILE_WRITE_ATTRIBUTES
// 供 SetFileTime 使用), 避免将纯元数据句柄错误重定向到 NUL 设备。
bool wants_content_write(DWORD access, DWORD disposition) noexcept
{
    constexpr DWORD kDataWriteAccess = GENERIC_WRITE | FILE_WRITE_DATA | FILE_APPEND_DATA;
    if (access & kDataWriteAccess) return true;
    return disposition == CREATE_ALWAYS || disposition == CREATE_NEW || disposition == OPEN_ALWAYS ||
           disposition == TRUNCATE_EXISTING;
}

HANDLE open_nul_write()
{
    return Real_CreateFileW(L"NUL", GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                            nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
}

bool should_block_bundle_delete(const wchar_t* target, const char* api)
{
    if (!g_bundle_shield.load(std::memory_order_acquire) || !target || !*target) return false;
    const BundlePathInfo bp = parse_bundle_path(target);
    if (bp.kind != BundlePathKind::EntryData &&
        bp.kind != BundlePathKind::EntryInfo &&
        bp.kind != BundlePathKind::EntryDir)
        return false;
    if (bp.bundle_root_len == 0 || bp.entry_dir_len == 0) return false;

    const std::wstring bundle_root(target, bp.bundle_root_len);
    if (!g_peers.has_other_live_peers(bundle_root, g_real_fs)) return false;

    const std::wstring entry_dir(target, bp.entry_dir_len);
    if (!is_intact_bundle_entry(entry_dir, g_real_fs)) return false;

    g_intact_deletes_blocked.fetch_add(1, std::memory_order_relaxed);
    note_bundle(std::string(api) + " blocked intact cached bundle (peer active)", target);
    return true;
}

// ---------- hook ----------

HANDLE WINAPI Hook_CreateFileW(LPCWSTR name, DWORD access, DWORD share, LPSECURITY_ATTRIBUTES sa,
                               DWORD disposition, DWORD flags, HANDLE tmpl)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    const bool rewritten = (rw.kind != RewriteKind::None);
    const wchar_t* target = rewritten ? path.c_str() : name;

    const bool shield = g_bundle_shield.load(std::memory_order_acquire);
    const BundlePathInfo bp = shield ? parse_bundle_path(target) : BundlePathInfo{};
    const bool has_bundle_rule = (bp.kind == BundlePathKind::EntryData ||
                                  bp.kind == BundlePathKind::EntryInfo ||
                                  bp.kind == BundlePathKind::RootInfo);

    // 不在重定向范围、也不是受护盾保护的 AssetBundles 文件: 零额外分配直接放行。
    if (!rewritten && !has_bundle_rule)
        return Real_CreateFileW(name, access, share, sa, disposition, flags, tmpl);

    const bool write_intent = wants_write(access, disposition);
    const bool content_write = wants_content_write(access, disposition);
    if (rewritten && write_intent) ensure_parent_dir(path, rw.dst_len);

    if (has_bundle_rule)
    {
        // --- 1. EntryInfo (AssetBundles\<outer>\<hash32>\__info) ---
        if (bp.kind == BundlePathKind::EntryInfo)
        {
            if (content_write)
            {
                // 热缓存命中时 Unity 会原地截断覆写 __info 刷新时间戳(且忽略返回值):
                // 已有有效 __info + __data 时重定向至 NUL, 彻底切断独占写锁与 0 字节窗口。
                if (disposition != CREATE_NEW && should_suppress_entry_info_write(target, bp, g_real_fs, &g_peers))
                {
                    HANDLE nul = open_nul_write();
                    if (nul != INVALID_HANDLE_VALUE)
                    {
                        g_info_writes_suppressed.fetch_add(1, std::memory_order_relaxed);
                        return nul;
                    }
                }

                // 新下载首次落盘(或坏 __info 重写): 放宽共享位为 FILE_SHARE_READ 并做瞬时重试
                const DWORD eff_share = share | FILE_SHARE_READ;
                HANDLE h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                DWORD err = GetLastError();
                if (h == INVALID_HANDLE_VALUE &&
                    (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED))
                {
                    constexpr int kMaxInfoRetries = 5;
                    for (int attempt = 0; attempt < kMaxInfoRetries && h == INVALID_HANDLE_VALUE; ++attempt)
                    {
                        Sleep(static_cast<DWORD>(20 * (attempt + 1)));   // 20/40/60/80/100 ms
                        if (disposition != CREATE_NEW && should_suppress_entry_info_write(target, bp, g_real_fs, &g_peers))
                        {
                            HANDLE nul = open_nul_write();
                            if (nul != INVALID_HANDLE_VALUE)
                            {
                                g_info_writes_suppressed.fetch_add(1, std::memory_order_relaxed);
                                return nul;
                            }
                        }
                        h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                        err = GetLastError();
                        if (err != ERROR_SHARING_VIOLATION && err != ERROR_ACCESS_DENIED) break;
                    }
                }
                LastErrorGuard err_guard(err);
                if (h == INVALID_HANDLE_VALUE)
                {
                    g_open_failures.fetch_add(1, std::memory_order_relaxed);
                    note_bundle("CreateFileW __info write failed (error " + std::to_string(err) + ")", target);
                }
                return h;
            }
            else
            {
                // 读 __info: 原版 Unity 只传 FILE_SHARE_READ(1), 补齐 WRITE|DELETE 避免被对端写打断
                const DWORD eff_share = share | FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE;
                HANDLE h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                DWORD err = GetLastError();
                if (h == INVALID_HANDLE_VALUE)
                {
                    bool should_retry = (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED);
                    if (!should_retry && err == ERROR_FILE_NOT_FOUND && bp.entry_dir_len > 0)
                    {
                        // 仅当兄弟 __data 已存在(另一进程刚 MoveCacheFile 完、尚未写完 __info)时重试 error 2;
                        // 真未缓存(无 __data)时 0 次重试立即返回, 不拖慢热更。
                        std::wstring data_path(target, bp.entry_dir_len);
                        data_path.append(L"\\__data");
                        should_retry = file_exists_min_size(data_path.c_str(), 16, g_real_fs);
                    }
                    if (should_retry)
                    {
                        constexpr int kMaxInfoRetries = 5;
                        int attempt = 0;
                        while (h == INVALID_HANDLE_VALUE && attempt < kMaxInfoRetries)
                        {
                            Sleep(static_cast<DWORD>(20 * (attempt + 1)));   // 20/40/60/80/100 ms
                            h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                            err = GetLastError();
                            ++attempt;
                            if (h != INVALID_HANDLE_VALUE) break;
                            if (err != ERROR_SHARING_VIOLATION && err != ERROR_ACCESS_DENIED &&
                                err != ERROR_FILE_NOT_FOUND)
                                break;
                        }
                        if (h != INVALID_HANDLE_VALUE)
                        {
                            g_info_read_recovered.fetch_add(1, std::memory_order_relaxed);
                            LastErrorGuard err_guard(err);
                            note_bundle("CreateFileW __info read recovered (attempts " +
                                        std::to_string(attempt + 1) + ")", target);
                            return h;
                        }
                    }
                }
                SetLastError(err);
                return h;
            }
        }

        // --- 2. RootInfo (AssetBundles\__info) ---
        if (bp.kind == BundlePathKind::RootInfo)
        {
            if (content_write)
            {
                if (disposition != CREATE_NEW && bp.bundle_root_len > 0 &&
                    file_exists_min_size(target, 8, g_real_fs))
                {
                    const std::wstring root(target, bp.bundle_root_len);
                    if (g_peers.has_other_live_peers(root, g_real_fs))
                    {
                        HANDLE nul = open_nul_write();
                        if (nul != INVALID_HANDLE_VALUE)
                        {
                            g_info_writes_suppressed.fetch_add(1, std::memory_order_relaxed);
                            return nul;
                        }
                    }
                }
                const DWORD eff_share = share | FILE_SHARE_READ;
                HANDLE h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                DWORD err = GetLastError();
                if (h == INVALID_HANDLE_VALUE &&
                    (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED))
                {
                    for (int attempt = 0; attempt < 5 && h == INVALID_HANDLE_VALUE; ++attempt)
                    {
                        Sleep(static_cast<DWORD>(20 * (attempt + 1)));
                        h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                        err = GetLastError();
                        if (err != ERROR_SHARING_VIOLATION && err != ERROR_ACCESS_DENIED) break;
                    }
                }
                SetLastError(err);
                return h;
            }
            else
            {
                const DWORD eff_share = share | FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE;
                HANDLE h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                DWORD err = GetLastError();
                if (h == INVALID_HANDLE_VALUE &&
                    (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED))
                {
                    int attempt = 0;
                    while (h == INVALID_HANDLE_VALUE && attempt < 5)
                    {
                        Sleep(static_cast<DWORD>(20 * (attempt + 1)));
                        h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                        err = GetLastError();
                        ++attempt;
                        if (err != ERROR_SHARING_VIOLATION && err != ERROR_ACCESS_DENIED) break;
                    }
                    if (h != INVALID_HANDLE_VALUE)
                        g_info_read_recovered.fetch_add(1, std::memory_order_relaxed);
                }
                SetLastError(err);
                return h;
            }
        }

        // --- 3. EntryData (AssetBundles\<outer>\<hash32>\__data) ---
        if (bp.kind == BundlePathKind::EntryData)
        {
            const bool is_read_only = !write_intent &&
                                      ((access & DELETE) == 0) &&
                                      ((flags & FILE_FLAG_DELETE_ON_CLOSE) == 0);
            const bool is_data_read = is_read_only && ((access & (GENERIC_READ | FILE_READ_DATA)) != 0);
            // 原版 AsyncReadManager 以 dwShareMode=7(含 DELETE|WRITE)打开 __data,
            // 导致他进程 DeleteFileW 能直接删穿正在读取的包。收紧为 FILE_SHARE_READ 后,
            // 无限多进程可并行只读, 但内核级拒绝读取期间被删除或覆写。
            const DWORD eff_share = is_data_read ? FILE_SHARE_READ : share;

            HANDLE h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
            DWORD err = GetLastError();

            bool can_retry = false;
            bool retry_not_found = false;
            if (h == INVALID_HANDLE_VALUE)
            {
                if (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED)
                {
                    can_retry = true;
                }
                else if (is_data_read &&
                         (err == ERROR_FILE_NOT_FOUND || err == ERROR_PATH_NOT_FOUND) &&
                         bp.outer_dir_len > 0)
                {
                    const std::wstring outer_dir(target, bp.outer_dir_len);
                    if (dir_exists_real(outer_dir.c_str(), g_real_fs))
                    {
                        can_retry = true;
                        retry_not_found = true;
                    }
                }
            }

            if (can_retry)
            {
                constexpr int kMaxRetries = 5;
                int attempt = 0;
                while (h == INVALID_HANDLE_VALUE && attempt < kMaxRetries)
                {
                    const DWORD backoff = retry_not_found
                                              ? static_cast<DWORD>(40 + attempt * 20)   // 40/60/80/100/120 ms
                                              : static_cast<DWORD>(80 + attempt * 40);  // 80/120/160/200/240 ms
                    Sleep(backoff);
                    h = Real_CreateFileW(target, access, eff_share, sa, disposition, flags, tmpl);
                    err = GetLastError();
                    ++attempt;
                    g_bundle_retries.fetch_add(1, std::memory_order_relaxed);
                    if (h != INVALID_HANDLE_VALUE) break;
                    const bool retryable_now =
                        (err == ERROR_SHARING_VIOLATION || err == ERROR_ACCESS_DENIED) ||
                        (retry_not_found && (err == ERROR_FILE_NOT_FOUND || err == ERROR_PATH_NOT_FOUND));
                    if (!retryable_now) break;
                }
                LastErrorGuard err_guard(err);
                if (h == INVALID_HANDLE_VALUE)
                {
                    g_bundle_open_failures.fetch_add(1, std::memory_order_relaxed);
                    g_open_failures.fetch_add(1, std::memory_order_relaxed);
                    g_failures.fetch_add(1, std::memory_order_relaxed);
                    note_bundle("CreateFileW failed (error " + std::to_string(err) + ", attempts " +
                                std::to_string(attempt + 1) + ")", target);
                }
                else
                {
                    g_bundle_recovered.fetch_add(1, std::memory_order_relaxed);
                    note_bundle("CreateFileW recovered (attempts " + std::to_string(attempt + 1) + ")", target);
                    if (rw.kind == RewriteKind::Profile) note("CreateFileW", path);
                }
                return h;
            }

            LastErrorGuard err_guard(err);
            if (h == INVALID_HANDLE_VALUE)
            {
                g_bundle_open_failures.fetch_add(1, std::memory_order_relaxed);
                g_open_failures.fetch_add(1, std::memory_order_relaxed);
                note_bundle("CreateFileW failed (error " + std::to_string(err) + ", attempts 1)", target);
            }
            else if (rw.kind == RewriteKind::Profile)
            {
                note("CreateFileW", path);
            }
            return h;
        }
    }

    // 普通前缀重定向路径 (Profile 或 UnityTemp)
    HANDLE h = Real_CreateFileW(target, access, share, sa, disposition, flags, tmpl);
    DWORD err = GetLastError();
    LastErrorGuard err_guard(err);
    if (rw.kind == RewriteKind::Profile)
    {
        if (h == INVALID_HANDLE_VALUE)
        {
            g_open_failures.fetch_add(1, std::memory_order_relaxed);
            note_failure("CreateFileW", path, err);
        }
        else
        {
            note("CreateFileW", path);
        }
    }
    else if (rw.kind == RewriteKind::UnityTemp)
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return h;
}

// 目录探测类 API 的"正常失败"(不存在 / 已存在)不记 —— 游戏每帧都在试。
bool benign_probe_error(DWORD error) noexcept
{
    return error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND ||
           error == ERROR_ALREADY_EXISTS || error == ERROR_DIR_NOT_EMPTY ||
           error == ERROR_ACCESS_DENIED;
}

BOOL WINAPI Hook_CreateDirectoryW(LPCWSTR name, LPSECURITY_ATTRIBUTES sa)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    if (rw.kind == RewriteKind::None) return Real_CreateDirectoryW(name, sa);

    const BOOL ok = Real_CreateDirectoryW(path.c_str(), sa);
    LastErrorGuard err_guard(GetLastError());
    if (rw.kind == RewriteKind::Profile)
    {
        if (ok) note("CreateDirectoryW", path);
        else if (!benign_probe_error(err_guard.saved)) note_failure("CreateDirectoryW", path, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

BOOL WINAPI Hook_RemoveDirectoryW(LPCWSTR name)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    const wchar_t* target = (rw.kind != RewriteKind::None) ? path.c_str() : name;

    if (should_block_bundle_delete(target, "RemoveDirectoryW"))
    {
        SetLastError(ERROR_SHARING_VIOLATION);
        return FALSE;
    }

    if (rw.kind == RewriteKind::None) return Real_RemoveDirectoryW(name);

    const BOOL ok = Real_RemoveDirectoryW(path.c_str());
    LastErrorGuard err_guard(GetLastError());
    if (ok)
    {
        invalidate_parent_cache();
        if (rw.kind == RewriteKind::Profile) note("RemoveDirectoryW", path);
        else g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    else if (rw.kind == RewriteKind::Profile)
    {
        if (!benign_probe_error(err_guard.saved)) note_failure("RemoveDirectoryW", path, err_guard.saved);
    }
    return ok;
}

BOOL WINAPI Hook_DeleteFileW(LPCWSTR name)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    const wchar_t* target = (rw.kind != RewriteKind::None) ? path.c_str() : name;

    if (should_block_bundle_delete(target, "DeleteFileW"))
    {
        SetLastError(ERROR_SHARING_VIOLATION);
        return FALSE;
    }

    if (rw.kind == RewriteKind::None) return Real_DeleteFileW(name);

    const BOOL ok = Real_DeleteFileW(path.c_str());
    LastErrorGuard err_guard(GetLastError());
    if (rw.kind == RewriteKind::Profile)
    {
        if (ok) note("DeleteFileW", path);
        else if (!benign_probe_error(err_guard.saved)) note_failure("DeleteFileW", path, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

DWORD WINAPI Hook_GetFileAttributesW(LPCWSTR name)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    if (rw.kind == RewriteKind::None) return Real_GetFileAttributesW(name);
    return Real_GetFileAttributesW(path.c_str());
}

BOOL WINAPI Hook_GetFileAttributesExW(LPCWSTR name, GET_FILEEX_INFO_LEVELS level, LPVOID info)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    if (rw.kind == RewriteKind::None) return Real_GetFileAttributesExW(name, level, info);
    return Real_GetFileAttributesExW(path.c_str(), level, info);
}

BOOL WINAPI Hook_SetFileAttributesW(LPCWSTR name, DWORD attributes)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(name, path);
    const wchar_t* target = (rw.kind != RewriteKind::None) ? path.c_str() : name;

    if (g_bundle_shield.load(std::memory_order_acquire))
    {
        const BundlePathInfo bp = parse_bundle_path(target);
        if (bp.kind == BundlePathKind::EntryInfo &&
            should_suppress_entry_info_write(target, bp, g_real_fs, &g_peers))
        {
            SetLastError(ERROR_SUCCESS);
            return TRUE;
        }
        if (bp.kind == BundlePathKind::RootInfo && bp.bundle_root_len > 0 &&
            file_exists_min_size(target, 8, g_real_fs) &&
            g_peers.has_other_live_peers(std::wstring(target, bp.bundle_root_len), g_real_fs))
        {
            SetLastError(ERROR_SUCCESS);
            return TRUE;
        }
    }

    if (rw.kind == RewriteKind::None) return Real_SetFileAttributesW(name, attributes);

    const BOOL ok = Real_SetFileAttributesW(path.c_str(), attributes);
    LastErrorGuard err_guard(GetLastError());
    if (rw.kind == RewriteKind::Profile && !ok)
    {
        if (!benign_probe_error(err_guard.saved)) note_failure("SetFileAttributesW", path, err_guard.saved);
    }
    else if (rw.kind == RewriteKind::UnityTemp)
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

HANDLE WINAPI Hook_FindFirstFileW(LPCWSTR spec, LPWIN32_FIND_DATAW data)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(spec, path);
    if (rw.kind == RewriteKind::None) return Real_FindFirstFileW(spec, data);
    return Real_FindFirstFileW(path.c_str(), data);
}

HANDLE WINAPI Hook_FindFirstFileExW(LPCWSTR spec, FINDEX_INFO_LEVELS level, LPVOID data,
                                   FINDEX_SEARCH_OPS search, LPVOID filter, DWORD flags)
{
    std::wstring path;
    const RewriteResult rw = rewrite_path(spec, path);
    if (rw.kind == RewriteKind::None) return Real_FindFirstFileExW(spec, level, data, search, filter, flags);
    return Real_FindFirstFileExW(path.c_str(), level, data, search, filter, flags);
}

BOOL WINAPI Hook_MoveFileW(LPCWSTR from, LPCWSTR to)
{
    std::wstring a, b;
    const RewriteResult ra = rewrite_path(from, a);
    const RewriteResult rb = rewrite_path(to, b);
    if (ra.kind == RewriteKind::None && rb.kind == RewriteKind::None) return Real_MoveFileW(from, to);

    if (rb.kind != RewriteKind::None) ensure_parent_dir(b, rb.dst_len);
    const BOOL ok = Real_MoveFileW(ra.kind != RewriteKind::None ? a.c_str() : from,
                                   rb.kind != RewriteKind::None ? b.c_str() : to);
    LastErrorGuard err_guard(GetLastError());
    if (ok && ra.kind != RewriteKind::None) invalidate_parent_cache();
    if (ra.kind == RewriteKind::Profile || rb.kind == RewriteKind::Profile)
    {
        const std::wstring shown = (rb.kind == RewriteKind::Profile) ? b : a;
        if (ok) note("MoveFileW", shown);
        else note_failure("MoveFileW", shown, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

BOOL WINAPI Hook_MoveFileExW(LPCWSTR from, LPCWSTR to, DWORD flags)
{
    std::wstring a, b;
    const RewriteResult ra = rewrite_path(from, a);
    const RewriteResult rb = rewrite_path(to, b);
    if (ra.kind == RewriteKind::None && rb.kind == RewriteKind::None) return Real_MoveFileExW(from, to, flags);

    if (rb.kind != RewriteKind::None) ensure_parent_dir(b, rb.dst_len);
    const BOOL ok = Real_MoveFileExW(ra.kind != RewriteKind::None ? a.c_str() : from,
                                     rb.kind != RewriteKind::None ? b.c_str() : to, flags);
    LastErrorGuard err_guard(GetLastError());
    if (ok && ra.kind != RewriteKind::None) invalidate_parent_cache();
    if (ra.kind == RewriteKind::Profile || rb.kind == RewriteKind::Profile)
    {
        const std::wstring shown = (rb.kind == RewriteKind::Profile) ? b : a;
        if (ok) note("MoveFileExW", shown);
        else note_failure("MoveFileExW", shown, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

BOOL WINAPI Hook_CopyFileW(LPCWSTR from, LPCWSTR to, BOOL fail_if_exists)
{
    std::wstring a, b;
    const RewriteResult ra = rewrite_path(from, a);
    const RewriteResult rb = rewrite_path(to, b);
    if (ra.kind == RewriteKind::None && rb.kind == RewriteKind::None) return Real_CopyFileW(from, to, fail_if_exists);

    if (rb.kind != RewriteKind::None) ensure_parent_dir(b, rb.dst_len);
    const BOOL ok = Real_CopyFileW(ra.kind != RewriteKind::None ? a.c_str() : from,
                                   rb.kind != RewriteKind::None ? b.c_str() : to, fail_if_exists);
    LastErrorGuard err_guard(GetLastError());
    if (ra.kind == RewriteKind::Profile || rb.kind == RewriteKind::Profile)
    {
        const std::wstring shown = (rb.kind == RewriteKind::Profile) ? b : a;
        if (ok) note("CopyFileW", shown);
        else note_failure("CopyFileW", shown, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

// il2cpp 的 System.IO.File.Copy 走这里(GameAssembly.dll 导入 CopyFileExW)。
BOOL WINAPI Hook_CopyFileExW(LPCWSTR from, LPCWSTR to, LPPROGRESS_ROUTINE progress, LPVOID data,
                            LPBOOL cancel, DWORD flags)
{
    std::wstring a, b;
    const RewriteResult ra = rewrite_path(from, a);
    const RewriteResult rb = rewrite_path(to, b);
    if (ra.kind == RewriteKind::None && rb.kind == RewriteKind::None)
        return Real_CopyFileExW(from, to, progress, data, cancel, flags);

    if (rb.kind != RewriteKind::None) ensure_parent_dir(b, rb.dst_len);
    const BOOL ok = Real_CopyFileExW(ra.kind != RewriteKind::None ? a.c_str() : from,
                                     rb.kind != RewriteKind::None ? b.c_str() : to, progress, data, cancel, flags);
    LastErrorGuard err_guard(GetLastError());
    if (ra.kind == RewriteKind::Profile || rb.kind == RewriteKind::Profile)
    {
        const std::wstring shown = (rb.kind == RewriteKind::Profile) ? b : a;
        if (ok) note("CopyFileExW", shown);
        else note_failure("CopyFileExW", shown, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

// 原子替换(三个路径都要改写: 被替换的文件 / 替换者 / 可选备份)。
BOOL WINAPI Hook_ReplaceFileW(LPCWSTR replaced, LPCWSTR replacement, LPCWSTR backup, DWORD flags,
                              LPVOID exclude, LPVOID reserved)
{
    std::wstring a, b, c;
    const RewriteResult ra = replaced ? rewrite_path(replaced, a) : RewriteResult{};
    const RewriteResult rb = replacement ? rewrite_path(replacement, b) : RewriteResult{};
    const RewriteResult rc = backup ? rewrite_path(backup, c) : RewriteResult{};
    if (ra.kind == RewriteKind::None && rb.kind == RewriteKind::None && rc.kind == RewriteKind::None)
        return Real_ReplaceFileW(replaced, replacement, backup, flags, exclude, reserved);

    if (ra.kind != RewriteKind::None) ensure_parent_dir(a, ra.dst_len);
    if (rc.kind != RewriteKind::None) ensure_parent_dir(c, rc.dst_len);
    const BOOL ok = Real_ReplaceFileW(ra.kind != RewriteKind::None ? a.c_str() : replaced,
                                      rb.kind != RewriteKind::None ? b.c_str() : replacement,
                                      rc.kind != RewriteKind::None ? c.c_str() : backup, flags, exclude, reserved);
    LastErrorGuard err_guard(GetLastError());
    if (ra.kind == RewriteKind::Profile || rb.kind == RewriteKind::Profile || rc.kind == RewriteKind::Profile)
    {
        const std::wstring shown =
            (ra.kind == RewriteKind::Profile) ? a : ((rb.kind == RewriteKind::Profile) ? b : c);
        if (ok) note("ReplaceFileW", shown);
        else note_failure("ReplaceFileW", shown, err_guard.saved);
    }
    else
    {
        g_unity_temp_rewrites.fetch_add(1, std::memory_order_relaxed);
    }
    return ok;
}

std::string format_hex64(uint64_t v)
{
    char buf[24] = {};
    std::snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
    return buf;
}

} // namespace

namespace cesium::fsredir
{

bool active()
{
    return g_hooks_installed.load(std::memory_order_acquire);
}

bool profile_active()
{
    return g_profile_active.load(std::memory_order_acquire);
}

bool bundle_shield_active()
{
    return g_bundle_shield.load(std::memory_order_acquire);
}

ShieldStats stats()
{
    ShieldStats s;
    s.info_writes_suppressed = g_info_writes_suppressed.load(std::memory_order_relaxed);
    s.info_read_recovered = g_info_read_recovered.load(std::memory_order_relaxed);
    s.data_retries = g_bundle_retries.load(std::memory_order_relaxed);
    s.data_recovered = g_bundle_recovered.load(std::memory_order_relaxed);
    s.intact_deletes_blocked = g_intact_deletes_blocked.load(std::memory_order_relaxed);
    s.bundle_open_failures = g_bundle_open_failures.load(std::memory_order_relaxed);
    s.unity_temp_rewrites = g_unity_temp_rewrites.load(std::memory_order_relaxed);
    return s;
}

void cleanup_temp_dir()
{
    if (g_temp_cleaned.exchange(true, std::memory_order_acq_rel)) return;

    const RealFsApi api = g_real_fs.delete_file_w ? g_real_fs : default_real_fs_api();
    if (!g_unity_temp_dst_owned.empty())
    {
        remove_dir_recursive_safe(g_unity_temp_dst_owned, api);
    }
    g_peers.release_all();
}

bool install(const std::wstring& source_dir, const std::wstring& target_dir)
{
    InstallOptions opts;
    opts.profile_src = source_dir;
    opts.profile_dst = target_dir;
    opts.bundle_shield_enabled = true;
    return install(opts);
}

bool install(const InstallOptions& options)
{
    if (g_hooks_installed.load(std::memory_order_acquire)) return true;

    const bool want_profile = !options.profile_src.empty() || !options.profile_dst.empty();
    bool profile_ok = false;
    if (want_profile)
    {
        if (!init_prefix_rule(g_profile_rule, options.profile_src, options.profile_dst))
        {
            log_line("[fsredir] invalid profile prefix (empty or too long), profile redirection disabled");
        }
        else
        {
            profile_ok = true;
        }
    }

    const bool want_shield = options.bundle_shield_enabled;
    if (!profile_ok && !want_shield)
    {
        log_line("[fsredir] neither profile redirection nor bundle cache shield enabled, skipping file hooks");
        return false;
    }

    // 装 hook 之前完成护盾初始化(原始 Win32 API 未挂钩): 同行槽位注册 + Unity\Temp 同卷目录准备 + 死 PID GC
    UnityTempPlan temp_plan;
    if (want_shield)
    {
        const RealFsApi pre_hook_fs = default_real_fs_api();
        if (!options.data_dir.empty())
        {
            const std::wstring bundle_root =
                trim_trailing_seps(options.data_dir) + L"\\com.unity.addressables\\AssetBundles";
            g_peers.register_root(bundle_root, pre_hook_fs);
        }

        temp_plan = prepare_unity_temp_plan(options.data_dir);
        if (temp_plan.active)
        {
            if (init_prefix_rule(g_unity_temp_rule, temp_plan.src_dir, temp_plan.dst_dir))
            {
                g_unity_temp_dst_owned = temp_plan.dst_dir;
                g_temp_cleaned.store(false, std::memory_order_relaxed);
            }
            else
            {
                temp_plan.active = false;
            }
        }
    }

    MH_STATUS st = MH_Initialize();
    if (st != MH_OK && st != MH_ERROR_ALREADY_INITIALIZED)
    {
        g_peers.release_all();
        log_line("[fsredir] MinHook init failed: " + std::to_string(static_cast<int>(st)));
        return false;
    }

    struct Spec
    {
        const char* name;
        LPVOID detour;
        LPVOID* original;
    };
    Spec specs[] = {
        { "CreateFileW", (LPVOID)&Hook_CreateFileW, (LPVOID*)&Real_CreateFileW },
        { "CreateDirectoryW", (LPVOID)&Hook_CreateDirectoryW, (LPVOID*)&Real_CreateDirectoryW },
        { "RemoveDirectoryW", (LPVOID)&Hook_RemoveDirectoryW, (LPVOID*)&Real_RemoveDirectoryW },
        { "DeleteFileW", (LPVOID)&Hook_DeleteFileW, (LPVOID*)&Real_DeleteFileW },
        { "GetFileAttributesW", (LPVOID)&Hook_GetFileAttributesW, (LPVOID*)&Real_GetFileAttributesW },
        { "GetFileAttributesExW", (LPVOID)&Hook_GetFileAttributesExW, (LPVOID*)&Real_GetFileAttributesExW },
        { "FindFirstFileW", (LPVOID)&Hook_FindFirstFileW, (LPVOID*)&Real_FindFirstFileW },
        { "FindFirstFileExW", (LPVOID)&Hook_FindFirstFileExW, (LPVOID*)&Real_FindFirstFileExW },
        { "MoveFileW", (LPVOID)&Hook_MoveFileW, (LPVOID*)&Real_MoveFileW },
        { "MoveFileExW", (LPVOID)&Hook_MoveFileExW, (LPVOID*)&Real_MoveFileExW },
        { "CopyFileW", (LPVOID)&Hook_CopyFileW, (LPVOID*)&Real_CopyFileW },
        // il2cpp(游戏托管的 System.IO)复制文件用的是 CopyFileExW —— 只挂 CopyFileW 会漏掉它,
        // 表现为"删除被改写到 profile、复制仍落在原目录", ES3 存盘时报"文件已存在"并把登录流程打断。
        { "CopyFileExW", (LPVOID)&Hook_CopyFileExW, (LPVOID*)&Real_CopyFileExW },
        { "ReplaceFileW", (LPVOID)&Hook_ReplaceFileW, (LPVOID*)&Real_ReplaceFileW },
        { "SetFileAttributesW", (LPVOID)&Hook_SetFileAttributesW, (LPVOID*)&Real_SetFileAttributesW },
    };

    const int total = static_cast<int>(sizeof(specs) / sizeof(specs[0]));
    LPVOID targets[sizeof(specs) / sizeof(specs[0])] = {};
    int created = 0;
    std::string failed;

    for (const Spec& s : specs)
    {
        LPVOID target = nullptr;
        const MH_STATUS r = MH_CreateHookApiEx(L"kernel32.dll", s.name, s.detour, s.original, &target);
        if (r == MH_OK && target != nullptr) { targets[created++] = target; continue; }
        if (!failed.empty()) failed += ", ";
        failed += s.name;
    }

    if (created == 0)
    {
        g_peers.release_all();
        log_line("[fsredir] no hook could be created, redirection not installed");
        return false;
    }

    // 填充真实(未挂钩) Win32 API 表供护盾内部使用, 杜绝 hook 重入。
    g_real_fs.create_file_w = Real_CreateFileW ? Real_CreateFileW : &::CreateFileW;
    g_real_fs.create_directory_w = Real_CreateDirectoryW ? Real_CreateDirectoryW : &::CreateDirectoryW;
    g_real_fs.remove_directory_w = Real_RemoveDirectoryW ? Real_RemoveDirectoryW : &::RemoveDirectoryW;
    g_real_fs.delete_file_w = Real_DeleteFileW ? Real_DeleteFileW : &::DeleteFileW;
    g_real_fs.get_file_attributes_w = Real_GetFileAttributesW ? Real_GetFileAttributesW : &::GetFileAttributesW;
    g_real_fs.get_file_attributes_ex_w = Real_GetFileAttributesExW ? Real_GetFileAttributesExW : &::GetFileAttributesExW;
    g_real_fs.set_file_attributes_w = Real_SetFileAttributesW ? Real_SetFileAttributesW : &::SetFileAttributesW;
    g_real_fs.find_first_file_w = Real_FindFirstFileW ? Real_FindFirstFileW : &::FindFirstFileW;

    // 使能前先置标志: 第一条 enable 之后其它线程就可能进 hook, 前缀与 g_real_fs 必须已就绪。
    g_profile_active.store(profile_ok, std::memory_order_release);
    g_bundle_shield.store(want_shield, std::memory_order_release);
    g_hooks_installed.store(true, std::memory_order_release);

    // 仅一次性使能本模块创建的 target(MH_QueueEnableHook + MH_ApplyQueued),
    // 既保持单次暂停线程的高效性, 又避免 MH_ALL_HOOKS 越权激活其它模块的钩子。
    bool queued_ok = true;
    for (int i = 0; i < created; ++i)
    {
        if (MH_QueueEnableHook(targets[i]) != MH_OK) queued_ok = false;
    }
    const MH_STATUS en = queued_ok ? MH_ApplyQueued() : MH_ERROR_NOT_CREATED;
    if (en != MH_OK)
    {
        g_hooks_installed.store(false, std::memory_order_release);
        g_profile_active.store(false, std::memory_order_release);
        g_bundle_shield.store(false, std::memory_order_release);
        for (int i = 0; i < created; ++i) MH_RemoveHook(targets[i]);
        g_peers.release_all();
        log_line("[fsredir] MH_ApplyQueued failed: " + std::to_string(static_cast<int>(en)) + "; redirection not installed");
        return false;
    }

    log_line("[fsredir] installed " + std::to_string(created) + "/" + std::to_string(total) + " file hooks");
    if (!failed.empty()) log_line("[fsredir] could not hook: " + failed);
    if (profile_ok)
    {
        log_line("[fsredir]   profile:   " + to_utf8(g_profile_rule.src, g_profile_rule.src_len) +
                 "  ->  " + to_utf8(g_profile_rule.dst, g_profile_rule.dst_len));
    }
    if (want_shield)
    {
        std::string summary = "[fsredir] bundle cache shield active (peerSlot=" +
                              std::to_string(g_peers.primary_slot()) +
                              ", rootHash=" + format_hex64(g_peers.primary_hash()) +
                              ", unityTemp=" +
                              (temp_plan.active ? (temp_plan.same_volume_as_data ? "same-volume" : "fallback") : "off");
        if (temp_plan.stale_dirs_removed > 0)
            summary += ", staleCleaned=" + std::to_string(temp_plan.stale_dirs_removed);
        summary += ")";
        log_line(summary);
        if (temp_plan.active)
        {
            log_line("[fsredir]   unityTemp: " + to_utf8(g_unity_temp_rule.src, g_unity_temp_rule.src_len) +
                     "  ->  " + to_utf8(g_unity_temp_rule.dst, g_unity_temp_rule.dst_len));
        }
    }
    return true;
}

} // namespace cesium::fsredir
