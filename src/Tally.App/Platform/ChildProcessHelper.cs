using System.Diagnostics;
using System.IO;

namespace Tally.App.Platform;

internal static class ChildProcessHelper
{
    public static void ConfigureSelfSpawn(
        ProcessStartInfo psi,
        string? steamClientLibPath,
        params string[] args)
    {
        ArgumentNullException.ThrowIfNull(psi);

        string exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Cannot determine current executable path for child process spawn.");

        psi.FileName = exePath;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;

        // When launched via `dotnet Tally.dll` (e.g., dev/test runs), pass entry assembly path first.
        string exeBaseName = Path.GetFileNameWithoutExtension(exePath);
        if (string.Equals(exeBaseName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            string? entryDll = Environment.GetCommandLineArgs().FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(entryDll) &&
                entryDll.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                psi.ArgumentList.Add(entryDll);
            }
        }

        foreach (string arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        if (!string.IsNullOrWhiteSpace(steamClientLibPath))
        {
            string? libDir = Path.GetDirectoryName(steamClientLibPath);
            if (!string.IsNullOrWhiteSpace(libDir))
            {
                if (OperatingSystem.IsLinux())
                {
                    PrependSearchPath(psi, "LD_LIBRARY_PATH", libDir);
                }
                else if (OperatingSystem.IsMacOS())
                {
                    PrependSearchPath(psi, "DYLD_LIBRARY_PATH", libDir);
                }
            }
        }
    }

    private static void PrependSearchPath(ProcessStartInfo psi, string envVar, string dir)
    {
        string? existing = psi.Environment.TryGetValue(envVar, out string? current)
            ? current
            : Environment.GetEnvironmentVariable(envVar);

        psi.Environment[envVar] = string.IsNullOrWhiteSpace(existing)
            ? dir
            : $"{dir}:{existing}";
    }
}
