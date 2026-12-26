using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.Core.Services;

/// <summary>
/// Coordinates pure-local multi-game idling sessions (respecting Steam's 32-app concurrent cap and auto-stop timers).
/// </summary>
public sealed class IdlerCoordinator : IAsyncDisposable
{
    public const int MaxConcurrentSessions = 32;

    private readonly IWorkerSupervisor _supervisor;
    private readonly ITimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<uint, IdlerSession> _sessions = new();
    private bool _disposed;

    public IdlerCoordinator(IWorkerSupervisor supervisor, ITimeProvider? timeProvider = null)
    {
        _supervisor = supervisor ?? throw new ArgumentNullException(nameof(supervisor));
        _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
        _supervisor.WorkerExited += OnSupervisorWorkerExited;
    }

    public event EventHandler? SessionsChanged;

    public IReadOnlyList<IdlerSession> GetActiveSessions()
    {
        lock (_sessions)
        {
            return _sessions.Values
                .OrderBy(s => s.StartedAtUtc)
                .ThenBy(s => s.AppId)
                .ToList();
        }
    }

    public bool IsIdling(uint appId)
    {
        lock (_sessions)
        {
            return _sessions.ContainsKey(appId);
        }
    }

    public int ActiveCount
    {
        get
        {
            lock (_sessions)
            {
                return _sessions.Count;
            }
        }
    }

    public async Task<IdlerSession> StartIdlingAsync(
        uint appId,
        string gameName,
        TimeSpan? autoStopAfter = null,
        CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (appId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appId), "AppID must be greater than zero.");
        }
        if (autoStopAfter is { TotalSeconds: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(autoStopAfter), "Auto-stop duration must be positive.");
        }

        string safeName = string.IsNullOrWhiteSpace(gameName) ? $"App {appId}" : gameName.Trim();

        bool updatedExisting = false;
        IdlerSession? updatedSession = null;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            DateTimeOffset now = _timeProvider.UtcNow;

            lock (_sessions)
            {
                if (_sessions.TryGetValue(appId, out var existing))
                {
                    if (autoStopAfter is not null)
                    {
                        updatedSession = existing with
                        {
                            AutoStopAfter = autoStopAfter,
                            AutoStopAtUtc = now + autoStopAfter.Value,
                        };
                        _sessions[appId] = updatedSession;
                        updatedExisting = true;
                    }
                    else
                    {
                        return existing;
                    }
                }
            }

            if (updatedExisting && updatedSession is not null)
            {
                SessionsChanged?.Invoke(this, EventArgs.Empty);
                return updatedSession;
            }

            lock (_sessions)
            {
                if (_sessions.Count >= MaxConcurrentSessions)
                {
                    throw new InvalidOperationException(
                        $"Steam limits concurrent active games to {MaxConcurrentSessions}. Stop an active game before starting another.");
                }
            }

            var workerInfo = await _supervisor.EnsureWorkerAsync(appId, pinForIdling: true, ct).ConfigureAwait(false);
            if (!_supervisor.ActiveAppIds.Contains(appId))
            {
                throw new InvalidOperationException($"Worker for AppID {appId} exited immediately after startup.");
            }

            var session = new IdlerSession(
                AppId: appId,
                GameName: safeName,
                StartedAtUtc: workerInfo.StartedAtUtc == default ? now : workerInfo.StartedAtUtc,
                AutoStopAfter: autoStopAfter,
                AutoStopAtUtc: autoStopAfter is not null ? now + autoStopAfter.Value : null);

            lock (_sessions)
            {
                _sessions[appId] = session;
            }

            SessionsChanged?.Invoke(this, EventArgs.Empty);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopIdlingAsync(uint appId, CancellationToken ct = default)
    {
        if (_disposed)
        {
            return;
        }

        bool removed;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_sessions)
            {
                removed = _sessions.Remove(appId);
            }

            if (removed)
            {
                await _supervisor.ReleaseWorkerAsync(appId, releaseIdlingPin: true, releaseManagerPin: false, ct)
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }

        if (removed)
        {
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task StopAllAsync(CancellationToken ct = default)
    {
        if (_disposed)
        {
            return;
        }

        await StopAllInternalAsync(ct).ConfigureAwait(false);
    }

    private async Task StopAllInternalAsync(CancellationToken ct)
    {
        List<uint> appIds;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_sessions)
            {
                appIds = _sessions.Keys.ToList();
                _sessions.Clear();
            }

            await Task.WhenAll(appIds.Select(appId =>
                _supervisor.ReleaseWorkerAsync(appId, releaseIdlingPin: true, releaseManagerPin: false, ct)))
                .ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        if (appIds.Count > 0)
        {
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool UpdateAutoStopTimer(uint appId, TimeSpan? autoStopAfter)
    {
        if (autoStopAfter is { TotalSeconds: <= 0 })
        {
            throw new ArgumentOutOfRangeException(nameof(autoStopAfter), "Auto-stop duration must be positive.");
        }

        bool updated = false;
        DateTimeOffset now = _timeProvider.UtcNow;

        lock (_sessions)
        {
            if (_sessions.TryGetValue(appId, out var current))
            {
                _sessions[appId] = current with
                {
                    AutoStopAfter = autoStopAfter,
                    AutoStopAtUtc = autoStopAfter is not null ? now + autoStopAfter.Value : null,
                };
                updated = true;
            }
        }

        if (updated)
        {
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }

        return updated;
    }

    public bool ExtendAutoStopTimer(uint appId, TimeSpan delta)
    {
        if (delta.TotalSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Extension duration must be positive.");
        }

        bool updated = false;
        DateTimeOffset now = _timeProvider.UtcNow;

        lock (_sessions)
        {
            if (_sessions.TryGetValue(appId, out var current))
            {
                DateTimeOffset baseTime = current.AutoStopAtUtc is { } existing && existing > now
                    ? existing
                    : now;
                DateTimeOffset newStopAt = baseTime + delta;
                TimeSpan totalAfter = newStopAt - current.StartedAtUtc;
                _sessions[appId] = current with
                {
                    AutoStopAfter = totalAfter > TimeSpan.Zero ? totalAfter : delta,
                    AutoStopAtUtc = newStopAt,
                };
                updated = true;
            }
        }

        if (updated)
        {
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }

        return updated;
    }

    public async Task<IReadOnlyList<uint>> CheckAutoStopTimersAsync(CancellationToken ct = default)
    {
        if (_disposed)
        {
            return [];
        }

        DateTimeOffset now = _timeProvider.UtcNow;
        List<uint> expired;

        lock (_sessions)
        {
            expired = _sessions.Values
                .Where(s => s.AutoStopAtUtc is not null && now >= s.AutoStopAtUtc.Value)
                .Select(s => s.AppId)
                .ToList();
        }

        foreach (uint appId in expired)
        {
            await StopIdlingAsync(appId, ct).ConfigureAwait(false);
        }

        return expired;
    }

    private void OnSupervisorWorkerExited(object? sender, WorkerExitedEventArgs e)
    {
        bool removed;
        lock (_sessions)
        {
            removed = _sessions.Remove(e.AppId);
        }

        if (removed)
        {
            SessionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _supervisor.WorkerExited -= OnSupervisorWorkerExited;
        try
        {
            await StopAllInternalAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Dispose();
        }
    }
}
