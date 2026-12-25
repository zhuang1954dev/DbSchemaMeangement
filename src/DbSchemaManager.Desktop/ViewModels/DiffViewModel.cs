using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record KindFilterOption(string Label, DifferenceKind? Value);

public sealed record ObjectFilterOption(string Label, SchemaObjectKind? Value);

/// <summary>比對第二步：差異清單、篩選與勾選。</summary>
public sealed partial class DiffViewModel : ObservableObject, IDetailSource
{
    private static readonly IBrush Transparent = Brush.Parse("#00ffffff");
    private static readonly IBrush BaseTint = Brush.Parse("#e6f2ea");
    private static readonly IBrush TargetTint = Brush.Parse("#f8e6e3");
    private static readonly IBrush Missing = Brush.Parse("#efede8");

    private static readonly IBrush Different = Brush.Parse("#f7ecce");
    private static readonly IBrush OnlyBase = Brush.Parse("#e1f0e6");
    private static readonly IBrush OnlyTarget = Brush.Parse("#f6e1de");

    private readonly Dictionary<int, LineDiffResult> _lineDiffs = [];
    private readonly DiffDetails _details;

    public DiffViewModel(CompareResult result, string baseName, string targetName)
    {
        _details = result.Details;
        Selection = new DiffSelection(result.Differences, _details.Hint);
        PairLabel = $"{baseName}  →  {targetName}";
        TargetIsEmpty = result.TargetIsEmpty;
        KindFilters =
        [
            new("全部差異", null),
            new("新增", DifferenceKind.Added),
            new("刪除", DifferenceKind.Removed),
            new("修改", DifferenceKind.Modified),
        ];
        ObjectFilters =
        [
            new("全部物件", null),
            .. Enum.GetValues<SchemaObjectKind>().Select(k => new ObjectFilterOption(k.ToString(), k)),
        ];
        _selectedKind = KindFilters[0];
        _selectedObject = ObjectFilters[0];
        Tree.Changed += Rebuild;
        Rebuild();
    }

    /// <summary>樹的展開、收合與選取。</summary>
    public TreeState Tree { get; } = new();

    public DiffSelection Selection { get; }

    public string PairLabel { get; }

    public bool TargetIsEmpty { get; }

    [ObservableProperty] private ObservableCollection<DiffRow> _rows = [];

    public IReadOnlyList<KindFilterOption> KindFilters { get; }

    public IReadOnlyList<ObjectFilterOption> ObjectFilters { get; }

    [ObservableProperty] private string _search = "";

    [ObservableProperty] private KindFilterOption _selectedKind;
    [ObservableProperty] private ObjectFilterOption _selectedObject;

    public int AddedCount => CountRows(DifferenceKind.Added);
    public int RemovedCount => CountRows(DifferenceKind.Removed);
    public int ModifiedCount => CountRows(DifferenceKind.Modified);
    public int ManualCount => Selection.ManualCount;
    public int BlockedCount => Selection.BlockedCount;

    private int CountRows(DifferenceKind kind) => ByRow(Selection.Items.Where(i => i.Difference.Kind == kind)).Count;

    public int CollectedCount => Selection.Selected.Count;

    public bool HasCollected => CollectedCount > 0;

    /// <summary>勾選或調整順序之後通知，讓收集清單判斷是否需要重新暫存。</summary>
    public event Action? Changed;

    public bool HasNoRows => Rows.Count == 0;

    partial void OnSearchChanged(string value) => Rebuild();

    partial void OnSelectedKindChanged(KindFilterOption value) => Rebuild();

    partial void OnSelectedObjectChanged(ObjectFilterOption value) => Rebuild();

    /// <summary>依暫存清單還原勾選順序；回傳已不存在的項目數。</summary>
    public int Restore(IEnumerable<string> selectedKeys)
    {
        var missing = Selection.Restore(selectedKeys);
        Rebuild();
        RefreshStates();
        return missing;
    }

    [RelayCommand]
    private void SelectVisible() => SetVisible(true);

    [RelayCommand]
    private void ClearVisible() => SetVisible(false);

    private void SetVisible(bool selected)
    {
        Selection.SetRange(VisibleItems(), selected);
        RefreshStates();
    }

    // 同一列的其中一項符合就顯示整列
    private List<DiffItem> VisibleItems()
    {
        var filter = new DiffFilter(Search, SelectedKind.Value, SelectedObject.Value);
        return ByRow(Selection.Items).Where(row => row.Any(filter.Matches)).SelectMany(row => row).ToList();
    }

    /// <summary>同一個欄位拆成多項差異時合併成一列；其他差異各自一列。</summary>
    private static List<IReadOnlyList<DiffItem>> ByRow(IEnumerable<DiffItem> items) =>
        items.GroupBy(i => DiffItem.KeyOf(i.Difference with { Part = null }))
            .Select(g => (IReadOnlyList<DiffItem>)g.ToList())
            .ToList();

