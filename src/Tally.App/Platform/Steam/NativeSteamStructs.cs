using System.Runtime.InteropServices;

namespace Tally.App.Platform.Steam;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeClassHeader
{
    public IntPtr VirtualTable;
}

/// <summary>
/// Vtable layout for SteamClient018 inside steamclient64.dll / steamclient.so / steamclient.dylib.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ISteamClient018Vtable
{
    public IntPtr CreateSteamPipe;
    public IntPtr ReleaseSteamPipe;
    public IntPtr ConnectToGlobalUser;
    public IntPtr CreateLocalUser;
    public IntPtr ReleaseUser;
    public IntPtr GetISteamUser;
    public IntPtr GetISteamGameServer;
    public IntPtr SetLocalIPBinding;
    public IntPtr GetISteamFriends;
    public IntPtr GetISteamUtils;
    public IntPtr GetISteamMatchmaking;
    public IntPtr GetISteamMatchmakingServers;
    public IntPtr GetISteamGenericInterface;
    public IntPtr GetISteamUserStats;
    public IntPtr GetISteamGameServerStats;
    public IntPtr GetISteamApps;
    public IntPtr GetISteamNetworking;
    public IntPtr GetISteamRemoteStorage;
    public IntPtr GetISteamScreenshots;
    public IntPtr GetISteamGameSearch;
    public IntPtr RunFrame;
    public IntPtr GetIPCCallCount;
    public IntPtr SetWarningMessageHook;
    public IntPtr ShutdownIfAllPipesClosed;
    public IntPtr GetISteamHTTP;
    public IntPtr DEPRECATED_GetISteamUnifiedMessages;
    public IntPtr GetISteamController;
    public IntPtr GetISteamUGC;
    public IntPtr GetISteamAppList;
    public IntPtr GetISteamMusic;
    public IntPtr GetISteamMusicRemote;
    public IntPtr GetISteamHTMLSurface;
    public IntPtr DEPRECATED_Set_SteamAPI_CPostAPIResultInProcess;
    public IntPtr DEPRECATED_Remove_SteamAPI_CPostAPIResultInProcess;
    public IntPtr Set_SteamAPI_CCheckCallbackRegisteredInProcess;
    public IntPtr GetISteamInventory;
    public IntPtr GetISteamVideo;
    public IntPtr GetISteamParentalSettings;
    public IntPtr GetISteamInput;
    public IntPtr GetISteamParties;
}

