using System.Globalization;
using Tally.Core.Models;
using Tally.Core.Schema;
using Tally.Core.Vdf;

namespace Tally.Core.Library;

/// <summary>
/// Discovers installed and owned/known Steam games strictly from local Valve VDF/ACF manifests,
/// appcache/librarycache directories, and cached stat schemas, then enriches real names via Steam metadata.
/// </summary>
public sealed class SteamLibraryScanner
{
    private static readonly HashSet<uint> RedistributableAppIds =
    [
        228980,   // Steamworks Common Redistributables
        1070560,  // Steam Linux Runtime
        1391110,  // Steam Linux Runtime - Soldier
        1493710,  // Proton Experimental
        1628350,  // Steam Linux Runtime - Sniper
        1826330,  // Steam Deck / Proton helper
        2348590,  // Proton EasyAntiCheat Runtime
    ];

    public IReadOnlyList<SteamGame> Scan(
        SteamInstallation installation,
        IReadOnlyDictionary<uint, SteamAppMetadata>? cachedMetadata = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(installation);
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(installation.InstallPath) || !Directory.Exists(installation.InstallPath))
        {
            return [];
        }

        var games = new Dictionary<uint, MutableGame>();

        // 1. Collect library root directories from libraryfolders.vdf
        var libraryRoots = DiscoverLibraryRoots(installation.InstallPath);

        // 2. Parse appmanifest_*.acf in every library root (installed games)
        foreach (string libraryRoot in libraryRoots)
        {
            ct.ThrowIfCancellationRequested();
            string? steamAppsDir = ResolveSteamAppsDirectory(libraryRoot);
            if (steamAppsDir is null)
            {
                continue;
            }

            foreach (string manifestPath in EnumerateFilesSafe(steamAppsDir, "appmanifest_*.acf"))
            {
                ct.ThrowIfCancellationRequested();
                TryMergeManifest(manifestPath, steamAppsDir, games);
            }
        }

        // 3. Parse localconfig.vdf to discover played apps & enrich playtime/last played
        foreach (string localConfigPath in FindLocalConfigPaths(installation.InstallPath, installation.ActiveUserId))
        {
            ct.ThrowIfCancellationRequested();
            TryMergeLocalConfig(localConfigPath, games);
        }

        // 4. Scan appcache/librarycache/<appId> folders (covers all owned games shown in Steam Library)
        string libraryCacheDir = Path.Combine(installation.InstallPath, "appcache", "librarycache");
        if (Directory.Exists(libraryCacheDir))
        {
            foreach (string dir in EnumerateDirectoriesSafe(libraryCacheDir))
            {
                ct.ThrowIfCancellationRequested();
                string folderName = Path.GetFileName(dir);
                if (!uint.TryParse(folderName, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) ||
                    appId == 0 ||
                    RedistributableAppIds.Contains(appId))
                {
                    continue;
                }

                if (!games.ContainsKey(appId))
                {
                    games[appId] = new MutableGame(appId)
                    {
                        Name = $"App {appId}",
                        HasPlaceholderName = true,
                    };
                }
            }
        }

        // 5. Check cached binary schemas for HasLocalSchema flag and fallback game names
        string statsDir = Path.Combine(installation.InstallPath, "appcache", "stats");
        if (Directory.Exists(statsDir))
        {
            foreach (string schemaPath in EnumerateFilesSafe(statsDir, "UserGameStatsSchema_*.bin"))
            {
                ct.ThrowIfCancellationRequested();
                if (!TryParseSchemaAppId(Path.GetFileName(schemaPath), out uint appId) || RedistributableAppIds.Contains(appId))
                {
                    continue;
                }

                // A cached official name wins in MergeMetadata. Avoid reading the binary just to discard its name.
                bool hasName = cachedMetadata?.TryGetValue(appId, out var cached) == true && !string.IsNullOrWhiteSpace(cached.Name);
                if (games.TryGetValue(appId, out var existing))
                {
                    existing.HasLocalSchema = true;
                    if (existing.HasPlaceholderName && !hasName)
                    {
                        string? schemaName = UserGameStatsSchemaParser.TryExtractGameName(schemaPath, appId);
                        if (!string.IsNullOrWhiteSpace(schemaName))
                        {
                            existing.Name = schemaName;
                            existing.HasPlaceholderName = false;
                        }
                    }
                }
                else
                {
                    string? schemaName = hasName ? null : UserGameStatsSchemaParser.TryExtractGameName(schemaPath, appId);
                    games[appId] = new MutableGame(appId)
                    {
                        Name = string.IsNullOrWhiteSpace(schemaName) ? $"App {appId}" : schemaName,
                        HasPlaceholderName = string.IsNullOrWhiteSpace(schemaName),
                        HasLocalSchema = true,
                    };
                }
            }
        }

