// taptap_path.h - TapTap SDK 原生 DLL 路径查找(纯宽字符实现, 不受系统 ANSI 代码页限制)
//
// 独立成轻头文件便于离线原生单测直接覆盖(含中文/日文/Emoji 目录名等非 CP_ACP 场景)。

#pragma once

#include <cwchar>
#include <filesystem>
#include <string>
#include <system_error>

namespace cesium::taptap
{

inline bool ends_with_data_dir_w(const std::wstring& name)
{
    constexpr wchar_t kSuffix[] = L"_Data";
    constexpr size_t kSuffixLen = 5;
    if (name.size() < kSuffixLen) return false;
    return _wcsicmp(name.c_str() + (name.size() - kSuffixLen), kSuffix) == 0;
}

// 在给定游戏根目录 <dir> 下查找 <dir>\*_Data\Plugins\x86_64\taptap_api.dll。
// 全程使用 std::wstring 与 std::error_code:
//   - 严禁调用 fs::path::string(), 避免在非 GBK 系统代码页(如 CP932/CP1252)下
//     遇到 `吉星派对_Data` 或任意含非 ACP 字符的子目录时抛 ERROR_NO_UNICODE_TRANSLATION(1113);
//   - 任何 IO/权限错误都通过 error_code 吸收, 找不到返回空串, 绝不抛异常。
inline std::wstring find_taptap_api_in_dir(const std::wstring& dir)
{
    if (dir.empty()) return std::wstring();

    namespace fs = std::filesystem;
    std::error_code ec;
    for (fs::directory_iterator it(fs::path(dir), ec), end; !ec && it != end; it.increment(ec))
    {
        std::error_code ec2;
        if (!it->is_directory(ec2) || ec2) continue;

        const std::wstring name = it->path().filename().wstring();
        if (!ends_with_data_dir_w(name)) continue;

        const std::wstring cand = it->path().wstring() + L"\\Plugins\\x86_64\\taptap_api.dll";
        std::error_code ec3;
        if (fs::exists(fs::path(cand), ec3) && !ec3) return cand;
    }
    return std::wstring();
}

} // namespace cesium::taptap
