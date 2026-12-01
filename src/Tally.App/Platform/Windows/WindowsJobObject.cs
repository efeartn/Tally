using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Wraps a Windows Job Object configured with JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
/// so all worker processes terminate immediately if the host crashes or is killed.
/// </summary>
public sealed class WindowsJobObject : IDisposable
{
    private readonly SafeJobObjectHandle _handle;
    private bool _disposed;

    public WindowsJobObject(string? name = null)
    {
        _handle = NativeMethods.CreateJobObject(IntPtr.Zero, name);
        if (_handle.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            _handle.Dispose();
            throw new Win32Exception(err, "Failed to create Windows Job Object.");
        }

        var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                LimitFlags = NativeMethods.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE,
            },
        };

        uint size = (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        if (!NativeMethods.SetInformationJobObject(_handle, NativeMethods.JobObjectExtendedLimitInformation, ref info, size))
        {
            int err = Marshal.GetLastWin32Error();
            _handle.Dispose();
            throw new Win32Exception(err, "Failed to configure JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE on Windows Job Object.");
        }
    }

    public bool IsClosed => _disposed || _handle.IsClosed || _handle.IsInvalid;

    public void AssignProcess(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (!NativeMethods.AssignProcessToJobObject(_handle, process.Handle))
        {
            int err = Marshal.GetLastWin32Error();
            if (process.HasExited)
            {
                return;
            }
            throw new Win32Exception(err, $"Failed to assign process {process.Id} to Windows Job Object.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        _handle.Dispose();
    }
}
