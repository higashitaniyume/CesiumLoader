// state.cpp - 运行期状态快照实现(见 state.h)

#include "runtime/state.h"

#include <mutex>

namespace
{

struct State
{
    std::mutex mtx;
    cesium::runtime::Snapshot snap;
    bool forward = true;
};

// 故意 new 出来且不 delete(同 logging.cpp): 进程退出期其它后台线程可能被强杀或仍在读状态,
// 避免 LdrShutdownProcess 期间静态析构器与锁/堆状态竞争。
State& store()
{
    static State* s = new State();
    return *s;
}

} // namespace

namespace cesium::runtime
{

void mark_started()
{
    FILETIME ft{};
    GetSystemTimeAsFileTime(&ft);
    const ULONGLONG ticks = (static_cast<ULONGLONG>(ft.dwHighDateTime) << 32) | ft.dwLowDateTime;
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    // 100ns -> ms
    s.snap.started_utc_ms = ticks / 10000ULL;
}

Snapshot snapshot()
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    return s.snap;
}

LoaderConfig config()
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    return s.snap.cfg;
}

void set_config(const LoaderConfig& cfg)
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    s.snap.cfg = cfg;
}

void set_mods(std::vector<ModStatus> mods)
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    s.snap.mods = std::move(mods);
}

void set_versions(const std::string& game_version, const std::string& unity_version)
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    s.snap.game_version = game_version;
    s.snap.unity_version = unity_version;
}

void set_exe_path(const std::wstring& exe_path)
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    s.snap.exe_path = exe_path;
}

bool forward_enabled()
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    return s.forward;
}

void set_forward_enabled(bool on)
{
    State& s = store();
    std::lock_guard<std::mutex> lock(s.mtx);
    s.forward = on;
}

} // namespace cesium::runtime
