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
    private readonly List<string> _comments = [];
    private readonly IReadOnlyList<SchemaDifference> _items = SchemaComparer.ForOutput(items, baseSchema, targetSchema, kind);

    /// <summary>基準的資料庫種類和輸出語法不同，型別需要換算。</summary>
    protected bool Cross { get; } = baseSchema.Kind != kind;

    protected StringComparer Names => _lookup.Names;

    protected IReadOnlyList<SchemaDifference> Items => _items;

    protected DatabaseSchema BaseSchema => baseSchema;

    protected DatabaseSchema TargetSchema => targetSchema;

    public IReadOnlyList<ItemSql> Generate() => _items.Select(One).ToList();

    /// <summary>table 名稱在語句中的寫法。</summary>
    protected abstract string TableName(string name);

    protected abstract IReadOnlyList<SqlStatement> CreateTable(Table table, string name);

    protected abstract IReadOnlyList<SqlStatement> AddColumn(Table source, Column column, TableConstraint? @default, string table);

    /// <param name="old">目標目前的欄位；目標沒有這個 table 或欄位時為 null。</param>
    protected abstract IReadOnlyList<SqlStatement> ModifyColumn(Table source, Column column, Column? old, string table);

    /// <summary>需手動處理的 column 修改：回傳可以直接執行的語句，其餘以 <see cref="Comment"/> 寫成註解。</summary>
    protected abstract IReadOnlyList<SqlStatement> ManualColumn(ManualColumnChange change);

    protected abstract SqlStatement AddPrimaryKey(PrimaryKey key, string table);

    protected abstract SqlStatement DropPrimaryKey(PrimaryKey key, string table);

    protected abstract SqlStatement CreateIndex(TableIndex index, string table);

    protected abstract SqlStatement DropIndex(TableIndex index, string table);

    protected abstract SqlStatement AddForeignKey(ForeignKey key, string table);

    protected abstract SqlStatement DropForeignKey(ForeignKey key, string table);

    protected abstract SqlStatement AddConstraint(TableConstraint constraint, string table);

    protected abstract SqlStatement DropConstraint(TableConstraint constraint, string table);

    /// <summary>項目的語句已寫在另一個項目時，回傳說明；否則為 null。</summary>
    protected virtual string? MergedInto(SchemaDifference d) => null;

    /// <summary>table 以外的物件的語句。</summary>
    protected abstract IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d);

    /// <param name="b">基準的 table；基準沒有時為 null。</param>
    /// <param name="t">目標的 table；目標沒有時為 null。</param>
    protected virtual IReadOnlyList<SqlStatement> ConstraintSql(SchemaDifference d, Table? b, Table? t, string table) =>
        Replace(d, () => AddConstraint(FindConstraint(b!, d)!, table), () => DropConstraint(FindConstraint(t!, d)!, table));

    /// <summary>加到目前項目的警告。</summary>
    protected void Warn(string warning) => _warnings.Add(warning);

    /// <summary>加到目前項目的註解；有多行時每一行各自成為一行註解。</summary>
    protected void Comment(string text) => _comments.AddRange(text.ReplaceLineEndings("\n").Split('\n'));

    /// <summary>要刪除並重建的 column：語句都寫成註解，由使用者確認後取消註解再執行（ADR 0001、0008）。</summary>
    protected void CommentRebuild(ManualColumnChange change, IReadOnlyList<string> statements)
    {
        var users = UsersOf(change.Target, change.Old.Name);
        if (users.Count > 0)
        {
            Comment($"以下項目使用這個欄位，要先移除，重建欄位後再加回來：{string.Join("、", users)}");
        }

        if (change.Column.Computed is null && !change.Column.IsNullable)
        {
            Comment("新欄位是 NOT NULL，table 已有資料時要先建立成 NULL，填入資料後再改成 NOT NULL");
        }

        Comment($"確認後取消以下 {statements.Sum(s => s.ReplaceLineEndings("\n").Split('\n').Length)} 行的註解再執行");
        foreach (var statement in statements)
        {
            Comment(statement);
        }
    }

    private List<string> UsersOf(Table table, string column)
    {
        bool Uses(IEnumerable<string> columns) => columns.Contains(column, Names);
        return (table.PrimaryKey is { } pk && Uses(pk.Columns) ? [pk.Name] : Enumerable.Empty<string>())
            .Concat(table.ForeignKeys.Where(f => Uses(f.Columns)).Select(f => f.Name))
            .Concat(table.Indexes.Where(i => Uses(i.Columns) || Uses(i.IncludedColumns)).Select(i => i.Name))
            .Concat(table.Constraints.Where(c => Uses(c.Columns) && (kind != DatabaseKind.Oracle || c.Kind != ConstraintKind.Default)).Select(c => c.Name))
            .ToList();
    }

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
        _comments.Clear();
        if (IsAddedDefault(d) && DefaultMergedIntoColumn(d) is { } column)
        {
            return new ItemSql(d, [], [], $"已併入新增欄位 {column} 的語句");
        }

        if (MergedInto(d) is { } merged)
        {
            return new ItemSql(d, [], [], merged);
        }

        var statements = d.ObjectKind == SchemaObjectKind.Table ? TableSql(d) : ProgramSql(d);
        return new ItemSql(d, statements, _warnings.ToList(), Comments: _comments.ToList());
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
        if (d.Kind == DifferenceKind.Added)
        {
            return AddColumn(b, column, CollectedDefault(d.ObjectName, column.Name), table);
        }

        var old = t?.Columns.FirstOrDefault(c => Names.Equals(c.Name, column.Name));
        return d.ManualReason is not null
            ? ManualColumn(new ManualColumnChange(b, column, t!, old!, table, d.Part))
            : ModifyColumn(b, column, old, table);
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
        return _items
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
        var added = _items.Any(i => i is { ObjectKind: SchemaObjectKind.Table, ChildKind: SchemaChildKind.Column, Kind: DifferenceKind.Added }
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

/// <summary>需手動處理的 column 修改；<paramref name="Part"/> 為 null 時包含整個 column 的差異。</summary>
/// <param name="TableSql">table 名稱在語句中的寫法。</param>
public sealed record ManualColumnChange(
    Table Source, Column Column, Table Target, Column Old, string TableSql, ColumnPart? Part);
