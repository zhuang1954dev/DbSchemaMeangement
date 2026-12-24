using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace DbSchemaManager.Desktop.Views;

/// <summary>比對第二步：差異樹、選取項目的明細與明細視窗。</summary>
public partial class DiffView : UserControl
{
    private readonly DetailWindowHost _detailWindow;

    public DiffView()
    {
        _detailWindow = new DetailWindowHost(this);
        InitializeComponent();
    }

    // 離開第二步或換了一份比對結果時，明細視窗的內容已經不對應目前的畫面
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty)
            _detailWindow.Close();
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
