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
