using Microsoft.Win32;
using Tally.App.ViewModels;

namespace Tally.App.Platform.Windows;

/// <summary>
/// Windows SaveFileDialog / OpenFileDialog wrapper for JSON achievement and stat backups.
/// </summary>
public sealed class WindowsFileDialogService : IFileDialogService
{
    public string? ShowSaveJsonDialog(string title, string defaultFileName, string? initialDirectory = null)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = defaultFileName,
            DefaultExt = ".json",
            Filter = "Tally Backup (*.json)|*.json|All Files (*.*)|*.*",
            AddExtension = true,
            OverwritePrompt = true,
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? ShowOpenJsonDialog(string title, string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            DefaultExt = ".json",
            Filter = "Tally Backup (*.json)|*.json|All Files (*.*)|*.*",
            CheckFileExists = true,
        };

        if (!string.IsNullOrWhiteSpace(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
