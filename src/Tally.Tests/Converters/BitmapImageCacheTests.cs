using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Tally.App.Converters;
using Xunit;

namespace Tally.Tests.Converters;

public sealed class BitmapImageCacheTests : IDisposable
{
    private readonly string _rootDir;

    public BitmapImageCacheTests()
    {
        _rootDir = Path.Combine(Path.GetTempPath(), "TallyBmpTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_rootDir);
    }

    [AvaloniaFact]
    public void GetOrLoad_DecodesRealImageViaStream_IncludingHashDirectory()
    {
        string hashDir = Path.Combine(_rootDir, "Game#Title");
        Directory.CreateDirectory(hashDir);
        string pngPath = Path.Combine(hashDir, "header#1.png");
        WriteSolidPng(pngPath, width: 16, height: 8);

        var cache = new BitmapImageCache(maxEntries: 16, decodePixelWidth: 8);
        Assert.Null(cache.GetCached(pngPath));
        Bitmap? first = cache.GetOrLoad(pngPath);
        Assert.Same(first, cache.GetCached(pngPath));
        Bitmap? second = cache.GetOrLoad(pngPath);

        Assert.NotNull(first);
        Assert.Equal(8, first!.PixelSize.Width);
        Assert.Same(first, second);
    }

    [AvaloniaFact]
    public void GetOrLoad_DecodesJpegAndEvictsOldestAtLruBound()
    {
        var cache = new BitmapImageCache(maxEntries: 16, decodePixelWidth: 10);
        var paths = new List<string>(17);

        for (int i = 0; i < 17; i++)
        {
            string p = Path.Combine(_rootDir, $"cover_{i}.jpg");
            WriteSolidJpeg(p, width: 20, height: 10);
            paths.Add(p);
        }

        Bitmap? first = cache.GetOrLoad(paths[0]);
        Assert.NotNull(first);
        Assert.Equal(10, first!.PixelSize.Width);

        for (int i = 1; i < 17; i++)
        {
            Assert.NotNull(cache.GetOrLoad(paths[i]));
        }

        // Oldest entry was evicted when inserting the 17th entry into a 16-entry cache, so re-loading decodes a fresh Bitmap.
        Bitmap? reloaded = cache.GetOrLoad(paths[0]);
        Assert.NotNull(reloaded);
        Assert.NotSame(first, reloaded);
    }

    [AvaloniaFact]
    public void GetOrLoad_ReturnsNullGracefully_WhenFileIsMissingOrCorrupt()
    {
        string corruptPath = Path.Combine(_rootDir, "corrupt.jpg");
        File.WriteAllBytes(corruptPath, [0x01, 0x02, 0x03, 0x04]);

        var cache = new BitmapImageCache(maxEntries: 16, decodePixelWidth: 64);

        Assert.Null(cache.GetOrLoad(null));
        Assert.Null(cache.GetOrLoad(Path.Combine(_rootDir, "does-not-exist.jpg")));
        Assert.Null(cache.GetOrLoad(corruptPath));
        // Second lookup hits negative cache cleanly without throwing
        Assert.Null(cache.GetOrLoad(corruptPath));
    }

    [AvaloniaFact]
    public void Configure_TrimsOnShrink_AndResetsOnDecodeWidthChange()
    {
        var cache = new BitmapImageCache(maxEntries: 20, decodePixelWidth: 16);
        var paths = new List<string>(20);

        for (int i = 0; i < 20; i++)
        {
            string p = Path.Combine(_rootDir, $"cfg_{i}.png");
            WriteSolidPng(p, width: 32, height: 16);
            paths.Add(p);
            Assert.NotNull(cache.GetOrLoad(p));
        }

        Assert.Equal(20, cache.Count);

        // Shrinking maxEntries with same width trims down cleanly
        cache.Configure(maxEntries: 16, decodePixelWidth: 16);
        Assert.Equal(16, cache.MaxEntries);
        Assert.Equal(16, cache.Count);

        // Changing decode width clears old scaled bitmaps so images decode at new width
        cache.Configure(maxEntries: 16, decodePixelWidth: 12);
        Assert.Equal(12, cache.DecodePixelWidth);
        Assert.Equal(0, cache.Count);

        Bitmap? redecoded = cache.GetOrLoad(paths[0]);
        Assert.NotNull(redecoded);
        Assert.Equal(12, redecoded!.PixelSize.Width);

        try
        {
            BitmapImageCache.ApplyLowRamMode(true);
            Assert.Equal(BitmapImageCache.LowRamHeaderMaxEntries, BitmapImageCache.Headers.MaxEntries);
            Assert.Equal(BitmapImageCache.LowRamHeaderDecodeWidth, BitmapImageCache.Headers.DecodePixelWidth);
            Assert.Equal(BitmapImageCache.LowRamIconMaxEntries, BitmapImageCache.Icons.MaxEntries);
            Assert.Equal(BitmapImageCache.LowRamIconDecodeWidth, BitmapImageCache.Icons.DecodePixelWidth);
        }
        finally
        {
            BitmapImageCache.ApplyLowRamMode(false);
        }

        Assert.Equal(BitmapImageCache.StandardHeaderMaxEntries, BitmapImageCache.Headers.MaxEntries);
        Assert.Equal(BitmapImageCache.StandardHeaderDecodeWidth, BitmapImageCache.Headers.DecodePixelWidth);
    }

    [AvaloniaFact]
    public async Task ArtworkImage_RecyclingAndDetachingCannotDisplayOldArtwork()
    {
        var first = Path.Combine(_rootDir, "first.png");
        var second = Path.Combine(_rootDir, "second.png");
        WriteSolidPng(first, 32, 16);
        WriteSolidPng(second, 32, 32);
        var image = new App.Views.ArtworkImage { FilePath = first };
        var window = new Avalonia.Controls.Window { Content = image };
        try
        {
            window.Show();
            image.FilePath = second;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (image.Source is null) await Task.Delay(10, timeout.Token);
            var loaded = Assert.IsType<Bitmap>(image.Source);
            Assert.Equal(loaded.PixelSize.Width, loaded.PixelSize.Height);
            image.FilePath = first;
            image.FilePath = second;
            Assert.Same(loaded, image.Source);
            window.Content = null;
            window.UpdateLayout();
            Assert.Null(image.Source);
        }
        finally
        {
            window.Close();
        }
    }

    private static void WriteSolidPng(string path, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        bitmap.Erase(new SKColor(0x63, 0x66, 0xF1, 0xFF));
        using var image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream fs = File.Create(path);
        encoded.SaveTo(fs);
    }

    private static void WriteSolidJpeg(string path, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        bitmap.Erase(new SKColor(0x10, 0xB9, 0x81, 0xFF));
        using var image = SKImage.FromBitmap(bitmap);
        using SKData encoded = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        using FileStream fs = File.Create(path);
        encoded.SaveTo(fs);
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
