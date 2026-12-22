using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>物件類型（Table、View…）或子項分類（Columns、Keys…）：按一下展開或收合。</summary>
public sealed partial class BrowseFolderRow(int depth, string key, string title, string count, bool collapsed, BrowseViewModel owner)
    : DiffRow(depth)
{
    public string Title { get; } = title;
    public string Count { get; } = count;
    public string Caret { get; } = collapsed ? "▸" : "▾";
    public bool IsTop { get; } = depth == 0;

    [RelayCommand]
    private void Toggle() => owner.ToggleCollapsed(key);
}

/// <summary>物件列：table 可以展開到分類與子項；程式物件沒有子項。</summary>
public sealed partial class BrowseObjectRow(BrowseObject item, bool expanded, BrowseViewModel owner) : DiffRow(1)
{
    public BrowseObject Item { get; } = item;
    public string Key { get; } = BrowseViewModel.KeyOf(item);
    public string FullName => Item.Name;
    public string Name { get; } = ObjectNames.WithoutSchema(item.Name);
    public bool HasChildren => Item.Children.Count > 0;
    public string Caret { get; } = item.Children.Count == 0 ? "" : expanded ? "▾" : "▸";

    [RelayCommand]
    private void Toggle()
    {
        if (HasChildren)
        {
            owner.ToggleExpanded(Key);
        }
    }

    [RelayCommand]
    private void Select() => owner.Select(this);
}

/// <summary>table 底下的一個子項。</summary>
public sealed partial class BrowseItemRow(BrowseChild child, string key, BrowseViewModel owner) : DiffRow(3)
{
    public BrowseChild Child { get; } = child;
    public string Key { get; } = key;
    public string Name => Child.Name;

    [RelayCommand]
    private void Select() => owner.Select(this);
}

public sealed record BrowseLineViewModel(string Number, string Text);

/// <summary>右側明細：子項為屬性表，table 為欄位表，程式物件為附行號的定義。</summary>
public sealed class BrowseDetailViewModel(string title)
{
    public string Title { get; } = title;
    public IReadOnlyList<BrowseProperty>? Properties { get; init; }
    public IReadOnlyList<BrowseColumn>? Columns { get; init; }
    public IReadOnlyList<BrowseLineViewModel>? Lines { get; init; }

    public bool HasProperties => Properties is not null;
    public bool HasColumns => Columns is not null;
    public bool HasLines => Lines is not null;
}

/// <summary>「專案 Schema」：和比對第二步相同的樹狀與明細，列出專案 YAML 資料夾的物件。</summary>
public sealed partial class BrowseViewModel : PageViewModel, IDetailSource
{
    private static readonly (BrowseCategory Category, string Title)[] Categories =
    [
        (BrowseCategory.Columns, "Columns"),
        (BrowseCategory.Keys, "Keys"),
        (BrowseCategory.Indexes, "Indexes"),
        (BrowseCategory.Constraints, "Constraints"),
    ];

    // 進入頁面時全部收合，只看得到物件類型；物件展開時分類預設展開
    private readonly HashSet<string> _collapsed = [];
    private readonly HashSet<string> _expanded = [];
    private readonly ProjectSettings? _project;
    private readonly ISchemaFolderStore _folders;
    private readonly BaselineYamlService _baseline;
    private readonly IDialogService _dialogs;
    private IReadOnlyList<BrowseObject> _objects = [];
    private string? _selectedKey;

    public BrowseViewModel(
        ProjectSettings? project, ISchemaFolderStore folders, BaselineYamlService baseline, IDialogService dialogs)
    {
        _project = project;
        _folders = folders;
        _baseline = baseline;
        _dialogs = dialogs;
        ObjectFilters =
        [
            new("全部物件", null),
            .. Enum.GetValues<SchemaObjectKind>().Select(k => new ObjectFilterOption(k.ToString(), k)),
        ];
        _selectedObject = ObjectFilters[0];
        CollapseObjectKinds();
        if (project is null)
        {
            Message = "尚未選擇專案";
            return;
        }

        if (string.IsNullOrWhiteSpace(project.YamlFolder))
        {
            Message = "專案沒有設定 YAML 資料夾，請到「專案設定」設定";
            return;
        }

        _ = LoadAsync();
    }

    public override string Title => "專案 Schema";

