using System.ComponentModel;
using System.IO.Pipes;
using System.Text;
using AstralParty.Toys.MCP.Shared;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AstralParty.Toys.MCP.Tools;

/// <summary>
/// 开发态只读诊断工具（5 个）：模组快照、运行时诊断、FairyGUI 树、会话日志与 Debug Shell 管道。
/// </summary>
[McpServerToolType]
public sealed class DevDiagnosticTools
{
    private static readonly HashSet<string> AllowedDevShellCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "status", "mods", "hooks", "env", "paths", "proc", "ls", "get", "set", "reload", "log", "help", "update"
    };

    private readonly BridgeToolService _service;

    public DevDiagnosticTools(BridgeToolService service)
    {
        _service = service;
    }

    [McpServerTool(Name = "aptmcp_dev_mods", Title = "已加载模组快照", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("从游戏内 ModRegistry 获取当前已注册模组的 ID、版本、生命周期状态、目录、配置键数量与最近错误（只读，enableActions=false 时也可用）。")]
    public Task<CallToolResult> DevMods(CancellationToken cancellationToken = default)
    {
        return _service.SendReadOnlyAsync(AgentBridgeLayout.Tool.DevMods, null, cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_dev_diagnostics", Title = "运行时完整诊断快照", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("在游戏主线程采集 SdkDiagnostics.DumpJson()（SDK/Unity 版本、IL2CPP/HybridCLR 状态、活动场景根对象、相机与 UiService 状态；只读，enableActions=false 时也可用）。")]
    public Task<CallToolResult> DevDiagnostics(CancellationToken cancellationToken = default)
    {
        return _service.SendReadOnlyAsync(AgentBridgeLayout.Tool.DevDiagnostics, null, cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_dev_inspect_ui", Title = "检视当前 FairyGUI 界面树", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("在游戏主线程枚举当前 FairyGUI GRoot 打开的窗口/组件树（名称、路径、类型、资源包条目、坐标尺寸、文本预览与当前鼠标悬停节点；只读，enableActions=false 时也可用）。")]
    public Task<CallToolResult> DevInspectUi(
        [Description("最大递归深度(1..12, 默认 4)")] int? maxDepth = null,
        [Description("最大返回节点数(1..1000, 默认 200)")] int? maxNodes = null,
        [Description("可选: 按名称/类型/资源 URL 子串过滤")] string? filter = null,
        CancellationToken cancellationToken = default)
    {
        var dict = new Dictionary<string, object>();
        if (maxDepth.HasValue) dict["maxDepth"] = maxDepth.Value;
        if (maxNodes.HasValue) dict["maxNodes"] = maxNodes.Value;
        if (!string.IsNullOrWhiteSpace(filter)) dict["filter"] = filter;
        return _service.SendReadOnlyAsync(AgentBridgeLayout.Tool.DevInspectUi, dict, cancellationToken);
    }

    [McpServerTool(Name = "aptmcp_dev_logs", Title = "读取加载器最新会话日志", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("进程外直接读取 AstralParty_ModLoader\\logs\\ 下最近一次启动会话的引导、行为与错误日志尾部（不依赖游戏进入对局或心跳存活）。")]
    public CallToolResult DevLogs(
        [Description("可选: 游戏目录或 logs 所在加载器目录(默认读 CESIUM_GAME_DIR 或自动探测 Steam 安装)")] string? gameDir = null,
        [Description("可选: 按模组名/标签过滤日志行")] string? mod = null,
        [Description("仅返回错误日志与 [ERR]/[WRN] 行")] bool? errorsOnly = null,
        [Description("每个日志文件最多返回行数(默认 60, 上限 500)")] int? limit = null)
    {
        bool onlyErr = errorsOnly ?? false;
        int maxLines = limit ?? 60;
        if (maxLines < 1) maxLines = 1;
        if (maxLines > 500) maxLines = 500;

        string? logsDir = ResolveLogsDir(gameDir);
        if (string.IsNullOrEmpty(logsDir) || !Directory.Exists(logsDir))
            return BridgeToolService.Error("找不到加载器日志目录（请传入 gameDir 或设置环境变量 CESIUM_GAME_DIR）");

        string[] prefixes = onlyErr
            ? ["mod-errors-", "cesium-loader-", "activity-mod-"]
            : ["cesium-loader-", "bootstrap-", "activity-mod-", "mod-errors-"];

        var sb = new StringBuilder();
        sb.AppendLine("日志目录: " + logsDir);
        int matchedFiles = 0;

        foreach (string prefix in prefixes)
        {
            string? newest = null;
            DateTime newestTime = DateTime.MinValue;
            foreach (string f in Directory.GetFiles(logsDir, prefix + "*.log"))
            {
                DateTime t = File.GetLastWriteTimeUtc(f);
                if (t > newestTime) { newestTime = t; newest = f; }
            }
            if (newest == null) continue;
            matchedFiles++;

            var lines = ReadLogTail(newest, maxLines, onlyErr && prefix != "mod-errors-", mod);
            sb.AppendLine();
            sb.AppendLine("=== " + Path.GetFileName(newest) + " (" + lines.Count + " 行) ===");
            for (int i = 0; i < lines.Count; i++) sb.AppendLine(lines[i]);
        }

        if (matchedFiles == 0) sb.AppendLine("(目录中没有日志文件)");
        return BridgeToolService.Ok(sb.ToString().TrimEnd());
    }

    [McpServerTool(Name = "aptmcp_dev_shell", Title = "向原生 Debug Shell 发送只读/配置命令", ReadOnly = true, Destructive = false, Idempotent = false, OpenWorld = true)]
    [Description("通过本机 Named Pipe (\\\\.\\pipe\\cesium-shell-<pid>) 向运行中的原生 CesiumLoader 发送命令(仅允许安全命令: status/mods/hooks/env/paths/proc/ls/get/set/reload/log/help/update；禁止 exit/dump)。")]
    public async Task<CallToolResult> DevShell(
        [Description("要执行的 Debug Shell 命令(如 'status'、'mods --all'、'get loader.logLevel'，必填)")] string? command = null,
        [Description("可选: 多开时指定目标游戏进程 PID")] int? pid = null,
        CancellationToken cancellationToken = default)
    {
        string cmd = (command ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(cmd))
            return BridgeToolService.Error("缺少 command 参数");

        int space = cmd.IndexOfAny([' ', '\t']);
        string verb = (space > 0 ? cmd[..space] : cmd).Trim();
        if (!AllowedDevShellCommands.Contains(verb))
        {
            return BridgeToolService.Error("命令 '" + verb + "' 不在 MCP 安全白名单内（允许: status/mods/hooks/env/paths/proc/ls/get/set/reload/log/help/update；禁止 exit/dump/clear/detach）");
        }
        if (string.Equals(verb, "update", StringComparison.OrdinalIgnoreCase) &&
            cmd.Contains("open", StringComparison.OrdinalIgnoreCase))
        {
            return BridgeToolService.Error("MCP 不允许执行 'update open'（会拉起外部浏览器）");
        }

        string? pipeName = null;
        if (pid.HasValue)
        {
            if (pid.Value <= 0) return BridgeToolService.Error("pid 必须为正整数");
            pipeName = "cesium-shell-" + pid.Value;
        }
        else
        {
            try
            {
                foreach (string full in Directory.GetFiles(@"\\.\pipe\", "cesium-shell-*"))
                {
                    string name = Path.GetFileName(full);
                    if (!string.IsNullOrEmpty(name)) { pipeName = name; break; }
                }
            }
            catch { }
        }

        if (string.IsNullOrEmpty(pipeName))
            return BridgeToolService.Error("未发现运行中的 CesiumLoader Debug Shell 管道（确认游戏已启动且 debugShell=true）");

        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(Math.Min(_service.DefaultTimeoutMs, 4000), cancellationToken).ConfigureAwait(false);
            if (OperatingSystem.IsWindows())
            {
                try { client.ReadMode = PipeTransmissionMode.Message; } catch { }
            }

            byte[] req = Encoding.UTF8.GetBytes(cmd);
            await client.WriteAsync(req, cancellationToken).ConfigureAwait(false);
            await client.FlushAsync(cancellationToken).ConfigureAwait(false);

            using var ms = new MemoryStream();
            byte[] buf = new byte[4096];
            do
            {
                int n = await client.ReadAsync(buf, cancellationToken).ConfigureAwait(false);
                if (n <= 0) break;
                ms.Write(buf, 0, n);
            }
            while (!client.IsMessageComplete);

            string raw = Encoding.UTF8.GetString(ms.ToArray());
            return BridgeToolService.Ok(raw);
        }
        catch (Exception ex)
        {
            return BridgeToolService.Error("连接 Debug Shell 管道 " + pipeName + " 失败: " + ex.Message);
        }
    }

    private static string? ResolveLogsDir(string? gameDir)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(gameDir)) candidates.Add(gameDir.Trim());
        string? envGame = Environment.GetEnvironmentVariable("CESIUM_GAME_DIR");
        if (!string.IsNullOrWhiteSpace(envGame)) candidates.Add(envGame.Trim());
        candidates.Add(@"C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXn6CN");
        candidates.Add(@"C:\Program Files (x86)\Steam\steamapps\common\Astral Party\8vJXnINT");

        foreach (string cand in candidates)
        {
            if (!Directory.Exists(cand)) continue;
            if (string.Equals(Path.GetFileName(cand.TrimEnd('\\', '/')), "logs", StringComparison.OrdinalIgnoreCase))
                return cand;
            string directLogs = Path.Combine(cand, "logs");
            if (Directory.Exists(directLogs)) return directLogs;
            string loaderLogs = Path.Combine(cand, "AstralParty_ModLoader", "logs");
            if (Directory.Exists(loaderLogs)) return loaderLogs;
        }
        return null;
    }

    private static List<string> ReadLogTail(string path, int limit, bool onlyErrWarn, string? modFilter)
    {
        var lines = new List<string>();
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            while (!sr.EndOfStream)
            {
                string? line = sr.ReadLine();
                if (line == null) break;
                if (onlyErrWarn && !line.Contains("[ERR]", StringComparison.OrdinalIgnoreCase)
                                && !line.Contains("[WRN]", StringComparison.OrdinalIgnoreCase)
                                && !line.Contains("error", StringComparison.OrdinalIgnoreCase)
                                && !line.Contains("failed", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrWhiteSpace(modFilter)
                    && !line.Contains(modFilter, StringComparison.OrdinalIgnoreCase))
                    continue;
                lines.Add(line);
            }
        }
        catch { }

        if (lines.Count <= limit) return lines;
        return lines.GetRange(lines.Count - limit, limit);
    }
}
