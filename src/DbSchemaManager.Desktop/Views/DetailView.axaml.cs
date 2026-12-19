using Avalonia;
using Avalonia.Controls;

namespace DbSchemaManager.Desktop.Views;

/// <summary>選取項目的明細；比對頁右側與明細視窗共用。</summary>
public partial class DetailView : UserControl
{
    /// <summary>顯示在明細標題列右側的內容。</summary>
    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<DetailView, object?>(nameof(HeaderContent));

    private bool _syncing;

    public DetailView()
    {
        InitializeComponent();
        BaseScroll.ScrollChanged += (_, _) => Sync(BaseScroll, TargetScroll);
        TargetScroll.ScrollChanged += (_, _) => Sync(TargetScroll, BaseScroll);
    }

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }

    // 原始 SQL 的兩窗像 WinMerge 一樣同步捲動：兩邊的行已對齊，捲到相同位置即顯示對應的行
    private void Sync(ScrollViewer from, ScrollViewer to)
    {
        if (_syncing || to.Offset == from.Offset)
            return;
        _syncing = true;
        to.Offset = from.Offset;
        _syncing = false;
    }
}
