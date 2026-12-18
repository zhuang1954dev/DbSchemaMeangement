namespace DbSchemaManager.Application.Settings;

public sealed class ProjectSettings
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string YamlFolder { get; set; } = "";
    public List<ConnectionSettings> Connections { get; init; } = [];
}
