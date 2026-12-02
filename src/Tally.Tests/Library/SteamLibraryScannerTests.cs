using System.Text;
using Tally.Core.Library;
using Tally.Core.Models;
using Tally.Core.Vdf;
using Xunit;

namespace Tally.Tests.Library;

public sealed class SteamLibraryScannerTests : IDisposable
{
    private readonly string _rootDir;

    public SteamLibraryScannerTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyScannerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void Scan_MultiLibraryManifestsLocalConfigAndSchemas_DiscoversAndMergesCleanly()
    {
        string primarySteam = Path.Combine(_rootDir, "Steam");
        string secondaryLib = Path.Combine(_rootDir, "SecondaryLib");
        Directory.CreateDirectory(Path.Combine(primarySteam, "steamapps"));
        Directory.CreateDirectory(Path.Combine(secondaryLib, "steamapps"));
        Directory.CreateDirectory(Path.Combine(primarySteam, "userdata", "919289816", "config"));
        Directory.CreateDirectory(Path.Combine(primarySteam, "appcache", "stats"));

        // libraryfolders.vdf pointing to both primary and secondary libraries
        string escapedPrimary = primarySteam.Replace(@"\", @"\\");
        string escapedSecondary = secondaryLib.Replace(@"\", @"\\");
        File.WriteAllText(
            Path.Combine(primarySteam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\"{escapedPrimary}\"\n\t}}\n\t\"1\"\n\t{{\n\t\t\"path\"\t\"{escapedSecondary}\"\n\t}}\n}}");

        // Installed game in secondary library + redistributable (should be skipped)
        File.WriteAllText(
            Path.Combine(secondaryLib, "steamapps", "appmanifest_440.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\"440\"\n\t\"name\"\t\"Team Fortress 2\"\n\t\"installdir\"\t\"Team Fortress 2\"\n\t\"LastPlayed\"\t\"1767386872\"\n\t\"SizeOnDisk\"\t\"25000000000\"\n}");
        File.WriteAllText(
            Path.Combine(primarySteam, "steamapps", "appmanifest_228980.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\"228980\"\n\t\"name\"\t\"Steamworks Common Redistributables\"\n\t\"installdir\"\t\"Steamworks Shared\"\n}");

        // localconfig.vdf adds playtime for installed 440 and known non-installed 620
        File.WriteAllText(
            Path.Combine(primarySteam, "userdata", "919289816", "config", "localconfig.vdf"),
            "\"UserLocalConfigStore\"\n{\n\t\"Software\"\n\t{\n\t\t\"Valve\"\n\t\t{\n\t\t\t\"Steam\"\n\t\t\t{\n\t\t\t\t\"apps\"\n\t\t\t\t{\n\t\t\t\t\t\"440\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"Playtime\"\t\"665\"\n\t\t\t\t\t}\n\t\t\t\t\t\"620\"\n\t\t\t\t\t{\n\t\t\t\t\t\t\"Playtime\"\t\"180\"\n\t\t\t\t\t\t\"LastPlayed\"\t\"1750000000\"\n\t\t\t\t\t}\n\t\t\t\t}\n\t\t\t}\n\t\t}\n\t}\n}");

        // Binary schema gives real name for non-installed App 620
        WriteMinimalSchema(Path.Combine(primarySteam, "appcache", "stats", "UserGameStatsSchema_620.bin"), "620", "Portal 2");

        var scanner = new SteamLibraryScanner();
        var games = scanner.Scan(new SteamInstallation(primarySteam, null, null, 919289816));

        Assert.Equal(2, games.Count);
        Assert.DoesNotContain(games, g => g.AppId == 228980);

        var tf2 = games[0];
        Assert.Equal(440u, tf2.AppId);
        Assert.True(tf2.IsInstalled);
        Assert.Equal("Team Fortress 2", tf2.Name);
        Assert.Equal(665, tf2.PlaytimeMinutes);
        Assert.Equal(Path.Combine(secondaryLib, "steamapps", "common", "Team Fortress 2"), tf2.InstallPath);

        var portal2 = games[1];
        Assert.Equal(620u, portal2.AppId);
        Assert.False(portal2.IsInstalled);
        Assert.True(portal2.HasLocalSchema);
        Assert.Equal("Portal 2", portal2.Name);
        Assert.Equal(180, portal2.PlaytimeMinutes);
    }

    [Fact]
    public void DiscoverLibraryRoots_PreservesDriveRootTrailingSlash()
    {
        string primarySteam = Path.Combine(_rootDir, "SteamDriveTest");
        Directory.CreateDirectory(Path.Combine(primarySteam, "steamapps"));
        File.WriteAllText(
            Path.Combine(primarySteam, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\"D:\\\\\"\n\t}\n}");

        var roots = SteamLibraryScanner.DiscoverLibraryRoots(primarySteam);
        Assert.Contains(@"D:\", roots);
    }

    [Fact]
    public void Scan_LibraryCacheAndMetadataMerge_ResolvesOfficialNamesAndTypes()
    {
        string primarySteam = Path.Combine(_rootDir, "SteamMetaTest");
        Directory.CreateDirectory(Path.Combine(primarySteam, "appcache", "librarycache", "730"));
        Directory.CreateDirectory(Path.Combine(primarySteam, "appcache", "librarycache", "300001"));

        var metadata = new Dictionary<uint, SteamAppMetadata>
        {
            [730] = new(730, "Counter-Strike 2", "game", true, "abc123/header.jpg", null, null),
            [300001] = new(300001, "Some Soundtrack", "music", true, null, null, null),
        };

        var scanner = new SteamLibraryScanner();
        var games = scanner.Scan(new SteamInstallation(primarySteam, null, null, 0), metadata);

        Assert.Equal(2, games.Count);
        var cs2 = Assert.Single(games, g => g.AppId == 730);
        Assert.Equal("Counter-Strike 2", cs2.Name);
        Assert.True(cs2.IsStandardGame);
        Assert.True(cs2.IsOwned);
        Assert.Equal("abc123/header.jpg", cs2.HeaderImageAsset);

        var ost = Assert.Single(games, g => g.AppId == 300001);
        Assert.Equal("Some Soundtrack", ost.Name);
        Assert.False(ost.IsStandardGame);
        Assert.Equal("music", ost.AppType);
    }

    [Fact]
    public void LocalMetadataCache_SaveAndLoad_RoundTripsCleanly()
    {
        string cacheFile = Path.Combine(_rootDir, "meta", "app_metadata.json");
        var cache = new LocalMetadataCache(cacheFile);

        var original = new Dictionary<uint, SteamAppMetadata>
        {
            [440] = new(440, "Team Fortress 2", "game", true, "header.jpg", "capsule.jpg", "logo123"),
            [105600] = new(105600, "Terraria", "game", true, null, null, null),
        };

        cache.Save(original);
        var loaded = cache.Load();

        Assert.Equal(2, loaded.Count);
        Assert.Equal("Team Fortress 2", loaded[440].Name);
        Assert.Equal("header.jpg", loaded[440].HeaderImageAsset);
        Assert.Equal("Terraria", loaded[105600].Name);
    }

    private static void WriteMinimalSchema(string path, string appId, string gameName)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs, Encoding.UTF8);
        bw.Write((byte)BinaryVdfType.None);
        bw.Write(Encoding.UTF8.GetBytes(appId));
        bw.Write((byte)0);
        bw.Write((byte)BinaryVdfType.String);
        bw.Write(Encoding.UTF8.GetBytes("gamename"));
        bw.Write((byte)0);
        bw.Write(Encoding.UTF8.GetBytes(gameName));
        bw.Write((byte)0);
        bw.Write((byte)BinaryVdfType.End);
        bw.Write((byte)BinaryVdfType.End);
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
            // Best-effort temp cleanup.
        }
    }
}
