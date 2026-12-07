using System.Globalization;
using System.IO;
using Tally.Core.Abstractions;
using Tally.Core.Library;
using Tally.Core.Models;

namespace Tally.App.Platform.Unix;

/// <summary>
/// Locates native, Flatpak, and Snap Steam installations on Linux along with steamclient.so and active PID status.
/// </summary>
public sealed class LinuxSteamLocator : ISteamLocator
{
    private readonly string _homeDirectory;
    private readonly Func<string, string?> _envLookup;
    private readonly string _procRoot;

    public LinuxSteamLocator()
        : this(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable,
            "/proc")
    {
    }

    internal LinuxSteamLocator(string? homeDirectory, Func<string, string?> envLookup, string procRoot)
    {
        _homeDirectory = string.IsNullOrWhiteSpace(homeDirectory) ? "/" : homeDirectory;
        _envLookup = envLookup ?? (_ => null);
        _procRoot = string.IsNullOrWhiteSpace(procRoot) ? "/proc" : procRoot;
    }

    public SteamInstallation? LocateInstallation()
    {
        string? installPath = FindSteamInstallPath();
        if (string.IsNullOrWhiteSpace(installPath))
        {
            return null;
        }

        string? clientDll = FindSteamClientSo(installPath);
        string? steamExe = FindSteamExecutable(installPath);
        uint activeUserId = SteamLibraryScanner.ResolveLoginUsersAccountIds(installPath).FirstOrDefault();

        return new SteamInstallation(installPath, clientDll, steamExe, activeUserId);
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
        var candidates = new List<string?>
        {
            _envLookup("TALLY_STEAM_PATH"),
            _envLookup("STEAM_DIR"),
            Path.Combine(_homeDirectory, ".steam", "steam"),
            Path.Combine(_homeDirectory, ".local", "share", "Steam"),
            Path.Combine(_homeDirectory, ".steam", "root"),
            Path.Combine(_homeDirectory, ".steam", "debian-installation"),
            Path.Combine(_homeDirectory, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam"),
            Path.Combine(_homeDirectory, ".var", "app", "com.valvesoftware.Steam", ".steam", "steam"),
            Path.Combine(_homeDirectory, "snap", "steam", "common", ".local", "share", "Steam"),
            Path.Combine(_homeDirectory, "snap", "steam", "common", ".steam", "steam"),
        };

        foreach (string? rawCandidate in candidates)
        {
            string? resolved = TryResolveDirectory(rawCandidate);
            if (resolved is not null && HasSteamDataMarkers(resolved))
            {
                return resolved;
            }
        }

        return null;
    }

    private string? FindSteamClientSo(string installPath)
    {
        var candidates = new List<string?>
        {
            _envLookup("TALLY_STEAMCLIENT_PATH"),
            Path.Combine(_homeDirectory, ".steam", "sdk64", "steamclient.so"),
            Path.Combine(installPath, "linux64", "steamclient.so"),
            Path.Combine(_homeDirectory, ".steam", "steam", "linux64", "steamclient.so"),
            Path.Combine(_homeDirectory, ".local", "share", "Steam", "linux64", "steamclient.so"),
            Path.Combine(_homeDirectory, ".var", "app", "com.valvesoftware.Steam", ".steam", "sdk64", "steamclient.so"),
            Path.Combine(_homeDirectory, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam", "linux64", "steamclient.so"),
            Path.Combine(_homeDirectory, "snap", "steam", "common", ".steam", "sdk64", "steamclient.so"),
            Path.Combine(_homeDirectory, "snap", "steam", "common", ".local", "share", "Steam", "linux64", "steamclient.so"),
        };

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
            Path.Combine(installPath, "steam.sh"),
            Path.Combine(installPath, "ubuntu12_32", "steam"),
            Path.Combine(_homeDirectory, ".steam", "steam.sh"),
        ];

        return candidates.FirstOrDefault(File.Exists);
    }

    private int? FindRunningSteamPid(string? installPath)
    {
        var pidFiles = new List<string>
        {
            Path.Combine(_homeDirectory, ".steam", "steam.pid"),
            Path.Combine(_homeDirectory, ".var", "app", "com.valvesoftware.Steam", ".steam", "steam.pid"),
            Path.Combine(_homeDirectory, "snap", "steam", "common", ".steam", "steam.pid"),
        };

        if (!string.IsNullOrWhiteSpace(installPath))
        {
            pidFiles.Add(Path.Combine(installPath, "steam.pid"));
            string? parent = Path.GetDirectoryName(installPath);
            if (!string.IsNullOrWhiteSpace(parent))
            {
                pidFiles.Add(Path.Combine(parent, "steam.pid"));
            }
        }

        foreach (string pidFile in pidFiles.Distinct(StringComparer.Ordinal))
        {
            if (!File.Exists(pidFile))
            {
                continue;
            }

            try
            {
                string raw = File.ReadAllText(pidFile).Trim();
                if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) &&
                    pid > 0 &&
                    IsLiveSteamProcess(pid))
                {
                    return pid;
                }
            }
            catch
            {
                // Ignore transient PID read error.
            }
        }

