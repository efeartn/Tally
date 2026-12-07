using Tally.App.Platform;
using Tally.App.Platform.Unix;
using Xunit;

namespace Tally.Tests.Platform;

public sealed class UnixSteamLocatorTests : IDisposable
{
    private readonly string _rootDir;

    public UnixSteamLocatorTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyUnixLocTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void LinuxSteamLocator_DiscoversNativeInstallSdk64AndLivePid()
    {
        string home = Path.Combine(_rootDir, "linux-home");
        string steamDir = Path.Combine(home, ".local", "share", "Steam");
        string sdk64 = Path.Combine(home, ".steam", "sdk64");
        string procDir = Path.Combine(_rootDir, "proc");
        Directory.CreateDirectory(Path.Combine(steamDir, "steamapps"));
        Directory.CreateDirectory(Path.Combine(steamDir, "config"));
        Directory.CreateDirectory(sdk64);
        Directory.CreateDirectory(Path.Combine(procDir, "4321"));

        string soPath = Path.Combine(sdk64, "steamclient.so");
        File.WriteAllBytes(soPath, [0x7F, (byte)'E', (byte)'L', (byte)'F']);

        ulong steamId64 = 76561197960265728UL + 424242UL;
        File.WriteAllText(
            Path.Combine(steamDir, "config", "loginusers.vdf"),
            $"\"users\"\n{{\n\t\"{steamId64}\"\n\t{{\n\t\t\"MostRecent\"\t\"1\"\n\t}}\n}}");

        File.WriteAllText(Path.Combine(home, ".steam", "steam.pid"), "4321\n");
        File.WriteAllText(Path.Combine(procDir, "4321", "comm"), "steam\n");

        var locator = new LinuxSteamLocator(home, _ => null, procDir);
        var install = locator.LocateInstallation();

        Assert.NotNull(install);
        Assert.Equal(Path.GetFullPath(steamDir), install!.InstallPath);
        Assert.Equal(Path.GetFullPath(soPath), install.ClientDllPath);
        Assert.Equal(424242u, install.ActiveUserId);

        var status = locator.GetClientStatus();
        Assert.True(status.IsInstalled);
        Assert.True(status.IsRunning);
        Assert.Equal(4321, status.ProcessId);
        Assert.Equal(424242u, status.ActiveUserId);
    }

    [Fact]
    public void LinuxSteamLocator_HandlesFlatpakStalePidAndExcludesWebHelper()
    {
        string home = Path.Combine(_rootDir, "linux-flatpak");
        string flatpakSteam = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
        string procDir = Path.Combine(_rootDir, "proc-flatpak");
        Directory.CreateDirectory(Path.Combine(flatpakSteam, "steamapps"));
        Directory.CreateDirectory(Path.Combine(flatpakSteam, "linux64"));
        Directory.CreateDirectory(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".steam"));
        Directory.CreateDirectory(Path.Combine(procDir, "9999"));