    public static string HintOf(IReadOnlyList<DiffItem> row) => string.Join('；', row.Select(i => i.Hint));

    public void RefreshStates()
    {
        foreach (var row in Rows)
        {
            row.Refresh();
        }

        OnPropertyChanged(nameof(CollectedCount));
        OnPropertyChanged(nameof(HasCollected));
        Changed?.Invoke();
    }

    [ObservableProperty] private DetailViewModel? _detail;

    public bool HasNoDetail => Detail is null;

    /// <summary>明細視窗的標題。</summary>
    public string DetailWindowTitle => Detail is null ? "明細" : $"明細 — {Detail.Title}";

    object? IDetailSource.Detail => Detail;

    partial void OnDetailChanged(DetailViewModel? value)
    {
        OnPropertyChanged(nameof(HasNoDetail));
        OnPropertyChanged(nameof(DetailWindowTitle));
    }

    [RelayCommand]
    private void ExpandAll() => Tree.ExpandAll();

    [RelayCommand]
    private void CollapseAll() => Tree.CollapseAll();

    public void Select(ObjectRow row)
    {
        Detail = row.IsLeaf ? ItemDetail(row.Items) : Summary(row);
        Tree.Select(row.Key, Rows);
    }

    public void Select(ItemRow row)
    {
        Detail = ItemDetail(row.Items);
        Tree.Select(row.Key, Rows);
    }

    private static string ObjectKey(DiffItem item) => $"O|{item.Difference.ObjectKind}|{item.Difference.ObjectName}";

    private static readonly (string Title, SchemaChildKind[] Kinds)[] Categories =
    [
        ("Columns", [SchemaChildKind.Column]),
        ("Keys", [SchemaChildKind.PrimaryKey, SchemaChildKind.ForeignKey]),
        ("Indexes", [SchemaChildKind.Index]),
        ("Constraints", [SchemaChildKind.Constraint]),
    ];

    private void Rebuild()
    {
        var visible = VisibleItems();
        var rows = new List<DiffRow>();
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            var items = visible.Where(i => i.Difference.ObjectKind == kind).ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var names = items.Select(i => i.Difference.ObjectName).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            var groupKey = kind.ToString();
            var groupCollapsed = Tree.IsCollapsed(groupKey);
            rows.Add(new FolderRow(0, groupKey, kind.ToString(), $"{names.Count} 個物件", groupCollapsed, items, this));
            if (groupCollapsed)
            {
                continue;
            }

            foreach (var name in names)
            {
                var objectItems = items.Where(i => i.Difference.ObjectName == name).ToList();
                var objectKey = ObjectKey(objectItems[0]);
                var objectKind = Selection.ObjectKinds[(kind, name)];

                // 整個新增或刪除的 table、程式物件：只有一個差異項目，不展開
                if (objectItems is [{ Difference.ChildKind: null or SchemaChildKind.Definition } single])
                {
                    rows.Add(new ObjectRow(objectKey, name, objectKind, null, SingleHint(single), 1, objectItems, this));
                    continue;
                }

                var expanded = Tree.IsExpanded(objectKey);
                rows.Add(new ObjectRow(objectKey, name, objectKind, expanded, "", ByRow(objectItems).Count, objectItems, this));
                if (!expanded)
                {
                    continue;
                }

                foreach (var (title, kinds) in Categories)
                {
                    var categoryItems = objectItems.Where(i => i.Difference.ChildKind is { } c && kinds.Contains(c)).ToList();
                    if (categoryItems.Count == 0)
                    {
                        continue;
                    }

                    var categoryRows = ByRow(categoryItems);
                    var categoryKey = $"{objectKey}|{title}";
                    var categoryCollapsed = Tree.IsCollapsed(categoryKey);
                    rows.Add(new FolderRow(2, categoryKey, title, categoryRows.Count.ToString(), categoryCollapsed, categoryItems, this));
                    if (!categoryCollapsed)
                    {
                        rows.AddRange(categoryRows.Select(r => new ItemRow(r, this)));
                    }
                }
            }
        }

        Tree.MarkSelected(rows);

