using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>樹狀差異清單的一列；<see cref="Indent"/> 依層級縮排。</summary>
public abstract partial class DiffRow(int depth) : ObservableObject
{
    public Thickness Indent { get; } = new(6 + depth * 18, 0, 0, 0);

    [ObservableProperty] private bool _isSelected;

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

/// <summary>畫面上的物件名稱不顯示 schema，例如 <c>dbo.PARAMETER_DAT</c> 顯示為 <c>PARAMETER_DAT</c>。</summary>
public static class ObjectNames
{
    public static string WithoutSchema(string name)
    {
        var dot = name.IndexOf('.');
        return dot < 0 ? name : name[(dot + 1)..];
    }
}

/// <summary>子項類型的顯示文字。</summary>
public static class ChildTypes
{
    public static string Of(SchemaDifference d) => d.ChildKind switch
    {
        null => "Table",
        SchemaChildKind.Definition => "定義",
        SchemaChildKind.Column => "Column",
        SchemaChildKind.Index => "Index",
        SchemaChildKind.PrimaryKey => "Primary Key",
        SchemaChildKind.ForeignKey => "Foreign Key",
        _ => $"Constraint ({d.ConstraintType})",
    };
}

/// <summary>有核取方塊、可整組勾選與隱藏的列。</summary>
public abstract partial class CheckableRow(int depth, IReadOnlyList<DiffItem> items, DiffViewModel owner) : DiffRow(depth)
{
    public IReadOnlyList<DiffItem> Items => items;

    protected DiffViewModel Owner => owner;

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

    public bool IsThreeState => items.Count > 1;

    public bool IsPickable => items.Any(i => !i.IsBlocked && !i.IsHidden);

    /// <summary>底下沒有已勾選的項目時可以隱藏。</summary>
    public bool CanHide => DiffSelection.CanHide(items);

    /// <summary>底下全部都已隱藏：以灰色顯示。</summary>
    public bool IsHidden => items.All(i => i.IsHidden);

    /// <summary>底下有已隱藏的項目（只在「顯示已隱藏」開啟時會出現）：可以取消隱藏。</summary>
    public bool HasHidden => items.Any(i => i.IsHidden);

    public override void Refresh()
    {
        OnPropertyChanged(nameof(CheckState));
        OnPropertyChanged(nameof(CanHide));
    }

    [RelayCommand]
    private void Hide() => owner.Hide(items);

    [RelayCommand]
    private void Unhide() => owner.Unhide(items);
}

/// <summary>物件類型（Table、View…）或子項分類（Columns、Keys…）：按一下展開或收合。</summary>
public sealed partial class FolderRow(int depth, string key, string title, string count, bool collapsed,
    IReadOnlyList<DiffItem> items, DiffViewModel owner) : CheckableRow(depth, items, owner)
{
    public string Title { get; } = title;
    public string Count { get; } = count;
    public string Caret { get; } = collapsed ? "▸" : "▾";
    public bool IsTop { get; } = depth == 0;

    [RelayCommand]
    private void Toggle() => Owner.ToggleCollapsed(key);
}

/// <summary>
/// 物件列。有子項時可展開；整個新增或刪除的 table、程式物件只有一個差異項目，本身就是可勾選的項目。
/// </summary>
public sealed partial class ObjectRow : CheckableRow
{
    private readonly string _key;

    public ObjectRow(string key, string name, DifferenceKind kind, bool? expanded, string hint,
        IReadOnlyList<DiffItem> items, DiffViewModel owner)
        : base(1, items, owner)
    {
        _key = key;
        Name = ObjectNames.WithoutSchema(name);
        Kind = KindStyle.Of(kind);
        Caret = expanded switch { true => "▾", false => "▸", null => "" };
        IsLeaf = expanded is null;
        Count = IsLeaf ? "" : items.Count.ToString();
        Hint = hint;
        var single = items.Count == 1 && expanded is null ? items[0] : null;
        BlockedTag = single?.BlockedTag;
        BlockedReason = single?.BlockedReason;
    }

