using System.Net;
using System.Net.Http;
using Tally.Core.Services;
using Xunit;

namespace Tally.Tests.Services;

public sealed class LocalArtworkCacheServiceTests : IDisposable
{
    private readonly string _rootDir;

    public LocalArtworkCacheServiceTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyArtTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void DiskCache_MeasuresAndClearsOnlyCompletedTallyArtwork()
    {
        using var cache = new LocalArtworkCacheService(Path.Combine(_rootDir, "cache"));
        Assert.Equal(0, cache.GetDiskCacheSizeBytes());
        cache.ClearDiskCache();

        string headers = Directory.CreateDirectory(Path.Combine(cache.CacheDirectory, "headers")).FullName;
        string icons = Directory.CreateDirectory(Path.Combine(cache.CacheDirectory, "icons", "440")).FullName;
        string metadata = Path.Combine(cache.CacheDirectory, "app_metadata.json");
        string temp = Path.Combine(headers, "440.jpg.download.tmp");
        string steam = Directory.CreateDirectory(Path.Combine(_rootDir, "Steam", "appcache", "librarycache")).FullName;
        string original = Path.Combine(steam, "440_header.jpg");
        File.WriteAllBytes(original, [1]);
        File.WriteAllText(metadata, "{}");
        File.WriteAllBytes(temp, [1]);
        File.WriteAllBytes(Path.Combine(headers, "440.jpg"), [1, 2]);
        File.WriteAllBytes(Path.Combine(icons, "win.png"), [3, 4, 5]);

        Assert.Equal(5, cache.GetDiskCacheSizeBytes());
        cache.ClearDiskCache();
        Assert.Equal(0, cache.GetDiskCacheSizeBytes());
        Assert.False(Directory.Exists(icons));
        Assert.True(File.Exists(temp));
        Assert.Equal("{}", File.ReadAllText(metadata));
        Assert.Equal(original, cache.TryGetLocalHeaderPath(440, Path.Combine(_rootDir, "Steam")));
    }

