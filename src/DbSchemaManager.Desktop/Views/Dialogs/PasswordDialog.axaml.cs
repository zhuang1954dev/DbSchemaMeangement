using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class PasswordDialog : Window
{
    public PasswordDialog() => InitializeComponent();

    public PasswordDialog(string connectionName) : this()
    {
        Message.Text = $"請輸入連線「{connectionName}」的密碼";
        Opened += (_, _) => PasswordBox.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(PasswordBox.Text ?? "");

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
