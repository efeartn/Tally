using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Locates Steam on Windows via Win32 Registry APIs (advapi32) and inspects ActiveProcess for running status.
/// </summary>
public sealed class WindowsSteamLocator : ISteamLocator
{
    private const string SteamSubKey = @"Software\Valve\Steam";
    private const string ActiveProcessSubKey = @"Software\Valve\Steam\ActiveProcess";
    private const string Wow64SteamSubKey = @"SOFTWARE\WOW6432Node\Valve\Steam";

    public SteamInstallation? LocateInstallation()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        string? installPath = NormalizePath(ReadRegistryString(NativeMethods.HKEY_CURRENT_USER, SteamSubKey, "SteamPath"));
        string? steamExe = NormalizePath(ReadRegistryString(NativeMethods.HKEY_CURRENT_USER, SteamSubKey, "SteamExe"));

        if (string.IsNullOrWhiteSpace(installPath))
        {
            installPath = NormalizePath(ReadRegistryString(NativeMethods.HKEY_LOCAL_MACHINE, Wow64SteamSubKey, "InstallPath"));
        }

        if (string.IsNullOrWhiteSpace(installPath) || !Directory.Exists(installPath))
        {
            return null;
        }

        string dllValueName = Environment.Is64BitProcess ? "SteamClientDll64" : "SteamClientDll";
        string? clientDll = NormalizePath(ReadRegistryString(NativeMethods.HKEY_CURRENT_USER, ActiveProcessSubKey, dllValueName));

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

        uint activeUserId = ReadRegistryUInt32(NativeMethods.HKEY_CURRENT_USER, ActiveProcessSubKey, "ActiveUser");
        return new SteamInstallation(installPath, clientDll, steamExe, activeUserId);
    }

    public SteamClientStatus GetClientStatus()
    {
        if (!OperatingSystem.IsWindows())
        {
            return new SteamClientStatus(false, false, null, 0, null);
        }

        var install = LocateInstallation();
        int rawPid = ReadRegistryInt32(NativeMethods.HKEY_CURRENT_USER, ActiveProcessSubKey, "pid");
        uint activeUserId = install?.ActiveUserId ?? ReadRegistryUInt32(NativeMethods.HKEY_CURRENT_USER, ActiveProcessSubKey, "ActiveUser");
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
                            char[] buf = ArrayPool<char>.Shared.Rent(512);
                            try
                            {
                                int size = buf.Length;
                                exited = !NativeMethods.QueryFullProcessImageName(limited, 0, buf, ref size);
                            }
                            finally
                            {
                                ArrayPool<char>.Shared.Return(buf);
                            }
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

    private static string? ReadRegistryString(IntPtr rootHive, string subKey, string valueName)
    {
        if (!TryReadRegistryValue(rootHive, subKey, valueName, out uint type, out byte[] data))
        {
            return null;
        }

        if (type is NativeMethods.REG_SZ or NativeMethods.REG_EXPAND_SZ)
        {
            string value = Encoding.Unicode.GetString(data).TrimEnd('\0');
            if (type == NativeMethods.REG_EXPAND_SZ)
            {
                value = Environment.ExpandEnvironmentVariables(value);
            }
            return value;
        }

        return null;
    }

    private static int ReadRegistryInt32(IntPtr rootHive, string subKey, string valueName)
    {
        if (!TryReadRegistryValue(rootHive, subKey, valueName, out uint type, out byte[] data))
        {
            return 0;
        }

        if (type == NativeMethods.REG_DWORD && data.Length >= 4)
        {
            return BinaryPrimitives.ReadInt32LittleEndian(data);
        }

        if (type is NativeMethods.REG_SZ or NativeMethods.REG_EXPAND_SZ)
        {
            string raw = Encoding.Unicode.GetString(data).TrimEnd('\0');
            if (int.TryParse(raw, out int parsed))
            {
                return parsed;
            }
        }

        return 0;
    }

    private static uint ReadRegistryUInt32(IntPtr rootHive, string subKey, string valueName)
    {
        if (!TryReadRegistryValue(rootHive, subKey, valueName, out uint type, out byte[] data))
        {
            return 0;
        }

        if (type == NativeMethods.REG_DWORD && data.Length >= 4)
        {
            return BinaryPrimitives.ReadUInt32LittleEndian(data);
        }

        if (type is NativeMethods.REG_SZ or NativeMethods.REG_EXPAND_SZ)
        {
            string raw = Encoding.Unicode.GetString(data).TrimEnd('\0');
            if (uint.TryParse(raw, out uint parsed))
            {
                return parsed;
            }
        }

        return 0;
    }

    private static bool TryReadRegistryValue(
        IntPtr rootHive,
        string subKey,
        string valueName,
        out uint type,
        out byte[] data)
    {
        type = 0;
        data = [];

        if (NativeMethods.RegOpenKeyEx(rootHive, subKey, 0, NativeMethods.KEY_READ, out IntPtr hKey) != 0 ||
            hKey == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            uint size = 0;
            int querySizeStatus = NativeMethods.RegQueryValueEx(hKey, valueName, IntPtr.Zero, out type, null, ref size);
            if (querySizeStatus != 0 || size == 0 || size > 65536)
            {
                return false;
            }

            byte[] buffer = new byte[size];
            int queryDataStatus = NativeMethods.RegQueryValueEx(hKey, valueName, IntPtr.Zero, out type, buffer, ref size);
            if (queryDataStatus != 0 || size == 0)
            {
                return false;
            }

            data = size == buffer.Length ? buffer : buffer.AsSpan(0, (int)size).ToArray();
            return true;
        }
        finally
        {
            _ = NativeMethods.RegCloseKey(hKey);
        }
    }

    private static string? NormalizePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }
        return raw.Trim().Replace('/', Path.DirectorySeparatorChar);
    }
}
