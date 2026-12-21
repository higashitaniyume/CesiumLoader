// test_bundle_cache_guard.cpp - AssetBundles 共享缓存护盾单元测试 + MinHook 端到端并发压测
//
// 覆盖 6 组场景:
//   1. parse_bundle_path 路径分类(标准、非 hex 外层如 *_monoscripts、正斜杠、\\?\、大小写与负例);
//   2. 热缓存冗余 __info 写旁路 NUL + SetFileAttributesW 空操作(磁盘字节与 mtime 不变)及首次落盘放行;
//   3. __data 只读收紧 FILE_SHARE_READ: 8 线程并发读全成功, 独立无钩子子进程 DeleteFileW 遇 SHARING_VIOLATION;
//   4. 同行互斥体槽位 + NTFS junction 规范化归并 + 完整包禁删护盾 / 新提交窗口 / 坏包自愈 / 单开全放行;
//   5. LocalLow\Unity\Temp 同卷重定向 + 同卷原子 MoveFileExW + 死 PID GC / 活 PID 保留 + 退出清理;
//   6. 4 线程高强度热缓存连打 + 冷启动并发发布压测(0 失败、0 缓存损坏)。
//
// 运行: pwsh -File tests\native\run-native-tests.ps1

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

#include "../../loader/CesiumLoader/fsredir/bundle_cache_guard.h"
#include "../../loader/CesiumLoader/fsredir/fsredir.h"
#include "../../loader/CesiumLoader/platform/loader.h"

#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace fs = std::filesystem;
using namespace cesium::fsredir;

// ---------- fsredir.cpp 所需的轻量日志桩 ----------

namespace
{

std::mutex g_log_mtx;
std::vector<std::string> g_logs;

} // namespace

void log_line(const char* msg)
{
    if (!msg) return;
    std::lock_guard<std::mutex> lk(g_log_mtx);
    g_logs.emplace_back(msg);
}

void log_line(const std::string& msg)
{
    std::lock_guard<std::mutex> lk(g_log_mtx);
    g_logs.push_back(msg);
}

void log_line(const std::wstring&)
{
}

namespace
{

int g_total = 0;
int g_fail = 0;

void check(const std::string& name, bool ok, const std::string& detail = "")
{
    ++g_total;
    if (!ok)
    {
        ++g_fail;
        std::cout << "  [FAIL] " << name << ": " << detail << "\n";
    }
}

struct TempDir
{
    fs::path root;

    explicit TempDir(const std::wstring& prefix)
    {
        std::error_code ec;
        fs::path base = fs::temp_directory_path(ec);
        root = base / (prefix + L"_" + std::to_wstring(GetCurrentProcessId()) + L"_" +
                       std::to_wstring(GetTickCount64()));
        fs::create_directories(root, ec);
    }

