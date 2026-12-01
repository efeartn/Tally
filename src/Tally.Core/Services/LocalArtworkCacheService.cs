using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http;
using Tally.Core.Abstractions;

namespace Tally.Core.Services;

/// <summary>
/// Fetches and caches Steam game header images and achievement icons under %LocalAppData%\Tally\cache.
/// </summary>
public sealed class LocalArtworkCacheService : IArtworkCacheService, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keyLocks = new(StringComparer.OrdinalIgnoreCase);

    public LocalArtworkCacheService(string? cacheDirectory = null, HttpMessageHandler? messageHandler = null)
    {
        CacheDirectory = string.IsNullOrWhiteSpace(cacheDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tally", "cache")
            : cacheDirectory;

        if (messageHandler is not null)
        {
            _httpClient = new HttpClient(messageHandler, disposeHandler: false);
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(8),
                MaxResponseContentBufferSize = 10 * 1024 * 1024,
            };
            string version = typeof(LocalArtworkCacheService).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"Tally/{version} (+https://github.com/efeartn/Tally)");
            _ownsHttpClient = true;
        }
    }

    public string CacheDirectory { get; }

    public async Task<string?> GetGameHeaderPathAsync(uint appId, string? steamInstallPath, CancellationToken ct = default)
    {
        if (appId == 0)
        {
            return null;
        }

        string appStr = appId.ToString(CultureInfo.InvariantCulture);
        string destPath = Path.Combine(CacheDirectory, "headers", $"{appStr}.jpg");
        if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
        {
            return destPath;
        }

        var keyLock = _keyLocks.GetOrAdd(destPath, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
            {
                return destPath;
            }

            // 1. Prefer Steam's already-downloaded local library cache when available
            if (!string.IsNullOrWhiteSpace(steamInstallPath))
            {
                string libCache = Path.Combine(steamInstallPath, "appcache", "librarycache");
                string[] localCandidates =
                [
                    Path.Combine(libCache, $"{appStr}_header.jpg"),
                    Path.Combine(libCache, appStr, "header.jpg"),
                ];

                foreach (string candidate in localCandidates)
                {
                    if (File.Exists(candidate) && new FileInfo(candidate).Length > 0)
                    {
                        EnsureDirectory(destPath);
                        File.Copy(candidate, destPath, overwrite: true);
                        return destPath;
                    }
                }
            }

            // 2. Fetch from Steam public static CDN (no credentials or API keys needed)
            string[] urls =
            [
                $"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appStr}/header.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appStr}/header.jpg",
            ];

            foreach (string url in urls)
            {
                if (await TryDownloadAtomicAsync(url, destPath, ct).ConfigureAwait(false))
                {
                    return destPath;
                }
            }

            return null;
        }
        finally
        {
            keyLock.Release();
        }
    }

    public async Task<string?> GetAchievementIconPathAsync(uint appId, string iconFileName, CancellationToken ct = default)
    {
        if (appId == 0 || string.IsNullOrWhiteSpace(iconFileName))
        {
            return null;
        }

        string safeName = Path.GetFileName(iconFileName.Trim());
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            safeName = safeName.Replace(invalid, '_');
        }
        safeName = safeName.Replace(':', '_');
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
        {
            return null;
        }

        if (!Path.HasExtension(safeName))
        {
            safeName += ".jpg";
        }

        string appStr = appId.ToString(CultureInfo.InvariantCulture);
        string destPath = Path.Combine(CacheDirectory, "icons", appStr, safeName);
        if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
        {
            return destPath;
        }

        var keyLock = _keyLocks.GetOrAdd(destPath, _ => new SemaphoreSlim(1, 1));
        await keyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (File.Exists(destPath) && new FileInfo(destPath).Length > 0)
            {
                return destPath;
            }

            string url = $"https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/{appStr}/{Uri.EscapeDataString(safeName)}";
            return await TryDownloadAtomicAsync(url, destPath, ct).ConfigureAwait(false) ? destPath : null;
        }
        finally
        {
            keyLock.Release();
        }
    }

    private async Task<bool> TryDownloadAtomicAsync(string url, string destinationPath, CancellationToken ct)
    {
        string tempPath = destinationPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var response = await _httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return false;
            }

            byte[] bytes = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            if (bytes.Length == 0)
            {
                return false;
            }

            EnsureDirectory(destinationPath);
            await File.WriteAllBytesAsync(tempPath, bytes, ct).ConfigureAwait(false);
            File.Move(tempPath, destinationPath, overwrite: true);
            return true;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(tempPath);
            throw;
        }
        catch
        {
            TryDeleteFile(tempPath);
            return false;
        }
    }

    private static void EnsureDirectory(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore cleanup errors for temp cache files.
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
        foreach (var sem in _keyLocks.Values)
        {
            sem.Dispose();
        }
        _keyLocks.Clear();
    }
}
