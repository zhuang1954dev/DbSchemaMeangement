using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

/// <summary>比對第二步：差異樹、選取項目的明細與明細視窗。</summary>
public partial class DiffView : UserControl
{
    private DetailWindow? _detailWindow;

    public DiffView() => InitializeComponent();

    // 離開第二步或換了一份比對結果時，明細視窗的內容已經不對應目前的畫面
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            CloseDetailWindow();
    }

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
        if (DataContext is not DiffViewModel diff || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        _detailWindow = new DetailWindow { DataContext = diff };
        _detailWindow.Closed += (_, _) => _detailWindow = null;
        _detailWindow.Show(owner);
    }

    private void CloseDetailWindow() => _detailWindow?.Close();
}
