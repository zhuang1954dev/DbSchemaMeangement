using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Sql;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>「一個檔案一個」時左側的一個檔案；有警告時檔名前標示 ⚠（有紅色原因時為紅色）。</summary>
public sealed record SqlPreviewFile(string Name, string Content, IReadOnlyList<CollectionWarningGroup> Warnings)
{
    public bool HasWarning => Warnings.Count > 0;
    public bool IsSevere => Warnings.Any(w => w.IsSevere);
}

/// <summary>「SQL 預覽」視窗：全部一起顯示，或依清單順序一個檔案一個。</summary>
public sealed partial class SqlPreviewDialogViewModel : ObservableObject
{
    private readonly CollectionSql _sql;
    private readonly Func<string, Task> _copy;

    public SqlPreviewDialogViewModel(CollectionSql sql, string targetName, Func<string, Task> copy)
    {
        _sql = sql;
        _copy = copy;
        Description = $"依清單順序產生 {sql.Items.Count} 段 SQL（{targetName}）"
            + (sql.ManualItems.Count > 0 ? $"，其中 {sql.ManualItems.Count} 段需手動處理。" : "。");
        Files = Create(sql.Files(false, ""), sql.AutoItems);
        ManualFiles = Create(sql.ManualFiles, sql.ManualItems);
        _selectedAuto = Files.FirstOrDefault();
        _selectedManual = _selectedAuto is null ? ManualFiles.FirstOrDefault() : null;
    }

    public string Description { get; }

    /// <summary>由工具執行的檔案。</summary>
    public IReadOnlyList<SqlPreviewFile> Files { get; }

    /// <summary>需手動處理的檔案，在檔名清單中另列一區。</summary>
    public IReadOnlyList<SqlPreviewFile> ManualFiles { get; }

    public bool HasFiles => Files.Count > 0;

    public bool HasManual => ManualFiles.Count > 0;

    public string ManualNotice => $"需手動處理的 {ManualFiles.Count} 個項目不列在這裡，請選「一個檔案一個」查看。";

    public bool ShowManualNotice => IsAll && HasManual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEach), nameof(Text), nameof(Warnings), nameof(HasWarnings), nameof(ShowManualNotice))]
    private bool _isAll = true;

    public bool IsEach
    {
        get => !IsAll;
        set => IsAll = !value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Warnings), nameof(HasWarnings))]
    private SqlPreviewFile? _selectedAuto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Warnings), nameof(HasWarnings))]
    private SqlPreviewFile? _selectedManual;

    /// <summary>兩區只會有一個選取的檔案。</summary>
    public SqlPreviewFile? SelectedFile => SelectedAuto ?? SelectedManual;

    partial void OnSelectedAutoChanged(SqlPreviewFile? value)
    {
        if (value is not null)
        {
            SelectedManual = null;
        }
    }

    partial void OnSelectedManualChanged(SqlPreviewFile? value)
    {
        if (value is not null)
        {
            SelectedAuto = null;
        }
    }

    /// <summary>全部一起顯示時為整份 SQL；一個檔案一個時為選取檔案的內容。</summary>
    public string Text => IsAll ? HasFiles ? _sql.Preview : "（沒有由工具執行的項目）" : SelectedFile?.Content ?? "";

    /// <summary>全部一起顯示時列出全部警告；一個檔案一個時只列選取檔案的警告。</summary>
    public IReadOnlyList<CollectionWarningGroup> Warnings =>
        IsAll ? CollectionSqlService.Warnings(_sql.AutoItems) : SelectedFile?.Warnings ?? [];

    public bool HasWarnings => Warnings.Count > 0;

    private static List<SqlPreviewFile> Create(IReadOnlyList<SqlFile> files, IReadOnlyList<ItemSql> items) =>
        files.Select((f, i) => new SqlPreviewFile(f.Name, f.Content, CollectionSqlService.Warnings([items[i]]))).ToList();

    [RelayCommand]
    private Task CopyAsync() => _copy(Text);
}
