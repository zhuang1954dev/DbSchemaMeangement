using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

public abstract class DiffRow : ObservableObject
{
    /// <summary>勾選狀態改變後，重新讀取這一列顯示的狀態。</summary>
    public virtual void Refresh() { }
}

/// <summary>差異類型標籤（新增、刪除、修改）的文字與顏色。</summary>
public sealed record KindStyle(string Text, IBrush Foreground, IBrush Background)
{
    public static KindStyle Of(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Added => new("新增", Brush.Parse("#2f7a4b"), Brush.Parse("#e1f0e6")),
        DifferenceKind.Removed => new("刪除", Brush.Parse("#a8453d"), Brush.Parse("#f6e1de")),
        _ => new("修改", Brush.Parse("#8a6414"), Brush.Parse("#f7ecce")),
    };
}

/// <summary>有核取方塊、可整組勾選的列（物件類型、物件）。</summary>
public abstract class CheckableRow(IReadOnlyList<DiffItem> items, DiffViewModel owner) : DiffRow
{
    protected IReadOnlyList<DiffItem> Items => items;

    public bool? CheckState
    {
        get => DiffSelection.StateOf(items);
        set
        {
            // 全部勾選 → 取消；沒勾或部分勾選 → 全部勾選
            owner.Selection.SetRange(items, DiffSelection.StateOf(items) != true);
            owner.RefreshStates();
        }
    }

    public bool IsPickable => items.Any(i => !i.IsBlocked);

    public string SelectedText => $"已勾選 {items.Count(i => i.IsSelected)}";

    public override void Refresh()
    {
        OnPropertyChanged(nameof(CheckState));
        OnPropertyChanged(nameof(SelectedText));
    }
}

public sealed partial class GroupRow : CheckableRow
{
    private readonly DiffViewModel _owner;
    private readonly string _key;

    public GroupRow(string key, string title, bool collapsed, IReadOnlyList<DiffItem> items, DiffViewModel owner)
        : base(items, owner)
    {
        _key = key;
        _owner = owner;
        Title = title;
        Caret = collapsed ? "▸" : "▾";
    }

    public string Title { get; }
    public string Caret { get; }

    [RelayCommand]
    private void Toggle() => _owner.ToggleCollapsed(_key);
}

public sealed partial class ObjectRow : CheckableRow
{
    private readonly DiffViewModel _owner;
    private readonly string _key;

    public ObjectRow(string key, string name, DifferenceKind kind, bool collapsed, IReadOnlyList<DiffItem> items, DiffViewModel owner)
        : base(items, owner)
    {
        _key = key;
        _owner = owner;
        var dot = name.IndexOf('.');
        SchemaPrefix = dot < 0 ? "" : name[..(dot + 1)];
        ShortName = dot < 0 ? name : name[(dot + 1)..];
        CountText = $"{items.Count} 項差異";
        Kind = KindStyle.Of(kind);
        Caret = collapsed ? "▸" : "▾";
    }

    public string SchemaPrefix { get; }
    public string ShortName { get; }
    public string CountText { get; }
    public KindStyle Kind { get; }
    public string Caret { get; }

    [RelayCommand]
    private void Toggle() => _owner.ToggleCollapsed(_key);
}

public sealed partial class ItemRow : DiffRow
{
    private readonly DiffViewModel _owner;

    public ItemRow(DiffItem item, string baseCell, string targetCell, bool expanded, DiffViewModel owner)
    {
        Item = item;
        BaseCell = baseCell;
        TargetCell = targetCell;
        DetailButtonText = expanded ? "收合 ▴" : "明細 ▾";
        Kind = KindStyle.Of(item.Difference.Kind);
        _owner = owner;
    }

    public DiffItem Item { get; }
    public string Label => Item.Label;
    public string BaseCell { get; }
    public string TargetCell { get; }
    public string DetailButtonText { get; }
    public KindStyle Kind { get; }
    public bool IsEnabled => !Item.IsBlocked;
    public bool IsBlocked => Item.IsBlocked;
    public string? BlockedTag => Item.BlockedTag;
    public string? BlockedReason => Item.BlockedReason;

    public bool IsChecked
    {
        get => Item.IsSelected;
        set
        {
            _owner.Selection.Set(Item, value);
            _owner.RefreshStates();
        }
    }

    public override void Refresh() => OnPropertyChanged(nameof(IsChecked));

    [RelayCommand]
    private void ToggleDetail() => _owner.ToggleDetail(Item.Id);
}

/// <summary>並排顯示的一行；沒有該側的行時，該側沒有行號並以灰底標示。</summary>
public sealed record DiffLineViewModel(
    string BaseNumber,
    string TargetNumber,
    IReadOnlyList<TextSegment> BaseSegments,
    IReadOnlyList<TextSegment> TargetSegments,
    IBrush BaseBackground,
    IBrush TargetBackground);

public sealed class DetailRow(
    string baseText, string targetText, IReadOnlyList<DiffLineViewModel>? lines, string note, bool noteIsWarning) : DiffRow
{
    public string BaseText { get; } = baseText;
    public string TargetText { get; } = targetText;
    public IReadOnlyList<DiffLineViewModel>? Lines { get; } = lines;
    public bool HasLines => Lines is not null;
    public bool HasNoLines => Lines is null;
    public string Note { get; } = note;
    public bool NoteIsWarning { get; } = noteIsWarning;
}
