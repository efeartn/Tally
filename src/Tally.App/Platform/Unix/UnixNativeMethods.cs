using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Tally.App.Platform.Unix;

internal static class UnixNativeMethods
{
    private const int ProcPidPathInfoMaxSize = 4096;

    [DllImport("libc", EntryPoint = "getppid")]
    private static extern int NativeGetParentProcessId();

    [DllImport("libproc", EntryPoint = "proc_listallpids", SetLastError = true)]
    private static extern int ProcListAllPids(IntPtr buffer, int byteSize);

    [DllImport("libproc", EntryPoint = "proc_pidpath", SetLastError = true)]
    private static extern int ProcPidPath(int pid, IntPtr buffer, uint bufferSize);

    public static int GetParentProcessId()
    {
        if (OperatingSystem.IsWindows())
        {
            return -1;
        }

        try
        {
            return NativeGetParentProcessId();
        }
        catch
        {
            return -1;
        }
    }

    public static IReadOnlyList<RunningProcessSnapshot> EnumerateMacProcesses()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }

        try
        {
            int estimatedCount = ProcListAllPids(IntPtr.Zero, 0);
            if (estimatedCount > 0)
            {
                int capacity = Math.Clamp(estimatedCount + 64, 128, 32768);
                int byteSize = capacity * sizeof(int);
                IntPtr pidBuffer = Marshal.AllocHGlobal(byteSize);
                IntPtr pathBuffer = Marshal.AllocHGlobal(ProcPidPathInfoMaxSize);
                try
                {
                    int actualCount = ProcListAllPids(pidBuffer, byteSize);
                    if (actualCount > 0)
                    {
                        int safeCount = Math.Min(actualCount, capacity);
                        var results = new List<RunningProcessSnapshot>(safeCount);
                        var seen = new HashSet<int>();

                        for (int i = 0; i < safeCount; i++)
                        {
                            int pid = Marshal.ReadInt32(pidBuffer, i * sizeof(int));
                            if (pid <= 0 || !seen.Add(pid))
                            {
                                continue;
                            }

                            int pathLen = ProcPidPath(pid, pathBuffer, ProcPidPathInfoMaxSize);
                            if (pathLen <= 0)
                            {
                                continue;
                            }

                            string? exePath = Marshal.PtrToStringUTF8(pathBuffer, pathLen);
                            if (string.IsNullOrWhiteSpace(exePath))
                            {
                                continue;
                            }

                            string procName = Path.GetFileName(exePath);
                            if (string.IsNullOrWhiteSpace(procName))
                            {
                                continue;
                            }

                            results.Add(new RunningProcessSnapshot(pid, procName, exePath));
                        }

                        return results;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(pathBuffer);
                    Marshal.FreeHGlobal(pidBuffer);
                }
            }
        }
        catch
        {
            // Fall through to managed fallback if libproc call is restricted.
        }

        var fallback = new List<RunningProcessSnapshot>();
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                string? path = null;
                try
                {
                    path = proc.MainModule?.FileName;
                }
                catch
                {
                    // System or sandboxed processes deny MainModule access.
                }

                fallback.Add(new RunningProcessSnapshot(proc.Id, proc.ProcessName, path));
            }
            catch
            {
                // Ignore exited processes.
            }
            finally
            {
                proc.Dispose();
            }
        }

        return fallback;
    }
}
