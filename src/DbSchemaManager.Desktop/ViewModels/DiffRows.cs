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
        ShortName = ObjectNames.WithoutSchema(name);
        CountText = $"{items.Count} 項差異";
        Kind = KindStyle.Of(kind);
        Caret = collapsed ? "▸" : "▾";
    }

    public string ShortName { get; }
    public string CountText { get; }
    public KindStyle Kind { get; }
    public string Caret { get; }

    [RelayCommand]
    private void Toggle() => _owner.ToggleCollapsed(_key);
}

/// <summary>畫面上的物件名稱不顯示 schema，例如 <c>dbo.PARAMETER_DAT</c> 顯示為 <c>PARAMETER_DAT</c>。</summary>
public static class ObjectNames
{
    public static string WithoutSchema(string name)
    {
        var dot = name.IndexOf('.');
        return dot < 0 ? name : name[(dot + 1)..];
    }
}

/// <summary>子項類型的文字與「類型」欄的底色。</summary>
public sealed record ChildTypeStyle(string Text, IBrush Background)
{
    public static ChildTypeStyle Of(SchemaDifference d) => d.ChildKind switch
    {
        null => new("", Brush.Parse("#00ffffff")),
        SchemaChildKind.Definition => new("定義", Brush.Parse("#ebebeb")),
        SchemaChildKind.Column => new("Column", Brush.Parse("#e6eef9")),
        SchemaChildKind.Index => new("Index", Brush.Parse("#efe7f7")),
        SchemaChildKind.PrimaryKey => new("Primary Key", Brush.Parse("#fbe9dc")),
        SchemaChildKind.ForeignKey => new("Foreign Key", Brush.Parse("#e1f2f1")),
        _ => new($"Constraint ({d.ConstraintType})", Brush.Parse("#f0eee4")),
    };
}

public partial class ItemRow : DiffRow
{
    private readonly DiffViewModel _owner;

    public ItemRow(DiffItem item, string baseCell, string targetCell, bool expanded, DiffViewModel owner)
    {
        Item = item;
        BaseCell = baseCell;
        TargetCell = targetCell;
        DetailButtonText = expanded ? "收合 ▴" : "明細 ▾";
        Kind = KindStyle.Of(item.Difference.Kind);
        ChildType = ChildTypeStyle.Of(item.Difference);
        _owner = owner;
    }

    public DiffItem Item { get; }
    public ChildTypeStyle ChildType { get; }
    public string ChildName => Item.Difference.ChildName ?? "";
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

/// <summary>table 整個新增或刪除：物件本身就是唯一的差異項目，只顯示一列、不展開子項。</summary>
public sealed class WholeObjectRow(DiffItem item, string baseCell, string targetCell, bool expanded, DiffViewModel owner)
    : ItemRow(item, baseCell, targetCell, expanded, owner)
{
    public string ShortName { get; } = ObjectNames.WithoutSchema(item.Difference.ObjectName);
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
