// flight_recorder.cpp - Implementation of lock-free native flight recorder.
#include "runtime/flight_recorder.h"

#include <windows.h>

#include <atomic>
#include <cstring>

namespace cesium::flight
{
namespace
{

constexpr uint32_t kRingMask = kRingCapacity - 1;
static_assert((kRingCapacity & kRingMask) == 0, "kRingCapacity must be power of 2");

struct RingSlot
{
    std::atomic<uint64_t> committed_seq{0};
    FlightRecord          rec{};
};

RingSlot              g_ring[kRingCapacity];
std::atomic<uint64_t> g_next_seq{1};

uint64_t now_unix_ms() noexcept
{
    FILETIME ft{};
    GetSystemTimeAsFileTime(&ft);
    ULARGE_INTEGER uli{};
    uli.LowPart  = ft.dwLowDateTime;
    uli.HighPart = ft.dwHighDateTime;
    constexpr uint64_t kEpochDiff100ns = 116444736000000000ULL;
    if (uli.QuadPart < kEpochDiff100ns) return 0;
    return (uli.QuadPart - kEpochDiff100ns) / 10000ULL;
}

void copy_str(char* dst, size_t dst_cap, const char* src) noexcept
{
    if (dst_cap == 0) return;
    if (src == nullptr)
    {
        dst[0] = '\0';
        return;
    }
    size_t i = 0;
    for (; i + 1 < dst_cap && src[i] != '\0'; ++i)
    {
        char c = src[i];
        if (c == '\r' || c == '\n') c = ' ';
        dst[i] = c;
    }
    dst[i] = '\0';
}

bool write_all(HANDLE h, const void* buf, DWORD len) noexcept
{
    const auto* p = static_cast<const uint8_t*>(buf);
    DWORD remaining = len;
    while (remaining > 0)
    {
        DWORD written = 0;
        if (!WriteFile(h, p, remaining, &written, nullptr) || written == 0)
            return false;
        p += written;
        remaining -= written;
    }
    return true;
}

} // namespace

void record(Category cat, Level lvl, const char* tag, const char* msg,
            uint64_t arg0, uint64_t arg1) noexcept
{
    const uint64_t seq = g_next_seq.fetch_add(1, std::memory_order_relaxed);
    RingSlot& slot = g_ring[static_cast<size_t>((seq - 1) & kRingMask)];

    // Mark slot in-progress while writing fields so concurrent dump skips half-written entries.
    slot.committed_seq.store(0, std::memory_order_release);

    slot.rec.seq               = seq;
    slot.rec.timestamp_unix_ms = now_unix_ms();
    slot.rec.tid               = GetCurrentThreadId();
    slot.rec.category          = static_cast<uint16_t>(cat);
    slot.rec.level             = static_cast<uint16_t>(lvl);
    slot.rec.arg0              = arg0;
    slot.rec.arg1              = arg1;
    copy_str(slot.rec.tag, sizeof(slot.rec.tag), tag);
    copy_str(slot.rec.msg, sizeof(slot.rec.msg), msg);

    slot.committed_seq.store(seq, std::memory_order_release);
}

void reset() noexcept
{
    for (uint32_t i = 0; i < kRingCapacity; ++i)
    {
        g_ring[i].committed_seq.store(0, std::memory_order_relaxed);
        std::memset(&g_ring[i].rec, 0, sizeof(FlightRecord));
    }
    g_next_seq.store(1, std::memory_order_release);
}

bool dump_to_file_raw(const wchar_t* path, uint32_t* out_records) noexcept
{
    if (out_records != nullptr) *out_records = 0;
    if (path == nullptr || path[0] == L'\0') return false;

    // Collect valid snapshot indices on the stack (no heap allocation).
    struct EntryRef
    {
        uint64_t seq;
        uint16_t slot_index;
    };
    EntryRef refs[kRingCapacity];
    uint32_t count = 0;

    for (uint32_t i = 0; i < kRingCapacity; ++i)
    {
        const uint64_t s1 = g_ring[i].committed_seq.load(std::memory_order_acquire);
        if (s1 == 0) continue;
        refs[count++] = EntryRef{s1, static_cast<uint16_t>(i)};
    }

    // Insertion sort by ascending sequence number (at most 512 elements).
    for (uint32_t i = 1; i < count; ++i)
    {
        const EntryRef key = refs[i];
        uint32_t j = i;
        while (j > 0 && refs[j - 1].seq > key.seq)
        {
            refs[j] = refs[j - 1];
            --j;
        }
        refs[j] = key;
    }

    HANDLE h = CreateFileW(path, GENERIC_WRITE, FILE_SHARE_READ, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;

    FlightFileHeader hdr{};
    hdr.magic[0]       = 'C';
    hdr.magic[1]       = 'S';
    hdr.magic[2]       = 'F';
    hdr.magic[3]       = 'L';
    hdr.version        = kFormatVersion;
    hdr.record_size    = static_cast<uint32_t>(sizeof(FlightRecord));
    hdr.record_count   = count;
    hdr.pid            = GetCurrentProcessId();
    hdr.reserved       = 0;
    hdr.dumped_unix_ms = now_unix_ms();

    bool ok = write_all(h, &hdr, static_cast<DWORD>(sizeof(hdr)));
    uint32_t written_count = 0;

    for (uint32_t i = 0; ok && i < count; ++i)
    {
        const RingSlot& slot = g_ring[refs[i].slot_index];
        FlightRecord copy{};
        const uint64_t before = slot.committed_seq.load(std::memory_order_acquire);
        std::memcpy(&copy, &slot.rec, sizeof(FlightRecord));
        const uint64_t after = slot.committed_seq.load(std::memory_order_acquire);
        if (before != 0 && before == after && copy.seq == before)
        {
            ok = write_all(h, &copy, static_cast<DWORD>(sizeof(FlightRecord)));
            if (ok) ++written_count;
        }
    }

    if (ok && written_count != count)
    {
        hdr.record_count = written_count;
        LARGE_INTEGER zero{};
        if (SetFilePointerEx(h, zero, nullptr, FILE_BEGIN))
            write_all(h, &hdr, static_cast<DWORD>(sizeof(hdr)));
    }

    FlushFileBuffers(h);
    CloseHandle(h);

    if (!ok)
    {
        DeleteFileW(path);
        return false;
    }

    if (out_records != nullptr) *out_records = written_count;
    return true;
}

} // namespace cesium::flight
