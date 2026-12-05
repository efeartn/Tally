namespace Tally.App.ViewModels;

/// <summary>
/// Abstraction over native open/save file dialogs for JSON backup export and restore.
/// </summary>
public interface IFileDialogService
{
    Task<string?> ShowSaveJsonDialogAsync(string title, string defaultFileName, string? initialDirectory = null);
    Task<string?> ShowOpenJsonDialogAsync(string title, string? initialDirectory = null);
}
