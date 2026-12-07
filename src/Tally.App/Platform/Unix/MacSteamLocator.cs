using System.Globalization;
using System.IO;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;

namespace Tally.App.Platform.Unix;

/// <summary>
/// Locates the macOS Steam client inside ~/Library/Application Support/Steam, resolves steamclient.dylib,
/// and detects whether steam_osx is actively running.
/// </summary>
public sealed class MacSteamLocator : ISteamLocator
{
    private readonly string _homeDirectory;
    private readonly Func<string, string?> _envLookup;
    private readonly Func<IReadOnlyList<RunningProcessSnapshot>> _processProvider;

    public MacSteamLocator()
        : this(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable,
            UnixNativeMethods.EnumerateMacProcesses)
    {
    }

    internal MacSteamLocator(
        string? homeDirectory,
        Func<string, string?> envLookup,
        Func<IReadOnlyList<RunningProcessSnapshot>> processProvider)
    {
        _homeDirectory = string.IsNullOrWhiteSpace(homeDirectory) ? "/" : homeDirectory;
        _envLookup = envLookup ?? (_ => null);
        _processProvider = processProvider ?? (() => []);
    }

    public SteamInstallation? LocateInstallation()
    {
        string? installPath = FindSteamInstallPath();
        if (string.IsNullOrWhiteSpace(installPath))
        {
            return null;
        }

        string? clientDylib = FindSteamClientDylib(installPath);
        string? steamExe = FindSteamExecutable(installPath);
        uint activeUserId = SteamLibraryScanner.ResolveLoginUsersAccountIds(installPath).FirstOrDefault();

        return new SteamInstallation(installPath, clientDylib, steamExe, activeUserId);
    }

    public SteamClientStatus GetClientStatus()
    {
        var install = LocateInstallation();
        int? livePid = FindRunningSteamPid(install?.InstallPath);
        uint activeUserId = install?.ActiveUserId ?? 0;

        return new SteamClientStatus(
            IsInstalled: install is not null,
            IsRunning: livePid is > 0,
            ProcessId: livePid,
            ActiveUserId: activeUserId,
            InstallPath: install?.InstallPath);
    }

    private string? FindSteamInstallPath()
    {
        string?[] candidates =
        [
            _envLookup("TALLY_STEAM_PATH"),
            _envLookup("STEAM_DIR"),
            Path.Combine(_homeDirectory, "Library", "Application Support", "Steam"),
            Path.Combine(_homeDirectory, ".local", "share", "Steam"),
        ];

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                string full = Path.GetFullPath(candidate.Trim());
                if (Directory.Exists(full) && HasSteamDataMarkers(full))
                {
                    return full;
                }
            }
            catch
            {
                // Ignore malformed directory candidate.
            }
        }

        return null;
    }

    private string? FindSteamClientDylib(string installPath)
    {
        string?[] candidates =
        [
            _envLookup("TALLY_STEAMCLIENT_PATH"),
            Path.Combine(installPath, "Steam.AppBundle", "Steam", "Contents", "MacOS", "steamclient.dylib"),
            "/Applications/Steam.app/Contents/MacOS/steamclient.dylib",
            Path.Combine(_homeDirectory, "Applications", "Steam.app", "Contents", "MacOS", "steamclient.dylib"),
            Path.Combine(installPath, "osx32", "steamclient.dylib"),
        ];

        foreach (string? candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                if (File.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch
            {
                // Ignore inaccessible candidate path.
            }
        }

        return null;
    }

    private string? FindSteamExecutable(string installPath)
    {
        string[] candidates =
        [
            Path.Combine(installPath, "Steam.AppBundle", "Steam", "Contents", "MacOS", "steam_osx"),
            "/Applications/Steam.app/Contents/MacOS/steam_osx",
            Path.Combine(_homeDirectory, "Applications", "Steam.app", "Contents", "MacOS", "steam_osx"),
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    private int? FindRunningSteamPid(string? installPath)
    {
        IReadOnlyList<RunningProcessSnapshot> processes;
        try
        {
            processes = _processProvider();
        }
        catch
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(installPath))
        {
            string pidPath = Path.Combine(installPath, "steam.pid");
            if (File.Exists(pidPath))
            {
                try
                {
                    string raw = File.ReadAllText(pidPath).Trim();
                    if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) && pid > 0)
                    {
                        var match = processes.FirstOrDefault(p => p.ProcessId == pid);
                        if (match is not null && IsSteamMainProcess(match))
                        {
                            return pid;
                        }
                    }
                }
                catch
                {
                    // Ignore transient PID file read errors.
                }
            }
        }

        foreach (var proc in processes)
        {
            if (proc.ProcessId > 0 && IsSteamMainProcess(proc))
            {
                return proc.ProcessId;
            }
        }

        return null;
    }

    internal static bool IsSteamMainProcess(RunningProcessSnapshot proc)
    {
        string name = proc.ProcessName ?? string.Empty;
        string normalizedPath = (proc.ExecutablePath ?? string.Empty).Replace('\\', '/');

        if (name.Contains("steamwebhelper", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Steam Helper", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("steamcmd", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("crashhandler", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("ipcserver", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.Contains("steamwebhelper", StringComparison.OrdinalIgnoreCase) ||
            normalizedPath.Contains("Steam Helper", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.Equals(name, "steam_osx", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (normalizedPath.EndsWith("/Contents/MacOS/steam_osx", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(name, "steam", StringComparison.OrdinalIgnoreCase) &&
               (normalizedPath.Contains("/Steam.app/", StringComparison.OrdinalIgnoreCase) ||
                normalizedPath.Contains("/Steam.AppBundle/", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasSteamDataMarkers(string dir) =>
        Directory.Exists(Path.Combine(dir, "steamapps")) ||
        Directory.Exists(Path.Combine(dir, "SteamApps")) ||
        Directory.Exists(Path.Combine(dir, "userdata")) ||
        Directory.Exists(Path.Combine(dir, "config")) ||
        Directory.Exists(Path.Combine(dir, "appcache")) ||
        Directory.Exists(Path.Combine(dir, "Steam.AppBundle"));
}
