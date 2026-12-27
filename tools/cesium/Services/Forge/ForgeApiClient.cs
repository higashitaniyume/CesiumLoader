#nullable enable
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Apcsm.Services.Forge;

/// <summary>
/// Typed HTTP client for the Forge Hiynet public, device-auth, submission, and author APIs.
/// Parses RFC 7807 <c>ProblemDetails</c> and RFC 8628 device flow errors cleanly without
/// ever logging bearer tokens or device codes.
/// </summary>
internal sealed class ForgeApiClient : IDisposable
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly ILogger<ForgeApiClient> _logger;

    public string BaseUrl { get; }
    public string? BearerToken { get; private set; }

    public ForgeApiClient(
        string baseUrl,
        string? bearerToken,
        ILogger<ForgeApiClient> logger,
        HttpMessageHandler? handlerOverride = null)
    {
        BaseUrl = ForgeCredentialStore.NormalizeHost(baseUrl);
        BearerToken = string.IsNullOrWhiteSpace(bearerToken) ? null : bearerToken.Trim();
        _logger = logger;
        _http = handlerOverride is not null
            ? new HttpClient(handlerOverride, disposeHandler: false)
            : new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _ownsHttp = true;

        var ver = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "4.6.7";
        _http.DefaultRequestHeaders.UserAgent.Clear();
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", $"apcsm/{ver}");
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public void SetToken(string? token)
        => BearerToken = string.IsNullOrWhiteSpace(token) ? null : token.Trim();

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }

    // ------------------------------ Device Auth (RFC 8628) ------------------------------

    public Task<ForgeDeviceCodeResponse> StartDeviceAuthAsync(
        string scope,
        string deviceLabel,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeDeviceCodeResponse>(
            HttpMethod.Post,
            "/api/auth/device/code",
            new
            {
                clientId = "apcsm",
                clientName = "apcsm CLI",
                deviceLabel,
                scope
            },
            authenticated: false,
            ct);

    public Task<ForgeDeviceTokenResponse> PollDeviceTokenAsync(
        string deviceCode,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeDeviceTokenResponse>(
            HttpMethod.Post,
            "/api/auth/device/token",
            new { deviceCode },
            authenticated: false,
            ct);

    // ------------------------------ Account / Identity ------------------------------

    public Task<ForgeAuthMeDto> GetMeAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthMeDto>(HttpMethod.Get, "/api/auth/me", body: null, authenticated: true, ct);

    public Task<ForgeAuthorTokenDto> GetCurrentTokenAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorTokenDto>(HttpMethod.Get, "/api/account/tokens/current", body: null, authenticated: true, ct);

    public Task RevokeCurrentTokenAsync(CancellationToken ct = default)
        => SendEmptyAsync(HttpMethod.Delete, "/api/account/tokens/current", body: null, authenticated: true, ct);

    // ------------------------------ Mod Submissions ------------------------------

    public Task<ForgeModSubmissionPreviewDto> InspectModUrlAsync(string url, CancellationToken ct = default)
        => SendJsonAsync<ForgeModSubmissionPreviewDto>(
            HttpMethod.Post,
            "/api/submissions/inspect",
            new { url },
            authenticated: true,
            ct);

    public async Task<ForgeModSubmissionPreviewDto> UploadModPackageAsync(
        string filePath,
        string? fallbackUrl = null,
        CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(filePath);
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(fileContent, "file", Path.GetFileName(filePath));
        if (!string.IsNullOrWhiteSpace(fallbackUrl))
            form.Add(new StringContent(fallbackUrl.Trim()), "url");

        return await SendMultipartAsync<ForgeModSubmissionPreviewDto>(
            HttpMethod.Post,
            "/api/submissions/inspect/upload",
            form,
            ct);
    }

    public async Task<ForgeModSubmissionPreviewDto> UploadModSubmissionCoverAsync(
        string submissionId,
        string imagePath,
        CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(imagePath);
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessImageMime(imagePath));
        form.Add(fileContent, "file", Path.GetFileName(imagePath));

        return await SendMultipartAsync<ForgeModSubmissionPreviewDto>(
            HttpMethod.Post,
            $"/api/submissions/{Uri.EscapeDataString(submissionId)}/cover",
            form,
            ct);
    }

    public Task<ForgeModSubmissionPreviewDto> UpdateModSubmissionAsync(
        string submissionId,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeModSubmissionPreviewDto>(
            HttpMethod.Patch,
            $"/api/submissions/{Uri.EscapeDataString(submissionId)}",
            payload,
            authenticated: true,
            ct);

    public Task<ForgeModSubmissionDto> SubmitModSubmissionAsync(object payload, CancellationToken ct = default)
        => SendJsonAsync<ForgeModSubmissionDto>(HttpMethod.Post, "/api/submissions", payload, authenticated: true, ct);

    public Task<ForgeModSubmissionListDto> ListMyModSubmissionsAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeModSubmissionListDto>(HttpMethod.Get, "/api/submissions/mine", body: null, authenticated: true, ct);

    public Task<ForgeModSubmissionDto> GetModSubmissionAsync(string id, CancellationToken ct = default)
        => SendJsonAsync<ForgeModSubmissionDto>(
            HttpMethod.Get,
            $"/api/submissions/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    public Task WithdrawModSubmissionAsync(string id, CancellationToken ct = default)
        => SendEmptyAsync(
            HttpMethod.Delete,
            $"/api/submissions/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    // ------------------------------ Resource Submissions ------------------------------

    public Task<ForgeResourceConfigDto> GetResourceConfigAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceConfigDto>(
            HttpMethod.Get,
            "/api/resource-submissions/config",
            body: null,
            authenticated: true,
            ct);

    public Task<ForgeResourceSubmissionDto> InspectResourceUrlAsync(
        string resourceType,
        string url,
        bool? host,
        string? targetResourceId,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceSubmissionDto>(
            HttpMethod.Post,
            "/api/resource-submissions/inspect-url",
            new { resourceType, url, host, targetResourceId },
            authenticated: true,
            ct);

    public Task<ForgeResourceUploadSessionDto> InitResourceUploadAsync(
        string resourceType,
        string fileName,
        long totalSize,
        string sha256,
        int? chunkSize,
        string? targetResourceId,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceUploadSessionDto>(
            HttpMethod.Post,
            "/api/resource-submissions/uploads",
            new { resourceType, fileName, totalSize, sha256, chunkSize, targetResourceId },
            authenticated: true,
            ct);

    public async Task<ForgeResourceUploadSessionDto> UploadResourceChunkAsync(
        string uploadId,
        int index,
        byte[] chunkBytes,
        int count,
        string chunkSha256,
        CancellationToken ct = default)
    {
        using var req = CreateRequest(
            HttpMethod.Put,
            $"/api/resource-submissions/uploads/{Uri.EscapeDataString(uploadId)}/chunks/{index}",
            authenticated: true);
        req.Headers.TryAddWithoutValidation("X-Chunk-Sha256", chunkSha256);
        req.Content = new ByteArrayContent(chunkBytes, 0, count);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return await SendAndDeserializeAsync<ForgeResourceUploadSessionDto>(req, ct);
    }

    public Task<ForgeResourceSubmissionDto> CompleteResourceUploadAsync(
        string uploadId,
        string? targetResourceId,
        CancellationToken ct = default)
    {
        var path = $"/api/resource-submissions/uploads/{Uri.EscapeDataString(uploadId)}/complete";
        if (!string.IsNullOrWhiteSpace(targetResourceId))
            path += $"?targetResourceId={Uri.EscapeDataString(targetResourceId)}";
        return SendJsonAsync<ForgeResourceSubmissionDto>(HttpMethod.Post, path, body: null, authenticated: true, ct);
    }

    public Task<ForgeDeltaUploadSessionDto> InitDeltaUploadAsync(
        string resourceType,
        string fileName,
        string? targetResourceId,
        List<ForgeDeltaFileEntry> files,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeDeltaUploadSessionDto>(
            HttpMethod.Post,
            "/api/resource-submissions/uploads/delta",
            new { resourceType, fileName, targetResourceId, files },
            authenticated: true,
            ct);

    public async Task UploadDeltaFileAsync(
        string uploadId,
        string sha256,
        Stream contentStream,
        long length,
        CancellationToken ct = default)
    {
        using var req = CreateRequest(
            HttpMethod.Put,
            $"/api/resource-submissions/uploads/delta/{Uri.EscapeDataString(uploadId)}/files/{Uri.EscapeDataString(sha256)}",
            authenticated: true);
        req.Content = new StreamContent(contentStream);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        req.Content.Headers.ContentLength = length;
        await SendExpectSuccessAsync(req, ct);
    }

    public async Task UploadDeltaFileChunkAsync(
        string uploadId,
        string sha256,
        int index,
        byte[] chunkBytes,
        int count,
        string chunkSha256,
        CancellationToken ct = default)
    {
        using var req = CreateRequest(
            HttpMethod.Put,
            $"/api/resource-submissions/uploads/delta/{Uri.EscapeDataString(uploadId)}/files/{Uri.EscapeDataString(sha256)}/chunks/{index}",
            authenticated: true);
        req.Headers.TryAddWithoutValidation("X-Chunk-Sha256", chunkSha256);
        req.Content = new ByteArrayContent(chunkBytes, 0, count);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        await SendExpectSuccessAsync(req, ct);
    }

    public Task CommitDeltaFileChunksAsync(
        string uploadId,
        string sha256,
        int totalChunks,
        CancellationToken ct = default)
        => SendEmptyAsync(
            HttpMethod.Post,
            $"/api/resource-submissions/uploads/delta/{Uri.EscapeDataString(uploadId)}/files/{Uri.EscapeDataString(sha256)}/commit",
            new { totalChunks },
            authenticated: true,
            ct);

    public Task<ForgeResourceSubmissionDto> CompleteDeltaUploadAsync(
        string uploadId,
        string? targetResourceId,
        CancellationToken ct = default)
    {
        var path = $"/api/resource-submissions/uploads/delta/{Uri.EscapeDataString(uploadId)}/complete";
        if (!string.IsNullOrWhiteSpace(targetResourceId))
            path += $"?targetResourceId={Uri.EscapeDataString(targetResourceId)}";
        return SendJsonAsync<ForgeResourceSubmissionDto>(HttpMethod.Post, path, body: null, authenticated: true, ct);
    }

    public async Task<ForgeResourceSubmissionDto> UploadResourcePreviewAsync(
        string submissionId,
        string imagePath,
        string? caption = null,
        CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(imagePath);
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessImageMime(imagePath));
        form.Add(fileContent, "file", Path.GetFileName(imagePath));
        if (!string.IsNullOrWhiteSpace(caption))
            form.Add(new StringContent(caption), "caption");

        return await SendMultipartAsync<ForgeResourceSubmissionDto>(
            HttpMethod.Post,
            $"/api/resource-submissions/{Uri.EscapeDataString(submissionId)}/previews",
            form,
            ct);
    }

    public Task<ForgeResourceSubmissionDto> UpdateResourceSubmissionAsync(
        string submissionId,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceSubmissionDto>(
            HttpMethod.Patch,
            $"/api/resource-submissions/{Uri.EscapeDataString(submissionId)}",
            payload,
            authenticated: true,
            ct);

    public Task<ForgeResourceSubmissionDto> SubmitResourceSubmissionAsync(
        string submissionId,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceSubmissionDto>(
            HttpMethod.Post,
            $"/api/resource-submissions/{Uri.EscapeDataString(submissionId)}/submit",
            payload,
            authenticated: true,
            ct);

    public Task<ForgeResourceSubmissionListDto> ListMyResourceSubmissionsAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceSubmissionListDto>(
            HttpMethod.Get,
            "/api/resource-submissions/mine",
            body: null,
            authenticated: true,
            ct);

    public Task<ForgeResourceSubmissionDto> GetResourceSubmissionAsync(string id, CancellationToken ct = default)
        => SendJsonAsync<ForgeResourceSubmissionDto>(
            HttpMethod.Get,
            $"/api/resource-submissions/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    public Task WithdrawResourceSubmissionAsync(string id, CancellationToken ct = default)
        => SendEmptyAsync(
            HttpMethod.Delete,
            $"/api/resource-submissions/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    // ------------------------------ Author Works ------------------------------

    public Task<ForgeAuthorModListDto> ListAuthorModsAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorModListDto>(HttpMethod.Get, "/api/author/mods", body: null, authenticated: true, ct);

    public Task<ForgeAuthorModDetailDto> GetAuthorModAsync(string id, CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorModDetailDto>(
            HttpMethod.Get,
            $"/api/author/mods/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    public Task<ForgeAuthorModDetailDto> UpdateAuthorModAsync(string id, object payload, CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorModDetailDto>(
            HttpMethod.Patch,
            $"/api/author/mods/{Uri.EscapeDataString(id)}",
            payload,
            authenticated: true,
            ct);

    public Task<ForgeAuthorModDetailDto> UpdateAuthorModVersionAsync(
        string id,
        string version,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorModDetailDto>(
            HttpMethod.Patch,
            $"/api/author/mods/{Uri.EscapeDataString(id)}/versions/{Uri.EscapeDataString(version)}",
            payload,
            authenticated: true,
            ct);

    public async Task<ForgeAuthorModDetailDto> UploadAuthorModCoverAsync(
        string id,
        string imagePath,
        CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(imagePath);
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessImageMime(imagePath));
        form.Add(fileContent, "file", Path.GetFileName(imagePath));

        return await SendMultipartAsync<ForgeAuthorModDetailDto>(
            HttpMethod.Post,
            $"/api/author/mods/{Uri.EscapeDataString(id)}/cover",
            form,
            ct);
    }

    public Task<ForgeAuthorModDetailDto> SyncAuthorModDocsAsync(
        string id,
        string? version,
        bool overwrite,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorModDetailDto>(
            HttpMethod.Post,
            $"/api/author/mods/{Uri.EscapeDataString(id)}/docs",
            new { version = version ?? "", overwrite },
            authenticated: true,
            ct);

    public Task<ForgeAuthorResourceListDto> ListAuthorResourcesAsync(CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorResourceListDto>(
            HttpMethod.Get,
            "/api/author/resources",
            body: null,
            authenticated: true,
            ct);

    public Task<ForgeAuthorResourceDetailDto> GetAuthorResourceAsync(string id, CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorResourceDetailDto>(
            HttpMethod.Get,
            $"/api/author/resources/{Uri.EscapeDataString(id)}",
            body: null,
            authenticated: true,
            ct);

    public Task<ForgeAuthorResourceDetailDto> UpdateAuthorResourceAsync(
        string id,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorResourceDetailDto>(
            HttpMethod.Patch,
            $"/api/author/resources/{Uri.EscapeDataString(id)}",
            payload,
            authenticated: true,
            ct);

    public Task<ForgeAuthorResourceDetailDto> UpdateAuthorResourceVersionAsync(
        string id,
        string version,
        object payload,
        CancellationToken ct = default)
        => SendJsonAsync<ForgeAuthorResourceDetailDto>(
            HttpMethod.Patch,
            $"/api/author/resources/{Uri.EscapeDataString(id)}/versions/{Uri.EscapeDataString(version)}",
            payload,
            authenticated: true,
            ct);

    public async Task<ForgeAuthorResourceDetailDto> UploadAuthorResourcePreviewAsync(
        string id,
        string imagePath,
        string? caption,
        bool setAsCover,
        CancellationToken ct = default)
    {
        await using var fileStream = File.OpenRead(imagePath);
        using var form = new MultipartFormDataContent();
        using var fileContent = new StreamContent(fileStream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessImageMime(imagePath));
        form.Add(fileContent, "file", Path.GetFileName(imagePath));
        if (!string.IsNullOrWhiteSpace(caption))
            form.Add(new StringContent(caption), "caption");
        form.Add(new StringContent(setAsCover ? "true" : "false"), "setAsCover");

        return await SendMultipartAsync<ForgeAuthorResourceDetailDto>(
            HttpMethod.Post,
            $"/api/author/resources/{Uri.EscapeDataString(id)}/previews",
            form,
            ct);
    }

    // ------------------------------ HTTP Core ------------------------------

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativePath, bool authenticated)
    {
        var req = new HttpRequestMessage(method, BaseUrl + relativePath);
        if (authenticated && !string.IsNullOrWhiteSpace(BearerToken))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", BearerToken);
        return req;
    }

    private async Task<T> SendJsonAsync<T>(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken ct)
    {
        using var req = CreateRequest(method, relativePath, authenticated);
        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        return await SendAndDeserializeAsync<T>(req, ct);
    }

    private async Task<T> SendMultipartAsync<T>(
        HttpMethod method,
        string relativePath,
        MultipartFormDataContent form,
        CancellationToken ct)
    {
        using var req = CreateRequest(method, relativePath, authenticated: true);
        req.Content = form;
        return await SendAndDeserializeAsync<T>(req, ct);
    }

    private async Task SendEmptyAsync(
        HttpMethod method,
        string relativePath,
        object? body,
        bool authenticated,
        CancellationToken ct)
    {
        using var req = CreateRequest(method, relativePath, authenticated);
        if (body is not null)
        {
            var json = JsonSerializer.Serialize(body, JsonOptions);
            req.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }
        await SendExpectSuccessAsync(req, ct);
    }

    private async Task<T> SendAndDeserializeAsync<T>(HttpRequestMessage req, CancellationToken ct)
    {
        _logger.LogDebug("Forge API {Method} {Path}", req.Method.Method, req.RequestUri?.AbsolutePath);
        using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw await ParseApiExceptionAsync(response, ct);

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, ct);
        if (result is null)
            throw new ForgeApiException((int)response.StatusCode, "服务端返回了空的 JSON 响应。");
        return result;
    }

    private async Task SendExpectSuccessAsync(HttpRequestMessage req, CancellationToken ct)
    {
        _logger.LogDebug("Forge API {Method} {Path}", req.Method.Method, req.RequestUri?.AbsolutePath);
        using var response = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
            throw await ParseApiExceptionAsync(response, ct);
    }

    private static async Task<ForgeApiException> ParseApiExceptionAsync(
        HttpResponseMessage response,
        CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var text = "";
        try
        {
            text = await response.Content.ReadAsStringAsync(ct);
        }
        catch { }

        int? retryAfter = null;
        if (response.Headers.RetryAfter?.Delta is { } delta)
            retryAfter = Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds));

        string errorCode = "";
        string message = $"Forge API 返回错误 HTTP {status}";
        string? requiredScope = null;
        string? grantedScope = null;
        int? interval = null;

        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (root.TryGetProperty("error", out var errEl) && errEl.ValueKind == JsonValueKind.String)
                        errorCode = errEl.GetString() ?? "";
                    if (string.IsNullOrEmpty(errorCode) && root.TryGetProperty("code", out var codeEl) && codeEl.ValueKind == JsonValueKind.String)
                        errorCode = codeEl.GetString() ?? "";

                    if (root.TryGetProperty("detail", out var detailEl) && detailEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(detailEl.GetString()))
                        message = detailEl.GetString()!;
                    else if (root.TryGetProperty("errorDescription", out var descEl) && descEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(descEl.GetString()))
                        message = descEl.GetString()!;
                    else if (root.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(titleEl.GetString()))
                        message = titleEl.GetString()!;

                    if (root.TryGetProperty("requiredScope", out var reqSc) && reqSc.ValueKind == JsonValueKind.String)
                        requiredScope = reqSc.GetString();
                    if (root.TryGetProperty("grantedScope", out var grSc) && grSc.ValueKind == JsonValueKind.String)
                        grantedScope = grSc.GetString();
                    if (root.TryGetProperty("interval", out var ivEl) && ivEl.TryGetInt32(out var iv))
                        interval = iv;
                }
            }
            catch
            {
                if (text.Length < 400) message = $"{message}: {text.Trim()}";
            }
        }

        if (status == (int)HttpStatusCode.Unauthorized && string.IsNullOrWhiteSpace(errorCode))
            errorCode = "unauthorized";

        return new ForgeApiException(status, message, errorCode, requiredScope, grantedScope, retryAfter, interval);
    }

    private static string GuessImageMime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "application/octet-stream"
    };
}
