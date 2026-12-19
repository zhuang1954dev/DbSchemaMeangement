using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

public partial class CompareView : UserControl
{
    private DetailWindow? _detailWindow;
    private CompareViewModel? _viewModel;

    private static readonly DataFormat<CollectionRowViewModel> RowFormat =
        DataFormat.CreateInProcessFormat<CollectionRowViewModel>("DbSchemaManager.CollectionRow");

    private Border? _dropTarget;

    public CompareView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, (_, _) => SetDropTarget(null));
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    // 收集清單：拖曳 ⠿ 把該列移到放開位置的那一列
    private async void OnDragHandlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: CollectionRowViewModel row })
            return;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(RowFormat, row));
        await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);
        SetDropTarget(null);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var target = RowOf(e.Source);
        e.DragEffects = target is not null && e.DataTransfer.Contains(RowFormat) ? DragDropEffects.Move : DragDropEffects.None;
        SetDropTarget(e.DragEffects == DragDropEffects.Move ? target : null);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        SetDropTarget(null);
        if (RowOf(e.Source) is { DataContext: CollectionRowViewModel to }
            && e.DataTransfer.TryGetValue(RowFormat) is { } from
            && _viewModel?.Collection is { } collection)
        {
            collection.Move(from.Index, to.Index);
        }
    }

    private static Border? RowOf(object? source) =>
        (source as Visual)?.GetSelfAndVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("order-row"));

    private void SetDropTarget(Border? target)
    {
        _dropTarget?.Classes.Remove("over");
        _dropTarget = target;
        _dropTarget?.Classes.Add("over");
    }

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
