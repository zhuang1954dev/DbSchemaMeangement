using DbSchemaManager.Application.Projects;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Tests;

public class ProjectServiceTests
{
    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Settings { get; } = new();
        public int SaveCount { get; private set; }

        public AppSettings Load() => Settings;

        public void Save(AppSettings settings) => SaveCount++;
    }

    private sealed class FakeFolders : IFolderCreator
    {
        public List<string> Created { get; } = [];
        public bool Fail { get; init; }

        public void EnsureExists(string path)
        {
            if (Fail)
            {
                throw new IOException("拒絕存取");
            }

            Created.Add(path);
        }
    }

    [Fact]
    public void CreateProject_creates_yaml_folder()
    {
        var folders = new FakeFolders();
        var service = new ProjectService(new MemoryStore(), folders);

        service.CreateProject("ERP", " /data/erp ");

        Assert.Equal(["/data/erp"], folders.Created);
    }

    [Fact]
    public void CreateProject_with_blank_folder_creates_nothing()
    {
        var folders = new FakeFolders();
        var service = new ProjectService(new MemoryStore(), folders);

        service.CreateProject("ERP", "  ");

        Assert.Empty(folders.Created);
    }

    [Fact]
    public void CreateProject_folder_failure_adds_no_project()
    {
        var store = new MemoryStore();
        var service = new ProjectService(store, new FakeFolders { Fail = true });

        Assert.Throws<IOException>(() => service.CreateProject("ERP", "/data/erp"));
        Assert.Empty(service.Projects);
        Assert.Equal(0, store.SaveCount);
    }

    [Fact]
    public void UpdateProject_creates_new_yaml_folder()
    {
        var folders = new FakeFolders();
        var service = new ProjectService(new MemoryStore(), folders);
        var project = service.CreateProject("ERP", "");

        service.UpdateProject(project.Id, "ERP", "/data/new");

        Assert.Equal(["/data/new"], folders.Created);
    }

    [Fact]
    public void CreateProject_adds_project_sets_current_and_saves()
    {
        var store = new MemoryStore();
        var service = new ProjectService(store, new FakeFolders());

        var project = service.CreateProject(" ERP ", @"D:\ERP\Schema");

        Assert.Equal("ERP", project.Name);
        Assert.Same(project, service.CurrentProject);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public void CreateProject_rejects_blank_name()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());

        Assert.Throws<ArgumentException>(() => service.CreateProject("  ", ""));
    }

    [Fact]
    public void SwitchProject_changes_current_project()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var first = service.CreateProject("A", "");
        service.CreateProject("B", "");

        service.SwitchProject(first.Id);

        Assert.Same(first, service.CurrentProject);
    }

    [Fact]
    public void Reopening_selects_no_project()
    {
        var store = new MemoryStore();
        new ProjectService(store, new FakeFolders()).CreateProject("A", "");

        var reopened = new ProjectService(store, new FakeFolders());

        Assert.Single(reopened.Projects);
        Assert.Null(reopened.CurrentProject);
    }

    [Fact]
    public void UpdateProject_changes_name_and_folder()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var project = service.CreateProject("A", "old");

        service.UpdateProject(project.Id, "B", "new");

        Assert.Equal(("B", "new"), (project.Name, project.YamlFolder));
    }

    [Fact]
    public void DeleteProject_current_switches_to_remaining_project()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var first = service.CreateProject("A", "");
        var second = service.CreateProject("B", "");

        service.DeleteProject(second.Id);

        Assert.Single(service.Projects);
        Assert.Same(first, service.CurrentProject);
    }

    [Fact]
    public void DeleteProject_last_project_leaves_no_current_project()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var project = service.CreateProject("A", "");

        service.DeleteProject(project.Id);

        Assert.Null(service.CurrentProject);
    }

    [Fact]
    public void SaveConnection_adds_then_replaces_by_id()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var project = service.CreateProject("A", "");
        var connection = new ConnectionSettings { Name = "Prod", Kind = DatabaseKind.SqlServer, Host = "h1" };

        service.SaveConnection(project.Id, connection);
        service.SaveConnection(project.Id, connection with { Host = "h2" });

        Assert.Equal("h2", Assert.Single(project.Connections).Host);
    }

    [Fact]
    public void DeleteConnection_removes_connection()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());
        var project = service.CreateProject("A", "");
        var connection = new ConnectionSettings { Name = "Prod" };
        service.SaveConnection(project.Id, connection);

        service.DeleteConnection(project.Id, connection.Id);

        Assert.Empty(project.Connections);
    }

    [Fact]
    public void SetSidebarCollapsed_saves_state()
    {
        var store = new MemoryStore();
        var service = new ProjectService(store, new FakeFolders());

        service.SetSidebarCollapsed(true);

        Assert.True(store.Settings.SidebarCollapsed);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public void TextSize_defaults_to_100()
    {
        var service = new ProjectService(new MemoryStore(), new FakeFolders());

        Assert.Equal(100, service.TextSize);
    }

    [Theory]
    [InlineData(55, 55)]
    [InlineData(5, 10)]
    [InlineData(120, 100)]
    public void SetTextSize_saves_value_within_range(int percent, int expected)
    {
        var store = new MemoryStore();
        var service = new ProjectService(store, new FakeFolders());

        service.SetTextSize(percent);

        Assert.Equal(expected, store.Settings.TextSize);
        Assert.Equal(expected, service.TextSize);
        Assert.Equal(1, store.SaveCount);
    }
}
