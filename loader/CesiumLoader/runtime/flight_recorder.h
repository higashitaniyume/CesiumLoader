// flight_recorder.h - Lightweight lock-free binary flight recorder ring buffer.
//
// Zero heap allocations on record() and dump_to_file_raw(), so it is safe to call
// during normal execution, watchdog hang detection, and fatal VEH crash handling.
// Binary format: 32-byte FlightFileHeader ("CSFL", v1) + N * 128-byte FlightRecord.
#pragma once

#include <cstdint>

namespace cesium::flight
{

enum class Category : uint16_t
{
    Lifecycle = 1,
    Boot      = 2,
    Mod       = 3,
    Watchdog  = 4,
    Crash     = 5,
    Hook      = 6,
    Asset     = 7,
    Shell     = 8,
};

enum class Level : uint16_t
{
    Info  = 0,
    Warn  = 1,
    Error = 2,
    Fatal = 3,
};

#pragma pack(push, 1)
struct FlightFileHeader
{
    char     magic[4];         // "CSFL"
    uint32_t version;          // 1
    uint32_t record_size;      // 128
    uint32_t record_count;     // number of FlightRecord entries following
    uint32_t pid;              // process ID
    uint32_t reserved;         // 0
    uint64_t dumped_unix_ms;   // UTC unix milliseconds when dumped
};

struct FlightRecord
{
    uint64_t seq;               // 1-based monotonic sequence number
    uint64_t timestamp_unix_ms; // UTC unix milliseconds
    uint32_t tid;               // Win32 thread ID
    uint16_t category;          // Category
    uint16_t level;             // Level
    uint64_t arg0;              // optional numeric payload (e.g. exception code / rip)
    uint64_t arg1;              // optional numeric payload (e.g. rsp / error code)
    char     tag[24];           // null-terminated ASCII short tag
    char     msg[64];           // null-terminated UTF-8 detail
};
#pragma pack(pop)

static_assert(sizeof(FlightFileHeader) == 32, "FlightFileHeader must be 32 bytes");
static_assert(sizeof(FlightRecord) == 128, "FlightRecord must be 128 bytes");

constexpr uint32_t kFormatVersion = 1;
constexpr uint32_t kRingCapacity = 512;

// Record an event into the fixed-size ring buffer (lock-free, zero heap allocation).
void record(Category cat, Level lvl, const char* tag, const char* msg,
            uint64_t arg0 = 0, uint64_t arg1 = 0) noexcept;

// Reset the ring buffer (primarily for unit tests).
void reset() noexcept;

// Dump committed records in chronological order to `path` using raw Win32 I/O (zero heap).
// Returns true if the file was written; `out_records` receives the count written.
bool dump_to_file_raw(const wchar_t* path, uint32_t* out_records = nullptr) noexcept;

} // namespace cesium::flight
