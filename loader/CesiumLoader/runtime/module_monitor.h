// module_monitor.h - 全量模块快照、运行期增量监控与时间钩子篡改检测
//
// 职责:
//   1. 在 speedhack_init() 完成后立刻记录 7 个系统时间 API 的 16 字节入口基线。
//   2. 在独立后台线程启动时枚举进程内全部已加载模块(含系统 DLL), 写出
//      <logs>\modules-<session>.txt 的 [SNAPSHOT] 段, 并向 cesium-loader-<session>.log
//      输出一行紧凑摘要。
//   3. 每 5 秒以 (base, size, path_lower) 增量 diff 当前模块表, 将 +LOAD / -UNLOAD
//      追加写入 modules-<session>.txt; 对命中高危名单(Cheat Engine / OpenSpeedy 等)的
//      模块发出控制台黄色警告并写入 flight_recorder。
//   4. 每 5 秒只读比对 7 个时间 API 的前 16 字节, 若发现被外部工具篡改则反查跳转目标
//      所属模块 + RVA, 记录 !TAMPER 并发出黄色警告与 flight_recorder 记录。
//
// 设计红线:
//   - 不挂 LdrRegisterDllNotification, 不触碰 OS Loader Lock, 不挂起任何线程。
//   - 版本/发行商元数据动态加载 System32\version.dll 读取, 绝不链接 version.lib。
//   - 所有计时走真实墙钟 / Sleep, 不依赖被变速 hook 缩放的时间函数。
#pragma once

#include <cstddef>
#include <cstdint>
#include <string>
#include <vector>

namespace cesium::module_monitor
{

enum class ModuleCategory : uint8_t
{
    System = 0,
    Game = 1,
    ThirdParty = 2,
    Risk = 3,
};

const char* category_name(ModuleCategory cat) noexcept;

struct ModuleEntry
{
    uint64_t base = 0;
    uint32_t size = 0;
    ModuleCategory category = ModuleCategory::ThirdParty;
    std::string risk_reason;   // 仅 Risk 分类非空(如 "cheat-engine-speedhack")
    std::string version;       // FileVersion, 缺失时为 "-"
    std::string company;       // CompanyName, 缺失时为 "-"
    std::wstring path;         // 模块完整路径(UTF-16)
    std::string path_utf8;     // 模块完整路径(UTF-8)
};

struct ModuleDiff
{
    std::vector<ModuleEntry> loaded;
    std::vector<ModuleEntry> unloaded;
};

struct TimeHookBaseline
{
    std::string api_name;      // 如 "ntdll!RtlQueryPerformanceCounter"
    uint64_t address = 0;
    uint8_t baseline[16] = {};
    bool valid = false;
    bool tampered = false;
};

struct HookTamperEvent
{
    std::string api_name;
    uint64_t address = 0;
    uint8_t old_bytes[16] = {};
    uint8_t new_bytes[16] = {};
    uint64_t jump_target = 0;  // 解析出的跳转目标地址(无法识别常见 x64 跳转时为 0)
    std::string target_module; // 如 "speedhack-x86_64.dll+0x1234" 或 "0x..." / "unknown"
    std::string detected_at;   // 本地时间戳 "YYYY-MM-DD HH:MM:SS.mmm"
};

struct Summary
{
    bool ready = false;
    size_t total = 0;
    size_t sys_count = 0;
    size_t game_count = 0;
    size_t third_party_count = 0;
    size_t risk_count = 0;
    size_t loaded_events = 0;
    size_t unloaded_events = 0;
    size_t monitored_hooks = 0;
    size_t tampered_hooks = 0;
    std::wstring log_path;
};

// 启动模块监控(幂等)。应在 set_profile_name() 与 speedhack_init() 完成后调用。
// 会同步采集 7 个时间 API 的 16 字节入口基线, 再启动 5 秒轮询后台线程。
void start();

// 线程安全的运行期只读查询(供 Debug Shell status / modules / paths 使用)。
Summary summary();
std::vector<ModuleEntry> modules_snapshot();
std::vector<HookTamperEvent> tamper_snapshot();

// ---------- 纯逻辑与可测试辅助(供原生单元测试直接调用) ----------

// 分类优先级: risk > game > sys > third-party。
ModuleCategory classify_module(const std::wstring& path,
                               const std::wstring& game_dir,
                               const std::wstring& windows_dir,
                               std::string* out_risk_reason = nullptr);

// 以 (base, size, path_lower) 为键做增量比对。
ModuleDiff diff_modules(const std::vector<ModuleEntry>& prev,
                        const std::vector<ModuleEntry>& curr);

// 解码常见 x64 入口跳转指令目标地址:
//   - E9 rel32
//   - EB rel8
//   - FF 25 00 00 00 00 <abs64> (14 字节远跳, 直接读 bytes[6..13])
//   - FF 25 rel32 (间接内存跳转, 通过 VirtualQuery 确认可读后解引用指针槽)
//   - 48 B8 <abs64> FF E0 / 48 B8 <abs64> 50 C3
//   - 49 BA/BB <abs64> 41 FF E2/E3
//   - 68 <lo32> C7 44 24 04 <hi32> C3
bool decode_x64_jump_target(uint64_t code_addr, const uint8_t* bytes, size_t len,
                            uint64_t& out_target) noexcept;

// 通过 GetModuleHandleExW(FROM_ADDRESS | UNCHANGED_REFCOUNT) 反查地址所属模块与 RVA。
// 命中返回 "<filename>+0x<RVA>"; 匿名页返回 "0x<ADDR>"; addr==0 返回 "unknown"。
std::string describe_address_module(uint64_t addr);

// 安全采集某代码地址前 16 字节作为基线(先 VirtualQuery 确认页面可读且无 PAGE_GUARD/NOACCESS)。
bool capture_prologue_baseline(const std::string& api_name, uint64_t address,
                               TimeHookBaseline& out);

// 只读比对基线前 16 字节; 若首次发现变更则置 baseline.tampered=true 并填充 out_event 返回 true。
// 已告警过的基线不会重复触发。
bool check_prologue_tamper(TimeHookBaseline& baseline, HookTamperEvent& out_event);

// 枚举当前进程全部已加载模块(含版本与发行商元数据)。
std::vector<ModuleEntry> capture_current_modules(const std::wstring& game_dir,
                                                 const std::wstring& windows_dir);

// 写出初始快照文件(UTF-8, FILE_SHARE_READ|WRITE|DELETE)。
bool write_snapshot_file(const std::wstring& path,
                         const std::string& session,
                         uint32_t pid,
                         const std::vector<ModuleEntry>& modules,
                         const std::string& captured_at);

// 向 modules-<session>.txt 追加事件文本(UTF-8, FILE_SHARE_READ|WRITE|DELETE)。
bool append_events_file(const std::wstring& path, const std::string& lines_utf8);

// 格式化单条事件行(不含尾部换行或含尾部 \r\n: 本函数返回带 \r\n 的完整行)。
std::string format_load_event_line(const std::string& timestamp, const ModuleEntry& entry);
std::string format_unload_event_line(const std::string& timestamp, const ModuleEntry& entry);
std::string format_tamper_event_line(const HookTamperEvent& ev);

} // namespace cesium::module_monitor