    public string Key => _key;

    /// <summary>沒有子項，本身就是唯一的差異項目。</summary>
    public bool IsLeaf { get; }
    public string Name { get; }
    public KindStyle Kind { get; }
    public string Caret { get; }
    public string Count { get; }
    public string Hint { get; }
    public string? BlockedTag { get; }
    public string? BlockedReason { get; }
    public bool IsBlocked => BlockedTag is not null;

    [RelayCommand]
    private void Toggle() => Owner.ToggleExpanded(_key);

    [RelayCommand]
    private void Select() => Owner.Select(this);
}

/// <summary>table 底下的一個子項差異。</summary>
public sealed partial class ItemRow(DiffItem item, DiffViewModel owner) : DiffRow(3)
{
    public DiffItem Item { get; } = item;

    public string Key { get; } = $"I|{item.Id}";

    public string Name { get; } = item.Difference.ChildKind == SchemaChildKind.Constraint
        ? $"{item.Difference.ChildName}（{item.Difference.ConstraintType}）"
        : item.Difference.ChildName ?? "";

    public KindStyle Kind { get; } = KindStyle.Of(item.Difference.Kind);
    public string Hint => Item.Hint;
    public bool IsEnabled => !Item.IsBlocked && !Item.IsHidden;
    public bool CanHide => DiffSelection.CanHide([Item]);
    public bool IsHidden => Item.IsHidden;
    public bool IsBlocked => Item.IsBlocked;
    public string? BlockedTag => Item.BlockedTag;
    public string? BlockedReason => Item.BlockedReason;

    public bool IsChecked
    {
        get => Item.IsSelected;
        set
        {
            owner.Selection.Set(Item, value);
            owner.RefreshStates();
        }
    }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(CanHide));
    }

    [RelayCommand]
    private void Select() => owner.Select(this);

    [RelayCommand]
    private void Hide() => owner.Hide([Item]);

    [RelayCommand]
    private void Unhide() => owner.Unhide([Item]);
}

/// <summary>並排顯示的一行；沒有該側的行時，該側沒有行號並以灰底標示。</summary>
public sealed record DiffLineViewModel(
    string BaseNumber,
    string TargetNumber,
    IReadOnlyList<TextSegment> BaseSegments,
    IReadOnlyList<TextSegment> TargetSegments,
    IBrush BaseBackground,
    IBrush TargetBackground);

/// <summary>明細表的一列；<paramref name="Background"/> 標出不同的屬性或只存在一邊的內容。</summary>
public sealed record DetailRowViewModel(string Name, string Base, string Target, IBrush Background);

/// <summary>摘要表的一列：選取「修改」的 table 時，列出底下每一項差異。</summary>
public sealed record SummaryRowViewModel(string Type, string Name, KindStyle Kind, string Hint);

/// <summary>右側明細：依選取的節點只會有其中一種內容。</summary>
public sealed class DetailViewModel(string title, string description, bool descriptionIsWarning)
{
    public string Title { get; } = title;
    public string Description { get; } = description;
    public bool DescriptionIsWarning { get; } = descriptionIsWarning;

    public string BaseHeader { get; init; } = "基準";
    public string TargetHeader { get; init; } = "目標";
    public string FirstHeader { get; init; } = "屬性";

    public IReadOnlyList<DetailRowViewModel>? Rows { get; init; }
    public IReadOnlyList<string>? Others { get; init; }
    public IReadOnlyList<SummaryRowViewModel>? Summary { get; init; }
    public IReadOnlyList<DiffLineViewModel>? Lines { get; init; }

    public bool HasRows => Rows is not null;
    public bool HasOthers => Others is { Count: > 0 };
    public bool HasSummary => Summary is not null;
    public bool HasLines => Lines is not null;
}
