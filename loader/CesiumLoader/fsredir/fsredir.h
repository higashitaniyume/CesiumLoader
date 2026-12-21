// fsredir.h - 进程内文件 API 前缀重定向与多开 AssetBundles 缓存护盾
//
// 职责一(多 profile 隔离):
//   把游戏对 <LocalLow>\<company>\<product> 的读写改写到 profile 目录:
//   CreateFileW / CreateDirectoryW / RemoveDirectoryW / DeleteFileW / SetFileAttributesW /
//   GetFileAttributesW(Ex) / FindFirstFileW(Ex) / MoveFileW(Ex) / CopyFileW / CopyFileExW / ReplaceFileW
//   (CopyFileExW 不能漏: il2cpp 的 System.IO.File.Copy 走 CopyFileExW。)
//
// 职责二(共享 AssetBundles 缓存护盾, 默认档与多开档均启用):
//   1. 热缓存 __info 冗余覆写旁路 NUL + SetFileAttributesW 空操作, 消除独占截断锁;
//   2. __info 读补全共享位 + 瞬时重试, __data 只读去 FILE_SHARE_DELETE 并补 error 2 短重试;
//   3. 跨进程同行检测 + 完整包禁删护盾(多开时拒绝删除完整 cached bundle 触发 Unity 原生 mem:/ 回退,
//      单开与坏包自愈完全放行);
//   4. LocalLow\Unity\Temp 按 PID 重定向到 <data_dir>\com.unity.addressables\.cesium-temp\pid_<pid>,
//      与 AssetBundles 同卷实现原子 MoveFileExW, 启动清理死 PID, 退出清理自身目录。
//
// 调用方注意: install() 必须在游戏开始读写账号/资源文件之前调用(引导线程里
// Sleep(1500) 之后即可 —— 实测游戏自身的文件访问都在 il2cpp 就绪后, >= 5s)。

#pragma once

#include <cstdint>
#include <string>

namespace cesium::fsredir
{

struct InstallOptions
{
    std::wstring profile_src;           // 空 = 不做 LocalLow profile 重定向(默认档)
    std::wstring profile_dst;
    std::wstring data_dir;              // 游戏 *_Data 目录(用于同行槽位与同卷 Unity\Temp)
    bool bundle_shield_enabled = true;  // 共享 AssetBundles 缓存护盾(可用 CESIUM_BUNDLE_SHIELD=0 紧急关闭)
};

struct ShieldStats
{
    uint64_t info_writes_suppressed = 0;
    uint64_t info_read_recovered = 0;
    uint64_t data_retries = 0;
    uint64_t data_recovered = 0;
    uint64_t intact_deletes_blocked = 0;
    uint64_t bundle_open_failures = 0;
    uint64_t unity_temp_rewrites = 0;
};

// 安装文件重定向与/或共享 AssetBundles 缓存护盾。幂等; 失败只记日志并返回 false。
bool install(const InstallOptions& options);

// 兼容旧两参接口: 安装 profile 重定向并默认启用缓存护盾。
bool install(const std::wstring& source_dir, const std::wstring& target_dir);

// 任意能力(profile 重定向或缓存护盾)已装好并生效。
bool active();

// profile 前缀重定向是否激活。
bool profile_active();

// AssetBundles 缓存护盾是否激活。
bool bundle_shield_active();

// 获取当前进程的缓存护盾运行统计。
ShieldStats stats();

// 正常退出时清理本进程的 Unity\Temp 目录并释放同行互斥体槽位(使用未挂钩的 Real_* API)。
void cleanup_temp_dir();

} // namespace cesium::fsredir
