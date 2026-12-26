using Avalonia;
using Avalonia.Controls;
using Tally.App.Converters;

namespace Tally.App.Views;

/// <summary>Decode only realized artwork. Recycled list rows must never show a previous game's image.</summary>
public sealed class ArtworkImage : Image
{
    public static readonly StyledProperty<string?> FilePathProperty =
        AvaloniaProperty.Register<ArtworkImage, string?>(nameof(FilePath));

    private static readonly SemaphoreSlim DecodeSlots = new(3, 3);
    private CancellationTokenSource? _pending;

    public string? FilePath
    {
        get => GetValue(FilePathProperty);
        set => SetValue(FilePathProperty, value);
    }

    public bool IsIcon { get; set; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Load(FilePath);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Load(null);
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FilePathProperty && VisualRoot is not null)
            Load(FilePath);
    }

    private async void Load(string? path)
    {
        var previous = _pending;
        _pending = null;
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Previous request already finished and disposed its token source.
            }
        }
        var cache = IsIcon ? BitmapImageCache.Icons : BitmapImageCache.Headers;
        Source = string.IsNullOrWhiteSpace(path) ? null : cache.GetCached(path);
        if (Source is not null || string.IsNullOrWhiteSpace(path)) return;

        using var request = new CancellationTokenSource();
        _pending = request;
        try
        {
            await DecodeSlots.WaitAsync(request.Token);
            try
            {
                var bitmap = await Task.Run(() => cache.GetOrLoad(path), request.Token);
                if (!request.IsCancellationRequested) Source = bitmap;
            }
            finally
            {
                DecodeSlots.Release();
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        finally
        {
            if (_pending == request) _pending = null;
        }
    }
}