        if (!Directory.Exists(_procRoot))
        {
            return null;
        }

        try
        {
            foreach (string procDir in Directory.EnumerateDirectories(_procRoot))
            {
                string name = Path.GetFileName(procDir);
                if (!int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid) || pid <= 0)
                {
                    continue;
                }

                if (IsLiveSteamProcess(pid))
                {
                    return pid;
                }
            }
        }
        catch
        {
            // Ignore /proc enumeration errors.
        }

        return null;
    }

    private bool IsLiveSteamProcess(int pid)
    {
        string procDir = Path.Combine(_procRoot, pid.ToString(CultureInfo.InvariantCulture));
        if (!Directory.Exists(procDir))
        {
            return false;
        }

        string? comm = TryReadProcText(Path.Combine(procDir, "comm"));
        if (!string.IsNullOrWhiteSpace(comm))
        {
            if (IsExcludedSteamHelper(comm))
            {
                return false;
            }

            if (string.Equals(comm, "steam", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string? cmdlineFirstArg = TryReadCmdlineFirstArg(Path.Combine(procDir, "cmdline"));
        if (!string.IsNullOrWhiteSpace(cmdlineFirstArg))
        {
            string exeName = Path.GetFileName(cmdlineFirstArg.Replace('\\', '/'));
            if (!IsExcludedSteamHelper(exeName) &&
                string.Equals(exeName, "steam", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsExcludedSteamHelper(string name) =>
        name.Contains("steamwebhelper", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("steamservice", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("steam-runtime", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("steamcmd", StringComparison.OrdinalIgnoreCase);

    private static string? TryReadProcText(string path)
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

    private static string? TryReadCmdlineFirstArg(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length == 0)
            {
                return null;
            }

            int nul = Array.IndexOf(bytes, (byte)0);
            int len = nul >= 0 ? nul : bytes.Length;
            return len == 0 ? null : System.Text.Encoding.UTF8.GetString(bytes, 0, len).Trim();
        }
        catch
        {
            return null;
        }
    }

    private static string? TryResolveDirectory(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return null;
        }

        try
        {
            string full = Path.GetFullPath(candidate.Trim());
            FileSystemInfo? target = Directory.ResolveLinkTarget(full, returnFinalTarget: true);
            if (target is { Exists: true })
            {
                return Path.GetFullPath(target.FullName);
            }

            return Directory.Exists(full) ? full : null;
        }
        catch
        {
            return Directory.Exists(candidate) ? Path.GetFullPath(candidate) : null;
        }
    }

    private static bool HasSteamDataMarkers(string dir) =>
        Directory.Exists(Path.Combine(dir, "steamapps")) ||
        Directory.Exists(Path.Combine(dir, "SteamApps")) ||
        Directory.Exists(Path.Combine(dir, "userdata")) ||
        Directory.Exists(Path.Combine(dir, "config")) ||
        Directory.Exists(Path.Combine(dir, "appcache"));
}
