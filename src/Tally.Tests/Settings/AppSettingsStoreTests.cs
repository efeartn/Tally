using Tally.Core.Settings;
using Xunit;

namespace Tally.Tests.Settings;

public sealed class AppSettingsStoreTests : IDisposable
{
    private readonly string _rootDir;

    public AppSettingsStoreTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallySettingsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [Fact]
    public void Load_ReturnsDefaultsWhenMissingOrCorrupt_AndPersistsChanges()
    {
        string path = Path.Combine(_rootDir, "settings.json");
        var store = new AppSettingsStore(path);

        var defaults = store.Load();
        Assert.True(defaults.AutoCheckUpdates);
        Assert.True(defaults.UseGridView);
        Assert.Null(defaults.SkippedUpdateTag);

        var updated = new AppSettings(AutoCheckUpdates: false, SkippedUpdateTag: "v0.3.0", UseGridView: false);
        store.Save(updated);

        var reloaded = store.Load();
        Assert.Equal(updated, reloaded);

        // Corrupt JSON gracefully falls back to defaults
        File.WriteAllText(path, "{ broken json");
        var fallback = store.Load();
        Assert.True(fallback.AutoCheckUpdates);
        Assert.True(fallback.UseGridView);
        Assert.Equal("Indigo", fallback.AccentPreset);
        Assert.False(fallback.LowRamMode);
    }

    [Fact]
    public void Load_MinimalLegacyJson_AndFullExtendedSettings_WorkSeamlessly()
    {
        string path = Path.Combine(_rootDir, "extended_settings.json");
        var store = new AppSettingsStore(path);

        // Legacy v0.2.x settings file without v0.3.0 properties
        File.WriteAllText(path, "{\"autoCheckUpdates\":false,\"skippedUpdateTag\":\"v0.2.1\",\"useGridView\":false}");
        var migrated = store.Load();
        Assert.False(migrated.AutoCheckUpdates);
        Assert.Equal("v0.2.1", migrated.SkippedUpdateTag);
        Assert.False(migrated.UseGridView);
        Assert.Equal("Indigo", migrated.AccentPreset);
        Assert.False(migrated.LowRamMode);
        Assert.Equal(CloseBehaviorKind.SmartTrayWhenIdling, migrated.CloseBehavior);

        // Save full v0.3.0 settings
        var full = new AppSettings(
            AutoCheckUpdates: true,
            SkippedUpdateTag: null,
            UseGridView: false,
            AccentPreset: "Emerald",
            LowRamMode: true,
            CloseBehavior: CloseBehaviorKind.AlwaysMinimizeToTray,
            FavoriteAppIds: [440u, 620u],
            HiddenAppIds: [228980u],
            IdlerPresets: [new IdlerPreset("Card Farm", [730u, 440u], AutoStopMinutes: 120)]);

        store.Save(full);
        var loaded = store.Load();

        Assert.Equal("Emerald", loaded.AccentPreset);
        Assert.True(loaded.LowRamMode);
        Assert.Equal(CloseBehaviorKind.AlwaysMinimizeToTray, loaded.CloseBehavior);
        Assert.Equal([440u, 620u], loaded.FavoriteAppIds);
        Assert.Equal([228980u], loaded.HiddenAppIds);
        Assert.Single(loaded.IdlerPresets!);
        Assert.Equal("Card Farm", loaded.IdlerPresets![0].Name);
        Assert.Equal([730u, 440u], loaded.IdlerPresets![0].AppIds);
        Assert.Equal(120, loaded.IdlerPresets![0].AutoStopMinutes);
    }

    [Fact]
    public void Load_NullPresetDoesNotPreventStartupOrDiscardValidSettings()
    {
        var store = new AppSettingsStore(Path.Combine(_rootDir, "settings.json"));
        File.WriteAllText(store.SettingsFilePath,
            """{"lowRamMode":true,"idlerPresets":[null,{"name":"Evening","appIds":[440]}]}""");
        var settings = store.Load();
        Assert.True(settings.LowRamMode);
        Assert.Equal("Evening", Assert.Single(settings.IdlerPresets!).Name);
    }

    [Fact]
    public void Load_PersistsLibrarySortAndClampsDefaultAutoStopMinutes()
    {
        var store = new AppSettingsStore(Path.Combine(_rootDir, "sort_settings.json"));
        store.Save(new AppSettings(LibrarySort: "Playtime", DefaultAutoStopMinutes: 90));
        var loaded = store.Load();
        Assert.Equal("Playtime", loaded.LibrarySort);
        Assert.Equal(90, loaded.DefaultAutoStopMinutes);

        File.WriteAllText(store.SettingsFilePath, """{"defaultAutoStopMinutes":9999,"librarySort":"  ","achievementSort":""}""");
        var clamped = store.Load();
        Assert.Equal(1440, clamped.DefaultAutoStopMinutes);
        Assert.Equal("Default", clamped.LibrarySort);
        Assert.Equal("Default", clamped.AchievementSort);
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
            // Ignore cleanup failure.
        }
    }
}
