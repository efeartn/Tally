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
