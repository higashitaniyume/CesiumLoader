// bundle_cache_guard.cpp - Unity Addressables 共享 AssetBundles 缓存护盾实现

#include "fsredir/bundle_cache_guard.h"

#include <cstdio>
#include <cstring>
#include <cwchar>
#include <string>
#include <vector>

namespace cesium::fsredir
{

namespace
{

constexpr uint64_t kMinInfoBytes = 8;
constexpr uint64_t kMinDataBytes = 16;
// MoveCacheFile 落盘后到 WriteEntryInfoFile 写盘之间的短暂提交窗口(10 秒, 真实墙钟)。
constexpr uint64_t kRecentCommitWindow100ns = 10ULL * 10000000ULL;
constexpr uint64_t kClockSkewTolerance100ns = 5ULL * 10000000ULL;
// 单开态下 __info 超过 24 小时放行一次时间戳刷新, 防止 150 天 Unity ExpirationDelay 误过期。
constexpr uint64_t kInfoRefreshInterval100ns = 24ULL * 3600ULL * 10000000ULL;

// FOLDERID_LocalAppDataLow = {A520A1A4-1780-4FF6-BD18-167343C5AF16}
// 直接内置常量 GUID 并动态查找 shell32/ole32 导出, 无需给主工程或原生测试增加额外 .lib 链接依赖。
constexpr GUID kFolderIdLocalAppDataLow = {
    0xA520A1A4, 0x1780, 0x4FF6, { 0xBD, 0x18, 0x16, 0x73, 0x43, 0xC5, 0xAF, 0x16 }
};

inline wchar_t ascii_lower(wchar_t c) noexcept
{
    return (c >= L'A' && c <= L'Z') ? static_cast<wchar_t>(c + (L'a' - L'A')) : c;
}

inline bool is_sep(wchar_t c) noexcept
{
    return c == L'\\' || c == L'/';
}

inline bool is_hex_char(wchar_t c) noexcept
{
    return (c >= L'0' && c <= L'9') || (c >= L'a' && c <= L'f') || (c >= L'A' && c <= L'F');
}

struct Seg
{
    size_t start = 0;
    size_t end = 0; // exclusive
    size_t len() const noexcept { return end > start ? (end - start) : 0; }
    bool empty() const noexcept { return end <= start; }
};

bool seg_iequals_ascii(const wchar_t* path, const Seg& s, const wchar_t* literal_lower, size_t lit_len) noexcept
{
    if (s.len() != lit_len) return false;
    for (size_t i = 0; i < lit_len; ++i)
    {
        if (ascii_lower(path[s.start + i]) != literal_lower[i]) return false;
    }
    return true;
}

bool seg_is_hex32(const wchar_t* path, const Seg& s) noexcept
{
    if (s.len() != 32) return false;
    for (size_t i = s.start; i < s.end; ++i)
    {
        if (!is_hex_char(path[i])) return false;
    }
    return true;
}

// 外层目录名为 Unity bundleName(多数是 32-hex, 也含 *_monoscripts / *_unitybuiltinshaders 等)。
bool seg_is_valid_outer(const wchar_t* path, const Seg& s) noexcept
{
    if (s.empty()) return false;
    if (s.len() == 1 && path[s.start] == L'.') return false;
    if (s.len() == 2 && path[s.start] == L'.' && path[s.start + 1] == L'.') return false;
    if (seg_iequals_ascii(path, s, L"assetbundles", 12)) return false;
    for (size_t i = s.start; i < s.end; ++i)
    {
        const wchar_t c = path[i];
        if (c == L':' || c == L'?' || c == L'*' || c == L'<' || c == L'>' || c == L'|' || c == L'"')
            return false;
    }
    return true;
}

// 从 cursor 往前切出上一个非空路径段(不越过 min_start)。
bool prev_segment(const wchar_t* path, size_t min_start, size_t& cursor, Seg& out) noexcept
{
    while (cursor > min_start && is_sep(path[cursor - 1])) --cursor;
    if (cursor <= min_start) return false;
    const size_t end = cursor;
    while (cursor > min_start && !is_sep(path[cursor - 1])) --cursor;
    out.start = cursor;
    out.end = end;
    return true;
}

std::wstring normalize_for_cache_key(const std::wstring& in)
{
    size_t start = 0;
    if (in.size() >= 4 && in[0] == L'\\' && in[1] == L'\\' && in[2] == L'?' && in[3] == L'\\')
    {
        if (!(in.size() >= 8 && _wcsnicmp(in.c_str() + 4, L"UNC\\", 4) == 0))
            start = 4;
    }
    else if (in.size() >= 4 && in[0] == L'\\' && in[1] == L'?' && in[2] == L'?' && in[3] == L'\\')
    {
        start = 4;
    }

    std::wstring out;
    out.reserve(in.size() - start);
    for (size_t i = start; i < in.size(); ++i)
    {
        wchar_t c = in[i];
        if (c == L'/') c = L'\\';
        out.push_back(ascii_lower(c));
    }
    while (out.size() > 3 && out.back() == L'\\') out.pop_back();
    return out;
}

std::wstring strip_trailing_seps(const std::wstring& s)
{
    std::wstring r = s;
    while (r.size() > 3 && is_sep(r.back())) r.pop_back();
    return r;
}

uint64_t file_size_from_attr(const WIN32_FILE_ATTRIBUTE_DATA& data) noexcept
{
    return (static_cast<uint64_t>(data.nFileSizeHigh) << 32) | static_cast<uint64_t>(data.nFileSizeLow);
}

uint64_t filetime_to_u64(const FILETIME& ft) noexcept
{
    return (static_cast<uint64_t>(ft.dwHighDateTime) << 32) | static_cast<uint64_t>(ft.dwLowDateTime);
}

bool ensure_dir_real(const std::wstring& path, const RealFsApi& fs)
{
    if (path.empty()) return false;
    if (dir_exists_real(path.c_str(), fs)) return true;

    size_t start = 0;
    if (path.size() >= 4 && path[0] == L'\\' && path[1] == L'\\' && path[2] == L'?' && path[3] == L'\\')
        start = 4;
    if (path.size() >= start + 3 && path[start + 1] == L':' && is_sep(path[start + 2]))
        start += 3;

    for (size_t i = start; i < path.size(); ++i)
    {
        if (!is_sep(path[i])) continue;
        if (i <= start) continue;
        std::wstring sub = path.substr(0, i);
        fs.create_directory_w(sub.c_str(), nullptr);
    }
    fs.create_directory_w(path.c_str(), nullptr);
    return dir_exists_real(path.c_str(), fs);
}

bool probe_dir_writable(const std::wstring& dir, const RealFsApi& fs)
{
    if (!ensure_dir_real(dir, fs)) return false;
    const std::wstring probe = dir + L"\\.cesium_probe";
    HANDLE h = fs.create_file_w(probe.c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_TEMPORARY | FILE_ATTRIBUTE_HIDDEN, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    CloseHandle(h);
    fs.delete_file_w(probe.c_str());
    return true;
}

void format_peer_mutex_name(uint64_t hash, int slot, wchar_t (&buf)[64]) noexcept
{
    std::swprintf(buf, 64, L"Local\\CesiumABPeer_%016llx_%d",
                  static_cast<unsigned long long>(hash), slot);
}

bool parse_pid_dir_name(const wchar_t* name, DWORD& out_pid) noexcept
{
    if (!name) return false;
    if (ascii_lower(name[0]) != L'p' || ascii_lower(name[1]) != L'i' ||
        ascii_lower(name[2]) != L'd' || name[3] != L'_')
        return false;
    const wchar_t* p = name + 4;
    if (*p < L'0' || *p > L'9') return false;
    uint64_t val = 0;
    while (*p)
    {
        if (*p < L'0' || *p > L'9') return false;
        val = val * 10 + static_cast<uint64_t>(*p - L'0');
        if (val > 0xFFFFFFFFULL) return false;
        ++p;
    }
    out_pid = static_cast<DWORD>(val);
    return true;
}

} // namespace

RealFsApi default_real_fs_api() noexcept
{
    RealFsApi api;
    api.create_file_w = &::CreateFileW;
    api.create_directory_w = &::CreateDirectoryW;
    api.remove_directory_w = &::RemoveDirectoryW;
    api.delete_file_w = &::DeleteFileW;
    api.get_file_attributes_w = &::GetFileAttributesW;
    api.get_file_attributes_ex_w = &::GetFileAttributesExW;
    api.set_file_attributes_w = &::SetFileAttributesW;
    api.find_first_file_w = &::FindFirstFileW;
    return api;
}

BundlePathInfo parse_bundle_path(const wchar_t* path) noexcept
{
    BundlePathInfo out;
    if (!path || !*path) return out;

    size_t body_start = 0;
    if (path[0] == L'\\' && path[1] == L'\\' && path[2] == L'?' && path[3] == L'\\')
    {
        if (_wcsnicmp(path + 4, L"UNC\\", 4) == 0) return out;
        body_start = 4;
    }
    else if (path[0] == L'\\' && path[1] == L'?' && path[2] == L'?' && path[3] == L'\\')
    {
        body_start = 4;
    }

    // 只识别带盘符的绝对路径 (X:\... 或 X:/...)
    if (!path[body_start] || path[body_start + 1] != L':' || !is_sep(path[body_start + 2]))
        return out;

    const size_t min_start = body_start + 3; // 跳过 "X:\"
    const size_t raw_len = std::wcslen(path);
    if (raw_len <= min_start) return out;

    const bool had_trailing_sep = is_sep(path[raw_len - 1]);
    size_t cursor = raw_len;

    Seg s0, s1, s2, s3;
    if (!prev_segment(path, min_start, cursor, s0)) return out;
    if (!prev_segment(path, min_start, cursor, s1)) return out;

    // 形态 1: ...\AssetBundles\__info
    if (!had_trailing_sep &&
        seg_iequals_ascii(path, s0, L"__info", 6) &&
        seg_iequals_ascii(path, s1, L"assetbundles", 12))
    {
        out.kind = BundlePathKind::RootInfo;
        out.bundle_root_len = s1.end;
        return out;
    }

    if (!prev_segment(path, min_start, cursor, s2)) return out;

    // 形态 2: ...\AssetBundles\<outer>\<hash32>
    if (seg_is_hex32(path, s0) &&
        seg_is_valid_outer(path, s1) &&
        seg_iequals_ascii(path, s2, L"assetbundles", 12))
    {
        out.kind = BundlePathKind::EntryDir;
        out.bundle_root_len = s2.end;
        out.outer_dir_len = s1.end;
        out.entry_dir_len = s0.end;
        return out;
    }

    if (!prev_segment(path, min_start, cursor, s3)) return out;

    // 形态 3: ...\AssetBundles\<outer>\<hash32>\<leaf>
    if (seg_is_hex32(path, s1) &&
        seg_is_valid_outer(path, s2) &&
        seg_iequals_ascii(path, s3, L"assetbundles", 12))
    {
        out.bundle_root_len = s3.end;
        out.outer_dir_len = s2.end;
        out.entry_dir_len = s1.end;

        if (!had_trailing_sep && seg_iequals_ascii(path, s0, L"__data", 6))
            out.kind = BundlePathKind::EntryData;
        else if (!had_trailing_sep && seg_iequals_ascii(path, s0, L"__info", 6))
            out.kind = BundlePathKind::EntryInfo;
        else
            out.kind = BundlePathKind::EntryOther;
        return out;
    }

    return out;
}

bool has_valid_unity_bundle_magic(const void* data, size_t size) noexcept
{
    if (!data || size < 8) return false;
    return std::memcmp(data, "UnityFS\0", 8) == 0 ||
           std::memcmp(data, "UnityRaw", 8) == 0 ||
           std::memcmp(data, "UnityWeb", 8) == 0;
}

bool file_exists_min_size(const wchar_t* path, uint64_t min_bytes, const RealFsApi& fs) noexcept
{
    if (!path || !*path || !fs.get_file_attributes_ex_w) return false;
    WIN32_FILE_ATTRIBUTE_DATA data{};
    if (!fs.get_file_attributes_ex_w(path, GetFileExInfoStandard, &data)) return false;
    if (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) return false;
    return file_size_from_attr(data) >= min_bytes;
}

bool dir_exists_real(const wchar_t* path, const RealFsApi& fs) noexcept
{
    if (!path || !*path || !fs.get_file_attributes_w) return false;
    const DWORD attrs = fs.get_file_attributes_w(path);
    return attrs != INVALID_FILE_ATTRIBUTES && (attrs & FILE_ATTRIBUTE_DIRECTORY) != 0;
}

bool should_suppress_entry_info_write(const wchar_t* info_path,
                                      const BundlePathInfo& bp,
                                      const RealFsApi& fs,
                                      PeerRegistry* peers) noexcept
{
    if (!info_path || bp.kind != BundlePathKind::EntryInfo || bp.entry_dir_len == 0 || !fs.get_file_attributes_ex_w)
        return false;

    WIN32_FILE_ATTRIBUTE_DATA info_attr{};
    if (!fs.get_file_attributes_ex_w(info_path, GetFileExInfoStandard, &info_attr)) return false;
    if (info_attr.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) return false;
    if (file_size_from_attr(info_attr) < kMinInfoBytes) return false;

    std::wstring data_path(info_path, bp.entry_dir_len);
    data_path.append(L"\\__data");
    if (!file_exists_min_size(data_path.c_str(), kMinDataBytes, fs)) return false;

    // 热路径(24 小时内已刷新过): 0 额外系统调用直接旁路。
    FILETIME now_ft{};
    GetSystemTimeAsFileTime(&now_ft);
    const uint64_t now_u64 = filetime_to_u64(now_ft);
    const uint64_t mtime_u64 = filetime_to_u64(info_attr.ftLastWriteTime);
    const bool fresh_within_24h =
        (now_u64 >= mtime_u64 && (now_u64 - mtime_u64) <= kInfoRefreshInterval100ns) ||
        (mtime_u64 > now_u64 && (mtime_u64 - now_u64) <= kClockSkewTolerance100ns);
    if (fresh_within_24h) return true;

    // 超过 24 小时: 多开态继续 100% 旁路(杜绝独占截断锁), 单开态放行一次以刷新 150 天 LRU 时间戳。
    if (!peers || bp.bundle_root_len == 0) return true;
    const std::wstring bundle_root(info_path, bp.bundle_root_len);
    return peers->has_other_live_peers(bundle_root, fs);
}

bool is_intact_bundle_entry(const std::wstring& entry_dir, const RealFsApi& fs) noexcept
{
    if (entry_dir.empty() || !fs.get_file_attributes_ex_w || !fs.create_file_w) return false;

    const std::wstring data_path = entry_dir + L"\\__data";
    const std::wstring info_path = entry_dir + L"\\__info";

    WIN32_FILE_ATTRIBUTE_DATA data_attr{};
    if (!fs.get_file_attributes_ex_w(data_path.c_str(), GetFileExInfoStandard, &data_attr)) return false;
    if (data_attr.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) return false;
    if (file_size_from_attr(data_attr) < kMinDataBytes) return false;

    bool has_valid_info = false;
    WIN32_FILE_ATTRIBUTE_DATA info_attr{};
    if (fs.get_file_attributes_ex_w(info_path.c_str(), GetFileExInfoStandard, &info_attr) &&
        (info_attr.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0 &&
        file_size_from_attr(info_attr) >= kMinInfoBytes)
    {
        has_valid_info = true;
    }

    if (!has_valid_info)
    {
        // __info 尚未写入时, 仅保护 10 秒内刚落盘的 __data (MoveCacheFile -> WriteEntryInfoFile 瞬态窗口);
        // 超过 10 秒仍缺 __info 的陈旧残包放行删除, 保留 Unity 自愈能力。
        FILETIME now_ft{};
        GetSystemTimeAsFileTime(&now_ft);
        const uint64_t now_u64 = filetime_to_u64(now_ft);
        const uint64_t mtime_u64 = filetime_to_u64(data_attr.ftLastWriteTime);
        const bool recent_commit =
            (now_u64 >= mtime_u64 && (now_u64 - mtime_u64) <= kRecentCommitWindow100ns) ||
            (mtime_u64 > now_u64 && (mtime_u64 - now_u64) <= kClockSkewTolerance100ns);
        if (!recent_commit) return false;
    }

    HANDLE h = fs.create_file_w(data_path.c_str(), GENERIC_READ,
                                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
    {
        // 另一进程正独占写 __data, 绝不应在此时将其删除。
        return GetLastError() == ERROR_SHARING_VIOLATION;
    }

    unsigned char hdr[8] = {};
    DWORD got = 0;
    const BOOL ok = ReadFile(h, hdr, sizeof(hdr), &got, nullptr);
    CloseHandle(h);
    return ok != FALSE && got == sizeof(hdr) && has_valid_unity_bundle_magic(hdr, got);
}

std::wstring canonicalize_path_for_hash(const std::wstring& path, const RealFsApi& fs)
{
    if (path.empty()) return L"";

    // 先做基本斜杠统一并去尾随斜杠(保留长路径内容便于打开)
    std::wstring probe = path;
    for (wchar_t& c : probe)
    {
        if (c == L'/') c = L'\\';
    }
    probe = strip_trailing_seps(probe);

    std::wstring tail;
    if (fs.create_file_w)
    {
        for (;;)
        {
            HANDLE h = fs.create_file_w(probe.c_str(), 0,
                                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                        nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr);
            if (h != INVALID_HANDLE_VALUE)
            {
                wchar_t stack_buf[512] = {};
                DWORD n = GetFinalPathNameByHandleW(h, stack_buf, 512, FILE_NAME_NORMALIZED | VOLUME_NAME_DOS);
                std::wstring resolved;
                if (n > 0 && n < 512)
                {
                    resolved.assign(stack_buf, n);
                }
                else if (n >= 512)
                {
                    std::wstring dyn(static_cast<size_t>(n) + 1, L'\0');
                    const DWORD n2 = GetFinalPathNameByHandleW(h, &dyn[0], n + 1, FILE_NAME_NORMALIZED | VOLUME_NAME_DOS);
                    if (n2 > 0 && n2 <= n) resolved.assign(dyn.c_str(), n2);
                }
                CloseHandle(h);
                if (!resolved.empty())
                {
                    resolved = strip_trailing_seps(resolved);
                    if (!tail.empty()) resolved += tail;
                    return normalize_for_cache_key(resolved);
                }
                break;
            }

            // 当前路径不存在: 回退一层父目录并记录剩余尾部(支持首次启动尚未创建 AssetBundles 目录)
            const size_t slash = probe.find_last_of(L'\\');
            if (slash == std::wstring::npos || slash < 2) break;
            if (probe[slash - 1] == L':')
            {
                // 到达盘符根 X:\ 仍打不开, 停止回溯
                break;
            }
            tail = probe.substr(slash) + tail;
            probe.resize(slash);
        }
    }

    return normalize_for_cache_key(path);
}

uint64_t hash_canonical_path(const std::wstring& canonical_path) noexcept
{
    uint64_t h = 14695981039346656037ULL; // FNV-1a 64-bit offset basis
    for (wchar_t c : canonical_path)
    {
        const uint16_t v = static_cast<uint16_t>(c);
        h ^= static_cast<uint8_t>(v & 0xFFu);
        h *= 1099511628211ULL;
        h ^= static_cast<uint8_t>((v >> 8) & 0xFFu);
        h *= 1099511628211ULL;
    }
    return h == 0 ? 1ULL : h;
}

PeerRegistry::PeerRegistry() noexcept
{
    InitializeSRWLock(&lock_);
}

PeerRegistry::~PeerRegistry() noexcept
{
    release_all();
}

uint64_t PeerRegistry::find_or_register_locked(const std::wstring& bundle_root,
                                               const std::wstring& raw_lower,
                                               const RealFsApi& fs,
                                               int& out_my_slot)
{
    for (size_t i = 0; i < count_; ++i)
    {
        if (entries_[i].raw_lower == raw_lower)
        {
            out_my_slot = entries_[i].my_slot;
            return entries_[i].hash;
        }
    }

    const std::wstring canonical = canonicalize_path_for_hash(bundle_root, fs);
    if (canonical.empty())
    {
        out_my_slot = -1;
        return 0;
    }
    const uint64_t hash = hash_canonical_path(canonical);

    // 同一物理根经不同路径形式(例如通过 junction 与直接路径)访问时, 复用已占槽位, 绝不重复占第二个槽。
    for (size_t i = 0; i < count_; ++i)
    {
        if (entries_[i].hash == hash)
        {
            out_my_slot = entries_[i].my_slot;
            return hash;
        }
    }

    int claimed_slot = -1;
    HANDLE claimed_handle = nullptr;
    wchar_t name[64] = {};
    for (int slot = 0; slot < kMaxSlots; ++slot)
    {
        format_peer_mutex_name(hash, slot, name);
        SetLastError(0);
        HANDLE h = CreateMutexW(nullptr, FALSE, name);
        if (!h) continue;
        const DWORD err = GetLastError();
        if (err == ERROR_ALREADY_EXISTS)
        {
            CloseHandle(h);
            continue;
        }
        claimed_slot = slot;
        claimed_handle = h;
        break;
    }

    if (count_ < kMaxTrackedRoots)
    {
        entries_[count_].raw_lower = raw_lower;
        entries_[count_].hash = hash;
        entries_[count_].my_slot = claimed_slot;
        entries_[count_].mutex = claimed_handle;
        ++count_;
    }
    else if (claimed_handle)
    {
        CloseHandle(claimed_handle);
        claimed_slot = -1;
    }

    out_my_slot = claimed_slot;
    return hash;
}

uint64_t PeerRegistry::register_root(const std::wstring& bundle_root, const RealFsApi& fs)
{
    if (bundle_root.empty()) return 0;
    const std::wstring raw_lower = normalize_for_cache_key(bundle_root);
    int slot = -1;
    AcquireSRWLockExclusive(&lock_);
    const uint64_t hash = find_or_register_locked(bundle_root, raw_lower, fs, slot);
    ReleaseSRWLockExclusive(&lock_);
    return hash;
}

bool PeerRegistry::has_other_live_peers(const std::wstring& bundle_root, const RealFsApi& fs)
{
    if (bundle_root.empty()) return false;
    const std::wstring raw_lower = normalize_for_cache_key(bundle_root);

    uint64_t hash = 0;
    int my_slot = -1;

    AcquireSRWLockShared(&lock_);
    for (size_t i = 0; i < count_; ++i)
    {
        if (entries_[i].raw_lower == raw_lower)
        {
            hash = entries_[i].hash;
            my_slot = entries_[i].my_slot;
            break;
        }
    }
    ReleaseSRWLockShared(&lock_);

    if (hash == 0)
    {
        AcquireSRWLockExclusive(&lock_);
        hash = find_or_register_locked(bundle_root, raw_lower, fs, my_slot);
        ReleaseSRWLockExclusive(&lock_);
        if (hash == 0) return false;
    }

    wchar_t name[64] = {};
    for (int slot = 0; slot < kMaxSlots; ++slot)
    {
        if (slot == my_slot) continue;
        format_peer_mutex_name(hash, slot, name);
        HANDLE h = OpenMutexW(SYNCHRONIZE, FALSE, name);
        if (h != nullptr)
        {
            CloseHandle(h);
            return true;
        }
        // 混合提权多开(一高权一普通权限)时 OpenMutexW 返回 ERROR_ACCESS_DENIED, 表示槽位已被另一在线进程占用。
        if (GetLastError() == ERROR_ACCESS_DENIED)
            return true;
    }
    return false;
}

void PeerRegistry::release_all() noexcept
{
    AcquireSRWLockExclusive(&lock_);
    for (size_t i = 0; i < count_; ++i)
    {
        if (entries_[i].mutex)
        {
            CloseHandle(entries_[i].mutex);
            entries_[i].mutex = nullptr;
        }
        entries_[i].raw_lower.clear();
        entries_[i].hash = 0;
        entries_[i].my_slot = -1;
    }
    count_ = 0;
    ReleaseSRWLockExclusive(&lock_);
}

size_t PeerRegistry::registered_count() const noexcept
{
    AcquireSRWLockShared(&lock_);
    const size_t n = count_;
    ReleaseSRWLockShared(&lock_);
    return n;
}

int PeerRegistry::primary_slot() const noexcept
{
    AcquireSRWLockShared(&lock_);
    const int s = count_ > 0 ? entries_[0].my_slot : -1;
    ReleaseSRWLockShared(&lock_);
    return s;
}

uint64_t PeerRegistry::primary_hash() const noexcept
{
    AcquireSRWLockShared(&lock_);
    const uint64_t h = count_ > 0 ? entries_[0].hash : 0;
    ReleaseSRWLockShared(&lock_);
    return h;
}

bool resolve_local_low_dir(std::wstring& out)
{
    out.clear();

    // 1. 优先与 UnityPlayer.dll 一致: SHGetKnownFolderPath(FOLDERID_LocalAppDataLow)
    using FnSHGetKnownFolderPath = HRESULT(WINAPI*)(const GUID&, DWORD, HANDLE, PWSTR*);
    using FnCoTaskMemFree = void(WINAPI*)(LPVOID);

    HMODULE shell32 = GetModuleHandleW(L"shell32.dll");
    bool loaded_shell32 = false;
    if (!shell32)
    {
        shell32 = LoadLibraryW(L"shell32.dll");
        loaded_shell32 = (shell32 != nullptr);
    }
    HMODULE ole32 = GetModuleHandleW(L"ole32.dll");
    bool loaded_ole32 = false;
    if (!ole32)
    {
        ole32 = LoadLibraryW(L"ole32.dll");
        loaded_ole32 = (ole32 != nullptr);
    }

    if (shell32 && ole32)
    {
        auto fn_known = reinterpret_cast<FnSHGetKnownFolderPath>(GetProcAddress(shell32, "SHGetKnownFolderPath"));
        auto fn_free = reinterpret_cast<FnCoTaskMemFree>(GetProcAddress(ole32, "CoTaskMemFree"));
        if (fn_known && fn_free)
        {
            PWSTR raw = nullptr;
            if (SUCCEEDED(fn_known(kFolderIdLocalAppDataLow, 0, nullptr, &raw)) && raw != nullptr)
            {
                out = strip_trailing_seps(std::wstring(raw));
                fn_free(raw);
            }
        }
    }

    if (loaded_ole32) FreeLibrary(ole32);
    if (loaded_shell32) FreeLibrary(shell32);

    if (!out.empty()) return true;

    // 2. 回退环境变量
    wchar_t buf[1024] = {};
    DWORD n = GetEnvironmentVariableW(L"USERPROFILE", buf, 1024);
    if (n > 0 && n < 1024)
    {
        out = strip_trailing_seps(std::wstring(buf, n)) + L"\\AppData\\LocalLow";
        return true;
    }
    n = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, 1024);
    if (n > 0 && n < 1024)
    {
        const std::wstring local = strip_trailing_seps(std::wstring(buf, n));
        const size_t slash = local.find_last_of(L"\\/");
        if (slash != std::wstring::npos)
        {
            out = local.substr(0, slash) + L"\\LocalLow";
            return true;
        }
    }
    return false;
}

bool is_process_pid_alive(DWORD pid) noexcept
{
    if (pid == 0) return false;
    if (pid == GetCurrentProcessId()) return true;

    HANDLE h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!h)
    {
        // ERROR_ACCESS_DENIED 表示目标 PID 存在但权限更高(例如管理员进程), 绝不能当死进程清掉。
        return GetLastError() == ERROR_ACCESS_DENIED;
    }
    DWORD exit_code = 0;
    const bool alive = GetExitCodeProcess(h, &exit_code) != FALSE && exit_code == STILL_ACTIVE;
    CloseHandle(h);
    return alive;
}

bool remove_dir_recursive_safe(const std::wstring& dir, const RealFsApi& fs, int max_depth)
{
    if (dir.empty() || !fs.get_file_attributes_w || !fs.remove_directory_w || !fs.delete_file_w || !fs.find_first_file_w)
        return false;

    const DWORD attrs = fs.get_file_attributes_w(dir.c_str());
    if (attrs == INVALID_FILE_ATTRIBUTES) return true;
    if ((attrs & FILE_ATTRIBUTE_DIRECTORY) == 0)
    {
        if ((attrs & FILE_ATTRIBUTE_READONLY) && fs.set_file_attributes_w)
            fs.set_file_attributes_w(dir.c_str(), FILE_ATTRIBUTE_NORMAL);
        return fs.delete_file_w(dir.c_str()) != FALSE;
    }
    // 绝不递归进入 NTFS junction / symlink
    if (attrs & FILE_ATTRIBUTE_REPARSE_POINT)
    {
        return fs.remove_directory_w(dir.c_str()) != FALSE;
    }

    if (max_depth > 0)
    {
        WIN32_FIND_DATAW fd{};
        HANDLE h = fs.find_first_file_w((dir + L"\\*").c_str(), &fd);
        if (h != INVALID_HANDLE_VALUE)
        {
            do
            {
                if (std::wcscmp(fd.cFileName, L".") == 0 || std::wcscmp(fd.cFileName, L"..") == 0)
                    continue;
                const std::wstring child = dir + L"\\" + fd.cFileName;
                if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)
                {
                    if (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)
                        fs.remove_directory_w(child.c_str());
                    else
                        remove_dir_recursive_safe(child, fs, max_depth - 1);
                }
                else
                {
                    if ((fd.dwFileAttributes & FILE_ATTRIBUTE_READONLY) && fs.set_file_attributes_w)
                        fs.set_file_attributes_w(child.c_str(), FILE_ATTRIBUTE_NORMAL);
                    fs.delete_file_w(child.c_str());
                }
            } while (FindNextFileW(h, &fd));
            FindClose(h);
        }
    }

