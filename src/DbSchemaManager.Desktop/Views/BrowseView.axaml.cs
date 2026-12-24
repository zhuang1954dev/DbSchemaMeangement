using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.Desktop.Views;

public partial class BrowseView : UserControl
{
    private readonly DetailWindowHost _detailWindow;

    public BrowseView()
    {
        _detailWindow = new DetailWindowHost(this);
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _detailWindow.Close();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _detailWindow.Close();
    }

    private void OpenDetailWindow(object? sender, RoutedEventArgs e) => _detailWindow.Open();
}