/// <summary>
/// Vtable layout for STEAMUSERSTATS_INTERFACE_VERSION013.
/// Note: Windows MSVC reverses overloaded virtual declaration order (float before int32),
/// whereas Linux/macOS GCC/Clang Itanium ABI preserves header declaration order (int32 before float).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ISteamUserStats013Vtable
{
    public IntPtr StatSlot0; // MSVC: GetStat(float*) | Itanium: GetStat(int32*)
    public IntPtr StatSlot1; // MSVC: GetStat(int32*) | Itanium: GetStat(float*)
    public IntPtr StatSlot2; // MSVC: SetStat(float)  | Itanium: SetStat(int32)
    public IntPtr StatSlot3; // MSVC: SetStat(int32)  | Itanium: SetStat(float)
    public IntPtr UpdateAvgRateStat;
    public IntPtr GetAchievement;
    public IntPtr SetAchievement;
    public IntPtr ClearAchievement;
    public IntPtr GetAchievementAndUnlockTime;
    public IntPtr StoreStats;
    public IntPtr GetAchievementIcon;
    public IntPtr GetAchievementDisplayAttribute;
    public IntPtr IndicateAchievementProgress;
    public IntPtr GetNumAchievements;
    public IntPtr GetAchievementName;
    public IntPtr RequestUserStats;
    public IntPtr GetUserStatSlot0;
    public IntPtr GetUserStatSlot1;
    public IntPtr GetUserAchievement;
    public IntPtr GetUserAchievementAndUnlockTime;
    public IntPtr ResetAllStats;
    public IntPtr FindOrCreateLeaderboard;
    public IntPtr FindLeaderboard;
    public IntPtr GetLeaderboardName;
    public IntPtr GetLeaderboardEntryCount;
    public IntPtr GetLeaderboardSortMethod;
    public IntPtr GetLeaderboardDisplayType;
    public IntPtr DownloadLeaderboardEntries;
    public IntPtr DownloadLeaderboardEntriesForUsers;
    public IntPtr GetDownloadedLeaderboardEntry;
    public IntPtr UploadLeaderboardScore;
    public IntPtr AttachLeaderboardUGC;
    public IntPtr GetNumberOfCurrentPlayers;
    public IntPtr RequestGlobalAchievementPercentages;
    public IntPtr GetMostAchievedAchievementInfo;
    public IntPtr GetNextMostAchievedAchievementInfo;
    public IntPtr GetAchievementAchievedPercent;
    public IntPtr RequestGlobalStats;
    public IntPtr GetGlobalStatFloat;
    public IntPtr GetGlobalStatInteger;
    public IntPtr GetGlobalStatHistoryFloat;
    public IntPtr GetGlobalStatHistoryInteger;
    public IntPtr GetAchievementProgressLimitsFloat;
    public IntPtr GetAchievementProgressLimitsInteger;

    public IntPtr GetStatFloatPtr(bool useMsvcAbi) => useMsvcAbi ? StatSlot0 : StatSlot1;
    public IntPtr GetStatIntPtr(bool useMsvcAbi) => useMsvcAbi ? StatSlot1 : StatSlot0;
    public IntPtr SetStatFloatPtr(bool useMsvcAbi) => useMsvcAbi ? StatSlot2 : StatSlot3;
    public IntPtr SetStatIntPtr(bool useMsvcAbi) => useMsvcAbi ? StatSlot3 : StatSlot2;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ISteamUser012Vtable
{
    public IntPtr GetHSteamUser;
    public IntPtr LoggedOn;
    public IntPtr GetSteamID;
    public IntPtr InitiateGameConnection;
    public IntPtr TerminateGameConnection;
    public IntPtr TrackAppUsageEvent;
    public IntPtr GetUserDataFolder;
    public IntPtr StartVoiceRecording;
    public IntPtr StopVoiceRecording;
    public IntPtr GetCompressedVoice;
    public IntPtr DecompressVoice;
    public IntPtr GetAuthSessionTicket;
    public IntPtr BeginAuthSession;
    public IntPtr EndAuthSession;
    public IntPtr CancelAuthTicket;
    public IntPtr UserHasLicenseForApp;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ISteamUtils005Vtable
{
    public IntPtr GetSecondsSinceAppActive;
    public IntPtr GetSecondsSinceComputerActive;
    public IntPtr GetConnectedUniverse;
    public IntPtr GetServerRealTime;
    public IntPtr GetIPCountry;
    public IntPtr GetImageSize;
    public IntPtr GetImageRGBA;
    public IntPtr GetCSERIPPort;
    public IntPtr GetCurrentBatteryPower;
    public IntPtr GetAppID;
    public IntPtr SetOverlayNotificationPosition;
    public IntPtr IsAPICallCompleted;
    public IntPtr GetAPICallFailureReason;
    public IntPtr GetAPICallResult;
    public IntPtr RunFrame;
    public IntPtr GetIPCCallCount;
    public IntPtr SetWarningMessageHook;
    public IntPtr IsOverlayEnabled;
    public IntPtr OverlayNeedsPresent;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ISteamApps001Vtable
{
    public IntPtr GetAppData;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ISteamApps008Vtable
{
    public IntPtr IsSubscribed;
    public IntPtr IsLowViolence;
    public IntPtr IsCybercafe;
    public IntPtr IsVACBanned;
    public IntPtr GetCurrentGameLanguage;
    public IntPtr GetAvailableGameLanguages;
    public IntPtr IsSubscribedApp;
}

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct SteamCallbackMessage
{
    public int User;
    public int Id;
    public IntPtr ParamPointer;
    public int ParamSize;
}

internal readonly record struct UserStatsReceivedData(ulong GameId, int Result, ulong SteamIdUser);
internal readonly record struct SteamAPICallCompletedData(ulong AsyncCall, int CallbackId, uint ParamSize);

internal static class SteamCallbackIds
{
    public const int SteamAPICallCompleted = 703;
    public const int AppDataChanged = 1001;
    public const int UserStatsReceived = 1101;
    public const int UserStatsStored = 1102;
    public const int UserAchievementStored = 1103;

    public static bool TryReadSteamAPICallCompleted(IntPtr paramPtr, int paramSize, out SteamAPICallCompletedData data)
    {
        if (paramPtr == IntPtr.Zero || paramSize < 16)
        {
            data = default;
            return false;
        }

        ulong asyncCall = (ulong)Marshal.ReadInt64(paramPtr, 0);
        int callbackId = Marshal.ReadInt32(paramPtr, 8);
        uint cbParam = (uint)Marshal.ReadInt32(paramPtr, 12);
        data = new SteamAPICallCompletedData(asyncCall, callbackId, cbParam);
        return true;
    }

    public static bool TryReadUserStatsReceived(
        IntPtr paramPtr,
        int paramSize,
        out UserStatsReceivedData data,
        bool? packLargeOverride = null)
    {
        if (paramPtr == IntPtr.Zero || paramSize < 12)
        {
            data = default;
            return false;
        }

        bool packLarge = packLargeOverride ?? OperatingSystem.IsWindows();
        ulong gameId = (ulong)Marshal.ReadInt64(paramPtr, 0);
        int result = Marshal.ReadInt32(paramPtr, 8);
        ulong steamId = packLarge
            ? (paramSize >= 24
                ? (ulong)Marshal.ReadInt64(paramPtr, 16)
                : paramSize >= 20
                    ? (ulong)Marshal.ReadInt64(paramPtr, 12)
                    : 0UL)
            : (paramSize >= 20
                ? (ulong)Marshal.ReadInt64(paramPtr, 12)
                : 0UL);
        data = new UserStatsReceivedData(gameId, result, steamId);
        return true;
    }

    public static bool TryReadUserStatsStored(IntPtr paramPtr, int paramSize, out ulong gameId, out int result)
    {
        if (paramPtr == IntPtr.Zero || paramSize < 12)
        {
            gameId = 0;
            result = 0;
            return false;
        }

        gameId = (ulong)Marshal.ReadInt64(paramPtr, 0);
        result = Marshal.ReadInt32(paramPtr, 8);
        return true;
    }

    public static bool TryReadUserAchievementStored(IntPtr paramPtr, int paramSize, out ulong gameId)
    {
        if (paramPtr == IntPtr.Zero || paramSize < 8)
        {
            gameId = 0;
            return false;
        }

        gameId = (ulong)Marshal.ReadInt64(paramPtr, 0);
        return true;
    }
}
