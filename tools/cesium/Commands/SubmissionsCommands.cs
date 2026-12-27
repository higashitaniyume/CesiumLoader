#nullable enable
using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using Apcsm.Services.Forge;
using Microsoft.Extensions.Logging;

namespace Apcsm.Commands;

/// <summary>
/// Implements <c>apcsm submissions list|view|withdraw</c> for tracking and managing both
/// mod and resource submissions on Forge Hiynet.
/// </summary>
internal static class SubmissionsCommands
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Command Create()
    {
        var cmd = new Command("submissions", "查看、追踪或撤回你在 Forge 市场的模组与资源投稿");
        cmd.Add(CreateList());
        cmd.Add(CreateView());
        cmd.Add(CreateWithdraw());
        return cmd;
    }

    private static Command CreateList()
    {
        var cmd = new Command("list", "列出我的投稿记录及审核状态");
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "类型过滤: all / mod / resource（默认 all）", DefaultValueFactory = _ => "all" };
        var statusOpt = new Option<string?>("--status") { Description = "状态过滤: draft / pending / changes_requested / approved / rejected / withdrawn" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细诊断日志" };

        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(statusOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            return await ExecuteListAsync(
                store,
                pr.GetValue(hostOpt),
                (pr.GetValue(kindOpt) ?? "all").Trim().ToLowerInvariant(),
                pr.GetValue(statusOpt),
                pr.GetValue(jsonOpt),
                lf,
                handlerOverride: null,
                ct);
        });
        return cmd;
    }

    internal static async Task<int> ExecuteListAsync(
        ForgeCredentialStore store,
        string? host,
        string kind,
        string? statusFilter,
        bool json,
        ILoggerFactory lf,
        HttpMessageHandler? handlerOverride = null,
        CancellationToken ct = default)
    {
        var cred = store.Resolve(host);
        if (cred is null)
        {
            Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。");
            return 1;
        }

        using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>(), handlerOverride);
        try
        {
            var mods = kind is "all" or "mod"
                ? (await api.ListMyModSubmissionsAsync(ct)).Items
                : [];
            var resources = kind is "all" or "resource"
                ? (await api.ListMyResourceSubmissionsAsync(ct)).Items
                : [];

            if (!string.IsNullOrWhiteSpace(statusFilter))
            {
                var wanted = statusFilter.Trim();
                mods = mods.Where(x => x.Status.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
                resources = resources.Where(x => x.Status.Equals(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { host = cred.Host, mods, resources }, PrettyJson));
                return 0;
            }

            if (mods.Count == 0 && resources.Count == 0)
            {
                Console.WriteLine("暂无符合条件的投稿记录。");
                return 0;
            }

            if (mods.Count > 0)
            {
                Console.WriteLine($"功能模组投稿 ({mods.Count}):");
                foreach (var m in mods)
                {
                    Console.WriteLine($"  [{m.Status,-17}] {m.Id}  {m.ModId} v{m.Version}  ({m.UpdatedAt.ToLocalTime():yyyy-MM-dd HH:mm})");
                    if (!string.IsNullOrWhiteSpace(m.ReviewNote))
                        Console.WriteLine($"      审核意见：{m.ReviewNote}");
                }
            }

            if (resources.Count > 0)
            {
                if (mods.Count > 0) Console.WriteLine();
                Console.WriteLine($"资源包投稿 ({resources.Count}):");
                foreach (var r in resources)
                {
                    Console.WriteLine($"  [{r.Status,-17}] {r.Id}  {r.ResourceId} ({r.ResourceType}) v{r.Version}  [校验:{r.InspectStatus}]");
                    if (!string.IsNullOrWhiteSpace(r.ReviewNote))
                        Console.WriteLine($"      审核意见：{r.ReviewNote}");
                }
            }
            return 0;
        }
        catch (ForgeApiException ex)
        {
            Console.Error.WriteLine($"查询投稿失败（HTTP {ex.StatusCode}）：{ex.Message}");
            return 1;
        }
    }

    private static Command CreateView()
    {
        var cmd = new Command("view", "查看单条投稿详情与审核反馈");
        var idArg = new Argument<string>("id") { Description = "投稿 ID" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细日志" };

        cmd.Add(idArg);
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var id = pr.GetValue(idArg) ?? "";
            var kind = (pr.GetValue(kindOpt) ?? "auto").Trim().ToLowerInvariant();
            var json = pr.GetValue(jsonOpt);
            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var cred = store.Resolve(pr.GetValue(hostOpt));
            if (cred is null)
            {
                Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。");
                return 1;
            }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                if (kind == "mod" || (kind == "auto" && !id.StartsWith("rs_", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        var mod = await api.GetModSubmissionAsync(id, ct);
                        if (json)
                        {
                            Console.WriteLine(JsonSerializer.Serialize(mod, PrettyJson));
                        }
                        else
                        {
                            Console.WriteLine($"模组投稿 {mod.Id}");
                            Console.WriteLine($"  模组：{mod.ModId} ({mod.ModName}) v{mod.Version}");
                            Console.WriteLine($"  状态：{mod.Status} | 机器通过：{mod.MachinePassed} | 需人工复核：{mod.RequiresManual}");
                            if (mod.RiskFlags.Count > 0)
                                Console.WriteLine($"  风险项：{string.Join(", ", mod.RiskFlags)}");
                            if (!string.IsNullOrWhiteSpace(mod.ReviewNote))
                                Console.WriteLine($"  审核意见：{mod.ReviewNote}");
                            Console.WriteLine($"  追踪链接：{cred.Host}/submissions/{mod.Id}");
                        }
                        return 0;
                    }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404 && kind == "auto")
                    {
                        // fall through to resource submission
                    }
                }

                var res = await api.GetResourceSubmissionAsync(id, ct);
                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(res, PrettyJson));
                }
                else
                {
                    Console.WriteLine($"资源投稿 {res.Id}");
                    Console.WriteLine($"  资源：{res.ResourceId} ({res.ResourceName}, {res.ResourceType}) v{res.Version}");
                    Console.WriteLine($"  状态：{res.Status} | 校验：{res.InspectStatus} ({res.InspectStage})");
                    if (!string.IsNullOrWhiteSpace(res.InspectError))
                        Console.WriteLine($"  校验错误：{res.InspectError}");
                    if (res.RiskFlags.Count > 0)
                        Console.WriteLine($"  风险项：{string.Join(", ", res.RiskFlags)}");
                    if (!string.IsNullOrWhiteSpace(res.ReviewNote))
                        Console.WriteLine($"  审核意见：{res.ReviewNote}");
                    Console.WriteLine($"  追踪链接：{cred.Host}/console/submissions/{res.Id}");
                }
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"查询投稿详情失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }

    private static Command CreateWithdraw()
    {
        var cmd = new Command("withdraw", "撤回尚未过审的投稿或删除草稿");
        var idArg = new Argument<string>("id") { Description = "投稿 ID" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细日志" };

        cmd.Add(idArg);
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var id = pr.GetValue(idArg) ?? "";
            var kind = (pr.GetValue(kindOpt) ?? "auto").Trim().ToLowerInvariant();
            var json = pr.GetValue(jsonOpt);
            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var cred = store.Resolve(pr.GetValue(hostOpt));
            if (cred is null)
            {
                Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。");
                return 1;
            }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                string resolvedKind = kind;
                if (kind == "mod" || (kind == "auto" && !id.StartsWith("rs_", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        await api.WithdrawModSubmissionAsync(id, ct);
                        resolvedKind = "mod";
                    }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404 && kind == "auto")
                    {
                        await api.WithdrawResourceSubmissionAsync(id, ct);
                        resolvedKind = "resource";
                    }
                }
                else
                {
                    await api.WithdrawResourceSubmissionAsync(id, ct);
                    resolvedKind = "resource";
                }

                if (json)
                    Console.WriteLine(JsonSerializer.Serialize(new { ok = true, id, kind = resolvedKind }, PrettyJson));
                else
                    Console.WriteLine($"✓ 已撤回投稿 {id} ({resolvedKind})");
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"撤回失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }
}
