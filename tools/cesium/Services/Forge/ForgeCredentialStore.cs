#nullable enable
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Apcsm.Services.Forge;

/// <summary>
/// Persists per-host Forge PAT credentials. Uses Windows DPAPI (<see cref="ProtectedData"/>)
/// on Windows and <c>0600</c> file permissions on Linux/macOS. Environment variables
/// (<c>APCSM_FORGE_TOKEN</c> / <c>FORGE_TOKEN</c>) always take precedence for CI workflows.
/// </summary>
internal sealed class ForgeCredentialStore
{
    public const string DefaultHost = "https://forge.hiynet.com";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly string _configPath;
    private readonly ILogger<ForgeCredentialStore> _logger;

    public ForgeCredentialStore(ILogger<ForgeCredentialStore> logger, string? configDirectoryOverride = null)
    {
        _logger = logger;
        var dir = ResolveConfigDirectory(configDirectoryOverride);
        _configPath = Path.Combine(dir, "hosts.json");
    }

    public string ConfigPath => _configPath;

    public static string NormalizeHost(string? rawHost)
    {
        var text = (rawHost ?? "").Trim().TrimEnd('/');
        if (text.Length == 0) return DefaultHost;
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            var isLocal = text.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)
                          || text.StartsWith("127.0.0.1", StringComparison.Ordinal)
                          || text.StartsWith("[::1]", StringComparison.Ordinal);
            text = (isLocal ? "http://" : "https://") + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException($"无效的 Forge 服务地址：{rawHost}", nameof(rawHost));
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }

    public string ResolveDefaultHost(string? explicitHost = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitHost))
            return NormalizeHost(explicitHost);

        var envHost = Environment.GetEnvironmentVariable("APCSM_FORGE_HOST")
                      ?? Environment.GetEnvironmentVariable("FORGE_HOST");
        if (!string.IsNullOrWhiteSpace(envHost))
            return NormalizeHost(envHost);

        var doc = LoadDocument();
        return string.IsNullOrWhiteSpace(doc.DefaultHost)
            ? DefaultHost
            : NormalizeHost(doc.DefaultHost);
    }

    public ResolvedForgeCredential? Resolve(string? explicitHost = null, string? explicitToken = null)
    {
        var host = ResolveDefaultHost(explicitHost);

        if (!string.IsNullOrWhiteSpace(explicitToken))
            return new ResolvedForgeCredential(host, explicitToken.Trim(), "flag:--token", null);

        var apcsmEnv = Environment.GetEnvironmentVariable("APCSM_FORGE_TOKEN");
        if (!string.IsNullOrWhiteSpace(apcsmEnv))
            return new ResolvedForgeCredential(host, apcsmEnv.Trim(), "env:APCSM_FORGE_TOKEN", null);

        var forgeEnv = Environment.GetEnvironmentVariable("FORGE_TOKEN");
        if (!string.IsNullOrWhiteSpace(forgeEnv))
            return new ResolvedForgeCredential(host, forgeEnv.Trim(), "env:FORGE_TOKEN", null);

        var doc = LoadDocument();
        if (!doc.Hosts.TryGetValue(host, out var entry))
            return null;

        var token = UnprotectToken(entry);
        if (string.IsNullOrWhiteSpace(token))
            return null;

        var source = OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(entry.ProtectedTokenBase64)
            ? $"dpapi:{_configPath}"
            : $"file:{_configPath}";

        return new ResolvedForgeCredential(host, token, source, entry);
    }

    public void Save(
        string host,
        string plaintextToken,
        string scope,
        long tokenId,
        string tokenName,
        long publicUid,
        string displayName,
        string handle,
        DateTimeOffset? expiresAt,
        bool setAsDefault = true)
    {
        var normalized = NormalizeHost(host);
        var doc = LoadDocument();

        var entry = new ForgeHostCredential
        {
            Host = normalized,
            Scope = string.IsNullOrWhiteSpace(scope) ? "publish" : scope.Trim().ToLowerInvariant(),
            TokenId = tokenId,
            TokenName = tokenName ?? "",
            PublicUid = publicUid,
            DisplayName = displayName ?? "",
            Handle = handle ?? "",
            ExpiresAt = expiresAt,
            SavedAt = DateTimeOffset.UtcNow
        };

        if (OperatingSystem.IsWindows())
        {
            entry.ProtectedTokenBase64 = ProtectWindows(plaintextToken.Trim());
            entry.PlaintextToken = null;
        }
        else
        {
            entry.ProtectedTokenBase64 = null;
            entry.PlaintextToken = plaintextToken.Trim();
        }

        doc.Hosts[normalized] = entry;
        if (setAsDefault || string.IsNullOrWhiteSpace(doc.DefaultHost))
            doc.DefaultHost = normalized;

        WriteDocument(doc);
        _logger.LogInformation("Saved Forge credentials for host={Host}, scope={Scope}", normalized, entry.Scope);
    }

    public bool Remove(string? explicitHost = null)
    {
        var host = ResolveDefaultHost(explicitHost);
        var doc = LoadDocument();
        var removed = doc.Hosts.Remove(host);
        if (removed)
        {
            if (string.Equals(doc.DefaultHost, host, StringComparison.OrdinalIgnoreCase))
                doc.DefaultHost = doc.Hosts.Keys.FirstOrDefault() ?? DefaultHost;
            WriteDocument(doc);
            _logger.LogInformation("Removed stored Forge credentials for host={Host}", host);
        }
        return removed;
    }

    public IReadOnlyDictionary<string, ForgeHostCredential> ListStoredHosts()
        => LoadDocument().Hosts;

    private ForgeCredentialsDocument LoadDocument()
    {
        try
        {
            if (!File.Exists(_configPath))
                return new ForgeCredentialsDocument();

            var text = File.ReadAllText(_configPath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text))
                return new ForgeCredentialsDocument();

            var parsed = JsonSerializer.Deserialize<ForgeCredentialsDocument>(text, JsonOptions);
            if (parsed is null)
                return new ForgeCredentialsDocument();

            parsed.Hosts = new Dictionary<string, ForgeHostCredential>(
                parsed.Hosts ?? new Dictionary<string, ForgeHostCredential>(),
                StringComparer.OrdinalIgnoreCase);
            return parsed;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read Forge credentials file {Path}", _configPath);
            return new ForgeCredentialsDocument();
        }
    }

    private void WriteDocument(ForgeCredentialsDocument doc)
    {
        var dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(doc, JsonOptions);
        var tmp = _configPath + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));

        if (!OperatingSystem.IsWindows())
        {
            TryChmod0600(tmp);
        }

        File.Move(tmp, _configPath, overwrite: true);

        if (!OperatingSystem.IsWindows())
        {
            TryChmod0600(_configPath);
        }
    }

    private string? UnprotectToken(ForgeHostCredential entry)
    {
        if (OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(entry.ProtectedTokenBase64))
        {
            try
            {
                return UnprotectWindows(entry.ProtectedTokenBase64);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to decrypt Windows DPAPI token for host={Host}", entry.Host);
                return null;
            }
        }

        return string.IsNullOrWhiteSpace(entry.PlaintextToken) ? null : entry.PlaintextToken.Trim();
    }

    [SupportedOSPlatform("windows")]
    private static string ProtectWindows(string plaintext)
    {
        var bytes = Encoding.UTF8.GetBytes(plaintext);
        var cipher = ProtectedData.Protect(bytes, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(cipher);
    }

    [SupportedOSPlatform("windows")]
    private static string UnprotectWindows(string base64Cipher)
    {
        var cipher = Convert.FromBase64String(base64Cipher);
        var bytes = ProtectedData.Unprotect(cipher, optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes).Trim();
    }

    [UnsupportedOSPlatform("windows")]
    private static void TryChmod0600(string path)
    {
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            // Some mounted filesystems (e.g. DrvFs) may not support POSIX mode bits.
        }
    }

    private static string ResolveConfigDirectory(string? overrideDir)
    {
        if (!string.IsNullOrWhiteSpace(overrideDir))
            return Path.GetFullPath(overrideDir);

        var envDir = Environment.GetEnvironmentVariable("APCSM_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            return Path.GetFullPath(envDir);

        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(string.IsNullOrWhiteSpace(appData) ? Path.GetTempPath() : appData, "apcsm");
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdg))
            return Path.Combine(xdg, "apcsm");

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(string.IsNullOrWhiteSpace(home) ? Path.GetTempPath() : home, ".config", "apcsm");
    }
}
