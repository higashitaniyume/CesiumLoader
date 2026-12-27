#nullable enable
using System.CommandLine;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using Apcsm.Services;
using Apcsm.Services.Forge;
using Microsoft.Extensions.Logging;

namespace Apcsm.Commands;

/// <summary>
/// Implements <c>apcsm publish</c> for end-to-end submission of both CesiumLoader mods
/// (auto build -> sync -> check -> package -> upload/url -> cover -> submit) and resource
/// packs (delta / chunked upload -> server inspect -> previews -> submit).
/// </summary>
internal static class PublishCommand
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Command Create(string cmdName)
    {
        var cmd = new Command("publish", "一键构建、预检、打包并投稿模组或资源包到 Forge 创意工坊");
        var targetArg = new Argument<string?>("target")
        {
            Description = "模组项目目录、.csproj、.zip 或 .dll 路径（传 --url 时可省略，默认当前目录）",
            Arity = ArgumentArity.ZeroOrOne
        };

        var hostOpt = new Option<string?>("--host") { Description = $"Forge 服务地址（默认 {ForgeCredentialStore.DefaultHost}）" };
        var cfgOpt = new Option<string>("--config", "-c") { Description = "模组构建配置（默认 Release）", DefaultValueFactory = _ => "Release" };
        var noBuildOpt = new Option<bool>("--no-build") { Description = "跳过 dotnet build 与 sidecar 同步" };
        var noCheckOpt = new Option<bool>("--no-check") { Description = "跳过静态预检 (apcsm check)" };
        var urlOpt = new Option<string?>("--url") { Description = "直接投稿包直链或 GitHub Release 页面地址（不上传本地文件）" };

        var resourceOpt = new Option<bool>("--resource") { Description = "按资源包模式投稿（.zip 内含 resource.json 时也会自动识别）" };
        var typeOpt = new Option<string?>("--type") { Description = "资源包类型（如 content_pack / card_skin / audio_skin / character_skin / rml_bundle）" };
        var resourceIdOpt = new Option<string?>("--resource-id") { Description = "资源 ID（更新已有资源包时必填或自动从包内读取）" };
        var versionOpt = new Option<string?>("--version") { Description = "覆盖版本号（单 DLL 或资源包投稿可用）" };
        var gameVerOpt = new Option<string?>("--game-version") { Description = "资源包适配游戏版本（如 3.3.0）" };
        var ratingOpt = new Option<string?>("--rating") { Description = "资源包内容分级: general / teen / mature" };
        var noDeltaOpt = new Option<bool>("--no-delta") { Description = "资源包禁用文件级增量上传，强制使用整包 8 MB 分片上传" };
        var previewOpt = new Option<string[]>("--preview") { Description = "资源包预览图路径（可重复指定多张，最多 8 张）", AllowMultipleArgumentsPerToken = true };

        var nameOpt = new Option<string?>("--name") { Description = "显示名称" };
        var summaryOpt = new Option<string?>("--summary") { Description = "一句话简介" };
        var descOpt = new Option<string?>("--description") { Description = "详细描述" };
        var authorOpt = new Option<string?>("--author") { Description = "作者署名" };
        var tagsOpt = new Option<string?>("--tags") { Description = "标签（逗号分隔）" };
        var licenseOpt = new Option<string?>("--license") { Description = "许可证 SPDX 标识（如 MIT / AGPL-3.0 / CC-BY-NC-4.0）" };
        var repoOpt = new Option<string?>("--repo-url") { Description = "开源仓库或项目主页链接" };
        var readmeFileOpt = new Option<string?>("--readme-file") { Description = "从本地 Markdown 文件覆盖 README" };
        var changelogOpt = new Option<string?>("--changelog") { Description = "本次版本更新说明（支持 Markdown）" };
        var changelogFileOpt = new Option<string?>("--changelog-file") { Description = "从本地 Markdown 文件读取本次版本更新说明" };
        var coverOpt = new Option<string?>("--cover") { Description = "上传模组封面图片路径（PNG / JPEG / WebP <= 8 MB）" };
        var contactOpt = new Option<string?>("--contact") { Description = "联系方式（不填时服务端默认取已登录账号信息）" };
        var noteOpt = new Option<string?>("--note") { Description = "给审核员的备注" };

        var externalOnlyOpt = new Option<bool>("--external-only") { Description = "仅外链 302 跳转，不要求 Forge 托管包文件（仅配合 --url）" };
        var updateMetaOpt = new Option<bool?>("--update-metadata") { Description = "更新已有作品时同步覆盖目录基础资料" };
        var draftOpt = new Option<bool>("--draft") { Description = "仅校验并创建草稿，暂不送入审核队列" };
        var yesOpt = new Option<bool>("--yes", "-y") { Description = "跳过交互确认直接送审（CI / 自动化推荐）" };
        var dryRunOpt = new Option<bool>("--dry-run") { Description = "仅执行本地构建/预检/打包，不调用 Forge 网络接口" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出结果" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细诊断日志到 stderr" };

        cmd.Add(targetArg);
        cmd.Add(hostOpt);
        cmd.Add(cfgOpt);
        cmd.Add(noBuildOpt);
        cmd.Add(noCheckOpt);
        cmd.Add(urlOpt);
        cmd.Add(resourceOpt);
        cmd.Add(typeOpt);
        cmd.Add(resourceIdOpt);
        cmd.Add(versionOpt);
        cmd.Add(gameVerOpt);
        cmd.Add(ratingOpt);
        cmd.Add(noDeltaOpt);
        cmd.Add(previewOpt);
        cmd.Add(nameOpt);
        cmd.Add(summaryOpt);
        cmd.Add(descOpt);
        cmd.Add(authorOpt);
        cmd.Add(tagsOpt);
        cmd.Add(licenseOpt);
        cmd.Add(repoOpt);
        cmd.Add(readmeFileOpt);
        cmd.Add(changelogOpt);
        cmd.Add(changelogFileOpt);
        cmd.Add(coverOpt);
        cmd.Add(contactOpt);
        cmd.Add(noteOpt);
        cmd.Add(externalOnlyOpt);
        cmd.Add(updateMetaOpt);
        cmd.Add(draftOpt);
        cmd.Add(yesOpt);
        cmd.Add(dryRunOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (pr, ct) =>
        {
            var opts = new PublishOptions
            {
                CmdName = cmdName,
                Target = pr.GetValue(targetArg),
                Host = pr.GetValue(hostOpt),
                Config = pr.GetValue(cfgOpt) ?? "Release",
                NoBuild = pr.GetValue(noBuildOpt),
                NoCheck = pr.GetValue(noCheckOpt),
                Url = pr.GetValue(urlOpt),
                IsResource = pr.GetValue(resourceOpt),
                ResourceType = pr.GetValue(typeOpt),
                ResourceId = pr.GetValue(resourceIdOpt),
                Version = pr.GetValue(versionOpt),
                GameVersion = pr.GetValue(gameVerOpt),
                ContentRating = pr.GetValue(ratingOpt),
                NoDelta = pr.GetValue(noDeltaOpt),
                Previews = pr.GetValue(previewOpt) ?? [],
                Name = pr.GetValue(nameOpt),
                Summary = pr.GetValue(summaryOpt),
                Description = pr.GetValue(descOpt),
                Author = pr.GetValue(authorOpt),
                TagsRaw = pr.GetValue(tagsOpt),
                License = pr.GetValue(licenseOpt),
                RepositoryUrl = pr.GetValue(repoOpt),
                ReadmeFile = pr.GetValue(readmeFileOpt),
                Changelog = pr.GetValue(changelogOpt),
                ChangelogFile = pr.GetValue(changelogFileOpt),
                CoverPath = pr.GetValue(coverOpt),
                Contact = pr.GetValue(contactOpt),
                Note = pr.GetValue(noteOpt),
                ExternalOnly = pr.GetValue(externalOnlyOpt),
                UpdateMetadata = pr.GetValue(updateMetaOpt),
                DraftOnly = pr.GetValue(draftOpt),
                AssumeYes = pr.GetValue(yesOpt),
                DryRun = pr.GetValue(dryRunOpt),
                Json = pr.GetValue(jsonOpt),
                Verbose = pr.GetValue(verboseOpt)
            };

            using var lf = ForgeLogging.CreateFactory(opts.Verbose);
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            return await ExecutePublishAsync(opts, store, lf, handlerOverride: null, ct);
        });

        return cmd;
    }

    internal sealed class PublishOptions
    {
        public string CmdName { get; set; } = "apcsm";
        public string? Target { get; set; }
        public string? Host { get; set; }
        public string Config { get; set; } = "Release";
        public bool NoBuild { get; set; }
        public bool NoCheck { get; set; }
        public string? Url { get; set; }
        public bool IsResource { get; set; }
        public string? ResourceType { get; set; }
        public string? ResourceId { get; set; }
        public string? Version { get; set; }
        public string? GameVersion { get; set; }
        public string? ContentRating { get; set; }
        public bool NoDelta { get; set; }
        public string[] Previews { get; set; } = [];
        public string? Name { get; set; }
        public string? Summary { get; set; }
        public string? Description { get; set; }
        public string? Author { get; set; }
        public string? TagsRaw { get; set; }
        public string? License { get; set; }
        public string? RepositoryUrl { get; set; }
        public string? ReadmeFile { get; set; }
        public string? Changelog { get; set; }
        public string? ChangelogFile { get; set; }
        public string? CoverPath { get; set; }
        public string? Contact { get; set; }
        public string? Note { get; set; }
        public bool ExternalOnly { get; set; }
        public bool? UpdateMetadata { get; set; }
        public bool DraftOnly { get; set; }
        public bool AssumeYes { get; set; }
        public bool DryRun { get; set; }
        public bool Json { get; set; }
        public bool Verbose { get; set; }
    }

    internal static async Task<int> ExecutePublishAsync(
        PublishOptions opts,
        ForgeCredentialStore store,
        ILoggerFactory lf,
        HttpMessageHandler? handlerOverride = null,
        CancellationToken ct = default)
    {
        string? readmeText = null;
        if (!string.IsNullOrWhiteSpace(opts.ReadmeFile))
        {
            if (!File.Exists(opts.ReadmeFile))
            {
                Console.Error.WriteLine($"错误：找不到 README 文件：{opts.ReadmeFile}");
                return 2;
            }
            readmeText = await File.ReadAllTextAsync(opts.ReadmeFile, ct);
        }

        string? changelogText = opts.Changelog;
        if (!string.IsNullOrWhiteSpace(opts.ChangelogFile))
        {
            if (!File.Exists(opts.ChangelogFile))
            {
                Console.Error.WriteLine($"错误：找不到更新日志文件：{opts.ChangelogFile}");
                return 2;
            }
            changelogText = await File.ReadAllTextAsync(opts.ChangelogFile, ct);
        }

        if (!string.IsNullOrWhiteSpace(opts.CoverPath) && !File.Exists(opts.CoverPath))
        {
            Console.Error.WriteLine($"错误：找不到封面图片：{opts.CoverPath}");
            return 2;
        }
        foreach (var prev in opts.Previews)
        {
            if (!File.Exists(prev))
            {
                Console.Error.WriteLine($"错误：找不到预览图片：{prev}");
                return 2;
            }
        }

        var tags = string.IsNullOrWhiteSpace(opts.TagsRaw)
            ? null
            : opts.TagsRaw.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        // Auto-detect resource pack mode if target is a zip containing resource.json or pack.json
        string? resolvedFile = null;
        string? tempZipToDelete = null;
        bool isResource = opts.IsResource || !string.IsNullOrWhiteSpace(opts.ResourceType);
        string? detectedResourceType = opts.ResourceType;

        if (string.IsNullOrWhiteSpace(opts.Url))
        {
            var rawTarget = string.IsNullOrWhiteSpace(opts.Target) ? "." : opts.Target;
            var fullTarget = Path.GetFullPath(rawTarget);

            if (File.Exists(fullTarget)
                && (fullTarget.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    || fullTarget.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                resolvedFile = fullTarget;
                if (!isResource && fullTarget.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    var probe = ProbeResourceZip(fullTarget);
                    if (probe.IsResource)
                    {
                        isResource = true;
                        detectedResourceType ??= probe.ResourceType;
                    }
                }
            }
            else if (!isResource)
            {
                // Mod project directory / csproj
                var proj = ModProjectLocator.Resolve(rawTarget);
                if (proj is null)
                {
                    Console.Error.WriteLine($"错误：无法识别目标 '{rawTarget}'（既不是 .zip/.dll 文件，也不是模组项目目录）。");
                    return 2;
                }

                if (!opts.NoBuild)
                {
                    if (!opts.Json) Console.Error.WriteLine($"[1/4] 构建模组 {proj.ModId} ({opts.Config})...");
                    var buildCode = ModProjectLocator.RunProcess("dotnet", $"build \"{proj.CsprojPath}\" -c {opts.Config} --nologo");
                    if (buildCode != 0)
                    {
                        Console.Error.WriteLine("错误：模组构建失败。");
                        return buildCode;
                    }
                    var syncCode = SyncAndCheckCommands.ExecuteSync(rawTarget, opts.Config, verifyOnly: false, skipConfig: false);
                    if (syncCode != 0) return syncCode;
                }

                if (!opts.NoCheck)
                {
                    if (!opts.Json) Console.Error.WriteLine($"[2/4] 执行静态预检 ({opts.CmdName} check)...");
                    var checkCode = SyncAndCheckCommands.ExecuteCheck(rawTarget, false);
                    if (checkCode != 0)
                    {
                        Console.Error.WriteLine("错误：静态预检未通过（如需强制跳过请加 --no-check）。");
                        return checkCode;
                    }
                }

                if (!opts.Json) Console.Error.WriteLine($"[3/4] 打包模组分发包...");
                var tempDir = Path.Combine(Path.GetTempPath(), "apcsm-publish-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tempDir);
                var pkgCode = BuildAndPackageCommands.ExecutePackage(opts.CmdName, rawTarget, tempDir, opts.Config, stableAlias: false);
                if (pkgCode != 0)
                {
                    TryDeleteDir(tempDir);
                    return pkgCode;
                }

                resolvedFile = Directory.GetFiles(tempDir, "*.zip").FirstOrDefault();
                tempZipToDelete = tempDir;
                if (string.IsNullOrEmpty(resolvedFile))
                {
                    TryDeleteDir(tempDir);
                    Console.Error.WriteLine("错误：打包未生成 zip 文件。");
                    return 1;
                }

                // Auto-pick local README.md if not overridden and present
                if (readmeText is null)
                {
                    var localReadme = Path.Combine(proj.ProjectRoot, "README.md");
                    if (File.Exists(localReadme))
                        readmeText = await File.ReadAllTextAsync(localReadme, ct);
                }
            }
            else
            {
                Console.Error.WriteLine("错误：资源包投稿请指定本地 .zip 文件路径或使用 --url 提供直链。");
                return 2;
            }
        }

        try
        {
            if (opts.DryRun)
            {
                if (opts.Json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        ok = true,
                        dryRun = true,
                        kind = isResource ? "resource" : "mod",
                        packageFile = resolvedFile,
                        url = opts.Url
                    }, PrettyJson));
                }
                else
                {
                    Console.WriteLine($"✓ [dry-run] 本地准备就绪：{(isResource ? "资源包" : "模组")} ({resolvedFile ?? opts.Url})");
                }
                return 0;
            }

            var cred = store.Resolve(opts.Host);
            if (cred is null)
            {
                Console.Error.WriteLine("错误：尚未登录 Forge Hiynet。请先运行 `apcsm auth login` 或设置 FORGE_TOKEN 环境变量。");
                return 1;
            }

            using var api = new ForgeApiClient(cred.Host, cred.Token, lf.CreateLogger<ForgeApiClient>(), handlerOverride);

            return isResource
                ? await PublishResourceAsync(api, opts, detectedResourceType, resolvedFile, tags, readmeText, changelogText, lf, ct)
                : await PublishModAsync(api, opts, resolvedFile, tags, readmeText, changelogText, ct);
        }
        catch (ForgeApiException ex)
        {
            Console.Error.WriteLine($"Forge API 错误（HTTP {ex.StatusCode}）：{ex.Message}");
            if (!string.IsNullOrEmpty(ex.RequiredScope))
                Console.Error.WriteLine($"  提示：该操作需要 '{ex.RequiredScope}' 权限，当前令牌仅有 '{ex.GrantedScope}'。请运行 `apcsm auth login --scope {ex.RequiredScope}` 重新授权。");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"投稿失败：{ex.Message}");
            return 1;
        }
        finally
        {
            if (!string.IsNullOrEmpty(tempZipToDelete))
                TryDeleteDir(tempZipToDelete);
        }
    }

    private static async Task<int> PublishModAsync(
        ForgeApiClient api,
        PublishOptions opts,
        string? filePath,
        List<string>? tags,
        string? readmeText,
        string? changelogText,
        CancellationToken ct)
    {
        if (!opts.Json)
            Console.Error.WriteLine($"[4/4] 正在向 {api.BaseUrl} 上传并校验模组包...");

        ForgeModSubmissionPreviewDto preview = !string.IsNullOrWhiteSpace(opts.Url)
            ? await api.InspectModUrlAsync(opts.Url, ct)
            : await api.UploadModPackageAsync(filePath!, null, ct);

        if (!string.IsNullOrWhiteSpace(opts.CoverPath))
        {
            if (!opts.Json) Console.Error.WriteLine($"  正在上传封面：{Path.GetFileName(opts.CoverPath)}...");
            preview = await api.UploadModSubmissionCoverAsync(preview.Id, opts.CoverPath, ct);
        }

        if (!opts.Json)
        {
            Console.Error.WriteLine($"  草稿已创建：{preview.Id}");
            Console.Error.WriteLine($"  模组：{preview.ModId} v{preview.Version} ({(preview.IsUpdate ? "更新版本" : "首次上架")})");
            foreach (var w in preview.Warnings)
                Console.Error.WriteLine($"  ⚠ {w}");
        }

        if (!preview.VersionValid)
        {
            Console.Error.WriteLine($"错误：{preview.VersionMessage}");
            return 2;
        }

        var submitPayload = BuildModSubmitPayload(preview, opts, tags, readmeText, changelogText);

        if (opts.DraftOnly)
        {
            preview = await api.UpdateModSubmissionAsync(preview.Id, submitPayload, ct);
            if (opts.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ok = true,
                    kind = "mod",
                    draft = true,
                    id = preview.Id,
                    modId = preview.ModId,
                    version = preview.Version,
                    warnings = preview.Warnings,
                    url = $"{api.BaseUrl}/submissions/{preview.Id}"
                }, PrettyJson));
            }
            else
            {
                Console.WriteLine($"✓ 已保存模组投稿草稿：{preview.Id}");
                Console.WriteLine($"  查看地址：{api.BaseUrl}/submissions/{preview.Id}");
            }
            return 0;
        }

        if (!opts.AssumeYes && !opts.Json && !Console.IsInputRedirected)
        {
            Console.Write($"确认提交 {preview.ModId} v{preview.Version} 进入审核队列？[Y/n] ");
            var answer = (Console.ReadLine() ?? "").Trim();
            if (answer.Length > 0 && !answer.StartsWith('y') && !answer.StartsWith('Y'))
            {
                Console.WriteLine($"已取消送审，草稿 {preview.Id} 仍保存在服务端。");
                return 0;
            }
        }

        var submitted = await api.SubmitModSubmissionAsync(submitPayload, ct);
        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = true,
                kind = "mod",
                id = submitted.Id,
                status = submitted.Status,
                modId = submitted.ModId,
                version = submitted.Version,
                machinePassed = submitted.MachinePassed,
                requiresManual = submitted.RequiresManual,
                riskFlags = submitted.RiskFlags,
                url = $"{api.BaseUrl}/submissions/{submitted.Id}"
            }, PrettyJson));
        }
        else
        {
            Console.WriteLine($"✓ 模组投稿已进入审核队列：{submitted.Id}");
            Console.WriteLine($"  模组：{submitted.ModId} v{submitted.Version} | 状态：{submitted.Status}");
            Console.WriteLine($"  机器预检：{(submitted.MachinePassed ? "全绿通过" : "转人工复核")}"
                              + (submitted.RiskFlags.Count > 0 ? $" ({string.Join(", ", submitted.RiskFlags)})" : ""));
            Console.WriteLine($"  追踪链接：{api.BaseUrl}/submissions/{submitted.Id}");
        }
        return 0;
    }

    private static async Task<int> PublishResourceAsync(
        ForgeApiClient api,
        PublishOptions opts,
        string? resourceType,
        string? filePath,
        List<string>? tags,
        string? readmeText,
        string? changelogText,
        ILoggerFactory lf,
        CancellationToken ct)
    {
        var resolvedType = string.IsNullOrWhiteSpace(resourceType) ? "content_pack" : resourceType.Trim();
        var uploader = new ForgeResourceUploader(api, lf.CreateLogger<ForgeResourceUploader>());
        Action<string>? progress = opts.Json ? null : msg => Console.Error.WriteLine($"  {msg}");

        ForgeResourceSubmissionDto inspected;
        if (!string.IsNullOrWhiteSpace(opts.Url))
        {
            progress?.Invoke($"正在提交资源包直链并等待服务端校验（类型：{resolvedType}）...");
            var queued = await api.InspectResourceUrlAsync(
                resolvedType,
                opts.Url,
                host: !opts.ExternalOnly,
                opts.ResourceId,
                ct);
            inspected = await uploader.WaitForInspectionAsync(queued.Id, progress, ct);
        }
        else
        {
            inspected = await uploader.UploadAndWaitInspectAsync(
                filePath!,
                resolvedType,
                opts.ResourceId,
                useDelta: !opts.NoDelta,
                progress,
                ct);
        }

        foreach (var prev in opts.Previews)
        {
            progress?.Invoke($"正在上传预览图：{Path.GetFileName(prev)}...");
            inspected = await api.UploadResourcePreviewAsync(inspected.Id, prev, null, ct);
        }

        var payload = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(opts.ResourceId)) payload["resourceId"] = opts.ResourceId;
        if (!string.IsNullOrWhiteSpace(opts.Version)) payload["version"] = opts.Version;
        if (!string.IsNullOrWhiteSpace(opts.Name)) payload["name"] = opts.Name;
        if (!string.IsNullOrWhiteSpace(opts.Summary)) payload["summary"] = opts.Summary;
        if (!string.IsNullOrWhiteSpace(opts.Description)) payload["description"] = opts.Description;
        if (!string.IsNullOrWhiteSpace(opts.Author)) payload["author"] = opts.Author;
        if (tags is not null) payload["tags"] = tags;
        if (!string.IsNullOrWhiteSpace(opts.ContentRating)) payload["contentRating"] = opts.ContentRating;
        if (!string.IsNullOrWhiteSpace(opts.GameVersion)) payload["gameVersion"] = opts.GameVersion;
        if (!string.IsNullOrWhiteSpace(opts.License)) payload["license"] = opts.License;
        if (!string.IsNullOrWhiteSpace(opts.RepositoryUrl)) payload["repositoryUrl"] = opts.RepositoryUrl;
        if (readmeText is not null) payload["readme"] = readmeText;
        if (changelogText is not null) payload["changelog"] = changelogText;
        if (!string.IsNullOrWhiteSpace(opts.Contact)) payload["contact"] = opts.Contact;
        if (!string.IsNullOrWhiteSpace(opts.Note)) payload["note"] = opts.Note;
        payload["host"] = !opts.ExternalOnly;
        if (opts.UpdateMetadata.HasValue) payload["updateMetadata"] = opts.UpdateMetadata.Value;

        if (opts.DraftOnly)
        {
            var updated = await api.UpdateResourceSubmissionAsync(inspected.Id, payload, ct);
            if (opts.Json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ok = true,
                    kind = "resource",
                    draft = true,
                    id = updated.Id,
                    resourceId = updated.ResourceId,
                    resourceType = updated.ResourceType,
                    version = updated.Version,
                    url = $"{api.BaseUrl}/console/submissions/{updated.Id}"
                }, PrettyJson));
            }
            else
            {
                Console.WriteLine($"✓ 已保存资源投稿草稿：{updated.Id} ({updated.ResourceId} v{updated.Version})");
            }
            return 0;
        }

        if (!opts.AssumeYes && !opts.Json && !Console.IsInputRedirected)
        {
            Console.Write($"确认提交资源包 {inspected.ResourceId} ({inspected.ResourceType}) v{inspected.Version} 进入审核队列？[Y/n] ");
            var answer = (Console.ReadLine() ?? "").Trim();
            if (answer.Length > 0 && !answer.StartsWith('y') && !answer.StartsWith('Y'))
            {
                Console.WriteLine($"已取消送审，草稿 {inspected.Id} 仍保存在服务端。");
                return 0;
            }
        }

        var submitted = await api.SubmitResourceSubmissionAsync(inspected.Id, payload, ct);
        if (opts.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = true,
                kind = "resource",
                id = submitted.Id,
                status = submitted.Status,
                resourceId = submitted.ResourceId,
                resourceType = submitted.ResourceType,
                version = submitted.Version,
                machinePassed = submitted.MachinePassed,
                requiresManual = submitted.RequiresManual,
                riskFlags = submitted.RiskFlags,
                url = $"{api.BaseUrl}/console/submissions/{submitted.Id}"
            }, PrettyJson));
        }
        else
        {
            Console.WriteLine($"✓ 资源包投稿已进入审核队列：{submitted.Id}");
            Console.WriteLine($"  资源：{submitted.ResourceId} ({submitted.ResourceType}) v{submitted.Version} | 状态：{submitted.Status}");
            Console.WriteLine($"  追踪链接：{api.BaseUrl}/console/submissions/{submitted.Id}");
        }
        return 0;
    }

    private static Dictionary<string, object?> BuildModSubmitPayload(
        ForgeModSubmissionPreviewDto preview,
        PublishOptions opts,
        List<string>? tags,
        string? readmeText,
        string? changelogText)
    {
        var payload = new Dictionary<string, object?>
        {
            ["id"] = preview.Id,
            ["host"] = !opts.ExternalOnly
        };

        if (!string.IsNullOrWhiteSpace(opts.Name)) payload["name"] = opts.Name;
        if (!string.IsNullOrWhiteSpace(opts.Summary)) payload["summary"] = opts.Summary;
        if (!string.IsNullOrWhiteSpace(opts.Description)) payload["description"] = opts.Description;
        if (!string.IsNullOrWhiteSpace(opts.Author)) payload["author"] = opts.Author;
        if (tags is not null) payload["tags"] = tags;
        if (!string.IsNullOrWhiteSpace(opts.License)) payload["license"] = opts.License;
        if (!string.IsNullOrWhiteSpace(opts.RepositoryUrl)) payload["repositoryUrl"] = opts.RepositoryUrl;
        if (readmeText is not null) payload["readme"] = readmeText;
        if (changelogText is not null) payload["changelog"] = changelogText;
        if (!string.IsNullOrWhiteSpace(opts.Contact)) payload["contact"] = opts.Contact;
        if (!string.IsNullOrWhiteSpace(opts.Note)) payload["note"] = opts.Note;
        if (!string.IsNullOrWhiteSpace(opts.Version)) payload["version"] = opts.Version;
        if (opts.UpdateMetadata.HasValue) payload["updateMetadata"] = opts.UpdateMetadata.Value;
        return payload;
    }

    private static (bool IsResource, string? ResourceType) ProbeResourceZip(string zipPath)
    {
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var resEntry = archive.Entries.FirstOrDefault(e =>
                e.Name.Equals("resource.json", StringComparison.OrdinalIgnoreCase)
                || e.Name.Equals("pack.json", StringComparison.OrdinalIgnoreCase));
            if (resEntry is null) return (false, null);

            if (resEntry.Name.Equals("pack.json", StringComparison.OrdinalIgnoreCase))
                return (true, "content_pack");

            using var stream = resEntry.Open();
            using var doc = JsonDocument.Parse(stream);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("type", out var typeEl)
                && typeEl.ValueKind == JsonValueKind.String)
            {
                return (true, typeEl.GetString());
            }
            return (true, "content_pack");
        }
        catch
        {
            return (false, null);
        }
    }

    private static void TryDeleteDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch { }
    }
}
