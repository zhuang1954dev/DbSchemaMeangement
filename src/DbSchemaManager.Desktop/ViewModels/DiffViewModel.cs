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
public sealed partial class DiffViewModel : ObservableObject
{
    private static readonly IBrush Transparent = Brush.Parse("#00ffffff");
    private static readonly IBrush BaseTint = Brush.Parse("#e6f2ea");
    private static readonly IBrush TargetTint = Brush.Parse("#f8e6e3");
    private static readonly IBrush Missing = Brush.Parse("#efede8");

    private static readonly IBrush Different = Brush.Parse("#f7ecce");
    private static readonly IBrush OnlyBase = Brush.Parse("#e1f0e6");
    private static readonly IBrush OnlyTarget = Brush.Parse("#f6e1de");

    // 物件類型與分類預設展開；物件預設收合
    private readonly HashSet<string> _collapsed = [];
    private readonly HashSet<string> _expanded = [];
    private readonly Dictionary<int, LineDiffResult> _lineDiffs = [];
    private readonly DiffDetails _details;
    private string? _selectedKey;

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
        Rebuild();
    }

    public DiffSelection Selection { get; }

    public string PairLabel { get; }

    public bool TargetIsEmpty { get; }

    [ObservableProperty] private ObservableCollection<DiffRow> _rows = [];

    public IReadOnlyList<KindFilterOption> KindFilters { get; }

    public IReadOnlyList<ObjectFilterOption> ObjectFilters { get; }

    [ObservableProperty] private string _search = "";

    /// <summary>開啟時，已隱藏的項目以灰色顯示在原位，可以取消隱藏。</summary>
    [ObservableProperty] private bool _showHidden;
    [ObservableProperty] private KindFilterOption _selectedKind;
    [ObservableProperty] private ObjectFilterOption _selectedObject;

    public int AddedCount => Selection.Count(DifferenceKind.Added);
    public int RemovedCount => Selection.Count(DifferenceKind.Removed);
    public int ModifiedCount => Selection.Count(DifferenceKind.Modified);
    public int BlockedCount => Selection.BlockedCount;

    public int CollectedCount => Selection.Selected.Count;

    public bool HasCollected => CollectedCount > 0;

    public string ShowHiddenLabel => $"顯示已隱藏（{Selection.HiddenCount}）";

    /// <summary>勾選、隱藏或取消隱藏之後通知，讓收集清單判斷是否需要重新暫存。</summary>
    public event Action? Changed;

    public bool HasNoRows => Rows.Count == 0;

    partial void OnSearchChanged(string value) => Rebuild();

    partial void OnSelectedKindChanged(KindFilterOption value) => Rebuild();

    partial void OnSelectedObjectChanged(ObjectFilterOption value) => Rebuild();

    partial void OnShowHiddenChanged(bool value) => Rebuild();

    public void Hide(IEnumerable<DiffItem> items)
    {
        if (Selection.Hide(items))
        {
            HiddenChanged();
        }
    }

    public void Unhide(IEnumerable<DiffItem> items)
    {
        Selection.Unhide(items);
        HiddenChanged();
    }

    /// <summary>依暫存清單還原勾選順序與隱藏狀態；回傳已不存在的項目數。</summary>
    public int Restore(IEnumerable<string> selectedKeys, IEnumerable<string> hiddenKeys)
    {
        var missing = Selection.Restore(selectedKeys, hiddenKeys);
        Rebuild();
        RefreshStates();
        OnPropertyChanged(nameof(ShowHiddenLabel));
        return missing;
    }

    private void HiddenChanged()
    {
        Rebuild();
        OnPropertyChanged(nameof(ShowHiddenLabel));
        Changed?.Invoke();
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

    private List<DiffItem> VisibleItems() =>
        Selection.Items.Where(new DiffFilter(Search, SelectedKind.Value, SelectedObject.Value, ShowHidden).Matches).ToList();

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

    partial void OnDetailChanged(DetailViewModel? value)
    {
        OnPropertyChanged(nameof(HasNoDetail));
        OnPropertyChanged(nameof(DetailWindowTitle));
    }

    public void ToggleCollapsed(string key)
    {
        if (!_collapsed.Remove(key))
        {
            _collapsed.Add(key);
        }

        Rebuild();
    }

    public void ToggleExpanded(string key)
    {
        if (!_expanded.Remove(key))
        {
            _expanded.Add(key);
        }

        Rebuild();
    }

    [RelayCommand]
    private void ExpandAll()
    {
        _collapsed.Clear();
        foreach (var item in Selection.Items)
        {
            _expanded.Add(ObjectKey(item));
        }

        Rebuild();
    }

    [RelayCommand]
    private void CollapseAll()
    {
        _expanded.Clear();
        Rebuild();
    }

    public void Select(ObjectRow row)
    {
        Detail = row.IsLeaf ? ItemDetail(row.Items[0]) : Summary(row);
        MarkSelected(row.Key);
    }

    public void Select(ItemRow row)
    {
        Detail = ItemDetail(row.Item);
        MarkSelected(row.Key);
    }

    private void MarkSelected(string key)
    {
        _selectedKey = key;
        foreach (var r in Rows)
        {
            r.IsSelected = KeyOf(r) == key;
        }
    }

    private static string? KeyOf(DiffRow row) => row switch
    {
        ObjectRow o => o.Key,
        ItemRow i => i.Key,
        _ => null,
    };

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
            var groupCollapsed = _collapsed.Contains(groupKey);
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
                    rows.Add(new ObjectRow(objectKey, name, objectKind, null, SingleHint(single), objectItems, this));
                    continue;
                }

                var expanded = _expanded.Contains(objectKey);
                rows.Add(new ObjectRow(objectKey, name, objectKind, expanded, "", objectItems, this));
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

                    var categoryKey = $"{objectKey}|{title}";
                    var categoryCollapsed = _collapsed.Contains(categoryKey);
                    rows.Add(new FolderRow(2, categoryKey, title, categoryItems.Count.ToString(), categoryCollapsed, categoryItems, this));
                    if (!categoryCollapsed)
                    {
                        rows.AddRange(categoryItems.Select(i => new ItemRow(i, this)));
                    }
                }
            }
        }

        foreach (var r in rows)
        {
            r.IsSelected = _selectedKey is not null && KeyOf(r) == _selectedKey;
        }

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

    private static string Describe(DiffItem item) => item.BlockedReason ?? item.Difference.Kind switch
    {
        DifferenceKind.Added => "新增：基準有、目標沒有，勾選後會新增到目標。",
        DifferenceKind.Removed => "刪除：目標有、基準沒有，勾選後會在目標移除。",
        _ => "修改：兩邊不同，勾選後會把目標修改成基準的樣子。",
    };

    private DetailViewModel Summary(ObjectRow row) =>
        new($"Table  {row.Name}",
            $"修改：table 底下有 {row.Items.Count} 項差異。勾選這個節點會勾選底下全部可勾選的項目。", false)
        {
            Summary = row.Items
                .Select(i => new SummaryRowViewModel(ChildTypes.Of(i.Difference), i.Difference.ChildName ?? "", KindStyle.Of(i.Difference.Kind), i.Hint))
                .ToList(),
        };

    private DetailViewModel ItemDetail(DiffItem item)
    {
        var d = item.Difference;
        var name = d.ChildKind is null or SchemaChildKind.Definition ? ObjectNames.WithoutSchema(d.ObjectName) : d.ChildName;
        var title = $"{(d.ChildKind is SchemaChildKind.Definition ? d.ObjectKind.ToString() : ChildTypes.Of(d))}  {name}";
        var description = Describe(item);
        var side = d.Kind switch
        {
            DifferenceKind.Added => OnlyBase,
            DifferenceKind.Removed => OnlyTarget,
            _ => Transparent,
        };

        switch (_details.Of(d))
        {
            case DefinitionDetail:
                return new DetailViewModel(title, description, item.IsBlocked) { Lines = Lines(item) };

            case TableOutlineDetail outline:
                var inBase = d.Kind == DifferenceKind.Added;
                return new DetailViewModel(title, description, item.IsBlocked)
                {
                    FirstHeader = "欄位",
                    Rows = outline.Columns
                        .Select(c => new DetailRowViewModel(c.Name, inBase ? c.Base : DiffDetails.Missing, inBase ? DiffDetails.Missing : c.Base, side))
                        .ToList(),
                    Others = outline.Others,
                };

            case PropertyDetail properties:
                return new DetailViewModel(title, description, item.IsBlocked)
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
