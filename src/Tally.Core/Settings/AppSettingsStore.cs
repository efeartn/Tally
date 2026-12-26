using System.Text.Json;

namespace Tally.Core.Settings;

public enum CloseBehaviorKind
{
    SmartTrayWhenIdling = 0,
    AlwaysMinimizeToTray = 1,
    AlwaysExit = 2,
}

public sealed record IdlerPreset(
    string Name,
    IReadOnlyList<uint> AppIds,
    int AutoStopMinutes = 0);

public sealed record AppSettings(
    bool AutoCheckUpdates = true,
    string? SkippedUpdateTag = null,
    bool UseGridView = true,
    string AccentPreset = "Indigo",
    bool LowRamMode = false,
    CloseBehaviorKind CloseBehavior = CloseBehaviorKind.SmartTrayWhenIdling,
    IReadOnlyList<uint>? FavoriteAppIds = null,
    IReadOnlyList<uint>? HiddenAppIds = null,
    IReadOnlyList<IdlerPreset>? IdlerPresets = null,
    string AchievementSort = "Default",
    string LibrarySort = "Default",
    int DefaultAutoStopMinutes = 0);

/// <summary>
/// Lightweight local JSON settings persisted under the per-user Tally data directory.
/// </summary>
public sealed class AppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public AppSettingsStore(string? settingsFilePath = null)
    {
        SettingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? Path.Combine(AppDataPaths.GetTallyDataDirectory(), "settings.json")
            : settingsFilePath;
    }

    public string SettingsFilePath { get; }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            return new AppSettings();
        }

        try
        {
            string json = File.ReadAllText(SettingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new AppSettings();
            }

            if (loaded.IdlerPresets?.Any(p => p is null) == true)
            {
                loaded = loaded with { IdlerPresets = loaded.IdlerPresets.Where(p => p is not null).ToArray() };
            }
            int clampedAutoStop = Math.Clamp(loaded.DefaultAutoStopMinutes, 0, 1440);
            string normalizedAccent = string.IsNullOrWhiteSpace(loaded.AccentPreset) ? "Indigo" : loaded.AccentPreset;
            string normalizedAchSort = string.IsNullOrWhiteSpace(loaded.AchievementSort) ? "Default" : loaded.AchievementSort;
            string normalizedLibSort = string.IsNullOrWhiteSpace(loaded.LibrarySort) ? "Default" : loaded.LibrarySort;
            if (clampedAutoStop != loaded.DefaultAutoStopMinutes ||
                normalizedAccent != loaded.AccentPreset ||
                normalizedAchSort != loaded.AchievementSort ||
                normalizedLibSort != loaded.LibrarySort)
            {
                loaded = loaded with
                {
                    AccentPreset = normalizedAccent,
                    AchievementSort = normalizedAchSort,
                    LibrarySort = normalizedLibSort,
                    DefaultAutoStopMinutes = clampedAutoStop,
                };
            }
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string? tempPath = null;
        try
        {
            string? dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            tempPath = SettingsFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
        catch
        {
            if (tempPath is not null)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            }
        }
    }
}
