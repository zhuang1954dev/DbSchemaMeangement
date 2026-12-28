namespace DbSchemaManager.Domain.Schema;

/// <summary>寫入資料時能不能自行指定 IDENTITY 欄位的值；SQL Server 固定為 <see cref="Always"/>。</summary>
public enum IdentityGeneration
{
    Always,
    ByDefault,
    ByDefaultOnNull,
}

/// <summary>IDENTITY 的起始值與增量。</summary>
public sealed record Identity(decimal Seed, decimal Increment, IdentityGeneration Generation = IdentityGeneration.Always);

/// <summary>computed column（Oracle 為 virtual column）的運算式；<see cref="IsPersisted"/> 只用於 SQL Server。</summary>
public sealed record ComputedColumn(string Expression, bool IsPersisted = false);

/// <summary>
/// <see cref="Description"/> 是資料庫記錄的欄位描述。沒有描述、IDENTITY 或運算式時，對應的屬性為 null。
/// </summary>
public sealed record Column(
    string Name,
    ColumnType DataType,
    bool IsNullable,
    string? Description = null,
    Identity? Identity = null,
    ComputedColumn? Computed = null);

/// <summary><see cref="IsNonClustered"/> 只用於 SQL Server；SQL Server 的 primary key 預設為 CLUSTERED。</summary>
public sealed record PrimaryKey(string Name, IReadOnlyList<string> Columns, bool IsNonClustered = false);

/// <summary>
/// <see cref="DescendingColumns"/> 是 <see cref="Columns"/> 中使用 DESC 的欄位；
/// <see cref="IsClustered"/>、<see cref="Filter"/>（篩選條件）與 <see cref="IncludedColumns"/>（INCLUDE 欄位）只用於 SQL Server。
/// </summary>
public sealed record TableIndex(
    string Name,
    IReadOnlyList<string> Columns,
    bool IsUnique,
    IReadOnlyList<string>? DescendingColumns = null,
    bool IsClustered = false,
    string? Filter = null,
    IReadOnlyList<string>? IncludedColumns = null)
{
    public IReadOnlyList<string> DescendingColumns { get; init; } = DescendingColumns ?? [];
    public IReadOnlyList<string> IncludedColumns { get; init; } = IncludedColumns ?? [];
}

/// <summary>參照的資料被刪除或修改時的動作。</summary>
public enum ReferentialAction
{
    NoAction,
    Cascade,
    SetNull,
    SetDefault,
}

public sealed record ForeignKey(
    string Name,
    IReadOnlyList<string> Columns,
    string ReferencedTable,
    IReadOnlyList<string> ReferencedColumns,
    ReferentialAction OnDelete = ReferentialAction.NoAction,
    ReferentialAction OnUpdate = ReferentialAction.NoAction);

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

/// <summary>Oracle 的 package；定義為規格加上 body（有的話），以單獨一行的 <c>/</c> 分隔。</summary>
public sealed record Package(string Name, string Definition);

/// <summary>Oracle 的 sequence；<see cref="Definition"/> 是建立語句，不含目前號碼。</summary>
public sealed record Sequence(string Name, string Definition);

/// <summary>一個 schema 的完整結構；MySQL/MariaDB 沒有 type，<see cref="Types"/> 為空；只有 Oracle 讀取 package 與 sequence。</summary>
public sealed record DatabaseSchema(
    DatabaseKind Kind,
    IReadOnlyList<Table>? Tables = null,
    IReadOnlyList<View>? Views = null,
    IReadOnlyList<StoredProcedure>? Procedures = null,
    IReadOnlyList<Function>? Functions = null,
    IReadOnlyList<Trigger>? Triggers = null,
    IReadOnlyList<UserType>? Types = null,
    IReadOnlyList<Package>? Packages = null,
    IReadOnlyList<Sequence>? Sequences = null)
{
    public IReadOnlyList<Table> Tables { get; init; } = Tables ?? [];
    public IReadOnlyList<View> Views { get; init; } = Views ?? [];
    public IReadOnlyList<StoredProcedure> Procedures { get; init; } = Procedures ?? [];
    public IReadOnlyList<Function> Functions { get; init; } = Functions ?? [];
    public IReadOnlyList<Trigger> Triggers { get; init; } = Triggers ?? [];
    public IReadOnlyList<UserType> Types { get; init; } = Types ?? [];
    public IReadOnlyList<Package> Packages { get; init; } = Packages ?? [];
    public IReadOnlyList<Sequence> Sequences { get; init; } = Sequences ?? [];

    /// <summary>從資料庫讀取時才有；從 YAML 讀取時為 null，表示不知道哪些物件使用 Type。</summary>
    public TypeDependencies? TypeDependencies { get; init; }
}
