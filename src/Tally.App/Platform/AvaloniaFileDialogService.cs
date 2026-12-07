using System.IO;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Tally.App.ViewModels;

namespace Tally.App.Platform;

/// <summary>
/// Cross-platform Avalonia StorageProvider-backed file open/save dialog helper for JSON backup export and restore.
/// </summary>
public sealed class AvaloniaFileDialogService : IFileDialogService
{
    private readonly Func<Window?> _ownerProvider;

    public AvaloniaFileDialogService(Func<Window?> ownerProvider)
    {
        _ownerProvider = ownerProvider ?? throw new ArgumentNullException(nameof(ownerProvider));
    }

    public async Task<string?> ShowSaveJsonDialogAsync(string title, string defaultFileName, string? initialDirectory = null)
    {
        IStorageProvider? storage = _ownerProvider()?.StorageProvider;
        if (storage is null || !storage.CanSave)
        {
            return null;
        }

        IStorageFolder? startFolder = await TryGetFolderAsync(storage, initialDirectory).ConfigureAwait(true);
        var options = new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = defaultFileName,
            DefaultExtension = "json",
            SuggestedStartLocation = startFolder,
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType("Tally JSON Backup") { Patterns = ["*.json"] },
            ],
        };

        IStorageFile? file = await storage.SaveFilePickerAsync(options).ConfigureAwait(true);
        return file?.TryGetLocalPath();
    }

    public async Task<string?> ShowOpenJsonDialogAsync(string title, string? initialDirectory = null)
    {
        IStorageProvider? storage = _ownerProvider()?.StorageProvider;
        if (storage is null || !storage.CanOpen)
        {
            return null;
        }

        IStorageFolder? startFolder = await TryGetFolderAsync(storage, initialDirectory).ConfigureAwait(true);
        var options = new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            SuggestedStartLocation = startFolder,
            FileTypeFilter =
            [
                new FilePickerFileType("Tally JSON Backup") { Patterns = ["*.json"] },
            ],
        };

        IReadOnlyList<IStorageFile> files = await storage.OpenFilePickerAsync(options).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private static async Task<IStorageFolder?> TryGetFolderAsync(IStorageProvider storage, string? initialDirectory)
    {
        if (string.IsNullOrWhiteSpace(initialDirectory) || !Directory.Exists(initialDirectory))
        {
            return null;
        }

        try
        {
            return await storage.TryGetFolderFromPathAsync(initialDirectory).ConfigureAwait(true);
        }
        catch
        {
            return null;
        }
    }
}
