using Tally.Core.Abstractions;
using Tally.Core.Models;
using Tally.Core.Services;
using Xunit;

namespace Tally.Tests.Services;

public sealed class IdlerCoordinatorTests
{
    [Fact]
    public async Task StartIdlingAsync_EnforcesSteam32AppConcurrencyCap()
    {
        var supervisor = new FakeWorkerSupervisor();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        await using var coordinator = new IdlerCoordinator(supervisor, clock);

        for (uint i = 1; i <= IdlerCoordinator.MaxConcurrentSessions; i++)
        {
            await coordinator.StartIdlingAsync(1000 + i, $"Game {i}");
        }

        Assert.Equal(IdlerCoordinator.MaxConcurrentSessions, coordinator.ActiveCount);

        // Starting a 33rd unique game must throw cleanly
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.StartIdlingAsync(9999, "Too Many"));
        Assert.Contains("32", ex.Message);
        Assert.Equal(IdlerCoordinator.MaxConcurrentSessions, supervisor.ActiveAppIds.Count);
    }

    [Fact]
    public async Task CheckAutoStopTimersAsync_StopsOnlyExpiredSessions()
    {
        var supervisor = new FakeWorkerSupervisor();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        await using var coordinator = new IdlerCoordinator(supervisor, clock);

        await coordinator.StartIdlingAsync(440, "TF2", TimeSpan.FromMinutes(30));
        await coordinator.StartIdlingAsync(620, "Portal 2", TimeSpan.FromHours(2));
        await coordinator.StartIdlingAsync(730, "CS2", autoStopAfter: null);

        clock.Advance(TimeSpan.FromMinutes(31));
        var stopped = await coordinator.CheckAutoStopTimersAsync();

        Assert.Single(stopped);
        Assert.Equal(440u, stopped[0]);
        Assert.False(coordinator.IsIdling(440));
        Assert.True(coordinator.IsIdling(620));
        Assert.True(coordinator.IsIdling(730));
        Assert.Equal(2, coordinator.ActiveCount);
    }

    [Fact]
    public async Task WorkerCrashAndStopAll_UpdatesActiveSessions()
    {
        var supervisor = new FakeWorkerSupervisor();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var coordinator = new IdlerCoordinator(supervisor, clock);

        await coordinator.StartIdlingAsync(440, "TF2");
        await coordinator.StartIdlingAsync(570, "Dota 2");

        supervisor.SimulateUnexpectedExit(440);
        Assert.False(coordinator.IsIdling(440));
        Assert.Equal(1, coordinator.ActiveCount);

        await coordinator.StopAllAsync();
        Assert.Equal(0, coordinator.ActiveCount);
        Assert.Empty(supervisor.ActiveAppIds);
    }

    [Fact]
    public async Task ExtendAutoStopTimer_ExtendsExistingOrStartsCountdownAndValidatesDelta()
    {
        var supervisor = new FakeWorkerSupervisor();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        await using var coordinator = new IdlerCoordinator(supervisor, clock);

        Assert.False(coordinator.ExtendAutoStopTimer(999, TimeSpan.FromMinutes(30)));
        Assert.Throws<ArgumentOutOfRangeException>(() => coordinator.ExtendAutoStopTimer(440, TimeSpan.Zero));

        await coordinator.StartIdlingAsync(440, "TF2", TimeSpan.FromMinutes(60));
        await coordinator.StartIdlingAsync(620, "Portal 2", autoStopAfter: null);

        clock.Advance(TimeSpan.FromMinutes(20));
        Assert.True(coordinator.ExtendAutoStopTimer(440, TimeSpan.FromMinutes(30)));
        Assert.True(coordinator.ExtendAutoStopTimer(620, TimeSpan.FromMinutes(30)));

        var sessions = coordinator.GetActiveSessions().ToDictionary(s => s.AppId);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 11, 30, 0, TimeSpan.Zero), sessions[440].AutoStopAtUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 10, 50, 0, TimeSpan.Zero), sessions[620].AutoStopAtUtc);
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : ITimeProvider
    {
        public DateTimeOffset UtcNow { get; private set; } = initialUtc;
        public void Advance(TimeSpan delta) => UtcNow += delta;
    }

    private sealed class FakeWorkerSupervisor : IWorkerSupervisor
    {
        private readonly HashSet<uint> _active = [];

        public IReadOnlyCollection<uint> ActiveAppIds => _active.ToList();
        public event EventHandler<WorkerExitedEventArgs>? WorkerExited;

        public Task<WorkerSessionInfo> EnsureWorkerAsync(uint appId, bool pinForIdling, CancellationToken ct = default)
        {
            _active.Add(appId);
            return Task.FromResult(new WorkerSessionInfo(appId, (int)(10000 + appId), DateTimeOffset.UtcNow));
        }

        public Task ReleaseWorkerAsync(uint appId, bool releaseIdlingPin, bool releaseManagerPin, CancellationToken ct = default)
        {
            _active.Remove(appId);
            return Task.CompletedTask;
        }

        public Task StopAllWorkersAsync(CancellationToken ct = default)
        {
            _active.Clear();
            return Task.CompletedTask;
        }

        public void SimulateUnexpectedExit(uint appId)
        {
            _active.Remove(appId);
            WorkerExited?.Invoke(this, new WorkerExitedEventArgs(appId, -1, unexpected: true));
        }

        public Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public bool IsWorkerPid(int processId) => false;

        public ValueTask DisposeAsync()
        {
            _active.Clear();
            return ValueTask.CompletedTask;
        }
    }
}
