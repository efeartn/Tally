using System.IO;
using System.Windows.Media.Imaging;

namespace Tally.App.Converters;

/// <summary>
/// Thread-safe bounded LRU cache of frozen, pre-scaled BitmapImage instances to keep WPF memory low
/// and scrolling smooth without leaking into WPF's static ImagingCache or failing on '#'/'?' paths.
/// </summary>
public sealed class BitmapImageCache
{
    public static BitmapImageCache Headers { get; } = new(maxEntries: 220, decodePixelWidth: 240);
    public static BitmapImageCache Icons { get; } = new(maxEntries: 320, decodePixelWidth: 48);

    private readonly int _maxEntries;
    private readonly int _decodePixelWidth;
    private readonly object _sync = new();
    private readonly Dictionary<string, LinkedListNode<CacheItem>> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<CacheItem> _lru = new();

    public BitmapImageCache(int maxEntries, int decodePixelWidth)
    {
        _maxEntries = Math.Max(16, maxEntries);
        _decodePixelWidth = Math.Max(0, decodePixelWidth);
    }

    public BitmapSource? GetOrLoad(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        lock (_sync)
        {
            if (_map.TryGetValue(filePath, out var existing))
            {
                _lru.Remove(existing);
                _lru.AddFirst(existing);
                return existing.Value.Image;
            }
        }

        if (!File.Exists(filePath))
        {
            return null;
        }

        BitmapImage? decoded = DecodeFrozen(filePath, _decodePixelWidth);

        lock (_sync)
        {
            if (_map.TryGetValue(filePath, out var raceExisting))
            {
                _lru.Remove(raceExisting);
                _lru.AddFirst(raceExisting);
                return raceExisting.Value.Image;
            }

            // Cache both valid bitmaps and failed decodes (null) inside the bounded LRU so corrupt files
            // do not repeatedly thrash WIC/disk on every virtualized scroll recycle.
            var node = new LinkedListNode<CacheItem>(new CacheItem(filePath, decoded));
            _lru.AddFirst(node);
            _map[filePath] = node;

            while (_lru.Count > _maxEntries && _lru.Last is { } oldest)
            {
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }
        }

        return decoded;
    }

    public void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    private static BitmapImage? DecodeFrozen(string path, int decodePixelWidth)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache;
            if (decodePixelWidth > 0)
            {
                bmp.DecodePixelWidth = decodePixelWidth;
            }
            bmp.StreamSource = stream;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private readonly record struct CacheItem(string Key, BitmapSource? Image);
}
