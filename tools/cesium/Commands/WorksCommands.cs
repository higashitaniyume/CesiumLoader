#nullable enable
using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using Apcsm.Services.Forge;
using Microsoft.Extensions.Logging;

namespace Apcsm.Commands;

/// <summary>
/// Implements <c>apcsm works list|info|edit|yank|cover|sync-docs</c> for managing
/// published mods and resources owned by the authenticated Forge author.
/// </summary>
internal static class WorksCommands
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Command Create()
    {
        var cmd = new Command("works", "管理你名下已上架的模组与资源包（文案、更新说明、下架、封面、文档同步）");
        cmd.Add(CreateList());
        cmd.Add(CreateInfo());
        cmd.Add(CreateEdit());
        cmd.Add(CreateYank());
        cmd.Add(CreateCover());
        cmd.Add(CreateSyncDocs());
        return cmd;
    }

    private static Command CreateList()
    {
        var cmd = new Command("list", "列出名下所有功能模组与资源包");
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "all / mod / resource（默认 all）", DefaultValueFactory = _ => "all" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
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
            var mods = kind is "all" or "mod" ? (await api.ListAuthorModsAsync(ct)).Items : [];
            var resources = kind is "all" or "resource" ? (await api.ListAuthorResourcesAsync(ct)).Items : [];

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { host = cred.Host, mods, resources }, PrettyJson));
                return 0;
            }

            if (mods.Count == 0 && resources.Count == 0)
            {
                Console.WriteLine("当前账号名下暂无作品。");
                return 0;
            }

            if (mods.Count > 0)
            {
                Console.WriteLine($"功能模组 ({mods.Count}):");
                foreach (var m in mods)
                {
                    var state = m.Published ? "公开" : "隐藏";
                    Console.WriteLine($"  {m.Id,-24} v{m.LatestVersion,-10} [{state}]  下载:{m.Downloads} (7d:{m.Downloads7Days})  留言:{m.CommentCount}  {m.Name}");
                }
            }

            if (resources.Count > 0)
            {
                if (mods.Count > 0) Console.WriteLine();
                Console.WriteLine($"资源包 ({resources.Count}):");
                foreach (var r in resources)
                {
                    var state = r.Published ? "公开" : "隐藏";
                    Console.WriteLine($"  {r.Id,-24} v{r.LatestVersion,-10} [{state}/{r.Type}]  下载:{r.Downloads} (7d:{r.Downloads7Days})  {r.Name}");
                }
            }
            return 0;
        }
        catch (ForgeApiException ex)
        {
            Console.Error.WriteLine($"获取作品列表失败（HTTP {ex.StatusCode}）：{ex.Message}");
            return 1;
        }
    }

    private static Command CreateInfo()
    {
        var cmd = new Command("info", "查看单个作品的可编辑详情与全版本列表");
        var idArg = new Argument<string>("id") { Description = "模组 ID 或资源 ID" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };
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
            if (cred is null) { Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。"); return 1; }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                if (kind is "auto" or "mod")
                {
                    try
                    {
                        var mod = await api.GetAuthorModAsync(id, ct);
                        if (json) Console.WriteLine(JsonSerializer.Serialize(mod, PrettyJson));
                        else
                        {
                            Console.WriteLine($"模组：{mod.Id} ({mod.Name}) | 公开：{mod.Published} | 总下载：{mod.Downloads}");
                            Console.WriteLine($"简介：{mod.Summary}");
                            Console.WriteLine($"标签：{string.Join(", ", mod.Tags)} | 许可证：{mod.License}");
                            Console.WriteLine("版本：");
                            foreach (var v in mod.Versions)
                                Console.WriteLine($"  v{v.Version,-10} {(v.Yanked ? "[已下架]" : "[在架]  ")} 下载:{v.Downloads,-6} SDK:{v.SdkVersion}");
                        }
                        return 0;
                    }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404 && kind == "auto") { }
                }

                var res = await api.GetAuthorResourceAsync(id, ct);
                if (json) Console.WriteLine(JsonSerializer.Serialize(res, PrettyJson));
                else
                {
                    Console.WriteLine($"资源：{res.Id} ({res.Name}, {res.TypeName}) | 公开：{res.Published} | 总下载：{res.Downloads}");
                    Console.WriteLine($"简介：{res.Summary}");
                    Console.WriteLine($"标签：{string.Join(", ", res.Tags)} | 许可证：{res.License} | 分级：{res.ContentRating}");
                    Console.WriteLine("版本：");
                    foreach (var v in res.Versions)
                        Console.WriteLine($"  v{v.Version,-10} {(v.Yanked ? "[已下架]" : "[在架]  ")} 下载:{v.Downloads,-6} 游戏版本:{v.GameVersion}");
                }
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"查询详情失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }

    private static Command CreateEdit()
    {
        var cmd = new Command("edit", "修改已上架作品的元数据，或配合 --version 修改指定版本的更新说明");
        var idArg = new Argument<string>("id") { Description = "模组 ID 或资源 ID" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var nameOpt = new Option<string?>("--name") { Description = "显示名称" };
        var summaryOpt = new Option<string?>("--summary") { Description = "一句话简介" };
        var descOpt = new Option<string?>("--description") { Description = "详细描述" };
        var tagsOpt = new Option<string?>("--tags") { Description = "标签（逗号分隔）" };
        var licenseOpt = new Option<string?>("--license") { Description = "许可证 SPDX" };
        var repoOpt = new Option<string?>("--repo-url") { Description = "开源仓库地址" };
        var readmeFileOpt = new Option<string?>("--readme-file") { Description = "从本地 Markdown 文件更新 README" };
        var publishedOpt = new Option<bool?>("--published") { Description = "设置公开上架状态 (true/false)" };
        var versionOpt = new Option<string?>("--version") { Description = "要更新 changelog 的版本号" };
        var changelogOpt = new Option<string?>("--changelog") { Description = "更新说明内容（配合 --version）" };
        var changelogFileOpt = new Option<string?>("--changelog-file") { Description = "从 Markdown 文件读取更新说明（配合 --version）" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };

        cmd.Add(idArg);
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(nameOpt);
        cmd.Add(summaryOpt);
        cmd.Add(descOpt);
        cmd.Add(tagsOpt);
        cmd.Add(licenseOpt);
        cmd.Add(repoOpt);
        cmd.Add(readmeFileOpt);
        cmd.Add(publishedOpt);
        cmd.Add(versionOpt);
        cmd.Add(changelogOpt);
        cmd.Add(changelogFileOpt);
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
            if (cred is null) { Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。"); return 1; }

            string? readme = null;
            var readmePath = pr.GetValue(readmeFileOpt);
            if (!string.IsNullOrWhiteSpace(readmePath))
                readme = await File.ReadAllTextAsync(readmePath, ct);

            string? changelog = pr.GetValue(changelogOpt);
            var changelogPath = pr.GetValue(changelogFileOpt);
            if (!string.IsNullOrWhiteSpace(changelogPath))
                changelog = await File.ReadAllTextAsync(changelogPath, ct);

            var version = pr.GetValue(versionOpt);
            var tagsRaw = pr.GetValue(tagsOpt);
            List<string>? tags = tagsRaw is null
                ? null
                : tagsRaw.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

            var metaPayload = new Dictionary<string, object?>();
            if (pr.GetValue(nameOpt) is { } vName) metaPayload["name"] = vName;
            if (pr.GetValue(summaryOpt) is { } vSum) metaPayload["summary"] = vSum;
            if (pr.GetValue(descOpt) is { } vDesc) metaPayload["description"] = vDesc;
            if (tags is not null) metaPayload["tags"] = tags;
            if (pr.GetValue(licenseOpt) is { } vLic) metaPayload["license"] = vLic;
            if (pr.GetValue(repoOpt) is { } vRepo) metaPayload["repositoryUrl"] = vRepo;
            if (readme is not null) metaPayload["readme"] = readme;
            if (pr.GetValue(publishedOpt) is { } vPub) metaPayload["published"] = vPub;

            if (metaPayload.Count == 0 && (string.IsNullOrWhiteSpace(version) || changelog is null))
            {
                Console.Error.WriteLine("错误：请至少指定一项要修改的字段（如 --summary / --published / --version + --changelog）。");
                return 2;
            }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                bool isResource = kind == "resource";
                if (kind == "auto")
                {
                    try { await api.GetAuthorModAsync(id, ct); isResource = false; }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404) { isResource = true; }
                }

                object? result = null;
                if (metaPayload.Count > 0)
                {
                    result = isResource
                        ? await api.UpdateAuthorResourceAsync(id, metaPayload, ct)
                        : await api.UpdateAuthorModAsync(id, metaPayload, ct);
                }

                if (!string.IsNullOrWhiteSpace(version) && changelog is not null)
                {
                    var verPayload = new { changelog };
                    result = isResource
                        ? await api.UpdateAuthorResourceVersionAsync(id, version, verPayload, ct)
                        : await api.UpdateAuthorModVersionAsync(id, version, verPayload, ct);
                }

                if (json) Console.WriteLine(JsonSerializer.Serialize(result, PrettyJson));
                else Console.WriteLine($"✓ 已更新 {(isResource ? "资源包" : "模组")} {id}");
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"更新失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }

    private static Command CreateYank()
    {
        var cmd = new Command("yank", "下架或恢复（--undo）指定已发布版本");
        var idArg = new Argument<string>("id") { Description = "模组 ID 或资源 ID" };
        var verArg = new Argument<string>("version") { Description = "版本号" };
        var undoOpt = new Option<bool>("--undo") { Description = "恢复该版本（取消下架）" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };

        cmd.Add(idArg);
        cmd.Add(verArg);
        cmd.Add(undoOpt);
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var id = pr.GetValue(idArg) ?? "";
            var version = pr.GetValue(verArg) ?? "";
            var yanked = !pr.GetValue(undoOpt);
            var kind = (pr.GetValue(kindOpt) ?? "auto").Trim().ToLowerInvariant();
            var json = pr.GetValue(jsonOpt);
            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var cred = store.Resolve(pr.GetValue(hostOpt));
            if (cred is null) { Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。"); return 1; }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                bool isResource = kind == "resource";
                if (kind == "auto")
                {
                    try { await api.GetAuthorModAsync(id, ct); isResource = false; }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404) { isResource = true; }
                }

                object result = isResource
                    ? await api.UpdateAuthorResourceVersionAsync(id, version, new { yanked }, ct)
                    : await api.UpdateAuthorModVersionAsync(id, version, new { yanked }, ct);

                if (json) Console.WriteLine(JsonSerializer.Serialize(result, PrettyJson));
                else Console.WriteLine($"✓ 已{(yanked ? "下架" : "恢复")} {id} v{version}");
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"操作失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }

    private static Command CreateCover()
    {
        var cmd = new Command("cover", "上传并更换模组封面（资源包则追加预览图并设为封面）");
        var idArg = new Argument<string>("id") { Description = "模组 ID 或资源 ID" };
        var fileArg = new Argument<string>("image") { Description = "图片路径 (PNG / JPEG / WebP, <= 8 MB)" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var kindOpt = new Option<string>("--kind") { Description = "auto / mod / resource（默认 auto）", DefaultValueFactory = _ => "auto" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };

        cmd.Add(idArg);
        cmd.Add(fileArg);
        cmd.Add(hostOpt);
        cmd.Add(kindOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var id = pr.GetValue(idArg) ?? "";
            var img = pr.GetValue(fileArg) ?? "";
            if (!File.Exists(img)) { Console.Error.WriteLine($"找不到图片文件：{img}"); return 2; }
            var kind = (pr.GetValue(kindOpt) ?? "auto").Trim().ToLowerInvariant();
            var json = pr.GetValue(jsonOpt);

            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var cred = store.Resolve(pr.GetValue(hostOpt));
            if (cred is null) { Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。"); return 1; }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                bool isResource = kind == "resource";
                if (kind == "auto")
                {
                    try { await api.GetAuthorModAsync(id, ct); isResource = false; }
                    catch (ForgeApiException ex) when (ex.StatusCode == 404) { isResource = true; }
                }

                object result = isResource
                    ? await api.UploadAuthorResourcePreviewAsync(id, img, null, setAsCover: true, ct)
                    : await api.UploadAuthorModCoverAsync(id, img, ct);

                if (json) Console.WriteLine(JsonSerializer.Serialize(result, PrettyJson));
                else Console.WriteLine($"✓ 已更新 {id} 的封面图片");
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"上传封面失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }

    private static Command CreateSyncDocs()
    {
        var cmd = new Command("sync-docs", "从已登记模组包重新读取 README 与许可证");
        var idArg = new Argument<string>("id") { Description = "模组 ID" };
        var verOpt = new Option<string?>("--version") { Description = "指定版本号（默认最新）" };
        var overwriteOpt = new Option<bool>("--overwrite") { Description = "覆盖已手改过的 README 与许可证" };
        var hostOpt = new Option<string?>("--host") { Description = "Forge 服务地址" };
        var jsonOpt = new Option<bool>("--json") { Description = "JSON 输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "详细日志" };

        cmd.Add(idArg);
        cmd.Add(verOpt);
        cmd.Add(overwriteOpt);
        cmd.Add(hostOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var id = pr.GetValue(idArg) ?? "";
            var json = pr.GetValue(jsonOpt);
            using var lf = ForgeLogging.CreateFactory(pr.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var cred = store.Resolve(pr.GetValue(hostOpt));
            if (cred is null) { Console.Error.WriteLine("未登录 Forge，请先运行 `apcsm auth login`。"); return 1; }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>());
            try
            {
                var updated = await api.SyncAuthorModDocsAsync(id, pr.GetValue(verOpt), pr.GetValue(overwriteOpt), ct);
                if (json) Console.WriteLine(JsonSerializer.Serialize(updated, PrettyJson));
                else Console.WriteLine($"✓ 已重新同步 {id} 的 README 与许可证（许可证：{updated.License}）");
                return 0;
            }
            catch (ForgeApiException ex)
            {
                Console.Error.WriteLine($"同步文档失败（HTTP {ex.StatusCode}）：{ex.Message}");
                return 1;
            }
        });
        return cmd;
    }
}
