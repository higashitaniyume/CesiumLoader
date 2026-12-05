// shell_ipc.h - CesiumLoader Debug Shell 本地 Named Pipe IPC 服务
//
// 管道名: \\.\pipe\cesium-shell-<pid> (仅限本机当前用户访问, 拒绝远程客户端)
// 作用: 允许 apcsm shell / MCP Server / 自动化脚本非交互式查询状态、读写配置与取证，
//       即使 consoleEnabled=false（不弹黑框控制台）也能正常工作。

#pragma once

#include <string>

namespace cesium::shell
{

// 启动本地 Named Pipe IPC 监听线程(幂等)。
bool shell_ipc_start();

// IPC 监听线程是否正在运行。
bool shell_ipc_running();

// 请求停止 IPC 监听线程。
void shell_ipc_request_stop();

// 返回当前进程的管道完整路径(\\.\pipe\cesium-shell-<pid>)。
std::wstring shell_ipc_pipe_name();

} // namespace cesium::shell
