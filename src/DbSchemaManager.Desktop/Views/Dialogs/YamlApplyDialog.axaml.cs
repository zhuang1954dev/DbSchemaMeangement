using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class YamlApplyDialog : Window
{
    public YamlApplyDialog()
    {
        InitializeComponent();
        ScreenBounds.Keep(this);
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
