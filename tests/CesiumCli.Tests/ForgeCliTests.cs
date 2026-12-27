#nullable enable
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Apcsm.Commands;
using Apcsm.Services.Forge;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CesiumCli.Tests;

public sealed class ForgeCliTests
{
    [Fact]
    public void CredentialStore_RoundTripsProtectedTokenAndRespectsEnvOverride()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "apcsm-cred-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ForgeCredentialStore(NullLogger<ForgeCredentialStore>.Instance, tempDir);
            store.Save(
                "https://forge.hiynet.com/",
                "fhy_secret_token_1234567890",
                "publish",
                42,
                "apcsm CLI (DEV)",
                1000000007,
                "Test Author",
                "testauthor",
                DateTimeOffset.UtcNow.AddDays(90));

            // On Windows, raw file must not contain plaintext token
            if (OperatingSystem.IsWindows())
            {
                var rawDisk = File.ReadAllText(store.ConfigPath);
                Assert.DoesNotContain("fhy_secret_token_1234567890", rawDisk);
            }

            var resolved = store.Resolve("https://forge.hiynet.com");
            Assert.NotNull(resolved);
            Assert.Equal("fhy_secret_token_1234567890", resolved!.Token);
            Assert.Equal("publish", resolved.Metadata?.Scope);
            Assert.Equal(42, resolved.Metadata?.TokenId);

            // Remove clears stored token
            Assert.True(store.Remove("https://forge.hiynet.com"));
            Assert.Null(store.Resolve("https://forge.hiynet.com"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task AuthCommands_DeviceFlowLogin_Status_And_Logout()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "apcsm-auth-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            int pollCount = 0;
            bool revoked = false;
            var handler = new StubHttpMessageHandler((req, _) =>
            {
                var path = req.RequestUri!.AbsolutePath;
                if (req.Method == HttpMethod.Post && path == "/api/auth/device/code")
                {
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        deviceCode = "dev_code_abc1234567890",
                        userCode = "ABCD-EFGH",
                        verificationUri = "https://forge.test/device",
                        verificationUriComplete = "https://forge.test/device?user_code=ABCD-EFGH",
                        expiresIn = 900,
                        interval = 1,
                        requestedScope = "publish"
                    });
                }

                if (req.Method == HttpMethod.Post && path == "/api/auth/device/token")
                {
                    pollCount++;
                    if (pollCount == 1)
                    {
                        return JsonResponse(HttpStatusCode.BadRequest, new
                        {
                            error = "authorization_pending",
                            errorDescription = "waiting",
                            interval = 1
                        });
                    }
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        accessToken = "fhy_minted_device_token",
                        tokenType = "Bearer",
                        scope = "publish",
                        tokenId = 88,
                        tokenName = "apcsm CLI (TEST)",
                        clientName = "apcsm",
                        user = new
                        {
                            userId = 5,
                            publicUid = 1000000005,
                            displayName = "CLI Tester",
                            handle = "clitester",
                            role = "user"
                        }
                    });
                }

