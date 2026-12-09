// shutdown_guard.h - il2cpp_shutdown 退出超时守护(原生, 兜底托管阻塞线程)
//
// 为什么需要它:
//   Unity 退出流程在销毁窗口后会在主线程调用 GameAssembly.dll!il2cpp_shutdown()，
//   该函数内部会以 10ms 为周期无限轮询等待所有已 attach 的托管线程(包括 IsBackground=true)
//   退出，并向其用户态 APC 队列投递 NativeThreadAbortException。
//   如果某个第三方模组的托管线程同步阻塞在 WinSock recv/recvfrom 等原生 I/O 中且未经过
//   IL2CPP 可中断等待点(如 Thread.Sleep / WaitHandle)，又未及时关闭套接字，主线程就会永久
//   卡死在 il2cpp_shutdown() 内，窗口消失但进程残留，导致 Steam 一直显示“正在运行”。
//
// 策略:
//   1. SDK 侧在 Application.quitting 时先自动触发所有已加载模组的 OnUnload() 进行体面清理;
//   2. 本模块作为最后一道原生安全网: 挂钩 GameAssembly.dll!il2cpp_shutdown，一旦进入就启动
//      真实时钟(不受 speedhack 缩放)守护线程；若超时仍未返回，则落盘告警日志并
//      TerminateProcess(0) 干净结束进程(附加调试器时跳过强杀以免打断调试)。
#pragma once

#include <windows.h>

namespace cesium::shutdown_guard
{

// 挂钩 GameAssembly.dll 导出的 il2cpp_shutdown(幂等)。
// timeout_ms 默认 5000ms: 正常退出几十~几百 ms 即可完成，留足余量给引擎清理与磁盘刷盘。
// 安装失败只记日志，绝不阻塞游戏启动。
bool install(HMODULE game_assembly, DWORD timeout_ms = 5000);

} // namespace cesium::shutdown_guard
