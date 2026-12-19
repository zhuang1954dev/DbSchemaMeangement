using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class NewProjectDialog : Window
{
    private readonly Func<NewProjectInput, string?> _create = _ => null;

    public NewProjectDialog()
    {
        InitializeComponent();
        Opened += (_, _) => NameBox.Focus();
    }

    public NewProjectDialog(Func<NewProjectInput, string?> create) : this() => _create = create;

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if (await FolderPicker.PickAsync(this, FolderBox.Text) is { } path)
        {
            FolderBox.Text = path;
        }
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            Error.Text = "請輸入專案名稱";
            Error.IsVisible = true;
            return;
        }

        if (_create(new NewProjectInput(NameBox.Text, FolderBox.Text ?? "")) is { } error)
        {
            Error.Text = error;
            Error.IsVisible = true;
            return;
        }

        Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
