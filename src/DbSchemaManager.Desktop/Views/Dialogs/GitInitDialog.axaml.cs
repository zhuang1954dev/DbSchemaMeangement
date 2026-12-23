using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class GitInitDialog : Window
{
    public GitInitDialog()
    {
        InitializeComponent();
        ScreenBounds.Keep(this);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is GitInitDialogViewModel vm)
        {
            vm.Done += () => Close(true);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
