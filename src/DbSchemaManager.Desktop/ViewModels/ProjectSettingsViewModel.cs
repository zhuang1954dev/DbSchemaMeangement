using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Application.Browse;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Schemas;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed partial class ProjectSettingsViewModel : PageViewModel
{
    private readonly ProjectService _projects;
    private readonly IDialogService _dialogs;
    private readonly Guid _projectId;
    private readonly Action _projectsChanged;
    private readonly Action _projectDeleted;
    private readonly ISchemaFolderStore _folders;
    private readonly BaselineYamlService _baseline;
    private readonly IGitService _git;

    public ProjectSettingsViewModel(
        ProjectService projects, IDialogService dialogs, Guid projectId, Action projectsChanged, Action projectDeleted,
        ISchemaFolderStore folders, BaselineYamlService baseline, IGitService git)
    {
        _projects = projects;
        _folders = folders;
        _baseline = baseline;
        _git = git;
        _dialogs = dialogs;
        _projectId = projectId;
        _projectsChanged = projectsChanged;
        _projectDeleted = projectDeleted;
        var project = projects.Projects.First(p => p.Id == projectId);
        _name = project.Name;
        _yamlFolder = project.YamlFolder;
        _ = RefreshFolderAsync();
    }

    public override string Title => "專案設定";

    [ObservableProperty] private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanOpenFolder))]
    private string _yamlFolder;

    [ObservableProperty] private string _status = "";

    public bool CanOpenFolder => !string.IsNullOrWhiteSpace(YamlFolder);

    /// <summary>YAML 資料夾還沒有 schema：顯示「基準版 YAML」區塊，「git init 並 commit」停用。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanInit), nameof(InitHint))]
    private bool _isEmptySchema;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInit))]
    private bool _isInRepository = true;

    [ObservableProperty] private string _repository = "";

    /// <summary>不在 git repo 內時才顯示「git init 並 commit」。</summary>
    public bool ShowInit => !IsInRepository;

    public bool CanInit => !IsEmptySchema;

    public string InitHint => IsEmptySchema ? "YAML 資料夾還沒有 schema，請先建立基準版 YAML" : "";

    private string SavedFolder => _projects.Projects.First(p => p.Id == _projectId).YamlFolder;

    /// <summary>依已儲存的 YAML 資料夾讀取 schema 是否存在與 git repo 位置。</summary>
    private async Task RefreshFolderAsync()
    {
        var folder = SavedFolder;
        var (empty, root) = await Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return (false, (string?)null);
            }

            bool noSchema;
            try
            {
                noSchema = _folders.Read(folder) is null;
            }
            catch (Exception)
            {
                // 讀取失敗（例如 YAML 格式錯誤）時資料夾不是空的，不提供建立基準版 YAML
                noSchema = false;
            }

            return (noSchema, _git.RepositoryRoot(folder));
        });
        IsEmptySchema = empty;
        IsInRepository = root is not null;
        Repository = GitRepositoryText.Of(root, folder);
    }

    [RelayCommand]
    private async Task CreateBaselineAsync()
    {
        if (!IsEmptySchema)
        {
            return;
        }

        var project = _projects.Projects.First(p => p.Id == _projectId);
        if (await _dialogs.ShowBaselineYamlAsync(new BaselineYamlDialogViewModel(_baseline, project, _dialogs)))
        {
            await RefreshFolderAsync();
        }
    }

    [RelayCommand]
    private async Task InitGitAsync()
    {
        if (!CanInit || IsInRepository)
        {
            return;
        }

        if (await _dialogs.ShowGitInitAsync(new GitInitDialogViewModel(_git, SavedFolder)))
        {
            await RefreshFolderAsync();
        }
    }

    [RelayCommand]
    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            Status = "請輸入專案名稱";
            return;
        }

        try
        {
            _projects.UpdateProject(_projectId, Name, YamlFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Status = $"無法建立 YAML 資料夾：{ex.Message}";
            return;
        }

        Status = "已儲存";
        _projectsChanged();
        _ = RefreshFolderAsync();
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await _dialogs.PickFolderAsync(YamlFolder) is { } path)
        {
            YamlFolder = path;
        }
    }

    /// <summary>開啟欄位中的路徑（不必先儲存）；資料夾不存在時只顯示訊息，不建立。</summary>
    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (!CanOpenFolder)
        {
            return;
        }

        var path = YamlFolder.Trim();
        if (!Directory.Exists(path))
        {
            Status = $"YAML 資料夾不存在：{path}";
            return;
        }

        Status = await _dialogs.OpenFolderAsync(path) ? "" : $"無法開啟資料夾：{path}";
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var name = _projects.Projects.First(p => p.Id == _projectId).Name;
        if (!await _dialogs.ConfirmAsync("刪除專案", $"確定要刪除專案「{name}」嗎？只會刪除工具內的專案設定，不會刪除 YAML 資料夾。"))
        {
            return;
        }

        _projects.DeleteProject(_projectId);
        _projectDeleted();
    }
}