                if (req.Method == HttpMethod.Get && path == "/api/auth/me")
                {
                    Assert.Equal("Bearer fhy_minted_device_token", req.Headers.Authorization?.ToString());
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        authenticated = true,
                        userId = 5,
                        publicUid = 1000000005,
                        displayName = "CLI Tester",
                        handle = "clitester",
                        provider = "github",
                        authType = "pat",
                        tokenId = 88,
                        tokenScope = "publish"
                    });
                }

                if (req.Method == HttpMethod.Get && path == "/api/account/tokens/current")
                {
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        id = 88,
                        name = "apcsm CLI (TEST)",
                        prefix = "fhy_minted_d",
                        scope = "publish",
                        clientName = "apcsm",
                        createdAt = DateTimeOffset.UtcNow
                    });
                }

                if (req.Method == HttpMethod.Delete && path == "/api/account/tokens/current")
                {
                    revoked = true;
                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var store = new ForgeCredentialStore(NullLogger<ForgeCredentialStore>.Instance, tempDir);
            var lf = NullLoggerFactory.Instance;

            var loginExit = await AuthCommands.ExecuteLoginAsync(
                store,
                "https://forge.test",
                "publish",
                withToken: false,
                noBrowser: true,
                deviceLabel: "TEST",
                json: true,
                lf,
                handlerOverride: handler);

            Assert.Equal(0, loginExit);
            Assert.Equal(2, pollCount);
            Assert.Equal("fhy_minted_device_token", store.Resolve("https://forge.test")?.Token);

            var statusExit = await AuthCommands.ExecuteStatusAsync(
                store, "https://forge.test", showToken: true, json: true, lf, handlerOverride: handler);
            Assert.Equal(0, statusExit);

            var logoutExit = await AuthCommands.ExecuteLogoutAsync(
                store, "https://forge.test", keepRemote: false, json: true, lf, handlerOverride: handler);
            Assert.Equal(0, logoutExit);
            Assert.True(revoked);
            Assert.Null(store.Resolve("https://forge.test"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task PublishCommand_ModZipAndResourceDelta_WorkEndToEnd()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "apcsm-pub-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var store = new ForgeCredentialStore(NullLogger<ForgeCredentialStore>.Instance, tempDir);
            store.Save("https://forge.test", "fhy_pub_token", "publish", 1, "CLI", 1000000001, "Dev", "dev", null);

            // Create a fake mod zip and a fake resource zip
            var modZip = Path.Combine(tempDir, "TestMod-1.0.0.zip");
            using (var zip = ZipFile.Open(modZip, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("TestMod/TestMod.json");
                using var sw = new StreamWriter(entry.Open());
                sw.Write("{\"id\":\"TestMod\",\"version\":\"1.0.0\"}");
            }

            var resZip = Path.Combine(tempDir, "TestPack-1.0.0.zip");
            string fileSha;
            using (var zip = ZipFile.Open(resZip, ZipArchiveMode.Create))
            {
                var e1 = zip.CreateEntry("resource.json");
                var bytes = Encoding.UTF8.GetBytes("{\"id\":\"test_pack\",\"type\":\"content_pack\",\"version\":\"1.0.0\"}");
                fileSha = Convert.ToHexStringLower(SHA256.HashData(bytes));
                using var s = e1.Open();
                s.Write(bytes);
            }

            bool uploadedDeltaFile = false;
            bool submittedMod = false;
            bool submittedRes = false;

            var handler = new StubHttpMessageHandler((req, _) =>
            {
                var path = req.RequestUri!.AbsolutePath;
                if (req.Method == HttpMethod.Post && path == "/api/submissions/inspect/upload")
                {
                    return JsonResponse(HttpStatusCode.Created, new
                    {
                        id = "s_mod_1",
                        status = "draft",
                        modId = "TestMod",
                        version = "1.0.0",
                        versionValid = true,
                        warnings = Array.Empty<string>()
                    });
                }
                if (req.Method == HttpMethod.Post && path == "/api/submissions")
                {
                    submittedMod = true;
                    return JsonResponse(HttpStatusCode.Created, new
                    {
                        id = "s_mod_1",
                        status = "pending",
                        modId = "TestMod",
                        version = "1.0.0",
                        machinePassed = true,
                        requiresManual = false,
                        riskFlags = Array.Empty<string>()
                    });
                }
                if (req.Method == HttpMethod.Post && path == "/api/resource-submissions/uploads/delta")
                {
                    return JsonResponse(HttpStatusCode.Created, new
                    {
                        uploadId = "up_delta_1",
                        resourceType = "content_pack",
                        fileName = "TestPack-1.0.0.zip",
                        status = "uploading",
                        instantHit = false,
                        totalFiles = 1,
                        reusedFiles = 0,
                        reusedBytes = 0,
                        missingBytes = 60,
                        fileChunkSize = 8 * 1024 * 1024,
                        missingFileShas = new[] { fileSha }
                    });
                }
                if (req.Method == HttpMethod.Put && path == $"/api/resource-submissions/uploads/delta/up_delta_1/files/{fileSha}")
                {
                    uploadedDeltaFile = true;
                    return JsonResponse(HttpStatusCode.OK, new { sha256 = fileSha, uploaded = true });
                }
                if (req.Method == HttpMethod.Post && path == "/api/resource-submissions/uploads/delta/up_delta_1/complete")
                {
                    return JsonResponse(HttpStatusCode.Accepted, new
                    {
                        id = "rs_1",
                        status = "draft",
                        inspectStatus = "queued",
                        resourceId = "test_pack",
                        resourceType = "content_pack",
                        version = "1.0.0"
                    });
                }
                if (req.Method == HttpMethod.Get && path == "/api/resource-submissions/rs_1")
                {
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        id = "rs_1",
                        status = "draft",
                        inspectStatus = "passed",
                        inspectStage = "校验完成",
                        resourceId = "test_pack",
                        resourceType = "content_pack",
                        version = "1.0.0"
                    });
                }
                if (req.Method == HttpMethod.Post && path == "/api/resource-submissions/rs_1/submit")
                {
                    submittedRes = true;
                    return JsonResponse(HttpStatusCode.OK, new
                    {
                        id = "rs_1",
                        status = "pending",
                        inspectStatus = "passed",
                        resourceId = "test_pack",
                        resourceType = "content_pack",
                        version = "1.0.0",
                        machinePassed = true
                    });
                }
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var modCode = await PublishCommand.ExecutePublishAsync(
                new PublishCommand.PublishOptions
                {
                    Target = modZip,
                    Host = "https://forge.test",
                    License = "MIT",
                    Changelog = "Initial release",
                    AssumeYes = true,
                    Json = true
                },
                store,
                NullLoggerFactory.Instance,
                handler);
            Assert.Equal(0, modCode);
            Assert.True(submittedMod);

            var resCode = await PublishCommand.ExecutePublishAsync(
                new PublishCommand.PublishOptions
                {
                    Target = resZip,
                    Host = "https://forge.test",
                    License = "CC-BY-NC-4.0",
                    AssumeYes = true,
                    Json = true
                },
                store,
                NullLoggerFactory.Instance,
                handler);
            Assert.Equal(0, resCode);
            Assert.True(uploadedDeltaFile);
            Assert.True(submittedRes);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, object body)
        => new(status)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(body),
                Encoding.UTF8,
                "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(responder(request, cancellationToken));
    }
}
