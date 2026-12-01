using System.Runtime.InteropServices;
using System.Text;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Allocates an unmanaged UTF-8 null-terminated string buffer and guarantees freeing via Dispose.
/// </summary>
internal readonly struct NativeUtf8String : IDisposable
{
    public IntPtr Handle { get; }

    private NativeUtf8String(IntPtr handle)
    {
        Handle = handle;
    }

    public static NativeUtf8String Create(string? value)
    {
        if (value is null)
        {
            return new NativeUtf8String(IntPtr.Zero);
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        IntPtr ptr = Marshal.AllocHGlobal(utf8.Length + 1);
        Marshal.Copy(utf8, 0, ptr, utf8.Length);
        Marshal.WriteByte(ptr, utf8.Length, 0);
        return new NativeUtf8String(ptr);
    }

    public static string? PtrToStringUtf8(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
        {
            return null;
        }
        return Marshal.PtrToStringUTF8(ptr);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(Handle);
        }
    }
}

/// <summary>
/// Base wrapper that reads a native Steam C++ object's vtable once and caches strongly-typed delegates.
/// </summary>
internal abstract class NativeSteamWrapper<TVtable> where TVtable : struct
{
    private readonly Dictionary<IntPtr, Delegate> _delegateCache = new();

    protected IntPtr ObjectAddress { get; private set; }
    protected TVtable Functions { get; private set; }

    public void Bind(IntPtr objectAddress)
    {
        if (objectAddress == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Steam returned a null interface pointer for {typeof(TVtable).Name}.");
        }

        var header = Marshal.PtrToStructure<NativeClassHeader>(objectAddress);
        if (header.VirtualTable == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Steam interface {typeof(TVtable).Name} has a null vtable pointer.");
        }

        ObjectAddress = objectAddress;
        Functions = Marshal.PtrToStructure<TVtable>(header.VirtualTable);
    }

    protected TDelegate GetDelegate<TDelegate>(IntPtr functionPointer) where TDelegate : Delegate
    {
        if (functionPointer == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Null vtable slot encountered on {typeof(TVtable).Name}.");
        }

        if (!_delegateCache.TryGetValue(functionPointer, out Delegate? del))
        {
            del = Marshal.GetDelegateForFunctionPointer<TDelegate>(functionPointer);
            _delegateCache[functionPointer] = del;
        }
        return (TDelegate)del;
    }
}
