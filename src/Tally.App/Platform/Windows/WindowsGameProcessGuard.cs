using System.Diagnostics;
using System.IO;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform.Windows;

public sealed record RunningProcessSnapshot(int ProcessId, string ProcessName, string? ExecutablePath);

/// <summary>
/// Detects running Steam games and VAC/anti-cheat executables so stat edits can be blocked safely.
/// </summary>
public sealed class WindowsGameProcessGuard : IGameProcessGuard
{
    private static readonly HashSet<string> VacProtectedExecutableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs2",
        "csgo",
        "cstrike_win64",
        "dota2",
        "tf_win64",
        "tf",
        "hl",
        "hl2",
        "deadlock",
        "left4dead2",
        "rustclient",
        "gmod",
        "dayz_x64",
        "r5apex",
        "tslgame",
        "pubg",
        "cod",
        "destiny2",
        "unturned",
        "rainbowsix",
        "rainbowsix_be",
        "rainbowsix_vulkan",
        "gta5",
        "easyanticheat",
        "easyanticheat_eos",
        "beservice",
        "vgc",
    };

    private static readonly HashSet<uint> VacProtectedAppIds =
    [
        10,      // Counter-Strike
        240,     // Counter-Strike: Source
        440,     // Team Fortress 2
        550,     // Left 4 Dead 2
        570,     // Dota 2
        730,     // Counter-Strike 2
        4000,    // Garry's Mod
        221100,  // DayZ
        252490,  // Rust
        271590,  // GTA V
        304930,  // Unturned
        359550,  // Rainbow Six Siege
        578080,  // PUBG
        1172470, // Apex Legends
        1422450, // Deadlock
    ];

    private static readonly string[] IgnoredSteamCommonSubfolders =
    [
        $@"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}common{Path.DirectorySeparatorChar}Steamworks Shared{Path.DirectorySeparatorChar}",
        $@"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}common{Path.DirectorySeparatorChar}SteamVR{Path.DirectorySeparatorChar}",
        $@"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}common{Path.DirectorySeparatorChar}wallpaper_engine{Path.DirectorySeparatorChar}",
    ];

    public RunningGameCheckResult CheckRunningGames(IReadOnlyList<SteamGame> knownGames, Func<int, bool> isOwnWorkerPid)
    {
        ArgumentNullException.ThrowIfNull(knownGames);
        ArgumentNullException.ThrowIfNull(isOwnWorkerPid);

        int currentPid = Environment.ProcessId;
        var snapshots = new List<RunningProcessSnapshot>();
        var processes = Process.GetProcesses();

        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    if (proc.Id == currentPid || proc.Id <= 4 || isOwnWorkerPid(proc.Id))
                    {
                        continue;
                    }

                    string? exePath = TryGetProcessExecutablePath(proc.Id);
                    snapshots.Add(new RunningProcessSnapshot(proc.Id, proc.ProcessName, exePath));
                }
                catch
                {
                    // Ignore inaccessible or transient processes.
                }
            }
        }
        finally
        {
            foreach (var proc in processes)
            {
                proc.Dispose();
            }
        }

        return EvaluateRunningProcesses(snapshots, knownGames);
    }

    public static RunningGameCheckResult EvaluateRunningProcesses(
        IEnumerable<RunningProcessSnapshot> processes,
        IReadOnlyList<SteamGame> knownGames)
    {
        ArgumentNullException.ThrowIfNull(processes);
        ArgumentNullException.ThrowIfNull(knownGames);

        var installedGames = new List<(SteamGame Game, string NormalizedDir, string FolderName)>();
        foreach (var g in knownGames)
        {
            if (!g.IsInstalled || string.IsNullOrWhiteSpace(g.InstallPath))
            {
                continue;
            }
            try
            {
                string fullDir = EnsureTrailingSeparator(Path.GetFullPath(g.InstallPath));
                string folderName = Path.GetFileName(Path.TrimEndingDirectorySeparator(fullDir));
                installedGames.Add((g, fullDir, folderName));
            }
            catch
            {
                // Ignore malformed install path entries.
            }
        }

        var warnings = new List<RunningGameWarning>();
        foreach (var proc in processes)
        {
            bool isVacExe = VacProtectedExecutableNames.Contains(proc.ProcessName);
            SteamGame? matchedGame = null;
            bool insideSteamCommon = false;

            if (!string.IsNullOrWhiteSpace(proc.ExecutablePath))
            {
                string fullExePath;
                try
                {
                    fullExePath = Path.GetFullPath(proc.ExecutablePath);
                }
                catch
                {
                    fullExePath = proc.ExecutablePath;
                }

                foreach (var candidate in installedGames)
                {
                    if (fullExePath.StartsWith(candidate.NormalizedDir, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedGame = candidate.Game;
                        break;
                    }
                }

                insideSteamCommon =
                    fullExePath.Contains(
                        $"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}common{Path.DirectorySeparatorChar}",
                        StringComparison.OrdinalIgnoreCase) &&
                    !IgnoredSteamCommonSubfolders.Any(ignored =>
                        fullExePath.Contains(ignored, StringComparison.OrdinalIgnoreCase));
            }
            else if (!isVacExe)
            {
                // Fallback when an elevated game denies OpenProcess query: match process name against known installed game folders.
                foreach (var candidate in installedGames)
                {
                    if (string.Equals(proc.ProcessName, candidate.FolderName, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedGame = candidate.Game;
                        break;
                    }
                }
            }

            if (isVacExe || matchedGame is not null || insideSteamCommon)
            {
                bool isVac = isVacExe || (matchedGame is not null && VacProtectedAppIds.Contains(matchedGame.AppId));
                warnings.Add(new RunningGameWarning(
                    ProcessId: proc.ProcessId,
                    ProcessName: proc.ProcessName,
                    ExecutablePath: proc.ExecutablePath,
                    MatchedAppId: matchedGame?.AppId,
                    MatchedGameName: matchedGame?.Name,
                    IsVacProtected: isVac));
            }
        }

        return new RunningGameCheckResult(
            warnings
                .OrderByDescending(w => w.IsVacProtected)
                .ThenBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase)
                .ToList());
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar) ? path : path + Path.DirectorySeparatorChar;

    private static string? TryGetProcessExecutablePath(int pid)
    {
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new char[1024];
        int size = buffer.Length;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) && size > 0
            ? new string(buffer, 0, size)
            : null;
    }
}
