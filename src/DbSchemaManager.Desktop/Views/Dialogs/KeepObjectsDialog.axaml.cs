using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DbSchemaManager.Desktop.Views.Dialogs;

public partial class KeepObjectsDialog : Window
{
    private bool _syncing;

    public KeepObjectsDialog()
    {
        InitializeComponent();
        Panes.AddHandler(ScrollViewer.ScrollChangedEvent, OnPaneScrolled);
    }

    // 各個定義同步捲動，捲到相同位置即顯示對應的行
    private void OnPaneScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (_syncing || e.Source is not ScrollViewer from)
        {
            return;
        }

        _syncing = true;
        foreach (var other in Panes.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s != from))
        {
            other.Offset = from.Offset;
        }

        _syncing = false;
    }

    private void OnOk(object? sender, RoutedEventArgs e) => Close(true);

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
