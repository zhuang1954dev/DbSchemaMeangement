using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class BaselineYamlDialog : Window
{
    public BaselineYamlDialog() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is BaselineYamlDialogViewModel vm)
        {
            vm.Created += () => Close(true);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
