using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Locates Steam on Windows via HKCU/HKLM Registry keys and inspects ActiveProcess for running status.
/// </summary>
public sealed class WindowsSteamLocator : ISteamLocator
{
    private const string SteamSubKey = @"Software\Valve\Steam";
    private const string ActiveProcessSubKey = @"Software\Valve\Steam\ActiveProcess";
    private const string Wow64SteamSubKey = @"SOFTWARE\WOW6432Node\Valve\Steam";

    public SteamInstallation? LocateInstallation()
    {
        using var hkcuSteam = Registry.CurrentUser.OpenSubKey(SteamSubKey);
        string? installPath = NormalizePath(hkcuSteam?.GetValue("SteamPath") as string);
        string? steamExe = NormalizePath(hkcuSteam?.GetValue("SteamExe") as string);

        if (string.IsNullOrWhiteSpace(installPath))
        {
            using var hklmSteam = Registry.LocalMachine.OpenSubKey(Wow64SteamSubKey);
            installPath = NormalizePath(hklmSteam?.GetValue("InstallPath") as string);
        }

        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
        {
            return null;
        }

        using var activeKey = Registry.CurrentUser.OpenSubKey(ActiveProcessSubKey);
        string dllValueName = Environment.Is64BitProcess ? "SteamClientDll64" : "SteamClientDll";
        string? clientDll = NormalizePath(activeKey?.GetValue(dllValueName) as string);

        if (string.IsNullOrWhiteSpace(clientDll) || !File.Exists(clientDll))
        {
            string expectedName = Environment.Is64BitProcess ? "steamclient64.dll" : "steamclient.dll";
            string fallbackDll = Path.Combine(installPath, expectedName);
            clientDll = File.Exists(fallbackDll) ? fallbackDll : null;
        }

        if (string.IsNullOrWhiteSpace(steamExe))
        {
            string candidateExe = Path.Combine(installPath, "steam.exe");
            steamExe = File.Exists(candidateExe) ? candidateExe : null;
        }

        uint activeUserId = ReadUInt32Value(activeKey, "ActiveUser");
        return new SteamInstallation(installPath, clientDll, steamExe, activeUserId);
    }

    public SteamClientStatus GetClientStatus()
    {
        var install = LocateInstallation();
        using var activeKey = Registry.CurrentUser.OpenSubKey(ActiveProcessSubKey);

        int rawPid = ReadInt32Value(activeKey, "pid");
        uint activeUserId = ReadUInt32Value(activeKey, "ActiveUser");
        bool isRunning = false;
        int? livePid = null;

        if (rawPid > 0)
        {
            try
            {
                using var process = Process.GetProcessById(rawPid);
                if (process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))
                {
                    bool exited = false;
                    try
                    {
                        exited = process.HasExited;
                    }
                    catch
                    {
                        // Elevated steam.exe denies full query handle; verify via LIMITED_INFORMATION if accessible.
                        using var limited = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, rawPid);
                        if (!limited.IsInvalid)
                        {
                            var buf = new char[512];
                            int size = buf.Length;
                            exited = !NativeMethods.QueryFullProcessImageName(limited, 0, buf, ref size);
                        }
                    }

                    if (!exited)
                    {
                        isRunning = true;
                        livePid = rawPid;
                    }
                }
            }
            catch
            {
                // Steam process exited or does not exist.
            }
        }

        return new SteamClientStatus(
            IsInstalled: install is not null,
            IsRunning: isRunning,
            ProcessId: livePid,
            ActiveUserId: activeUserId,
            InstallPath: install?.InstallPath);
    }

    private static string? NormalizePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        return raw.Trim().Replace('/', Path.DirectorySeparatorChar);
    }

    private static int ReadInt32Value(RegistryKey? key, string valueName)
    {
        object? val = key?.GetValue(valueName);
        return val switch
        {
            int i => i,
            uint u => unchecked((int)u),
            long l => unchecked((int)l),
            string s when int.TryParse(s, out int parsed) => parsed,
            _ => 0,
        };
    }

    private static uint ReadUInt32Value(RegistryKey? key, string valueName)
    {
        object? val = key?.GetValue(valueName);
        return val switch
        {
            int i => unchecked((uint)i),
            uint u => u,
            long l => unchecked((uint)l),
            string s when uint.TryParse(s, out uint parsed) => parsed,
            _ => 0,
        };
    }
}
