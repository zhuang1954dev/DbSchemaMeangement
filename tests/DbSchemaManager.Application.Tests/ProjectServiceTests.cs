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

    [Fact]
    public void CreateProject_adds_project_sets_current_and_saves()
    {
        var store = new MemoryStore();
        var service = new ProjectService(store);

        var project = service.CreateProject(" ERP ", @"D:\ERP\Schema");

        Assert.Equal("ERP", project.Name);
        Assert.Same(project, service.CurrentProject);
        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public void CreateProject_rejects_blank_name()
    {
        var service = new ProjectService(new MemoryStore());

        Assert.Throws<ArgumentException>(() => service.CreateProject("  ", ""));
    }

    [Fact]
    public void SwitchProject_changes_current_project()
    {
        var service = new ProjectService(new MemoryStore());
        var first = service.CreateProject("A", "");
        service.CreateProject("B", "");

        service.SwitchProject(first.Id);

        Assert.Same(first, service.CurrentProject);
    }

    [Fact]
    public void UpdateProject_changes_name_and_folder()
    {
        var service = new ProjectService(new MemoryStore());
        var project = service.CreateProject("A", "old");

        service.UpdateProject(project.Id, "B", "new");

        Assert.Equal(("B", "new"), (project.Name, project.YamlFolder));
    }

    [Fact]
    public void DeleteProject_current_switches_to_remaining_project()
    {
        var service = new ProjectService(new MemoryStore());
        var first = service.CreateProject("A", "");
        var second = service.CreateProject("B", "");

        service.DeleteProject(second.Id);

        Assert.Single(service.Projects);
        Assert.Same(first, service.CurrentProject);
    }

    [Fact]
    public void DeleteProject_last_project_leaves_no_current_project()
    {
        var service = new ProjectService(new MemoryStore());
        var project = service.CreateProject("A", "");

        service.DeleteProject(project.Id);

        Assert.Null(service.CurrentProject);
    }

    [Fact]
    public void SaveConnection_adds_then_replaces_by_id()
    {
        var service = new ProjectService(new MemoryStore());
        var project = service.CreateProject("A", "");
        var connection = new ConnectionSettings { Name = "Prod", Kind = DatabaseKind.SqlServer, Host = "h1" };

        service.SaveConnection(project.Id, connection);
        service.SaveConnection(project.Id, connection with { Host = "h2" });

        Assert.Equal("h2", Assert.Single(project.Connections).Host);
    }

    [Fact]
    public void DeleteConnection_removes_connection()
    {
        var service = new ProjectService(new MemoryStore());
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
        var service = new ProjectService(store);

        service.SetSidebarCollapsed(true);

        Assert.True(store.Settings.SidebarCollapsed);
        Assert.Equal(1, store.SaveCount);
    }
}
