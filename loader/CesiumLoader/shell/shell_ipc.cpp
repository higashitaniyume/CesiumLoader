// shell_ipc.cpp - Debug Shell 本地 Named Pipe IPC 实现

#include "shell/shell_ipc.h"

#include "logging/logging.h"
#include "platform/loader.h"
#include "runtime/state.h"
#include "shell/command.h"
#include "shell/shell_internal.h"

#include <nlohmann/json.hpp>

#include <windows.h>

#include <atomic>
#include <string>
#include <vector>

namespace cesium::shell
{

namespace
{

constexpr DWORD kMaxRequestBytes = 16 * 1024;
constexpr DWORD kMaxResponseBytes = 512 * 1024;
constexpr DWORD kPipeBufferBytes = 64 * 1024;

std::atomic<bool> g_ipc_running{false};
std::atomic<bool> g_ipc_stop{false};

// 按 UTF-8 码点边界安全截断: 绝不把多字节中文/Emoji 字符拦腰截成非法 UTF-8。
std::string truncate_utf8_prefix(const std::string& text, size_t max_bytes)
{
    if (text.size() <= max_bytes) return text;
    size_t cut = max_bytes;
    // 回退所有处于截断点上的续字节 (10xxxxxx)
    while (cut > 0 && (static_cast<unsigned char>(text[cut]) & 0xC0u) == 0x80u)
    {
        --cut;
    }
    return text.substr(0, cut);
}

std::string build_pipe_response(bool ok, const std::string& command, const std::vector<std::string>& lines, const std::string& error = {})
{
    std::string profile;
    try
    {
        profile = cesium::runtime::config().profile;
    }
    catch (...) { profile.clear(); }

    std::string joined;
    for (size_t i = 0; i < lines.size(); ++i)
    {
        if (i > 0) joined += '\n';
        joined += lines[i];
    }

    nlohmann::json j;
    j["ok"] = ok;
    j["pid"] = static_cast<unsigned long>(GetCurrentProcessId());
    j["profile"] = profile;
    j["command"] = command;
    j["lines"] = lines;
    j["text"] = joined;
    if (!error.empty()) j["error"] = error;

    // 始终使用 error_handler_t::replace: 日志或托管输出偶发坏字节时用 U+FFFD 替换, 绝不抛 type_error。
    std::string out = j.dump(-1, ' ', false, nlohmann::json::error_handler_t::replace);
    if (out.size() > kMaxResponseBytes)
    {
        nlohmann::json truncated;
        truncated["ok"] = ok;
        truncated["pid"] = static_cast<unsigned long>(GetCurrentProcessId());
        truncated["profile"] = profile;
        truncated["command"] = command;
        truncated["lines"] = nlohmann::json::array({ "响应超过 512 KB 上限，已截断" });
        truncated["text"] = truncate_utf8_prefix(joined, kMaxResponseBytes / 2) + "\n...(truncated)";
        out = truncated.dump(-1, ' ', false, nlohmann::json::error_handler_t::replace);
    }
    return out;
}

void handle_pipe_client(HANDLE pipe)
{
    std::string raw;
    char buf[4096];
    for (;;)
    {
        DWORD read = 0;
        const BOOL ok = ReadFile(pipe, buf, sizeof(buf), &read, nullptr);
        if (read > 0)
        {
            const size_t avail = raw.size() < kMaxRequestBytes ? (kMaxRequestBytes - raw.size()) : 0;
            if (avail > 0) raw.append(buf, (std::min)(static_cast<size_t>(read), avail));
        }
        if (ok) break;
        const DWORD err = GetLastError();
        if (err == ERROR_MORE_DATA)
        {
            if (raw.size() >= kMaxRequestBytes) break;
            continue;
        }
        return;
    }

    std::string cmd = trim(raw);
    if (!cmd.empty() && cmd[0] == '{')
    {
        auto parsed = nlohmann::json::parse(cmd, nullptr, false);
        if (!parsed.is_discarded() && parsed.is_object() && parsed.contains("cmd") && parsed["cmd"].is_string())
        {
            cmd = trim(parsed["cmd"].get<std::string>());
        }
    }

    std::string resp;
    if (cmd.empty())
    {
        resp = build_pipe_response(false, "", {}, "空命令");
    }
    else
    {
        std::vector<std::string> lines;
        term::begin_capture(&lines);
        bool exec_ok = true;
        std::string err_msg;
        try
        {
            commands::handle_line(cmd);
        }
        catch (const std::exception& ex)
        {
            exec_ok = false;
            err_msg = ex.what();
        }
        catch (...)
        {
            exec_ok = false;
            err_msg = "未知异常";
        }
        term::end_capture();

        resp = build_pipe_response(exec_ok, cmd, lines, err_msg);
    }

    DWORD written = 0;
    WriteFile(pipe, resp.data(), static_cast<DWORD>(resp.size()), &written, nullptr);
    FlushFileBuffers(pipe);
}

DWORD WINAPI ipc_thread_proc(LPVOID)
{
    const std::wstring pipe_path = shell_ipc_pipe_name();
    SetEnvironmentVariableW(L"CESIUM_SHELL_PIPE", pipe_path.c_str());

    while (!g_ipc_stop.load())
    {
        HANDLE pipe = CreateNamedPipeW(
            pipe_path.c_str(),
            PIPE_ACCESS_DUPLEX,
            PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS,
            4,
            kPipeBufferBytes,
            kPipeBufferBytes,
            0,
            nullptr);

        if (pipe == INVALID_HANDLE_VALUE)
        {
            Sleep(500);
            continue;
        }

        const BOOL connected = ConnectNamedPipe(pipe, nullptr)
            ? TRUE
            : (GetLastError() == ERROR_PIPE_CONNECTED);

        if (connected && !g_ipc_stop.load())
        {
            try
            {
                handle_pipe_client(pipe);
            }
            catch (const std::exception& ex)
            {
                log_line(std::string("[shell] Named Pipe IPC handler exception: ") + ex.what());
            }
            catch (...)
            {
                log_line("[shell] Named Pipe IPC handler unknown exception");
            }
            DisconnectNamedPipe(pipe);
        }

        CloseHandle(pipe);
    }

    cesium::log::write("[lifecycle] Named Pipe IPC stopped");
    g_ipc_running.store(false);
    return 0;
}

} // namespace

std::wstring shell_ipc_pipe_name()
{
    return L"\\\\.\\pipe\\cesium-shell-" + std::to_wstring(GetCurrentProcessId());
}

bool shell_ipc_start()
{
    if (g_ipc_running.exchange(true)) return true;
    g_ipc_stop.store(false);

    HANDLE h = CreateThread(nullptr, 0, ipc_thread_proc, nullptr, 0, nullptr);
    if (h == nullptr)
    {
        g_ipc_running.store(false);
        return false;
    }
    CloseHandle(h);
    return true;
}

bool shell_ipc_running()
{
    return g_ipc_running.load();
}

void shell_ipc_request_stop()
{
    g_ipc_stop.store(true);
    // 唤醒阻塞中的 ConnectNamedPipe
    const std::wstring pipe_path = shell_ipc_pipe_name();
    HANDLE wake = CreateFileW(pipe_path.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    if (wake != INVALID_HANDLE_VALUE) CloseHandle(wake);
}

} // namespace cesium::shell
