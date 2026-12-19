using Avalonia.Controls;
using DbSchemaManager.Desktop.Views.Dialogs;

namespace DbSchemaManager.Desktop.Services;

public sealed class DialogService(Func<Window> owner) : IDialogService
{
    public Task<string?> AskPasswordAsync(string connectionName) =>
        new PasswordDialog(connectionName).ShowDialog<string?>(owner());

    public Task<bool> ConfirmAsync(string title, string message) =>
        new ConfirmDialog(title, message).ShowDialog<bool>(owner());

    public Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create) =>
        new NewProjectDialog(create).ShowDialog<bool>(owner());

    public Task<string?> PickFolderAsync(string? currentPath) => FolderPicker.PickAsync(owner(), currentPath);

    public Task<string?> PickFileAsync(string? currentPath) => FilePicker.PickAsync(owner(), currentPath);

    public Task<ExportOptions?> AskExportOptionsAsync(string sourceName) =>
        new ExportDialog(sourceName).ShowDialog<ExportOptions?>(owner());

    public Task<string?> PickSaveFileAsync(string suggestedName) => FilePicker.PickSaveAsync(owner(), suggestedName);
}
