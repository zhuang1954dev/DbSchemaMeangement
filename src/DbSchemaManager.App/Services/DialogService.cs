using Avalonia.Controls;
using DbSchemaManager.App.Views.Dialogs;

namespace DbSchemaManager.App.Services;

public sealed class DialogService(Func<Window> owner) : IDialogService
{
    public Task<string?> AskPasswordAsync(string connectionName) =>
        new PasswordDialog(connectionName).ShowDialog<string?>(owner());

    public Task<bool> ConfirmAsync(string title, string message) =>
        new ConfirmDialog(title, message).ShowDialog<bool>(owner());

    public Task<NewProjectInput?> AskNewProjectAsync() =>
        new NewProjectDialog().ShowDialog<NewProjectInput?>(owner());
}
