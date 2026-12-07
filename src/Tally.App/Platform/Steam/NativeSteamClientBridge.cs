using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Tally.App.Platform.Windows;
using Tally.Core.Abstractions;
using Tally.Core.Models;

namespace Tally.App.Platform.Steam;

/// <summary>
/// Cross-platform dynamic P/Invoke + C++ vtable bridge over Steam's local native library
/// (steamclient64.dll on Windows, steamclient.so on Linux, steamclient.dylib on macOS).
/// Never bundles Valve binaries; resolves the local library dynamically via ISteamLocator.
/// </summary>
public sealed class NativeSteamClientBridge : ISteamClientBridge
{
    private readonly ISteamLocator _locator;
    private readonly SemaphoreSlim _callbackGate = new(1, 1);
    private IntPtr _moduleHandle;
    private NativeCreateInterface? _createInterface;
    private NativeSteamBGetCallback? _getCallback;
    private NativeSteamFreeLastCallback? _freeLastCallback;

    private SteamClient018Wrapper? _steamClient;
    private SteamUser012Wrapper? _steamUser;
    private SteamUserStats013Wrapper? _steamUserStats;
    private SteamUtils005Wrapper? _steamUtils;
    private SteamApps001Wrapper? _steamApps001;
    private SteamApps008Wrapper? _steamApps008;

    private int _pipe;
    private int _user;
    private uint _appId;
    private bool _initialized;
    private bool _disposed;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr NativeCreateInterface(IntPtr version, out int returnCode);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool NativeSteamBGetCallback(int pipe, out SteamCallbackMessage message);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool NativeSteamFreeLastCallback(int pipe);

