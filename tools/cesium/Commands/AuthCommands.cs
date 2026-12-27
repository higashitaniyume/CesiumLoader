#nullable enable
using System.CommandLine;
using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Apcsm.Services.Forge;
using Microsoft.Extensions.Logging;

namespace Apcsm.Commands;

/// <summary>
/// Implements <c>apcsm auth login|logout|status|token</c> modeled after GitHub CLI (<c>gh auth</c>)
/// using RFC 8628 Device Authorization Flow or stdin <c>--with-token</c>.
/// </summary>
internal static class AuthCommands
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static Command Create()
    {
        var auth = new Command("auth", "管理 Forge Hiynet 账号登录凭据（仿 gh auth：支持浏览器设备码与 PAT 令牌）");
        auth.Add(CreateLogin());
        auth.Add(CreateStatus());
        auth.Add(CreateLogout());
        auth.Add(CreateToken());
        return auth;
    }

    private static Command CreateLogin()
    {
        var cmd = new Command("login", "登录到 Forge Hiynet（默认浏览器设备码授权，或通过 --with-token 从标准输入读取 PAT）");
        var hostOpt = new Option<string?>("--host") { Description = $"Forge 服务地址（默认 {ForgeCredentialStore.DefaultHost}）" };
        var scopeOpt = new Option<string>("--scope") { Description = "申请的 PAT 权限档位: read / publish / full（默认 publish）", DefaultValueFactory = _ => "publish" };
        var withTokenOpt = new Option<bool>("--with-token") { Description = "从标准输入读取个人访问令牌 (fhy_...) 并验证保存（适合脚本/CI）" };
        var noBrowserOpt = new Option<bool>("--no-browser") { Description = "不自动打开浏览器，仅打印授权链接与 8 位验证码" };
        var deviceLabelOpt = new Option<string?>("--device-label") { Description = "设备名称备注（默认本机主机名）" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出结果" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细诊断日志到 stderr" };

        cmd.Add(hostOpt);
        cmd.Add(scopeOpt);
        cmd.Add(withTokenOpt);
        cmd.Add(noBrowserOpt);
        cmd.Add(deviceLabelOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (parseResult, ct) =>
        {
            var host = parseResult.GetValue(hostOpt);
            var scope = (parseResult.GetValue(scopeOpt) ?? "publish").Trim().ToLowerInvariant();
            var withToken = parseResult.GetValue(withTokenOpt);
            var noBrowser = parseResult.GetValue(noBrowserOpt);
            var deviceLabel = parseResult.GetValue(deviceLabelOpt);
            var json = parseResult.GetValue(jsonOpt);
            var verbose = parseResult.GetValue(verboseOpt);

            using var loggerFactory = ForgeLogging.CreateFactory(verbose);
            var store = new ForgeCredentialStore(loggerFactory.CreateLogger<ForgeCredentialStore>());
            return await ExecuteLoginAsync(
                store,
                host,
                scope,
                withToken,
                noBrowser,
                deviceLabel,
                json,
                loggerFactory,
                handlerOverride: null,
                stdinOverride: null,
                ct);
        });

        return cmd;
    }

    internal static async Task<int> ExecuteLoginAsync(
        ForgeCredentialStore store,
        string? explicitHost,
        string scope,
        bool withToken,
        bool noBrowser,
        string? deviceLabel,
        bool json,
        ILoggerFactory loggerFactory,
        HttpMessageHandler? handlerOverride = null,
        TextReader? stdinOverride = null,
        CancellationToken ct = default)
    {
        if (scope is not ("read" or "publish" or "full"))
        {
            Console.Error.WriteLine($"错误：无效的权限档位 '{scope}'，可选值：read / publish / full");
            return 2;
        }

        string targetHost;
        try
        {
            targetHost = store.ResolveDefaultHost(explicitHost);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"错误：{ex.Message}");
            return 2;
        }

        using var api = new ForgeApiClient(targetHost, null, loggerFactory.CreateLogger<ForgeApiClient>(), handlerOverride);

        try
        {
            if (withToken)
            {
                var reader = stdinOverride ?? Console.In;
                var rawToken = (await reader.ReadToEndAsync(ct)).Trim();
                if (string.IsNullOrWhiteSpace(rawToken))
                {
                    Console.Error.WriteLine("错误：标准输入为空，请传入个人访问令牌（例如 echo fhy_xxx | apcsm auth login --with-token）。");
                    return 2;
                }

                api.SetToken(rawToken);
                var me = await api.GetMeAsync(ct);
                if (!me.Authenticated)
                {
                    Console.Error.WriteLine("错误：令牌无效或已过期。");
                    return 1;
                }

                ForgeAuthorTokenDto? tokenInfo = null;
                try { tokenInfo = await api.GetCurrentTokenAsync(ct); } catch { }

                var effectiveScope = tokenInfo?.Scope ?? me.TokenScope ?? "full";
                store.Save(
                    targetHost,
                    rawToken,
                    effectiveScope,
                    tokenInfo?.Id ?? me.TokenId ?? 0,
                    tokenInfo?.Name ?? "CLI Token",
                    me.PublicUid,
                    me.DisplayName,
                    me.Handle,
                    tokenInfo?.ExpiresAt);

                if (json)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new
                    {
                        ok = true,
                        host = targetHost,
                        user = me.DisplayName,
                        handle = me.Handle,
                        publicUid = me.PublicUid,
                        scope = effectiveScope,
                        tokenId = tokenInfo?.Id ?? me.TokenId ?? 0,
                        expiresAt = tokenInfo?.ExpiresAt
                    }, PrettyJson));
                }
                else
                {
                    Console.WriteLine($"✓ 已通过令牌登录 {targetHost}");
                    Console.WriteLine($"  账号：{me.DisplayName} (@{(string.IsNullOrEmpty(me.Handle) ? me.ProviderLogin : me.Handle)} · UID #{me.PublicUid})");
                    Console.WriteLine($"  权限档位：{effectiveScope}");
                }
                return 0;
            }

            // RFC 8628 Device Flow
            var label = string.IsNullOrWhiteSpace(deviceLabel) ? Environment.MachineName : deviceLabel.Trim();
            var started = await api.StartDeviceAuthAsync(scope, label, ct);

            var openUrl = !string.IsNullOrWhiteSpace(started.VerificationUriComplete)
                ? started.VerificationUriComplete
                : started.VerificationUri;

            if (!json)
            {
                Console.WriteLine($"! 正在向 {targetHost} 发起设备授权登录（申请权限：{started.RequestedScope}）");
                Console.WriteLine();
                Console.WriteLine($"  一次性验证码：{started.UserCode}");
                Console.WriteLine($"  授权页面地址：{openUrl}");
                Console.WriteLine();
            }

            if (!noBrowser)
            {
                if (TryOpenBrowser(openUrl))
                {
                    if (!json) Console.WriteLine("已尝试在默认浏览器中打开授权页面，请在浏览器中登录并点击「确认批准授权」...");
                }
                else if (!json)
                {
                    Console.WriteLine("无法自动启动浏览器，请手动打开上述链接并输入验证码。");
                }
            }
            else if (!json)
            {
                Console.WriteLine("等待浏览器中确认授权...");
            }

            var intervalSec = Math.Max(1, started.Interval);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, started.ExpiresIn));

            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(intervalSec), ct);
                try
                {
                    var minted = await api.PollDeviceTokenAsync(started.DeviceCode, ct);
                    store.Save(
                        targetHost,
                        minted.AccessToken,
                        minted.Scope,
                        minted.TokenId,
                        minted.TokenName,
                        minted.User.PublicUid,
                        minted.User.DisplayName,
                        minted.User.Handle,
                        minted.ExpiresAt);

                    if (json)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(new
                        {
                            ok = true,
                            host = targetHost,
                            user = minted.User.DisplayName,
                            handle = minted.User.Handle,
                            publicUid = minted.User.PublicUid,
                            scope = minted.Scope,
                            tokenId = minted.TokenId,
                            tokenName = minted.TokenName,
                            expiresAt = minted.ExpiresAt
                        }, PrettyJson));
                    }
                    else
                    {
                        Console.WriteLine($"✓ 登录成功！已保存凭据到本机安全存储。");
                        Console.WriteLine($"  账号：{minted.User.DisplayName} (UID #{minted.User.PublicUid})");
                        Console.WriteLine($"  权限档位：{minted.Scope} · 令牌：{minted.TokenName}");
                        if (minted.ExpiresAt.HasValue)
                            Console.WriteLine($"  有效期至：{minted.ExpiresAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}");
                    }
                    return 0;
                }
                catch (ForgeApiException ex) when (ex.ErrorCode == "authorization_pending")
                {
                    continue;
                }
                catch (ForgeApiException ex) when (ex.ErrorCode == "slow_down")
                {
                    intervalSec = Math.Max(intervalSec + 2, ex.IntervalSeconds ?? intervalSec + 2);
                    continue;
                }
                catch (ForgeApiException ex) when (ex.ErrorCode is "access_denied" or "expired_token")
                {
                    Console.Error.WriteLine($"错误：{ex.Message}");
                    return 1;
                }
            }

            Console.Error.WriteLine("错误：等待浏览器授权超时，请重新运行 apcsm auth login。");
            return 1;
        }
        catch (ForgeApiException ex)
        {
            Console.Error.WriteLine($"错误（HTTP {ex.StatusCode}）：{ex.Message}");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"错误：{ex.Message}");
            return 1;
        }
    }

    private static Command CreateStatus()
    {
        var cmd = new Command("status", "查看当前登录状态、账号信息与 PAT 权限档位");
        var hostOpt = new Option<string?>("--host") { Description = "指定 Forge 服务地址" };
        var showTokenOpt = new Option<bool>("--show-token") { Description = "在输出中显示令牌前缀（出于安全不打印完整明文，需明文请用 apcsm auth token）" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细日志" };

        cmd.Add(hostOpt);
        cmd.Add(showTokenOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (parseResult, ct) =>
        {
            using var lf = ForgeLogging.CreateFactory(parseResult.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            return await ExecuteStatusAsync(
                store,
                parseResult.GetValue(hostOpt),
                parseResult.GetValue(showTokenOpt),
                parseResult.GetValue(jsonOpt),
                lf,
                handlerOverride: null,
                ct);
        });
        return cmd;
    }

    internal static async Task<int> ExecuteStatusAsync(
        ForgeCredentialStore store,
        string? explicitHost,
        bool showToken,
        bool json,
        ILoggerFactory lf,
        HttpMessageHandler? handlerOverride = null,
        CancellationToken ct = default)
    {
        var resolved = store.Resolve(explicitHost);
        if (resolved is null)
        {
            var host = store.ResolveDefaultHost(explicitHost);
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { authenticated = false, host }, PrettyJson));
            }
            else
            {
                Console.WriteLine($"未登录到 {host}。运行 `apcsm auth login` 进行登录。");
            }
            return 1;
        }

        using var api = new ForgeApiClient(resolved.Host, resolved.Token, lf.CreateLogger<ForgeApiClient>(), handlerOverride);
        try
        {
            var me = await api.GetMeAsync(ct);
            if (!me.Authenticated)
            {
                Console.Error.WriteLine($"凭据已失效或被吊销（{resolved.Host}），请重新运行 `apcsm auth login`。");
                return 1;
            }

            ForgeAuthorTokenDto? tokenInfo = null;
            try { tokenInfo = await api.GetCurrentTokenAsync(ct); } catch { }

            var scope = tokenInfo?.Scope ?? me.TokenScope ?? resolved.Metadata?.Scope ?? "full";
            var prefix = tokenInfo?.Prefix ?? (resolved.Token.Length >= 12 ? resolved.Token[..12] : "fhy_...");

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    authenticated = true,
                    host = resolved.Host,
                    source = resolved.Source,
                    user = new
                    {
                        me.UserId,
                        me.PublicUid,
                        me.DisplayName,
                        me.Handle,
                        me.Provider,
                        me.Role
                    },
                    token = new
                    {
                        id = tokenInfo?.Id ?? me.TokenId,
                        name = tokenInfo?.Name ?? resolved.Metadata?.TokenName,
                        prefix = showToken ? prefix : null,
                        scope,
                        expiresAt = tokenInfo?.ExpiresAt ?? resolved.Metadata?.ExpiresAt,
                        lastUsedAt = tokenInfo?.LastUsedAt
                    }
                }, PrettyJson));
            }
            else
            {
                Console.WriteLine($"{resolved.Host}");
                Console.WriteLine($"  ✓ 已登录账号：{me.DisplayName} (@{(string.IsNullOrEmpty(me.Handle) ? me.ProviderLogin : me.Handle)} · UID #{me.PublicUid})");
                Console.WriteLine($"  - 凭据来源：{resolved.Source}");
                Console.WriteLine($"  - 权限档位：{scope}");
                if (tokenInfo is not null)
                    Console.WriteLine($"  - 令牌名称：{tokenInfo.Name} (#{tokenInfo.Id})");
                if (showToken)
                    Console.WriteLine($"  - 令牌前缀：{prefix}…");
                var exp = tokenInfo?.ExpiresAt ?? resolved.Metadata?.ExpiresAt;
                Console.WriteLine($"  - 有效期：{(exp.HasValue ? exp.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "永不过期")}");
            }
            return 0;
        }
        catch (ForgeApiException ex)
        {
            Console.Error.WriteLine($"校验登录状态失败（HTTP {ex.StatusCode}）：{ex.Message}");
            return 1;
        }
    }

    private static Command CreateLogout()
    {
        var cmd = new Command("logout", "退出登录并吊销服务端当前 PAT 令牌，同时清除本机凭据");
        var hostOpt = new Option<string?>("--host") { Description = "指定 Forge 服务地址" };
        var keepRemoteOpt = new Option<bool>("--keep-remote") { Description = "仅删除本机保存的凭据，不在服务端吊销该令牌" };
        var jsonOpt = new Option<bool>("--json") { Description = "以 JSON 格式输出" };
        var verboseOpt = new Option<bool>("--verbose") { Description = "输出详细日志" };

        cmd.Add(hostOpt);
        cmd.Add(keepRemoteOpt);
        cmd.Add(jsonOpt);
        cmd.Add(verboseOpt);

        cmd.SetAction(async (parseResult, ct) =>
        {
            using var lf = ForgeLogging.CreateFactory(parseResult.GetValue(verboseOpt));
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            return await ExecuteLogoutAsync(
                store,
                parseResult.GetValue(hostOpt),
                parseResult.GetValue(keepRemoteOpt),
                parseResult.GetValue(jsonOpt),
                lf,
                handlerOverride: null,
                ct);
        });
        return cmd;
    }

    internal static async Task<int> ExecuteLogoutAsync(
        ForgeCredentialStore store,
        string? explicitHost,
        bool keepRemote,
        bool json,
        ILoggerFactory lf,
        HttpMessageHandler? handlerOverride = null,
        CancellationToken ct = default)
    {
        var host = store.ResolveDefaultHost(explicitHost);
        var resolved = store.Resolve(host);
        bool remoteRevoked = false;

        if (resolved is not null && !keepRemote)
        {
            try
            {
                using var api = new ForgeApiClient(resolved.Host, resolved.Token, lf.CreateLogger<ForgeApiClient>(), handlerOverride);
                await api.RevokeCurrentTokenAsync(ct);
                remoteRevoked = true;
            }
            catch (ForgeApiException ex)
            {
                if (!json)
                    Console.Error.WriteLine($"提示：远端吊销未完成（HTTP {ex.StatusCode}：{ex.Message}），将继续清理本地凭据。");
            }
        }

        var localRemoved = store.Remove(host);
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = true,
                host,
                remoteRevoked,
                localRemoved
            }, PrettyJson));
        }
        else
        {
            Console.WriteLine($"✓ 已退出 {host}（远端吊销：{(remoteRevoked ? "已吊销" : "跳过")}，本地清理：{(localRemoved ? "已清除" : "无记录")}）");
        }
        return 0;
    }

    private static Command CreateToken()
    {
        var cmd = new Command("token", "打印当前生效的 PAT 明文令牌到 stdout（供脚本管道使用，同 gh auth token）");
        var hostOpt = new Option<string?>("--host") { Description = "指定 Forge 服务地址" };
        cmd.Add(hostOpt);

        cmd.SetAction(parseResult =>
        {
            using var lf = ForgeLogging.CreateFactory(false);
            var store = new ForgeCredentialStore(lf.CreateLogger<ForgeCredentialStore>());
            var resolved = store.Resolve(parseResult.GetValue(hostOpt));
            if (resolved is null)
            {
                Console.Error.WriteLine("未找到已登录的 Forge 令牌，请先运行 `apcsm auth login`。");
                return 1;
            }
            Console.WriteLine(resolved.Token);
            return 0;
        });
        return cmd;
    }

    private static bool TryOpenBrowser(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                return true;
            }
            if (OperatingSystem.IsMacOS())
            {
                Process.Start("open", url);
                return true;
            }
            if (OperatingSystem.IsLinux())
            {
                Process.Start("xdg-open", url);
                return true;
            }
        }
        catch { }
        return false;
    }
}
