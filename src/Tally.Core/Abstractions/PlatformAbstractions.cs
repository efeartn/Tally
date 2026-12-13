using Tally.Core.Models;

namespace Tally.Core.Abstractions;

/// <summary>
/// Platform-isolated locator for discovering the local Steam installation and running client status.
/// </summary>
public interface ISteamLocator
{
    SteamInstallation? LocateInstallation();
    SteamClientStatus GetClientStatus();
}

/// <summary>
/// Platform-isolated native bridge communicating with the local Steam client for a single AppID (or 0 for metadata).
/// </summary>
public interface ISteamClientBridge : IDisposable
{
    bool Initialize(uint appId);
    ulong GetSteamId();
    string GetCurrentGameLanguage();
    string? GetAppName(uint appId);
    string? GetAppData(uint appId, string key);
    bool IsSubscribedApp(uint appId);
    Task<bool> RequestUserStatsAsync(CancellationToken ct = default);
    bool GetAchievementAndUnlockTime(string apiName, out bool isAchieved, out uint unlockTime);
    bool SetAchievement(string apiName);
    bool ClearAchievement(string apiName);
    bool GetStatInt(string apiName, out int value);
    bool SetStatInt(string apiName, int value);
    bool GetStatFloat(string apiName, out float value);
    bool SetStatFloat(string apiName, float value);
    uint GetNumAchievements();
    string? GetAchievementName(uint index);
    string? GetAchievementDisplayAttribute(string apiName, string key);
    Task<bool> StoreStatsAsync(bool requireStatsStoredCallback = false, CancellationToken ct = default);
    bool ResetAllStats(bool achievementsToo);
}

/// <summary>
/// Resolves official Steam app names, ownership, types, and CDN artwork paths locally via a transient appId=0 bridge.
/// </summary>
public interface ISteamMetadataResolver
{
    Task<IReadOnlyDictionary<uint, SteamAppMetadata>> ResolveMetadataAsync(
        IReadOnlyCollection<uint> appIds,
        CancellationToken ct = default);
}

/// <summary>
/// Manages isolated per-AppID worker processes and routes RPC commands to them.
/// </summary>
public interface IWorkerSupervisor : IAsyncDisposable
{
    IReadOnlyCollection<uint> ActiveAppIds { get; }
    event EventHandler<WorkerExitedEventArgs>? WorkerExited;

    Task<WorkerSessionInfo> EnsureWorkerAsync(uint appId, bool pinForIdling, CancellationToken ct = default);
    Task ReleaseWorkerAsync(uint appId, bool releaseIdlingPin, bool releaseManagerPin, CancellationToken ct = default);
    Task StopAllWorkersAsync(CancellationToken ct = default);
    Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default);
    Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default);
    Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default);
    bool IsWorkerPid(int processId);
}

/// <summary>
/// Detects running game processes (especially VAC-protected games) to guard against unsafe stat modifications.
/// </summary>
public interface IGameProcessGuard
{
    RunningGameCheckResult CheckRunningGames(IReadOnlyList<SteamGame> knownGames, Func<int, bool> isOwnWorkerPid);
}

/// <summary>
/// Fetches and caches Steam header artwork and achievement icons locally.
/// </summary>
public interface IArtworkCacheService
{
    string CacheDirectory { get; }
    long GetDiskCacheSizeBytes();
    void ClearDiskCache();
    string? TryGetLocalHeaderPath(uint appId, string? steamInstallPath, string? headerImageAsset = null);
    Task<string?> GetGameHeaderPathAsync(
        uint appId,
        string? steamInstallPath,
        string? headerImageAsset = null,
        string? capsuleImageAsset = null,
        CancellationToken ct = default);
    Task<string?> GetAchievementIconPathAsync(uint appId, string iconFileName, CancellationToken ct = default);
}

/// <summary>
/// Abstraction over wall-clock time for deterministic idler timer testing.
/// </summary>
public interface ITimeProvider
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemTimeProvider : ITimeProvider
{
    public static SystemTimeProvider Instance { get; } = new();
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
