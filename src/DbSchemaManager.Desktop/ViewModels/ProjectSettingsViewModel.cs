using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Application.Projects;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed partial class ProjectSettingsViewModel : PageViewModel
{
    private readonly ProjectService _projects;
    private readonly IDialogService _dialogs;
    private readonly Guid _projectId;
    private readonly Action _projectsChanged;
    private readonly Action _projectDeleted;

    public ProjectSettingsViewModel(
        ProjectService projects, IDialogService dialogs, Guid projectId, Action projectsChanged, Action projectDeleted)
    {
        _projects = projects;
        _dialogs = dialogs;
        _projectId = projectId;
        _projectsChanged = projectsChanged;
        _projectDeleted = projectDeleted;
        var project = projects.Projects.First(p => p.Id == projectId);
        _name = project.Name;
        _yamlFolder = project.YamlFolder;
    }

    public override string Title => "專案設定";

    [ObservableProperty] private string _name;
    [ObservableProperty] private string _yamlFolder;
    [ObservableProperty] private string _status = "";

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
    }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await _dialogs.PickFolderAsync(YamlFolder) is { } path)
        {
            YamlFolder = path;
        }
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