    ~TempDir()
    {
        // 用安全递归删除(不跟随 junction)清理临时目录
        remove_dir_recursive_safe(root.wstring(), default_real_fs_api());
    }
};

std::string make_valid_unityfs_payload(size_t extra_bytes = 240)
{
    std::string s("UnityFS\0", 8);
    s.append(extra_bytes, 'X');
    return s;
}

std::string make_valid_info_payload()
{
    return "-1\n1796994604\n1\n__data\n";
}

bool write_raw_file(const fs::path& p, const std::string& bytes)
{
    std::error_code ec;
    fs::create_directories(p.parent_path(), ec);
    HANDLE h = CreateFileW(p.c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    const BOOL ok = WriteFile(h, bytes.data(), static_cast<DWORD>(bytes.size()), &written, nullptr);
    CloseHandle(h);
    return ok != FALSE && written == bytes.size();
}

std::string read_raw_file(const fs::path& p)
{
    HANDLE h = CreateFileW(p.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return {};
    LARGE_INTEGER sz{};
    if (!GetFileSizeEx(h, &sz) || sz.QuadPart <= 0 || sz.QuadPart > 16 * 1024 * 1024)
    {
        CloseHandle(h);
        return {};
    }
    std::string out(static_cast<size_t>(sz.QuadPart), '\0');
    DWORD got = 0;
    const BOOL ok = ReadFile(h, &out[0], static_cast<DWORD>(out.size()), &got, nullptr);
    CloseHandle(h);
    if (!ok) return {};
    out.resize(got);
    return out;
}

bool get_file_mtime(const fs::path& p, FILETIME& out)
{
    WIN32_FILE_ATTRIBUTE_DATA d{};
    if (!GetFileAttributesExW(p.c_str(), GetFileExInfoStandard, &d)) return false;
    out = d.ftLastWriteTime;
    return true;
}

bool set_file_mtime_seconds_ago(const fs::path& p, uint64_t seconds_ago)
{
    HANDLE h = CreateFileW(p.c_str(), FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    FILETIME now{};
    GetSystemTimeAsFileTime(&now);
    ULARGE_INTEGER u{};
    u.LowPart = now.dwLowDateTime;
    u.HighPart = now.dwHighDateTime;
    u.QuadPart -= seconds_ago * 10000000ULL;
    FILETIME past{};
    past.dwLowDateTime = u.LowPart;
    past.dwHighDateTime = u.HighPart;
    const BOOL ok = SetFileTime(h, nullptr, nullptr, &past);
    CloseHandle(h);
    return ok != FALSE;
}

std::wstring self_exe_path()
{
    wchar_t buf[1024] = {};
    const DWORD n = GetModuleFileNameW(nullptr, buf, 1024);
    return n > 0 ? std::wstring(buf, n) : std::wstring();
}

bool spawn_child(const std::wstring& args, PROCESS_INFORMATION& pi)
{
    ZeroMemory(&pi, sizeof(pi));
    STARTUPINFOW si{};
    si.cb = sizeof(si);
    std::wstring cmd = L"\"" + self_exe_path() + L"\" " + args;
    std::vector<wchar_t> mutable_cmd(cmd.begin(), cmd.end());
    mutable_cmd.push_back(L'\0');
    return CreateProcessW(nullptr, mutable_cmd.data(), nullptr, nullptr, FALSE,
                          CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi) != FALSE;
}

bool create_ntfs_junction(const fs::path& link_path, const fs::path& target_path)
{
    std::wstring cmd = L"cmd.exe /c mklink /J \"" + link_path.wstring() + L"\" \"" + target_path.wstring() + L"\" >nul 2>nul";
    std::vector<wchar_t> mutable_cmd(cmd.begin(), cmd.end());
    mutable_cmd.push_back(L'\0');
    STARTUPINFOW si{};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(nullptr, mutable_cmd.data(), nullptr, nullptr, FALSE,
                        CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
        return false;
    WaitForSingleObject(pi.hProcess, 5000);
    DWORD code = 1;
    GetExitCodeProcess(pi.hProcess, &code);
    CloseHandle(pi.hThread);
    CloseHandle(pi.hProcess);
    return code == 0;
}

// ---------- 子进程辅助模式(无 hook, 模拟独立进程行为) ----------

int run_child_mode(int argc, wchar_t** argv)
{
    const std::wstring mode = argv[1];

    if (mode == L"--child-exit")
    {
        return 0;
    }

    if (mode == L"--child-try-delete" && argc >= 3)
    {
        const BOOL ok = DeleteFileW(argv[2]);
        if (ok) return 0; // 删除成功(不期望发生)
        return static_cast<int>(GetLastError());
    }

    if (mode == L"--child-peer" && argc >= 5)
    {
        // argv[2] = bundle_root, argv[3] = ready_event, argv[4] = stop_event
        PeerRegistry peer;
        const uint64_t h = peer.register_root(argv[2], default_real_fs_api());
        HANDLE ready = OpenEventW(EVENT_MODIFY_STATE, FALSE, argv[3]);
        if (ready)
        {
            if (h != 0) SetEvent(ready);
            CloseHandle(ready);
        }
        HANDLE stop = OpenEventW(SYNCHRONIZE, FALSE, argv[4]);
        if (stop)
        {
            WaitForSingleObject(stop, 15000);
            CloseHandle(stop);
        }
        peer.release_all();
        return 0;
    }

    return 2;
}

// ---------- 测试套件 1: 路径分类 ----------

void test_path_classification()
{
    std::cout << "  [1] parse_bundle_path 路径分类测试\n";

    const wchar_t* hash_a = L"3ceeb2399771936370f1d7310724f5a3";
    const wchar_t* hash_b = L"1ba25690f74a2232c1915df4f62a9f45";

    // RootInfo
    {
        const std::wstring p = L"F:\\Games\\AstralParty_CN_Data\\com.unity.addressables\\AssetBundles\\__info";
        const auto bp = parse_bundle_path(p.c_str());
        check("parse_root_info_kind", bp.kind == BundlePathKind::RootInfo, "expected RootInfo");
        check("parse_root_info_root_len",
              p.substr(0, bp.bundle_root_len) == L"F:\\Games\\AstralParty_CN_Data\\com.unity.addressables\\AssetBundles",
              "root span mismatch");
    }

    // EntryData (standard 32-hex outer + 32-hex inner)
    {
        const std::wstring p = std::wstring(L"F:\\Game_Data\\com.unity.addressables\\AssetBundles\\") +
                               hash_a + L"\\" + hash_b + L"\\__data";
        const auto bp = parse_bundle_path(p.c_str());
        check("parse_entry_data_kind", bp.kind == BundlePathKind::EntryData, "expected EntryData");
        check("parse_entry_data_entry_dir",
              p.substr(0, bp.entry_dir_len) ==
                  std::wstring(L"F:\\Game_Data\\com.unity.addressables\\AssetBundles\\") + hash_a + L"\\" + hash_b,
              "entry_dir mismatch");
        check("parse_entry_data_outer_dir",
              p.substr(0, bp.outer_dir_len) ==
                  std::wstring(L"F:\\Game_Data\\com.unity.addressables\\AssetBundles\\") + hash_a,
              "outer_dir mismatch");
    }

    // Non-32-hex outer (*_monoscripts, *_unitybuiltinshaders) + forward slashes + uppercase
    {
        const std::wstring p =
            L"f:/games/AstralParty_CN_Data/com.unity.addressables/ASSETBUNDLES/"
            L"d378a400cd591b0e2512cccc66880dca_monoscripts/1BA25690F74A2232C1915DF4F62A9F45/__INFO";
        const auto bp = parse_bundle_path(p.c_str());
        check("parse_monoscripts_entry_info", bp.kind == BundlePathKind::EntryInfo, "expected EntryInfo for *_monoscripts");
    }

    // EntryDir with trailing slash + \\?\ prefix
    {
        const std::wstring p = std::wstring(L"\\\\?\\C:\\Data\\AssetBundles\\d378a400cd591b0e2512cccc66880dca_unitybuiltinshaders\\") +
                               hash_b + L"\\";
        const auto bp = parse_bundle_path(p.c_str());
        check("parse_long_path_entry_dir", bp.kind == BundlePathKind::EntryDir, "expected EntryDir");
        check("parse_long_path_entry_dir_span",
              p.substr(0, bp.entry_dir_len) ==
                  std::wstring(L"\\\\?\\C:\\Data\\AssetBundles\\d378a400cd591b0e2512cccc66880dca_unitybuiltinshaders\\") + hash_b,
              "long path entry_dir span mismatch");
    }

    // EntryOther
    {
        const std::wstring p = std::wstring(L"\\??\\D:\\AssetBundles\\") + hash_a + L"\\" + hash_b + L"\\__lock";
        const auto bp = parse_bundle_path(p.c_str());
        check("parse_entry_other", bp.kind == BundlePathKind::EntryOther, "expected EntryOther");
    }

    // Negative cases
    check("parse_neg_null", parse_bundle_path(nullptr).kind == BundlePathKind::None, "null should be None");
    check("parse_neg_empty", parse_bundle_path(L"").kind == BundlePathKind::None, "empty should be None");
    check("parse_neg_unc",
          parse_bundle_path(L"\\\\?\\UNC\\server\\share\\AssetBundles\\__info").kind == BundlePathKind::None,
          "UNC should be None");
    check("parse_neg_relative",
          parse_bundle_path(L"AssetBundles\\__info").kind == BundlePathKind::None,
          "relative path should be None");
    check("parse_neg_outside_assetbundles",
          parse_bundle_path((std::wstring(L"C:\\Temp\\") + hash_a + L"\\" + hash_b + L"\\__data").c_str()).kind == BundlePathKind::None,
          "outside AssetBundles should be None");
    check("parse_neg_non_hex_inner",
          parse_bundle_path(L"C:\\Data\\AssetBundles\\abc\\not_32_hex_chars\\__data").kind == BundlePathKind::None,
          "non-32-hex inner should be None");
    check("parse_neg_trailing_slash_on_file",
          parse_bundle_path((std::wstring(L"C:\\Data\\AssetBundles\\") + hash_a + L"\\" + hash_b + L"\\__data\\").c_str()).kind == BundlePathKind::EntryOther,
          "trailing slash on __data should not be EntryData");
}

// ---------- 测试套件 2-6: 真实 MinHook 端到端 + 多进程 + 并发压测 ----------

void test_end_to_end_shield()
{
    TempDir tmp(L"cesium_bundle_shield");
    const fs::path real_data = tmp.root / L"GameReal\\AstralParty_CN_Data";
    const fs::path shell_dir = tmp.root / L"ShellP1";
    const fs::path shell_data = shell_dir / L"AstralParty_CN_Data";
    const fs::path fake_local_low = tmp.root / L"LocalLow";
    const fs::path fake_profile_src = fake_local_low / L"feimo\\AstralParty_CN";
    const fs::path fake_profile_dst = fake_local_low / L"feimo\\AstralParty_CN_profiles\\p1";
    const fs::path real_ab = real_data / L"com.unity.addressables\\AssetBundles";
    const fs::path shell_ab = shell_data / L"com.unity.addressables\\AssetBundles";

    std::error_code ec;
    fs::create_directories(real_data, ec);
    fs::create_directories(shell_dir, ec);
    fs::create_directories(fake_local_low / L"Unity\\Temp", ec);
    fs::create_directories(fake_profile_src, ec);
    fs::create_directories(fake_profile_dst, ec);

    // 建 NTFS junction: ShellP1\AstralParty_CN_Data -> GameReal\AstralParty_CN_Data
    const bool junction_ok = create_ntfs_junction(shell_data, real_data);
    check("ntfs_junction_created", junction_ok, "mklink /J failed");

    // 4a. 在 AssetBundles 目录尚未创建前, 验证默认路径与 junction 路径 canonicalize 出相同哈希!
    if (junction_ok)
    {
        const RealFsApi raw = default_real_fs_api();
        const std::wstring c1 = canonicalize_path_for_hash(real_ab.wstring(), raw);
        const std::wstring c2 = canonicalize_path_for_hash(shell_ab.wstring(), raw);
        check("canonical_before_ab_exists", c1 == c2 && hash_canonical_path(c1) == hash_canonical_path(c2),
              "junction canonical mismatch before AssetBundles exists");
    }

    fs::create_directories(real_ab, ec);

    if (junction_ok)
    {
        const RealFsApi raw = default_real_fs_api();
        const std::wstring c1 = canonicalize_path_for_hash(real_ab.wstring(), raw);
        const std::wstring c2 = canonicalize_path_for_hash(shell_ab.wstring(), raw);
        check("canonical_after_ab_exists", c1 == c2 && hash_canonical_path(c1) == hash_canonical_path(c2),
              "junction canonical mismatch after AssetBundles exists");
    }

    // 5a. 死 PID GC & 活 PID 保留(使用真实子进程 PID, 绝不猜假 PID)
    std::cout << "  [2] 死 PID 清理与活 PID 保留测试\n";
    {
        // 启动一个立刻退出的子进程拿一个真实死 PID
        PROCESS_INFORMATION dead_pi{};
        check("spawn_dead_child", spawn_child(L"--child-exit", dead_pi), "CreateProcessW failed");
        WaitForSingleObject(dead_pi.hProcess, 5000);
        const DWORD dead_pid = dead_pi.dwProcessId;
        CloseHandle(dead_pi.hThread);
        CloseHandle(dead_pi.hProcess);

        check("dead_pid_not_alive", !is_process_pid_alive(dead_pid), "exited child still reported alive");
        check("self_pid_alive", is_process_pid_alive(GetCurrentProcessId()), "self pid not alive");

        // 启动一个存活子进程拿一个真实活 PID
        const std::wstring ev_ready_name = L"Local\\CesiumTestLiveReady_" + std::to_wstring(GetCurrentProcessId());
        const std::wstring ev_stop_name = L"Local\\CesiumTestLiveStop_" + std::to_wstring(GetCurrentProcessId());
        HANDLE ev_ready = CreateEventW(nullptr, TRUE, FALSE, ev_ready_name.c_str());
        HANDLE ev_stop = CreateEventW(nullptr, TRUE, FALSE, ev_stop_name.c_str());
        PROCESS_INFORMATION live_pi{};
        const std::wstring peer_args = L"--child-peer \"" + real_ab.wstring() + L"\" " + ev_ready_name + L" " + ev_stop_name;
        check("spawn_live_child_gc", spawn_child(peer_args, live_pi), "CreateProcessW live failed");
        WaitForSingleObject(ev_ready, 5000);
        const DWORD live_pid = live_pi.dwProcessId;

        const fs::path temp_base = real_data / L"com.unity.addressables\\.cesium-temp";
        const fs::path dead_dir = temp_base / (L"pid_" + std::to_wstring(dead_pid));
        const fs::path live_dir = temp_base / (L"pid_" + std::to_wstring(live_pid));
        write_raw_file(dead_dir / L"guid1\\__data", "stale");
        write_raw_file(live_dir / L"guid2\\__data", "live");

        const UnityTempPlan plan = prepare_unity_temp_plan(real_data.wstring(), fake_local_low.wstring(), GetCurrentProcessId());
        check("temp_plan_active", plan.active && plan.same_volume_as_data, "expected same-volume UnityTempPlan");
        check("temp_plan_removed_dead", plan.stale_dirs_removed == 1 && !fs::exists(dead_dir),
              "dead pid dir was not removed");
        check("temp_plan_kept_live", fs::exists(live_dir), "live pid dir was wrongly deleted");

        SetEvent(ev_stop);
        WaitForSingleObject(live_pi.hProcess, 5000);
        CloseHandle(live_pi.hThread);
        CloseHandle(live_pi.hProcess);
        CloseHandle(ev_ready);
        CloseHandle(ev_stop);
        remove_dir_recursive_safe(live_dir.wstring(), default_real_fs_api());
        remove_dir_recursive_safe(plan.dst_dir, default_real_fs_api());
    }

    // ---- 安装真实 fsredir MinHook 钩子 ----
    std::cout << "  [3] 安装真实 fsredir MinHook 钩子并测试冗余 __info 旁路 / __data 防删 / 完整包禁删护盾\n";
    InstallOptions opts;
    opts.profile_src = fake_profile_src.wstring();
    opts.profile_dst = fake_profile_dst.wstring();
    opts.data_dir = (junction_ok ? shell_data : real_data).wstring();
    opts.bundle_shield_enabled = true;

    const bool installed = cesium::fsredir::install(opts);
    check("fsredir_install", installed && cesium::fsredir::active() && cesium::fsredir::bundle_shield_active(),
          "fsredir::install failed");

    const fs::path active_ab = junction_ok ? shell_ab : real_ab;
    const std::wstring outer1 = L"3ceeb2399771936370f1d7310724f5a3";
    const std::wstring inner1 = L"1ba25690f74a2232c1915df4f62a9f45";
    const fs::path entry1 = active_ab / outer1 / inner1;
    const fs::path data1 = entry1 / L"__data";
    const fs::path info1 = entry1 / L"__info";

    // Suite 2: 首次 __info 写正常落盘; 已有有效 __info + __data 时写旁路 NUL
    {
        check("seed_data1", write_raw_file(data1, make_valid_unityfs_payload()), "failed to seed __data");

        // 首次写 __info (不存在 -> 不应被旁路)
        const std::string info_content = make_valid_info_payload();
        HANDLE hw = CreateFileW(info1.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        check("first_info_write_open", hw != INVALID_HANDLE_VALUE, "first __info write failed");
        if (hw != INVALID_HANDLE_VALUE)
        {
            DWORD w = 0;
            WriteFile(hw, info_content.data(), static_cast<DWORD>(info_content.size()), &w, nullptr);
            CloseHandle(hw);
        }
        check("first_info_write_persisted", read_raw_file(info1) == info_content, "first __info not persisted to disk");

        // 把 __info 的 mtime 设成 120 秒前, 验证后续冗余写不会改内容也不会碰 mtime
        check("backdate_info_mtime", set_file_mtime_seconds_ago(info1, 120), "failed to backdate mtime");
        FILETIME mtime_before{};
        get_file_mtime(info1, mtime_before);
        const uint64_t suppressed_before = cesium::fsredir::stats().info_writes_suppressed;

        // 模拟 Unity WriteEntryInfoFile: CreateFileW(WRITE, share=0, CREATE_ALWAYS) -> SetFileAttributesW -> WriteFile -> CloseHandle
        HANDLE hdup = CreateFileW(info1.c_str(), FILE_GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        check("redundant_info_write_returns_handle", hdup != INVALID_HANDLE_VALUE, "NUL bypass failed");
        const BOOL attr_ok = SetFileAttributesW(info1.c_str(), FILE_ATTRIBUTE_NORMAL);
        check("redundant_info_setattr_ok", attr_ok != FALSE, "SetFileAttributesW bypass failed");
        if (hdup != INVALID_HANDLE_VALUE)
        {
            const std::string bogus = "OVERWRITTEN_GARBAGE_999999";
            DWORD w = 0;
            const BOOL wok = WriteFile(hdup, bogus.data(), static_cast<DWORD>(bogus.size()), &w, nullptr);
            CloseHandle(hdup);
            check("redundant_info_writefile_ok", wok != FALSE && w == bogus.size(), "WriteFile to NUL failed");
        }

        FILETIME mtime_after{};
        get_file_mtime(info1, mtime_after);
        check("redundant_info_disk_unchanged", read_raw_file(info1) == info_content,
              "disk __info bytes were modified despite NUL bypass");
        check("redundant_info_mtime_unchanged",
              mtime_before.dwLowDateTime == mtime_after.dwLowDateTime &&
              mtime_before.dwHighDateTime == mtime_after.dwHighDateTime,
              "disk __info mtime changed despite NUL bypass");
        check("redundant_info_counter_inc",
              cesium::fsredir::stats().info_writes_suppressed > suppressed_before,
              "info_writes_suppressed did not increment");

        // 2b. __info 瞬时 error 2 恢复: 兄弟 __data 已在, __info 60ms 后落盘 -> 读自动重试成功
        const fs::path entry_info_race = active_ab / outer1 / L"77777777777777777777777777777777";
        write_raw_file(entry_info_race / L"__data", make_valid_unityfs_payload());
        const uint64_t info_rec_before = cesium::fsredir::stats().info_read_recovered;
        std::thread info_writer([&] {
            Sleep(60);
            write_raw_file(entry_info_race / L"__info", make_valid_info_payload());
        });
        HANDLE hri_race = CreateFileW((entry_info_race / L"__info").c_str(), GENERIC_READ, FILE_SHARE_READ,
                                      nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        info_writer.join();
        check("info_read_recovers_transient_error2", hri_race != INVALID_HANDLE_VALUE,
              "__info read did not recover when sibling __data existed");
        if (hri_race != INVALID_HANDLE_VALUE) CloseHandle(hri_race);
        check("info_read_recovered_counter_inc",
              cesium::fsredir::stats().info_read_recovered > info_rec_before,
              "info_read_recovered did not increment");

        // 2c. 真缓存未命中(__data 也不存在): __info 读必须 0 次重试快速返回 ERROR_FILE_NOT_FOUND
        const fs::path entry_miss = active_ab / outer1 / L"88888888888888888888888888888888";
        const auto t_miss_start = std::chrono::steady_clock::now();
        HANDLE h_miss = CreateFileW((entry_miss / L"__info").c_str(), GENERIC_READ, FILE_SHARE_READ,
                                    nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        const DWORD miss_err = GetLastError();
        const auto miss_ms = std::chrono::duration_cast<std::chrono::milliseconds>(
                                 std::chrono::steady_clock::now() - t_miss_start)
                                 .count();
        check("info_read_true_miss_fast",
              h_miss == INVALID_HANDLE_VALUE &&
                  (miss_err == ERROR_FILE_NOT_FOUND || miss_err == ERROR_PATH_NOT_FOUND) &&
                  miss_ms < 50,
              "true cache miss took too long or wrong err: ms=" + std::to_string(miss_ms) +
                  " err=" + std::to_string(miss_err));

        // 3b. __data 瞬时 error 2 恢复: outer 目录已存在, <inner>\__data 60ms 后原子出现 -> 读自动重试成功
        const fs::path entry_data_race = active_ab / outer1 / L"99999999999999999999999999999999";
        const uint64_t data_rec_before = cesium::fsredir::stats().data_recovered;
        std::thread data_writer([&] {
            Sleep(60);
            write_raw_file(entry_data_race / L"__data", make_valid_unityfs_payload());
        });
        HANDLE hrd_race = CreateFileW((entry_data_race / L"__data").c_str(), GENERIC_READ,
                                      FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                      nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        data_writer.join();
        check("data_read_recovers_transient_error2", hrd_race != INVALID_HANDLE_VALUE,
              "__data read did not recover when outer dir existed");
        if (hrd_race != INVALID_HANDLE_VALUE) CloseHandle(hrd_race);
        check("data_read_recovered_counter_inc",
              cesium::fsredir::stats().data_recovered > data_rec_before,
              "data_recovered did not increment");
    }

    // Suite 3: __data 只读收紧 FILE_SHARE_READ: 8 线程并发读全成功, 无钩子子进程无法删除
    {
        HANDLE hr = CreateFileW(data1.c_str(), GENERIC_READ,
                                FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        check("data1_read_open", hr != INVALID_HANDLE_VALUE, "failed to open __data for read");

        // 8 线程同时打开并读取 __data
        std::atomic<int> read_ok{ 0 };
        std::vector<std::thread> readers;
        for (int t = 0; t < 8; ++t)
        {
            readers.emplace_back([&] {
                HANDLE h = CreateFileW(data1.c_str(), GENERIC_READ,
                                       FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                       nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
                if (h != INVALID_HANDLE_VALUE)
                {
                    char hdr[8] = {};
                    DWORD got = 0;
                    if (ReadFile(h, hdr, 8, &got, nullptr) && has_valid_unity_bundle_magic(hdr, got))
                        read_ok.fetch_add(1);
                    CloseHandle(h);
                }
            });
        }
        for (auto& th : readers) th.join();
        check("data1_8_concurrent_readers", read_ok.load() == 8, "expected 8 concurrent readers to succeed");

        // 独立无钩子子进程尝试 DeleteFileW(__data) -> 内核必须拒绝(ERROR_SHARING_VIOLATION = 32)
        PROCESS_INFORMATION del_pi{};
        check("spawn_unhooked_deleter", spawn_child(L"--child-try-delete \"" + data1.wstring() + L"\"", del_pi),
              "spawn child deleter failed");
        WaitForSingleObject(del_pi.hProcess, 5000);
        DWORD del_code = 0;
        GetExitCodeProcess(del_pi.hProcess, &del_code);
        CloseHandle(del_pi.hThread);
        CloseHandle(del_pi.hProcess);
        check("kernel_blocks_delete_while_reading", del_code == ERROR_SHARING_VIOLATION,
              "expected ERROR_SHARING_VIOLATION(32) from unhooked child, got " + std::to_string(del_code));
        check("data1_still_exists_after_delete_attempt", fs::exists(data1), "__data disappeared");

        if (hr != INVALID_HANDLE_VALUE) CloseHandle(hr);
    }

    // Suite 4: 多开同行(独立子进程通过另一侧路径 real_ab 注册) + 完整包禁删护盾 / 新提交窗口 / 坏包自愈 / 单开全放行
    {
        const std::wstring ev_ready_name = L"Local\\CesiumTestPeerReady_" + std::to_wstring(GetCurrentProcessId());
        const std::wstring ev_stop_name = L"Local\\CesiumTestPeerStop_" + std::to_wstring(GetCurrentProcessId());
        HANDLE ev_ready = CreateEventW(nullptr, TRUE, FALSE, ev_ready_name.c_str());
        HANDLE ev_stop = CreateEventW(nullptr, TRUE, FALSE, ev_stop_name.c_str());

        // 子进程用 real_ab(原路径), 主进程用 shell_ab(junction 路径): 验证跨 junction 同行检测!
        PROCESS_INFORMATION peer_pi{};
        const std::wstring peer_args = L"--child-peer \"" + real_ab.wstring() + L"\" " + ev_ready_name + L" " + ev_stop_name;
        check("spawn_peer_child", spawn_child(peer_args, peer_pi), "spawn peer failed");
        const DWORD wait_r = WaitForSingleObject(ev_ready, 5000);
        check("peer_child_ready", wait_r == WAIT_OBJECT_0, "peer child did not signal ready");

        // 4a. 多开 + 完整包: DeleteFileW(__data / __info) & RemoveDirectoryW(entry) 均被拦截返回 SHARING_VIOLATION
        const uint64_t blocked_before = cesium::fsredir::stats().intact_deletes_blocked;
        SetLastError(0);
        const BOOL d_data = DeleteFileW(data1.c_str());
        const DWORD e_data = GetLastError();
        check("multi_blocks_delete_intact_data", !d_data && e_data == ERROR_SHARING_VIOLATION,
              "expected FALSE/32, got ok=" + std::to_string(d_data) + " err=" + std::to_string(e_data));

        SetLastError(0);
        const BOOL d_info = DeleteFileW(info1.c_str());
        const DWORD e_info = GetLastError();
        check("multi_blocks_delete_intact_info", !d_info && e_info == ERROR_SHARING_VIOLATION,
              "expected FALSE/32 on __info");

        SetLastError(0);
        const BOOL d_dir = RemoveDirectoryW(entry1.c_str());
        const DWORD e_dir = GetLastError();
        check("multi_blocks_rmdir_intact_dir", !d_dir && e_dir == ERROR_SHARING_VIOLATION,
              "expected FALSE/32 on entry_dir");

        check("intact_deletes_blocked_counter",
              cesium::fsredir::stats().intact_deletes_blocked >= blocked_before + 3,
              "intact_deletes_blocked did not increment by 3");
        check("intact_bundle_untouched", fs::exists(data1) && fs::exists(info1), "intact bundle files lost");

        // 4a-2. 超过 24 小时(48h)的陈旧 __info: 多开态仍 100% 旁路至 NUL, 绝不截断覆写
        check("backdate_info_48h_multi", set_file_mtime_seconds_ago(info1, 48ULL * 3600ULL), "backdate 48h failed");
        const std::string orig_info1 = read_raw_file(info1);
        HANDLE hm48 = CreateFileW(info1.c_str(), FILE_GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (hm48 != INVALID_HANDLE_VALUE)
        {
            const std::string bogus = "MULTI_SHOULD_SUPPRESS_48H";
            DWORD w = 0;
            WriteFile(hm48, bogus.data(), static_cast<DWORD>(bogus.size()), &w, nullptr);
            CloseHandle(hm48);
        }
        check("multi_suppresses_stale_48h_info", read_raw_file(info1) == orig_info1,
              "multi-instance should still suppress __info write even when >24h old");

        // 4b. 多开 + 刚落盘的提交窗口(__data 合法且 < 10s, __info 尚未写入): 仍被保护
        const fs::path entry_commit = active_ab / L"d378a400cd591b0e2512cccc66880dca_monoscripts" / L"22222222222222222222222222222222";
        const fs::path data_commit = entry_commit / L"__data";
        write_raw_file(data_commit, make_valid_unityfs_payload());
        SetLastError(0);
        check("multi_blocks_delete_fresh_commit_window",
              !DeleteFileW(data_commit.c_str()) && GetLastError() == ERROR_SHARING_VIOLATION,
              "fresh commit window without __info should be protected");

        // 超过 10 秒仍缺 __info 的陈旧残包: 应放行自愈
        set_file_mtime_seconds_ago(data_commit, 30);
        check("multi_allows_delete_stale_orphan_no_info", DeleteFileW(data_commit.c_str()) != FALSE,
              "stale bundle missing __info should be deletable for self-heal");
        RemoveDirectoryW(entry_commit.c_str());

        // 4c. 多开 + 损坏包(非 UnityFS 魔数或 0 字节): 放行删除以保留 Unity 自愈
        const fs::path entry_corrupt = active_ab / outer1 / L"33333333333333333333333333333333";
        write_raw_file(entry_corrupt / L"__data", "CORRUPTED_NOT_UNITY_BUNDLE_BYTES");
        write_raw_file(entry_corrupt / L"__info", make_valid_info_payload());
        check("multi_allows_delete_corrupt_data", DeleteFileW((entry_corrupt / L"__data").c_str()) != FALSE,
              "corrupt __data should be deletable");
        check("multi_allows_delete_corrupt_info", DeleteFileW((entry_corrupt / L"__info").c_str()) != FALSE,
              "corrupt __info should be deletable");
        check("multi_allows_rmdir_corrupt_dir", RemoveDirectoryW(entry_corrupt.c_str()) != FALSE,
              "corrupt entry_dir should be removable");

        // 4d. 结束子进程 -> 恢复单开态 -> 超过 24h 的 __info 放行刷新一次(防 150 天过期), 且完整包删除放行
        SetEvent(ev_stop);
        WaitForSingleObject(peer_pi.hProcess, 5000);
        CloseHandle(peer_pi.hThread);
        CloseHandle(peer_pi.hProcess);
        CloseHandle(ev_ready);
        CloseHandle(ev_stop);

        // 单开态下 info1(已回拨 48h)应放行一次刷新写盘, 随后再次写入则恢复 24h 内旁路
        const std::string refreshed_info = "-1\n1899999999\n1\n__data\n";
        HANDLE hs48 = CreateFileW(info1.c_str(), FILE_GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (hs48 != INVALID_HANDLE_VALUE)
        {
            DWORD w = 0;
            WriteFile(hs48, refreshed_info.data(), static_cast<DWORD>(refreshed_info.size()), &w, nullptr);
            CloseHandle(hs48);
        }
        check("solo_refreshes_stale_48h_info", read_raw_file(info1) == refreshed_info,
              "single-instance should refresh >24h old __info to prevent 150-day expiry");

        HANDLE hs_again = CreateFileW(info1.c_str(), FILE_GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (hs_again != INVALID_HANDLE_VALUE)
        {
            const std::string bogus = "SOLO_WITHIN_24H_SHOULD_SUPPRESS";
            DWORD w = 0;
            WriteFile(hs_again, bogus.data(), static_cast<DWORD>(bogus.size()), &w, nullptr);
            CloseHandle(hs_again);
        }
        check("solo_suppresses_after_refresh", read_raw_file(info1) == refreshed_info,
              "single-instance should suppress subsequent writes within 24h after refresh");

        const fs::path entry_solo = active_ab / outer1 / L"44444444444444444444444444444444";
        write_raw_file(entry_solo / L"__data", make_valid_unityfs_payload());
        write_raw_file(entry_solo / L"__info", make_valid_info_payload());
        check("solo_allows_delete_intact_data", DeleteFileW((entry_solo / L"__data").c_str()) != FALSE,
              "single-instance should allow deleting intact __data");
        check("solo_allows_delete_intact_info", DeleteFileW((entry_solo / L"__info").c_str()) != FALSE,
              "single-instance should allow deleting intact __info");
        check("solo_allows_rmdir_intact_dir", RemoveDirectoryW(entry_solo.c_str()) != FALSE,
              "single-instance should allow removing intact entry_dir");
    }

    // Suite 5b: 真实 LocalLow\Unity\Temp 重定向 + 同卷原子 MoveFileExW 到 AssetBundles
    std::cout << "  [4] LocalLow\\Unity\\Temp 重定向与同卷原子 MoveFileExW 测试\n";
    {
        std::wstring real_local_low;
        if (resolve_local_low_dir(real_local_low))
        {
            const std::wstring guid = L"cesium_test_guid_" + std::to_wstring(GetCurrentProcessId());
            const fs::path virtual_temp_dir = fs::path(real_local_low) / L"Unity\\Temp" / guid;
            const fs::path virtual_temp_data = virtual_temp_dir / L"__data";
            const fs::path expected_real_temp = (junction_ok ? shell_data : real_data) /
                                                L"com.unity.addressables\\.cesium-temp" /
                                                (L"pid_" + std::to_wstring(GetCurrentProcessId())) / guid / L"__data";

            check("unity_temp_write_via_hook", write_raw_file(virtual_temp_data, make_valid_unityfs_payload(512)),
                  "failed writing virtual Unity\\Temp file");
            check("unity_temp_landed_in_same_vol_dir", fs::exists(expected_real_temp),
                  "file did not redirect into .cesium-temp\\pid_<self>");

            const fs::path dest_outer = active_ab / L"55555555555555555555555555555555";
            const fs::path dest_entry = dest_outer / L"66666666666666666666666666666666";
            CreateDirectoryW(dest_outer.c_str(), nullptr);
            const BOOL mv_ok = MoveFileExW(virtual_temp_dir.c_str(), dest_entry.c_str(), MOVEFILE_COPY_ALLOWED);
            check("unity_temp_atomic_move_to_ab", mv_ok != FALSE && fs::exists(dest_entry / L"__data"),
                  "MoveFileExW from redirected Unity\\Temp to AssetBundles failed, err=" + std::to_string(GetLastError()));
        }
        else
        {
            check("resolve_local_low_dir", false, "could not resolve real LocalLow");
        }
    }

    // Suite 6: 4 线程高强度热缓存连打 + 冷启动并发竞争压测
    std::cout << "  [5] 4 线程高强度热缓存连打 + 冷启动并发压测\n";
    {
        // 启动一个同行子进程让压测全程处于真实多开保护态
        const std::wstring ev_ready_name = L"Local\\CesiumTestStressReady_" + std::to_wstring(GetCurrentProcessId());
        const std::wstring ev_stop_name = L"Local\\CesiumTestStressStop_" + std::to_wstring(GetCurrentProcessId());
        HANDLE ev_ready = CreateEventW(nullptr, TRUE, FALSE, ev_ready_name.c_str());
        HANDLE ev_stop = CreateEventW(nullptr, TRUE, FALSE, ev_stop_name.c_str());
        PROCESS_INFORMATION peer_pi{};
        const std::wstring peer_args = L"--child-peer \"" + real_ab.wstring() + L"\" " + ev_ready_name + L" " + ev_stop_name;
        spawn_child(peer_args, peer_pi);
        WaitForSingleObject(ev_ready, 5000);

        // 6a. 热缓存连打: 50 个 bundle × 4 线程持续 1.5 秒反复 ReadInfo -> WriteInfo(share=0) -> ReadData
        constexpr int kWarmCount = 50;
        std::vector<fs::path> warm_entries;
        warm_entries.reserve(kWarmCount);
        for (int i = 0; i < kWarmCount; ++i)
        {
            wchar_t hex[40] = {};
            std::swprintf(hex, 40, L"aaaa000000000000000000000000%04x", i);
            fs::path e = active_ab / hex / hex;
            write_raw_file(e / L"__data", make_valid_unityfs_payload(128));
            write_raw_file(e / L"__info", make_valid_info_payload());
            warm_entries.push_back(e);
        }

        const uint64_t fail_before = cesium::fsredir::stats().bundle_open_failures;
        const uint64_t supp_before = cesium::fsredir::stats().info_writes_suppressed;
        std::atomic<int> warm_errors{ 0 };
        std::atomic<int> warm_ops{ 0 };

        const auto deadline = std::chrono::steady_clock::now() + std::chrono::milliseconds(1500);
        std::vector<std::thread> workers;
        for (int t = 0; t < 4; ++t)
        {
            workers.emplace_back([&, t] {
                int idx = t * 7;
                while (std::chrono::steady_clock::now() < deadline)
                {
                    const fs::path& e = warm_entries[static_cast<size_t>(idx % kWarmCount)];
                    const fs::path ip = e / L"__info";
                    const fs::path dp = e / L"__data";

                    // 1. ReadEntryInfo (Unity 原版 share = FILE_SHARE_READ)
                    HANDLE hri = CreateFileW(ip.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr,
                                             OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
                    if (hri == INVALID_HANDLE_VALUE) { warm_errors.fetch_add(1); ++idx; continue; }
                    char ibuf[64] = {};
                    DWORD igot = 0;
                    const BOOL irok = ReadFile(hri, ibuf, sizeof(ibuf), &igot, nullptr);
                    CloseHandle(hri);
                    if (!irok || igot < 8) { warm_errors.fetch_add(1); ++idx; continue; }

                    // 2. WriteEntryInfo (Unity 原版 share = 0, CREATE_ALWAYS + SetFileAttributesW)
                    HANDLE hwi = CreateFileW(ip.c_str(), GENERIC_WRITE, 0, nullptr,
                                             CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
                    if (hwi == INVALID_HANDLE_VALUE) { warm_errors.fetch_add(1); ++idx; continue; }
                    SetFileAttributesW(ip.c_str(), FILE_ATTRIBUTE_NORMAL);
                    const std::string inf = make_valid_info_payload();
                    DWORD iw = 0;
                    WriteFile(hwi, inf.data(), static_cast<DWORD>(inf.size()), &iw, nullptr);
                    CloseHandle(hwi);

                    // 3. Open & read __data (Unity 原版 share = 7)
                    HANDLE hrd = CreateFileW(dp.c_str(), GENERIC_READ,
                                             FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                             nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
                    if (hrd == INVALID_HANDLE_VALUE) { warm_errors.fetch_add(1); ++idx; continue; }
                    char dbuf[16] = {};
                    DWORD dgot = 0;
                    const BOOL drok = ReadFile(hrd, dbuf, sizeof(dbuf), &dgot, nullptr);
                    CloseHandle(hrd);
                    if (!drok || !has_valid_unity_bundle_magic(dbuf, dgot))
                    {
                        warm_errors.fetch_add(1);
                    }
                    else
                    {
                        warm_ops.fetch_add(1);
                    }
                    ++idx;
                }
            });
        }
        for (auto& th : workers) th.join();

        check("warm_stress_zero_errors", warm_errors.load() == 0,
              "warm stress had " + std::to_string(warm_errors.load()) + " errors");
        check("warm_stress_high_throughput", warm_ops.load() > 200,
              "warm stress ops too low: " + std::to_string(warm_ops.load()));
        check("warm_stress_zero_bundle_open_failures",
              cesium::fsredir::stats().bundle_open_failures == fail_before,
              "unexpected bundle_open_failures during warm stress");
        check("warm_stress_suppressed_info_writes",
              cesium::fsredir::stats().info_writes_suppressed > supp_before + 100,
              "expected hundreds of suppressed __info writes");

        // 6b. 冷启动并发下载落盘压测: 4 线程同时发布 20 个全新 bundle
        constexpr int kColdCount = 20;
        std::wstring real_local_low;
        resolve_local_low_dir(real_local_low);
        std::atomic<int> cold_corrupt{ 0 };
        std::atomic<int> cold_post_read_fail{ 0 };

        for (int b = 0; b < kColdCount; ++b)
        {
            wchar_t hex[40] = {};
            std::swprintf(hex, 40, L"bbbb000000000000000000000000%04x", b);
            const fs::path outer = active_ab / hex;
            const fs::path entry = outer / hex;
            CreateDirectoryW(outer.c_str(), nullptr);

            std::atomic<int> ready_threads{ 0 };
            std::vector<std::thread> racers;
            for (int t = 0; t < 4; ++t)
            {
                racers.emplace_back([&, t, b] {
                    // 先写到各线程自己的虚拟 Unity\Temp\<guid>
                    const std::wstring guid = L"cold_" + std::to_wstring(GetCurrentProcessId()) +
                                              L"_" + std::to_wstring(b) + L"_" + std::to_wstring(t);
                    const fs::path vtemp = fs::path(real_local_low) / L"Unity\\Temp" / guid;
                    write_raw_file(vtemp / L"__data", make_valid_unityfs_payload(256));

                    // 对齐起跑线放大竞争
                    ready_threads.fetch_add(1);
                    while (ready_threads.load() < 4) Sleep(0);

                    // 模拟 Unity PrepareWriteCache -> MoveCacheFile -> WriteEntryInfoFile
                    bool can_move = true;
                    if (GetFileAttributesW(entry.c_str()) != INVALID_FILE_ATTRIBUTES)
                    {
                        const BOOL d1 = DeleteFileW((entry / L"__data").c_str());
                        const BOOL d2 = DeleteFileW((entry / L"__info").c_str());
                        const BOOL d3 = RemoveDirectoryW(entry.c_str());
                        if (!d1 && GetLastError() == ERROR_SHARING_VIOLATION) can_move = false;
                        if (!d2 && GetLastError() == ERROR_SHARING_VIOLATION) can_move = false;
                        if (!d3 && GetLastError() == ERROR_SHARING_VIOLATION) can_move = false;
                    }

                    if (can_move)
                    {
                        if (MoveFileExW(vtemp.c_str(), entry.c_str(), MOVEFILE_COPY_ALLOWED))
                        {
                            HANDLE hwi = CreateFileW((entry / L"__info").c_str(), GENERIC_WRITE, 0, nullptr,
                                                     CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
                            if (hwi != INVALID_HANDLE_VALUE)
                            {
                                const std::string inf = make_valid_info_payload();
                                DWORD w = 0;
                                WriteFile(hwi, inf.data(), static_cast<DWORD>(inf.size()), &w, nullptr);
                                CloseHandle(hwi);
                            }
                        }
                        else
                        {
                            // 败给同行 -> Unity 走 mem:/ 回退, 清理自己的临时目录
                            DeleteFileW((vtemp / L"__data").c_str());
                            RemoveDirectoryW(vtemp.c_str());
                        }
                    }
                    else
                    {
                        // 被护盾拦截 -> Unity 走 mem:/ 回退, 清理自己的临时目录
                        DeleteFileW((vtemp / L"__data").c_str());
                        RemoveDirectoryW(vtemp.c_str());
                    }
                });
            }
            for (auto& th : racers) th.join();

            // 校验最终磁盘缓存必须完好无损且可读
            if (!is_intact_bundle_entry(entry.wstring(), default_real_fs_api()))
                cold_corrupt.fetch_add(1);

            HANDLE hrd = CreateFileW((entry / L"__data").c_str(), GENERIC_READ,
                                     FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                     nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
            if (hrd == INVALID_HANDLE_VALUE)
            {
                cold_post_read_fail.fetch_add(1);
            }
            else
            {
                CloseHandle(hrd);
            }
        }

        check("cold_race_zero_corrupt_bundles", cold_corrupt.load() == 0,
              "corrupt bundles after cold race: " + std::to_string(cold_corrupt.load()));
        check("cold_race_zero_post_read_fail", cold_post_read_fail.load() == 0,
              "post-race __data read failures: " + std::to_string(cold_post_read_fail.load()));

        SetEvent(ev_stop);
        WaitForSingleObject(peer_pi.hProcess, 5000);
        CloseHandle(peer_pi.hThread);
        CloseHandle(peer_pi.hProcess);
        CloseHandle(ev_ready);
        CloseHandle(ev_stop);
    }

    // Suite 5c: 正常退出清理本进程 .cesium-temp\pid_<self> 并释放同行槽位
    const fs::path owned_temp = (junction_ok ? shell_data : real_data) /
                                L"com.unity.addressables\\.cesium-temp" /
                                (L"pid_" + std::to_wstring(GetCurrentProcessId()));
    cesium::fsredir::cleanup_temp_dir();
    check("cleanup_temp_dir_removed_self", !fs::exists(owned_temp), "cleanup_temp_dir did not remove pid_<self>");
}

} // namespace

int wmain(int argc, wchar_t** argv)
{
    if (argc >= 2 && std::wcsncmp(argv[1], L"--child-", 8) == 0)
        return run_child_mode(argc, argv);

    std::cout << "== AssetBundles 共享缓存护盾单元测试与并发压测 ==\n";
    test_path_classification();
    test_end_to_end_shield();

    const auto st = cesium::fsredir::stats();
    std::cout << "  stats: infoSuppressed=" << st.info_writes_suppressed
              << " infoRecovered=" << st.info_read_recovered
              << " dataRecovered=" << st.data_recovered
              << " deletesBlocked=" << st.intact_deletes_blocked
              << " openFailures=" << st.bundle_open_failures
              << " unityTempRewrites=" << st.unity_temp_rewrites << "\n";
    std::cout << "  total=" << g_total << " failed=" << g_fail << "\n";
    return g_fail == 0 ? 0 : 1;
}
