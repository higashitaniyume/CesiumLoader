// shell_ipc.cpp - Debug Shell 本地 Named Pipe IPC 实现

#include "shell/shell_ipc.h"

#include "logging/logging.h"
#include "platform/loader.h"
#include "runtime/state.h"
#include "shell/command.h"
#include "shell/shell_internal.h"

#include <nlohmann/json.hpp>

#include <windows.h>

#include <algorithm>
#include <atomic>
#include <string>
#include <vector>

#pragma comment(lib, "advapi32.lib")

namespace cesium::shell
{

namespace
{

constexpr DWORD kMaxRequestBytes = 16 * 1024;
constexpr DWORD kMaxResponseBytes = 512 * 1024;
constexpr DWORD kPipeBufferBytes = 64 * 1024;
constexpr DWORD kClientIoTimeoutMs = 5000;

std::atomic<bool> g_ipc_running{false};
std::atomic<bool> g_ipc_stop{false};
HANDLE g_ipc_stop_event = nullptr;

// 构造仅允许当前登录用户读写的 Named Pipe 安全描述符，防止同机其他低权/跨会话用户连接。
struct CurrentUserSecurity
{
    SECURITY_ATTRIBUTES sa{};
    SECURITY_DESCRIPTOR sd{};
    std::vector<BYTE> acl_buf;
    bool valid = false;

