using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using DbSchemaManager.Desktop.ViewModels;
using DbSchemaManager.Desktop.Views.Dialogs;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.Services;

public sealed class DialogService(Func<Window> owner) : IDialogService
{
    public Task<string?> AskPasswordAsync(string connectionName, string initialPassword) =>
        new PasswordDialog(connectionName, initialPassword).ShowDialog<string?>(owner());

    public Task<bool> ConfirmAsync(string title, string message) =>
        new ConfirmDialog(title, message).ShowDialog<bool>(owner());

    public Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create) =>
        new NewProjectDialog(create).ShowDialog<bool>(owner());

    public Task<string?> PickFolderAsync(string? currentPath) => FolderPicker.PickAsync(owner(), currentPath);

    public Task<bool> OpenFolderAsync(string path) =>
        owner().Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path));

    public Task<bool> ShowSqlFileAsync(SqlFileDialogViewModel dialog) =>
        new SqlFileDialog { DataContext = dialog }.ShowDialog<bool>(owner());

    public Task<bool> ShowExecuteAsync(ExecuteDialogViewModel dialog) =>
        new ExecuteDialog { DataContext = dialog }.ShowDialog<bool>(owner());

    public Task<bool> ShowYamlApplyAsync(YamlApplyDialogViewModel dialog) =>
        new YamlApplyDialog { DataContext = dialog }.ShowDialog<bool>(owner());

    public async Task<IReadOnlyList<SchemaObjectKey>?> AskKeepAsync(KeepObjectsDialogViewModel dialog)
    {
        var top = owner();
        while (top.OwnedWindows.LastOrDefault(w => w.IsDialog) is { } child)
        {
            top = child;
        }

        return await new KeepObjectsDialog { DataContext = dialog }.ShowDialog<bool>(top) ? dialog.Kept : null;
    }

    public Task ShowSqlPreviewAsync(SqlPreviewDialogViewModel dialog) =>
        new SqlPreviewDialog { DataContext = dialog }.ShowDialog(owner());

    public Task<bool> ShowBaselineYamlAsync(BaselineYamlDialogViewModel dialog) =>
        new BaselineYamlDialog { DataContext = dialog }.ShowDialog<bool>(owner());

    public Task<bool> ShowGitInitAsync(GitInitDialogViewModel dialog) =>
        new GitInitDialog { DataContext = dialog }.ShowDialog<bool>(owner());

    public async Task CopyAsync(string text)
    {
        if (owner().Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}
