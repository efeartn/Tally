using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Tally.App.Platform;
using Tally.App.Platform.Steam;
using Tally.App.Platform.Unix;
using Tally.Core.Abstractions;
using Tally.Core.Models;
using Tally.Core.Protocol;
using Tally.Core.Schema;

namespace Tally.App.Worker;

/// <summary>
/// Headless isolated worker process bound to a single SteamAppId.
/// Communicates with the parent Tally UI over UTF-8 newline-delimited JSON-RPC via stdin/stdout.
/// </summary>
public static class SteamWorkerHost
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    public static async Task<int> RunAsync(uint appId, int? parentPid = null, CancellationToken ct = default)
    {
        // GUI-subsystem executables may have no attached console handle; read/write standard pipes directly in UTF-8 without BOM.
        using var stdin = new StreamReader(Console.OpenStandardInput(), Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), Utf8NoBom) { AutoFlush = true };

        using var workerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        StartParentWatchdog(parentPid, workerCts);

        var locator = PlatformServiceFactory.CreateSteamLocator();
        using var bridge = PlatformServiceFactory.CreateSteamClientBridge(locator);

        try
        {
            if (appId == 0)
            {
                throw new InvalidOperationException("AppID must be greater than zero.");
            }

            bridge.Initialize(appId);
            ulong steamId = bridge.GetSteamId();
            string language = bridge.GetCurrentGameLanguage();
            string? gameName = bridge.GetAppName(appId);

            var ready = new WorkerReadyInfo(appId, Environment.ProcessId, steamId, language, gameName);
            WriteResponse(stdout, new RpcResponse(WorkerRpcMethods.ReadyId, true, WorkerRpcSerializer.ToElement(ready)));
        }
        catch (Exception ex)
        {
            WriteResponse(stdout, new RpcResponse(WorkerRpcMethods.ReadyId, false, Error: ex.Message));
            return 1;
        }

        var installPath = locator.LocateInstallation()?.InstallPath;

        try
        {
            while (!workerCts.IsCancellationRequested)
            {
                string? line = await stdin.ReadLineAsync(workerCts.Token).ConfigureAwait(false);
                if (line is null)
                {
                    // Stdin EOF means parent process exited or crashed; exit cleanly to clear Steam In-Game status.
                    break;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                RpcRequest? request;
                try
                {
                    request = WorkerRpcSerializer.DeserializeRequest(line);
                }
                catch (Exception ex)
                {
                    WriteResponse(stdout, new RpcResponse(string.Empty, false, Error: $"Malformed JSON-RPC request: {ex.Message}"));
                    continue;
                }

                if (request is null)
                {
                    continue;
                }

                bool shouldExit = await HandleRequestAsync(stdout, request, appId, installPath, bridge, workerCts.Token).ConfigureAwait(false);
                if (shouldExit)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal cancellation
        }
        finally
        {
            workerCts.Cancel();
        }

        return 0;
    }

    private static void StartParentWatchdog(int? parentPid, CancellationTokenSource workerCts)
    {
        if (parentPid is not > 0)
        {
            return;
        }

        int expectedParentPid = parentPid.Value;
        var thread = new Thread(() =>
        {
            while (!workerCts.IsCancellationRequested)
            {
                Thread.Sleep(1500);
                if (workerCts.IsCancellationRequested)
                {
                    break;
                }

                bool parentDead = false;
                if (!OperatingSystem.IsWindows())
                {
                    int actualParentPid = UnixNativeMethods.GetParentProcessId();
                    if (actualParentPid > 0 && actualParentPid != expectedParentPid)
                    {
                        parentDead = true;
                    }
                }

                if (!parentDead)
                {
                    try
                    {
                        using var parentProc = Process.GetProcessById(expectedParentPid);
                        if (parentProc.HasExited)
                        {
                            parentDead = true;
                        }
                    }
                    catch (ArgumentException)
                    {
                        parentDead = true;
                    }
                    catch
                    {
                        // Transient query error; retry next tick.
                    }
                }

                if (parentDead)
                {
                    try
                    {
                        workerCts.Cancel();
                    }
                    catch
                    {
                        // Ignore if already disposed.
                    }

                    Thread.Sleep(750);
                    Environment.Exit(0);
                }
            }
        })
        {
            IsBackground = true,
            Name = "ParentWatchdog",
        };
        thread.Start();
    }

    private static async Task<bool> HandleRequestAsync(
        StreamWriter stdout,
        RpcRequest request,
        uint appId,
        string? steamInstallPath,
        ISteamClientBridge bridge,
        CancellationToken ct)
    {
        try
        {
            switch (request.Method)
            {
                case WorkerRpcMethods.Ping:
                    WriteResponse(stdout, new RpcResponse(
                        request.Id,
                        true,
                        WorkerRpcSerializer.ToElement(new { alive = true, appId })));
                    return false;

                case WorkerRpcMethods.GetSnapshot:
                    {
                        var snapshot = await LoadSnapshotAsync(appId, steamInstallPath, bridge, ct).ConfigureAwait(false);
                        WriteResponse(stdout, new RpcResponse(
                            request.Id,
                            true,
                            WorkerRpcSerializer.ToElement(snapshot)));
                        return false;
                    }

                case WorkerRpcMethods.CommitChanges:
                    {
                        var payload = WorkerRpcSerializer.FromElement<StatsCommitPayload>(request.Params)
                            ?? throw new InvalidOperationException("Missing commit payload.");
                        var result = await CommitAsync(bridge, payload, ct).ConfigureAwait(false);
                        WriteResponse(stdout, new RpcResponse(
                            request.Id,
                            result.Success,
                            WorkerRpcSerializer.ToElement(result),
                            result.ErrorMessage));
                        return false;
                    }

                case WorkerRpcMethods.ResetStats:
                    {
                        var resetParams = WorkerRpcSerializer.FromElement<ResetStatsRequest>(request.Params)
                            ?? new ResetStatsRequest(IncludeAchievements: false);
                        bool resetOk = bridge.ResetAllStats(resetParams.IncludeAchievements);
                        bool stored = resetOk && await bridge.StoreStatsAsync(requireStatsStoredCallback: true, ct).ConfigureAwait(false);
                        var result = new CommitStatsResult(
                            stored,
                            stored ? null : "Steam rejected ResetAllStats or StoreStats.",
                            0,
                            0);
                        WriteResponse(stdout, new RpcResponse(
                            request.Id,
                            stored,
                            WorkerRpcSerializer.ToElement(result),
                            result.ErrorMessage));
                        return false;
                    }

                case WorkerRpcMethods.Shutdown:
                    WriteResponse(stdout, new RpcResponse(request.Id, true));
                    return true;

                default:
                    WriteResponse(stdout, new RpcResponse(request.Id, false, Error: $"Unknown RPC method '{request.Method}'."));
                    return false;
            }
        }
        catch (Exception ex)
        {
            WriteResponse(stdout, new RpcResponse(request.Id, false, Error: ex.Message));
            return false;
        }
    }

    private static async Task<GameStatsSnapshot> LoadSnapshotAsync(
        uint appId,
        string? steamInstallPath,
        ISteamClientBridge bridge,
        CancellationToken ct)
    {
        bool statsReceived = await bridge.RequestUserStatsAsync(ct).ConfigureAwait(false);
        string language = bridge.GetCurrentGameLanguage();
        string? appName = bridge.GetAppName(appId);

        ParsedGameStatsSchema? schema = null;
        bool loadedFromFile = false;

        if (!string.IsNullOrWhiteSpace(steamInstallPath))
        {
            string schemaPath = Path.Combine(
                steamInstallPath,
                "appcache",
                "stats",
                $"UserGameStatsSchema_{appId.ToString(CultureInfo.InvariantCulture)}.bin");

            if (File.Exists(schemaPath))
            {
                schema = UserGameStatsSchemaParser.ParseFile(schemaPath, appId, language);
                loadedFromFile = true;
                if (string.IsNullOrWhiteSpace(appName) && !string.IsNullOrWhiteSpace(schema.GameName))
                {
                    appName = schema.GameName;
                }
            }
        }

        if (!statsReceived)
        {
            throw new InvalidOperationException(
                $"Steam did not return user stats for AppID {appId} (the game may not be owned on this account or may have no Steam stats).");
        }

        var achievements = new List<AchievementState>();
        if (schema is not null && schema.Achievements.Count > 0)
        {
            foreach (var def in schema.Achievements)
            {
                if (!bridge.GetAchievementAndUnlockTime(def.Id, out bool achieved, out uint unlockTime))
                {
                    achieved = false;
                    unlockTime = 0;
                }

                achievements.Add(new AchievementState(
                    Id: def.Id,
                    DisplayName: def.DisplayName,
                    Description: def.Description,
                    IsHidden: def.IsHidden,
                    IconUnlocked: def.IconUnlocked,
                    IconLocked: def.IconLocked,
                    IsProtected: def.IsProtected,
                    IsAchieved: achieved,
                    UnlockTimeUtc: achieved && unlockTime > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(unlockTime)
                        : null));
            }
        }
        else
        {
            // Fallback when local UserGameStatsSchema_*.bin has not been cached by Steam yet
            uint count = bridge.GetNumAchievements();
            for (uint i = 0; i < count; i++)
            {
                string? id = bridge.GetAchievementName(i);
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                string title = bridge.GetAchievementDisplayAttribute(id, "name") ?? id;
                string desc = bridge.GetAchievementDisplayAttribute(id, "desc") ?? string.Empty;
                string? hiddenRaw = bridge.GetAchievementDisplayAttribute(id, "hidden");
                bool isHidden = hiddenRaw == "1" || string.Equals(hiddenRaw, "true", StringComparison.OrdinalIgnoreCase);

                bridge.GetAchievementAndUnlockTime(id, out bool achieved, out uint unlockTime);
                achievements.Add(new AchievementState(
                    Id: id,
                    DisplayName: title,
                    Description: desc,
                    IsHidden: isHidden,
                    IconUnlocked: null,
                    IconLocked: null,
                    IsProtected: false,
                    IsAchieved: achieved,
                    UnlockTimeUtc: achieved && unlockTime > 0
                        ? DateTimeOffset.FromUnixTimeSeconds(unlockTime)
                        : null));
            }
        }

        var stats = new List<StatState>();
        if (schema is not null)
        {
            foreach (var def in schema.Stats)
            {
                int? intVal = null;
                float? floatVal = null;

                if (def.Kind == StatKind.Integer)
                {
                    if (bridge.GetStatInt(def.Id, out int val))
                    {
                        intVal = val;
                    }
                }
                else
                {
                    if (bridge.GetStatFloat(def.Id, out float val))
                    {
                        floatVal = val;
                    }
                }

                stats.Add(new StatState(
                    Id: def.Id,
                    DisplayName: def.DisplayName,
                    Kind: def.Kind,
                    MinValue: def.MinValue,
                    MaxValue: def.MaxValue,
                    MaxChange: def.MaxChange,
                    DefaultValue: def.DefaultValue,
                    IncrementOnly: def.IncrementOnly,
                    SetByTrustedGameServer: def.SetByTrustedGameServer,
                    Permission: def.Permission,
                    IsProtected: def.IsProtected,
                    IntValue: intVal,
                    FloatValue: floatVal));
            }
        }

        return new GameStatsSnapshot(
            AppId: appId,
            GameName: string.IsNullOrWhiteSpace(appName) ? $"App {appId}" : appName.Trim(),
            Language: language,
            SchemaLoadedFromFile: loadedFromFile,
            Achievements: achievements,
            Stats: stats);
    }

    private static async Task<CommitStatsResult> CommitAsync(
        ISteamClientBridge bridge,
        StatsCommitPayload payload,
        CancellationToken ct)
    {
        int appliedAchievements = 0;
        int appliedStats = 0;

        foreach (var ach in payload.Achievements)
        {
            bool ok = ach.Unlock
                ? bridge.SetAchievement(ach.Id)
                : bridge.ClearAchievement(ach.Id);
            if (!ok)
            {
                return new CommitStatsResult(false, $"Steam rejected modification for achievement '{ach.Id}'.", appliedAchievements, appliedStats);
            }
            appliedAchievements++;
        }

        foreach (var stat in payload.IntStats)
        {
            if (!bridge.SetStatInt(stat.Id, stat.Value))
            {
                return new CommitStatsResult(false, $"Steam rejected integer stat '{stat.Id}'.", appliedAchievements, appliedStats);
            }
            appliedStats++;
        }

        foreach (var stat in payload.FloatStats)
        {
            if (!bridge.SetStatFloat(stat.Id, stat.Value))
            {
                return new CommitStatsResult(false, $"Steam rejected float stat '{stat.Id}'.", appliedAchievements, appliedStats);
            }
            appliedStats++;
        }

        bool stored = await bridge.StoreStatsAsync(requireStatsStoredCallback: appliedStats > 0, ct).ConfigureAwait(false);
        return stored
            ? new CommitStatsResult(true, null, appliedAchievements, appliedStats)
            : new CommitStatsResult(false, "Steam StoreStats callback failed or timed out.", appliedAchievements, appliedStats);
    }

    private static void WriteResponse(StreamWriter stdout, RpcResponse response)
    {
        string json = WorkerRpcSerializer.SerializeResponse(response);
        stdout.WriteLine(json);
    }

    /// <summary>
    /// Short-lived zero-AppID helper mode (--resolve-apps) that resolves real Steam names, types, ownership,
    /// and CDN artwork hashes via native Steam client library without setting Steam In-Game status or keeping Valve libraries in UI RAM.
    /// </summary>
    public static async Task<int> RunResolveAppsAsync(CancellationToken ct = default)
    {
        using var stdin = new StreamReader(Console.OpenStandardInput(), Utf8NoBom, detectEncodingFromByteOrderMarks: true);
        using var stdout = new StreamWriter(Console.OpenStandardOutput(), Utf8NoBom) { AutoFlush = true };
        using var stderr = new StreamWriter(Console.OpenStandardError(), Utf8NoBom) { AutoFlush = true };

        string inputJson = (await stdin.ReadToEndAsync(ct).ConfigureAwait(false)).Trim('\uFEFF', ' ', '\t', '\r', '\n');
        uint[] appIds;
        try
        {
            appIds = string.IsNullOrWhiteSpace(inputJson)
                ? []
                : JsonSerializer.Deserialize<uint[]>(inputJson, WorkerRpcSerializer.JsonOptions) ?? [];
        }
        catch (Exception ex)
        {
            stderr.WriteLine($"Failed to parse appIds JSON: {ex.Message}");
            appIds = [];
        }

        if (appIds.Length == 0)
        {
            stdout.WriteLine("[]");
            return 0;
        }

        var locator = PlatformServiceFactory.CreateSteamLocator();
        using var bridge = PlatformServiceFactory.CreateSteamClientBridge(locator);

        try
        {
            bridge.Initialize(appId: 0);
            string lang = bridge.GetCurrentGameLanguage();
            var resolved = new List<SteamAppMetadata>(appIds.Length);
            var missingOwned = new HashSet<uint>();

            foreach (uint id in appIds.Distinct())
            {
                if (id == 0)
                {
                    continue;
                }

                bool owned = bridge.IsSubscribedApp(id);
                string? name = bridge.GetAppData(id, "name");
                if (owned && string.IsNullOrWhiteSpace(name))
                {
                    missingOwned.Add(id);
                }

                resolved.Add(ReadMetadata(bridge, id, owned, name, lang));
            }

            // If any owned app hadn't populated in local memory yet, briefly pump AppDataChanged callbacks and retry.
            if (missingOwned.Count > 0)
            {
                for (int i = 0; i < 10 && !ct.IsCancellationRequested; i++)
                {
                    bridge.DrainCallbacks();
                    await Task.Delay(30, ct).ConfigureAwait(false);
                }

                for (int i = 0; i < resolved.Count; i++)
                {
                    var item = resolved[i];
                    if (string.IsNullOrWhiteSpace(item.Name) && missingOwned.Contains(item.AppId))
                    {
                        string? retryName = bridge.GetAppData(item.AppId, "name");
                        if (!string.IsNullOrWhiteSpace(retryName))
                        {
                            resolved[i] = ReadMetadata(bridge, item.AppId, item.IsOwned, retryName, lang);
                        }
                    }
                }
            }

            stdout.WriteLine(JsonSerializer.Serialize(resolved, WorkerRpcSerializer.JsonOptions));
            return 0;
        }
        catch (Exception ex)
        {
            stderr.WriteLine(ex.Message);
            stdout.WriteLine("[]");
            return 1;
        }
    }

    private static SteamAppMetadata ReadMetadata(
        NativeSteamClientBridge bridge,
        uint appId,
        bool owned,
        string? name,
        string language)
    {
        string? cleanName = NullIfEmpty(name);
        if (!owned && cleanName is null)
        {
            return new SteamAppMetadata(appId, null, null, false, null, null, null);
        }

        bool isEnglish = string.Equals(language, "english", StringComparison.OrdinalIgnoreCase);
        string? type = bridge.GetAppData(appId, "type");
        string? header = NullIfEmpty(bridge.GetAppData(appId, $"header_image/{language}"))
            ?? (isEnglish ? null : NullIfEmpty(bridge.GetAppData(appId, "header_image/english")));
        string? capsule = NullIfEmpty(bridge.GetAppData(appId, $"small_capsule/{language}"))
            ?? (isEnglish ? null : NullIfEmpty(bridge.GetAppData(appId, "small_capsule/english")));
        string? logo = NullIfEmpty(bridge.GetAppData(appId, "logo"));

        return new SteamAppMetadata(
            AppId: appId,
            Name: cleanName,
            AppType: NullIfEmpty(type),
            IsOwned: owned,
            HeaderImageAsset: header,
            CapsuleImageAsset: capsule,
            LogoHash: logo);
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
