using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AstralParty.Toys.MCP;

/// <summary>
/// MCP server 入口(stdio，基于官方 ModelContextProtocol C# SDK / dotnet new mcpserver 模板)。
///
/// 用法:
///   AstralParty.Toys.MCP.exe                     ← 自动定位桥接目录(CESIUM_AGENT_DIR → %LocalAppData%)
///   AstralParty.Toys.MCP.exe --agent-dir &lt;路径&gt;   ← 显式指定桥接目录
///   AstralParty.Toys.MCP.exe --timeout &lt;毫秒&gt;     ← 动作命令等回执的默认超时(默认 5000)
///   AstralParty.Toys.MCP.exe --print-config       ← 打印解析出来的目录与工具清单(排障用, 不跑协议)
///
/// 注意: 这是标准输入输出协议进程。所有日志均通过 ConsoleLogger 重定向到 stderr，
/// stdout 专用于 MCP JSON-RPC 消息流。
/// </summary>
internal static class Program
{
    private const string ServerVersion = BridgeToolService.ServerVersion;

    private static async Task<int> Main(string[] args)
    {
        string? agentDir = null;
        int timeoutMs = 5000;
        bool printConfig = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            switch (a)
            {
                case "--agent-dir":
                case "-d":
                    if (i + 1 < args.Length) agentDir = args[++i];
                    break;
                case "--timeout":
                case "-t":
                    if (i + 1 < args.Length) int.TryParse(args[++i], out timeoutMs);
                    break;
                case "--print-config":
                    printConfig = true;
                    break;
                case "--help":
                case "-h":
                    Console.Error.WriteLine(Usage);
                    return 0;
                default:
                    Console.Error.WriteLine("未知参数: " + a);
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        if (timeoutMs < 200) timeoutMs = 200;

        AgentBridgeClient client;
        try
        {
            client = string.IsNullOrEmpty(agentDir)
                ? AgentBridgeClient.CreateDefault()
                : new AgentBridgeClient(agentDir);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("初始化桥接目录失败: " + e.Message);
            return 1;
        }

        if (printConfig)
        {
            Console.WriteLine("桥接目录: " + client.Root);
            Console.WriteLine("命令超时: " + timeoutMs + "ms");
            var lv = client.ReadLiveness();
            Console.WriteLine(lv.HeartbeatExists
                ? "心跳: " + (lv.Alive ? "活着" : "已停止") + " (" + lv.AgeMs + "ms 前)"
                : "心跳: 没有 bridge.json(游戏没开 / mod 未加载)");
            var tools = AstralPartyMcpServiceExtensions.GetToolSummaries();
            Console.WriteLine("工具 (" + tools.Count + "):");
            foreach (var (name, title) in tools)
                Console.WriteLine("  " + name + "  — " + title);
            return 0;
        }

        Console.Error.WriteLine(BridgeToolService.ServerName + " " + ServerVersion + " 桥接目录: " + client.Root);

        try
        {
            var builder = Host.CreateApplicationBuilder();

            // 所有日志输出到 stderr，保证 stdout 仅传输干净的 MCP JSON-RPC 帧。
            builder.Logging.ClearProviders();
            builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
            builder.Logging.SetMinimumLevel(LogLevel.Warning);

            builder.Services.Configure<ConsoleLifetimeOptions>(o => o.SuppressStatusMessages = true);
            builder.Services
                .AddAstralPartyMcpServer(client, timeoutMs, ServerVersion)
                .WithStdioServerTransport();

            await builder.Build().RunAsync();
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("协议循环异常: " + e);
            return 1;
        }
    }

    private const string Usage =
        "AstralParty MCP server (stdio) —— 让 AI agent 接管《吉星派对》对局\n" +
        "\n" +
        "  --agent-dir <路径>   桥接目录(默认 CESIUM_AGENT_DIR 或 %LocalAppData%\\AstralParty_ModLoader\\agent)\n" +
        "  --timeout <毫秒>     动作命令等回执的默认超时(默认 5000)\n" +
        "  --print-config       打印解析结果与工具清单后退出\n" +
        "\n" +
        "在 MCP 客户端里的典型配置(Claude Desktop / VS Code / 任意 MCP host):\n" +
        "  {\"mcpServers\":{\"astral-party\":{\"command\":\"<本exe路径>\"}}}\n";
}