        string soPath = Path.Combine(flatpakSteam, "linux64", "steamclient.so");
        File.WriteAllBytes(soPath, [0x01]);
        File.WriteAllText(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".steam", "steam.pid"), "7777");
        File.WriteAllText(Path.Combine(procDir, "9999", "comm"), "steamwebhelper");

        var locator = new LinuxSteamLocator(home, _ => null, procDir);
        var install = locator.LocateInstallation();
        Assert.NotNull(install);
        Assert.Equal(Path.GetFullPath(soPath), install!.ClientDllPath);

        var status = locator.GetClientStatus();
        Assert.True(status.IsInstalled);
        Assert.False(status.IsRunning);
        Assert.Null(status.ProcessId);
    }

    [Fact]
    public void LinuxSteamLocator_RespectsEnvironmentOverrides()
    {
        string home = Path.Combine(_rootDir, "linux-env-home");
        string customSteam = Path.Combine(_rootDir, "custom-steam");
        string customSo = Path.Combine(_rootDir, "override", "steamclient.so");
        Directory.CreateDirectory(Path.Combine(customSteam, "steamapps"));
        Directory.CreateDirectory(Path.GetDirectoryName(customSo)!);
        File.WriteAllBytes(customSo, [0x01]);

        var env = new Dictionary<string, string?>
        {
            ["TALLY_STEAM_PATH"] = customSteam,
            ["TALLY_STEAMCLIENT_PATH"] = customSo,
        };

        var locator = new LinuxSteamLocator(home, k => env.GetValueOrDefault(k), Path.Combine(_rootDir, "empty-proc"));
        var install = locator.LocateInstallation();

        Assert.NotNull(install);
        Assert.Equal(Path.GetFullPath(customSteam), install!.InstallPath);
        Assert.Equal(Path.GetFullPath(customSo), install.ClientDllPath);
    }

    [Fact]
    public void MacSteamLocator_DiscoversBundleDylibAndExcludesSteamHelpers()
    {
        string home = Path.Combine(_rootDir, "mac-home");
        string steamDir = Path.Combine(home, "Library", "Application Support", "Steam");
        string macOsDir = Path.Combine(steamDir, "Steam.AppBundle", "Steam", "Contents", "MacOS");
        Directory.CreateDirectory(Path.Combine(steamDir, "steamapps"));
        Directory.CreateDirectory(Path.Combine(steamDir, "config"));
        Directory.CreateDirectory(macOsDir);

        string dylibPath = Path.Combine(macOsDir, "steamclient.dylib");
        string exePath = Path.Combine(macOsDir, "steam_osx");
        File.WriteAllBytes(dylibPath, [0xCF, 0xFA, 0xED, 0xFE]);
        File.WriteAllBytes(exePath, [0xCF, 0xFA, 0xED, 0xFE]);

        ulong steamId64 = 76561197960265728UL + 1337UL;
        File.WriteAllText(
            Path.Combine(steamDir, "config", "loginusers.vdf"),
            $"\"users\"\n{{\n\t\"{steamId64}\"\n\t{{\n\t\t\"AutoLogin\"\t\"1\"\n\t}}\n}}");

        // First: only Steam Helper running -> should NOT report Steam as online.
        var helperOnlyLocator = new MacSteamLocator(
            home,
            _ => null,
            () =>
            [
                new RunningProcessSnapshot(501, "Steam Helper", "/Users/test/Library/Application Support/Steam/Steam Helper.app/Contents/MacOS/Steam Helper"),
                new RunningProcessSnapshot(502, "steamwebhelper", "/Users/test/Library/Application Support/Steam/steamwebhelper"),
            ]);

        var offlineStatus = helperOnlyLocator.GetClientStatus();
        Assert.True(offlineStatus.IsInstalled);
        Assert.False(offlineStatus.IsRunning);
        Assert.Null(offlineStatus.ProcessId);

        // Second: steam_osx running -> should report online with correct PID and ActiveUserId.
        var onlineLocator = new MacSteamLocator(
            home,
            _ => null,
            () =>
            [
                new RunningProcessSnapshot(501, "Steam Helper", "/Users/test/Library/Application Support/Steam/Steam Helper.app/Contents/MacOS/Steam Helper"),
                new RunningProcessSnapshot(812, "steam_osx", exePath),
            ]);

        var install = onlineLocator.LocateInstallation();
        Assert.NotNull(install);
        Assert.Equal(Path.GetFullPath(steamDir), install!.InstallPath);
        Assert.Equal(Path.GetFullPath(dylibPath), install.ClientDllPath);
        Assert.Equal(Path.GetFullPath(exePath), install.ExecutablePath);
        Assert.Equal(1337u, install.ActiveUserId);

        var onlineStatus = onlineLocator.GetClientStatus();
        Assert.True(onlineStatus.IsRunning);
        Assert.Equal(812, onlineStatus.ProcessId);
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
