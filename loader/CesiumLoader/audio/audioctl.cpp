// audioctl.cpp - 原生音频控制通道实现
#include "audio/audioctl.h"

#include "config/config.h"
#include "platform/loader.h"

#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <mmsystem.h>

#include <string>
#include <vector>
#include <sstream>
#include <cwchar>
#include <cstring>
#include <algorithm>
#include <atomic>

#pragma comment(lib, "ws2_32.lib")
#pragma comment(lib, "winmm.lib")

namespace
{

const wchar_t* kRequestName = L"request.txt";
const wchar_t* kStateName = L"state.txt";
const wchar_t* kPortName = L"port.txt";

const int kMaxDirs = 2;
std::wstring g_dirs[kMaxDirs];
int g_dir_count = 0;

volatile LONG g_started = 0;
std::atomic<bool> g_running{ false };
HANDLE g_worker_thread = NULL;
SOCKET g_socket = INVALID_SOCKET;
int g_bound_port = 0;
bool g_wsa_started = false;

std::atomic<int> g_sfx_counter{ 0 };
const int kSfxSlotCount = 8;

struct SfxSlot
{
    std::wstring path;
    int last_vol = -1;
};

SfxSlot g_sfx_slots[kSfxSlotCount];
std::wstring g_voice_path;
int g_voice_vol = -1;

const int kBgmSlotCount = 4;

struct BgmSlot
{
    std::wstring path;
    bool open = false;
    bool paused = false;
    bool loop = true;
    int last_vol = -1;
};

BgmSlot g_bgm_slots[kBgmSlotCount];
int g_active_bgm_slot = -1;
std::vector<int> g_suspended_bgm_order;

HANDLE g_stop_event = NULL;
WSAEVENT g_socket_event = WSA_INVALID_EVENT;
HANDLE g_dir_events[kMaxDirs] = { NULL, NULL };

std::wstring local_appdata_mirror()
{
    wchar_t buf[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) return std::wstring();
    return std::wstring(buf) + L"\\AstralParty_ModLoader\\audio";
}

std::wstring path_of(const std::wstring& dir, const wchar_t* name)
{
    return dir + L"\\" + name;
}

bool ensure_dir(const std::wstring& dir)
{
    if (dir.empty()) return false;

    DWORD attr = GetFileAttributesW(dir.c_str());
    if (attr != INVALID_FILE_ATTRIBUTES) return (attr & FILE_ATTRIBUTE_DIRECTORY) != 0;

    size_t slash = dir.find_last_of(L"\\/");
    if (slash != std::wstring::npos && slash > 2)
    {
        if (!ensure_dir(dir.substr(0, slash))) return false;
    }
    return CreateDirectoryW(dir.c_str(), nullptr) != 0;
}

bool read_text(const std::wstring& path, std::string& out)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ,
                           FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;

    LARGE_INTEGER size{};
    if (!GetFileSizeEx(h, &size) || size.QuadPart > 16384) { CloseHandle(h); return false; }

    std::string buf((size_t)size.QuadPart, '\0');
    DWORD read = 0;
    BOOL ok = TRUE;
    if (!buf.empty())
        ok = ReadFile(h, &buf[0], (DWORD)buf.size(), &read, nullptr);
    CloseHandle(h);
    if (!ok) return false;

    buf.resize(read);
    out.swap(buf);
    return true;
}

bool write_text(const std::wstring& path, const std::string& text)
{
    std::wstring tmp = path + L".tmp";
    HANDLE h = CreateFileW(tmp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;

    DWORD written = 0;
    BOOL ok = TRUE;
    if (!text.empty()) ok = WriteFile(h, text.data(), (DWORD)text.size(), &written, nullptr);
    if (ok && !text.empty()) ok = (written == text.size());
    if (ok) ok = FlushFileBuffers(h);
    CloseHandle(h);

    if (!ok) { DeleteFileW(tmp.c_str()); return false; }
    if (!MoveFileExW(tmp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING))
    {
        DeleteFileW(tmp.c_str());
        return false;
    }
    return true;
}

std::wstring utf8_to_wide(const std::string& text)
{
    if (text.empty()) return std::wstring();

    int need = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.c_str(),
                                   static_cast<int>(text.size()), nullptr, 0);
    if (need <= 0) return std::wstring();

    std::wstring out(static_cast<size_t>(need), L'\0');
    int got = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.c_str(),
                                  static_cast<int>(text.size()), &out[0], need);
    if (got <= 0) return std::wstring();

    out.resize(static_cast<size_t>(got));
    return out;
}

