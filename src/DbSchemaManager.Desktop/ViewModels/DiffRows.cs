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

    /// <summary>可以選取的列的識別；物件類型與分類不能選取，為 null。</summary>
    public virtual string? Key => null;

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

/// <summary>收集清單與執行結果中，差異項目的類型與名稱。</summary>
public static class ItemNames
{
    /// <summary>整個 table 與程式物件沒有項目，顯示「—」。</summary>
    public static bool IsWhole(SchemaDifference d) => d.ChildKind is null or SchemaChildKind.Definition;

    public static string TypeOf(SchemaDifference d) => d.ChildKind switch
    {
        null or SchemaChildKind.Definition => "—",
        SchemaChildKind.Column => "欄位",
        SchemaChildKind.Index => "Index",
        SchemaChildKind.PrimaryKey => "Primary Key",
        SchemaChildKind.ForeignKey => "Foreign Key",
        _ => "Constraint",
    };

    /// <summary>例如 <c>Email</c>；同一個欄位拆成兩項時為 <c>Id（描述）</c>、<c>Id（IDENTITY）</c>。</summary>
    public static string NameOf(SchemaDifference d) =>
        IsWhole(d) ? "—" : d.ChildName + (d.Part is { } part ? $"（{Of(part)}）" : "");

    public static string Of(ColumnPart part) => part switch
    {
        ColumnPart.Description => "描述",
        ColumnPart.Type => "型別",
        ColumnPart.Identity => "IDENTITY",
        _ => "運算式",
    };

    /// <summary>例如 <c>Table dbo.Customer / 欄位 Email</c>。</summary>
    public static string Full(SchemaDifference d) =>
        $"{d.ObjectKind} {d.ObjectName}" + (IsWhole(d) ? "" : $" / {TypeOf(d)} {NameOf(d)}");
}

/// <summary>名稱後的「需手動處理」標籤；只有一部分需手動處理時為「部分需手動處理」。</summary>
public static class ManualTags
{
    public static string? Of(IReadOnlyList<DiffItem> items) =>
        !items.Any(i => i.IsManual) ? null : items.All(i => i.IsManual) ? "需手動處理" : "部分需手動處理";

    public static string? Reason(IReadOnlyList<DiffItem> items) =>
        items.Any(i => i.IsManual) ? string.Join('、', items.Where(i => i.IsManual).Select(i => i.ManualReason)) : null;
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

    public bool IsPickable => items.Any(i => !i.IsBlocked);

    public override void Refresh() => OnPropertyChanged(nameof(CheckState));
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
    private void Toggle() => Owner.Tree.ToggleCollapsed(key);
}

/// <summary>
/// 物件列。有子項時可展開；整個新增或刪除的 table、程式物件只有一個差異項目，本身就是可勾選的項目。
/// </summary>
public sealed partial class ObjectRow : CheckableRow
{
    private readonly string _key;

    /// <param name="count">展開後的子項列數。</param>
    public ObjectRow(string key, string name, DifferenceKind kind, bool? expanded, string hint,
        int count, IReadOnlyList<DiffItem> items, DiffViewModel owner)
        : base(1, items, owner)
    {
        _key = key;
        Name = ObjectNames.WithoutSchema(name);
        Kind = KindStyle.Of(kind);
        Caret = expanded switch { true => "▾", false => "▸", null => "" };
        IsLeaf = expanded is null;
        Count = IsLeaf ? "" : count.ToString();
        Hint = hint;
        var single = items.Count == 1 && expanded is null ? items[0] : null;
        BlockedTag = single?.BlockedTag;
        BlockedReason = single?.BlockedReason;
        ManualTag = single is null ? null : ManualTags.Of(items);
        ManualReason = single?.ManualReason;
    }

    public override string Key => _key;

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
    public string? ManualTag { get; }
    public string? ManualReason { get; }
    public bool HasManualTag => ManualTag is not null;

    [RelayCommand]
    private void Toggle() => Owner.Tree.ToggleExpanded(_key);

    [RelayCommand]
    private void Select() => Owner.Select(this);
}

/// <summary>table 底下的一個子項；同一個欄位拆成兩項差異時，兩項合併成一列。</summary>
public sealed partial class ItemRow(IReadOnlyList<DiffItem> items, DiffViewModel owner) : CheckableRow(3, items, owner)
{
    private DiffItem Item => Items[0];

    public override string Key { get; } = $"I|{items[0].Id}";

    public string Name { get; } = items[0].Difference.ChildKind == SchemaChildKind.Constraint
        ? $"{items[0].Difference.ChildName}（{items[0].Difference.ConstraintType}）"
        : items[0].Difference.ChildName ?? "";

    public KindStyle Kind { get; } = KindStyle.Of(items[0].Difference.Kind);
    public string Hint { get; } = DiffViewModel.HintOf(items);
    public string? ManualTag { get; } = ManualTags.Of(items);
    public string? ManualReason { get; } = ManualTags.Reason(items);
    public bool HasManualTag => ManualTag is not null;
    public bool IsBlocked => Item.IsBlocked;
    public string? BlockedTag => Item.BlockedTag;
    public string? BlockedReason => Item.BlockedReason;

    [RelayCommand]
    private void Select() => Owner.Select(this);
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
