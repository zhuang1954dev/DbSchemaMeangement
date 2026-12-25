using CommunityToolkit.Mvvm.ComponentModel;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>「產生 SQL 檔案」視窗：資料庫類型、輸出方式與存檔位置。</summary>
public sealed partial class SqlFileDialogViewModel : ObservableObject
{
    private readonly Func<DatabaseKind, CollectionSql> _generate;
    private readonly string _folder;
    private readonly string _baseName;

    public SqlFileDialogViewModel(
        IReadOnlyList<DatabaseKind> kinds, DatabaseKind preselect, string folder, DateTime today,
        Func<DatabaseKind, CollectionSql> generate)
    {
        _generate = generate;
        _folder = folder;
        _baseName = $"update_{today:yyyyMMdd}";
        Kinds = kinds.Select(k => DatabaseKindOption.All.First(o => o.Kind == k)).ToList();
        _selectedKind = Kinds.FirstOrDefault(o => o.Kind == preselect) ?? Kinds[0];
        _path = DefaultPath(true);
        _manualFolder = System.IO.Path.Combine(folder, _baseName + "_manual") + System.IO.Path.DirectorySeparatorChar;
        Update();
    }

    public IReadOnlyList<DatabaseKindOption> Kinds { get; }

    [ObservableProperty] private DatabaseKindOption _selectedKind;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEach), nameof(PathLabel))]
    private bool _isSingle = true;

    public bool IsEach
    {
        get => !IsSingle;
        set => IsSingle = !value;
    }

    [ObservableProperty] private string _path;

    public string PathLabel => IsSingle ? "存檔位置" : "存放資料夾";

    /// <summary>需手動處理的項目的存放資料夾；一律一個項目一個檔案。</summary>
    [ObservableProperty] private string _manualFolder;

    public IReadOnlyList<SqlFile> ManualFiles => Sql.ManualFiles;

    public bool HasManual => ManualFiles.Count > 0;

    public string ManualNotice => $"需手動處理的 {ManualFiles.Count} 個項目會各自存成檔案，不會合併，請自行執行。";

    public string ManualFilesLabel => $"將產生 {ManualFiles.Count} 個檔案";

    public string ManualFileNames => string.Join('\n', ManualFiles.Select(f => f.Name));

    public CollectionSql Sql { get; private set; } = null!;

    public string Description => $"依清單順序產生 {Sql.Items.Count} 段 SQL。";

    public string FilesLabel => IsSingle ? $"將產生 {Files.Count} 個檔案" : $"將產生 {Files.Count} 個檔案（檔名前綴為清單順序）";

    public IReadOnlyList<SqlFile> Files { get; private set; } = [];

    public string FileNames => string.Join('\n', Files.Select(f => f.Name));

    /// <summary>寫出檔案的資料夾：集中在同一個檔案時為存檔位置的資料夾。</summary>
    public string OutputFolder => IsSingle ? System.IO.Path.GetDirectoryName(Path.Trim()) ?? "" : Path.Trim();

    public bool CanGenerate =>
        (Files.Count == 0 || Path.Trim().Length > 0 && (!IsSingle || System.IO.Path.GetFileName(Path.Trim()).Length > 0))
        && (!HasManual || ManualFolder.Trim().Length > 0);

    partial void OnSelectedKindChanged(DatabaseKindOption value) => Update();

    partial void OnIsSingleChanged(bool value)
    {
        Path = DefaultPath(value);
        Update();
    }

    partial void OnPathChanged(string value) => Update();

    partial void OnManualFolderChanged(string value) => OnPropertyChanged(nameof(CanGenerate));

    private string DefaultPath(bool single) => single
        ? System.IO.Path.Combine(_folder, _baseName + ".sql")
        : System.IO.Path.Combine(_folder, _baseName) + System.IO.Path.DirectorySeparatorChar;

    private void Update()
    {
        Sql = _generate(SelectedKind.Kind);
        var fileName = System.IO.Path.GetFileName(Path?.Trim() ?? "");
        Files = Sql.Files(IsSingle, fileName.Length > 0 ? fileName : _baseName + ".sql");
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(FilesLabel));
        OnPropertyChanged(nameof(Files));
        OnPropertyChanged(nameof(FileNames));
        OnPropertyChanged(nameof(ManualFiles));
        OnPropertyChanged(nameof(HasManual));
        OnPropertyChanged(nameof(ManualNotice));
        OnPropertyChanged(nameof(ManualFilesLabel));
        OnPropertyChanged(nameof(ManualFileNames));
        OnPropertyChanged(nameof(CanGenerate));
    }
}
