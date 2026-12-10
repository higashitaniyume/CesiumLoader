using System.ComponentModel;
using System.Text;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 变速与安全开关控制工具（4 个）：倍速、总开关、急停与解除急停。
/// </summary>
[McpServerToolType]
public sealed class ControlTools
{
    private readonly BridgeToolService _service;

    public ControlTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_speed", Title = "设置游戏倍速", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = true)]
    [Description("通过加载器的变速通道调整游戏时间流速(加速等待动画/演出)。下限 1.0, 上限 100。别调太高(会影响网络超时与演出)。")]
    public Task<CallToolResult> Speed(
        [Description("倍率, 1.0 - 100（必填）")] double? speed = null,
        CancellationToken cancellationToken = default)
    {
        if (!speed.HasValue)
            return Task.FromResult(BridgeToolService.Error("缺少 speed(倍率 1.0-100)"));

        var dict = new Dictionary<string, object> { { "speed", speed.Value } };
        return _service.SendActionAsync(AgentBridgeLayout.Tool.Speed, dict, timeoutMs: 8000, cancellationToken: cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_control", Title = "设置开关(只读/演练/急停)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("改桥接开关: enableActions=false 变只读(任何动作都拒绝)、dryRun=true 只演练不发送、pause=true 急停。写入 agent\\control.json, 游戏侧 ~500ms 内生效。")]
    public CallToolResult Control(
        [Description("true=允许动作, false=只读模式")] bool? enableActions = null,
        [Description("true=只演练记录不真实发包")] bool? dryRun = null,
        [Description("true=急停, false=取消急停")] bool? pause = null,
        [Description("修改开关的原因说明")] string? reason = null)
    {
        string note = reason ?? "agent 请求";
        string json = _service.Client.WriteControl(enableActions, pause, dryRun, note, "mcp");
        var sb = new StringBuilder();
        sb.AppendLine("已写入 control.json(游戏侧 ~500ms 内生效):");
        sb.AppendLine(json);
        if (pause == true) sb.AppendLine("⚠ 急停已开: 所有动作命令都会被拒绝, 只读工具仍可用(用 aptmcp_resume 恢复)。");
        if (enableActions == false) sb.AppendLine("⚠ 只读模式: 桥接不会再发送任何 C2S。");
        return BridgeToolService.Ok(sb.ToString().TrimEnd());
    }

    [McpServerTool(Name = "aptmcp_emergency_stop", Title = "急停", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("立刻停手: 写 PauseActions=true, 之后所有动作命令都会被拒绝(只读工具仍可用)。")]
    public CallToolResult EmergencyStop(
        [Description("急停原因说明")] string? reason = null)
    {
        string note = reason ?? "agent 主动急停";
        _service.Client.WriteControl(null, true, null, note, "mcp");
        return BridgeToolService.Ok("✅ 已急停(PauseActions=true, 原因: " + note + ")。所有动作命令立刻停止执行; 用 aptmcp_resume 恢复。");
    }

    [McpServerTool(Name = "aptmcp_resume", Title = "解除急停", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("解除急停(PauseActions=false), 恢复执行动作命令。")]
    public CallToolResult Resume()
    {
        _service.Client.WriteControl(null, false, null, "agent 解除急停", "mcp");
        return BridgeToolService.Ok("✅ 已解除急停(PauseActions=false), 动作命令恢复执行。");
    }
}
