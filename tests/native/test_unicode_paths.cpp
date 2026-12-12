// test_unicode_paths.cpp - 宽字符/非 CP_ACP Unicode 路径扫描回归测试
//
// 回归场景: Windows 下 std::filesystem::path::string() 使用当前系统 ANSI 代码页(CP_ACP),
// 在非 GBK 系统代码页遇到中文目录(如 `吉星派对_Data`), 或在任意代码页遇到含日文/Emoji
// 的子目录时会抛 std::system_error(ERROR_NO_UNICODE_TRANSLATION = 1113)。
// 本测试覆盖 taptap_path.h 与 modmeta.cpp 的所有目录扫描路径, 验证零异常且结果准确。
//
// 运行: pwsh -File tests\native\run-native-tests.ps1

#include "../../loader/CesiumLoader/taptap/taptap_path.h"
#include "../../loader/CesiumLoader/mods/modmeta.h"
#include "../../loader/CesiumLoader/runtime/il2cpp_safe.h"

#include <nlohmann/json.hpp>
#include <windows.h>

#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>

namespace fs = std::filesystem;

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
        std::error_code ec;
        fs::remove_all(root, ec);
    }
};

void touch(const fs::path& p, const std::string& content = "")
{
    std::error_code ec;
    fs::create_directories(p.parent_path(), ec);
    std::ofstream out(p, std::ios::binary);
    out << content;
}

} // namespace

