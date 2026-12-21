using DbSchemaManager.Application.Browse;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Desktop.Services;
using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using System.Windows.Input;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record ProjectMenuItem(string Header, ICommand Command, object? Parameter);

public enum Page
{
    Home,
    Connections,
    Compare,
    Browse,
    GitSettings,
    ProjectSettings,
}

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly ProjectService _projects;
    private readonly ConnectionTestService _tester;
    private readonly IDialogService _dialogs;
    private readonly CompareDependencies _compare;
    private readonly ISchemaFolderStore _folders;
    private readonly BaselineYamlService _baseline;

    public MainWindowViewModel(
        ProjectService projects, ConnectionTestService tester, CompareDependencies compare,
        ISchemaFolderStore folders, BaselineYamlService baseline, IDialogService dialogs)
    {
        _projects = projects;
        _folders = folders;
        _baseline = baseline;
        _tester = tester;
        _compare = compare;
        _dialogs = dialogs;
        _sidebarCollapsed = projects.SidebarCollapsed;
        _textSize = projects.TextSize;
        _currentPage = NewHome();
        RefreshProjects();
    }

    public ObservableCollection<ProjectMenuItem> ProjectMenu { get; } = [];

    public bool HasProject => _projects.CurrentProject is not null;

    public string CurrentProjectName => _projects.CurrentProject?.Name ?? "尚未選擇專案";

    public string CurrentProjectFolder => _projects.CurrentProject?.YamlFolder ?? "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHome), nameof(IsConnections), nameof(IsGitSettings), nameof(IsProjectSettings))]
    private Page _page = Page.Home;

    [ObservableProperty] private PageViewModel _currentPage;
    [ObservableProperty] private bool _sidebarCollapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextSizeLabel))]
    private int _textSize;

    public int MinTextSize => ProjectService.MinTextSize;

    public int MaxTextSize => ProjectService.MaxTextSize;

    public string TextSizeLabel => $"{TextSize}%";

    public bool IsHome => Page == Page.Home;
    public bool IsConnections => Page == Page.Connections;
    public bool IsGitSettings => Page == Page.GitSettings;
    public bool IsProjectSettings => Page == Page.ProjectSettings;

    partial void OnSidebarCollapsedChanged(bool value) => _projects.SetSidebarCollapsed(value);

    [RelayCommand]
    private void ToggleSidebar() => SidebarCollapsed = !SidebarCollapsed;

    partial void OnTextSizeChanged(int value)
    {
        var clamped = Math.Clamp(value, MinTextSize, MaxTextSize);
        if (clamped != value)
        {
            TextSize = clamped;
            return;
        }

        _projects.SetTextSize(value);
    }

    [RelayCommand]
    private void IncreaseTextSize() => TextSize = Math.Min(MaxTextSize, TextSize + 1);

    [RelayCommand]
    private void DecreaseTextSize() => TextSize = Math.Max(MinTextSize, TextSize - 1);

    [RelayCommand]
    private void ResetTextSize() => TextSize = MaxTextSize;

    [RelayCommand]
    private void Navigate(Page page)
    {
        var projectId = _projects.CurrentProject?.Id;
        CurrentPage = (page, projectId) switch
        {
            (Page.Connections, { } id) => new ConnectionsViewModel(_projects, _tester, _dialogs, id),
            (Page.Compare, _) => new CompareViewModel(
                _projects.CurrentProject, _compare, _dialogs, () => Navigate(Page.Home)),
            (Page.Browse, _) => new BrowseViewModel(_projects.CurrentProject, _folders, _baseline, _dialogs),
            (Page.GitSettings, not null) => new GitSettingsViewModel(),
            (Page.ProjectSettings, { } id) => new ProjectSettingsViewModel(
                _projects, _dialogs, id, RefreshProjects, OnProjectDeleted),
            _ => NewHome(),
        };
        Page = CurrentPage is HomeViewModel ? Page.Home : page;
    }

    private HomeViewModel NewHome() => new(
        () => Navigate(Page.Compare), () => Navigate(Page.Browse), LoadCollectionAsync, _compare.Collections, _projects.CurrentProject?.Id, _dialogs);

    /// <summary>首頁載入暫存清單：開啟比對頁並還原來源、勾選、順序與隱藏狀態。</summary>
    private async Task LoadCollectionAsync(SavedCollection saved)
    {
        var compare = new CompareViewModel(_projects.CurrentProject, _compare, _dialogs, () => Navigate(Page.Home));
        CurrentPage = compare;
        Page = Page.Compare;
        await compare.RestoreAsync(saved);
    }

    [RelayCommand]
    private async Task SwitchProjectAsync(ProjectSettings project)
    {
        // 等選單關閉後才重建選單項目，否則選單會停留在畫面上
        await Task.Yield();
        _projects.SwitchProject(project.Id);
        RefreshProjects();
        Navigate(Page);
    }

    [RelayCommand]
    private async Task NewProjectAsync()
    {
        await Task.Yield();
        if (!await _dialogs.AskNewProjectAsync(TryCreateProject))
        {
            return;
        }

        RefreshProjects();
        Navigate(Page.Home);
    }

    private string? TryCreateProject(NewProjectInput input)
    {
        try
        {
            _projects.CreateProject(input.Name, input.YamlFolder);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"無法建立 YAML 資料夾：{ex.Message}";
        }
    }

    private void OnProjectDeleted()
    {
        RefreshProjects();
        Navigate(Page.Home);
    }

    private void RefreshProjects()
    {
        ProjectMenu.Clear();
        foreach (var p in _projects.Projects)
        {
            var mark = p.Id == _projects.CurrentProject?.Id ? "✓ " : "　 ";
            ProjectMenu.Add(new ProjectMenuItem(mark + p.Name, SwitchProjectCommand, p));
        }

        ProjectMenu.Add(new ProjectMenuItem("＋ 新增專案", NewProjectCommand, null));

        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(CurrentProjectName));
        OnPropertyChanged(nameof(CurrentProjectFolder));
    }
}
