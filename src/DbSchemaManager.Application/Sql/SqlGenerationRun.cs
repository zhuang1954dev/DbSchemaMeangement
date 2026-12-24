using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Sql;

/// <summary>
/// 各資料庫共用的產生流程：逐項處理收集項目、決定語句順序、把 default constraint 併入同一批新增的欄位。
/// 語法、引號、型別換算與還原語句由各資料庫的子類別實作；<paramref name="kind"/> 是輸出語法的資料庫種類。
/// </summary>
public abstract class SqlGenerationRun(
    DatabaseKind kind, IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema)
{
    private readonly SchemaLookup _lookup = new(baseSchema.Kind != kind);
    private readonly List<string> _warnings = [];

    /// <summary>基準的資料庫種類和輸出語法不同，型別需要換算。</summary>
    protected bool Cross { get; } = baseSchema.Kind != kind;

    protected StringComparer Names => _lookup.Names;

    public IReadOnlyList<ItemSql> Generate() => items.Select(One).ToList();

    /// <summary>table 名稱在語句中的寫法。</summary>
    protected abstract string TableName(string name);

    protected abstract IReadOnlyList<SqlStatement> CreateTable(Table table, string name);

    protected abstract IReadOnlyList<SqlStatement> AddColumn(Table source, Column column, TableConstraint? @default, string table);

    /// <param name="old">目標目前的欄位；目標沒有這個 table 或欄位時為 null。</param>
    protected abstract IReadOnlyList<SqlStatement> ModifyColumn(Table source, Column column, Column? old, string table);

    protected abstract SqlStatement AddPrimaryKey(PrimaryKey key, string table);

    protected abstract SqlStatement DropPrimaryKey(PrimaryKey key, string table);

    protected abstract SqlStatement CreateIndex(TableIndex index, string table);

    protected abstract SqlStatement DropIndex(TableIndex index, string table);

    protected abstract SqlStatement AddForeignKey(ForeignKey key, string table);

    protected abstract SqlStatement DropForeignKey(ForeignKey key, string table);

    protected abstract SqlStatement AddConstraint(TableConstraint constraint, string table);

    protected abstract SqlStatement DropConstraint(TableConstraint constraint, string table);

    /// <summary>view、stored procedure、function、trigger、type 的語句。</summary>
    protected abstract IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d);

    /// <param name="b">基準的 table；基準沒有時為 null。</param>
    /// <param name="t">目標的 table；目標沒有時為 null。</param>
    protected virtual IReadOnlyList<SqlStatement> ConstraintSql(SchemaDifference d, Table? b, Table? t, string table) =>
        Replace(d, () => AddConstraint(FindConstraint(b!, d)!, table), () => DropConstraint(FindConstraint(t!, d)!, table));

    /// <summary>加到目前項目的警告。</summary>
    protected void Warn(string warning) => _warnings.Add(warning);

    protected TableConstraint? FindConstraint(Table table, SchemaDifference d) => _lookup.FindConstraint(table, d);

    /// <summary><paramref name="table"/> 中 <paramref name="column"/> 的 default constraint。</summary>
    protected TableConstraint? DefaultOf(Table table, Column column) =>
        table.Constraints.FirstOrDefault(c => c.Kind == ConstraintKind.Default && IsOnlyColumn(c, column.Name));

    /// <summary>型別、大小與 nullable 是否相同，不含描述。</summary>
    protected bool SameDefinition(Column column, Column old) =>
        SchemaComparer.SameDefinition(column, old, baseSchema.Kind != targetSchema.Kind);

    /// <summary>foreign key 參照的 table 名稱：跨 DB 時用目標中配對到的名稱。</summary>
    protected string ReferencedName(string name) => Cross ? _lookup.FindTable(targetSchema, name)?.Name ?? name : name;

    private ItemSql One(SchemaDifference d)
    {
        if (d.Restriction != DifferenceRestriction.None)
        {
            throw new InvalidOperationException($"{d.ObjectName} {d.ChildName}：這個差異不能產生 SQL（{d.Restriction}）");
        }

        _warnings.Clear();
        if (IsAddedDefault(d) && DefaultMergedIntoColumn(d) is { } column)
        {
            return new ItemSql(d, [], [], $"已併入新增欄位 {column} 的語句");
        }

        var statements = d.ObjectKind == SchemaObjectKind.Table ? TableSql(d) : ProgramSql(d);
        return new ItemSql(d, statements, _warnings.ToList());
    }

    private IReadOnlyList<SqlStatement> TableSql(SchemaDifference d)
    {
        var b = _lookup.FindTable(baseSchema, d.ObjectName);
        var t = _lookup.FindTable(targetSchema, d.ObjectName);
        var table = TableName(t?.Name ?? d.ObjectName);

        switch (d.ChildKind)
        {
            case null when d.Kind == DifferenceKind.Added:
                return CreateTable(b!, TableName(d.ObjectName));
            case null:
                // 「修改」的 table 本身沒有語句，差異在子項；刪除 table 已在 One 擋下
                return [];
            case SchemaChildKind.Column:
                return ColumnSql(d, b!, t, table);
            case SchemaChildKind.PrimaryKey:
                return Replace(d, () => AddPrimaryKey(b!.PrimaryKey!, table), () => DropPrimaryKey(t!.PrimaryKey!, table));
            case SchemaChildKind.Index:
                return Replace(d,
                    () => CreateIndex(b!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)), table),
                    () => DropIndex(t!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)), table));
            case SchemaChildKind.ForeignKey:
                return Replace(d,
                    () => AddForeignKey(b!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName)), table),
                    () => DropForeignKey(t!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName)), table));
            case SchemaChildKind.Constraint:
                return ConstraintSql(d, b, t, table);
            default:
                throw new InvalidOperationException($"不支援的子項：{d.ChildKind}");
        }
    }

    private IReadOnlyList<SqlStatement> ColumnSql(SchemaDifference d, Table b, Table? t, string table)
    {
        var column = b.Columns.First(c => Names.Equals(c.Name, d.ChildName));
        return d.Kind == DifferenceKind.Added
            ? AddColumn(b, column, CollectedDefault(d.ObjectName, column.Name), table)
            : ModifyColumn(b, column, t?.Columns.FirstOrDefault(c => Names.Equals(c.Name, column.Name)), table);
    }

    /// <summary>新增只建立基準的；刪除只移除目標的；修改先移除目標的再建立基準的。</summary>
    private static IReadOnlyList<SqlStatement> Replace(SchemaDifference d, Func<SqlStatement> add, Func<SqlStatement> drop) => d.Kind switch
    {
        DifferenceKind.Added => [add()],
        DifferenceKind.Removed => [drop()],
        _ => [drop(), add()],
    };

    /// <summary>同一批也收集了這個 column 的 default constraint：寫進新增欄位的語句。</summary>
    private TableConstraint? CollectedDefault(string tableName, string column)
    {
        var b = _lookup.FindTable(baseSchema, tableName);
        return items
            .Where(i => IsAddedDefault(i) && Names.Equals(i.ObjectName, tableName))
            .Select(i => b is null ? null : FindConstraint(b, i))
            .FirstOrDefault(c => c is not null && IsOnlyColumn(c, column));
    }

    private string? DefaultMergedIntoColumn(SchemaDifference d)
    {
        var b = _lookup.FindTable(baseSchema, d.ObjectName);
        var constraint = b is null ? null : FindConstraint(b, d);
        if (constraint is null || constraint.Columns.Count != 1)
        {
            return null;
        }

        var column = constraint.Columns[0];
        var added = items.Any(i => i is { ObjectKind: SchemaObjectKind.Table, ChildKind: SchemaChildKind.Column, Kind: DifferenceKind.Added }
            && Names.Equals(i.ObjectName, d.ObjectName) && Names.Equals(i.ChildName, column));
        return added ? column : null;
    }

    private static bool IsAddedDefault(SchemaDifference d) => d is
    {
        ObjectKind: SchemaObjectKind.Table,
        ChildKind: SchemaChildKind.Constraint,
        ConstraintType: ConstraintKind.Default,
        Kind: DifferenceKind.Added,
    };

    private bool IsOnlyColumn(TableConstraint constraint, string column) =>
        constraint.Columns.Count == 1 && Names.Equals(constraint.Columns[0], column);
}
