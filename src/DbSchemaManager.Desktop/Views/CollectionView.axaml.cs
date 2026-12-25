using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using DbSchemaManager.Desktop.ViewModels;

namespace DbSchemaManager.Desktop.Views;

/// <summary>比對第三步：收集清單、拖曳排序、警告與四個功能。</summary>
public partial class CollectionView : UserControl
{
    private static readonly DataFormat<CollectionRowViewModel> RowFormat =
        DataFormat.CreateInProcessFormat<CollectionRowViewModel>("DbSchemaManager.CollectionRow");

    private Border? _dropTarget;

    public CollectionView()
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
        // 只能放到同一區的列
        var target = RowOf(e.Source);
        e.DragEffects = target is { DataContext: CollectionRowViewModel to }
            && e.DataTransfer.TryGetValue(RowFormat) is { } from && from.IsManual == to.IsManual
                ? DragDropEffects.Move : DragDropEffects.None;
        SetDropTarget(e.DragEffects == DragDropEffects.Move ? target : null);
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        SetDropTarget(null);
        if (RowOf(e.Source) is { DataContext: CollectionRowViewModel to }
            && e.DataTransfer.TryGetValue(RowFormat) is { } from
            && DataContext is CollectionViewModel collection)
        {
            collection.Move(from, to);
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
}
