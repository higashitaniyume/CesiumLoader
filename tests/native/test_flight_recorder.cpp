// test_flight_recorder.cpp - Unit tests for native lock-free flight recorder binary format.
#include "runtime/flight_recorder.h"

#include <windows.h>

#include <cstdio>
#include <cstring>
#include <fstream>
#include <string>
#include <vector>

#define CHECK(cond)                                                                      \
    do                                                                                   \
    {                                                                                    \
        if (!(cond))                                                                     \
        {                                                                                \
            fprintf(stderr, "FAIL %s:%d: %s\n", __FILE__, __LINE__, #cond);              \
            return 1;                                                                    \
        }                                                                                \
    } while (0)

int main()
{
    wchar_t temp_dir[MAX_PATH] = {};
    CHECK(GetTempPathW(MAX_PATH, temp_dir) > 0);
    std::wstring path = std::wstring(temp_dir) + L"cesium_test_flight_" +
                        std::to_wstring(GetCurrentProcessId()) + L".bin";

    // 1. Basic ordering & binary header validation
    cesium::flight::reset();
    cesium::flight::record(cesium::flight::Category::Boot, cesium::flight::Level::Info,
                           "boot_start", "hello\nworld", 0x11223344ULL, 0x55667788ULL);
    cesium::flight::record(cesium::flight::Category::Crash, cesium::flight::Level::Fatal,
                           "veh_fatal", "EXCEPTION_STACK_OVERFLOW", 0xC00000FDULL, 0x7FF0001234ULL);

    uint32_t written = 0;
    CHECK(cesium::flight::dump_to_file_raw(path.c_str(), &written));
    CHECK(written == 2);

    std::ifstream in(path, std::ios::binary);
    CHECK(in.good());
    cesium::flight::FlightFileHeader hdr{};
    in.read(reinterpret_cast<char*>(&hdr), sizeof(hdr));
    CHECK(in.gcount() == sizeof(hdr));
    CHECK(std::memcmp(hdr.magic, "CSFL", 4) == 0);
    CHECK(hdr.version == cesium::flight::kFormatVersion);
    CHECK(hdr.record_size == sizeof(cesium::flight::FlightRecord));
    CHECK(hdr.record_count == 2);
    CHECK(hdr.pid == GetCurrentProcessId());
    CHECK(hdr.dumped_unix_ms > 0);

    cesium::flight::FlightRecord r0{}, r1{};
    in.read(reinterpret_cast<char*>(&r0), sizeof(r0));
    in.read(reinterpret_cast<char*>(&r1), sizeof(r1));
    CHECK(in.gcount() == sizeof(r1));
    in.close();

    CHECK(r0.seq == 1);
    CHECK(r1.seq == 2);
    CHECK(r0.category == static_cast<uint16_t>(cesium::flight::Category::Boot));
    CHECK(r0.level == static_cast<uint16_t>(cesium::flight::Level::Info));
    CHECK(std::strcmp(r0.tag, "boot_start") == 0);
    CHECK(std::strcmp(r0.msg, "hello world") == 0); // newline sanitized
    CHECK(r0.arg0 == 0x11223344ULL);
    CHECK(r0.arg1 == 0x55667788ULL);
    CHECK(r1.arg0 == 0xC00000FDULL);
    CHECK(std::strcmp(r1.tag, "veh_fatal") == 0);

    // 2. Ring wrap-around preserves latest kRingCapacity entries in chronological order
    cesium::flight::reset();
    const uint32_t total = cesium::flight::kRingCapacity + 37;
    for (uint32_t i = 0; i < total; ++i)
    {
        char msg[32] = {};
        sprintf_s(msg, "ev-%u", i);
        cesium::flight::record(cesium::flight::Category::Lifecycle, cesium::flight::Level::Info,
                               "wrap", msg, i, 0);
    }

    written = 0;
    CHECK(cesium::flight::dump_to_file_raw(path.c_str(), &written));
    CHECK(written == cesium::flight::kRingCapacity);

    std::ifstream in2(path, std::ios::binary);
    CHECK(in2.good());
    in2.read(reinterpret_cast<char*>(&hdr), sizeof(hdr));
    CHECK(hdr.record_count == cesium::flight::kRingCapacity);

    std::vector<cesium::flight::FlightRecord> recs(cesium::flight::kRingCapacity);
    in2.read(reinterpret_cast<char*>(recs.data()),
             static_cast<std::streamsize>(recs.size() * sizeof(cesium::flight::FlightRecord)));
    CHECK(in2.good());
    in2.close();

    CHECK(recs.front().seq == 38); // seq 1..37 overwritten
    CHECK(recs.back().seq == total);
    for (size_t i = 1; i < recs.size(); ++i)
        CHECK(recs[i].seq == recs[i - 1].seq + 1);

    DeleteFileW(path.c_str());
    return 0;
}
