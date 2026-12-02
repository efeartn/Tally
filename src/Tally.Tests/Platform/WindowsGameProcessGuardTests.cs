using Tally.App.Platform.Windows;
using Tally.Core.Models;
using Xunit;

namespace Tally.Tests.Platform;

public sealed class WindowsGameProcessGuardTests
{
    [Fact]
    public void EvaluateRunningProcesses_FlagsVacAndSteamCommonProcesses()
    {
        var knownGames = new List<SteamGame>
        {
            new(730, "Counter-Strike 2", true, @"C:\Steam\steamapps\common\Counter-Strike Global Offensive", null, 120, 0, true),
            new(105600, "Terraria", true, @"C:\Steam\steamapps\common\Terraria", null, 50, 0, true),
        };

        var running = new List<RunningProcessSnapshot>
        {
            new(101, "explorer", @"C:\Windows\explorer.exe"),
            new(202, "cs2", @"C:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"),
            new(303, "Terraria", @"C:\Steam\steamapps\common\Terraria\Terraria.exe"),
        };

        var result = WindowsGameProcessGuard.EvaluateRunningProcesses(running, knownGames);

        Assert.True(result.HasRunningGames);
        Assert.True(result.HasVacProtectedGame);
        Assert.Equal(2, result.Warnings.Count);
        Assert.Equal(730u, result.Warnings[0].MatchedAppId);
        Assert.True(result.Warnings[0].IsVacProtected);
        Assert.Equal(105600u, result.Warnings[1].MatchedAppId);
        Assert.False(result.Warnings[1].IsVacProtected);
    }

    [Fact]
    public void EvaluateRunningProcesses_ReturnsCleanWhenNoGamesRunning()
    {
        var result = WindowsGameProcessGuard.EvaluateRunningProcesses(
            [
                new RunningProcessSnapshot(111, "steam", @"C:\Program Files (x86)\Steam\steam.exe"),
                new RunningProcessSnapshot(112, "vrmonitor", @"C:\Steam\steamapps\common\SteamVR\bin\win64\vrmonitor.exe"),
            ],
            []);

        Assert.False(result.HasRunningGames);
        Assert.False(result.HasVacProtectedGame);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void EvaluateRunningProcesses_IgnoresWallpaperEngineAndSteamVrEvenWhenInstalledInKnownGames()
    {
        var knownGames = new List<SteamGame>
        {
            new(431960, "Wallpaper Engine", true, @"C:\Steam\steamapps\common\wallpaper_engine", null, 500, 0, false),
            new(250820, "SteamVR", true, @"C:\Steam\steamapps\common\SteamVR", null, 120, 0, false),
        };

        var running = new List<RunningProcessSnapshot>
        {
            new(401, "wallpaper64", @"C:\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe"),
            new(402, "vrmonitor", @"C:\Steam\steamapps\common\SteamVR\bin\win64\vrmonitor.exe"),
        };

        var result = WindowsGameProcessGuard.EvaluateRunningProcesses(running, knownGames);

        Assert.False(result.HasRunningGames);
        Assert.Empty(result.Warnings);
    }
}
