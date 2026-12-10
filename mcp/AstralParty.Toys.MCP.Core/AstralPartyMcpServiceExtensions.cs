using System.Reflection;
using AstralParty.Toys.MCP.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP;

/// <summary>
/// 统一注册 AstralParty MCP Server 及全部 6 个领域工具类(共 48 个 aptmcp_* 工具)。
/// 供正式 stdio 宿主与离线协议测试共享同一份配置。
/// </summary>
public static class AstralPartyMcpServiceExtensions
{
    public static readonly Type[] ToolTypes =
    [
        typeof(BridgeReadTools),
        typeof(BattleAndCardTools),
        typeof(ShopAndChoiceTools),
        typeof(BoardEventTools),
        typeof(ControlTools),
        typeof(DevDiagnosticTools)
    ];

    public static IMcpServerBuilder AddAstralPartyMcpServer(
        this IServiceCollection services,
        AgentBridgeClient client,
        int defaultTimeoutMs = 5000,
        string serverVersion = BridgeToolService.ServerVersion)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(client);

        services.AddSingleton(client);
        services.AddSingleton(new BridgeToolService(client, defaultTimeoutMs));

        return services
            .AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = BridgeToolService.ServerName,
                    Version = serverVersion
                };
                options.ServerInstructions = BridgeToolService.ServerInstructions;
            })
            .WithTools<BridgeReadTools>()
            .WithTools<BattleAndCardTools>()
            .WithTools<ShopAndChoiceTools>()
            .WithTools<BoardEventTools>()
            .WithTools<ControlTools>()
            .WithTools<DevDiagnosticTools>();
    }

    /// <summary>
    /// 列出已注册工具的名称与标题（供 --print-config 诊断输出）。
    /// </summary>
    public static IReadOnlyList<(string Name, string Title)> GetToolSummaries()
    {
        var list = new List<(string Name, string Title)>();
        foreach (var type in ToolTypes)
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                var attr = method.GetCustomAttribute<McpServerToolAttribute>();
                if (attr == null) continue;
                list.Add((attr.Name ?? method.Name, attr.Title ?? string.Empty));
            }
        }
        return list;
    }
}
