using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class ExportDialog : Window
{
    public ExportDialog() => InitializeComponent();

    public ExportDialog(string sourceName) : this()
    {
        Message.Text = $"把「{sourceName}」的完整 schema 匯出成單一 YAML 檔。";
    }

    private void OnEncryptChanged(object? sender, RoutedEventArgs e)
    {
        PasswordPanel.IsVisible = EncryptBox.IsChecked == true;
        ErrorText.IsVisible = false;
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        var encrypt = EncryptBox.IsChecked == true;
        var password = PasswordBox.Text ?? "";
        if (ExportService.ValidatePassword(encrypt, password, ConfirmBox.Text ?? "") is { } error)
        {
            ErrorText.Text = error;
            ErrorText.IsVisible = true;
            return;
        }

        Close(new ExportOptions(encrypt ? password : null));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(null);
}