    [Fact]
    public async Task GetAchievementIconPathAsync_ConcurrentRequests_DeduplicateViaStripedLocks()
    {
        byte[] pngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(pngBytes),
        });
        using var cache = new LocalArtworkCacheService(Path.Combine(_rootDir, "concurrent_cache"), handler);

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => cache.GetAchievementIconPathAsync(440, "badge.png")));

        Assert.All(results, path => Assert.NotNull(path));
        Assert.Equal(1, handler.RequestCount);
        Assert.Equal(pngBytes, await File.ReadAllBytesAsync(results[0]!));
    }

    [Fact]
    public async Task GetGameHeaderPathAsync_PrefersLocalSteamLibraryCacheBeforeHttp()
    {
        string steamDir = Path.Combine(_rootDir, "Steam");
        string cacheDir = Path.Combine(_rootDir, "TallyCache");
        string libCache = Path.Combine(steamDir, "appcache", "librarycache");
        Directory.CreateDirectory(libCache);
        byte[] expectedBytes = [0xFF, 0xD8, 0xFF, 0xE0];
        await File.WriteAllBytesAsync(Path.Combine(libCache, "440_header.jpg"), expectedBytes);

        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var service = new LocalArtworkCacheService(cacheDir, handler);

        string? result = await service.GetGameHeaderPathAsync(440, steamDir);
        Assert.NotNull(result);
        Assert.True(File.Exists(result));
        Assert.Equal(0, handler.RequestCount);
        Assert.Equal(expectedBytes, await File.ReadAllBytesAsync(result!));
    }

    [Fact]
    public void TryGetLocalHeaderPath_ResolvesPerAppLibraryCacheInPlaceWithoutCopying()
    {
        string steamDir = Path.Combine(_rootDir, "SteamModern");
        string cacheDir = Path.Combine(_rootDir, "TallyCacheModern");
        string appCache = Path.Combine(steamDir, "appcache", "librarycache", "730");
        Directory.CreateDirectory(appCache);
        string expectedFile = Path.Combine(appCache, "header.jpg");
        File.WriteAllBytes(expectedFile, [0xFF, 0xD8, 0xFF, 0xE0]);

        using var service = new LocalArtworkCacheService(cacheDir);
        string? localPath = service.TryGetLocalHeaderPath(730, steamDir);

        Assert.Equal(expectedFile, localPath);
        Assert.False(Directory.Exists(Path.Combine(cacheDir, "headers")));
    }

    [Fact]
    public void TryGetLocalHeaderPath_ResolvesNestedHashedSubdirectoriesInPlace_AndRejectsTraversal()
    {
        string steamDir = Path.Combine(_rootDir, "SteamNested");
        string cacheDir = Path.Combine(_rootDir, "TallyCacheNested");

        // Case 1: Exact hashed headerImageAsset (like CS2 730)
        string cs2NestedDir = Path.Combine(steamDir, "appcache", "librarycache", "730", "162664aa5da85f418105350c5d67ca565f6c3713");
        Directory.CreateDirectory(cs2NestedDir);
        string cs2Header = Path.Combine(cs2NestedDir, "header.jpg");
        File.WriteAllBytes(cs2Header, [0xFF, 0xD8, 0xFF, 0xE0]);

        // Case 2: Nested library_header.jpg without headerImageAsset hint (like Dota 2 570)
        string dotaNestedDir = Path.Combine(steamDir, "appcache", "librarycache", "570", "28eb58fc342d94bf8655812ce01a8a6527a5f453");
        Directory.CreateDirectory(dotaNestedDir);
        string dotaHeader = Path.Combine(dotaNestedDir, "library_header.jpg");
        File.WriteAllBytes(dotaHeader, [0xFF, 0xD8, 0xFF, 0xE0]);

        // Secret file outside app directory for traversal test
        string outsideFile = Path.Combine(steamDir, "appcache", "secret.jpg");
        File.WriteAllBytes(outsideFile, [0xFF, 0xD8, 0xFF, 0xE0]);

        using var service = new LocalArtworkCacheService(cacheDir);

        Assert.Equal(cs2Header, service.TryGetLocalHeaderPath(730, steamDir, "162664aa5da85f418105350c5d67ca565f6c3713/header.jpg"));
        Assert.Equal(dotaHeader, service.TryGetLocalHeaderPath(570, steamDir));
        Assert.Null(service.TryGetLocalHeaderPath(999999, steamDir, "../../secret.jpg"));
    }

    [Fact]
    public async Task GetGameHeaderPathAsync_UsesModernHashedCdnAssetPathFirst()
    {
        string cacheDir = Path.Combine(_rootDir, "TallyCacheHashed");
        var requestedUrls = new List<string>();
        byte[] jpegBytes = [0xFF, 0xD8, 0xFF, 0xE1];

        var handler = new StubHttpHandler(req =>
        {
            string url = req.RequestUri!.ToString();
            requestedUrls.Add(url);
            if (url.Contains("162664aa5da85f418105350c5d67ca565f6c3713/header.jpg", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(jpegBytes),
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var service = new LocalArtworkCacheService(cacheDir, handler);
        string? path = await service.GetGameHeaderPathAsync(
            730,
            steamInstallPath: null,
            headerImageAsset: "162664aa5da85f418105350c5d67ca565f6c3713/header.jpg");

        Assert.NotNull(path);
        Assert.True(File.Exists(path));
        Assert.Single(requestedUrls);
        Assert.Contains("162664aa5da85f418105350c5d67ca565f6c3713/header.jpg", requestedUrls[0]);
    }

    [Fact]
    public async Task GetGameHeaderPathAsync_RejectsNonImageHtmlPayloadWithoutPoisoningCache()
    {
        string cacheDir = Path.Combine(_rootDir, "TallyCacheHtml");
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<html><body>Captive Portal</body></html>"),
        });

        using var service = new LocalArtworkCacheService(cacheDir, handler);
        string? path = await service.GetGameHeaderPathAsync(440, steamInstallPath: null);

        Assert.Null(path);
        Assert.False(File.Exists(Path.Combine(cacheDir, "headers", "440.jpg")));
    }

    [Fact]
    public async Task GetAchievementIconPathAsync_SanitizesFilenameAndCachesFromHttp()
    {
        string cacheDir = Path.Combine(_rootDir, "TallyCache");
        byte[] pngHeader = [0x89, 0x50, 0x4E, 0x47];
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(pngHeader),
        });

        using var service = new LocalArtworkCacheService(cacheDir, handler);

        string? path1 = await service.GetAchievementIconPathAsync(440, "../../evil_hash");
        string? path2 = await service.GetAchievementIconPathAsync(440, "evil_hash.jpg");

        Assert.NotNull(path1);
        Assert.Equal(path1, path2);
        Assert.StartsWith(Path.GetFullPath(cacheDir), Path.GetFullPath(path1!), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, handler.RequestCount);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            return Task.FromResult(responder(request));
        }
    }

    [Fact]
    public void ClearDiskCache_DoesNotPruneDirectoriesThroughLinkedCacheRoot()
    {
        var target = Directory.CreateDirectory(Path.Combine(_rootDir, "other"));
        var empty = Directory.CreateDirectory(Path.Combine(target.FullName, "icons", "440"));
        string link = Path.Combine(_rootDir, "cache-link");
        try
        {
            Directory.CreateSymbolicLink(link, target.FullName);
        }
        catch (Exception ex) when (OperatingSystem.IsWindows() && ex is UnauthorizedAccessException or IOException)
        {
            // Windows can require Developer Mode for unprivileged symlinks.
            return;
        }
        using var cache = new LocalArtworkCacheService(link);
        cache.ClearDiskCache();
        Assert.True(Directory.Exists(empty.FullName));
    }

    [Fact]
    public async Task Dispose_DuringDownload_DoesNotDisposeTheLockUnderItsCaller()
    {
        var handler = new WaitingHandler();
        var cache = new LocalArtworkCacheService(_rootDir, handler);
        var pending = cache.GetAchievementIconPathAsync(440, "icon");
        await handler.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cache.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    private sealed class WaitingHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Started.SetResult();
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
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
