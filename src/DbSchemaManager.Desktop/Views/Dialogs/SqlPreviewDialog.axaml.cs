using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class SqlPreviewDialog : Window
{
    public SqlPreviewDialog() => InitializeComponent();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
