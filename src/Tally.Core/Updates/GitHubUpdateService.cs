using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Tally.Core.Updates;

public enum TallyInstallKind
{
    Portable,
    Setup,
}

public sealed record UpdateInfo(
    string LatestTag,
    string CurrentVersion,
    string ReleaseUrl,
    string ReleaseNotes,
    string AssetName,
    string DownloadUrl,
    string? ChecksumsUrl,
    long AssetSizeBytes,
    TallyInstallKind InstallKind);

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    UpdateInfo? Update,
    string Message);

public interface IUpdateService : IDisposable
{
    TallyInstallKind CurrentInstallKind { get; }

    Task<UpdateCheckResult> CheckForUpdateAsync(
        string currentVersion,
        string? skippedTag = null,
        bool ignoreSkipped = false,
        CancellationToken ct = default);

    Task<string> DownloadAndVerifyUpdateAsync(
        UpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken ct = default);
}

public interface IUpdateApplier
{
    bool LaunchUpdateAndPrepareExit(string verifiedPackagePath, TallyInstallKind installKind);
}

public readonly record struct SemVer(int Major, int Minor, int Patch, string? Prerelease) : IComparable<SemVer>
{
    public static bool TryParse(string? raw, out SemVer version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        string s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V'))
        {
            s = s[1..];
        }

        int plusIdx = s.IndexOf('+');
        if (plusIdx >= 0)
        {
            s = s[..plusIdx];
        }

        string? prerelease = null;
        int dashIdx = s.IndexOf('-');
        if (dashIdx >= 0)
        {
            prerelease = s[(dashIdx + 1)..];
            s = s[..dashIdx];
        }

        string[] parts = s.Split('.');
        if (parts.Length < 2 || parts.Length > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int major) || major < 0 ||
            !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int minor) || minor < 0)
        {
            return false;
        }

        int patch = 0;
        if (parts.Length >= 3 &&
            (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out patch) || patch < 0))
        {
            return false;
        }

        version = new SemVer(major, minor, patch, string.IsNullOrWhiteSpace(prerelease) ? null : prerelease);
        return true;
    }

    public int CompareTo(SemVer other)
    {
        int c = Major.CompareTo(other.Major);
        if (c != 0) return c;
        c = Minor.CompareTo(other.Minor);
        if (c != 0) return c;
        c = Patch.CompareTo(other.Patch);
        if (c != 0) return c;

        // Release version > prerelease version of same major.minor.patch
        if (Prerelease is null && other.Prerelease is null) return 0;
        if (Prerelease is null) return 1;
        if (other.Prerelease is null) return -1;
        return string.Compare(Prerelease, other.Prerelease, StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() =>
        Prerelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}

/// <summary>
/// Checks public GitHub Releases for newer Tally versions, selects Setup vs Portable asset automatically,
/// streams downloads with progress, and strictly verifies SHA-256 checksums against SHA256SUMS.txt.
/// </summary>
public sealed class GitHubUpdateService : IUpdateService
{
    public const string DefaultLatestReleaseApiUrl = "https://api.github.com/repos/efeartn/Tally/releases/latest";
    private const int MaxTextResponseBytes = 1024 * 1024; // 1 MB cap for JSON metadata and SHA256SUMS.txt

    private readonly HttpClient _httpClient;
    private readonly string _latestReleaseApiUrl;
    private readonly string _downloadRootDirectory;

    public GitHubUpdateService(
        TallyInstallKind? installKindOverride = null,
        string? latestReleaseApiUrl = null,
        string? downloadRootDirectory = null,
        HttpMessageHandler? messageHandler = null)
    {
        CurrentInstallKind = installKindOverride ?? DetectInstallKind();
        _latestReleaseApiUrl = string.IsNullOrWhiteSpace(latestReleaseApiUrl)
            ? DefaultLatestReleaseApiUrl
            : latestReleaseApiUrl;
        _downloadRootDirectory = string.IsNullOrWhiteSpace(downloadRootDirectory)
            ? Path.Combine(Path.GetTempPath(), "TallyUpdate")
            : downloadRootDirectory;

        _httpClient = messageHandler is not null
            ? new HttpClient(messageHandler, disposeHandler: false)
            : new HttpClient();
        _httpClient.Timeout = TimeSpan.FromMinutes(10);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Tally-Updater/0.2 (+https://github.com/efeartn/Tally)");
    }

    public TallyInstallKind CurrentInstallKind { get; }

    public static TallyInstallKind DetectInstallKind(string? baseDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        return File.Exists(Path.Combine(dir, ".installed"))
            ? TallyInstallKind.Setup
            : TallyInstallKind.Portable;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string currentVersion,
        string? skippedTag = null,
        bool ignoreSkipped = false,
        CancellationToken ct = default)
    {
        if (!SemVer.TryParse(currentVersion, out var currentSemVer))
        {
            return new UpdateCheckResult(false, null, "Could not parse current app version.");
        }

        using var metadataCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        metadataCts.CancelAfter(TimeSpan.FromSeconds(15));

        using var apiRequest = new HttpRequestMessage(HttpMethod.Get, _latestReleaseApiUrl);
        apiRequest.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await _httpClient.SendAsync(apiRequest, HttpCompletionOption.ResponseHeadersRead, metadataCts.Token)
            .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return new UpdateCheckResult(false, null, $"Update check returned HTTP {(int)response.StatusCode}.");
        }

        string json = await ReadBoundedStringAsync(response.Content, MaxTextResponseBytes, metadataCts.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        string releaseUrl = root.TryGetProperty("html_url", out var urlEl)
            ? urlEl.GetString() ?? "https://github.com/efeartn/Tally/releases"
            : "https://github.com/efeartn/Tally/releases";
        string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;

        if (!SemVer.TryParse(tagName, out var latestSemVer))
        {
            return new UpdateCheckResult(false, null, "Latest GitHub release tag is not a valid semantic version.");
        }

        if (latestSemVer.CompareTo(currentSemVer) <= 0)
        {
            return new UpdateCheckResult(false, null, $"You are up to date (v{currentSemVer}).");
        }

        if (!ignoreSkipped &&
            !string.IsNullOrWhiteSpace(skippedTag) &&
            string.Equals(skippedTag.Trim(), tagName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return new UpdateCheckResult(false, null, $"Version {tagName} was skipped.");
        }

        var assets = new List<(string Name, string DownloadUrl, long Size)>();
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assetsEl.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                string dl = asset.TryGetProperty("browser_download_url", out var dlEl) ? dlEl.GetString() ?? string.Empty : string.Empty;
                long size = asset.TryGetProperty("size", out var szEl) && szEl.TryGetInt64(out long parsedSize) ? parsedSize : 0;
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(dl))
                {
                    assets.Add((name, dl, size));
                }
            }
        }

        var selectedAsset = SelectMatchingAsset(assets, CurrentInstallKind);
        if (selectedAsset is null)
        {
            return new UpdateCheckResult(false, null, $"Release {tagName} has no compatible Windows x64 binary.");
        }

        string? checksumsUrl = assets
            .FirstOrDefault(a => string.Equals(a.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            .DownloadUrl;

        var info = new UpdateInfo(
            LatestTag: tagName,
            CurrentVersion: $"v{currentSemVer}",
            ReleaseUrl: releaseUrl,
            ReleaseNotes: body.Trim(),
            AssetName: selectedAsset.Value.Name,
            DownloadUrl: selectedAsset.Value.DownloadUrl,
            ChecksumsUrl: string.IsNullOrWhiteSpace(checksumsUrl) ? null : checksumsUrl,
            AssetSizeBytes: selectedAsset.Value.Size,
            InstallKind: CurrentInstallKind);

        return new UpdateCheckResult(true, info, $"Update {tagName} is available.");
    }

    public async Task<string> DownloadAndVerifyUpdateAsync(
        UpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(update);

        string safeTag = SanitizeSegment(update.LatestTag);
        string safeAsset = SanitizeSegment(update.AssetName);
        string fullRoot = EnsureTrailingSeparator(Path.GetFullPath(_downloadRootDirectory));
        string targetDir = Path.GetFullPath(Path.Combine(fullRoot, safeTag));
        string targetPath = Path.GetFullPath(Path.Combine(targetDir, safeAsset));
        if (!targetPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Refusing unsafe update destination path.");
        }

        Directory.CreateDirectory(targetDir);
        string tempPath = targetPath + ".download";

        try
        {
            if (string.IsNullOrWhiteSpace(update.ChecksumsUrl))
            {
                throw new InvalidDataException(
                    "Release is missing SHA256SUMS.txt. Refusing unverified auto-update; please download manually from GitHub Releases.");
            }

            ValidateHttpsUrl(update.DownloadUrl, "update download");
            ValidateHttpsUrl(update.ChecksumsUrl, "SHA256SUMS.txt");

            using var response = await _httpClient.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            long totalBytes = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;
            await using (var remoteStream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                byte[] buffer = new byte[81920];
                long downloaded = 0;
                int read;
                while ((read = await remoteStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    downloaded += read;
                    if (totalBytes > 0)
                    {
                        progress?.Report(Math.Clamp((double)downloaded / totalBytes * 100.0, 0, 100));
                    }
                }
            }

            using var checksumCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            checksumCts.CancelAfter(TimeSpan.FromSeconds(15));
            using var checksumResp = await _httpClient.GetAsync(update.ChecksumsUrl, HttpCompletionOption.ResponseHeadersRead, checksumCts.Token)
                .ConfigureAwait(false);
            checksumResp.EnsureSuccessStatusCode();
            string checksumText = await ReadBoundedStringAsync(checksumResp.Content, MaxTextResponseBytes, checksumCts.Token)
                .ConfigureAwait(false);
            var expectedHashes = ParseSha256Sums(checksumText);
            if (!expectedHashes.TryGetValue(update.AssetName, out string? expectedHash))
            {
                TryDelete(tempPath);
                throw new InvalidDataException(
                    $"SHA256SUMS.txt does not contain a checksum entry for {update.AssetName}.");
            }

            string actualHash = await ComputeSha256HexAsync(tempPath, ct).ConfigureAwait(false);
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(tempPath);
                throw new InvalidDataException(
                    $"SHA-256 verification failed for {update.AssetName} (expected {expectedHash}, got {actualHash}).");
            }

            File.Move(tempPath, targetPath, overwrite: true);
            progress?.Report(100.0);
            return targetPath;
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public static Dictionary<string, string> ParseSha256Sums(string content)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(content))
        {
            return result;
        }

        foreach (string rawLine in content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();
            int firstSpace = line.IndexOfAny([' ', '\t']);
            if (firstSpace <= 0)
            {
                continue;
            }

            string hash = line[..firstSpace].Trim();
            string fileName = line[firstSpace..].Trim().TrimStart('*');
            if (hash.Length == 64 && !string.IsNullOrWhiteSpace(fileName))
            {
                result[Path.GetFileName(fileName)] = hash.ToLowerInvariant();
            }
        }

        return result;
    }

    private static (string Name, string DownloadUrl, long Size)? SelectMatchingAsset(
        List<(string Name, string DownloadUrl, long Size)> assets,
        TallyInstallKind kind)
    {
        if (kind == TallyInstallKind.Setup)
        {
            var exact = assets.FirstOrDefault(a =>
                a.Name.Contains("setup", StringComparison.OrdinalIgnoreCase) &&
                a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            return string.IsNullOrEmpty(exact.Name) ? null : exact;
        }

        var portable = assets.FirstOrDefault(a =>
            a.Name.Contains("portable", StringComparison.OrdinalIgnoreCase) &&
            a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrEmpty(portable.Name))
        {
            return portable;
        }

        var legacy = assets.FirstOrDefault(a =>
            string.Equals(a.Name, "Tally.exe", StringComparison.OrdinalIgnoreCase));
        return string.IsNullOrEmpty(legacy.Name) ? null : legacy;
    }

    private static async Task<string> ComputeSha256HexAsync(string path, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        byte[] hashBytes = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static string SanitizeSegment(string value)
    {
        string clean = Path.GetFileName(value.Trim());
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            clean = clean.Replace(c, '_');
        }
        clean = clean.Replace(':', '_');
        return string.IsNullOrWhiteSpace(clean) || clean is "." or ".." ? "update" : clean;
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    private static void ValidateHttpsUrl(string url, string label)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Refusing non-HTTPS {label} URL.");
        }
    }

    private static async Task<string> ReadBoundedStringAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        byte[] buffer = new byte[8192];
        int total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidDataException($"Response exceeded maximum allowed size of {maxBytes} bytes.");
            }
            ms.Write(buffer, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static void TryDelete(string path)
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
            // Ignore cleanup failure.
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
