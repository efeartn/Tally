using System.Buffers;
using System.Globalization;
using System.Net.Http;
using Tally.Core.Abstractions;
using Tally.Core.Settings;

namespace Tally.Core.Services;

/// <summary>
/// Resolves Steam header artwork in-place from local Steam librarycache first (zero network/disk duplication),
/// falling back to Steam public CDN (including modern hashed header/capsule paths) cached under Tally's cache directory.
/// </summary>
public sealed class LocalArtworkCacheService : IArtworkCacheService, IDisposable
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsLinux()
        ? StringComparer.Ordinal
        : StringComparer.OrdinalIgnoreCase;

    private static readonly StringComparison PathComparison = OperatingSystem.IsLinux()
        ? StringComparison.Ordinal
        : StringComparison.OrdinalIgnoreCase;

    private const int LockStripeCount = 64;

    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim[] _stripedLocks = Enumerable.Range(0, LockStripeCount)
        .Select(_ => new SemaphoreSlim(1, 1))
        .ToArray();

    private SemaphoreSlim GetStripeLock(string key) =>
        _stripedLocks[(uint)PathComparer.GetHashCode(key) % LockStripeCount];

    public LocalArtworkCacheService(string? cacheDirectory = null, HttpMessageHandler? messageHandler = null)
    {
        CacheDirectory = string.IsNullOrWhiteSpace(cacheDirectory)
            ? Path.Combine(AppDataPaths.GetTallyDataDirectory(), "cache")
            : cacheDirectory;

        _httpClient = messageHandler is null ? new HttpClient() : new HttpClient(messageHandler, disposeHandler: false);
        _httpClient.Timeout = TimeSpan.FromSeconds(8);
        _httpClient.MaxResponseContentBufferSize = MaxImageBytes;
        if (messageHandler is null)
        {
            string version = typeof(LocalArtworkCacheService).Assembly.GetName().Version?.ToString(3) ?? "0.8.0";
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"Tally/{version} (+https://github.com/efeartn/Tally)");
        }
    }

    public string CacheDirectory { get; }

    // Metadata shares the cache root. Skip links and active atomic downloads.
    private IEnumerable<FileInfo> EnumerateArtwork()
    {
        var root = new DirectoryInfo(CacheDirectory);
        if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            yield break;
        }

        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint,
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
        };
        foreach (string folder in new[] { "headers", "icons" })
        {
            var directory = new DirectoryInfo(Path.Combine(root.FullName, folder));
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            foreach (var file in directory.EnumerateFiles("*", options))
            {
                if (!file.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }
        }
    }

    public long GetDiskCacheSizeBytes() => EnumerateArtwork().Sum(TryGetFileLength);

    public void ClearDiskCache()
    {
        // Continue past locked files. The drawer remeasures and reports any remainder.
        foreach (var file in EnumerateArtwork())
        {
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file may still be in use by a reader.
            }
        }

        var root = new DirectoryInfo(CacheDirectory);
        if (root.Exists && !root.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            PruneEmptyDirectories(Path.Combine(root.FullName, "icons"));
        }
    }

    private static long TryGetFileLength(FileInfo file)
    {
        try
        {
            return file.Length;
        }
        catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static void PruneEmptyDirectories(string rootPath)
    {
        try
        {
            var root = new DirectoryInfo(rootPath);
            if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return;
            }

            var dirs = root.EnumerateDirectories("*", new EnumerationOptions
            {
                AttributesToSkip = FileAttributes.ReparsePoint,
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
            })
            .OrderByDescending(d => d.FullName.Length)
            .ToList();

            foreach (var dir in dirs)
            {
                try
                {
                    if (!dir.EnumerateFileSystemInfos().Any())
                    {
                        dir.Delete();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Skip non-empty or locked directories.
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore transient directory traversal errors.
        }
    }

    public string? TryGetLocalHeaderPath(uint appId, string? steamInstallPath, string? headerImageAsset = null)
    {
        if (appId == 0)
        {
            return null;
        }

        string appStr = appId.ToString(CultureInfo.InvariantCulture);

        // 1. Prefer Steam's already-cached local librarycache in-place (instant, zero disk duplication!)
        if (!string.IsNullOrWhiteSpace(steamInstallPath))
        {
            string libCache = Path.Combine(steamInstallPath, "appcache", "librarycache");
            string appLibCacheDir = Path.Combine(libCache, appStr);

            bool hasAppDirectory = Directory.Exists(appLibCacheDir);
            // 1a. Exact hashed subpath reported by Steam (e.g. "162664aa.../header.jpg")
            if (!string.IsNullOrWhiteSpace(headerImageAsset) && hasAppDirectory)
            {
                string? exactHashedPath = TryResolveSafeSubpath(appLibCacheDir, headerImageAsset);
                if (exactHashedPath is not null && TryIsNonEmptyFile(exactHashedPath))
                {
                    return exactHashedPath;
                }
            }

            // 1b. Flat local librarycache files
            string[] localCandidates = hasAppDirectory ?
            [
                Path.Combine(appLibCacheDir, "header.jpg"),
                Path.Combine(libCache, $"{appStr}_header.jpg"),
                Path.Combine(appLibCacheDir, "library_header.jpg"),
                Path.Combine(appLibCacheDir, "capsule_616x353.jpg"),
            ] : [Path.Combine(libCache, $"{appStr}_header.jpg")];

            foreach (string candidate in localCandidates)
            {
                if (TryIsNonEmptyFile(candidate))
                {
                    return candidate;
                }
            }

            // 1c. Immediate hashed subdirectories inside librarycache/<appId>/<hash>/{header,library_header}.jpg
            if (hasAppDirectory)
            {
                try
                {
                    foreach (string subDir in Directory.EnumerateDirectories(appLibCacheDir).Take(12))
                    {
                        string nestedHeader = Path.Combine(subDir, "header.jpg");
                        if (TryIsNonEmptyFile(nestedHeader))
                        {
                            return nestedHeader;
                        }

                        string nestedLibHeader = Path.Combine(subDir, "library_header.jpg");
                        if (TryIsNonEmptyFile(nestedLibHeader))
                        {
                            return nestedLibHeader;
                        }
                    }
                }
                catch
                {
                    // Ignore transient IO or permission errors on Steam cache directories.
                }
            }
        }

        // 2. Check Tally's own downloaded header cache
        string destPath = Path.Combine(CacheDirectory, "headers", $"{appStr}.jpg");
        if (TryIsNonEmptyFile(destPath))
        {
            return destPath;
        }

        return null;
    }

    private static string? TryResolveSafeSubpath(string baseDirectory, string relativeAsset)
    {
        try
        {
            string cleaned = relativeAsset.Trim()
                .TrimStart('/', '\\')
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            if (string.IsNullOrWhiteSpace(cleaned) || Path.IsPathRooted(cleaned))
            {
                return null;
            }

            string[] segments = cleaned.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
            if (segments.Any(s => s is "." or ".."))
            {
                return null;
            }

            string fullBase = Path.GetFullPath(baseDirectory);
            if (!fullBase.EndsWith(Path.DirectorySeparatorChar))
            {
                fullBase += Path.DirectorySeparatorChar;
            }

            string candidate = Path.GetFullPath(Path.Combine(fullBase, Path.Combine(segments)));
            return candidate.StartsWith(fullBase, PathComparison) ? candidate : null;
        }
        catch
        {
            return null;
        }
    }

    public async Task<string?> GetGameHeaderPathAsync(
        uint appId,
        string? steamInstallPath,
        string? headerImageAsset = null,
        string? capsuleImageAsset = null,
        CancellationToken ct = default)
    {
        if (appId == 0)
        {
            return null;
        }

        string? localExisting = TryGetLocalHeaderPath(appId, steamInstallPath, headerImageAsset);
        if (!string.IsNullOrEmpty(localExisting))
        {
            return localExisting;
        }

        string appStr = appId.ToString(CultureInfo.InvariantCulture);
        string destPath = Path.Combine(CacheDirectory, "headers", $"{appStr}.jpg");

        var keyLock = GetStripeLock(destPath);
        await keyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string? recheck = TryGetLocalHeaderPath(appId, steamInstallPath, headerImageAsset);
            if (!string.IsNullOrEmpty(recheck))
            {
                return recheck;
            }

            var urls = new List<string>(4);
            if (!string.IsNullOrWhiteSpace(headerImageAsset))
            {
                string cleanAsset = headerImageAsset.Trim().TrimStart('/');
                urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appStr}/{cleanAsset}");
            }
            if (!string.IsNullOrWhiteSpace(capsuleImageAsset))
            {
                string cleanAsset = capsuleImageAsset.Trim().TrimStart('/');
                urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appStr}/{cleanAsset}");
            }

            urls.Add($"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/{appStr}/header.jpg");
            urls.Add($"https://cdn.cloudflare.steamstatic.com/steam/apps/{appStr}/header.jpg");

            foreach (string url in urls.Distinct(StringComparer.OrdinalIgnoreCase))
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
        if (TryIsNonEmptyFile(destPath))
        {
            return destPath;
        }

        var keyLock = GetStripeLock(destPath);
        await keyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (TryIsNonEmptyFile(destPath))
            {
                return destPath;
            }

            string escapedName = Uri.EscapeDataString(safeName);
            string[] iconUrls =
            [
                $"https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/{appStr}/{escapedName}",
                $"https://shared.fastly.steamstatic.com/steamcommunity/public/images/apps/{appStr}/{escapedName}",
            ];

            foreach (string url in iconUrls)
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

    private const int MaxImageBytes = 10 * 1024 * 1024;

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

            if (response.Content.Headers.ContentLength is { } contentLength && contentLength > MaxImageBytes)
            {
                return false;
            }

            await using var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            int initialCapacity = response.Content.Headers.ContentLength is { } len && len > 0
                ? (int)Math.Clamp(len, 4096, 262144)
                : 32768;
            using var ms = new MemoryStream(initialCapacity);
            byte[] buffer = ArrayPool<byte>.Shared.Rent(16384);
            try
            {
                int total = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > MaxImageBytes)
                    {
                        return false;
                    }
                    ms.Write(buffer, 0, read);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            if (!ms.TryGetBuffer(out ArraySegment<byte> segment) || !LooksLikeSupportedImage(segment.AsSpan()))
            {
                return false;
            }

            EnsureDirectory(destinationPath);
            await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 16384, useAsync: true))
            {
                await fs.WriteAsync(segment.AsMemory(), ct).ConfigureAwait(false);
            }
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

    private static bool TryIsNonEmptyFile(string path)
    {
        try
        {
            return new FileInfo(path) is { Exists: true, Length: > 0 };
        }
        catch
        {
            return false;
        }
    }

    private static bool LooksLikeSupportedImage(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
        {
            return false;
        }

        // JPEG (FF D8), PNG (89 50 4E 47), GIF (47 49 46 38), WebP (RIFF....WEBP)
        if (data[0] == 0xFF && data[1] == 0xD8) return true;
        if (data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47) return true;
        if (data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46 && data[3] == 0x38) return true;
        if (data.Length >= 12 &&
            data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
            data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P')
        {
            return true;
        }

        return false;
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
        _httpClient.Dispose();
        // Pending downloads still release their stripe in finally. These managed-only locks
        // never expose AvailableWaitHandle and must not be disposed under active callers.
    }
}
