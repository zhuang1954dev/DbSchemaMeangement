using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

// 各資料庫的 reader 把 catalog 查詢結果轉成這些列，再由 SchemaAssembler 組成 Domain 模型。
// Table 欄位是物件的完整名稱（例如 SQL Server 的 dbo.Customer）。

public sealed record ColumnRow(
    string Table, string Name, int Ordinal, string DbType, int? Length, int? Precision, int? Scale, bool IsNullable,
    string? Description = null, Identity? Identity = null, ComputedColumn? Computed = null);

public sealed record KeyColumnRow(
    string Table, string ConstraintName, int Ordinal, string Column, bool IsNonClustered = false);

public sealed record IndexColumnRow(
    string Table, string IndexName, bool IsUnique, int Ordinal, string Column,
    bool IsDescending = false, bool IsClustered = false, string? Filter = null, bool IsIncluded = false);

public sealed record ForeignKeyColumnRow(
    string Table, string ConstraintName, int Ordinal, string Column, string ReferencedTable, string ReferencedColumn,
    ReferentialAction OnDelete = ReferentialAction.NoAction, ReferentialAction OnUpdate = ReferentialAction.NoAction);

/// <summary>Check（Column 為 null）或 Default（Column 為所屬欄位）constraint。</summary>
public sealed record ExpressionConstraintRow(
    string Table, string Name, ConstraintKind Kind, string? Column, string Expression);

public sealed record DefinitionRow(string Name, string Definition);

public sealed record SchemaRows
{
    public IReadOnlyList<ColumnRow> Columns { get; init; } = [];
    public IReadOnlyList<KeyColumnRow> PrimaryKeys { get; init; } = [];
    public IReadOnlyList<KeyColumnRow> UniqueConstraints { get; init; } = [];
    public IReadOnlyList<IndexColumnRow> Indexes { get; init; } = [];
    public IReadOnlyList<ForeignKeyColumnRow> ForeignKeys { get; init; } = [];
    public IReadOnlyList<ExpressionConstraintRow> ExpressionConstraints { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Views { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Procedures { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Functions { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Triggers { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Types { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Packages { get; init; } = [];
    public IReadOnlyList<DefinitionRow> Sequences { get; init; } = [];
    public TypeDependencies? TypeDependencies { get; init; }
}