bool has_allowed_audio_extension(const std::wstring& path)
{
    size_t dot = path.find_last_of(L'.');
    if (dot == std::wstring::npos) return false;
    const wchar_t* ext = path.c_str() + dot;
    static const wchar_t* const kAllowed[] = {
        L".wav", L".mp3", L".ogg", L".flac", L".wma", L".m4a", L".aac", L".mid", L".midi"
    };
    for (const wchar_t* allowed : kAllowed)
    {
        if (_wcsicmp(ext, allowed) == 0) return true;
    }
    return false;
}

// 严格校验音频路径，防止 MCI 命令注入（含双引号/控制字符）、UNC 路径（NTLM 泄露）或设备路径。
bool is_valid_audio_path(const std::wstring& path)
{
    if (path.size() < 4 || path.size() > 4096) return false;

    const wchar_t drive = path[0];
    const bool ascii_alpha = (drive >= L'A' && drive <= L'Z') || (drive >= L'a' && drive <= L'z');
    if (!ascii_alpha || path[1] != L':' || (path[2] != L'\\' && path[2] != L'/'))
        return false;

    for (wchar_t ch : path)
    {
        if (ch < 0x20 || ch == 0x7F || ch == L'"')
            return false;
    }

    if (!has_allowed_audio_extension(path)) return false;

    WIN32_FILE_ATTRIBUTE_DATA attrs{};
    if (!GetFileAttributesExW(path.c_str(), GetFileExInfoStandard, &attrs)) return false;
    if ((attrs.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0) return false;

    const long long size = (static_cast<long long>(attrs.nFileSizeHigh) << 32) | attrs.nFileSizeLow;
    const long long kMaxAudioBytes = 256ll * 1024 * 1024;
    return size > 0 && size <= kMaxAudioBytes;
}

std::vector<std::string> split(const std::string& s, char delim)
{
    std::vector<std::string> elems;
    std::stringstream ss(s);
    std::string item;
    while (std::getline(ss, item, delim))
    {
        elems.push_back(item);
    }
    return elems;
}

void write_state_and_port(int port)
{
    std::string state;
    state += "version="; state += cesium::config::LoaderConfig::loaderVersion; state += "\r\n";
    state += "available=1\r\n";
    state += "port=" + std::to_string(port) + "\r\n";
    state += "audio=mci,wav,mp3,bgmstack\r\n";

    std::string port_str = std::to_string(port) + "\r\n";

    for (int i = 0; i < g_dir_count; i++)
    {
        write_text(path_of(g_dirs[i], kPortName), port_str);
        write_text(path_of(g_dirs[i], kStateName), state);
    }
}

// -----------------------------------------------------------------------------
// MCI 播放逻辑
// -----------------------------------------------------------------------------

void log_mci_error(const wchar_t* stage, MCIERROR err, const std::wstring& detail)
{
    wchar_t msg[256] = {};
    if (mciGetErrorStringW(err, msg, 256) == FALSE)
    {
        wcscpy_s(msg, L"unknown MCI error");
    }
    log_line(L"[audioctl] " + std::wstring(stage) + L" (err=" + std::to_wstring(err) +
             L": " + msg + L") " + detail);
}

std::wstring short_path_for_mci(const std::wstring& wide_path)
{
    if (wide_path.empty()) return std::wstring();
    const DWORD need = GetShortPathNameW(wide_path.c_str(), nullptr, 0);
    if (need == 0) return std::wstring();

    std::wstring short_path(static_cast<size_t>(need), L'\0');
    const DWORD got = GetShortPathNameW(wide_path.c_str(), &short_path[0], need);
    if (got == 0 || got >= need) return std::wstring();

    short_path.resize(static_cast<size_t>(got));
    if (short_path == wide_path) return std::wstring();
    return short_path;
}

MCIERROR open_mci_alias_with_path(const std::wstring& path, const std::wstring& alias)
{
    // Windows 下默认 open "foo.wav" 会选 waveaudio 驱动，而 waveaudio 不支持
    // setaudio volume (err=261) 和 play repeat (err=259)；mpegvideo 支持二者。
    std::wstring open_cmd = L"open \"" + path + L"\" type mpegvideo alias " + alias;
    MCIERROR err = mciSendStringW(open_cmd.c_str(), NULL, 0, NULL);
    if (err == 0) return 0;

    open_cmd = L"open \"" + path + L"\" alias " + alias;
    err = mciSendStringW(open_cmd.c_str(), NULL, 0, NULL);
    if (err == 0) return 0;

    open_cmd = L"open \"" + path + L"\" type waveaudio alias " + alias;
    return mciSendStringW(open_cmd.c_str(), NULL, 0, NULL);
}

MCIERROR open_mci_alias(const std::wstring& wide_path, const std::wstring& alias)
{
    MCIERROR err = open_mci_alias_with_path(wide_path, alias);
    if (err == 0) return 0;

    // Windows 旧版 MCI 驱动在路径含非系统 CP_ACP 中文/日文字符或路径过长(部分驱动 >=127 字符)
    // 时容易直接报 MCIERR_INVALID_FILE(275)；回退 8.3 短路径可绕过此类编码与长度限制。
    const std::wstring short_path = short_path_for_mci(wide_path);
    if (!short_path.empty())
    {
        MCIERROR short_err = open_mci_alias_with_path(short_path, alias);
        if (short_err == 0) return 0;
    }
    return err;
}

std::wstring bgm_alias(int slot)
{
    return L"CesiumBgm" + std::to_wstring(slot);
}

void remove_suspended_slot(int slot)
{
    g_suspended_bgm_order.erase(
        std::remove(g_suspended_bgm_order.begin(), g_suspended_bgm_order.end(), slot),
        g_suspended_bgm_order.end());
}

void close_bgm_slot(int slot)
{
    if (slot < 0 || slot >= kBgmSlotCount) return;

    if (g_bgm_slots[slot].open)
    {
        std::wstring alias = bgm_alias(slot);
        mciSendStringW((L"stop " + alias).c_str(), NULL, 0, NULL);
        mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
    }

    g_bgm_slots[slot].path.clear();
    g_bgm_slots[slot].open = false;
    g_bgm_slots[slot].paused = false;
    g_bgm_slots[slot].loop = true;
    g_bgm_slots[slot].last_vol = -1;

    if (g_active_bgm_slot == slot) g_active_bgm_slot = -1;
    remove_suspended_slot(slot);
}

int find_suspended_bgm_slot(const std::wstring& wide_path)
{
    for (int i = static_cast<int>(g_suspended_bgm_order.size()) - 1; i >= 0; i--)
    {
        int slot = g_suspended_bgm_order[static_cast<size_t>(i)];
        if (slot >= 0 && slot < kBgmSlotCount && g_bgm_slots[slot].open && g_bgm_slots[slot].path == wide_path)
        {
            return slot;
        }
    }
    return -1;
}

int allocate_bgm_slot()
{
    for (int i = 0; i < kBgmSlotCount; i++)
    {
        if (!g_bgm_slots[i].open) return i;
    }

    if (!g_suspended_bgm_order.empty())
    {
        int oldest = g_suspended_bgm_order.front();
        close_bgm_slot(oldest);
        return oldest;
    }

    close_bgm_slot(0);
    return 0;
}

bool open_and_play_bgm_slot(int slot, const std::wstring& wide_path, int vol, bool loop)
{
    if (slot < 0 || slot >= kBgmSlotCount) return false;

    close_bgm_slot(slot);
    std::wstring alias = bgm_alias(slot);

    MCIERROR err = open_mci_alias(wide_path, alias);
    if (err != 0)
    {
        log_mci_error(L"BGM open failed", err, wide_path);
        return false;
    }

    if (vol >= 0 && vol <= 1000)
    {
        std::wstring vol_cmd = L"setaudio " + alias + L" volume to " + std::to_wstring(vol);
        mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
    }

    std::wstring play_cmd = loop ? (L"play " + alias + L" repeat") : (L"play " + alias + L" from 0");
    err = mciSendStringW(play_cmd.c_str(), NULL, 0, NULL);
    if (err != 0 && loop)
    {
        // 若回退到不支持 repeat 的驱动，至少单次起播而不是静默
        err = mciSendStringW((L"play " + alias + L" from 0").c_str(), NULL, 0, NULL);
    }
    if (err != 0)
    {
        log_mci_error(L"BGM play failed", err, wide_path);
        mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
        return false;
    }

    g_bgm_slots[slot].path = wide_path;
    g_bgm_slots[slot].open = true;
    g_bgm_slots[slot].paused = false;
    g_bgm_slots[slot].loop = loop;
    g_bgm_slots[slot].last_vol = vol;
    return true;
}

void close_all_mci_aliases()
{
    for (int i = 0; i < kSfxSlotCount; i++)
    {
        std::wstring alias = L"CesiumSfx" + std::to_wstring(i);
        mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
        g_sfx_slots[i].path.clear();
        g_sfx_slots[i].last_vol = -1;
    }
    mciSendStringW(L"close CesiumVoice", NULL, 0, NULL);
    g_voice_path.clear();
    g_voice_vol = -1;

    for (int i = 0; i < kBgmSlotCount; i++)
    {
        close_bgm_slot(i);
    }
    g_active_bgm_slot = -1;
    g_suspended_bgm_order.clear();
}

void execute_sfx(const std::wstring& wide_path, int vol)
{
    if (!is_valid_audio_path(wide_path)) return;
    // 1. 查找是否已有槽位加载了该文件，若已加载则直接复用槽位 play from 0，避免重复 open 导致卡顿
    int slot = -1;
    for (int i = 0; i < kSfxSlotCount; i++)
    {
        if (!g_sfx_slots[i].path.empty() && g_sfx_slots[i].path == wide_path)
        {
            slot = i;
            break;
        }
    }

    if (slot >= 0)
    {
        std::wstring alias = L"CesiumSfx" + std::to_wstring(slot);
        if (vol >= 0 && vol <= 1000 && vol != g_sfx_slots[slot].last_vol)
        {
            std::wstring vol_cmd = L"setaudio " + alias + L" volume to " + std::to_wstring(vol);
            mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
            g_sfx_slots[slot].last_vol = vol;
        }
        std::wstring play_cmd = L"play " + alias + L" from 0";
        mciSendStringW(play_cmd.c_str(), NULL, 0, NULL);
        return;
    }

    // 2. 未加载过: 轮转分配新槽位并 open
    slot = (g_sfx_counter.fetch_add(1) & 0x7FFFFFFF) % kSfxSlotCount;
    std::wstring alias = L"CesiumSfx" + std::to_wstring(slot);

    mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
    g_sfx_slots[slot].path.clear();
    g_sfx_slots[slot].last_vol = -1;

    MCIERROR err = open_mci_alias(wide_path, alias);
    if (err != 0)
    {
        log_mci_error(L"SFX open failed, fallback PlaySoundW", err, wide_path);
        // MCI 解码失败兜底：使用底层 PlaySoundW 异步播放
        PlaySoundW(wide_path.c_str(), NULL, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
        return;
    }

    g_sfx_slots[slot].path = wide_path;

    if (vol >= 0 && vol <= 1000)
    {
        std::wstring vol_cmd = L"setaudio " + alias + L" volume to " + std::to_wstring(vol);
        mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
        g_sfx_slots[slot].last_vol = vol;
    }

    std::wstring play_cmd = L"play " + alias + L" from 0";
    mciSendStringW(play_cmd.c_str(), NULL, 0, NULL);
}

void execute_voice(const std::wstring& wide_path, int vol)
{
    if (!is_valid_audio_path(wide_path)) return;
    std::wstring alias = L"CesiumVoice";
    if (g_voice_path == wide_path && !g_voice_path.empty())
    {
        if (vol >= 0 && vol <= 1000 && vol != g_voice_vol)
        {
            std::wstring vol_cmd = L"setaudio " + alias + L" volume to " + std::to_wstring(vol);
            mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
            g_voice_vol = vol;
        }
        std::wstring play_cmd = L"play " + alias + L" from 0";
        mciSendStringW(play_cmd.c_str(), NULL, 0, NULL);
        return;
    }

    mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
    g_voice_path.clear();
    g_voice_vol = -1;

    MCIERROR err = open_mci_alias(wide_path, alias);
    if (err != 0)
    {
        log_mci_error(L"Voice open failed, fallback PlaySoundW", err, wide_path);
        PlaySoundW(wide_path.c_str(), NULL, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
        return;
    }

    g_voice_path = wide_path;

    if (vol >= 0 && vol <= 1000)
    {
        std::wstring vol_cmd = L"setaudio " + alias + L" volume to " + std::to_wstring(vol);
        mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
        g_voice_vol = vol;
    }

    std::wstring play_cmd = L"play " + alias + L" from 0";
    mciSendStringW(play_cmd.c_str(), NULL, 0, NULL);
}

void set_bgm_slot_volume(int slot, int vol)
{
    if (slot < 0 || slot >= kBgmSlotCount || !g_bgm_slots[slot].open) return;
    if (vol < 0 || vol > 1000) return;

    if (vol != g_bgm_slots[slot].last_vol)
    {
        std::wstring vol_cmd = L"setaudio " + bgm_alias(slot) + L" volume to " + std::to_wstring(vol);
        mciSendStringW(vol_cmd.c_str(), NULL, 0, NULL);
        g_bgm_slots[slot].last_vol = vol;
    }
}

void execute_bgm_play(const std::wstring& wide_path, int vol, bool loop)
{
    if (!is_valid_audio_path(wide_path)) return;
    if (g_active_bgm_slot >= 0)
    {
        close_bgm_slot(g_active_bgm_slot);
    }

    int slot = allocate_bgm_slot();
    if (open_and_play_bgm_slot(slot, wide_path, vol, loop))
    {
        g_active_bgm_slot = slot;
    }
}

void execute_bgm_push(const std::wstring& wide_path, int vol, bool loop)
{
    if (!is_valid_audio_path(wide_path)) return;
    if (g_active_bgm_slot >= 0 && g_bgm_slots[g_active_bgm_slot].open)
    {
        if (g_bgm_slots[g_active_bgm_slot].path == wide_path)
        {
            set_bgm_slot_volume(g_active_bgm_slot, vol);
            if (g_bgm_slots[g_active_bgm_slot].paused)
            {
                std::wstring alias = bgm_alias(g_active_bgm_slot);
                MCIERROR err = mciSendStringW((L"resume " + alias).c_str(), NULL, 0, NULL);
                if (err != 0)
                {
                    if (!open_and_play_bgm_slot(g_active_bgm_slot, wide_path, vol, loop)) return;
                }
                g_bgm_slots[g_active_bgm_slot].paused = false;
            }
            return;
        }

        int prev = g_active_bgm_slot;
        mciSendStringW((L"pause " + bgm_alias(prev)).c_str(), NULL, 0, NULL);
        g_bgm_slots[prev].paused = true;
        remove_suspended_slot(prev);
        g_suspended_bgm_order.push_back(prev);
        g_active_bgm_slot = -1;
    }

    int existing = find_suspended_bgm_slot(wide_path);
    if (existing >= 0)
    {
        remove_suspended_slot(existing);
        set_bgm_slot_volume(existing, vol);
        MCIERROR err = mciSendStringW((L"resume " + bgm_alias(existing)).c_str(), NULL, 0, NULL);
        if (err != 0)
        {
            if (!open_and_play_bgm_slot(existing, wide_path, vol, loop)) return;
        }
        g_bgm_slots[existing].paused = false;
        g_active_bgm_slot = existing;
        return;
    }

    int slot = allocate_bgm_slot();
    if (open_and_play_bgm_slot(slot, wide_path, vol, loop))
    {
        g_active_bgm_slot = slot;
    }
}

void execute_bgm_resume_path(const std::wstring& wide_path, int vol, bool loop)
{
    if (!is_valid_audio_path(wide_path)) return;
    if (g_active_bgm_slot >= 0 && g_bgm_slots[g_active_bgm_slot].open && g_bgm_slots[g_active_bgm_slot].path == wide_path)
    {
        set_bgm_slot_volume(g_active_bgm_slot, vol);
        if (g_bgm_slots[g_active_bgm_slot].paused)
        {
            MCIERROR err = mciSendStringW((L"resume " + bgm_alias(g_active_bgm_slot)).c_str(), NULL, 0, NULL);
            if (err != 0)
            {
                if (!open_and_play_bgm_slot(g_active_bgm_slot, wide_path, vol, loop)) return;
            }
            g_bgm_slots[g_active_bgm_slot].paused = false;
        }
        return;
    }

    if (g_active_bgm_slot >= 0)
    {
        close_bgm_slot(g_active_bgm_slot);
    }

    int slot = find_suspended_bgm_slot(wide_path);
    if (slot >= 0)
    {
        remove_suspended_slot(slot);
        set_bgm_slot_volume(slot, vol);
        MCIERROR err = mciSendStringW((L"resume " + bgm_alias(slot)).c_str(), NULL, 0, NULL);
        if (err != 0)
        {
            if (!open_and_play_bgm_slot(slot, wide_path, vol, loop)) return;
        }
        g_bgm_slots[slot].paused = false;
        g_active_bgm_slot = slot;
        return;
    }

    int fresh = allocate_bgm_slot();
    if (open_and_play_bgm_slot(fresh, wide_path, vol, loop))
    {
        g_active_bgm_slot = fresh;
    }
}

void execute_bgm_stop()
{
    for (int i = 0; i < kBgmSlotCount; i++)
    {
        close_bgm_slot(i);
    }
    g_active_bgm_slot = -1;
    g_suspended_bgm_order.clear();
}

void execute_bgm_pause()
{
    if (g_active_bgm_slot < 0 || !g_bgm_slots[g_active_bgm_slot].open) return;
    mciSendStringW((L"pause " + bgm_alias(g_active_bgm_slot)).c_str(), NULL, 0, NULL);
    g_bgm_slots[g_active_bgm_slot].paused = true;
}

void execute_bgm_resume(int vol = -1)
{
    if (g_active_bgm_slot < 0 || !g_bgm_slots[g_active_bgm_slot].open) return;
    set_bgm_slot_volume(g_active_bgm_slot, vol);
    mciSendStringW((L"resume " + bgm_alias(g_active_bgm_slot)).c_str(), NULL, 0, NULL);
    g_bgm_slots[g_active_bgm_slot].paused = false;
}

void execute_bgm_volume(int vol)
{
    set_bgm_slot_volume(g_active_bgm_slot, vol);
}

void execute_bgm_drop(const std::wstring& wide_path)
{
    int slot = find_suspended_bgm_slot(wide_path);
    while (slot >= 0)
    {
        close_bgm_slot(slot);
        slot = find_suspended_bgm_slot(wide_path);
    }
}

void execute_bgm_drop_suspended()
{
    std::vector<int> copy = g_suspended_bgm_order;
    for (int slot : copy)
    {
        close_bgm_slot(slot);
    }
    g_suspended_bgm_order.clear();
}

void execute_stop(const std::string& channel)
{
    if (channel == "voice")
    {
        mciSendStringW(L"stop CesiumVoice", NULL, 0, NULL);
        mciSendStringW(L"close CesiumVoice", NULL, 0, NULL);
        g_voice_path.clear();
        g_voice_vol = -1;
    }
    else if (channel == "sfx")
    {
        for (int i = 0; i < kSfxSlotCount; i++)
        {
            std::wstring alias = L"CesiumSfx" + std::to_wstring(i);
            mciSendStringW((L"stop " + alias).c_str(), NULL, 0, NULL);
            mciSendStringW((L"close " + alias).c_str(), NULL, 0, NULL);
            g_sfx_slots[i].path.clear();
            g_sfx_slots[i].last_vol = -1;
        }
    }
    else if (channel == "bgm")
    {
        execute_bgm_stop();
    }
}

void handle_command(const std::string& raw)
{
    if (raw.empty()) return;

    // 清除换行回车
    std::string line = raw;
    while (!line.empty() && (line.back() == '\r' || line.back() == '\n' || line.back() == ' '))
    {
        line.pop_back();
    }
    if (line.empty()) return;

    auto parts = split(line, '|');
    if (parts.empty()) return;

    const std::string& op = parts[0];

    if (op == "PLAY" && parts.size() >= 4)
    {
        // PLAY|<channel>|<volume 0-1000>|<path>
        const std::string& channel = parts[1];
        int vol = std::atoi(parts[2].c_str());
        std::wstring wide_path = utf8_to_wide(parts[3]);

        if (channel == "voice")
        {
            execute_voice(wide_path, vol);
        }
        else
        {
            execute_sfx(wide_path, vol);
        }
    }
    else if (op == "BGM_PLAY" && parts.size() >= 4)
    {
        // BGM_PLAY|<volume 0-1000>|<loop 0/1>|<path>
        int vol = std::atoi(parts[1].c_str());
        bool loop = (parts[2] == "1" || parts[2] == "true");
        std::wstring wide_path = utf8_to_wide(parts[3]);
        execute_bgm_play(wide_path, vol, loop);
    }
    else if (op == "BGM_PUSH" && parts.size() >= 4)
    {
        // BGM_PUSH|<volume 0-1000>|<loop 0/1>|<path>
        int vol = std::atoi(parts[1].c_str());
        bool loop = (parts[2] == "1" || parts[2] == "true");
        std::wstring wide_path = utf8_to_wide(parts[3]);
        execute_bgm_push(wide_path, vol, loop);
    }
    else if (op == "BGM_RESUME_PATH" && parts.size() >= 4)
    {
        // BGM_RESUME_PATH|<volume 0-1000>|<loop 0/1>|<path>
        int vol = std::atoi(parts[1].c_str());
        bool loop = (parts[2] == "1" || parts[2] == "true");
        std::wstring wide_path = utf8_to_wide(parts[3]);
        execute_bgm_resume_path(wide_path, vol, loop);
    }
    else if (op == "BGM_DROP" && parts.size() >= 2)
    {
        std::wstring wide_path = utf8_to_wide(parts[1]);
        execute_bgm_drop(wide_path);
    }
    else if (op == "BGM_DROP_SUSPENDED")
    {
        execute_bgm_drop_suspended();
    }
    else if (op == "BGM_STOP")
    {
        execute_bgm_stop();
    }
    else if (op == "BGM_PAUSE")
    {
        execute_bgm_pause();
    }
    else if (op == "BGM_RESUME")
    {
        int vol = parts.size() >= 2 ? std::atoi(parts[1].c_str()) : -1;
        execute_bgm_resume(vol);
    }
    else if (op == "BGM_VOL" && parts.size() >= 2)
    {
        int vol = std::atoi(parts[1].c_str());
        execute_bgm_volume(vol);
    }
    else if (op == "STOP" && parts.size() >= 2)
    {
        execute_stop(parts[1]);
    }
}

// -----------------------------------------------------------------------------
// 工作线程
// -----------------------------------------------------------------------------

DWORD WINAPI audioctl_worker(LPVOID)
{
    try
    {
        std::string last_request[kMaxDirs];

        // 初始化已有的 request.txt 避免执行历史命令
        for (int i = 0; i < g_dir_count; i++)
        {
            read_text(path_of(g_dirs[i], kRequestName), last_request[i]);
        }

        char recv_buf[4096];
        int timeout_ticks = 0;
        const int kWatchdogTicks = 10;   // 10 × 500ms 超时 = 约 5 秒兜底重读一次

        while (g_running.load())
        {
            HANDLE wait_handles[1 + 1 + kMaxDirs];
            int handle_count = 0;

            if (g_stop_event != NULL)
            {
                wait_handles[handle_count++] = g_stop_event;
            }

            if (g_socket_event != WSA_INVALID_EVENT && g_socket_event != NULL)
            {
                wait_handles[handle_count++] = g_socket_event;
            }

            // 目录句柄 -> wait_handles 下标的映射。不能用 "dir_start_idx + i" 推算:
            // 某个目录的通知句柄创建失败(NULL/INVALID)时数组是压缩的, 推算会整体错一位,
            // 结果是"信号被算到别的目录头上"、真正有变更的目录永远读不到。
            int dir_wait_idx[kMaxDirs];
            for (int i = 0; i < kMaxDirs; i++) dir_wait_idx[i] = -1;
            for (int i = 0; i < g_dir_count; i++)
            {
                if (g_dir_events[i] != NULL && g_dir_events[i] != INVALID_HANDLE_VALUE)
                {
                    dir_wait_idx[i] = handle_count;
                    wait_handles[handle_count++] = g_dir_events[i];
                }
            }

            DWORD wait_res = WAIT_TIMEOUT;
            if (handle_count > 0)
            {
                wait_res = WaitForMultipleObjects(handle_count, wait_handles, FALSE, 500);
                if (wait_res == WAIT_FAILED)
                {
                    Sleep(100);
                    wait_res = WAIT_TIMEOUT;
                }
            }
            else
            {
                Sleep(100);
            }

            if (!g_running.load()) break;

            // 1. 尝试从 UDP 套接字非阻塞接收数据
            if (g_socket != INVALID_SOCKET)
            {
                for (;;)
                {
                    sockaddr_in client_addr{};
                    int client_len = sizeof(client_addr);
                    int n = recvfrom(g_socket, recv_buf, sizeof(recv_buf) - 1, 0,
                                     (sockaddr*)&client_addr, &client_len);
                    if (n > 0)
                    {
                        if (client_addr.sin_addr.s_addr != htonl(INADDR_LOOPBACK))
                            continue;
                        recv_buf[n] = '\0';
                        handle_command(std::string(recv_buf, static_cast<size_t>(n)));
                    }
                    else
                    {
                        break;
                    }
                }
                if (g_socket_event != WSA_INVALID_EVENT && g_socket_event != NULL)
                {
                    WSAResetEvent(g_socket_event);
                }
            }

            // 2. 检查目录变更通知（仅当目录发生变更时才读取文件，避免空闲轮询大量打开文件）
            bool force_read_all = false;
            if (wait_res == WAIT_TIMEOUT)
            {
                if (++timeout_ticks >= kWatchdogTicks)
                {
                    timeout_ticks = 0;
                    force_read_all = true;
                }
            }
            else
            {
                timeout_ticks = 0;
            }

            for (int i = 0; i < g_dir_count; i++)
            {
                bool has_event = (dir_wait_idx[i] >= 0);
                bool dir_signaled = force_read_all || !has_event;
                if (has_event && wait_res == (DWORD)(WAIT_OBJECT_0 + dir_wait_idx[i]))
                {
                    dir_signaled = true;
                    if (!FindNextChangeNotification(g_dir_events[i]))
                    {
                        FindCloseChangeNotification(g_dir_events[i]);
                        g_dir_events[i] = NULL;
                    }
                }

                if (dir_signaled)
                {
                    std::string content;
                    if (read_text(path_of(g_dirs[i], kRequestName), content))
                    {
                        if (content != last_request[i])
                        {
                            last_request[i] = content;
                            std::stringstream ss(content);
                            std::string line;
                            while (std::getline(ss, line))
                            {
                                handle_command(line);
                            }
                        }
                    }
                }
            }
        }
    }
    catch (const std::exception& ex)
    {
        log_line(std::string("[audioctl] worker exception: ") + ex.what());
    }
    catch (...)
    {
        log_line("[audioctl] worker unknown exception");
    }

    close_all_mci_aliases();
    return 0;
}

} // namespace

std::wstring audioctl_dir()
{
    return loader_root() + L"\\audio";
}

void audioctl_start(const std::wstring& dir)
{
    if (InterlockedExchange(&g_started, 1) != 0) return;

    g_dir_count = 0;
    if (!dir.empty())
    {
        if (ensure_dir(dir)) g_dirs[g_dir_count++] = dir;
    }

    std::wstring mirror = local_appdata_mirror();
    if (!mirror.empty() && mirror != dir)
    {
        if (ensure_dir(mirror)) g_dirs[g_dir_count++] = mirror;
    }

    // 目录变更通知句柄
    for (int i = 0; i < g_dir_count; i++)
    {
        g_dir_events[i] = FindFirstChangeNotificationW(
            g_dirs[i].c_str(),
            FALSE,
            FILE_NOTIFY_CHANGE_FILE_NAME | FILE_NOTIFY_CHANGE_LAST_WRITE | FILE_NOTIFY_CHANGE_SIZE);
    }

    g_stop_event = CreateEventW(nullptr, TRUE, FALSE, nullptr);

    // 初始化 Winsock
    WSADATA wsaData{};
    if (WSAStartup(MAKEWORD(2, 2), &wsaData) == 0)
    {
        g_wsa_started = true;
        g_socket = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (g_socket != INVALID_SOCKET)
        {
            u_long non_blocking = 1;
            ioctlsocket(g_socket, FIONBIO, &non_blocking);

            sockaddr_in addr{};
            addr.sin_family = AF_INET;
            addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK); // 127.0.0.1
            addr.sin_port = htons(0); // 随机分配空闲端口

            if (bind(g_socket, (sockaddr*)&addr, sizeof(addr)) == 0)
            {
                sockaddr_in bound{};
                int bound_len = sizeof(bound);
                if (getsockname(g_socket, (sockaddr*)&bound, &bound_len) == 0)
                {
                    g_bound_port = ntohs(bound.sin_port);
                }
            }

            if (g_bound_port > 0)
            {
                g_socket_event = WSACreateEvent();
                if (g_socket_event != WSA_INVALID_EVENT)
                {
                    WSAEventSelect(g_socket, g_socket_event, FD_READ | FD_CLOSE);
                }
            }
            else
            {
                closesocket(g_socket);
                g_socket = INVALID_SOCKET;
            }
        }
    }

    if (g_bound_port > 0)
    {
        SetEnvironmentVariableW(L"CESIUM_AUDIO_PORT", std::to_wstring(g_bound_port).c_str());
        SetEnvironmentVariableW(L"CESIUM_AUDIO_CAPS", L"bgmstack");
        write_state_and_port(g_bound_port);
        log_line(L"[audioctl] Native audio service ready on 127.0.0.1:" + std::to_wstring(g_bound_port) +
                 L"  2 dir(s): " + dir + L"  " + mirror);
    }
    else
    {
        SetEnvironmentVariableW(L"CESIUM_AUDIO_CAPS", L"bgmstack");
        write_state_and_port(0);
        log_line(L"[audioctl] Native audio service file-only fallback ready  2 dir(s): " + dir + L"  " + mirror);
    }

    g_running.store(true);
    g_worker_thread = CreateThread(nullptr, 0, audioctl_worker, nullptr, 0, nullptr);
}

void audioctl_stop()
{
    if (!g_running.exchange(false)) return;

    if (g_stop_event != NULL)
    {
        SetEvent(g_stop_event);
    }

    // 先等待工作线程退出（MCI 别名具有线程亲和性，由工作线程在退出前自行 close_all_mci_aliases），
    // 再关闭它正在等待的内核/Winsock 句柄，避免关闭正在使用的句柄导致竞态/异常。
    bool worker_stopped = true;
    if (g_worker_thread != NULL)
    {
        DWORD wait_rc = WaitForSingleObject(g_worker_thread, 3000);
        worker_stopped = (wait_rc == WAIT_OBJECT_0);
        CloseHandle(g_worker_thread);
        g_worker_thread = NULL;
    }

    if (!worker_stopped)
    {
        // 工作线程未能在超时内退出，保留句柄交由进程退出时由 OS 回收，避免 UAF。
        return;
    }

    if (g_socket != INVALID_SOCKET)
    {
        closesocket(g_socket);
        g_socket = INVALID_SOCKET;
    }

    if (g_socket_event != WSA_INVALID_EVENT && g_socket_event != NULL)
    {
        WSACloseEvent(g_socket_event);
        g_socket_event = WSA_INVALID_EVENT;
    }

    for (int i = 0; i < g_dir_count; i++)
    {
        if (g_dir_events[i] != NULL && g_dir_events[i] != INVALID_HANDLE_VALUE)
        {
            FindCloseChangeNotification(g_dir_events[i]);
            g_dir_events[i] = NULL;
        }
    }

    if (g_stop_event != NULL)
    {
        CloseHandle(g_stop_event);
        g_stop_event = NULL;
    }

    if (g_wsa_started)
    {
        WSACleanup();
        g_wsa_started = false;
    }
}
