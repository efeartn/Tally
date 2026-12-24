using System.Text.Json;
using Tally.Core.Models;
using Tally.Core.Settings;

namespace Tally.Core.Library;

/// <summary>
/// Persists resolved Steam app names, types, and artwork paths under the user Tally cache directory
/// so startup renders real game names immediately (even while Steam is offline).
/// </summary>
public sealed class LocalMetadataCache
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    public LocalMetadataCache(string? cacheFilePath = null)
    {
        CacheFilePath = string.IsNullOrWhiteSpace(cacheFilePath)
            ? Path.Combine(AppDataPaths.GetTallyDataDirectory(), "cache", "app_metadata.json")
            : cacheFilePath;
    }

    public string CacheFilePath { get; }

    public Dictionary<uint, SteamAppMetadata> Load()
    {
        if (!File.Exists(CacheFilePath))
        {
            return new Dictionary<uint, SteamAppMetadata>();
        }

        try
        {
            using var stream = File.OpenRead(CacheFilePath);
            var list = JsonSerializer.Deserialize<List<SteamAppMetadata>>(stream, JsonOptions);
            if (list is null)
            {
                return new Dictionary<uint, SteamAppMetadata>();
            }

            var map = new Dictionary<uint, SteamAppMetadata>(list.Count);
            foreach (var item in list)
            {
                if (item is { AppId: > 0 })
                {
                    map[item.AppId] = item;
                }
            }
            return map;
        }
        catch
        {
            return new Dictionary<uint, SteamAppMetadata>();
        }
    }

    public void Save(IReadOnlyDictionary<uint, SteamAppMetadata> metadata, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        string? tempPath = null;
        try
        {
            string? dir = Path.GetDirectoryName(CacheFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            tempPath = CacheFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(stream, metadata.Values.OrderBy(m => m.AppId), JsonOptions);
            }
            if (ct.IsCancellationRequested)
            {
                File.Delete(tempPath);
                return;
            }
            File.Move(tempPath, CacheFilePath, overwrite: true);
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
