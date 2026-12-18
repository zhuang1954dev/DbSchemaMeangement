using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.App.Views.Dialogs;

public partial class ConfirmDialog : Window
{
    public ConfirmDialog() => InitializeComponent();

    public ConfirmDialog(string title, string message) : this()
    {
        Title = title;
        Message.Text = message;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
