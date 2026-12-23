// test_modmeta.cpp - modmeta 版本协商、运行期 SDK 下限解析与拒绝原因单元测试

#include "mods/modmeta.h"

#include <cstdio>
#include <map>
#include <string>
#include <vector>

namespace
{

int g_fail = 0;

void check(bool cond, const char* what)
{
    if (!cond)
    {
        std::printf("  [FAIL] %s\n", what);
        ++g_fail;
    }
}

std::string join(const std::vector<std::string>& v)
{
    std::string out;
    for (size_t i = 0; i < v.size(); ++i)
    {
        if (i > 0) out += ",";
        out += v[i];
    }
    return out;
}

} // namespace

int main()
{
    // 1. normalize_semver
    check(cesium::normalize_semver("4.6.3+2fe8e541") == "4.6.3", "normalize_semver strips +commit");
    check(cesium::normalize_semver("4.6.3.0") == "4.6.3", "normalize_semver trims 4th component");
    check(cesium::normalize_semver("v4.6.0-beta.1") == "4.6.0", "normalize_semver strips v prefix and prerelease");
    check(cesium::normalize_semver("4.6") == "4.6.0", "normalize_semver pads 2-part version");
    check(cesium::normalize_semver("0.0.0.0").empty(), "normalize_semver rejects all-zero");
    check(cesium::normalize_semver("").empty(), "normalize_semver rejects empty");
    check(cesium::normalize_semver("invalid").empty(), "normalize_semver rejects non-numeric");

    // 2. resolve_effective_sdk_version
    check(cesium::resolve_effective_sdk_version("4.1.14", "4.6.0+abc", "4.2.0") == "4.6.0",
          "stale config raised to actual loaded SDK DLL version");
    check(cesium::resolve_effective_sdk_version("4.1.14", "", "4.6.3") == "4.6.3",
          "stale config falls back to loaderVersion when SDK DLL version unreadable");
    check(cesium::resolve_effective_sdk_version("4.5.0", "4.5.0.0", "4.6.3") == "4.5.0",
          "matching config and SDK DLL does not overshoot to higher loaderVersion");
    check(cesium::resolve_effective_sdk_version("4.7.0", "4.6.3", "4.6.3") == "4.7.0",
          "explicit higher config sdkVersion is preserved");
    check(cesium::resolve_effective_sdk_version("", "4.6.3", "4.6.0") == "4.6.3",
          "empty config uses loaded SDK DLL version");

    // 3. sort_mods_by_deps reject reasons
    {
        std::vector<std::string> stems = { "OldOk", "TooNew", "DependsOnTooNew", "MissingDep", "LowDepVer", "Base", "CycleA", "CycleB" };
        std::map<std::string, cesium::ModMeta> metas;
        metas["OldOk"] = cesium::parse_sidecar("{\"id\":\"OldOk\",\"version\":\"1.0.0\",\"sdkVersion\":\"3.8.0\"}");
        metas["TooNew"] = cesium::parse_sidecar("{\"id\":\"TooNew\",\"version\":\"3.0.8\",\"sdkVersion\":\"4.4.0\"}");
        metas["DependsOnTooNew"] = cesium::parse_sidecar("{\"id\":\"DependsOnTooNew\",\"version\":\"1.0.0\",\"dependencies\":[{\"id\":\"TooNew\"}]}");
        metas["MissingDep"] = cesium::parse_sidecar("{\"id\":\"MissingDep\",\"version\":\"1.0.0\",\"dependencies\":[{\"id\":\"Ghost\"}]}");
        metas["Base"] = cesium::parse_sidecar("{\"id\":\"Base\",\"version\":\"1.0.0\"}");
        metas["LowDepVer"] = cesium::parse_sidecar("{\"id\":\"LowDepVer\",\"version\":\"1.0.0\",\"dependencies\":[{\"id\":\"Base\",\"minVersion\":\"2.0.0\"}]}");
        metas["CycleA"] = cesium::parse_sidecar("{\"id\":\"CycleA\",\"version\":\"1.0.0\",\"dependencies\":[{\"id\":\"CycleB\"}]}");
        metas["CycleB"] = cesium::parse_sidecar("{\"id\":\"CycleB\",\"version\":\"1.0.0\",\"dependencies\":[{\"id\":\"CycleA\"}]}");

        std::vector<std::string> rejected;
        std::map<std::string, std::string> reasons;
        auto order = cesium::sort_mods_by_deps(stems, metas, "4.1.14", &rejected, &reasons);

        check(join(order) == "Base,OldOk", "only compatible mods load");
        check(reasons["TooNew"] == "requires SDK 4.4.0 > current 4.1.14", "SDK rejection reason");
        check(reasons["DependsOnTooNew"] == "dep TooNew skipped", "transitive skipped dep reason");
        check(reasons["MissingDep"] == "missing dep Ghost", "missing dep reason");
        check(reasons["LowDepVer"] == "dep Base 1.0.0 < 2.0.0", "low dep version reason");
        check(reasons["CycleA"] == "circular dep", "cycle A reason");
        check(reasons["CycleB"] == "circular dep", "cycle B reason");
    }

    if (g_fail != 0)
    {
        std::printf("test_modmeta: %d failure(s)\n", g_fail);
        return 1;
    }
    std::printf("test_modmeta: all checks passed\n");
    return 0;
}
