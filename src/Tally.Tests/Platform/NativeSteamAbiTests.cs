using System.Runtime.InteropServices;
using Tally.App.Platform.Steam;
using Xunit;

namespace Tally.Tests.Platform;

public sealed class NativeSteamAbiTests
{
    [Fact]
    public void ISteamUserStats013Vtable_MapsStatSlotsCorrectlyForMsvcAndItanium()
    {
        var slot0 = new IntPtr(0x1000);
        var slot1 = new IntPtr(0x2000);
        var slot2 = new IntPtr(0x3000);
        var slot3 = new IntPtr(0x4000);

        var vtable = new ISteamUserStats013Vtable
        {
            StatSlot0 = slot0,
            StatSlot1 = slot1,
            StatSlot2 = slot2,
            StatSlot3 = slot3,
        };

        // Windows MSVC reverses virtual overloads (float first, int second).
        Assert.Equal(slot0, vtable.GetStatFloatPtr(useMsvcAbi: true));
        Assert.Equal(slot1, vtable.GetStatIntPtr(useMsvcAbi: true));
        Assert.Equal(slot2, vtable.SetStatFloatPtr(useMsvcAbi: true));
        Assert.Equal(slot3, vtable.SetStatIntPtr(useMsvcAbi: true));

        // Linux & macOS GCC/Clang Itanium ABI preserve header declaration order (int first, float second).
        Assert.Equal(slot0, vtable.GetStatIntPtr(useMsvcAbi: false));
        Assert.Equal(slot1, vtable.GetStatFloatPtr(useMsvcAbi: false));
        Assert.Equal(slot2, vtable.SetStatIntPtr(useMsvcAbi: false));
        Assert.Equal(slot3, vtable.SetStatFloatPtr(useMsvcAbi: false));
    }

    [Fact]
    public void SteamCallbackIds_TryReadUserStatsReceived_HandlesPackLargeAndPackSmall()
    {
        const ulong expectedGameId = 620UL;
        const int expectedResult = 1;
        const ulong expectedSteamId = 76561198000000123UL;

        // Windows VALVE_CALLBACK_PACK_LARGE: 24 bytes (4-byte padding at offset 12..15, steamId at offset 16).
        IntPtr largePtr = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt64(largePtr, 0, unchecked((long)expectedGameId));
            Marshal.WriteInt32(largePtr, 8, expectedResult);
            Marshal.WriteInt32(largePtr, 12, 0);
            Marshal.WriteInt64(largePtr, 16, unchecked((long)expectedSteamId));

            Assert.True(SteamCallbackIds.TryReadUserStatsReceived(largePtr, 24, out var largeData, packLargeOverride: true));
            Assert.Equal(expectedGameId, largeData.GameId);
            Assert.Equal(expectedResult, largeData.Result);
            Assert.Equal(expectedSteamId, largeData.SteamIdUser);
        }
        finally
        {
            Marshal.FreeHGlobal(largePtr);
        }

        // Linux / macOS VALVE_CALLBACK_PACK_SMALL: 20 bytes (no padding, steamId at offset 12).
        IntPtr smallPtr = Marshal.AllocHGlobal(20);
        try
        {
            Marshal.WriteInt64(smallPtr, 0, unchecked((long)expectedGameId));
            Marshal.WriteInt32(smallPtr, 8, expectedResult);
            Marshal.WriteInt64(smallPtr, 12, unchecked((long)expectedSteamId));

            Assert.True(SteamCallbackIds.TryReadUserStatsReceived(smallPtr, 20, out var smallData, packLargeOverride: false));
            Assert.Equal(expectedGameId, smallData.GameId);
            Assert.Equal(expectedResult, smallData.Result);
            Assert.Equal(expectedSteamId, smallData.SteamIdUser);
        }
        finally
        {
            Marshal.FreeHGlobal(smallPtr);
        }
    }

    [Fact]
    public void SteamCallbackMessage_HasExpected64BitFieldOffsets()
    {
        if (IntPtr.Size == 8)
        {
            Assert.Equal(new IntPtr(0), Marshal.OffsetOf<SteamCallbackMessage>(nameof(SteamCallbackMessage.User)));
            Assert.Equal(new IntPtr(4), Marshal.OffsetOf<SteamCallbackMessage>(nameof(SteamCallbackMessage.Id)));
            Assert.Equal(new IntPtr(8), Marshal.OffsetOf<SteamCallbackMessage>(nameof(SteamCallbackMessage.ParamPointer)));
            Assert.Equal(new IntPtr(16), Marshal.OffsetOf<SteamCallbackMessage>(nameof(SteamCallbackMessage.ParamSize)));
        }
    }
}
