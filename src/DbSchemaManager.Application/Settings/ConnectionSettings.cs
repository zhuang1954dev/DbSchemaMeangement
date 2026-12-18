using DbSchemaManager.Domain;

namespace DbSchemaManager.Application.Settings;

public sealed record ConnectionSettings
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = "";
    public DatabaseKind Kind { get; init; }
    public string Host { get; init; } = "";
    public int? Port { get; init; }
    public string Database { get; init; } = "";
    public string Username { get; init; } = "";
}
