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
}

internal sealed class PrimaryKeyDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
}

internal sealed class IndexDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public bool Unique { get; set; }
}

internal sealed class ForeignKeyDto
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = [];
    public string ReferencedTable { get; set; } = "";
    public List<string> ReferencedColumns { get; set; } = [];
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

/// <summary>匯出檔的內容：<c>database.yaml</c> 與各物件檔合併成一個檔案。</summary>
internal sealed class ExportDto
{
    public string DbKind { get; set; } = "";
    public List<TableDto> Tables { get; set; } = [];
    public List<DefinitionDto> Views { get; set; } = [];
    public List<DefinitionDto> Procedures { get; set; } = [];
    public List<DefinitionDto> Functions { get; set; } = [];
    public List<DefinitionDto> Triggers { get; set; } = [];
    public List<DefinitionDto> Types { get; set; } = [];
}
