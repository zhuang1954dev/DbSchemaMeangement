using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>瀏覽頁左側清單的一列：物件類型或物件。</summary>
public abstract partial class BrowseRow : ObservableObject
{
    [ObservableProperty] private bool _isSelected;
}

public sealed partial class BrowseGroupRow(string title, int count, bool expanded, Action toggle) : BrowseRow
{
    public string Text { get; } = $"{(expanded ? "▾" : "▸")} {title} ({count})";

    [RelayCommand]
    private void Toggle() => toggle();
}

public sealed partial class BrowseObjectRow(string kind, string fullName, Table? table, Action<BrowseObjectRow> select) : BrowseRow
{
    public string Kind { get; } = kind;
    public string FullName { get; } = fullName;
    public string Name { get; } = ObjectNames.WithoutSchema(fullName);
    public Table? Table { get; } = table;

    [RelayCommand]
    private void Select() => select(this);
}

/// <summary>「瀏覽 Schema」：依物件類型分組列出專案 YAML 資料夾的物件，選取 table 時顯示欄位。</summary>
public sealed partial class BrowseViewModel : PageViewModel
{
    private readonly HashSet<string> _expanded = ["Tables"];
    private readonly ProjectSettings? _project;
    private readonly ISchemaFolderStore _folders;
    private readonly BaselineYamlService _baseline;
    private readonly IDialogService _dialogs;
    private DatabaseSchema? _schema;
    private BrowseObjectRow? _selected;

    public BrowseViewModel(
        ProjectSettings? project, ISchemaFolderStore folders, BaselineYamlService baseline, IDialogService dialogs)
    {
        _project = project;
        _folders = folders;
        _baseline = baseline;
        _dialogs = dialogs;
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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainMessage))]
    private string _message = "讀取中…";

    /// <summary>YAML 資料夾還沒有 schema：可以從資料庫建立基準版 YAML。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlainMessage))]
    private bool _isEmptySchema;
    [ObservableProperty] private ObservableCollection<BrowseRow> _rows = [];
    [ObservableProperty] private string _selectedTitle = "";
    [ObservableProperty] private IReadOnlyList<BrowseColumn>? _columns;

    public bool HasMessage => Message.Length > 0;
    public bool HasPlainMessage => HasMessage && !IsEmptySchema;
    public bool HasSelection => SelectedTitle.Length > 0;
    public bool HasColumns => Columns is not null;
    public bool IsNotTable => HasSelection && !HasColumns;

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(HasMessage));

    partial void OnSelectedTitleChanged(string value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsNotTable));
    }

    partial void OnColumnsChanged(IReadOnlyList<BrowseColumn>? value)
    {
        OnPropertyChanged(nameof(HasColumns));
        OnPropertyChanged(nameof(IsNotTable));
    }

    private async Task LoadAsync()
    {
        IsEmptySchema = false;
        try
        {
            var folder = _project!.YamlFolder;
            _schema = await Task.Run(() => _folders.Read(folder));
        }
        catch (Exception ex)
        {
            Message = $"無法讀取 YAML 資料夾：{ex.Message}";
            return;
        }

        if (_schema is null)
        {
            Message = "YAML 資料夾還沒有 schema。請以資料庫為基準、專案 YAML 為目標進行比對，把結構存進 YAML。";
            IsEmptySchema = true;
            return;
        }

        Message = "";
        Rebuild();
        if (Rows.OfType<BrowseObjectRow>().FirstOrDefault() is { } first)
        {
            Select(first);
        }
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

    private void Rebuild()
    {
        var s = _schema!;
        var groups = new (string Title, IEnumerable<(string Name, Table? Table)> Items)[]
        {
            ("Tables", s.Tables.Select(t => (t.Name, (Table?)t))),
            ("Views", s.Views.Select(v => (v.Name, (Table?)null))),
            ("Procedures", s.Procedures.Select(p => (p.Name, (Table?)null))),
            ("Functions", s.Functions.Select(f => (f.Name, (Table?)null))),
            ("Triggers", s.Triggers.Select(t => (t.Name, (Table?)null))),
            ("Types", s.Types.Select(t => (t.Name, (Table?)null))),
        };

        var rows = new List<BrowseRow>();
        foreach (var (title, items) in groups)
        {
            var list = items.OrderBy(i => i.Name, StringComparer.Ordinal).ToList();
            var expanded = _expanded.Contains(title);
            rows.Add(new BrowseGroupRow(title, list.Count, expanded, () => Toggle(title)));
            if (expanded)
            {
                rows.AddRange(list.Select(i => new BrowseObjectRow(title, i.Name, i.Table, Select)
                {
                    IsSelected = _selected is { } sel && sel.Kind == title && sel.FullName == i.Name,
                }));
            }
        }

        Rows = new ObservableCollection<BrowseRow>(rows);
    }

    private void Toggle(string title)
    {
        if (!_expanded.Remove(title))
        {
            _expanded.Add(title);
        }

        Rebuild();
    }

    private void Select(BrowseObjectRow row)
    {
        _selected = row;
        foreach (var r in Rows.OfType<BrowseObjectRow>())
        {
            r.IsSelected = r == row;
        }

        SelectedTitle = row.FullName;
        Columns = row.Table is { } table ? SchemaBrowser.Columns(table) : null;
    }
}
