using System.Buffers;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Tally.App.Platform.Unix;
using Tally.App.Platform.Windows;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform;

/// <summary>
/// Cross-platform process guard that detects running Steam games and VAC/anti-cheat processes across
/// Windows (Toolhelp32), Linux (/proc + Wine/Proton cmdlines), and macOS (libproc) with low overhead.
/// </summary>
public sealed class CrossPlatformGameProcessGuard : IGameProcessGuard
{
    private static readonly HashSet<string> SkippedSystemProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "smss", "csrss", "wininit", "services", "lsass", "svchost",
        "fontdrvhost", "dwm", "conhost", "explorer", "RuntimeBroker", "SearchHost", "SearchIndexer",
        "sihost", "ctfmon", "audiodg", "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "WmiPrvSE", "dllhost", "taskhostw", "spoolsv", "MsMpEng", "NisSrv", "SecurityHealthService",
        "chrome", "msedge", "firefox", "brave", "opera", "discord", "Spotify", "Code", "devenv",
        "WindowsTerminal", "powershell", "pwsh", "cmd", "dotnet", "steam", "steamwebhelper", "steamservice",
        "systemd", "dbus-daemon", "gnome-shell", "plasmashell", "pipewire", "pulseaudio", "Xorg", "Xwayland",
        "launchd", "WindowServer", "Finder", "Dock", "loginwindow", "Safari", "steam_osx", "Steam Helper",
        "bash", "zsh", "sh", "Tally",
    };

    private static readonly HashSet<string> WineOrProtonHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "wine", "wine64", "wine-preloader", "wine64-preloader", "wineserver", "pressure-vessel", "proton",
    };

    private static readonly HashSet<string> VacProtectedExecutableNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs2",
        "csgo",
        "cstrike_win64",
        "cstrike_linux64",
        "dota2",
        "tf_win64",
        "tf_linux64",
        "tf_osx",
        "tf",
        "hl",
        "hl2",
        "hl2_linux",
        "hl2_osx",
        "deadlock",
        "left4dead2",
        "left4dead2_linux",
        "rustclient",
        "rust",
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
        "/steamapps/common/Steamworks Shared/",
        "/steamapps/common/SteamVR/",
        "/steamapps/common/wallpaper_engine/",
        "/steamapps/common/SteamLinuxRuntime",
    ];

    public RunningGameCheckResult CheckRunningGames(IReadOnlyList<SteamGame> knownGames, Func<int, bool> isOwnWorkerPid)
    {
        ArgumentNullException.ThrowIfNull(knownGames);
        ArgumentNullException.ThrowIfNull(isOwnWorkerPid);

        int currentPid = Environment.ProcessId;
        IReadOnlyList<RunningProcessSnapshot> snapshots = OperatingSystem.IsWindows()
            ? EnumerateWindowsProcesses(currentPid, isOwnWorkerPid)
            : OperatingSystem.IsLinux()
                ? EnumerateLinuxProcesses(currentPid, isOwnWorkerPid)
                : OperatingSystem.IsMacOS()
                    ? EnumerateMacProcesses(currentPid, isOwnWorkerPid)
                    : [];

        return EvaluateRunningProcesses(snapshots, knownGames);
    }

    private static List<RunningProcessSnapshot> EnumerateWindowsProcesses(int currentPid, Func<int, bool> isOwnWorkerPid)
    {
        var snapshots = new List<RunningProcessSnapshot>(32);
        using var snap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
        if (snap.IsInvalid)
        {
            return snapshots;
        }

        var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
        if (NativeMethods.Process32First(snap, ref entry))
        {
            char[] pathBuffer = ArrayPool<char>.Shared.Rent(1024);
            try
            {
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

                    string? exePath = TryGetWindowsProcessExecutablePath(pid, pathBuffer);
                    snapshots.Add(new RunningProcessSnapshot(pid, procName, exePath));
                }
                while (NativeMethods.Process32Next(snap, ref entry));
            }
            finally
            {
                ArrayPool<char>.Shared.Return(pathBuffer);
            }
        }

        return snapshots;
    }

    private static List<RunningProcessSnapshot> EnumerateLinuxProcesses(int currentPid, Func<int, bool> isOwnWorkerPid)
    {
        var snapshots = new List<RunningProcessSnapshot>(32);
        if (!Directory.Exists("/proc"))
        {
            return snapshots;
        }

        try
        {
            foreach (string procDir in Directory.EnumerateDirectories("/proc"))
            {
                string dirName = Path.GetFileName(procDir);
                if (!int.TryParse(dirName, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) ||
                    pid <= 1 ||
                    pid == currentPid ||
                    isOwnWorkerPid(pid))
                {
                    continue;
                }

                string? comm = TryReadLinuxProcFile(Path.Combine(procDir, "comm"));
                string procName = comm ?? string.Empty;
                if (SkippedSystemProcesses.Contains(procName))
                {
                    continue;
                }

                string? exePath = TryResolveLinuxExeLink(Path.Combine(procDir, "exe"));
                if (string.IsNullOrWhiteSpace(procName) && !string.IsNullOrWhiteSpace(exePath))
                {
                    procName = Path.GetFileNameWithoutExtension(exePath);
                }

                // For Wine / Proton hosts, parse /proc/<pid>/cmdline to uncover the actual hosted Windows game executable.
                if (WineOrProtonHosts.Contains(procName) ||
                    (!string.IsNullOrWhiteSpace(exePath) && exePath.Contains("proton", StringComparison.OrdinalIgnoreCase)))
                {
                    if (TryExtractWineHostedExecutable(Path.Combine(procDir, "cmdline"), out string? hostedExePath, out string? hostedName))
                    {
                        exePath = hostedExePath;
                        if (!string.IsNullOrWhiteSpace(hostedName))
                        {
                            procName = hostedName;
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(procName) || SkippedSystemProcesses.Contains(procName))
                {
                    continue;
                }

                snapshots.Add(new RunningProcessSnapshot(pid, procName, exePath));
            }
        }
        catch
        {
            // Ignore transient /proc permissions errors.
        }

        return snapshots;
    }

    private static List<RunningProcessSnapshot> EnumerateMacProcesses(int currentPid, Func<int, bool> isOwnWorkerPid)
    {
        var all = UnixNativeMethods.EnumerateMacProcesses();
        var filtered = new List<RunningProcessSnapshot>(all.Count);
        foreach (var proc in all)
        {
            if (proc.ProcessId <= 1 || proc.ProcessId == currentPid || isOwnWorkerPid(proc.ProcessId))
            {
                continue;
            }

            string baseName = Path.GetFileNameWithoutExtension(proc.ProcessName);
            if (string.IsNullOrWhiteSpace(baseName) || SkippedSystemProcesses.Contains(baseName) || SkippedSystemProcesses.Contains(proc.ProcessName))
            {
                continue;
            }

            filtered.Add(new RunningProcessSnapshot(proc.ProcessId, baseName, proc.ExecutablePath));
        }

        return filtered;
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

            string normalized = NormalizePathForComparison(g.InstallPath);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                continue;
            }

            string withTrailing = EnsureTrailingForwardSlash(normalized);
            string trimmed = withTrailing.TrimEnd('/');
            int lastSlash = trimmed.LastIndexOf('/');
            string folderName = lastSlash >= 0 ? trimmed[(lastSlash + 1)..] : trimmed;
            installedGames.Add((g, withTrailing, folderName));
        }

        var warnings = new List<RunningGameWarning>();
        foreach (var proc in processes)
        {
            bool isVacExe = VacProtectedExecutableNames.Contains(proc.ProcessName);
            SteamGame? matchedGame = null;
            bool insideSteamCommon = false;

            if (!string.IsNullOrWhiteSpace(proc.ExecutablePath))
            {
                string normalizedExePath = NormalizePathForComparison(proc.ExecutablePath);
                bool isIgnoredSubfolder = IgnoredSteamCommonSubfolders.Any(ignored =>
                    normalizedExePath.Contains(ignored, StringComparison.OrdinalIgnoreCase));

                if (!isIgnoredSubfolder)
                {
                    foreach (var candidate in installedGames)
                    {
                        if (normalizedExePath.StartsWith(candidate.NormalizedDir, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedGame = candidate.Game;
                            break;
                        }
                    }

                    insideSteamCommon = normalizedExePath.Contains(
                        "/steamapps/common/",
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

    internal static string NormalizePathForComparison(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string s = path.Trim().Replace('\\', '/');
        while (s.Contains("//", StringComparison.Ordinal))
        {
            s = s.Replace("//", "/", StringComparison.Ordinal);
        }
        return s;
    }

    private static string EnsureTrailingForwardSlash(string path) =>
        path.EndsWith('/') ? path : path + '/';

    private static string? TryGetWindowsProcessExecutablePath(int pid, char[] buffer)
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

    private static string? TryReadLinuxProcFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryResolveLinuxExeLink(string exeLinkPath)
    {
        try
        {
            FileSystemInfo? target = File.ResolveLinkTarget(exeLinkPath, returnFinalTarget: true);
            return target?.FullName;
        }
        catch
        {
            return null;
        }
    }

    internal static bool TryExtractWineHostedExecutable(string cmdlinePath, out string? hostedExePath, out string? hostedName)
    {
        hostedExePath = null;
        hostedName = null;

        try
        {
            if (!File.Exists(cmdlinePath))
            {
                return false;
            }

            byte[] raw = File.ReadAllBytes(cmdlinePath);
            if (raw.Length == 0)
            {
                return false;
            }

            string full = Encoding.UTF8.GetString(raw);
            foreach (string token in full.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = token.Trim();
                if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string normalized = trimmed.Replace('\\', '/');
                if (normalized.Length >= 3 &&
                    (normalized[0] == 'Z' || normalized[0] == 'z') &&
                    normalized[1] == ':' &&
                    normalized[2] == '/')
                {
                    normalized = normalized[2..];
                }

                hostedExePath = normalized;
                hostedName = Path.GetFileNameWithoutExtension(normalized);
                return !string.IsNullOrWhiteSpace(hostedName);
            }
        }
        catch
        {
            // Ignore unreadable /proc/<pid>/cmdline.
        }

        return false;
    }
}
