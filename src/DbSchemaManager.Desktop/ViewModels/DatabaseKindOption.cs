using DbSchemaManager.Domain;

namespace DbSchemaManager.Desktop.ViewModels;

public sealed record DatabaseKindOption(DatabaseKind Kind, string Label)
{
    public static IReadOnlyList<DatabaseKindOption> All { get; } =
    [
        new(DatabaseKind.SqlServer, "SQL Server"),
        new(DatabaseKind.MySql, "MySQL / MariaDB"),
        new(DatabaseKind.PostgreSql, "PostgreSQL"),
        new(DatabaseKind.Oracle, "Oracle"),
    ];

    public static string LabelOf(DatabaseKind kind) => All.First(o => o.Kind == kind).Label;
}
