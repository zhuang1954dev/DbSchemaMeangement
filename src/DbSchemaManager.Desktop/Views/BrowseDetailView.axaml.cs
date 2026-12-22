using Avalonia;
using Avalonia.Controls;

namespace DbSchemaManager.Desktop.Views;

/// <summary>專案 Schema 選取項目的明細；頁面右側與明細視窗共用。</summary>
public partial class BrowseDetailView : UserControl
{
    /// <summary>顯示在明細標題列右側的內容。</summary>
    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<BrowseDetailView, object?>(nameof(HeaderContent));

    public BrowseDetailView() => InitializeComponent();

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }
}
