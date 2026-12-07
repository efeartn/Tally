using System.Text;
using Tally.App.Platform;
using Tally.Core.Models;
using Xunit;

namespace Tally.Tests.Platform;

public sealed class CrossPlatformGameProcessGuardTests : IDisposable
{
    private readonly string _rootDir;

    public CrossPlatformGameProcessGuardTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyGuardTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void EvaluateRunningProcesses_FlagsVacAndSteamCommonProcessesAcrossWindowsLinuxMacPaths()
    {
        var knownGames = new List<SteamGame>
        {
            new(730, "Counter-Strike 2", true, @"C:\Steam\steamapps\common\Counter-Strike Global Offensive", null, 120, 0, true),
            new(105600, "Terraria", true, "/home/deck/.local/share/Steam/steamapps/common/Terraria", null, 50, 0, true),
            new(620, "Portal 2", true, "/Users/test/Library/Application Support/Steam/steamapps/common/Portal 2", null, 30, 0, true),
        };

        var running = new List<RunningProcessSnapshot>
        {
            new(101, "explorer", @"C:\Windows\explorer.exe"),
            new(202, "cs2", @"C:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"),
            new(303, "Terraria", "/home/deck/.local/share/Steam/steamapps/common/Terraria/Terraria.bin.x86_64"),
            new(404, "portal2_osx", "/Users/test/Library/Application Support/Steam/steamapps/common/Portal 2/portal2.app/Contents/MacOS/portal2_osx"),
        };

        var result = CrossPlatformGameProcessGuard.EvaluateRunningProcesses(running, knownGames);

        Assert.True(result.HasRunningGames);
        Assert.True(result.HasVacProtectedGame);
        Assert.Equal(3, result.Warnings.Count);
        Assert.Equal(730u, result.Warnings[0].MatchedAppId);
        Assert.True(result.Warnings[0].IsVacProtected);
        Assert.Contains(result.Warnings, w => w.MatchedAppId == 620u && !w.IsVacProtected);
        Assert.Contains(result.Warnings, w => w.MatchedAppId == 105600u && !w.IsVacProtected);
    }

    [Fact]
    public void EvaluateRunningProcesses_ReturnsCleanWhenNoGamesRunning()
    {
        var result = CrossPlatformGameProcessGuard.EvaluateRunningProcesses(
            [
                new RunningProcessSnapshot(111, "steam", @"C:\Program Files (x86)\Steam\steam.exe"),
                new RunningProcessSnapshot(112, "vrmonitor", "/home/user/.local/share/Steam/steamapps/common/SteamVR/bin/linux64/vrmonitor"),
                new RunningProcessSnapshot(113, "pressure-vessel", "/home/user/.local/share/Steam/steamapps/common/SteamLinuxRuntime_sniper/bin/pv-adverb"),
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
            new(250820, "SteamVR", true, "/Users/test/Library/Application Support/Steam/steamapps/common/SteamVR", null, 120, 0, false),
        };

        var running = new List<RunningProcessSnapshot>
        {
            new(401, "wallpaper64", @"C:\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe"),
            new(402, "vrmonitor", "/Users/test/Library/Application Support/Steam/steamapps/common/SteamVR/bin/osx64/vrmonitor"),
        };

        var result = CrossPlatformGameProcessGuard.EvaluateRunningProcesses(running, knownGames);

        Assert.False(result.HasRunningGames);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void TryExtractWineHostedExecutable_ParsesProtonCmdlineCleanly()
    {
        string cmdlinePath = Path.Combine(_rootDir, "cmdline");
        byte[] bytes = Encoding.UTF8.GetBytes(
            "/home/deck/.local/share/Steam/steamapps/common/Proton - Experimental/files/bin/wine64\0" +
            @"Z:\home\deck\.local\share\Steam\steamapps\common\Terraria\Terraria.exe" + "\0");
        File.WriteAllBytes(cmdlinePath, bytes);

        bool found = CrossPlatformGameProcessGuard.TryExtractWineHostedExecutable(
            cmdlinePath,
            out string? hostedPath,
            out string? hostedName);

        Assert.True(found);
        Assert.Equal("/home/deck/.local/share/Steam/steamapps/common/Terraria/Terraria.exe", hostedPath);
        Assert.Equal("Terraria", hostedName);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_rootDir))
            {
                Directory.Delete(_rootDir, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup failure.
        }
    }
}
