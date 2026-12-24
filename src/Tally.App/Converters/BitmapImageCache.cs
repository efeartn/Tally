using Avalonia.Media.Imaging;

namespace Tally.App.Converters;

/// <summary>
/// Thread-safe, bounded LRU cache of Skia-backed <see cref="Bitmap"/> instances decoded to target display width
/// so tall game libraries and achievement lists stay light on RAM on both high-end and low-spec PCs.
/// </summary>
public sealed class BitmapImageCache
{
    public const int StandardHeaderMaxEntries = 220;
    public const int StandardHeaderDecodeWidth = 320;
    public const int StandardIconMaxEntries = 320;
    public const int StandardIconDecodeWidth = 64;

    public const int LowRamHeaderMaxEntries = 64;
    public const int LowRamHeaderDecodeWidth = 220;
    public const int LowRamIconMaxEntries = 96;
    public const int LowRamIconDecodeWidth = 48;

    private const int MaxFailedPathEntries = 512;

    private static readonly StringComparer PathComparer = OperatingSystem.IsLinux()
        ? StringComparer.Ordinal
        : StringComparer.OrdinalIgnoreCase;

    public static BitmapImageCache Headers { get; } = new(StandardHeaderMaxEntries, StandardHeaderDecodeWidth);
    public static BitmapImageCache Icons { get; } = new(StandardIconMaxEntries, StandardIconDecodeWidth);

    private readonly object _gate = new();
    private readonly Dictionary<string, LinkedListNode<CacheEntry>> _map = new(PathComparer);
    private readonly LinkedList<CacheEntry> _lru = new();
    private readonly HashSet<string> _failedPaths = new(PathComparer);
    private int _maxEntries;
    private int _decodePixelWidth;
    private bool _lowRamMode;
    private int _generation;

    public BitmapImageCache(int maxEntries, int decodePixelWidth)
    {
        _maxEntries = Math.Max(8, maxEntries);
        _decodePixelWidth = Math.Max(0, decodePixelWidth);
    }

    public int MaxEntries
    {
        get
        {
            lock (_gate)
            {
                return _maxEntries;
            }
        }
    }

    public int DecodePixelWidth
    {
        get
        {
            lock (_gate)
            {
                return _decodePixelWidth;
            }
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _map.Count;
            }
        }
    }

    public static void ApplyLowRamMode(bool lowRamMode)
    {
        if (lowRamMode)
        {
            Headers.Configure(LowRamHeaderMaxEntries, LowRamHeaderDecodeWidth, lowRamMode: true);
            Icons.Configure(LowRamIconMaxEntries, LowRamIconDecodeWidth, lowRamMode: true);
        }
        else
        {
            Headers.Configure(StandardHeaderMaxEntries, StandardHeaderDecodeWidth, lowRamMode: false);
            Icons.Configure(StandardIconMaxEntries, StandardIconDecodeWidth, lowRamMode: false);
        }
    }

    public static void ClearAll()
    {
        Headers.Clear();
        Icons.Clear();
    }

    public static void ClearAllFailedPaths()
    {
        Headers.ClearFailedPaths();
        Icons.ClearFailedPaths();
    }

    public void Configure(int maxEntries, int decodePixelWidth)
        => Configure(maxEntries, decodePixelWidth, _lowRamMode);

    public void Configure(int maxEntries, int decodePixelWidth, bool lowRamMode)
    {
        int normalizedMax = Math.Max(8, maxEntries);
        int normalizedWidth = Math.Max(0, decodePixelWidth);

        lock (_gate)
        {
            bool widthChanged = normalizedWidth != _decodePixelWidth;
            _maxEntries = normalizedMax;
            _decodePixelWidth = normalizedWidth;
            _lowRamMode = lowRamMode;

            if (widthChanged)
            {
                _generation++;
                _map.Clear();
                _lru.Clear();
                _failedPaths.Clear();
                return;
            }

            while (_lru.Count > _maxEntries && _lru.Last is { } oldest)
            {
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }
        }
    }

    // UI fast path for normalized file paths. Never touch the filesystem here.
    internal Bitmap? GetCached(string path)
    {
        lock (_gate)
        {
            return TouchEntry(path);
        }
    }

    private Bitmap? TouchEntry(string path)
    {
        if (!_map.TryGetValue(path, out var node)) return null;
        _lru.Remove(node);
        _lru.AddFirst(node);
        return node.Value.Image;
    }

    public Bitmap? GetOrLoad(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return null;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch
        {
            return null;
        }

        int decodeWidth;
        bool lowRam;
        int generation;
        lock (_gate)
        {
            if (_failedPaths.Contains(fullPath))
            {
                return null;
            }

            if (TouchEntry(fullPath) is { } hit) return hit;
            decodeWidth = _decodePixelWidth;
            lowRam = _lowRamMode;
            generation = _generation;
        }

        if (!File.Exists(fullPath))
        {
            return null;
        }

        Bitmap? loaded = TryDecode(fullPath, decodeWidth, lowRam);
        if (loaded is null)
        {
            lock (_gate)
            {
                if (generation != _generation || _map.ContainsKey(fullPath)) return null;
                if (_failedPaths.Count >= MaxFailedPathEntries)
                {
                    _failedPaths.Clear();
                }
                _failedPaths.Add(fullPath);
            }

            return null;
        }

        lock (_gate)
        {
            // Clear or a mode switch may have occurred during decoding. The requesting
            // control can still display this bitmap, but it must not refill the new cache.
            if (generation != _generation) return loaded;
            _failedPaths.Remove(fullPath);
            if (TouchEntry(fullPath) is { } winner)
            {
                loaded.Dispose();
                return winner;
            }

            while (_lru.Count >= _maxEntries && _lru.Last is { } oldest)
            {
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }

            var entry = new CacheEntry(fullPath, loaded);
            var node = new LinkedListNode<CacheEntry>(entry);
            _lru.AddFirst(node);
            _map[fullPath] = node;
            return loaded;
        }
    }

    public void ClearFailedPaths()
    {
        lock (_gate)
        {
            _failedPaths.Clear();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _generation++;
            _map.Clear();
            _lru.Clear();
            _failedPaths.Clear();
        }
    }

    private static Bitmap? TryDecode(string filePath, int decodePixelWidth, bool lowRamMode)
    {
        try
        {
            using var stream = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);

            if (decodePixelWidth > 0)
            {
                BitmapInterpolationMode quality = lowRamMode
                    ? BitmapInterpolationMode.LowQuality
                    : BitmapInterpolationMode.MediumQuality;
                return Bitmap.DecodeToWidth(stream, decodePixelWidth, quality);
            }

            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    private readonly record struct CacheEntry(string Key, Bitmap Image);
}