    if ((attrs & FILE_ATTRIBUTE_READONLY) && fs.set_file_attributes_w)
        fs.set_file_attributes_w(dir.c_str(), FILE_ATTRIBUTE_NORMAL);
    return fs.remove_directory_w(dir.c_str()) != FALSE;
}

size_t gc_stale_pid_dirs(const std::wstring& base_dir, DWORD self_pid, const RealFsApi& fs)
{
    if (base_dir.empty() || !fs.find_first_file_w) return 0;
    if (!dir_exists_real(base_dir.c_str(), fs)) return 0;

    size_t removed = 0;
    WIN32_FIND_DATAW fd{};
    HANDLE h = fs.find_first_file_w((base_dir + L"\\pid_*").c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return 0;

    std::vector<std::wstring> dead_dirs;
    do
    {
        if ((fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0) continue;
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) continue;
        DWORD pid = 0;
        if (!parse_pid_dir_name(fd.cFileName, pid)) continue;
        if (pid == 0 || pid == self_pid) continue;
        if (!is_process_pid_alive(pid))
            dead_dirs.push_back(base_dir + L"\\" + fd.cFileName);
    } while (FindNextFileW(h, &fd));
    FindClose(h);

    for (const auto& d : dead_dirs)
    {
        if (remove_dir_recursive_safe(d, fs))
            ++removed;
    }
    return removed;
}

UnityTempPlan prepare_unity_temp_plan(const std::wstring& data_dir,
                                      const std::wstring& local_low_override,
                                      DWORD self_pid)
{
    UnityTempPlan plan;
    const RealFsApi fs = default_real_fs_api();
    const DWORD pid = self_pid != 0 ? self_pid : GetCurrentProcessId();

    std::wstring local_low = local_low_override.empty() ? std::wstring() : strip_trailing_seps(local_low_override);
    if (local_low.empty() && !resolve_local_low_dir(local_low))
        return plan;

    plan.src_dir = local_low + L"\\Unity\\Temp";
    const std::wstring pid_folder = L"pid_" + std::to_wstring(pid);

    // 优先方案: 与 AssetBundles 同卷平级(<data_dir>\com.unity.addressables\.cesium-temp\pid_<pid>),
    // 使 MoveFileExW 退化为微秒级同卷原子重命名, 且放在 AssetBundles 外侧不干扰缓存计数。
    if (!data_dir.empty())
    {
        const std::wstring clean_data = strip_trailing_seps(data_dir);
        if (dir_exists_real(clean_data.c_str(), fs))
        {
            const std::wstring primary_base = clean_data + L"\\com.unity.addressables\\.cesium-temp";
            const std::wstring primary_dst = primary_base + L"\\" + pid_folder;
            if (probe_dir_writable(primary_dst, fs))
            {
                // 尽力确保源目录 LocalLow\Unity\Temp 存在, 避免未挂钩 API(如 GetDiskFreeSpaceExW)在新用户环境报 PATH_NOT_FOUND
                ensure_dir_real(plan.src_dir, fs);
                plan.active = true;
                plan.same_volume_as_data = true;
                plan.base_dir = primary_base;
                plan.dst_dir = primary_dst;
                plan.stale_dirs_removed = gc_stale_pid_dirs(primary_base, pid, fs);
                return plan;
            }
        }
    }

    // 降级方案: 游戏目录只读(如非管理员 Program Files)时, 仍按 PID 隔离在 LocalLow\Unity\Temp_cesium 下。
    const std::wstring fallback_base = local_low + L"\\Unity\\Temp_cesium";
    const std::wstring fallback_dst = fallback_base + L"\\" + pid_folder;
    if (probe_dir_writable(fallback_dst, fs))
    {
        ensure_dir_real(plan.src_dir, fs);
        plan.active = true;
        plan.same_volume_as_data = false;
        plan.base_dir = fallback_base;
        plan.dst_dir = fallback_dst;
        plan.stale_dirs_removed = gc_stale_pid_dirs(fallback_base, pid, fs);
    }
    return plan;
}

} // namespace cesium::fsredir
