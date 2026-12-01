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
        !IsRunning ? "Steam not running" :
        ActiveUserId > 0 ? $"Steam Online (PID {ProcessId})" : $"Steam Running (PID {ProcessId})";
}

/// <summary>
/// A Steam game discovered from local manifests, library config, or manual AppID entry.
/// </summary>
public sealed record SteamGame(
    uint AppId,
    string Name,
    bool IsInstalled,
    string? InstallPath,
    DateTimeOffset? LastPlayedUtc,
    int PlaytimeMinutes,
    long SizeOnDiskBytes,
    bool HasLocalSchema);