    CurrentUserSecurity()
    {
        HANDLE token = nullptr;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return;

        DWORD needed = 0;
        GetTokenInformation(token, TokenUser, nullptr, 0, &needed);
        if (needed == 0) { CloseHandle(token); return; }

        std::vector<BYTE> user_buf(needed);
        const BOOL ok = GetTokenInformation(token, TokenUser, user_buf.data(), needed, &needed);
        CloseHandle(token);
        if (!ok) return;

        PSID user_sid = reinterpret_cast<TOKEN_USER*>(user_buf.data())->User.Sid;
        if (!user_sid || !IsValidSid(user_sid)) return;

        const DWORD acl_size = static_cast<DWORD>(sizeof(ACL) + sizeof(ACCESS_ALLOWED_ACE) - sizeof(DWORD) + GetLengthSid(user_sid));
        acl_buf.resize(acl_size, 0);
        PACL acl = reinterpret_cast<PACL>(acl_buf.data());
        if (!InitializeAcl(acl, acl_size, ACL_REVISION)) return;
        if (!AddAccessAllowedAce(acl, ACL_REVISION, GENERIC_READ | GENERIC_WRITE, user_sid)) return;
        if (!InitializeSecurityDescriptor(&sd, SECURITY_DESCRIPTOR_REVISION)) return;
        if (!SetSecurityDescriptorDacl(&sd, TRUE, acl, FALSE)) return;

        sa.nLength = sizeof(sa);
        sa.lpSecurityDescriptor = &sd;
        sa.bInheritHandle = FALSE;
        valid = true;
    }
};

// 等待重叠 I/O 完成或停止事件/超时，失败时取消 I/O 防止悬垂 OVERLAPPED。
bool wait_overlapped(HANDLE pipe, OVERLAPPED& ov, DWORD timeout_ms, DWORD& transferred)
{
    transferred = 0;
    HANDLE waits[2] = { ov.hEvent, g_ipc_stop_event };
    const DWORD count = (g_ipc_stop_event != nullptr) ? 2u : 1u;
    const DWORD w = WaitForMultipleObjects(count, waits, FALSE, timeout_ms);
    if (w == WAIT_OBJECT_0)
    {
        return GetOverlappedResult(pipe, &ov, &transferred, FALSE) != FALSE;
    }
    CancelIoEx(pipe, &ov);
    DWORD dummy = 0;
    GetOverlappedResult(pipe, &ov, &dummy, TRUE);
    return false;
}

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

void handle_pipe_client(HANDLE pipe, HANDLE io_event)
{
    std::string raw;
    bool oversized = false;
    char buf[4096];
    for (;;)
    {
        ResetEvent(io_event);
        OVERLAPPED ov{};
        ov.hEvent = io_event;

        DWORD read = 0;
        BOOL ok = ReadFile(pipe, buf, sizeof(buf), &read, &ov);
        DWORD err = ok ? ERROR_SUCCESS : GetLastError();
        if (!ok && err == ERROR_IO_PENDING)
        {
            if (!wait_overlapped(pipe, ov, kClientIoTimeoutMs, read))
            {
                return;
            }
            ok = TRUE;
            err = ERROR_SUCCESS;
        }
        else if (!ok && err == ERROR_MORE_DATA)
        {
            // synchronous partial message read
        }

        if (read > 0)
        {
            if (raw.size() + static_cast<size_t>(read) > kMaxRequestBytes)
            {
                oversized = true;
            }
            else
            {
                raw.append(buf, static_cast<size_t>(read));
            }
        }
        if (ok) break;
        if (err == ERROR_MORE_DATA)
        {
            if (oversized) break;
            continue;
        }
        return;
    }

    std::string resp;
    if (oversized)
    {
        resp = build_pipe_response(false, "", {}, "请求超过 16 KB 上限，已拒绝");
    }
    else
    {
        std::string cmd = trim(raw);
        if (!cmd.empty() && cmd[0] == '{')
        {
            auto parsed = nlohmann::json::parse(cmd, nullptr, false);
            if (!parsed.is_discarded() && parsed.is_object() && parsed.contains("cmd") && parsed["cmd"].is_string())
            {
                cmd = trim(parsed["cmd"].get<std::string>());
            }
        }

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
    }

    ResetEvent(io_event);
    OVERLAPPED wov{};
    wov.hEvent = io_event;
    DWORD written = 0;
    BOOL wok = WriteFile(pipe, resp.data(), static_cast<DWORD>(resp.size()), &written, &wov);
    if (!wok && GetLastError() == ERROR_IO_PENDING)
    {
        wait_overlapped(pipe, wov, kClientIoTimeoutMs, written);
    }
    FlushFileBuffers(pipe);
}

DWORD WINAPI ipc_thread_proc(LPVOID)
{
    const std::wstring pipe_path = shell_ipc_pipe_name();
    SetEnvironmentVariableW(L"CESIUM_SHELL_PIPE", pipe_path.c_str());

    CurrentUserSecurity sec;
    HANDLE io_event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    if (io_event == nullptr)
    {
        g_ipc_running.store(false);
        return 1;
    }

    while (!g_ipc_stop.load())
    {
        HANDLE pipe = CreateNamedPipeW(
            pipe_path.c_str(),
            PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | FILE_FLAG_FIRST_PIPE_INSTANCE,
            PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS,
            1,
            kPipeBufferBytes,
            kPipeBufferBytes,
            0,
            sec.valid ? &sec.sa : nullptr);

        if (pipe == INVALID_HANDLE_VALUE)
        {
            if (g_ipc_stop_event != nullptr)
                WaitForSingleObject(g_ipc_stop_event, 500);
            else
                Sleep(500);
            continue;
        }

        ResetEvent(io_event);
        OVERLAPPED cov{};
        cov.hEvent = io_event;
        BOOL connected = ConnectNamedPipe(pipe, &cov);
        if (!connected)
        {
            const DWORD err = GetLastError();
            if (err == ERROR_PIPE_CONNECTED)
            {
                connected = TRUE;
            }
            else if (err == ERROR_IO_PENDING)
            {
                DWORD dummy = 0;
                connected = wait_overlapped(pipe, cov, INFINITE, dummy) ? TRUE : FALSE;
            }
        }

        if (connected && !g_ipc_stop.load())
        {
            try
            {
                handle_pipe_client(pipe, io_event);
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

    CloseHandle(io_event);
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
    if (g_ipc_stop_event == nullptr)
        g_ipc_stop_event = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    else
        ResetEvent(g_ipc_stop_event);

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
    if (g_ipc_stop_event != nullptr)
        SetEvent(g_ipc_stop_event);
}

} // namespace cesium::shell
