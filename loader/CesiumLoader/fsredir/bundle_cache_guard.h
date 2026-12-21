// bundle_cache_guard.h - Unity Addressables 共享 AssetBundles 缓存护盾核心策略
//
// 从 fsredir.cpp 的 MinHook 壳解耦出的纯策略与原生辅助模块(不依赖 MinHook / spdlog),
// 便于原生单元测试直接链接验证。
//
// 解决多开场景(热缓存连打 + 冷启动并发下载)下共享 *_Data\com.unity.addressables\AssetBundles 的竞态:
//   1. 精确识别 AssetBundles 路径(兼容 \\?\、正反斜杠、*_monoscripts/*_unitybuiltinshaders 等非 32-hex 外层名);
//   2. 判定冗余 __info 写旁路条件(已有有效 __info + __data);
//   3. 判定完整缓存包(UnityFS/UnityRaw/UnityWeb 头 + 有效 __info 或 10s 内刚落盘的提交窗口);
//   4. 基于物理规范路径(消解 NTFS junction)的命名内核互斥体同行槽位(崩溃由 OS 自动回收, 永不 Wait);
//   5. LocalLow\Unity\Temp 同卷按 PID 重定向计划与死 PID 残留目录清理。

#pragma once

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include <cstddef>
#include <cstdint>
#include <string>

namespace cesium::fsredir
{

enum class BundlePathKind
{
    None,
    RootInfo,    // ...\AssetBundles\__info
    EntryDir,    // ...\AssetBundles\<outer>\<hash32>
    EntryData,   // ...\AssetBundles\<outer>\<hash32>\__data
    EntryInfo,   // ...\AssetBundles\<outer>\<hash32>\__info
    EntryOther,  // ...\AssetBundles\<outer>\<hash32>\<other>
};

struct BundlePathInfo
{
    BundlePathKind kind = BundlePathKind::None;
    size_t bundle_root_len = 0; // 从路径起始到 ...\AssetBundles 末尾的长度
    size_t outer_dir_len = 0;   // 从路径起始到 ...\AssetBundles\<outer> 末尾的长度
    size_t entry_dir_len = 0;   // 从路径起始到 ...\AssetBundles\<outer>\<hash32> 末尾的长度
};

// 真实(未挂钩) Win32 文件 API 表: 保证护盾内部绝不重入已被 MinHook 拦截的函数,
// 同时允许单元测试直接传入原始 kernel32 函数。
struct RealFsApi
{
    HANDLE(WINAPI* create_file_w)(LPCWSTR, DWORD, DWORD, LPSECURITY_ATTRIBUTES, DWORD, DWORD, HANDLE) = nullptr;
    BOOL(WINAPI* create_directory_w)(LPCWSTR, LPSECURITY_ATTRIBUTES) = nullptr;
    BOOL(WINAPI* remove_directory_w)(LPCWSTR) = nullptr;
    BOOL(WINAPI* delete_file_w)(LPCWSTR) = nullptr;
    DWORD(WINAPI* get_file_attributes_w)(LPCWSTR) = nullptr;
    BOOL(WINAPI* get_file_attributes_ex_w)(LPCWSTR, GET_FILEEX_INFO_LEVELS, LPVOID) = nullptr;
    BOOL(WINAPI* set_file_attributes_w)(LPCWSTR, DWORD) = nullptr;
    HANDLE(WINAPI* find_first_file_w)(LPCWSTR, LPWIN32_FIND_DATAW) = nullptr;
};

// 返回直接指向 kernel32 API 的表(安装 hook 之前与单元测试使用)。
RealFsApi default_real_fs_api() noexcept;

// 零堆分配路径分类器:
//   - 兼容 \\?\、\??\、正反斜杠、大小写与目录尾随斜杠;
//   - 忽略相对路径、UNC 路径与 AssetBundles 目录之外的任何同名文件;
//   - 要求内层目录名为 32 位十六进制 Hash128, 外层目录为合法包名(含 *_monoscripts 等非纯 hex 名)。
BundlePathInfo parse_bundle_path(const wchar_t* path) noexcept;

// 校验数据前缀是否为合法 Unity AssetBundle 魔数 (UnityFS\0 / UnityRaw / UnityWeb)。
bool has_valid_unity_bundle_magic(const void* data, size_t size) noexcept;

// 判断 regular file 是否存在且大小 >= min_bytes。
bool file_exists_min_size(const wchar_t* path, uint64_t min_bytes, const RealFsApi& fs) noexcept;

// 判断目录是否存在。
bool dir_exists_real(const wchar_t* path, const RealFsApi& fs) noexcept;

// 前置声明
class PeerRegistry;

// 判断 EntryInfo 写操作是否属于可旁路的冗余刷新:
//   - 已有有效 __info (>= 8B) 且兄弟 __data (>= 16B);
//   - 且 (__info 在 24 小时内刚更新过, 或当前处于多开态有其它存活同行)。
// 这样多开态 100% 消除独占截断写锁, 而单开态每隔 24 小时仍放行一次刷新, 避免 150 天 ExpirationDelay 过期。
bool should_suppress_entry_info_write(const wchar_t* info_path,
                                      const BundlePathInfo& bp,
                                      const RealFsApi& fs,
                                      PeerRegistry* peers = nullptr) noexcept;

// 判断 AssetBundles\<outer>\<hash32> 是否为完整有效包:
//   - __data 存在(非目录)、大小 >= 16B、头部为合法 UnityFS/UnityRaw/UnityWeb 魔数
//     (若打开 __data 遇 ERROR_SHARING_VIOLATION, 说明另一进程正独占写入, 同样视为受保护);
//   - 且 __info 存在(>= 8B) 或 __data 在最近 10 秒内刚写入(覆盖 MoveCacheFile -> WriteEntryInfoFile 瞬态窗口)。
bool is_intact_bundle_entry(const std::wstring& entry_dir, const RealFsApi& fs) noexcept;

// 消解 NTFS junction/symlink(支持路径本身尚未创建时回溯最近存在祖先)并归一化小写反斜杠。
std::wstring canonicalize_path_for_hash(const std::wstring& path, const RealFsApi& fs);

// 对规范路径计算 64-bit FNV-1a 哈希。
uint64_t hash_canonical_path(const std::wstring& canonical_path) noexcept;

// 多开同行检测注册表:
//   以物理规范路径哈希为键, 在 Local\CesiumABPeer_<hash16>_<slot> (slot=0..15) 认领一个命名互斥体。
//   从不 WaitForSingleObject, 仅用句柄存活表示在线实例; 崩溃/强杀后由 Windows 内核自动销毁, 零残留。
class PeerRegistry
{
public:
    static constexpr int kMaxSlots = 16;
    static constexpr size_t kMaxTrackedRoots = 4;

