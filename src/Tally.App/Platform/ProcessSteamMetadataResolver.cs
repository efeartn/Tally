using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Tally.App.Platform.Windows;
using Tally.Core.Abstractions;
using Tally.Core.Models;
using Tally.Core.Protocol;

namespace Tally.App.Platform;

/// <summary>
/// Resolves official Steam app names, types, ownership, and CDN artwork hashes by spawning a short-lived
/// `Tally --resolve-apps` helper so native Valve Steam libraries never linger in UI RAM.
/// </summary>
public sealed class ProcessSteamMetadataResolver : ISteamMetadataResolver
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private readonly ISteamLocator? _steamLocator;

    public ProcessSteamMetadataResolver(ISteamLocator? steamLocator = null)
    {
        _steamLocator = steamLocator;
    }

    public async Task<IReadOnlyDictionary<uint, SteamAppMetadata>> ResolveMetadataAsync(
        IReadOnlyCollection<uint> appIds,
        CancellationToken ct = default)
    {
        if (appIds is null || appIds.Count == 0)
        {
            return new Dictionary<uint, SteamAppMetadata>();
        }

        string? clientLibPath = _steamLocator?.LocateInstallation()?.ClientDllPath;
        using var job = OperatingSystem.IsWindows() ? new WindowsJobObject() : null;
        var psi = new ProcessStartInfo
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8NoBom,
            StandardOutputEncoding = Utf8NoBom,
            StandardErrorEncoding = Utf8NoBom,
        };
        ChildProcessHelper.ConfigureSelfSpawn(psi, clientLibPath, "--resolve-apps");

        using var process = new Process { StartInfo = psi };
        process.ErrorDataReceived += (_, _) => { };

        if (!process.Start())
        {
            return new Dictionary<uint, SteamAppMetadata>();
        }

        process.BeginErrorReadLine();

        if (job is not null)
        {
            try
            {
                job.AssignProcess(process);
            }
            catch
            {
                TryKill(process);
                return new Dictionary<uint, SteamAppMetadata>();
            }
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(25));

        try
        {
            string payload = JsonSerializer.Serialize(appIds.Distinct().ToArray(), WorkerRpcSerializer.JsonOptions);
            await process.StandardInput.WriteAsync(payload.AsMemory(), timeoutCts.Token).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
            process.StandardInput.Close();

            string output = await process.StandardOutput.ReadToEndAsync(timeoutCts.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(output))
            {
                return new Dictionary<uint, SteamAppMetadata>();
            }

            var items = JsonSerializer.Deserialize<List<SteamAppMetadata>>(output, WorkerRpcSerializer.JsonOptions);
            if (items is null || items.Count == 0)
            {
                return new Dictionary<uint, SteamAppMetadata>();
            }

            var map = new Dictionary<uint, SteamAppMetadata>(items.Count);
            foreach (var item in items)
            {
                if (item.AppId > 0)
                {
                    map[item.AppId] = item;
                }
            }
            return map;
        }
        catch
        {
            TryKill(process);
            return new Dictionary<uint, SteamAppMetadata>();
        }
    }

    private static void TryKill(Process process)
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
            // Ignore race if already exited.
        }
    }
}
