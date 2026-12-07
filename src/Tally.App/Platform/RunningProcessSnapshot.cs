namespace Tally.App.Platform;

/// <summary>
/// Lightweight snapshot of a running OS process used by cross-platform game/VAC detection and macOS Steam discovery.
/// </summary>
public sealed record RunningProcessSnapshot(int ProcessId, string ProcessName, string? ExecutablePath);