    public NativeSteamClientBridge(ISteamLocator locator)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
    }

    public bool Initialize(uint appId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized)
        {
            throw new InvalidOperationException("Steam client bridge is already initialized.");
        }

        var installation = _locator.LocateInstallation();
        if (installation is null || string.IsNullOrWhiteSpace(installation.ClientDllPath) || !File.Exists(installation.ClientDllPath))
        {
            string expectedLib = OperatingSystem.IsWindows()
                ? "steamclient64.dll"
                : OperatingSystem.IsMacOS()
                    ? "steamclient.dylib"
                    : "steamclient.so";
            throw new InvalidOperationException($"Could not locate {expectedLib} from local Steam installation.");
        }

        if (appId > 0)
        {
            string appIdStr = appId.ToString(CultureInfo.InvariantCulture);
            Environment.SetEnvironmentVariable("SteamAppId", appIdStr);
            Environment.SetEnvironmentVariable("SteamGameId", appIdStr);
        }
        else
        {
            Environment.SetEnvironmentVariable("SteamAppId", null);
            Environment.SetEnvironmentVariable("SteamGameId", null);
        }

        _moduleHandle = LoadSteamClientLibrary(installation);
        _createInterface = GetExport<NativeCreateInterface>(_moduleHandle, "CreateInterface");
        _getCallback = GetExport<NativeSteamBGetCallback>(_moduleHandle, "Steam_BGetCallback");
        _freeLastCallback = GetExport<NativeSteamFreeLastCallback>(_moduleHandle, "Steam_FreeLastCallback");

        IntPtr clientPtr = CreateInterfacePointer("SteamClient018");
        if (clientPtr == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to create SteamClient018 interface.");
        }

        _steamClient = new SteamClient018Wrapper();
        _steamClient.Bind(clientPtr);

        _pipe = _steamClient.CreateSteamPipe();
        if (_pipe == 0)
        {
            throw new InvalidOperationException("Failed to create Steam IPC pipe. Ensure Steam client is running and logged in.");
        }

        try
        {
            _user = _steamClient.ConnectToGlobalUser(_pipe);
            if (_user == 0)
            {
                throw new InvalidOperationException("Failed to connect to Steam global user. Ensure Steam client is running and logged in.");
            }

            _steamUtils = new SteamUtils005Wrapper();
            _steamUtils.Bind(_steamClient.GetISteamUtils(_pipe, "SteamUtils005"));

            if (appId > 0)
            {
                uint boundAppId = _steamUtils.GetAppId();
                if (boundAppId != appId)
                {
                    throw new InvalidOperationException($"Steam AppID mismatch (requested {appId}, bound {boundAppId}).");
                }
            }

            _steamUser = new SteamUser012Wrapper();
            _steamUser.Bind(_steamClient.GetISteamUser(_user, _pipe, "SteamUser012"));

            if (appId > 0)
            {
                _steamUserStats = new SteamUserStats013Wrapper();
                _steamUserStats.Bind(_steamClient.GetISteamUserStats(_user, _pipe, "STEAMUSERSTATS_INTERFACE_VERSION013"));
            }
            else
            {
                IntPtr statsPtr = _steamClient.GetISteamUserStats(_user, _pipe, "STEAMUSERSTATS_INTERFACE_VERSION013");
                if (statsPtr != IntPtr.Zero)
                {
                    _steamUserStats = new SteamUserStats013Wrapper();
                    _steamUserStats.Bind(statsPtr);
                }
            }

            _steamApps001 = new SteamApps001Wrapper();
            _steamApps001.Bind(_steamClient.GetISteamApps(_user, _pipe, "STEAMAPPS_INTERFACE_VERSION001"));

            _steamApps008 = new SteamApps008Wrapper();
            _steamApps008.Bind(_steamClient.GetISteamApps(_user, _pipe, "STEAMAPPS_INTERFACE_VERSION008"));

            _appId = appId;
            _initialized = true;
            return true;
        }
        catch
        {
            ReleaseSteamHandles();
            throw;
        }
    }

    private static IntPtr LoadSteamClientLibrary(SteamInstallation installation)
    {
        string clientLibPath = installation.ClientDllPath!;
        if (OperatingSystem.IsWindows())
        {
            _ = NativeMethods.SetDllDirectory(installation.InstallPath);
            try
            {
                IntPtr handle = NativeMethods.LoadLibraryEx(
                    clientLibPath,
                    IntPtr.Zero,
                    NativeMethods.LOAD_WITH_ALTERED_SEARCH_PATH);
                if (handle == IntPtr.Zero)
                {
                    throw new InvalidOperationException($"Failed to load {clientLibPath} (Win32 error {Marshal.GetLastWin32Error()}).");
                }
                return handle;
            }
            finally
            {
                NativeMethods.SetDllDirectory(null);
            }
        }

        string? libDir = Path.GetDirectoryName(clientLibPath);
        if (!string.IsNullOrWhiteSpace(libDir))
        {
            string[] siblingDeps = OperatingSystem.IsMacOS()
                ? ["libtier0_s.dylib", "libvstdlib_s.dylib"]
                : ["libtier0_s.so", "libvstdlib_s.so"];

            foreach (string dep in siblingDeps)
            {
                string depPath = Path.Combine(libDir, dep);
                if (File.Exists(depPath))
                {
                    _ = NativeLibrary.TryLoad(depPath, out _);
                }
            }
        }

        try
        {
            return NativeLibrary.Load(clientLibPath);
        }
        catch (Exception ex) when (OperatingSystem.IsMacOS() &&
                                   RuntimeInformation.ProcessArchitecture == Architecture.Arm64 &&
                                   (ex is BadImageFormatException ||
                                    ex is DllNotFoundException ||
                                    ex.Message.Contains("incompatible architecture", StringComparison.OrdinalIgnoreCase) ||
                                    ex.Message.Contains("x86_64", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "Steam's local steamclient.dylib is Intel (x86_64) only while Tally is running natively on Apple Silicon. " +
                "Update Steam to its Apple Silicon native release or run Tally's macOS Intel (x64) build under Rosetta 2.",
                ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to load {clientLibPath}: {ex.Message}", ex);
        }
    }

    public ulong GetSteamId() => Require(_steamUser).GetSteamId();

    public string GetCurrentGameLanguage()
    {
        string? lang = Require(_steamApps008).GetCurrentGameLanguage();
        return string.IsNullOrWhiteSpace(lang) ? "english" : lang.Trim();
    }

    public string? GetAppName(uint appId) => Require(_steamApps001).GetAppData(appId, "name");

    public string? GetAppData(uint appId, string key) => Require(_steamApps001).GetAppData(appId, key);

    public bool IsSubscribedApp(uint appId) => Require(_steamApps008).IsSubscribedApp(appId);

    public int DrainCallbacks()
    {
        if (_disposed || _getCallback is null || _freeLastCallback is null || _pipe == 0)
        {
            return 0;
        }

        _callbackGate.Wait();
        try
        {
            return DrainCallbacksLocked();
        }
        finally
        {
            _callbackGate.Release();
        }
    }

    private int DrainCallbacksLocked()
    {
        if (_disposed || _getCallback is null || _freeLastCallback is null || _pipe == 0)
        {
            return 0;
        }

        int count = 0;
        while (_getCallback(_pipe, out _))
        {
            _freeLastCallback(_pipe);
            count++;
        }
        return count;
    }

    public async Task<bool> RequestUserStatsAsync(CancellationToken ct = default)
    {
        var userStats = Require(_steamUserStats);
        var utils = Require(_steamUtils);
        ulong steamId = GetSteamId();

        DrainCallbacks();
        ulong callHandle = userStats.RequestUserStats(steamId);
        if (callHandle == 0)
        {
            return false;
        }

        return await WaitForCallbackAsync(
            TimeSpan.FromSeconds(12),
            (in SteamCallbackMessage msg, out bool matchedSuccess) =>
            {
                if (msg.Id == SteamCallbackIds.UserStatsReceived &&
                    SteamCallbackIds.TryReadUserStatsReceived(msg.ParamPointer, msg.ParamSize, out var directData) &&
                    directData.GameId == _appId)
                {
                    matchedSuccess = directData.Result == 1;
                    return true;
                }

                if (msg.Id == SteamCallbackIds.SteamAPICallCompleted &&
                    SteamCallbackIds.TryReadSteamAPICallCompleted(msg.ParamPointer, msg.ParamSize, out var completed) &&
                    completed.AsyncCall == callHandle &&
                    completed.CallbackId == SteamCallbackIds.UserStatsReceived)
                {
                    int bufSize = Math.Max(24, (int)Math.Min(completed.ParamSize, 4096u));
                    IntPtr resultPtr = Marshal.AllocHGlobal(bufSize);
                    try
                    {
                        bool apiOk = utils.GetAPICallResult(
                            callHandle,
                            resultPtr,
                            bufSize,
                            SteamCallbackIds.UserStatsReceived,
                            out bool failed);

                        if (!apiOk || failed)
                        {
                            matchedSuccess = false;
                            return true;
                        }

                        if (SteamCallbackIds.TryReadUserStatsReceived(resultPtr, bufSize, out var callData) &&
                            callData.GameId == _appId)
                        {
                            matchedSuccess = callData.Result == 1;
                            return true;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(resultPtr);
                    }
                }

                matchedSuccess = false;
                return false;
            },
            ct).ConfigureAwait(false);
    }

    public bool GetAchievementAndUnlockTime(string apiName, out bool isAchieved, out uint unlockTime) =>
        Require(_steamUserStats).GetAchievementAndUnlockTime(apiName, out isAchieved, out unlockTime);

    public bool SetAchievement(string apiName) => Require(_steamUserStats).SetAchievement(apiName);

    public bool ClearAchievement(string apiName) => Require(_steamUserStats).ClearAchievement(apiName);

    public bool GetStatInt(string apiName, out int value) => Require(_steamUserStats).GetStatInt(apiName, out value);

    public bool SetStatInt(string apiName, int value) => Require(_steamUserStats).SetStatInt(apiName, value);

    public bool GetStatFloat(string apiName, out float value) => Require(_steamUserStats).GetStatFloat(apiName, out value);

    public bool SetStatFloat(string apiName, float value) => Require(_steamUserStats).SetStatFloat(apiName, value);

    public uint GetNumAchievements() => Require(_steamUserStats).GetNumAchievements();

    public string? GetAchievementName(uint index) => Require(_steamUserStats).GetAchievementName(index);

    public string? GetAchievementDisplayAttribute(string apiName, string key) =>
        Require(_steamUserStats).GetAchievementDisplayAttribute(apiName, key);

    public async Task<bool> StoreStatsAsync(bool requireStatsStoredCallback = false, CancellationToken ct = default)
    {
        var userStats = Require(_steamUserStats);

        // Drain stale callbacks so a delayed response from a prior call cannot contaminate this store.
        DrainCallbacks();

        if (!userStats.StoreStats())
        {
            return false;
        }

        // When numeric stats or ResetAllStats are committed, always require UserStatsStored (1102) so rejections
        // cannot be masked by an earlier UserAchievementStored (1103) or network latency.
        // For achievement-only commits, Steam emits UserAchievementStored (1103) or commits silently if unchanged.
        TimeSpan waitTimeout = requireStatsStoredCallback
            ? TimeSpan.FromSeconds(8)
            : TimeSpan.FromMilliseconds(1500);

        bool? callbackOutcome = await WaitForCallbackOptionalAsync(
            waitTimeout,
            (in SteamCallbackMessage msg, out bool matchedSuccess) =>
            {
                if (msg.Id == SteamCallbackIds.UserStatsStored &&
                    SteamCallbackIds.TryReadUserStatsStored(msg.ParamPointer, msg.ParamSize, out ulong gameId, out int result) &&
                    gameId == _appId)
                {
                    matchedSuccess = result == 1;
                    return true;
                }

                if (!requireStatsStoredCallback &&
                    msg.Id == SteamCallbackIds.UserAchievementStored &&
                    SteamCallbackIds.TryReadUserAchievementStored(msg.ParamPointer, msg.ParamSize, out ulong achGameId) &&
                    achGameId == _appId)
                {
                    matchedSuccess = true;
                    return true;
                }

                matchedSuccess = false;
                return false;
            },
            ct).ConfigureAwait(false);

        return requireStatsStoredCallback
            ? (callbackOutcome ?? false)
            : (callbackOutcome ?? true);
    }

    public bool ResetAllStats(bool achievementsToo) => Require(_steamUserStats).ResetAllStats(achievementsToo);

    private delegate bool CallbackMatcher(in SteamCallbackMessage message, out bool matchedSuccess);

    private async Task<bool> WaitForCallbackAsync(TimeSpan timeout, CallbackMatcher matcher, CancellationToken ct) =>
        (await WaitForCallbackOptionalAsync(timeout, matcher, ct).ConfigureAwait(false)) ?? false;

    private async Task<bool?> WaitForCallbackOptionalAsync(TimeSpan timeout, CallbackMatcher matcher, CancellationToken ct)
    {
        if (_getCallback is null || _freeLastCallback is null || _pipe == 0)
        {
            return null;
        }

        await _callbackGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            DateTimeOffset deadline = DateTimeOffset.UtcNow + timeout;
            while (DateTimeOffset.UtcNow < deadline)
            {
                ct.ThrowIfCancellationRequested();

                while (!ct.IsCancellationRequested &&
                       DateTimeOffset.UtcNow < deadline &&
                       _getCallback(_pipe, out var msg))
                {
                    try
                    {
                        if (msg.ParamPointer != IntPtr.Zero && matcher(in msg, out bool matchedSuccess))
                        {
                            return matchedSuccess;
                        }
                    }
                    finally
                    {
                        _freeLastCallback(_pipe);
                    }
                }

                await Task.Delay(25, ct).ConfigureAwait(false);
            }

            return null;
        }
        finally
        {
            _callbackGate.Release();
        }
    }

    private IntPtr CreateInterfacePointer(string version)
    {
        if (_createInterface is null)
        {
            return IntPtr.Zero;
        }
        using var nativeVersion = NativeUtf8String.Create(version);
        return _createInterface(nativeVersion.Handle, out _);
    }

    private static TDelegate GetExport<TDelegate>(IntPtr module, string exportName) where TDelegate : Delegate
    {
        IntPtr proc;
        if (OperatingSystem.IsWindows())
        {
            proc = NativeMethods.GetProcAddress(module, exportName);
        }
        else if (!NativeLibrary.TryGetExport(module, exportName, out proc))
        {
            proc = IntPtr.Zero;
        }

        if (proc == IntPtr.Zero)
        {
            throw new InvalidOperationException($"Export '{exportName}' not found in native Steam client library.");
        }
        return Marshal.GetDelegateForFunctionPointer<TDelegate>(proc);
    }

    private T Require<T>(T? instance) where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return instance ?? throw new InvalidOperationException("Steam client bridge has not been initialized.");
    }

    private void ReleaseSteamHandles()
    {
        if (_steamClient is not null && _pipe > 0)
        {
            if (_user > 0)
            {
                try
                {
                    _steamClient.ReleaseUser(_pipe, _user);
                }
                catch
                {
                    // Best-effort cleanup on shutdown.
                }
                _user = 0;
            }

            try
            {
                _steamClient.ReleaseSteamPipe(_pipe);
            }
            catch
            {
                // Best-effort cleanup on shutdown.
            }
            _pipe = 0;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        ReleaseSteamHandles();
        _callbackGate.Dispose();
        // Do not unload steamclient here; worker process exit unloads it safely without racing Valve IPC threads.
    }

    private sealed class SteamClient018Wrapper : NativeSteamWrapper<ISteamClient018Vtable>
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeCreateSteamPipe(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeReleaseSteamPipe(IntPtr self, int pipe);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeConnectToGlobalUser(IntPtr self, int pipe);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NativeReleaseUser(IntPtr self, int pipe, int user);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetISteamUser(IntPtr self, int user, int pipe, IntPtr version);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetISteamUtils(IntPtr self, int pipe, IntPtr version);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetISteamUserStats(IntPtr self, int user, int pipe, IntPtr version);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetISteamApps(IntPtr self, int user, int pipe, IntPtr version);

        public int CreateSteamPipe() => GetDelegate<NativeCreateSteamPipe>(Functions.CreateSteamPipe)(ObjectAddress);

        public bool ReleaseSteamPipe(int pipe) => GetDelegate<NativeReleaseSteamPipe>(Functions.ReleaseSteamPipe)(ObjectAddress, pipe);

        public int ConnectToGlobalUser(int pipe) => GetDelegate<NativeConnectToGlobalUser>(Functions.ConnectToGlobalUser)(ObjectAddress, pipe);

        public void ReleaseUser(int pipe, int user) => GetDelegate<NativeReleaseUser>(Functions.ReleaseUser)(ObjectAddress, pipe, user);

        public IntPtr GetISteamUser(int user, int pipe, string version)
        {
            using var nativeVersion = NativeUtf8String.Create(version);
            return GetDelegate<NativeGetISteamUser>(Functions.GetISteamUser)(ObjectAddress, user, pipe, nativeVersion.Handle);
        }

        public IntPtr GetISteamUtils(int pipe, string version)
        {
            using var nativeVersion = NativeUtf8String.Create(version);
            return GetDelegate<NativeGetISteamUtils>(Functions.GetISteamUtils)(ObjectAddress, pipe, nativeVersion.Handle);
        }

        public IntPtr GetISteamUserStats(int user, int pipe, string version)
        {
            using var nativeVersion = NativeUtf8String.Create(version);
            return GetDelegate<NativeGetISteamUserStats>(Functions.GetISteamUserStats)(ObjectAddress, user, pipe, nativeVersion.Handle);
        }

        public IntPtr GetISteamApps(int user, int pipe, string version)
        {
            using var nativeVersion = NativeUtf8String.Create(version);
            return GetDelegate<NativeGetISteamApps>(Functions.GetISteamApps)(ObjectAddress, user, pipe, nativeVersion.Handle);
        }
    }

    private sealed class SteamUser012Wrapper : NativeSteamWrapper<ISteamUser012Vtable>
    {
        // MSVC returns CSteamID (8-byte non-trivial class) via hidden sret pointer;
        // System V AMD64 (Linux/macOS x64) and AAPCS64 (Linux/macOS arm64) return it directly in RAX / X0.
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NativeGetSteamIdMsvc(IntPtr self, out ulong steamId);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ulong NativeGetSteamIdItanium(IntPtr self);

        public ulong GetSteamId()
        {
            if (OperatingSystem.IsWindows())
            {
                GetDelegate<NativeGetSteamIdMsvc>(Functions.GetSteamID)(ObjectAddress, out ulong steamId);
                return steamId;
            }

            return GetDelegate<NativeGetSteamIdItanium>(Functions.GetSteamID)(ObjectAddress);
        }
    }

    private sealed class SteamUtils005Wrapper : NativeSteamWrapper<ISteamUtils005Vtable>
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint NativeGetAppId(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeGetAPICallResult(
            IntPtr self,
            ulong apiCall,
            IntPtr callbackBuffer,
            int callbackBufferSize,
            int callbackExpected,
            [MarshalAs(UnmanagedType.I1)] out bool failed);

        public uint GetAppId() => GetDelegate<NativeGetAppId>(Functions.GetAppID)(ObjectAddress);

        public bool GetAPICallResult(
            ulong apiCall,
            IntPtr callbackBuffer,
            int callbackBufferSize,
            int callbackExpected,
            out bool failed) =>
            GetDelegate<NativeGetAPICallResult>(Functions.GetAPICallResult)(
                ObjectAddress,
                apiCall,
                callbackBuffer,
                callbackBufferSize,
                callbackExpected,
                out failed);
    }

    private sealed class SteamApps001Wrapper : NativeSteamWrapper<ISteamApps001Vtable>
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeGetAppData(IntPtr self, uint appId, IntPtr key, IntPtr value, int valueLength);

        public string? GetAppData(uint appId, string key)
        {
            const int bufferSize = 1024;
            using var nativeKey = NativeUtf8String.Create(key);
            IntPtr valuePtr = Marshal.AllocHGlobal(bufferSize);
            try
            {
                Marshal.WriteByte(valuePtr, 0, 0);
                int len = GetDelegate<NativeGetAppData>(Functions.GetAppData)(
                    ObjectAddress,
                    appId,
                    nativeKey.Handle,
                    valuePtr,
                    bufferSize);
                if (len <= 0)
                {
                    return null;
                }

                byte[] managed = new byte[bufferSize];
                Marshal.Copy(valuePtr, managed, 0, bufferSize);
                int nullIdx = Array.IndexOf(managed, (byte)0);
                int safeLen = nullIdx >= 0 ? nullIdx : bufferSize;
                return safeLen == 0 ? null : Encoding.UTF8.GetString(managed, 0, safeLen);
            }
            finally
            {
                Marshal.FreeHGlobal(valuePtr);
            }
        }
    }

    private sealed class SteamApps008Wrapper : NativeSteamWrapper<ISteamApps008Vtable>
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetCurrentGameLanguage(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeIsSubscribedApp(IntPtr self, uint appId);

        public string? GetCurrentGameLanguage()
        {
            IntPtr ptr = GetDelegate<NativeGetCurrentGameLanguage>(Functions.GetCurrentGameLanguage)(ObjectAddress);
            return NativeUtf8String.PtrToStringUtf8(ptr);
        }

        public bool IsSubscribedApp(uint appId) =>
            GetDelegate<NativeIsSubscribedApp>(Functions.IsSubscribedApp)(ObjectAddress, appId);
    }

    private sealed class SteamUserStats013Wrapper : NativeSteamWrapper<ISteamUserStats013Vtable>
    {
        private readonly bool _useMsvcAbi = OperatingSystem.IsWindows();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeGetStatInt(IntPtr self, IntPtr name, out int value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeGetStatFloat(IntPtr self, IntPtr name, out float value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeSetStatInt(IntPtr self, IntPtr name, int value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeSetStatFloat(IntPtr self, IntPtr name, float value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeSetAchievement(IntPtr self, IntPtr name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeClearAchievement(IntPtr self, IntPtr name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeGetAchievementAndUnlockTime(
            IntPtr self,
            IntPtr name,
            [MarshalAs(UnmanagedType.I1)] out bool achieved,
            out uint unlockTime);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeStoreStats(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetAchievementDisplayAttribute(IntPtr self, IntPtr name, IntPtr key);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate uint NativeGetNumAchievements(IntPtr self);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr NativeGetAchievementName(IntPtr self, uint index);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ulong NativeRequestUserStats(IntPtr self, ulong steamIdUser);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private delegate bool NativeResetAllStats(IntPtr self, [MarshalAs(UnmanagedType.I1)] bool achievementsToo);

        public bool GetStatInt(string name, out int value)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeGetStatInt>(Functions.GetStatIntPtr(_useMsvcAbi))(ObjectAddress, nativeName.Handle, out value);
        }

        public bool GetStatFloat(string name, out float value)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeGetStatFloat>(Functions.GetStatFloatPtr(_useMsvcAbi))(ObjectAddress, nativeName.Handle, out value);
        }

        public bool SetStatInt(string name, int value)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeSetStatInt>(Functions.SetStatIntPtr(_useMsvcAbi))(ObjectAddress, nativeName.Handle, value);
        }

        public bool SetStatFloat(string name, float value)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeSetStatFloat>(Functions.SetStatFloatPtr(_useMsvcAbi))(ObjectAddress, nativeName.Handle, value);
        }

        public bool SetAchievement(string name)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeSetAchievement>(Functions.SetAchievement)(ObjectAddress, nativeName.Handle);
        }

        public bool ClearAchievement(string name)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeClearAchievement>(Functions.ClearAchievement)(ObjectAddress, nativeName.Handle);
        }

        public bool GetAchievementAndUnlockTime(string name, out bool achieved, out uint unlockTime)
        {
            using var nativeName = NativeUtf8String.Create(name);
            return GetDelegate<NativeGetAchievementAndUnlockTime>(Functions.GetAchievementAndUnlockTime)(
                ObjectAddress,
                nativeName.Handle,
                out achieved,
                out unlockTime);
        }

        public bool StoreStats() => GetDelegate<NativeStoreStats>(Functions.StoreStats)(ObjectAddress);

        public string? GetAchievementDisplayAttribute(string name, string key)
        {
            using var nativeName = NativeUtf8String.Create(name);
            using var nativeKey = NativeUtf8String.Create(key);
            IntPtr ptr = GetDelegate<NativeGetAchievementDisplayAttribute>(Functions.GetAchievementDisplayAttribute)(
                ObjectAddress,
                nativeName.Handle,
                nativeKey.Handle);
            return NativeUtf8String.PtrToStringUtf8(ptr);
        }

        public uint GetNumAchievements() => GetDelegate<NativeGetNumAchievements>(Functions.GetNumAchievements)(ObjectAddress);

        public string? GetAchievementName(uint index)
        {
            IntPtr ptr = GetDelegate<NativeGetAchievementName>(Functions.GetAchievementName)(ObjectAddress, index);
            return NativeUtf8String.PtrToStringUtf8(ptr);
        }

        public ulong RequestUserStats(ulong steamIdUser) =>
            GetDelegate<NativeRequestUserStats>(Functions.RequestUserStats)(ObjectAddress, steamIdUser);

        public bool ResetAllStats(bool achievementsToo) =>
            GetDelegate<NativeResetAllStats>(Functions.ResetAllStats)(ObjectAddress, achievementsToo);
    }
}
