using System.IO;
using System.Runtime.InteropServices;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform.Windows;

public sealed record RunningProcessSnapshot(int ProcessId, string ProcessName, string? ExecutablePath);

/// <summary>
/// Lightweight Win32 Toolhelp32 process guard that detects running Steam games and VAC/anti-cheat processes
/// with near-zero CPU and GC overhead (avoiding Process.GetProcesses() heap allocations).
/// </summary>
public sealed class WindowsGameProcessGuard : IGameProcessGuard
{
    private static readonly HashSet<string> SkippedSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "smss", "csrss", "wininit", "services", "lsass", "svchost",
        "fontdrvhost", "dwm", "conhost", "explorer", "RuntimeBroker", "SearchHost", "SearchIndexer",
        "sihost", "ctfmon", "audiodg", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "WmiPrvSE", "dllhost", "taskhostw", "spoolsv", "MsMpEng", "NisSrv", "SecurityHealthService",
        "chrome", "msedge", "firefox", "brave", "opera", "discord", "Spotify", "Code", "devenv",
        "WindowsTerminal", "powershell", "pwsh", "cmd", "dotnet", "steam", "steamwebhelper", "steamservice",
    };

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
        var snapshots = new List<RunningProcessSnapshot>(32);

        using var snap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
        if (snap.IsInvalid)
        {
            return new RunningGameCheckResult([]);
        }

        var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
        if (NativeMethods.Process32First(snap, ref entry))
        {
            char[] pathBuffer = new char[1024];
            do
            {
                int pid = unchecked((int)entry.th32ProcessID);
                if (pid <= 4 || pid == currentPid || isOwnWorkerPid(pid))
                {
                    continue;
                }

                string exeFile = entry.szExeFile ?? string.Empty;
                string procName = Path.GetFileNameWithoutExtension(exeFile);
                if (string.IsNullOrEmpty(procName) || SkippedSystemProcesses.Contains(procName))
                {
                    continue;
                }

                // If process is already a known VAC executable name, no need to call OpenProcess unless path is available.
                string? exePath = TryGetProcessExecutablePath(pid, pathBuffer);
                snapshots.Add(new RunningProcessSnapshot(pid, procName, exePath));
            }
            while (NativeMethods.Process32Next(snap, ref entry));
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

                bool isIgnoredSubfolder = IgnoredSteamCommonSubfolders.Any(ignored =>
                    fullExePath.Contains(ignored, StringComparison.OrdinalIgnoreCase));

                if (!isIgnoredSubfolder)
                {
                    foreach (var candidate in installedGames)
                    {
                        if (fullExePath.StartsWith(candidate.NormalizedDir, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedGame = candidate.Game;
                            break;
                        }
                    }

                    insideSteamCommon = fullExePath.Contains(
                        $"{Path.DirectorySeparatorChar}steamapps{Path.DirectorySeparatorChar}common{Path.DirectorySeparatorChar}",
                        StringComparison.OrdinalIgnoreCase);
                }
            }
            else if (!isVacExe)
            {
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

    private static string? TryGetProcessExecutablePath(int pid, char[] buffer)
    {
        using var handle = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle.IsInvalid)
        {
            return null;
        }

        int size = buffer.Length;
        return NativeMethods.QueryFullProcessImageName(handle, 0, buffer, ref size) && size > 0
            ? new string(buffer, 0, size)
            : null;
    }
}
