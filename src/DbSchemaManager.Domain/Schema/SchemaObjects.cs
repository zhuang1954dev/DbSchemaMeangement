namespace DbSchemaManager.Domain.Schema;

/// <summary><see cref="Description"/> 是資料庫記錄的欄位描述；沒有描述時為 null。</summary>
public sealed record Column(string Name, ColumnType DataType, bool IsNullable, string? Description = null);

public sealed record PrimaryKey(string Name, IReadOnlyList<string> Columns);

public sealed record TableIndex(string Name, IReadOnlyList<string> Columns, bool IsUnique);

public sealed record ForeignKey(
    string Name,
    IReadOnlyList<string> Columns,
    string ReferencedTable,
    IReadOnlyList<string> ReferencedColumns);

public enum ConstraintKind
{
    Check,
    Default,
    Unique,
}

/// <summary>
/// Check／Default／Unique constraint。Check 用 <see cref="Expression"/>；Default 用 <see cref="Columns"/>（單一欄位）與
/// <see cref="Expression"/>；Unique 用 <see cref="Columns"/>。
/// </summary>
public sealed record TableConstraint(
    string Name,
    ConstraintKind Kind,
    IReadOnlyList<string> Columns,
    string? Expression = null);

public sealed record Table(
    string Name,
    IReadOnlyList<Column> Columns,
    PrimaryKey? PrimaryKey = null,
    IReadOnlyList<TableIndex>? Indexes = null,
    IReadOnlyList<ForeignKey>? ForeignKeys = null,
    IReadOnlyList<TableConstraint>? Constraints = null)
{
    public IReadOnlyList<TableIndex> Indexes { get; init; } = Indexes ?? [];
    public IReadOnlyList<ForeignKey> ForeignKeys { get; init; } = ForeignKeys ?? [];
    public IReadOnlyList<TableConstraint> Constraints { get; init; } = Constraints ?? [];
}

/// <summary>保存原始定義語法的物件；<see cref="Definition"/> 不翻譯。</summary>
public sealed record View(string Name, string Definition);

public sealed record StoredProcedure(string Name, string Definition);

public sealed record Function(string Name, string Definition);

public sealed record Trigger(string Name, string Definition);

public sealed record UserType(string Name, string Definition);

/// <summary>一個 schema 的完整結構；MySQL/MariaDB 沒有 type，<see cref="Types"/> 為空。</summary>
public sealed record DatabaseSchema(
    DatabaseKind Kind,
    IReadOnlyList<Table>? Tables = null,
    IReadOnlyList<View>? Views = null,
    IReadOnlyList<StoredProcedure>? Procedures = null,
    IReadOnlyList<Function>? Functions = null,
    IReadOnlyList<Trigger>? Triggers = null,
    IReadOnlyList<UserType>? Types = null)
{
    public IReadOnlyList<Table> Tables { get; init; } = Tables ?? [];
    public IReadOnlyList<View> Views { get; init; } = Views ?? [];
    public IReadOnlyList<StoredProcedure> Procedures { get; init; } = Procedures ?? [];
    public IReadOnlyList<Function> Functions { get; init; } = Functions ?? [];
    public IReadOnlyList<Trigger> Triggers { get; init; } = Triggers ?? [];
    public IReadOnlyList<UserType> Types { get; init; } = Types ?? [];
}
