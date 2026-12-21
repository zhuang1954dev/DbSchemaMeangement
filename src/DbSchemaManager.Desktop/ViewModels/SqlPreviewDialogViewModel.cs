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
        Description = $"依清單順序產生 {sql.Items.Count} 段 SQL（{targetName}）。";
        var files = sql.Files(false, "");
        Files = files.Select((f, i) => new SqlPreviewFile(f.Name, f.Content, CollectionSqlService.Warnings([sql.Items[i]]))).ToList();
        _selectedFile = Files.FirstOrDefault();
    }

    public string Description { get; }

    public IReadOnlyList<SqlPreviewFile> Files { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEach), nameof(Text), nameof(Warnings), nameof(HasWarnings))]
    private bool _isAll = true;

    public bool IsEach
    {
        get => !IsAll;
        set => IsAll = !value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(Warnings), nameof(HasWarnings))]
    private SqlPreviewFile? _selectedFile;

    /// <summary>全部一起顯示時為整份 SQL；一個檔案一個時為選取檔案的內容。</summary>
    public string Text => IsAll ? _sql.Preview : SelectedFile?.Content ?? "";

    /// <summary>全部一起顯示時列出全部警告；一個檔案一個時只列選取檔案的警告。</summary>
    public IReadOnlyList<CollectionWarningGroup> Warnings =>
        IsAll ? CollectionSqlService.Warnings(_sql.Items) : SelectedFile?.Warnings ?? [];

    public bool HasWarnings => Warnings.Count > 0;

    [RelayCommand]
    private Task CopyAsync() => _copy(Text);
}
