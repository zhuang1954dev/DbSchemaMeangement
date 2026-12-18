using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class NewProjectDialog : Window
{
    public NewProjectDialog()
    {
        InitializeComponent();
        Opened += (_, _) => NameBox.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            Error.IsVisible = true;
            return;
        }

        Close(new NewProjectInput(NameBox.Text, FolderBox.Text ?? ""));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
