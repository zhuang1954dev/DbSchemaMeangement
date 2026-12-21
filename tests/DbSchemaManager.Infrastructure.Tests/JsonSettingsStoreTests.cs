using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Infrastructure.Files;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_dir, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void Load_without_file_returns_empty_settings()
    {
        var settings = new JsonSettingsStore(FilePath).Load();

        Assert.Empty(settings.Projects);
        Assert.Null(settings.CurrentProjectId);
        Assert.False(settings.SidebarCollapsed);
        Assert.Equal(100, settings.TextSize);
    }

    [Fact]
    public void Save_then_load_round_trips_settings()
    {
        var project = new ProjectSettings { Name = "ERP", YamlFolder = @"D:\ERP\Schema" };
        project.Connections.Add(new ConnectionSettings
        {
            Name = "Prod", Kind = DatabaseKind.Oracle, Host = "db", Port = 1521, Database = "ORCL", Username = "app",
            TrustServerCertificate = true,
            OracleConnectBy = OracleConnectBy.Sid,
        });
        var settings = new AppSettings { CurrentProjectId = project.Id, SidebarCollapsed = true, TextSize = 80 };
        settings.Projects.Add(project);

        new JsonSettingsStore(FilePath).Save(settings);
        var loaded = new JsonSettingsStore(FilePath).Load();

        var loadedProject = Assert.Single(loaded.Projects);
        Assert.Equal(project.Id, loaded.CurrentProjectId);
        Assert.True(loaded.SidebarCollapsed);
        Assert.Equal(80, loaded.TextSize);
        Assert.Equal(("ERP", @"D:\ERP\Schema"), (loadedProject.Name, loadedProject.YamlFolder));
        Assert.Equal(project.Connections[0], Assert.Single(loadedProject.Connections));
    }

    [Fact]
    public void Saved_file_contains_no_password()
    {
        var settings = new AppSettings();
        settings.Projects.Add(new ProjectSettings { Name = "ERP", Connections = { new ConnectionSettings { Name = "Prod" } } });

        new JsonSettingsStore(FilePath).Save(settings);

        Assert.DoesNotContain("password", File.ReadAllText(FilePath), StringComparison.OrdinalIgnoreCase);
    }
}
