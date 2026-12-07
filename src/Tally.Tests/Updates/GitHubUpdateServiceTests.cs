using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using Tally.Core.Updates;
using Xunit;

namespace Tally.Tests.Updates;

public sealed class GitHubUpdateServiceTests : IDisposable
{
    private readonly string _rootDir;

    public GitHubUpdateServiceTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyUpdateTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Theory]
    [InlineData("v0.1.0", "v0.2.0", -1)]
    [InlineData("0.2.0", "v0.2.0", 0)]
    [InlineData("v1.0.0", "v1.0.0-beta.1", 1)]
    [InlineData("v0.2.1+abc123", "0.2.0", 1)]
    public void SemVer_CompareTo_OrdersCorrectly(string leftRaw, string rightRaw, int expectedSign)
    {
        Assert.True(SemVer.TryParse(leftRaw, out var left));
        Assert.True(SemVer.TryParse(rightRaw, out var right));
        Assert.Equal(expectedSign, Math.Sign(left.CompareTo(right)));
    }

    [Fact]
    public void DetectInstallKind_DistinguishesSetupPortableAppImageAndMacBundle()
    {
        string portableDir = Path.Combine(_rootDir, "portable");
        string setupDir = Path.Combine(_rootDir, "setup");
        string macBundleDir = Path.Combine(_rootDir, "Tally.app", "Contents", "MacOS");
        Directory.CreateDirectory(portableDir);
        Directory.CreateDirectory(setupDir);
        Directory.CreateDirectory(macBundleDir);
        File.WriteAllText(Path.Combine(setupDir, ".installed"), "setup");

        var winX64 = new UpdatePlatform("win", "x64");
        var linuxX64 = new UpdatePlatform("linux", "x64");
        var osxArm64 = new UpdatePlatform("osx", "arm64");

        Assert.Equal(TallyInstallKind.Portable, GitHubUpdateService.DetectInstallKind(portableDir, _ => null, winX64));
        Assert.Equal(TallyInstallKind.Setup, GitHubUpdateService.DetectInstallKind(setupDir, _ => null, winX64));
        Assert.Equal(TallyInstallKind.AppImage, GitHubUpdateService.DetectInstallKind(portableDir, k => k == "APPIMAGE" ? "/tmp/Tally.AppImage" : null, linuxX64));
        Assert.Equal(TallyInstallKind.Portable, GitHubUpdateService.DetectInstallKind(portableDir, _ => null, linuxX64));
        Assert.Equal(TallyInstallKind.MacAppBundle, GitHubUpdateService.DetectInstallKind(macBundleDir, _ => null, osxArm64));
    }

    [Fact]
    public async Task CheckForUpdateAsync_SelectsMatchingCrossPlatformAssets()
    {
        const string releaseJson = """
            {
              "tag_name": "v0.5.0",
              "html_url": "https://github.com/efeartn/Tally/releases/tag/v0.5.0",
              "body": "## Changes\n- Cross-platform Windows, macOS & Linux",
              "assets": [
                {
                  "name": "Tally-Setup-win-x64.exe",
                  "browser_download_url": "https://example.test/Tally-Setup-win-x64.exe",
                  "size": 32000000
                },
                {
                  "name": "Tally-Portable-win-x64.exe",
                  "browser_download_url": "https://example.test/Tally-Portable-win-x64.exe",
                  "size": 90000000
                },
                {
                  "name": "Tally-macOS-arm64.dmg",
                  "browser_download_url": "https://example.test/Tally-macOS-arm64.dmg",
                  "size": 85000000
                },
                {
                  "name": "Tally-macOS-x64.dmg",
                  "browser_download_url": "https://example.test/Tally-macOS-x64.dmg",
                  "size": 88000000
                },
                {
                  "name": "Tally-Linux-x64.AppImage",
                  "browser_download_url": "https://example.test/Tally-Linux-x64.AppImage",
                  "size": 92000000
                },
                {
                  "name": "Tally-Linux-x64.tar.gz",
                  "browser_download_url": "https://example.test/Tally-Linux-x64.tar.gz",
                  "size": 45000000
                },
                {
                  "name": "Tally-Linux-arm64.tar.gz",
                  "browser_download_url": "https://example.test/Tally-Linux-arm64.tar.gz",
                  "size": 44000000
                },
                {
                  "name": "SHA256SUMS.txt",
                  "browser_download_url": "https://example.test/SHA256SUMS.txt",
                  "size": 400
                }
              ]
            }
            """;

        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(releaseJson, Encoding.UTF8, "application/json"),
        });

        var winX64 = new UpdatePlatform("win", "x64");
        using var setupSvc = new GitHubUpdateService(TallyInstallKind.Setup, "https://example.test/latest", _rootDir, handler, winX64);
        var setupRes = await setupSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(setupRes.IsUpdateAvailable);
        Assert.Equal("Tally-Setup-win-x64.exe", setupRes.Update!.AssetName);
        Assert.Equal(TallyInstallKind.Setup, setupRes.Update.InstallKind);

        using var portableSvc = new GitHubUpdateService(TallyInstallKind.Portable, "https://example.test/latest", _rootDir, handler, winX64);
        var portableRes = await portableSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(portableRes.IsUpdateAvailable);
        Assert.Equal("Tally-Portable-win-x64.exe", portableRes.Update!.AssetName);

        using var macArmSvc = new GitHubUpdateService(TallyInstallKind.MacAppBundle, "https://example.test/latest", _rootDir, handler, new UpdatePlatform("osx", "arm64"));
        var macArmRes = await macArmSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(macArmRes.IsUpdateAvailable);
        Assert.Equal("Tally-macOS-arm64.dmg", macArmRes.Update!.AssetName);

        using var macX64Svc = new GitHubUpdateService(TallyInstallKind.MacAppBundle, "https://example.test/latest", _rootDir, handler, new UpdatePlatform("osx", "x64"));
        var macX64Res = await macX64Svc.CheckForUpdateAsync("v0.4.0");
        Assert.True(macX64Res.IsUpdateAvailable);
        Assert.Equal("Tally-macOS-x64.dmg", macX64Res.Update!.AssetName);

        using var linuxAppImageSvc = new GitHubUpdateService(TallyInstallKind.AppImage, "https://example.test/latest", _rootDir, handler, new UpdatePlatform("linux", "x64"));
        var linuxAppImageRes = await linuxAppImageSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(linuxAppImageRes.IsUpdateAvailable);
        Assert.Equal("Tally-Linux-x64.AppImage", linuxAppImageRes.Update!.AssetName);

        using var linuxTarSvc = new GitHubUpdateService(TallyInstallKind.Portable, "https://example.test/latest", _rootDir, handler, new UpdatePlatform("linux", "x64"));
        var linuxTarRes = await linuxTarSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(linuxTarRes.IsUpdateAvailable);
        Assert.Equal("Tally-Linux-x64.tar.gz", linuxTarRes.Update!.AssetName);

        using var linuxArmSvc = new GitHubUpdateService(TallyInstallKind.Portable, "https://example.test/latest", _rootDir, handler, new UpdatePlatform("linux", "arm64"));
        var linuxArmRes = await linuxArmSvc.CheckForUpdateAsync("v0.4.0");
        Assert.True(linuxArmRes.IsUpdateAvailable);
        Assert.Equal("Tally-Linux-arm64.tar.gz", linuxArmRes.Update!.AssetName);

        // Skipped version is suppressed unless ignoreSkipped = true
        var skippedRes = await portableSvc.CheckForUpdateAsync("v0.4.0", skippedTag: "v0.5.0", ignoreSkipped: false);
        Assert.False(skippedRes.IsUpdateAvailable);

        var forcedRes = await portableSvc.CheckForUpdateAsync("v0.4.0", skippedTag: "v0.5.0", ignoreSkipped: true);
        Assert.True(forcedRes.IsUpdateAvailable);

        // Up-to-date version returns no update
        var upToDate = await portableSvc.CheckForUpdateAsync("v0.5.0");
        Assert.False(upToDate.IsUpdateAvailable);
    }

    [Fact]
    public async Task DownloadAndVerifyUpdateAsync_VerifiesSha256AndRejectsTampering()
    {
        byte[] payloadBytes = Encoding.UTF8.GetBytes("TALLY_FAKE_EXECUTABLE_PAYLOAD_0.3.0");
        string goodHash = Convert.ToHexString(SHA256.HashData(payloadBytes)).ToLowerInvariant();
        string badHash = new string('0', 64);

        string currentSums = $"{goodHash}  Tally-Portable-win-x64.exe\n";
        var handler = new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            if (url.EndsWith("SHA256SUMS.txt", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(currentSums, Encoding.UTF8, "text/plain"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payloadBytes),
            };
        });

        using var svc = new GitHubUpdateService(TallyInstallKind.Portable, "https://example.test/latest", _rootDir, handler);
        var update = new UpdateInfo(
            LatestTag: "v0.3.0",
            CurrentVersion: "v0.2.0",
            ReleaseUrl: "https://github.com/efeartn/Tally/releases/tag/v0.3.0",
            ReleaseNotes: "Notes",
            AssetName: "Tally-Portable-win-x64.exe",
            DownloadUrl: "https://example.test/Tally-Portable-win-x64.exe",
            ChecksumsUrl: "https://example.test/SHA256SUMS.txt",
            AssetSizeBytes: payloadBytes.Length,
            InstallKind: TallyInstallKind.Portable);

        // 1. Matching SHA-256 succeeds and client remains reusable
        string downloaded = await svc.DownloadAndVerifyUpdateAsync(update);
        Assert.True(File.Exists(downloaded));
        Assert.Equal(payloadBytes, await File.ReadAllBytesAsync(downloaded));

        // 2. Mismatched SHA-256 throws InvalidDataException (also proving _httpClient was not prematurely disposed!)
        currentSums = $"{badHash}  Tally-Portable-win-x64.exe\n";
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndVerifyUpdateAsync(update));

        // 3. Missing SHA256SUMS.txt entry throws InvalidDataException
        currentSums = $"{goodHash}  OtherFile.exe\n";
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndVerifyUpdateAsync(update));

        // 4. Non-HTTPS URLs are strictly rejected
        var httpUpdate = update with { DownloadUrl = "http://example.test/Tally-Portable-win-x64.exe" };
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.DownloadAndVerifyUpdateAsync(httpUpdate));

        // 5. Traversal segments ("..") in tag/asset stay safely confined inside download root
        currentSums = $"{goodHash}  ..\n";
        var traversalUpdate = update with { LatestTag = "..", AssetName = ".." };
        string safePath = await svc.DownloadAndVerifyUpdateAsync(traversalUpdate);
        Assert.StartsWith(Path.GetFullPath(_rootDir), Path.GetFullPath(safePath), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_rootDir))
            {
                Directory.Delete(_rootDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup failure.
        }
    }
}