    PeerRegistry() noexcept;
    ~PeerRegistry() noexcept;

    PeerRegistry(const PeerRegistry&) = delete;
    PeerRegistry& operator=(const PeerRegistry&) = delete;

    // 认领给定 AssetBundles 根目录对应的同行槽位(按物理哈希幂等)。返回物理哈希(失败返回 0)。
    uint64_t register_root(const std::wstring& bundle_root, const RealFsApi& fs);

    // 探测是否存在至少一个其它存活实例共享同一物理 AssetBundles 根目录。
    bool has_other_live_peers(const std::wstring& bundle_root, const RealFsApi& fs);

    // 显式释放本进程占有的全部互斥体句柄(正常退出或单元测试清理)。
    void release_all() noexcept;

    size_t registered_count() const noexcept;
    int primary_slot() const noexcept;
    uint64_t primary_hash() const noexcept;

private:
    struct RootEntry
    {
        std::wstring raw_lower;
        uint64_t hash = 0;
        int my_slot = -1;
        HANDLE mutex = nullptr;
    };

    uint64_t find_or_register_locked(const std::wstring& bundle_root,
                                     const std::wstring& raw_lower,
                                     const RealFsApi& fs,
                                     int& out_my_slot);

    mutable SRWLOCK lock_;
    RootEntry entries_[kMaxTrackedRoots];
    size_t count_ = 0;
};

// 解析当前用户的 LocalAppDataLow 目录(优先 SHGetKnownFolderPath(FOLDERID_LocalAppDataLow), 回退环境变量)。
bool resolve_local_low_dir(std::wstring& out);

// Unity\Temp 重定向规划结果:
//   src_dir = <LocalLow>\Unity\Temp
//   dst_dir = <data_dir>\com.unity.addressables\.cesium-temp\pid_<pid> (与 AssetBundles 同卷)
//             或回退 <LocalLow>\Unity\Temp_cesium\pid_<pid>
struct UnityTempPlan
{
    bool active = false;
    bool same_volume_as_data = false;
    std::wstring src_dir;
    std::wstring dst_dir;
    std::wstring base_dir;
    size_t stale_dirs_removed = 0;
};

// 规划并初始化当前进程的 Unity\Temp 重定向目录, 同时清理 base_dir 下已退出 PID 的残留目录。
// local_low_override 与 self_pid 仅在单元测试时显式传入(默认 0/空使用真实系统值)。
UnityTempPlan prepare_unity_temp_plan(const std::wstring& data_dir,
                                      const std::wstring& local_low_override = L"",
                                      DWORD self_pid = 0);

// 检测指定 PID 是否仍存活(遇到 ERROR_ACCESS_DENIED 视为存活, 避免误删提权进程目录)。
bool is_process_pid_alive(DWORD pid) noexcept;

// 清理 base_dir 下所有已退出进程的 pid_* 子目录(忽略 self_pid 与存活 PID, 不跟随重解析点)。
size_t gc_stale_pid_dirs(const std::wstring& base_dir, DWORD self_pid, const RealFsApi& fs);

// 安全递归删除目录(不跟随 NTFS junction/symlink, 有深度上限)。
bool remove_dir_recursive_safe(const std::wstring& dir, const RealFsApi& fs, int max_depth = 16);

} // namespace cesium::fsredir
