// modmeta.cpp - mod 元数据(sidecar)解析 + 依赖拓扑排序 (见 modmeta.h)

#include "mods/modmeta.h"

#include "config/jsonc.h"   // JSONC 读取(nlohmann/json 封装: 允许注释、剥离 BOM、失败不抛异常)

#include <cctype>
#include <fstream>
#include <cstdlib>
#include <cwchar>
#include <system_error>

namespace cesium
{

namespace
{

// 纯 C++ UTF-16(Windows wchar_t) -> UTF-8: 不依赖系统 ANSI 代码页(CP_ACP),
// 在 C++17 与 C++20 下返回类型统一为 std::string, 绝不因中文/日文/Emoji 路径抛异常。
std::string utf8_from_wstring(const std::wstring& w)
{
    std::string out;
    out.reserve(w.size());
    for (size_t i = 0; i < w.size(); ++i)
    {
        uint32_t cp = static_cast<uint16_t>(w[i]);
        if (cp >= 0xD800 && cp <= 0xDBFF && i + 1 < w.size())
        {
            const uint32_t low = static_cast<uint16_t>(w[i + 1]);
            if (low >= 0xDC00 && low <= 0xDFFF)
            {
                cp = 0x10000 + (((cp - 0xD800) << 10) | (low - 0xDC00));
                ++i;
            }
            else
            {
                cp = 0xFFFD;
            }
        }
        else if (cp >= 0xD800 && cp <= 0xDFFF)
        {
            cp = 0xFFFD;
        }

        if (cp <= 0x7F)
        {
            out.push_back(static_cast<char>(cp));
        }
        else if (cp <= 0x7FF)
        {
            out.push_back(static_cast<char>(0xC0 | (cp >> 6)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        }
        else if (cp <= 0xFFFF)
        {
            out.push_back(static_cast<char>(0xE0 | (cp >> 12)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        }
        else
        {
            out.push_back(static_cast<char>(0xF0 | (cp >> 18)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 12) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        }
    }
    return out;
}

bool has_ext_icase_w(const std::filesystem::path& p, const wchar_t* ext)
{
    return _wcsicmp(p.extension().wstring().c_str(), ext) == 0;
}

} // namespace

// 解析实现见下方 parse_sidecar —— 旧的"在 JSON 文本里按 key 找冒号"的手写扫描器
// (jval / jstr / jdeps / jbool_opt / jint_opt) 已删除, 改用 nlohmann/json(见 jsonc.h)。

std::string read_sidecar_text(const std::filesystem::path& path)
{
    std::ifstream in(path, std::ios::binary);
    if (!in) return "";
    return std::string((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
}

ModMeta parse_sidecar(const std::string& json)
{
    ModMeta m;
    if (json.empty()) return m;
    m.hasSidecar = true;

    // 解析一次(JSONC: 允许注释; 失败得到 discarded, 不抛异常, 各字段退回默认值)。
    // 与旧实现一致: 只要 json 非空就置 hasSidecar = true —— 损坏的 sidecar 仍算"有声明"。
    const jsonc::Json j = jsonc::parse(json);

    m.id = jsonc::str(j, "id");
    if (m.id.empty()) m.id = jsonc::str(j, "name");   // 旧格式无 id
    m.name = jsonc::str(j, "name");
    m.version = jsonc::str(j, "version");
    m.sdkVersion = jsonc::str(j, "sdkVersion");

    // enabled: 只在键**存在**时覆盖默认 true。旧 jbool_opt 的语义是"键在但值不是 true → false",
    // 因此这里 def 传 false(非布尔值也落到 false), 与旧行为一致。
    bool enabledPresent = false;
    const bool enabled = jsonc::boolean_present(j, "enabled", enabledPresent, /*def=*/false);
    if (enabledPresent) m.enabled = enabled;

    // permissions: 缺失 → 0(无声明); 字符串形式的数字也接受(兼容手改过的清单)。
    m.permissions = static_cast<int>(jsonc::integer(j, "permissions", 0));

    // dependencies: [{ "id": "...", "minVersion": "..." }]
    // 与旧扫描器的差异(仅影响畸形输入): 旧实现在遇到第一个不含 "id" 的项就停止解析,
    // 这里改为跳过没有非空 id 的项、继续解析后续项。
    for (const auto& d : jsonc::array(j, "dependencies"))
    {
        if (!d.is_object()) continue;
        ModDep dep;
        dep.id = jsonc::str(d, "id");
        dep.minVersion = jsonc::str(d, "minVersion");
        if (!dep.id.empty()) m.deps.push_back(std::move(dep));
    }
    return m;
}

int semver_compare(const std::string& a, const std::string& b)
{
    auto parse3 = [](const std::string& s, int out[3])
    {
        for (int i = 0; i < 3; i++) out[i] = 0;
        size_t start = 0, idx = 0;
        while (idx < 3 && start < s.size())
        {
            size_t dot = s.find('.', start);
            std::string part = s.substr(start, dot == std::string::npos ? std::string::npos : dot - start);
            if (!part.empty()) out[idx] = atoi(part.c_str());
            if (dot == std::string::npos) break;
            start = dot + 1;
            idx++;
        }
    };
    int pa[3], pb[3];
    parse3(a, pa); parse3(b, pb);
    for (int i = 0; i < 3; i++)
        if (pa[i] != pb[i]) return pa[i] > pb[i] ? 1 : -1;
    return 0;
}

std::string normalize_semver(const std::string& raw)
{
    size_t pos = 0;
    while (pos < raw.size() && std::isspace(static_cast<unsigned char>(raw[pos]))) ++pos;
    if (pos < raw.size() && (raw[pos] == 'v' || raw[pos] == 'V')) ++pos;

    int parts[3] = { 0, 0, 0 };
    int count = 0;
    while (count < 3 && pos < raw.size())
    {
        if (!std::isdigit(static_cast<unsigned char>(raw[pos]))) break;
        int val = 0;
        while (pos < raw.size() && std::isdigit(static_cast<unsigned char>(raw[pos])))
        {
            if (val < 1000000) val = val * 10 + (raw[pos] - '0');
            ++pos;
        }
        parts[count++] = val;
        if (count < 3)
        {
            if (pos < raw.size() && raw[pos] == '.')
                ++pos;
            else
                break;
        }
    }
    if (count < 2) return "";
    if (parts[0] == 0 && parts[1] == 0 && parts[2] == 0) return "";
    return std::to_string(parts[0]) + "." + std::to_string(parts[1]) + "." + std::to_string(parts[2]);
}

std::string resolve_effective_sdk_version(
    const std::string& config_sdk_version,
    const std::string& loaded_sdk_dll_version,
    const std::string& loader_version)
{
    const std::string norm_cfg = normalize_semver(config_sdk_version);
    const std::string norm_dll = normalize_semver(loaded_sdk_dll_version);
    const std::string norm_loader = normalize_semver(loader_version);
    const std::string runtime_sdk = !norm_dll.empty() ? norm_dll : norm_loader;

    if (norm_cfg.empty()) return runtime_sdk;
    if (runtime_sdk.empty()) return norm_cfg;
    return semver_compare(runtime_sdk, norm_cfg) > 0 ? runtime_sdk : norm_cfg;
}

std::map<std::string, ModMeta> read_mods_meta(const std::filesystem::path& mods_dir)
{
    namespace fs = std::filesystem;
    std::map<std::string, ModMeta> result;
    // 用 <filesystem> 遍历(全程 error_code + 宽字符转 UTF-8, 绝不因非 CP_ACP 路径抛异常)
    std::error_code ec;
    for (fs::directory_iterator it(mods_dir, ec), end; !ec && it != end; it.increment(ec))
    {
        std::error_code ec2;
        if (!it->is_regular_file(ec2) || ec2) continue;
        const auto& p = it->path();
        if (!has_ext_icase_w(p, L".json")) continue;
        std::string stem = utf8_from_wstring(p.stem().wstring());
        ModMeta m = parse_sidecar(read_sidecar_text(p));
        if (m.hasSidecar && !m.id.empty()) result[stem] = m;
    }
    return result;
}

std::vector<ModLoc> scan_mods_dir(const std::filesystem::path& mods_dir)
{
    namespace fs = std::filesystem;
    std::vector<ModLoc> result;
    std::error_code ec;
    if (!fs::exists(mods_dir, ec) || ec) return result;

    auto add = [&](const std::string& id, const fs::path& dll, const fs::path& sidecar) {
        std::error_code ec2;
        if (id.empty() || !fs::exists(dll, ec2) || ec2) return;
        for (auto& m : result)
            if (m.id == id) return;   // 去重(新布局优先, 平铺同名跳过)
        ModLoc loc;
        loc.id = id;
        loc.dll = dll;
        std::error_code ec3;
        if (!sidecar.empty() && fs::exists(sidecar, ec3) && !ec3) loc.sidecar = sidecar;
        result.push_back(std::move(loc));
    };

    // 新布局: 遍历 mods 下的子目录, 找 {目录名}.dll (+ 可选 {目录名}.json)
    for (fs::directory_iterator it(mods_dir, ec), end; !ec && it != end; it.increment(ec))
    {
        std::error_code ec2;
        if (!it->is_directory(ec2) || ec2) continue;
        const auto& p = it->path();
        std::wstring id_w = p.filename().wstring();
        fs::path dll = p / (id_w + L".dll");
        if (!fs::exists(dll, ec2) || ec2) continue;   // 文件夹里没有同名 dll, 不是 mod 文件夹
        fs::path sc = p / (id_w + L".json");
        std::string id = utf8_from_wstring(id_w);
        add(id, dll, sc);
    }
    // 旧布局兼容: mods 根下平铺的 .dll (sidecar 在同目录 {id}.json)
    ec.clear();
    for (fs::directory_iterator it(mods_dir, ec), end; !ec && it != end; it.increment(ec))
    {
        std::error_code ec2;
        if (!it->is_regular_file(ec2) || ec2) continue;
        const auto& p = it->path();
        if (!has_ext_icase_w(p, L".dll")) continue;
        std::wstring id_w = p.stem().wstring();
        fs::path sc = p.parent_path() / (id_w + L".json");
        std::string id = utf8_from_wstring(id_w);
        add(id, p, sc);
    }

    std::sort(result.begin(), result.end(), [](const ModLoc& a, const ModLoc& b) {
        return a.id < b.id;
    });
    return result;
}

std::vector<std::string> sort_mods_by_deps(
    const std::vector<std::string>& dll_stems,
    const std::map<std::string, ModMeta>& metas,
    const std::string& sdk_version,
    std::vector<std::string>* rejected_out,
    std::map<std::string, std::string>* reject_reasons_out)
{
    std::vector<std::string> rejected;
    if (rejected_out) rejected_out->clear();
    if (reject_reasons_out) reject_reasons_out->clear();

    auto record_reason = [&](const std::string& id, const std::string& reason) {
        if (reject_reasons_out && reject_reasons_out->find(id) == reject_reasons_out->end())
            (*reject_reasons_out)[id] = reason;
    };

    std::set<std::string> names(dll_stems.begin(), dll_stems.end());
    std::map<std::string, std::vector<std::string>> adj;
    std::map<std::string, int> indeg;
    for (auto& n : names) indeg[n] = 0;

    for (auto& n : dll_stems)
    {
        auto it = metas.find(n);
        if (it == metas.end() || !it->second.hasSidecar) continue;   // 无声明: 独立
        const ModMeta& m = it->second;

        // SDK 版本协商: mod 要求 > 当前 SDK → 拒绝
        if (!m.sdkVersion.empty() && !sdk_version.empty() &&
            semver_compare(m.sdkVersion, sdk_version) > 0)
        {
            rejected.push_back(n);
            record_reason(n, "requires SDK " + m.sdkVersion + " > current " + sdk_version);
            continue;
        }

        bool depFailed = false;
        for (auto& dep : m.deps)
        {
            if (names.count(dep.id) == 0)
            {
                rejected.push_back(n);
                record_reason(n, "missing dep " + dep.id);
                depFailed = true;
                break;
            }
            auto dit = metas.find(dep.id);
            if (dit != metas.end() && dit->second.hasSidecar && !dep.minVersion.empty())
            {
                if (semver_compare(dit->second.version, dep.minVersion) < 0)
                {
                    rejected.push_back(n);
                    record_reason(n, "dep " + dep.id + " " + dit->second.version + " < " + dep.minVersion);
                    depFailed = true;
                    break;
                }
            }
        }
        if (depFailed) continue;

        indeg[n] += (int)m.deps.size();
        for (auto& dep : m.deps)
        {
            adj[dep.id].push_back(n);
        }
    }

    std::set<std::string> rejected_set(rejected.begin(), rejected.end());
    if (rejected_out) *rejected_out = rejected;

    // 已禁用的 mod(sidecar enabled=false): 照常参与依赖图(保证依赖它的 mod
    // 不被误判缺失), 但最终输出时排除 —— 即"不加载但仍在安装集合里"。
    std::set<std::string> disabled_set;
    for (auto& n : dll_stems)
    {
        auto it = metas.find(n);
        if (it != metas.end() && it->second.hasSidecar && !it->second.enabled)
            disabled_set.insert(n);
    }

    // Kahn 拓扑排序, 同级按名字保证确定性
    std::deque<std::string> queue;
    for (auto& kv : indeg)
        if (kv.second == 0 && !rejected_set.count(kv.first)) queue.push_back(kv.first);
    std::sort(queue.begin(), queue.end());

    std::vector<std::string> order;
    while (!queue.empty())
    {
        std::string cur = queue.front(); queue.pop_front();
        order.push_back(cur);
        for (auto& next : adj[cur])
        {
            if (rejected_set.count(next)) continue;
            if (--indeg[next] == 0) queue.push_back(next);
        }
        std::sort(queue.begin(), queue.end());
    }

    // 剩余未排序(依赖被拒或循环依赖) → 拒绝
    // 先传播由第一阶段被拒项(SDK 版本/缺失依赖/依赖版本过低)引发的级联跳过, 绝不把真正的循环依赖误标为"依赖被跳过"。
    std::set<std::string> skipped_upstream = rejected_set;
    std::map<std::string, std::string> cascade_reason;
    bool progressed = true;
    while (progressed)
    {
        progressed = false;
        for (auto& kv : indeg)
        {
            if (kv.second <= 0 || skipped_upstream.count(kv.first)) continue;
            auto mit = metas.find(kv.first);
            if (mit == metas.end() || !mit->second.hasSidecar) continue;
            for (auto& dep : mit->second.deps)
            {
                if (skipped_upstream.count(dep.id))
                {
                    skipped_upstream.insert(kv.first);
                    cascade_reason[kv.first] = "dep " + dep.id + " skipped";
                    progressed = true;
                    break;
                }
            }
        }
    }
    for (auto& kv : indeg)
    {
        if (kv.second > 0 && !rejected_set.count(kv.first))
        {
            auto cit = cascade_reason.find(kv.first);
            const std::string reason = (cit != cascade_reason.end()) ? cit->second : "circular dep";
            rejected_set.insert(kv.first);
            if (rejected_out) rejected_out->push_back(kv.first);
            record_reason(kv.first, reason);
        }
    }

    std::vector<std::string> result;
    for (auto& name : order)
    {
        if (rejected_set.count(name)) continue;
        if (disabled_set.count(name)) continue;   // 已禁用: 不加载
        result.push_back(name);
    }
    return result;
}

} // namespace cesium
