using DbSchemaManager.Application.Settings;

namespace DbSchemaManager.Application.Projects;

public sealed class ProjectService
{
    private readonly ISettingsStore _store;
    private readonly IFolderCreator _folders;
    private readonly AppSettings _settings;
    private Guid? _currentProjectId;

    public ProjectService(ISettingsStore store, IFolderCreator folders)
    {
        _store = store;
        _folders = folders;
        _settings = store.Load();
    }

    public IReadOnlyList<ProjectSettings> Projects => _settings.Projects;

    /// <summary>只在工具開著期間記住，不存進設定檔；開啟工具時為 null。</summary>
    public ProjectSettings? CurrentProject =>
        _settings.Projects.FirstOrDefault(p => p.Id == _currentProjectId);

    public bool SidebarCollapsed => _settings.SidebarCollapsed;

    public const int MinTextSize = 10;
    public const int MaxTextSize = 100;

    public int TextSize => Math.Clamp(_settings.TextSize, MinTextSize, MaxTextSize);

    public ProjectSettings CreateProject(string name, string yamlFolder)
    {
        var project = new ProjectSettings { Name = RequireName(name), YamlFolder = PrepareFolder(yamlFolder) };
        _settings.Projects.Add(project);
        _currentProjectId = project.Id;
        Save();
        return project;
    }

    public void UpdateProject(Guid projectId, string name, string yamlFolder)
    {
        var project = GetProject(projectId);
        var newName = RequireName(name);
        project.YamlFolder = PrepareFolder(yamlFolder);
        project.Name = newName;
        Save();
    }

    public void DeleteProject(Guid projectId)
    {
        _settings.Projects.Remove(GetProject(projectId));
        if (_currentProjectId == projectId)
        {
            _currentProjectId = _settings.Projects.FirstOrDefault()?.Id;
        }

        Save();
    }

    public void SwitchProject(Guid projectId) => _currentProjectId = GetProject(projectId).Id;

    public void SaveConnection(Guid projectId, ConnectionSettings connection)
    {
        RequireName(connection.Name);
        var connections = GetProject(projectId).Connections;
        var index = connections.FindIndex(c => c.Id == connection.Id);
        if (index >= 0)
        {
            connections[index] = connection;
        }
        else
        {
            connections.Add(connection);
        }

        Save();
    }

    public void DeleteConnection(Guid projectId, Guid connectionId)
    {
        GetProject(projectId).Connections.RemoveAll(c => c.Id == connectionId);
        Save();
    }

    public void SetSidebarCollapsed(bool collapsed)
    {
        _settings.SidebarCollapsed = collapsed;
        Save();
    }

    public void SetTextSize(int percent)
    {
        _settings.TextSize = Math.Clamp(percent, MinTextSize, MaxTextSize);
        Save();
    }

    private ProjectSettings GetProject(Guid projectId) =>
        _settings.Projects.FirstOrDefault(p => p.Id == projectId)
        ?? throw new InvalidOperationException($"找不到專案 {projectId}");

    private static string RequireName(string name) =>
        string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("名稱不可空白", nameof(name)) : name.Trim();

    /// <summary>有填路徑時，資料夾不存在就建立；留白則不建立。</summary>
    private string PrepareFolder(string yamlFolder)
    {
        var path = yamlFolder.Trim();
        if (path.Length > 0)
        {
            _folders.EnsureExists(path);
        }

        return path;
    }

    private void Save() => _store.Save(_settings);
}
