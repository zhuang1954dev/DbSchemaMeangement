using Avalonia;
using Avalonia.Controls;

namespace DbSchemaManager.Desktop.Views;

/// <summary>選取項目的明細；比對頁右側與明細視窗共用。</summary>
public partial class DetailView : UserControl
{
    /// <summary>顯示在明細標題列右側的內容。</summary>
    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<DetailView, object?>(nameof(HeaderContent));

    public DetailView() => InitializeComponent();

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }
}
