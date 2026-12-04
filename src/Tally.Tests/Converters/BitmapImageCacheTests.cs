using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    [Fact]
    public void GetOrLoad_DecodesRealImageViaStream_IncludingHashDirectory_AndFreezes()
    {
        string hashDir = Path.Combine(_rootDir, "Game#Title");
        Directory.CreateDirectory(hashDir);
        string pngPath = Path.Combine(hashDir, "header#1.png");
        WriteSolidPng(pngPath, width: 16, height: 8);

        var cache = new BitmapImageCache(maxEntries: 16, decodePixelWidth: 8);
        BitmapSource? first = cache.GetOrLoad(pngPath);
        BitmapSource? second = cache.GetOrLoad(pngPath);

        Assert.NotNull(first);
        Assert.True(first!.IsFrozen);
        Assert.Equal(8, first.PixelWidth);
        Assert.Same(first, second);
    }

    [Fact]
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

        BitmapSource? first = cache.GetOrLoad(paths[0]);
        Assert.NotNull(first);
        Assert.Equal(10, first!.PixelWidth);

        for (int i = 1; i < 17; i++)
        {
            Assert.NotNull(cache.GetOrLoad(paths[i]));
        }

        // Oldest entry was evicted when inserting the 17th entry into a 16-entry cache, so re-loading decodes a fresh frozen instance
        BitmapSource? reloaded = cache.GetOrLoad(paths[0]);
        Assert.NotNull(reloaded);
        Assert.NotSame(first, reloaded);
    }

    [Fact]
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

    [Fact]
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

        var redecoded = cache.GetOrLoad(paths[0]);
        Assert.NotNull(redecoded);
        Assert.Equal(12, redecoded!.PixelWidth);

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

    private static void WriteSolidPng(string path, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 0xE5;
            pixels[i + 1] = 0x46;
            pixels[i + 2] = 0x4F;
            pixels[i + 3] = 0xFF;
        }

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private static void WriteSolidJpeg(string path, int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 0x10;
            pixels[i + 1] = 0xB9;
            pixels[i + 2] = 0x81;
            pixels[i + 3] = 0xFF;
        }

        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var fs = File.Create(path);
        encoder.Save(fs);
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
