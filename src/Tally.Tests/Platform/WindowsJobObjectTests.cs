using System.Diagnostics;
using Tally.App.Platform.Windows;
using Xunit;

namespace Tally.Tests.Platform;

public sealed class WindowsJobObjectTests
{
    [WindowsOnlyFact]
    public void Dispose_KillsAssignedChildProcessImmediately()
    {
        using var job = new WindowsJobObject();
        using var child = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c ping -n 30 127.0.0.1 > nul",
                CreateNoWindow = true,
                UseShellExecute = false,
            },
        };

        Assert.True(child.Start());
        try
        {
            job.AssignProcess(child);
            Assert.False(child.HasExited);

            // Disposing the job closes its OS handle, triggering JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
            job.Dispose();

            bool exited = child.WaitForExit(4000);
            Assert.True(exited, "Child process assigned to WindowsJobObject should terminate when job handle closes.");
        }
        finally
        {
            try
            {
                if (!child.HasExited)
                {
                    child.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore if already terminated.
            }
        }
    }
}