    public override bool FillsHeight => true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainMessage))]
    private string _message = "讀取中…";

    /// <summary>YAML 資料夾還沒有 schema：可以從資料庫建立基準版 YAML。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainMessage))]
    private bool _isEmptySchema;

    [ObservableProperty] private ObservableCollection<DiffRow> _rows = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private ObjectFilterOption _selectedObject;
    [ObservableProperty] private BrowseDetailViewModel? _detail;

    public IReadOnlyList<ObjectFilterOption> ObjectFilters { get; }

    public bool HasMessage => Message.Length > 0;
    public bool HasPlainMessage => HasMessage && !IsEmptySchema;
    public bool HasNoRows => Rows.Count == 0;
    public bool HasNoDetail => Detail is null;

    /// <summary>明細視窗的標題。</summary>
    public string DetailWindowTitle => Detail is null ? "明細" : $"明細 — {Detail.Title}";

    object? IDetailSource.Detail => Detail;

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    partial void OnSearchChanged(string value) => Rebuild();

    partial void OnSelectedObjectChanged(ObjectFilterOption value) => Rebuild();

    partial void OnDetailChanged(BrowseDetailViewModel? value)
    {
        OnPropertyChanged(nameof(HasNoDetail));
        OnPropertyChanged(nameof(DetailWindowTitle));
    }

    private async Task LoadAsync()
    {
        IsEmptySchema = false;
        Domain.Schema.DatabaseSchema? schema;
        try
        {
            var folder = _project!.YamlFolder;
            schema = await Task.Run(() => _folders.Read(folder));
        }
        catch (Exception ex)
        {
            Message = $"無法讀取 YAML 資料夾：{ex.Message}";
            return;
        }

        if (schema is null)
        {
            Message = "YAML 資料夾還沒有 schema。請以資料庫為基準、專案 YAML 為目標進行比對，把結構存進 YAML。";
            IsEmptySchema = true;
            return;
        }

        _objects = SchemaBrowser.Objects(schema);
        Message = "";
        Rebuild();
    }

    [RelayCommand]
    private async Task CreateBaselineAsync()
    {
        if (!IsEmptySchema || _project is null)
        {
            return;
        }

        if (await _dialogs.ShowBaselineYamlAsync(new BaselineYamlDialogViewModel(_baseline, _project)))
        {
            await LoadAsync();
        }
    }

    public static string KeyOf(BrowseObject item) => $"O|{item.Kind}|{item.Name}";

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

    /// <summary>展開到物件：列出每個物件，物件底下的分類與子項不展開。</summary>
    [RelayCommand]
    private void ExpandAll()
    {
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            _collapsed.Remove(kind.ToString());
        }

        _expanded.Clear();
        Rebuild();
    }

    /// <summary>全部收合到物件類型。</summary>
    [RelayCommand]
    private void CollapseAll()
    {
        _expanded.Clear();
        CollapseObjectKinds();
        Rebuild();
    }

    private void CollapseObjectKinds()
    {
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            _collapsed.Add(kind.ToString());
        }
    }

    public void Select(BrowseObjectRow row)
    {
        var o = row.Item;
        var title = $"{o.Kind}  {o.Name}";
        Detail = o.Table is { } table
            ? new BrowseDetailViewModel(title) { Columns = SchemaBrowser.Columns(table) }
            : new BrowseDetailViewModel(title)
            {
                Lines = (o.Definition ?? "").Replace("\r\n", "\n").Split('\n')
                    .Select((l, i) => new BrowseLineViewModel((i + 1).ToString(), l))
                    .ToList(),
            };
        MarkSelected(row.Key);
    }

    public void Select(BrowseItemRow row)
    {
        Detail = new BrowseDetailViewModel($"{row.Child.Type}  {row.Child.Name}") { Properties = row.Child.Properties };
        MarkSelected(row.Key);
    }

    private void MarkSelected(string key)
    {
        _selectedKey = key;
        foreach (var r in Rows)
        {
            r.IsSelected = RowKey(r) == key;
        }
    }

    private static string? RowKey(DiffRow row) => row switch
    {
        BrowseObjectRow o => o.Key,
        BrowseItemRow i => i.Key,
        _ => null,
    };

    private void Rebuild()
    {
        var kindFilter = SelectedObject.Value;
        var visible = _objects.Where(o => (kindFilter is null || o.Kind == kindFilter) && o.Matches(Search)).ToList();
        var rows = new List<DiffRow>();
        foreach (var kind in Enum.GetValues<SchemaObjectKind>())
        {
            var items = visible.Where(o => o.Kind == kind)
                .OrderBy(o => ObjectNames.WithoutSchema(o.Name), StringComparer.Ordinal)
                .ThenBy(o => o.Name, StringComparer.Ordinal)
                .ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var groupKey = kind.ToString();
            var groupCollapsed = _collapsed.Contains(groupKey);
            rows.Add(new BrowseFolderRow(0, groupKey, groupKey, $"{items.Count} 個物件", groupCollapsed, this));
            if (groupCollapsed)
            {
                continue;
            }

            foreach (var item in items)
            {
                var objectKey = KeyOf(item);
                var expanded = _expanded.Contains(objectKey);
                rows.Add(new BrowseObjectRow(item, expanded, this));
                if (!expanded)
                {
                    continue;
                }

                foreach (var (category, title) in Categories)
                {
                    var children = item.Children.Where(c => c.Category == category).ToList();
                    if (children.Count == 0)
                    {
                        continue;
                    }

                    var categoryKey = $"{objectKey}|{title}";
                    var categoryCollapsed = _collapsed.Contains(categoryKey);
                    rows.Add(new BrowseFolderRow(2, categoryKey, title, children.Count.ToString(), categoryCollapsed, this));
                    if (!categoryCollapsed)
                    {
                        rows.AddRange(children.Select((c, i) => new BrowseItemRow(c, $"{categoryKey}|{i}", this)));
                    }
                }
            }
        }

        foreach (var r in rows)
        {
            r.IsSelected = _selectedKey is not null && RowKey(r) == _selectedKey;
        }

        // 一次換掉整份清單，避免逐筆觸發畫面更新
        Rows = new ObservableCollection<DiffRow>(rows);
        OnPropertyChanged(nameof(HasNoRows));
    }
}
