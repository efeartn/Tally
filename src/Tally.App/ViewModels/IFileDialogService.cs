namespace Tally.App.ViewModels;

/// <summary>
/// Abstraction over native open/save file dialogs for backup export and restore.
/// </summary>
public interface IFileDialogService
{
    string? ShowSaveJsonDialog(string title, string defaultFileName, string? initialDirectory = null);
    string? ShowOpenJsonDialog(string title, string? initialDirectory = null);
}
