namespace Tally.Core.Models;

/// <summary>
/// Active pure-local game idling session managed by the worker supervisor.
/// </summary>
public sealed record IdlerSession(
    uint AppId,
    string GameName,
    DateTimeOffset StartedAtUtc,
    TimeSpan? AutoStopAfter,
    DateTimeOffset? AutoStopAtUtc);

/// <summary>
/// Represents a detected running game or anti-cheat process.
/// </summary>
public sealed record RunningGameWarning(
    int ProcessId,
    string ProcessName,
    string? ExecutablePath,
    uint? MatchedAppId,
    string? MatchedGameName,
    bool IsVacProtected);

/// <summary>
/// Aggregate result of scanning active OS processes for running Steam games or VAC-protected titles.
/// </summary>
public sealed record RunningGameCheckResult(IReadOnlyList<RunningGameWarning> Warnings)
{
    public bool HasRunningGames => Warnings.Count > 0;
    public bool HasVacProtectedGame => Warnings.Any(w => w.IsVacProtected);
}

public sealed record WorkerSessionInfo(
    uint AppId,
    int ProcessId,
    DateTimeOffset StartedAtUtc);

public sealed class WorkerExitedEventArgs(uint appId, int exitCode, bool unexpected) : EventArgs
{
    public uint AppId { get; } = appId;
    public int ExitCode { get; } = exitCode;
    public bool Unexpected { get; } = unexpected;
}
