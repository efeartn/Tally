namespace Tally.Core.Models;

/// <summary>
/// Achievement metadata parsed from local UserGameStatsSchema binary VDF or Steam runtime attributes.
/// </summary>
public sealed record AchievementDefinition(
    string Id,
    string DisplayName,
    string Description,
    bool IsHidden,
    string? IconUnlocked,
    string? IconLocked,
    int Permission,
    bool SetByTrustedGameServer = false)
{
    /// <summary>
    /// Steam schema permission bits 1 or 2 or trusted game server flags indicate achievements that clients cannot modify.
    /// </summary>
    public bool IsProtected => (Permission & 3) != 0 || SetByTrustedGameServer;
}

/// <summary>
/// Live achievement state merged from schema metadata and Steam user stats.
/// </summary>
public sealed record AchievementState(
    string Id,
    string DisplayName,
    string Description,
    bool IsHidden,
    string? IconUnlocked,
    string? IconLocked,
    bool IsProtected,
    bool IsAchieved,
    DateTimeOffset? UnlockTimeUtc);

public enum StatKind
{
    Integer = 1,
    Float = 2,
    AverageRate = 3,
}

/// <summary>
/// Numeric stat metadata parsed from UserGameStatsSchema binary VDF.
/// </summary>
public sealed record StatDefinition(
    string Id,
    string DisplayName,
    StatKind Kind,
    double MinValue,
    double MaxValue,
    double MaxChange,
    double DefaultValue,
    bool IncrementOnly,
    bool SetByTrustedGameServer,
    int Permission)
{
    public bool IsProtected => (Permission & 3) != 0 || SetByTrustedGameServer;
}

/// <summary>
/// Live numeric stat value merged from schema definition and Steam runtime state.
/// </summary>
public sealed record StatState(
    string Id,
    string DisplayName,
    StatKind Kind,
    double MinValue,
    double MaxValue,
    double MaxChange,
    double DefaultValue,
    bool IncrementOnly,
    bool SetByTrustedGameServer,
    int Permission,
    bool IsProtected,
    int? IntValue,
    float? FloatValue);

/// <summary>
/// Complete snapshot of achievements and stats loaded by an isolated game worker.
/// </summary>
public sealed record GameStatsSnapshot(
    uint AppId,
    string GameName,
    string Language,
    bool SchemaLoadedFromFile,
    IReadOnlyList<AchievementState> Achievements,
    IReadOnlyList<StatState> Stats);

public sealed record AchievementMutation(string Id, bool Unlock);
public sealed record IntStatMutation(string Id, int Value);
public sealed record FloatStatMutation(string Id, float Value);

public sealed record StatsCommitPayload(
    IReadOnlyList<AchievementMutation> Achievements,
    IReadOnlyList<IntStatMutation> IntStats,
    IReadOnlyList<FloatStatMutation> FloatStats);

public sealed record CommitStatsResult(
    bool Success,
    string? ErrorMessage,
    int AppliedAchievements,
    int AppliedStats);
