using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Desktop.Services;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>「套用到 YAML」的資料夾選項；<see cref="Path"/> 為 null 表示「指定其他資料夾...」。</summary>
public sealed record YamlFolderOption(string Label, string? Path);

/// <summary>異動檔案表格的一列；<see cref="Tone"/> 為 ok（Added）、ng（Deleted）或 warn（Modified）。</summary>
public sealed record FileChangeRow(string Path, string Status, string Tone)
{
    public bool IsOk => Tone == "ok";
    public bool IsNg => Tone == "ng";
    public bool IsWarn => Tone == "warn";

    public static FileChangeRow From(FileChange change) => change.Kind switch
    {
        FileChangeKind.Added => new(change.Path, "Added", "ok"),
        FileChangeKind.Deleted => new(change.Path, "Deleted", "ng"),
        _ => new(change.Path, "Modified", "warn"),
    };
}

/// <summary>「套用到 YAML」與「Commit」視窗：選擇資料夾（Commit 固定為專案 YAML）、列出異動的檔案。</summary>
public sealed partial class YamlApplyDialogViewModel : ObservableObject
{
    private readonly Func<string, ApplyPlan> _plan;
    private readonly IDialogService _dialogs;

    public YamlApplyDialogViewModel(
        bool isCommit, int count, IReadOnlyList<YamlFolderOption> folders, YamlFolderOption preselect,
        string defaultMessage, Func<string, ApplyPlan> plan, IDialogService dialogs)
    {
        IsCommit = isCommit;
        _plan = plan;
        _dialogs = dialogs;
        Folders = folders;
        _selectedFolder = preselect;
        _message = defaultMessage;
        Description = isCommit
            ? $"把清單中 {count} 個物件套用到專案 YAML，並 commit 以下檔案："
            : $"把清單中 {count} 個物件的基準定義寫入 YAML 資料夾，異動以下檔案：";
        Update();
    }

    public bool IsCommit { get; }

    public string Title => IsCommit ? "Commit" : "套用到 YAML";

    public string FolderLabel => IsCommit ? "Repository" : "YAML 資料夾";

    public string GoLabel => IsCommit ? "套用並 Commit" : "套用";

    public string Description { get; }

    public IReadOnlyList<YamlFolderOption> Folders { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOtherFolder))]
    private YamlFolderOption _selectedFolder;

    [ObservableProperty] private string _otherPath = "";

    [ObservableProperty] private string _message;

    public bool IsOtherFolder => SelectedFolder.Path is null;

    public string Folder => (SelectedFolder.Path ?? OtherPath).Trim();

    public ApplyPlan? Plan { get; private set; }

    public IReadOnlyList<FileChangeRow> Files { get; private set; } = [];

    public string Error { get; private set; } = "";

    public bool HasError => Error.Length > 0;

    /// <summary>不能套用的錯誤（紅色）；沒有異動的說明不是錯誤。</summary>
    public bool IsPlanError => Plan?.Error is not null;

    /// <summary>套用需要有異動的檔案；Commit 在沒有異動的檔案時，仍可 commit 資料夾內先前套用、尚未 commit 的檔案。</summary>
    public bool CanGo => Plan is { Error: null } plan && (IsCommit ? Message.Trim().Length > 0 : plan.Files.Count > 0);

    partial void OnSelectedFolderChanged(YamlFolderOption value) => Update();

    partial void OnOtherPathChanged(string value) => Update();

    partial void OnMessageChanged(string value) => OnPropertyChanged(nameof(CanGo));

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await _dialogs.PickFolderAsync(OtherPath) is { } path)
        {
            OtherPath = path;
        }
    }

    private void Update()
    {
        Plan = Folder.Length > 0 ? _plan(Folder) : null;
        Files = Plan?.Files.Select(FileChangeRow.From).ToList() ?? [];
        Error = Plan switch
        {
            { Error: { } error } => error,
            { Files.Count: 0 } when IsCommit => "清單中的物件與專案 YAML 的內容相同，不會寫入檔案；資料夾內尚未 commit 的異動仍會 commit",
            { Files.Count: 0 } => "清單中的物件與 YAML 資料夾的內容相同，沒有要異動的檔案",
            _ => "",
        };
        OnPropertyChanged(nameof(Plan));
        OnPropertyChanged(nameof(Files));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsPlanError));
        OnPropertyChanged(nameof(CanGo));
    }
}
