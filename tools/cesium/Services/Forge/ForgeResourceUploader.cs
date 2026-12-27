#nullable enable
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;

namespace Apcsm.Services.Forge;

/// <summary>
/// Uploads large resource ZIP packages to Forge using file-level delta deduplication
/// (falling back to 8 MiB chunked upload when disabled or unsupported) and polls
/// the server-side inspection queue until completion.
/// </summary>
internal sealed class ForgeResourceUploader(
    ForgeApiClient api,
    ILogger<ForgeResourceUploader> logger)
{
    public async Task<ForgeResourceSubmissionDto> UploadAndWaitInspectAsync(
        string zipPath,
        string resourceType,
        string? targetResourceId,
        bool useDelta,
        Action<string>? onProgress,
        CancellationToken ct = default)
    {
        if (!File.Exists(zipPath))
            throw new FileNotFoundException("找不到指定的资源压缩包。", zipPath);

        ForgeResourceSubmissionDto submission;
        if (useDelta)
        {
            try
            {
                submission = await UploadViaDeltaAsync(zipPath, resourceType, targetResourceId, onProgress, ct);
            }
            catch (ForgeApiException ex) when (ex.StatusCode is 404 or 405 or 501)
            {
                logger.LogWarning("Delta upload endpoint unavailable (HTTP {Status}), falling back to chunked upload", ex.StatusCode);
                onProgress?.Invoke("服务端未启用增量上传，回退到分片上传...");
                submission = await UploadViaChunksAsync(zipPath, resourceType, targetResourceId, onProgress, ct);
            }
        }
        else
        {
            submission = await UploadViaChunksAsync(zipPath, resourceType, targetResourceId, onProgress, ct);
        }

        return await WaitForInspectionAsync(submission.Id, onProgress, ct);
    }

    public async Task<ForgeResourceSubmissionDto> WaitForInspectionAsync(
        string submissionId,
        Action<string>? onProgress,
        CancellationToken ct = default)
    {
        string lastStage = "";
        for (var i = 0; i < 300; i++)
        {
            var current = await api.GetResourceSubmissionAsync(submissionId, ct);
            var stageText = $"{current.InspectStatus}: {current.InspectStage}";
            if (!string.Equals(stageText, lastStage, StringComparison.Ordinal))
            {
                lastStage = stageText;
                onProgress?.Invoke($"服务端校验中 [{current.InspectStatus}] {current.InspectStage}");
            }

            if (string.Equals(current.InspectStatus, "passed", StringComparison.OrdinalIgnoreCase))
                return current;

            if (string.Equals(current.InspectStatus, "failed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"资源包服务端校验未通过：{current.InspectError}");

            await Task.Delay(TimeSpan.FromSeconds(1.5), ct);
        }

        throw new TimeoutException($"等待资源包校验超时（submissionId={submissionId}）。");
    }

    private async Task<ForgeResourceSubmissionDto> UploadViaDeltaAsync(
        string zipPath,
        string resourceType,
        string? targetResourceId,
        Action<string>? onProgress,
        CancellationToken ct)
    {
        onProgress?.Invoke("正在扫描资源包内文件哈希以启用增量秒传...");
        var entries = new List<ForgeDeltaFileEntry>();
        var shaToEntryName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using (var archive = ZipFile.OpenRead(zipPath))
        {
            foreach (var entry in archive.Entries)
            {
                if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
                    continue;

                var normalizedPath = entry.FullName.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrWhiteSpace(normalizedPath)) continue;

                await using var stream = entry.Open();
                var hashBytes = await SHA256.HashDataAsync(stream, ct);
                var sha = Convert.ToHexStringLower(hashBytes);
                entries.Add(new ForgeDeltaFileEntry
                {
                    Path = normalizedPath,
                    Sha256 = sha,
                    Size = entry.Length
                });
                shaToEntryName.TryAdd(sha, entry.FullName);
            }
        }

        logger.LogInformation("Initiating delta upload: files={FileCount}, resourceType={Type}", entries.Count, resourceType);
        var session = await api.InitDeltaUploadAsync(
            resourceType,
            Path.GetFileName(zipPath),
            targetResourceId,
            entries,
            ct);

        if (session.InstantHit && !string.IsNullOrWhiteSpace(session.SubmissionId))
        {
            onProgress?.Invoke($"增量秒传命中全部 {session.TotalFiles} 个文件！");
            return await api.GetResourceSubmissionAsync(session.SubmissionId, ct);
        }

        onProgress?.Invoke(
            $"增量比对完成：复用 {session.ReusedFiles}/{session.TotalFiles} 个文件（省流 {FormatBytes(session.ReusedBytes)}），需上传 {session.MissingFileShas.Count} 个文件（{FormatBytes(session.MissingBytes)}）");

        var chunkSize = Math.Clamp(session.FileChunkSize > 0 ? session.FileChunkSize : 8 * 1024 * 1024, 128 * 1024, 32 * 1024 * 1024);

        using (var archive = ZipFile.OpenRead(zipPath))
        {
            var done = 0;
            foreach (var missingSha in session.MissingFileShas)
            {
                done++;
                if (!shaToEntryName.TryGetValue(missingSha, out var entryName))
                    throw new InvalidOperationException($"无法在压缩包内定位缺失文件哈希 {missingSha}。");

                var entry = archive.GetEntry(entryName)
                            ?? throw new InvalidOperationException($"无法读取压缩包条目：{entryName}");

                if (entry.Length <= chunkSize)
                {
                    await using var ms = new MemoryStream((int)Math.Min(entry.Length, chunkSize));
                    await using (var es = entry.Open())
                        await es.CopyToAsync(ms, ct);
                    ms.Position = 0;
                    await api.UploadDeltaFileAsync(session.UploadId, missingSha, ms, ms.Length, ct);
                }
                else
                {
                    var totalChunks = (int)Math.Ceiling(entry.Length / (double)chunkSize);
                    var buffer = new byte[chunkSize];
                    await using var es = entry.Open();
                    for (var idx = 0; idx < totalChunks; idx++)
                    {
                        var read = await ReadExactlyUpToAsync(es, buffer, chunkSize, ct);
                        var chunkSha = Convert.ToHexStringLower(SHA256.HashData(buffer.AsSpan(0, read)));
                        await api.UploadDeltaFileChunkAsync(session.UploadId, missingSha, idx, buffer, read, chunkSha, ct);
                    }
                    await api.CommitDeltaFileChunksAsync(session.UploadId, missingSha, totalChunks, ct);
                }

                onProgress?.Invoke($"已上传变动文件 {done}/{session.MissingFileShas.Count} ({entry.FullName})");
            }
        }

        onProgress?.Invoke("正在服务端合并组装资源包...");
        return await api.CompleteDeltaUploadAsync(session.UploadId, targetResourceId, ct);
    }

    private async Task<ForgeResourceSubmissionDto> UploadViaChunksAsync(
        string zipPath,
        string resourceType,
        string? targetResourceId,
        Action<string>? onProgress,
        CancellationToken ct)
    {
        var fi = new FileInfo(zipPath);
        onProgress?.Invoke($"正在计算整包 SHA-256 ({FormatBytes(fi.Length)})...");
        string zipSha;
        await using (var fs = File.OpenRead(zipPath))
        {
            zipSha = Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct));
        }

        var config = await api.GetResourceConfigAsync(ct);
        var preferredChunk = config.ChunkSizeBytes > 0 ? config.ChunkSizeBytes : 8 * 1024 * 1024;
        var session = await api.InitResourceUploadAsync(
            resourceType,
            fi.Name,
            fi.Length,
            zipSha,
            preferredChunk,
            targetResourceId,
            ct);

        if (session.InstantHit && !string.IsNullOrWhiteSpace(session.SubmissionId))
        {
            onProgress?.Invoke("整包秒传命中！");
            return await api.GetResourceSubmissionAsync(session.SubmissionId, ct);
        }

        var received = new HashSet<int>(session.ReceivedChunks);
        var chunkSize = session.ChunkSize > 0 ? session.ChunkSize : preferredChunk;
        var buffer = new byte[chunkSize];

        await using (var fs = File.OpenRead(zipPath))
        {
            for (var idx = 0; idx < session.TotalChunks; idx++)
            {
                if (received.Contains(idx)) continue;
                fs.Seek((long)idx * chunkSize, SeekOrigin.Begin);
                var read = await ReadExactlyUpToAsync(fs, buffer, chunkSize, ct);
                var chunkSha = Convert.ToHexStringLower(SHA256.HashData(buffer.AsSpan(0, read)));
                await api.UploadResourceChunkAsync(session.UploadId, idx, buffer, read, chunkSha, ct);
                onProgress?.Invoke($"分片上传进度：{idx + 1}/{session.TotalChunks}");
            }
        }

        onProgress?.Invoke("正在合并分片并入队校验...");
        return await api.CompleteResourceUploadAsync(session.UploadId, targetResourceId, ct);
    }

    private static async Task<int> ReadExactlyUpToAsync(Stream stream, byte[] buffer, int maxCount, CancellationToken ct)
    {
        var offset = 0;
        while (offset < maxCount)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(offset, maxCount - offset), ct);
            if (n == 0) break;
            offset += n;
        }
        return offset;
    }

    internal static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024.0):F1} MB";
        return $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB";
    }
}
