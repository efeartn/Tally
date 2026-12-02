using System.Text.Json;
using Tally.Core.Models;

namespace Tally.Core.Library;

/// <summary>
/// Persists resolved Steam app names, types, and artwork paths under %LocalAppData%\Tally\cache\app_metadata.json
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
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Tally",
                "cache",
                "app_metadata.json")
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
            string json = File.ReadAllText(CacheFilePath);
            var list = JsonSerializer.Deserialize<List<SteamAppMetadata>>(json, JsonOptions);
            if (list is null)
            {
                return new Dictionary<uint, SteamAppMetadata>();
            }

            var map = new Dictionary<uint, SteamAppMetadata>(list.Count);
            foreach (var item in list)
            {
                if (item.AppId > 0)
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

    public void Save(IReadOnlyDictionary<uint, SteamAppMetadata> metadata)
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
            string json = JsonSerializer.Serialize(metadata.Values.OrderBy(m => m.AppId).ToList(), JsonOptions);
            File.WriteAllText(tempPath, json);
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
