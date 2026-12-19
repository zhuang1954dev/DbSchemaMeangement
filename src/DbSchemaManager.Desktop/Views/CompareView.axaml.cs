using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

public partial class CompareView : UserControl
{
    private DetailWindow? _detailWindow;
    private CompareViewModel? _viewModel;

    public CompareView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelChanged;
        _viewModel = DataContext as CompareViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelChanged;
        CloseDetailWindow();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CloseDetailWindow();
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 回到第一步或換了一份比對結果時，明細視窗的內容已經不對應目前的畫面
        if (e.PropertyName is nameof(CompareViewModel.IsStep2) or nameof(CompareViewModel.Diff))
            CloseDetailWindow();
    }

    private void OpenDetailWindow(object? sender, RoutedEventArgs e)
    {
        if (_detailWindow is not null)
        {
            _detailWindow.Activate();
            return;
        }
        if (_viewModel?.Diff is not { } diff || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        _detailWindow = new DetailWindow { DataContext = diff };
        _detailWindow.Closed += (_, _) => _detailWindow = null;
        _detailWindow.Show(owner);
    }

    private void CloseDetailWindow() => _detailWindow?.Close();
}
