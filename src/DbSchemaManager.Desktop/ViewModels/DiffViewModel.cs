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

    private readonly HashSet<string> _collapsed = [];
    private readonly HashSet<int> _expanded = [];
    private readonly Dictionary<int, LineDiffResult> _lineDiffs = [];

    public DiffViewModel(CompareResult result, string baseName, string targetName)
    {
        Selection = new DiffSelection(result.Differences);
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

    public ObservableCollection<DiffRow> Rows { get; } = [];

    public IReadOnlyList<KindFilterOption> KindFilters { get; }

    public IReadOnlyList<ObjectFilterOption> ObjectFilters { get; }

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private KindFilterOption _selectedKind;
    [ObservableProperty] private ObjectFilterOption _selectedObject;

    public int AddedCount => Selection.Count(DifferenceKind.Added);
    public int RemovedCount => Selection.Count(DifferenceKind.Removed);
    public int ModifiedCount => Selection.Count(DifferenceKind.Modified);
    public int BlockedCount => Selection.BlockedCount;

    public int CollectedCount => Selection.Selected.Count;

    public bool HasNoRows => Rows.Count == 0;

    partial void OnSearchChanged(string value) => Rebuild();

    partial void OnSelectedKindChanged(KindFilterOption value) => Rebuild();

    partial void OnSelectedObjectChanged(ObjectFilterOption value) => Rebuild();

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
        Selection.Items.Where(new DiffFilter(Search, SelectedKind.Value, SelectedObject.Value).Matches).ToList();

    public void RefreshStates()
    {
        foreach (var row in Rows)
        {
            row.Refresh();
        }

        OnPropertyChanged(nameof(CollectedCount));
    }

    public void ToggleCollapsed(string key)
    {
        if (!_collapsed.Remove(key))
        {
            _collapsed.Add(key);
        }

        Rebuild();
    }

    public void ToggleDetail(int id)
    {
        if (!_expanded.Remove(id))
        {
            _expanded.Add(id);
        }

        Rebuild();
    }

    private void Rebuild()
    {
        var visible = VisibleItems();
        Rows.Clear();
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            var items = visible.Where(i => i.Difference.ObjectKind == kind).ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var names = items.Select(i => i.Difference.ObjectName).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList();
            var groupKey = kind.ToString();
            Rows.Add(new GroupRow(groupKey, $"{kind}（{names.Count} 個物件）", _collapsed.Contains(groupKey), items, this));
            if (_collapsed.Contains(groupKey))
            {
                continue;
            }

            foreach (var name in names)
            {
                var objectItems = items.Where(i => i.Difference.ObjectName == name).ToList();
                if (objectItems is [{ Difference.ChildKind: null } whole])
                {
                    var (wholeBase, wholeTarget) = Cells(whole);
                    AddItem(new WholeObjectRow(whole, wholeBase, wholeTarget, _expanded.Contains(whole.Id), this));
                    continue;
                }

                var objectKey = $"{kind}|{name}";
                Rows.Add(new ObjectRow(
                    objectKey, name, Selection.ObjectKinds[(kind, name)], _collapsed.Contains(objectKey), objectItems, this));
                if (_collapsed.Contains(objectKey))
                {
                    continue;
                }

                foreach (var item in objectItems)
                {
                    var (baseCell, targetCell) = Cells(item);
                    AddItem(new ItemRow(item, baseCell, targetCell, _expanded.Contains(item.Id), this));
                }
            }
        }

        OnPropertyChanged(nameof(HasNoRows));
    }

    private void AddItem(ItemRow row)
    {
        Rows.Add(row);
        if (_expanded.Contains(row.Item.Id))
        {
            Rows.Add(Detail(row.Item));
        }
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

    private (string BaseCell, string TargetCell) Cells(DiffItem item)
    {
        var d = item.Difference;
        if (d.ChildKind == SchemaChildKind.Definition)
        {
            var lines = LinesOf(item);
            return (
                d.BaseText is null ? "—" : $"{lines.BaseLineCount} 行，{lines.BaseDifferentLines} 行不同",
                d.TargetText is null ? "—" : $"{lines.TargetLineCount} 行，{lines.TargetDifferentLines} 行不同");
        }

        return (d.BaseText ?? "—", d.TargetText ?? "—");
    }

    private DetailRow Detail(DiffItem item)
    {
        var d = item.Difference;
        var note = item.BlockedReason ?? d.Kind switch
        {
            DifferenceKind.Added => "基準有、目標沒有：勾選後會新增到目標。",
            DifferenceKind.Removed => "目標有、基準沒有：勾選後會在目標移除。",
            _ => "兩邊內容不同：勾選後會把目標修改成基準的樣子。",
        };

        IReadOnlyList<DiffLineViewModel>? lines = null;
        if (d.ChildKind == SchemaChildKind.Definition)
        {
            lines = LinesOf(item).Lines.Select(l => new DiffLineViewModel(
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

        return new DetailRow(d.BaseText ?? "—", d.TargetText ?? "—", lines, note, item.IsBlocked);
    }
}
