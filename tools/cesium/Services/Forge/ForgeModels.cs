#nullable enable
using System.Text.Json.Serialization;

namespace Apcsm.Services.Forge;

/// <summary>Error raised by Forge HTTP endpoints (parsed from RFC 7807 ProblemDetails or RFC 8628 device errors).</summary>
internal sealed class ForgeApiException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public string? RequiredScope { get; }
    public string? GrantedScope { get; }
    public int? RetryAfterSeconds { get; }
    public int? IntervalSeconds { get; }

    public ForgeApiException(
        int statusCode,
        string message,
        string errorCode = "",
        string? requiredScope = null,
        string? grantedScope = null,
        int? retryAfterSeconds = null,
        int? intervalSeconds = null) : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        RequiredScope = requiredScope;
        GrantedScope = grantedScope;
        RetryAfterSeconds = retryAfterSeconds;
        IntervalSeconds = intervalSeconds;
    }
}

internal sealed class ForgeHostCredential
{
    public string Host { get; set; } = "";
    public string? ProtectedTokenBase64 { get; set; }
    public string? PlaintextToken { get; set; }
    public string Scope { get; set; } = "publish";
    public long TokenId { get; set; }
    public string TokenName { get; set; } = "";
    public long PublicUid { get; set; }
    public string DisplayName { get; set; } = "";
    public string Handle { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal sealed class ForgeCredentialsDocument
{
    public int SchemaVersion { get; set; } = 1;
    public string DefaultHost { get; set; } = ForgeCredentialStore.DefaultHost;
    public Dictionary<string, ForgeHostCredential> Hosts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed record ResolvedForgeCredential(
    string Host,
    string Token,
    string Source,
    ForgeHostCredential? Metadata);

// ------------------------------ Auth / Device Flow ------------------------------

internal sealed class ForgeDeviceCodeResponse
{
    public string DeviceCode { get; set; } = "";
    public string UserCode { get; set; } = "";
    public string VerificationUri { get; set; } = "";
    public string VerificationUriComplete { get; set; } = "";
    public int ExpiresIn { get; set; }
    public int Interval { get; set; } = 5;
    public string RequestedScope { get; set; } = "publish";
}

internal sealed class ForgeDeviceTokenUserDto
{
    public long UserId { get; set; }
    public long PublicUid { get; set; }
    public string DisplayName { get; set; } = "";
    public string Handle { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public string Role { get; set; } = "user";
}

internal sealed class ForgeDeviceTokenResponse
{
    public string AccessToken { get; set; } = "";
    public string TokenType { get; set; } = "Bearer";
    public string Scope { get; set; } = "publish";
    public long TokenId { get; set; }
    public string TokenName { get; set; } = "";
    public string ClientName { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
    public ForgeDeviceTokenUserDto User { get; set; } = new();
}

internal sealed class ForgeAuthMeDto
{
    public bool Authenticated { get; set; }
    public long UserId { get; set; }
    public long PublicUid { get; set; }
    public string Provider { get; set; } = "";
    public string ProviderLogin { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Handle { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
    public string Role { get; set; } = "user";
    public string Status { get; set; } = "active";
    public string AuthType { get; set; } = "";
    public long? TokenId { get; set; }
    public string? TokenScope { get; set; }
    public string? TokenClient { get; set; }
}

internal sealed class ForgeAuthorTokenDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Prefix { get; set; } = "";
    public string Scope { get; set; } = "full";
    public string ClientName { get; set; } = "web";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

// ------------------------------ Mod Submissions ------------------------------

internal sealed class ForgeModInspectionDto
{
    public string ModId { get; set; } = "";
    public string Version { get; set; } = "";
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string SdkVersion { get; set; } = "";
    public int Permissions { get; set; }
    public List<string> Platforms { get; set; } = [];
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string License { get; set; } = "";
    public string Readme { get; set; } = "";
}

internal sealed class ForgeModSubmissionPayloadDto
{
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Description { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string RepositoryUrl { get; set; } = "";
    public string License { get; set; } = "";
    public string LicenseText { get; set; } = "";
    public string Readme { get; set; } = "";
    public string Changelog { get; set; } = "";
    public string Author { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Note { get; set; } = "";
    public bool Host { get; set; }
    public bool UpdateMetadata { get; set; }
}

internal sealed class ForgeModSubmissionPreviewDto
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string SourceKind { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string ModId { get; set; } = "";
    public string Version { get; set; } = "";
    public long PackageSize { get; set; }
    public string PackageSha256 { get; set; } = "";
    public bool IsDll { get; set; }
    public bool IsUpdate { get; set; }
    public bool IsOwner { get; set; }
    public bool VersionValid { get; set; } = true;
    public string VersionMessage { get; set; } = "";
    public string? CoverUrl { get; set; }
    public ForgeModInspectionDto Inspection { get; set; } = new();
    public ForgeModSubmissionPayloadDto Prefill { get; set; } = new();
    public List<string> Warnings { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class ForgeModSubmissionDto
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string ModId { get; set; } = "";
    public string ModName { get; set; } = "";
    public string Version { get; set; } = "";
    public string SourceKind { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public long PackageSize { get; set; }
    public string PackageSha256 { get; set; } = "";
    public bool RequiresManual { get; set; }
    public bool MachinePassed { get; set; }
    public List<string> RiskFlags { get; set; } = [];
    public string ReviewNote { get; set; } = "";
    public string ReviewedBy { get; set; } = "";
    public DateTimeOffset? ReviewedAt { get; set; }
    public bool Hosted { get; set; }
    public bool Published { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class ForgeModSubmissionListDto
{
    public DateTimeOffset GeneratedAt { get; set; }
    public int Total { get; set; }
    public List<ForgeModSubmissionDto> Items { get; set; } = [];
}

// ------------------------------ Resource Submissions ------------------------------

internal sealed class ForgeResourceTypeDto
{
    public string Type { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public bool Enabled { get; set; }
    public long MaxPackageBytes { get; set; }
}

internal sealed class ForgeResourceConfigDto
{
    public long MaxPackageBytes { get; set; }
    public int ChunkSizeBytes { get; set; } = 8 * 1024 * 1024;
    public long AuthorQuotaBytes { get; set; }
    public long AuthorUsedBytes { get; set; }
    public List<ForgeResourceTypeDto> Types { get; set; } = [];
}

internal sealed class ForgeResourceUploadSessionDto
{
    public string UploadId { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public string FileName { get; set; } = "";
    public long TotalSize { get; set; }
    public int ChunkSize { get; set; }
    public int TotalChunks { get; set; }
    public List<int> ReceivedChunks { get; set; } = [];
    public string Status { get; set; } = "";
    public bool InstantHit { get; set; }
    public string SubmissionId { get; set; } = "";
}

internal sealed class ForgeDeltaFileEntry
{
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}

internal sealed class ForgeDeltaUploadSessionDto
{
    public string UploadId { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Status { get; set; } = "";
    public bool InstantHit { get; set; }
    public string SubmissionId { get; set; } = "";
    public int TotalFiles { get; set; }
    public int ReusedFiles { get; set; }
    public long ReusedBytes { get; set; }
    public long MissingBytes { get; set; }
    public int FileChunkSize { get; set; } = 8 * 1024 * 1024;
    public List<string> MissingFileShas { get; set; } = [];
}

internal sealed class ForgeResourceSubmissionDto
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public string InspectStatus { get; set; } = "";
    public string InspectStage { get; set; } = "";
    public string InspectError { get; set; } = "";
    public string ResourceId { get; set; } = "";
    public string ResourceType { get; set; } = "";
    public string ResourceName { get; set; } = "";
    public string Version { get; set; } = "";
    public string SourceKind { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public bool Hosted { get; set; }
    public long PackageSize { get; set; }
    public string PackageSha256 { get; set; } = "";
    public int FileCount { get; set; }
    public bool RequiresManual { get; set; }
    public bool MachinePassed { get; set; }
    public List<string> RiskFlags { get; set; } = [];
    public string ReviewNote { get; set; } = "";
    public bool IsUpdate { get; set; }
    public bool VersionValid { get; set; } = true;
    public bool Published { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class ForgeResourceSubmissionListDto
{
    public DateTimeOffset GeneratedAt { get; set; }
    public int Total { get; set; }
    public List<ForgeResourceSubmissionDto> Items { get; set; } = [];
}

// ------------------------------ Author Works ------------------------------

internal sealed class ForgeAuthorModSummaryDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Author { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string License { get; set; } = "";
    public bool Published { get; set; }
    public bool Featured { get; set; }
    public string LatestVersion { get; set; } = "";
    public int VersionCount { get; set; }
    public long Downloads { get; set; }
    public long Downloads7Days { get; set; }
    public long Downloads30Days { get; set; }
    public int CommentCount { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class ForgeAuthorModListDto
{
    public int Total { get; set; }
    public List<ForgeAuthorModSummaryDto> Items { get; set; } = [];
}

internal sealed class ForgeAuthorModVersionDto
{
    public string Version { get; set; } = "";
    public bool Hosted { get; set; }
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string SdkVersion { get; set; } = "";
    public int Permissions { get; set; }
    public List<string> Platforms { get; set; } = [];
    public string Changelog { get; set; } = "";
    public bool Yanked { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public long Downloads { get; set; }
}

internal sealed class ForgeAuthorModDetailDto
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string RepositoryUrl { get; set; } = "";
    public string License { get; set; } = "";
    public string Readme { get; set; } = "";
    public string? CoverUrl { get; set; }
    public bool Featured { get; set; }
    public bool Published { get; set; }
    public long Downloads { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<ForgeAuthorModVersionDto> Versions { get; set; } = [];
}

internal sealed class ForgeAuthorResourceSummaryDto
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string TypeName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Author { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string ContentRating { get; set; } = "";
    public string License { get; set; } = "";
    public bool Published { get; set; }
    public bool Featured { get; set; }
    public string LatestVersion { get; set; } = "";
    public int VersionCount { get; set; }
    public long Downloads { get; set; }
    public long Downloads7Days { get; set; }
    public long Downloads30Days { get; set; }
    public int CommentCount { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class ForgeAuthorResourceListDto
{
    public int Total { get; set; }
    public List<ForgeAuthorResourceSummaryDto> Items { get; set; } = [];
}

internal sealed class ForgeAuthorResourceVersionDto
{
    public string Version { get; set; } = "";
    public bool Hosted { get; set; }
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string GameVersion { get; set; } = "";
    public List<string> Platforms { get; set; } = [];
    public string Changelog { get; set; } = "";
    public bool Yanked { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public long Downloads { get; set; }
}

internal sealed class ForgeAuthorResourceDetailDto
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string TypeName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    public string Description { get; set; } = "";
    public string Author { get; set; } = "";
    public List<string> Tags { get; set; } = [];
    public string ContentRating { get; set; } = "";
    public string RepositoryUrl { get; set; } = "";
    public string License { get; set; } = "";
    public string Readme { get; set; } = "";
    public string? CoverUrl { get; set; }
    public bool Featured { get; set; }
    public bool Published { get; set; }
    public long Downloads { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public List<ForgeAuthorResourceVersionDto> Versions { get; set; } = [];
}
