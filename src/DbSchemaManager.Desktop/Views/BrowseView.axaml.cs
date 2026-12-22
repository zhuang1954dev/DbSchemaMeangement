using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

public partial class BrowseView : UserControl
{
    private DetailWindow? _detailWindow;

    public BrowseView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        CloseDetailWindow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CloseDetailWindow();
    }

    private void OpenDetailWindow(object? sender, RoutedEventArgs e)
    {
        if (_detailWindow is not null)
        {
            _detailWindow.Activate();
            return;
        }

        if (DataContext is not BrowseViewModel browse || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        _detailWindow = new DetailWindow { DataContext = browse };
        _detailWindow.Closed += (_, _) => _detailWindow = null;
        _detailWindow.Show(owner);
    }

    private void CloseDetailWindow() => _detailWindow?.Close();
}