        // 一次換掉整份清單，避免逐筆觸發畫面更新
        Rows = new ObservableCollection<DiffRow>(rows);
        OnPropertyChanged(nameof(HasNoRows));
    }

    private string SingleHint(DiffItem item)
    {
        if (item.Difference.ChildKind is not SchemaChildKind.Definition)
        {
            return item.Hint;
        }

        var d = item.Difference;
        var lines = LinesOf(item);
        return d.Kind switch
        {
            DifferenceKind.Added => $"定義 {lines.BaseLineCount} 行",
            DifferenceKind.Removed => $"定義 {lines.TargetLineCount} 行",
            _ => $"定義：{Math.Max(lines.BaseDifferentLines, lines.TargetDifferentLines)} 行不同",
        };
    }

    private LineDiffResult LinesOf(DiffItem item)
    {
        if (!_lineDiffs.TryGetValue(item.Id, out var result))
        {
            result = LineDiff.Compute(item.Difference.BaseText, item.Difference.TargetText);
            _lineDiffs[item.Id] = result;
        }

        return result;
    }

    private static string Describe(IReadOnlyList<DiffItem> row)
    {
        const string Next = "勾選後可在第三步取得 SQL 或操作步驟。";
        if (ManualTags.Reason(row) is { } reason)
        {
            if (row[0].IsBlocked)
            {
                return $"需手動處理：{reason}。";
            }

            var automatic = row.Where(i => !i.IsManual).Select(i => ItemNames.Of(i.Difference.Part!.Value)).ToList();
            return automatic.Count == 0
                ? $"需手動處理：{reason}。工具不會執行，{Next}"
                : $"部分需手動處理：{string.Join('、', automatic)}由工具執行；{reason}，{Next}";
        }

        return row[0].BlockedReason ?? row[0].Difference.Kind switch
        {
            DifferenceKind.Added => "新增：基準有、目標沒有，勾選後會新增到目標。",
            DifferenceKind.Removed => "刪除：目標有、基準沒有，勾選後會在目標移除。",
            _ => "修改：兩邊不同，勾選後會把目標修改成基準的樣子。",
        };
    }

    private static DetailViewModel Summary(ObjectRow row)
    {
        var rows = ByRow(row.Items);
        return new($"Table  {row.Name}",
            $"修改：table 底下有 {rows.Count} 項差異。勾選這個節點會勾選底下全部可勾選的項目。", false)
        {
            Summary = rows
                .Select(r => (r[0].Difference, Hint: HintOf(r)))
                .Select(r => new SummaryRowViewModel(
                    ChildTypes.Of(r.Difference), r.Difference.ChildName ?? "", KindStyle.Of(r.Difference.Kind), r.Hint))
                .ToList(),
        };
    }

    private DetailViewModel ItemDetail(IReadOnlyList<DiffItem> row)
    {
        var item = row[0];
        var isWarning = item.IsBlocked || row.Any(i => i.IsManual);

        // 拆成兩項的欄位合併顯示全部屬性
        var d = item.Difference with { Part = row.Count > 1 ? null : item.Difference.Part };
        var name = d.ChildKind is null or SchemaChildKind.Definition ? ObjectNames.WithoutSchema(d.ObjectName) : d.ChildName;
        var title = $"{(d.ChildKind is SchemaChildKind.Definition ? d.ObjectKind.ToString() : ChildTypes.Of(d))}  {name}";
        var description = Describe(row);
        var side = d.Kind switch
        {
            DifferenceKind.Added => OnlyBase,
            DifferenceKind.Removed => OnlyTarget,
            _ => Transparent,
        };

        switch (_details.Of(d))
        {
            case DefinitionDetail:
                return new DetailViewModel(title, description, isWarning) { Lines = Lines(item) };

            case TableOutlineDetail outline:
                var inBase = d.Kind == DifferenceKind.Added;
                return new DetailViewModel(title, description, isWarning)
                {
                    FirstHeader = "欄位",
                    Rows = outline.Columns
                        .Select(c => new DetailRowViewModel(c.Name, inBase ? c.Base : DiffDetails.Missing, inBase ? DiffDetails.Missing : c.Base, side))
                        .ToList(),
                    Others = outline.Others,
                };

            case PropertyDetail properties:
                return new DetailViewModel(title, description, isWarning)
                {
                    Rows = properties.Rows
                        .Select(r => new DetailRowViewModel(r.Name, r.Base, r.Target, r.IsDifferent ? Different : side))
                        .ToList(),
                };

            default:
                throw new InvalidOperationException();
        }
    }

    private List<DiffLineViewModel> Lines(DiffItem item) =>
        LinesOf(item).Lines.Select(l => new DiffLineViewModel(
            l.BaseNumber?.ToString() ?? "",
            l.TargetNumber?.ToString() ?? "",
            l.BaseSegments,
            l.TargetSegments,
            l.Change switch
            {
                LineChange.Same => Transparent,
                LineChange.TargetOnly => Missing,
                _ => BaseTint,
            },
            l.Change switch
            {
                LineChange.Same => Transparent,
                LineChange.BaseOnly => Missing,
                _ => TargetTint,
            })).ToList();
}