int main()
{
    std::cout << "== Unicode 路径扫描回归测试 ==\n";

    // 1. 不存在的目录与空路径: 绝不抛异常, 返回空串
    {
        const std::wstring empty_res = cesium::taptap::find_taptap_api_in_dir(L"");
        check("taptap_empty_dir", empty_res.empty(), "expected empty");

        const std::wstring missing_res = cesium::taptap::find_taptap_api_in_dir(L"Z:\\__nonexistent_cesium_dir__\\吉星派对");
        check("taptap_missing_dir", missing_res.empty(), "expected empty");
    }

    // 2. Bilibili / 非 TapTap 客户端: 含中文、日文、Emoji(非 GBK/非 CP1252/非 CP932)目录名,
    //    且不存在 taptap_api.dll -> 不抛 ERROR_NO_UNICODE_TRANSLATION, 返回空串
    {
        TempDir tmp(L"cesium_taptap_non_taptap");
        std::error_code ec;
        fs::create_directories(tmp.root / L"吉星派对_Data\\Plugins\\x86_64", ec);
        fs::create_directories(tmp.root / L"日本語フォルダ_Data", ec);
        fs::create_directories(tmp.root / L"\U0001F389\u2B50Emoji\u5409\u661F\u6D3E\u5BF9_Data", ec);
        fs::create_directories(tmp.root / L"AstralParty_ModLoader", ec);

        const std::wstring found = cesium::taptap::find_taptap_api_in_dir(tmp.root.wstring());
        check("taptap_non_taptap_unicode_dirs", found.empty(), "expected empty when taptap_api.dll absent");
    }

    // 3. TapTap 国服端: 存在中文 `吉星派对_Data\Plugins\x86_64\taptap_api.dll` 且旁边有 Emoji 目录
    {
        TempDir tmp(L"cesium_taptap_cn_hit");
        std::error_code ec;
        fs::create_directories(tmp.root / L"\U0001F680\u65E5\u672C\u8A9E_Data", ec);
        const fs::path dll = tmp.root / L"吉星派对_Data\\Plugins\\x86_64\\taptap_api.dll";
        touch(dll, "stub");

        const std::wstring found = cesium::taptap::find_taptap_api_in_dir(tmp.root.wstring());
        check("taptap_cn_unicode_hit", found == dll.wstring(), "did not match expected taptap_api.dll path");
    }

    // 4. 大小写不敏感后缀 `_data`
    {
        TempDir tmp(L"cesium_taptap_case");
        const fs::path dll = tmp.root / L"AstralParty_data\\Plugins\\x86_64\\taptap_api.dll";
        touch(dll, "stub");

        const std::wstring found = cesium::taptap::find_taptap_api_in_dir(tmp.root.wstring());
        check("taptap_case_insensitive_suffix", found == dll.wstring(), "case-insensitive _data suffix failed");
    }

    // 5. modmeta::scan_mods_dir 与 read_mods_meta 在含非 ACP Unicode(中文/日文/Emoji)目录与文件时
    //    不抛异常, 并正确输出 UTF-8 mod ID
    {
        TempDir tmp(L"cesium_modmeta_unicode");
        const std::wstring emoji_id_w = L"\U0001F389\u5409\u661FMod";
        const std::string emoji_id_utf8 = "\xF0\x9F\x8E\x89\xE5\x90\x89\xE6\x98\x9FMod";

        touch(tmp.root / L"NormalMod" / L"NormalMod.dll", "dll");
        touch(tmp.root / L"NormalMod" / L"NormalMod.json", R"({"id":"NormalMod","version":"1.0.0"})");
        touch(tmp.root / emoji_id_w / (emoji_id_w + L".dll"), "dll");
        touch(tmp.root / L"\u65E5\u672C\u8A9E_Flat.dll", "dll");
        touch(tmp.root / L"\u65E5\u672C\u8A9E_Flat.json", R"({"id":"jp_flat","version":"2.0.0"})");

        const auto locs = cesium::scan_mods_dir(tmp.root);
        check("modmeta_scan_count", locs.size() == 3, "expected 3 mods, got " + std::to_string(locs.size()));

        bool saw_normal = false;
        bool saw_emoji = false;
        bool saw_jp = false;
        const std::string jp_id_utf8 = "\xE6\x97\xA5\xE6\x9C\xAC\xE8\xAA\x9E_Flat";
        for (const auto& loc : locs)
        {
            if (loc.id == "NormalMod") saw_normal = true;
            if (loc.id == emoji_id_utf8) saw_emoji = true;
            if (loc.id == jp_id_utf8) saw_jp = true;
        }
        check("modmeta_scan_normal", saw_normal, "missing NormalMod");
        check("modmeta_scan_emoji_utf8", saw_emoji, "missing emoji UTF-8 mod id");
        check("modmeta_scan_jp_utf8", saw_jp, "missing Japanese UTF-8 mod id");

        const auto metas = cesium::read_mods_meta(tmp.root);
        check("modmeta_read_meta_jp", metas.count(jp_id_utf8) == 1 && metas.at(jp_id_utf8).version == "2.0.0",
              "failed to read Japanese-named sidecar json");
    }

    // 6. il2cpp_safe::wide_to_utf8 代理对与孤立代理测试(输出必须是合法 UTF-8, nlohmann::json 严格 dump 不抛)
    {
        const wchar_t surrogate_ok[] = { L'\u5409', L'\u661F', 0xD83C, 0xDF89, 0xD842, 0xDFB7, 0 }; // 吉星🎉𠮷(U+20BB7)
        const std::string utf8 = cesium_safe::wide_to_utf8(surrogate_ok);
        const std::string expected = "\xE5\x90\x89\xE6\x98\x9F\xF0\x9F\x8E\x89\xF0\xA0\xAE\xB7";
        check("il2cpp_wide_to_utf8_surrogates", utf8 == expected, "surrogate pair UTF-8 mismatch");

        bool dumped_ok = false;
        try
        {
            nlohmann::json j = { { "msg", utf8 } };
            (void)j.dump();
            dumped_ok = true;
        }
        catch (...) {}
        check("il2cpp_wide_to_utf8_json_strict", dumped_ok, "strict json::dump rejected surrogate UTF-8");

        const wchar_t lone_surrogates[] = { 0xD83C, L'A', 0xDF89, 0 };
        const std::string lone_utf8 = cesium_safe::wide_to_utf8(lone_surrogates);
        check("il2cpp_wide_to_utf8_lone_surrogates",
              lone_utf8 == "\xEF\xBF\xBD" "A" "\xEF\xBF\xBD",
              "lone surrogates should map to U+FFFD");
    }

    std::cout << "  total=" << g_total << " failed=" << g_fail << "\n";
    return g_fail == 0 ? 0 : 1;
}
