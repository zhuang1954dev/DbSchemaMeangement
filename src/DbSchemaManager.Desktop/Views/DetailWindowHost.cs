using Avalonia.Controls;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

/// <summary>「在新視窗開啟」的明細視窗：最多開一個，已開啟時切到該視窗。關閉的時機由 <paramref name="view"/> 決定。</summary>
internal sealed class DetailWindowHost(Control view)
{
    private DetailWindow? _window;

    public void Open()
    {
        if (_window is not null)
        {
            _window.Activate();
            return;
        }

        if (view.DataContext is not IDetailSource source || TopLevel.GetTopLevel(view) is not Window owner)
        {
            return;
        }

        _window = new DetailWindow { DataContext = source };
        _window.Closed += (_, _) => _window = null;
        _window.Show(owner);
    }

    public void Close() => _window?.Close();
}
