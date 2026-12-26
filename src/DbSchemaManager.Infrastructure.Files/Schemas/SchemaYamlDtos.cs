namespace DbSchemaManager.Infrastructure.Files.Schemas;

internal sealed class DatabaseDto
{
    public string DbKind { get; set; } = "";
}

internal sealed class ColumnDto
{
    public string Name { get; set; } = "";
    public string DbType { get; set; } = "";
    public string Type { get; set; } = "";
    public int? Length { get; set; }
    public int? Precision { get; set; }
    public int? Scale { get; set; }
    public bool? Unicode { get; set; }
    public bool Nullable { get; set; }
    public string? Description { get; set; }
    public IdentityDto? Identity { get; set; }
    public ComputedDto? Computed { get; set; }
}

internal sealed class IdentityDto
{
    public decimal Seed { get; set; }
    public decimal Increment { get; set; }
    public string? Generation { get; set; }
}

internal sealed class ComputedDto
{
    public string Expression { get; set; } = "";
    public bool? Persisted { get; set; }
}

internal sealed class PrimaryKeyDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public bool? NonClustered { get; set; }
}

internal sealed class IndexDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public bool Unique { get; set; }
    public List<string>? Descending { get; set; }
    public bool? Clustered { get; set; }
    public List<string>? Include { get; set; }
    public string? Filter { get; set; }
}

internal sealed class ForeignKeyDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public string ReferencedTable { get; set; } = "";
    public List<string> ReferencedColumns { get; set; } = [];
    public string? OnDelete { get; set; }
    public string? OnUpdate { get; set; }
}

internal sealed class ConstraintDto
{
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public string? Expression { get; set; }
}

internal sealed class TableDto
{
    public string Name { get; set; } = "";
    public List<ColumnDto> Columns { get; set; } = [];
    public PrimaryKeyDto? PrimaryKey { get; set; }
    public List<IndexDto> Indexes { get; set; } = [];
    public List<ForeignKeyDto> ForeignKeys { get; set; } = [];
    public List<ConstraintDto> Constraints { get; set; } = [];
}

internal sealed class DefinitionDto
{
    public string Name { get; set; } = "";
    public string Definition { get; set; } = "";
}
