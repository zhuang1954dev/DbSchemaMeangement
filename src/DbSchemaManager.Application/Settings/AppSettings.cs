namespace DbSchemaManager.Application.Settings;

public sealed class AppSettings
{
    public List<ProjectSettings> Projects { get; init; } = [];
    public Guid? CurrentProjectId { get; set; }
    public bool SidebarCollapsed { get; set; }
}
