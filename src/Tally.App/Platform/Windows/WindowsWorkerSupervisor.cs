using System.Diagnostics;
using System.Globalization;
using System.Text;
using Tally.Core.Abstractions;
using Tally.Core.Models;
using Tally.Core.Protocol;
using Tally.Core.Services;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Spawns isolated Tally.exe --worker &lt;appId&gt; processes inside a Windows Job Object
/// with KILL_ON_JOB_CLOSE so no ghost In-Game sessions ever outlive the parent app.
/// </summary>
public sealed class WindowsWorkerSupervisor : IWorkerSupervisor
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly WindowsJobObject _jobObject = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly Dictionary<uint, WorkerEntry> _workers = new();
    private readonly HashSet<int> _workerPids = new();
    private readonly ITimeProvider _timeProvider;
    private bool _disposed;

    public WindowsWorkerSupervisor(ITimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? SystemTimeProvider.Instance;
    }

    public IReadOnlyCollection<uint> ActiveAppIds
    {
        get
        {
            lock (_workers)
            {
                return _workers.Keys.ToList();
            }
        }
    }

    public event EventHandler<WorkerExitedEventArgs>? WorkerExited;

    public bool IsWorkerPid(int processId)
    {
        lock (_workers)
        {
            return _workerPids.Contains(processId);
        }
    }

    public async Task<WorkerSessionInfo> EnsureWorkerAsync(uint appId, bool pinForIdling, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (appId == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(appId), "AppID must be greater than zero.");
        }

        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_workers)
            {
                if (_workers.TryGetValue(appId, out var existing))
                {
                    if (!existing.Process.HasExited)
                    {
                        if (pinForIdling)
                        {
                            existing.PinnedForIdling = true;
                        }
                        else
                        {
                            existing.PinnedForManager = true;
                        }
                        return new WorkerSessionInfo(appId, existing.Process.Id, existing.StartedAtUtc);
                    }

                    existing.IntentionallyStopping = true;
                    _workers.Remove(appId);
                    _workerPids.Remove(existing.Process.Id);
                    existing.DisposeProcessOnly();
                }

                if (_workers.Count >= IdlerCoordinator.MaxConcurrentSessions)
                {
                    throw new InvalidOperationException(
                        $"Cannot spawn more than {IdlerCoordinator.MaxConcurrentSessions} concurrent Steam app workers.");
                }
            }

            string exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Cannot determine current executable path for worker spawn.");

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--worker {appId.ToString(CultureInfo.InvariantCulture)}",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = Utf8NoBom,
                StandardOutputEncoding = Utf8NoBom,
                StandardErrorEncoding = Utf8NoBom,
            };

            var process = new Process
            {
                StartInfo = psi,
                EnableRaisingEvents = true,
            };

            var entry = new WorkerEntry(appId, process, _timeProvider.UtcNow)
            {
                PinnedForIdling = pinForIdling,
                PinnedForManager = !pinForIdling,
            };

            process.Exited += (_, _) => OnProcessExited(entry);
            process.ErrorDataReceived += (_, args) =>
            {
                if (args.Data is not null)
                {
                    entry.AppendStderr(args.Data);
                }
            };

            if (!process.Start())
            {
                process.Dispose();
                throw new InvalidOperationException($"Failed to start isolated worker for AppID {appId}.");
            }

            // Drain stderr asynchronously so the finite OS pipe buffer can never deadlock the worker.
            process.BeginErrorReadLine();

            try
            {
                _jobObject.AssignProcess(process);
            }
            catch
            {
                TryKillProcess(process);
                process.Dispose();
                throw;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(12));

            RpcResponse? readyResponse = null;
            try
            {
                string? readyLine = await process.StandardOutput.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(readyLine))
                {
                    readyResponse = WorkerRpcSerializer.DeserializeResponse(readyLine);
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await TerminateFailedSpawnAsync(process).ConfigureAwait(false);
                throw new TimeoutException($"Worker for AppID {appId} timed out waiting for Steam handshake.");
            }
            catch
            {
                await TerminateFailedSpawnAsync(process).ConfigureAwait(false);
                throw;
            }

            if (readyResponse is null || !readyResponse.Ok)
            {
                string stderr = entry.GetStderrSummary();
                string message = readyResponse?.Error
                    ?? (string.IsNullOrWhiteSpace(stderr)
                        ? $"Worker for AppID {appId} failed to connect to Steam."
                        : stderr);
                await TerminateFailedSpawnAsync(process).ConfigureAwait(false);
                throw new InvalidOperationException(message);
            }

            lock (_workers)
            {
                if (process.HasExited)
                {
                    entry.DisposeProcessOnly();
                    throw new InvalidOperationException($"Worker for AppID {appId} exited immediately after handshake.");
                }

                _workers[appId] = entry;
                _workerPids.Add(process.Id);
            }

            return new WorkerSessionInfo(appId, process.Id, entry.StartedAtUtc);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task ReleaseWorkerAsync(uint appId, bool releaseIdlingPin, bool releaseManagerPin, CancellationToken ct = default)
    {
        if (_disposed)
        {
            return;
        }

        WorkerEntry? toStop = null;
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_workers)
            {
                if (!_workers.TryGetValue(appId, out var entry))
                {
                    return;
                }

                if (releaseIdlingPin)
                {
                    entry.PinnedForIdling = false;
                }
                if (releaseManagerPin)
                {
                    entry.PinnedForManager = false;
                }

                if (entry.PinnedForIdling || entry.PinnedForManager)
                {
                    return;
                }

                entry.IntentionallyStopping = true;
                _workers.Remove(appId);
                _workerPids.Remove(entry.Process.Id);
                toStop = entry;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }

        if (toStop is not null)
        {
            await ShutdownEntryAsync(toStop).ConfigureAwait(false);
        }
    }

    public async Task StopAllWorkersAsync(CancellationToken ct = default)
    {
        List<WorkerEntry> entries;
        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_workers)
            {
                entries = _workers.Values.ToList();
                foreach (var entry in entries)
                {
                    entry.IntentionallyStopping = true;
                }
                _workers.Clear();
                _workerPids.Clear();
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }

        await Task.WhenAll(entries.Select(ShutdownEntryAsync)).ConfigureAwait(false);
    }

    public void EmergencyTerminateAll()
    {
        try
        {
            _jobObject.Dispose();
        }
        catch
        {
            // Best-effort instant job object termination on unhandled crash.
        }
    }

    public async Task<GameStatsSnapshot> LoadGameStatsAsync(uint appId, CancellationToken ct = default)
    {
        bool hadExistingWorker;
        lock (_workers)
        {
            hadExistingWorker = _workers.ContainsKey(appId);
        }

        await EnsureWorkerAsync(appId, pinForIdling: false, ct).ConfigureAwait(false);
        try
        {
            var response = await SendRpcAsync(appId, WorkerRpcMethods.GetSnapshot, null, ct).ConfigureAwait(false);
            if (!response.Ok)
            {
                throw new InvalidOperationException(response.Error ?? $"Failed to load stats for AppID {appId}.");
            }

            return WorkerRpcSerializer.FromElement<GameStatsSnapshot>(response.Result)
                ?? throw new InvalidOperationException("Worker returned empty game stats snapshot.");
        }
        catch
        {
            if (!hadExistingWorker)
            {
                await ReleaseWorkerAsync(appId, releaseIdlingPin: false, releaseManagerPin: true, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            throw;
        }
    }

    public async Task<CommitStatsResult> CommitChangesAsync(uint appId, StatsCommitPayload payload, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        await EnsureWorkerAsync(appId, pinForIdling: false, ct).ConfigureAwait(false);
        var response = await SendRpcAsync(
            appId,
            WorkerRpcMethods.CommitChanges,
            WorkerRpcSerializer.ToElement(payload),
            ct).ConfigureAwait(false);

        return WorkerRpcSerializer.FromElement<CommitStatsResult>(response.Result)
            ?? new CommitStatsResult(response.Ok, response.Error, 0, 0);
    }

    public async Task<CommitStatsResult> ResetStatsAsync(uint appId, bool includeAchievements, CancellationToken ct = default)
    {
        await EnsureWorkerAsync(appId, pinForIdling: false, ct).ConfigureAwait(false);
        var response = await SendRpcAsync(
            appId,
            WorkerRpcMethods.ResetStats,
            WorkerRpcSerializer.ToElement(new ResetStatsRequest(includeAchievements)),
            ct).ConfigureAwait(false);

        return WorkerRpcSerializer.FromElement<CommitStatsResult>(response.Result)
            ?? new CommitStatsResult(response.Ok, response.Error, 0, 0);
    }

    private async Task<RpcResponse> SendRpcAsync(uint appId, string method, System.Text.Json.JsonElement? paramElement, CancellationToken ct)
    {
        WorkerEntry? entry;
        lock (_workers)
        {
            _workers.TryGetValue(appId, out entry);
        }

        if (entry is null || entry.Process.HasExited)
        {
            throw new InvalidOperationException($"No active worker found for AppID {appId}.");
        }

        bool poisonWorker = false;
        await entry.RpcLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            string reqId = Guid.NewGuid().ToString("N");
            string requestJson = WorkerRpcSerializer.SerializeRequest(new RpcRequest(reqId, method, paramElement));
            await entry.Process.StandardInput.WriteLineAsync(requestJson.AsMemory(), ct).ConfigureAwait(false);
            await entry.Process.StandardInput.FlushAsync(ct).ConfigureAwait(false);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

            try
            {
                while (true)
                {
                    string? line = await entry.Process.StandardOutput.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        poisonWorker = true;
                        throw new InvalidOperationException($"Worker for AppID {appId} closed stdout unexpectedly.");
                    }

                    var response = WorkerRpcSerializer.DeserializeResponse(line)
                        ?? throw new InvalidOperationException($"Worker for AppID {appId} sent an empty RPC response.");

                    if (string.Equals(response.Id, reqId, StringComparison.Ordinal))
                    {
                        return response;
                    }

                    // If the worker emitted an explicit parse error without an ID, surface it; otherwise desynced.
                    if (string.IsNullOrEmpty(response.Id) && !response.Ok)
                    {
                        throw new InvalidOperationException(response.Error ?? "Worker reported malformed RPC request.");
                    }

                    poisonWorker = true;
                    throw new InvalidOperationException($"Worker for AppID {appId} returned mismatched RPC ID '{response.Id}'.");
                }
            }
            catch
            {
                poisonWorker = true;
                throw;
            }
        }
        finally
        {
            entry.RpcLock.Release();

            if (poisonWorker)
            {
                await ForceRemoveAndKillPoisonedWorkerAsync(entry).ConfigureAwait(false);
            }
        }
    }

    private async Task ForceRemoveAndKillPoisonedWorkerAsync(WorkerEntry entry)
    {
        bool removed;
        lock (_workers)
        {
            removed = _workers.TryGetValue(entry.AppId, out var current) && ReferenceEquals(current, entry);
            if (removed)
            {
                entry.IntentionallyStopping = true;
                _workers.Remove(entry.AppId);
                _workerPids.Remove(entry.Process.Id);
            }
        }

        if (removed)
        {
            await TerminateFailedSpawnAsync(entry.Process).ConfigureAwait(false);
            WorkerExited?.Invoke(this, new WorkerExitedEventArgs(entry.AppId, -1, unexpected: true));
        }
    }

    private void OnProcessExited(WorkerEntry entry)
    {
        if (entry.IntentionallyStopping)
        {
            return;
        }

        bool removed;
        int exitCode = -1;
        try
        {
            exitCode = entry.Process.ExitCode;
        }
        catch
        {
            // Ignore if process handle already cleaned up.
        }

        lock (_workers)
        {
            removed = _workers.TryGetValue(entry.AppId, out var current) && ReferenceEquals(current, entry);
            if (removed)
            {
                _workers.Remove(entry.AppId);
                _workerPids.Remove(entry.Process.Id);
            }
        }

        if (removed)
        {
            WorkerExited?.Invoke(this, new WorkerExitedEventArgs(entry.AppId, exitCode, unexpected: true));
            entry.DisposeProcessOnly();
        }
    }

    private static async Task ShutdownEntryAsync(WorkerEntry entry)
    {
        try
        {
            if (!entry.Process.HasExited)
            {
                bool acquired = await entry.RpcLock.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                if (acquired)
                {
                    try
                    {
                        if (!entry.Process.HasExited)
                        {
                            string req = WorkerRpcSerializer.SerializeRequest(new RpcRequest("shutdown", WorkerRpcMethods.Shutdown));
                            await entry.Process.StandardInput.WriteLineAsync(req).ConfigureAwait(false);
                            await entry.Process.StandardInput.FlushAsync().ConfigureAwait(false);
                        }
                    }
                    catch
                    {
                        // Ignore broken pipe; fallback to Kill below.
                    }
                    finally
                    {
                        entry.RpcLock.Release();
                    }

                    using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    try
                    {
                        await entry.Process.WaitForExitAsync(waitCts.Token).ConfigureAwait(false);
                    }
                    catch
                    {
                        TryKillProcess(entry.Process);
                    }
                }
                else
                {
                    // Another RPC holds RpcLock; do not touch StandardInput concurrently. Terminate process directly.
                    TryKillProcess(entry.Process);
                }
            }
        }
        catch
        {
            TryKillProcess(entry.Process);
        }
        finally
        {
            entry.DisposeProcessOnly();
        }
    }

    private static async Task TerminateFailedSpawnAsync(Process process)
    {
        TryKillProcess(process);
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch
        {
            // Ignore
        }
        try { process.Dispose(); } catch { }
    }

    private static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore race if process already exited.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            await StopAllWorkersAsync().ConfigureAwait(false);
        }
        finally
        {
            _jobObject.Dispose();
            _lifecycleGate.Dispose();
        }
    }

    private sealed class WorkerEntry(uint appId, Process process, DateTimeOffset startedAtUtc)
    {
        private readonly Queue<string> _stderrTail = new(32);

        public uint AppId { get; } = appId;
        public Process Process { get; } = process;
        public DateTimeOffset StartedAtUtc { get; } = startedAtUtc;
        public SemaphoreSlim RpcLock { get; } = new(1, 1);
        public bool PinnedForIdling { get; set; }
        public bool PinnedForManager { get; set; }
        public volatile bool IntentionallyStopping;

        public void AppendStderr(string line)
        {
            lock (_stderrTail)
            {
                if (_stderrTail.Count >= 32)
                {
                    _stderrTail.Dequeue();
                }
                _stderrTail.Enqueue(line);
            }
        }

        public string GetStderrSummary()
        {
            lock (_stderrTail)
            {
                return string.Join(Environment.NewLine, _stderrTail);
            }
        }

        public void DisposeProcessOnly()
        {
            try { Process.Dispose(); } catch { }
        }
    }
}
