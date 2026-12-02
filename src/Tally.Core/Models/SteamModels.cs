namespace Tally.Core.Models;

/// <summary>
/// Represents a discovered local Steam installation on disk.
/// </summary>
public sealed record SteamInstallation(
    string InstallPath,
    string? ClientDllPath,
    string? ExecutablePath,
    uint ActiveUserId);

/// <summary>
/// Live Steam client process and connection status.
/// </summary>
public sealed record SteamClientStatus(
    bool IsInstalled,
    bool IsRunning,
    int? ProcessId,
    uint ActiveUserId,
    string? InstallPath)
{
    public string StatusText =>
        !IsInstalled ? "Steam not found" :
        !IsRunning ? "Steam offline" :
        ActiveUserId > 0 ? $"Steam Online" : $"Steam Running";
}

/// <summary>
/// Official app metadata resolved locally from Steam's ISteamApps001/008 interfaces (with appId = 0).
/// </summary>
public sealed record SteamAppMetadata(
    uint AppId,
    string? Name,
    string? AppType,
    bool IsOwned,
    string? HeaderImageAsset,
    string? CapsuleImageAsset,
    string? LogoHash);

/// <summary>
/// A Steam game discovered from local manifests, library config, librarycache, or manual AppID entry.
/// </summary>
public sealed record SteamGame(
    uint AppId,
    string Name,
    bool IsInstalled,
    string? InstallPath,
    DateTimeOffset? LastPlayedUtc,
    int PlaytimeMinutes,
    long SizeOnDiskBytes,
    bool HasLocalSchema,
    string AppType = "game",
    bool IsOwned = true,
    string? HeaderImageAsset = null,
    string? CapsuleImageAsset = null,
    string? LogoHash = null)
{
    public bool IsStandardGame =>
        string.IsNullOrWhiteSpace(AppType) ||
        string.Equals(AppType, "game", StringComparison.OrdinalIgnoreCase);
}