        var initial = games.Values
            .Select(g => new SteamGame(
                AppId: g.AppId,
                Name: g.Name,
                IsInstalled: g.IsInstalled,
                InstallPath: g.InstallPath,
                LastPlayedUtc: g.LastPlayedUtc,
                PlaytimeMinutes: g.PlaytimeMinutes,
                SizeOnDiskBytes: g.SizeOnDiskBytes,
                HasLocalSchema: g.HasLocalSchema))
            .ToList();

        return cachedMetadata is { Count: > 0 }
            ? MergeMetadata(initial, cachedMetadata)
            : SortGames(initial);
    }

    /// <summary>
    /// Enriches discovered games with official Steam names, app types, ownership flags, and CDN artwork paths.
    /// </summary>
    public static IReadOnlyList<SteamGame> MergeMetadata(
        IReadOnlyList<SteamGame> games,
        IReadOnlyDictionary<uint, SteamAppMetadata> metadata)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentNullException.ThrowIfNull(metadata);

        var enriched = new List<SteamGame>(games.Count);
        foreach (var game in games)
        {
            if (metadata.TryGetValue(game.AppId, out var meta))
            {
                string resolvedName = !string.IsNullOrWhiteSpace(meta.Name)
                    ? meta.Name.Trim()
                    : game.Name;

                string appType = !string.IsNullOrWhiteSpace(meta.AppType)
                    ? meta.AppType.Trim().ToLowerInvariant()
                    : game.AppType;

                enriched.Add(game with
                {
                    Name = resolvedName,
                    AppType = appType,
                    IsOwned = game.IsInstalled || meta.IsOwned,
                    HeaderImageAsset = meta.HeaderImageAsset ?? game.HeaderImageAsset,
                    CapsuleImageAsset = meta.CapsuleImageAsset ?? game.CapsuleImageAsset,
                    LogoHash = meta.LogoHash ?? game.LogoHash,
                });
            }
            else
            {
                enriched.Add(game);
            }
        }

        return SortGames(enriched);
    }

    private static IReadOnlyList<SteamGame> SortGames(IEnumerable<SteamGame> games) =>
        games
            .OrderByDescending(g => g.IsInstalled)
            .ThenByDescending(g => g.LastPlayedUtc ?? DateTimeOffset.MinValue)
            .ThenByDescending(g => g.PlaytimeMinutes)
            .ThenBy(g => g.Name.StartsWith("App ", StringComparison.Ordinal))
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.AppId)
            .ToList();

    public static IReadOnlyList<string> DiscoverLibraryRoots(string steamInstallPath)
    {
        var seen = new HashSet<string>(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>();

        void AddRoot(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return;
            }
            try
            {
                string full = Path.GetFullPath(candidate.Trim());
                string normalized = Path.TrimEndingDirectorySeparator(full);
                if (seen.Add(normalized))
                {
                    roots.Add(normalized);
                }
            }
            catch
            {
                // Ignore malformed library path entries without dropping valid roots.
            }
        }

        AddRoot(steamInstallPath);

        string? steamAppsDir = ResolveSteamAppsDirectory(steamInstallPath);
        string libraryFoldersPath = steamAppsDir is not null
            ? Path.Combine(steamAppsDir, "libraryfolders.vdf")
            : Path.Combine(steamInstallPath, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(libraryFoldersPath))
        {
            return roots;
        }

        try
        {
            var root = TextVdfParser.ParseFile(libraryFoldersPath);
            var section = root.GetChild("libraryfolders") ?? root.Children.FirstOrDefault(c => c.IsSection);
            if (section is null)
            {
                return roots;
            }

            foreach (var child in section.Children)
            {
                if (child.IsSection)
                {
                    AddRoot(child.GetChild("path")?.Value);
                }
                else if (int.TryParse(child.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) &&
                         !string.IsNullOrWhiteSpace(child.Value))
                {
                    AddRoot(child.Value);
                }
            }
        }
        catch
        {
            // Keep primary Steam install path even if libraryfolders.vdf is malformed.
        }

        return roots;
    }

    internal static string? ResolveSteamAppsDirectory(string libraryRoot)
    {
        string lower = Path.Combine(libraryRoot, "steamapps");
        if (Directory.Exists(lower))
        {
            return lower;
        }

        string camel = Path.Combine(libraryRoot, "SteamApps");
        if (Directory.Exists(camel))
        {
            return camel;
        }

        return null;
    }

    private static void TryMergeManifest(string manifestPath, string steamAppsDir, Dictionary<uint, MutableGame> games)
    {
        try
        {
            var root = TextVdfParser.ParseFile(manifestPath);
            var appState = root.GetChild("AppState") ?? root.Children.FirstOrDefault(c => c.IsSection);
            if (appState is null)
            {
                return;
            }

            if (!uint.TryParse(appState.GetChild("appid")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) ||
                appId == 0 ||
                RedistributableAppIds.Contains(appId))
            {
                return;
            }

            string name = appState.GetChild("name")?.Value?.Trim() ?? string.Empty;
            string? installDir = appState.GetChild("installdir")?.Value?.Trim();
            string? fullInstallPath = !string.IsNullOrWhiteSpace(installDir)
                ? Path.Combine(steamAppsDir, "common", installDir)
                : null;

            DateTimeOffset? lastPlayed = TryParseUnixTimestamp(appState.GetChild("LastPlayed")?.Value);
            long.TryParse(appState.GetChild("SizeOnDisk")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long sizeBytes);

            if (!games.TryGetValue(appId, out var entry))
            {
                entry = new MutableGame(appId);
                games[appId] = entry;
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                entry.Name = name;
                entry.HasPlaceholderName = false;
            }
            else if (string.IsNullOrWhiteSpace(entry.Name))
            {
                entry.Name = $"App {appId}";
                entry.HasPlaceholderName = true;
            }

            entry.IsInstalled = true;
            entry.InstallPath = fullInstallPath;
            entry.SizeOnDiskBytes = Math.Max(entry.SizeOnDiskBytes, sizeBytes);
            if (lastPlayed is not null && (entry.LastPlayedUtc is null || lastPlayed > entry.LastPlayedUtc))
            {
                entry.LastPlayedUtc = lastPlayed;
            }
        }
        catch
        {
            // Ignore individual corrupt ACF files so the rest of the library still loads.
        }
    }

    private static IReadOnlyList<string> FindLocalConfigPaths(string steamInstallPath, uint activeUserId)
    {
        string userDataDir = Path.Combine(steamInstallPath, "userdata");
        if (!Directory.Exists(userDataDir))
        {
            return [];
        }

        if (activeUserId > 0)
        {
            string activePath = Path.Combine(userDataDir, activeUserId.ToString(CultureInfo.InvariantCulture), "config", "localconfig.vdf");
            // Never substitute another account when the active profile has no local config yet.
            return File.Exists(activePath) ? [activePath] : [];
        }

        // When Steam is closed (activeUserId == 0), resolve the single most-recent local account from
        // config/loginusers.vdf instead of merging other Windows/Steam accounts' playtimes.
        foreach (uint accountId in ResolveLoginUsersAccountIds(steamInstallPath))
        {
            string loginUserConfig = Path.Combine(userDataDir, accountId.ToString(CultureInfo.InvariantCulture), "config", "localconfig.vdf");
            if (File.Exists(loginUserConfig))
            {
                return [loginUserConfig];
            }
        }

        // Final fallback: pick only the single most recently modified localconfig.vdf.
        string? latestConfig = null;
        DateTime latestWriteUtc = DateTime.MinValue;
        foreach (string userDir in EnumerateDirectoriesSafe(userDataDir))
        {
            string candidate = Path.Combine(userDir, "config", "localconfig.vdf");
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                DateTime writeUtc = File.GetLastWriteTimeUtc(candidate);
                if (latestConfig is null ||
                    writeUtc > latestWriteUtc ||
                    (writeUtc == latestWriteUtc && string.Compare(candidate, latestConfig, StringComparison.OrdinalIgnoreCase) < 0))
                {
                    latestWriteUtc = writeUtc;
                    latestConfig = candidate;
                }
            }
            catch
            {
                latestConfig ??= candidate;
            }
        }

        return latestConfig is not null ? [latestConfig] : [];
    }

    public static IReadOnlyList<uint> ResolveLoginUsersAccountIds(string steamInstallPath)
    {
        const ulong SteamId64Base = 76561197960265728UL;
        string loginUsersPath = Path.Combine(steamInstallPath, "config", "loginusers.vdf");
        if (!File.Exists(loginUsersPath))
        {
            return [];
        }

        try
        {
            var root = TextVdfParser.ParseFile(loginUsersPath);
            var usersNode = root.GetChild("users") ?? root.Children.FirstOrDefault(c => c.IsSection);
            if (usersNode is null)
            {
                return [];
            }

            var candidates = new List<(uint AccountId, bool MostRecent, long Timestamp, bool AutoLogin)>();
            foreach (var userNode in usersNode.Children)
            {
                if (!userNode.IsSection ||
                    !ulong.TryParse(userNode.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong steamId64) ||
                    steamId64 <= SteamId64Base)
                {
                    continue;
                }

                ulong diff = steamId64 - SteamId64Base;
                if (diff > uint.MaxValue)
                {
                    continue;
                }

                bool mostRecent = string.Equals(userNode.GetChild("MostRecent")?.Value?.Trim(), "1", StringComparison.Ordinal);
                bool autoLogin = string.Equals(userNode.GetChild("AutoLogin")?.Value?.Trim(), "1", StringComparison.Ordinal);
                long.TryParse(userNode.GetChild("Timestamp")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long timestamp);

                candidates.Add(((uint)diff, mostRecent, timestamp, autoLogin));
            }

            return candidates
                .OrderByDescending(c => c.MostRecent)
                .ThenByDescending(c => c.Timestamp)
                .ThenByDescending(c => c.AutoLogin)
                .ThenBy(c => c.AccountId)
                .Select(c => c.AccountId)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static void TryMergeLocalConfig(string localConfigPath, Dictionary<uint, MutableGame> games)
    {
        try
        {
            var root = TextVdfParser.ParseFile(localConfigPath);
            var appsNode = root.FindByPath("UserLocalConfigStore", "Software", "Valve", "Steam", "apps")
                ?? root.FindByPath("Software", "Valve", "Steam", "apps");
            if (appsNode is null)
            {
                return;
            }

            foreach (var appNode in appsNode.Children)
            {
                if (!appNode.IsSection ||
                    !uint.TryParse(appNode.Name, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint appId) ||
                    appId == 0 ||
                    RedistributableAppIds.Contains(appId))
                {
                    continue;
                }

                DateTimeOffset? lastPlayed = TryParseUnixTimestamp(appNode.GetChild("LastPlayed")?.Value);
                int.TryParse(appNode.GetChild("Playtime")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int onlineMinutes);
                int.TryParse(appNode.GetChild("PlaytimeDisconnected")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int offlineMinutes);
                int.TryParse(appNode.GetChild("Playtime2wks")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int recentMinutes);

                long combined = (long)Math.Max(0, onlineMinutes) + Math.Max(0, offlineMinutes);
                int totalOnlineOffline = combined > int.MaxValue ? int.MaxValue : (int)combined;
                int playtime = Math.Max(totalOnlineOffline, Math.Max(0, recentMinutes));

                if (lastPlayed is null && playtime <= 0 && !games.ContainsKey(appId))
                {
                    continue;
                }

                if (!games.TryGetValue(appId, out var entry))
                {
                    entry = new MutableGame(appId)
                    {
                        Name = $"App {appId}",
                        HasPlaceholderName = true,
                    };
                    games[appId] = entry;
                }

                entry.PlaytimeMinutes = Math.Max(entry.PlaytimeMinutes, playtime);
                if (lastPlayed is not null && (entry.LastPlayedUtc is null || lastPlayed > entry.LastPlayedUtc))
                {
                    entry.LastPlayedUtc = lastPlayed;
                }
            }
        }
        catch
        {
            // Ignore unreadable or corrupt localconfig.vdf gracefully.
        }
    }

    private static bool TryParseSchemaAppId(string fileName, out uint appId)
    {
        const string prefix = "UserGameStatsSchema_";
        const string suffix = ".bin";
        appId = 0;

        if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            !fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> digits = fileName.AsSpan(prefix.Length, fileName.Length - prefix.Length - suffix.Length);
        return uint.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out appId) && appId > 0;
    }

    private static DateTimeOffset? TryParseUnixTimestamp(string? raw)
    {
        const long maxUnixSeconds = 253_402_300_799L; // 9999-12-31T23:59:59Z
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds) &&
            seconds > 0 &&
            seconds <= maxUnixSeconds)
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds);
        }
        return null;
    }

    private static IEnumerable<string> EnumerateFilesSafe(string directory, string pattern)
    {
        try
        {
            return Directory.EnumerateFiles(directory, pattern, new EnumerationOptions
            {
                MatchCasing = MatchCasing.CaseInsensitive,
                AttributesToSkip = 0,
            }).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static IEnumerable<string> EnumerateDirectoriesSafe(string directory)
    {
        try
        {
            return Directory.EnumerateDirectories(directory).ToList();
        }
        catch
        {
            return [];
        }
    }

    private sealed class MutableGame(uint appId)
    {
        public uint AppId { get; } = appId;
        public string Name { get; set; } = string.Empty;
        public bool HasPlaceholderName { get; set; } = true;
        public bool IsInstalled { get; set; }
        public string? InstallPath { get; set; }
        public DateTimeOffset? LastPlayedUtc { get; set; }
        public int PlaytimeMinutes { get; set; }
        public long SizeOnDiskBytes { get; set; }
        public bool HasLocalSchema { get; set; }
    }
}
