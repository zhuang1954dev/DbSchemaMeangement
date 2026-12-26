using System.Text;
using System.Text.RegularExpressions;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Infrastructure.SqlServer;

/// <summary>
/// 產生 SQL Server 的更新語句。不產生 DROP TABLE、TRUNCATE TABLE、DROP COLUMN（ADR 0001）；
/// 修改 key、index、constraint 時先 DROP 目標的再建立基準的。
/// </summary>
public sealed partial class SqlServerSqlGenerator : ISqlGenerator
{
    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema) =>
        new Run(items, baseSchema, targetSchema).Generate();

    /// <summary>每條語句之後加一行 <c>GO</c>：CREATE VIEW 等語句必須是 batch 的第一句。</summary>
    public string Script(IEnumerable<SqlStatement> statements) =>
        string.Concat(statements.Select(s => s.Text.TrimEnd() + "\nGO\n"));

    /// <summary>全文檢索、資料庫層級的語句不能在交易中執行。描述的文字可能含有這些關鍵字，不列入判斷。</summary>
    public static bool CanRunInTransaction(string sql) =>
        sql.StartsWith(DescriptionPrefix, StringComparison.Ordinal) || !NonTransactional().IsMatch(StripComments(sql));

    // EXEC 的參數不能是函式呼叫，先把預設 schema 存進變數（ADR 0007）
    private const string DescriptionPrefix = "DECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_";

    private static string StripComments(string sql) => Comments().Replace(sql, " ");

    [GeneratedRegex(@"\b(CREATE|ALTER|DROP)\s+FULLTEXT\b|\b(CREATE|ALTER|DROP)\s+DATABASE\b|\bBACKUP\b|\bRESTORE\b|\bRECONFIGURE\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex NonTransactional();

    [GeneratedRegex(@"--[^\n]*|/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"^(?<lead>(\s|--[^\n]*\n|/\*.*?\*/)*)CREATE(\s+OR\s+ALTER)?\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LeadingCreate();

    private sealed class Run(IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema)
        : SqlGenerationRun(DatabaseKind.SqlServer, items, baseSchema, targetSchema)
    {
        private static SqlStatement Statement(string sql) => new(sql, CanRunInTransaction(sql));

        // ---------- table ----------

        protected override string TableName(string name) => ObjectName(name);

        protected override IReadOnlyList<SqlStatement> AddColumn(Table source, Column column, TableConstraint? @default, string table) =>
        [
            Statement($"ALTER TABLE {table} ADD {ColumnDefinition(source, column, @default)};"),
            .. DescriptionSql(table, column.Name, column.Description, null),
        ];

        protected override IReadOnlyList<SqlStatement> ModifyColumn(Table source, Column column, Column? old, string table)
        {
            // 跨 DB 時名稱不分大小寫配對，用目標的欄位名稱
            var name = old?.Name ?? column.Name;
            var description = DescriptionSql(table, name, column.Description, old?.Description);
            if (column.Computed is { } computed && old?.Computed is { } oldComputed)
            {
                return computed.IsPersisted == oldComputed.IsPersisted
                    ? description
                    : [Statement($"ALTER TABLE {table} ALTER COLUMN {Quote(name)} {(computed.IsPersisted ? "ADD" : "DROP")} PERSISTED;"), .. description];
            }

            return old is not null && SameDefinition(column, old)
                ? description
                : [Statement($"ALTER TABLE {table} ALTER COLUMN {Quote(name)} {TypeOf(source, column)} {Nullability(column)};"), .. description];
        }

        protected override IReadOnlyList<SqlStatement> ManualColumn(ManualColumnChange change)
        {
            var (source, column, _, old, table, part) = change;
            if (column.Computed is not null || old.Computed is not null)
            {
                CommentRebuild(change,
                [
                    $"ALTER TABLE {table} DROP COLUMN {Quote(old.Name)};",
                    $"ALTER TABLE {table} ADD {ColumnDefinition(source, column with { Name = old.Name }, null)};",
                    .. DescriptionSql(table, old.Name, column.Description, null).Select(s => s.Text),
                ]);
                return [];
            }

            // SQL Server 不能以 ALTER COLUMN 修改 IDENTITY，由 SSMS 產生重建 table 的指令碼
            var steps = new List<string>
            {
                $"在 SSMS 對 {Unquote(table)} 按右鍵，選「設計」",
                column.Identity is { } i
                    ? $"選 {old.Name}，將「識別規格」改為「是」，識別值種子 {i.Seed}、識別值增量 {i.Increment}"
                    : $"選 {old.Name}，將「識別規格」改為「否」",
            };
            if (part is null && !SameDefinition(column, old))
            {
                steps.Add($"將「資料類型」改為 {TypeOf(source, column)}，「允許 Null」改為「{(column.IsNullable ? "是" : "否")}」");
            }

            if (part is null && column.Description != old.Description)
            {
                steps.Add(column.Description is null ? "清除「描述」" : $"將「描述」改為：{column.Description}");
            }

            steps.Add("按右鍵選「產生變更指令碼」，確認內容後再儲存");
            Comment(string.Join("\n", steps.Select((s, n) => $"{n + 1}. {s}")));
            return [];
        }

        /// <summary>把欄位的 extended property <c>MS_Description</c> 從 <paramref name="old"/> 改成 <paramref name="description"/>；相同時沒有語句。</summary>
        private static IReadOnlyList<SqlStatement> DescriptionSql(string table, string column, string? description, string? old)
        {
            if (description == old)
            {
                return [];
            }

            var action = description is null ? "drop" : old is null ? "add" : "update";
            var value = description is null ? "" : $"@value = {Literal(description)}, ";
            return
            [
                Statement(
                    $"{DescriptionPrefix}{action}extendedproperty @name = N'MS_Description', {value}" +
                    $"@level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = {Literal(Unquote(table))}, " +
                    $"@level2type = N'COLUMN', @level2name = {Literal(column)};"),
            ];
        }

        protected override IReadOnlyList<SqlStatement> CreateTable(Table table, string name)
        {
            var lines = new List<string>();
            foreach (var column in table.Columns)
            {
                lines.Add(ColumnDefinition(table, column, DefaultOf(table, column)));
            }

            if (table.PrimaryKey is { } pk)
            {
                lines.Add($"CONSTRAINT {Quote(pk.Name)} {PrimaryKeyBody(pk)}");
            }

            foreach (var c in table.Constraints.Where(c => c.Kind != ConstraintKind.Default))
            {
                lines.Add($"CONSTRAINT {Quote(c.Name)} {ConstraintBody(c)}");
            }

            var create = new StringBuilder($"CREATE TABLE {name} (\n");
            create.Append(string.Join(",\n", lines.Select(l => "    " + l)));
            create.Append("\n);");

            var result = new List<SqlStatement> { Statement(create.ToString()) };
            result.AddRange(table.Indexes.Select(i => CreateIndex(i, name)));
            result.AddRange(table.ForeignKeys.Select(f => AddForeignKey(f, name)));
            result.AddRange(table.Columns.SelectMany(c => DescriptionSql(name, c.Name, c.Description, null)));
            return result;
        }

        private string ColumnDefinition(Table table, Column column, TableConstraint? @default)
        {
            if (column.Computed is { } computed)
            {
                // NOT NULL 只能和 PERSISTED 一起使用
                return $"{Quote(column.Name)} AS {Expression(column.Name, computed)}"
                    + (computed.IsPersisted ? " PERSISTED" + (column.IsNullable ? "" : " NOT NULL") : "");
            }

            var identity = "";
            if (column.Identity is { } i)
            {
                identity = $" IDENTITY({i.Seed}, {i.Increment})";
                if (i.Generation != IdentityGeneration.Always)
                {
                    Comment($"{column.Name}：SQL Server 沒有 GENERATED {SettingText.Of(i.Generation)}，改為一般的 IDENTITY");
                }
            }

            var sql = $"{Quote(column.Name)} {TypeOf(table, column)}{identity} {Nullability(column)}";
            return @default is null ? sql : $"{sql} CONSTRAINT {Quote(@default.Name)} DEFAULT {@default.Expression}";
        }

        private string Expression(string column, ComputedColumn computed)
        {
            if (!Cross)
            {
                return computed.Expression;
            }

            Comment($"{column}：運算式照原始內容輸出，請確認語法可以在 SQL Server 執行");
            return $"({computed.Expression})";
        }

        private static string PrimaryKeyBody(PrimaryKey key) =>
            $"PRIMARY KEY {(key.IsNonClustered ? "NONCLUSTERED " : "")}({ColumnList(key.Columns)})";

        private static string Nullability(Column column) => column.IsNullable ? "NULL" : "NOT NULL";

        protected override SqlStatement AddPrimaryKey(PrimaryKey key, string table) =>
            Statement($"ALTER TABLE {table} ADD CONSTRAINT {Quote(key.Name)} {PrimaryKeyBody(key)};");

        protected override SqlStatement DropPrimaryKey(PrimaryKey key, string table) => DropConstraint(key.Name, table);

        protected override SqlStatement CreateIndex(TableIndex index, string table) =>
            Statement(
                $"CREATE {(index.IsUnique ? "UNIQUE " : "")}{(index.IsClustered ? "CLUSTERED " : "")}INDEX {Quote(index.Name)} ON {table} " +
                $"({string.Join(", ", index.Columns.Select(c => Quote(c) + (index.DescendingColumns.Contains(c) ? " DESC" : "")))})" +
                $"{(index.IncludedColumns.Count == 0 ? "" : $" INCLUDE ({ColumnList(index.IncludedColumns)})")}" +
                $"{(index.Filter is null ? "" : $" WHERE {index.Filter}")};");

        protected override SqlStatement DropIndex(TableIndex index, string table) =>
            Statement($"DROP INDEX {Quote(index.Name)} ON {table};");

        protected override SqlStatement AddForeignKey(ForeignKey key, string table) => Statement(
            $"ALTER TABLE {table} ADD CONSTRAINT {Quote(key.Name)} FOREIGN KEY ({ColumnList(key.Columns)}) " +
            $"REFERENCES {ObjectName(ReferencedName(key.ReferencedTable))} ({ColumnList(key.ReferencedColumns)}){SettingText.Of(key)};");

        protected override SqlStatement DropForeignKey(ForeignKey key, string table) => DropConstraint(key.Name, table);

        protected override SqlStatement AddConstraint(TableConstraint constraint, string table) => Statement(constraint.Kind == ConstraintKind.Default
            ? $"ALTER TABLE {table} ADD CONSTRAINT {Quote(constraint.Name)} DEFAULT {constraint.Expression} FOR {Quote(constraint.Columns[0])};"
            : $"ALTER TABLE {table} ADD CONSTRAINT {Quote(constraint.Name)} {ConstraintBody(constraint)};");

        protected override SqlStatement DropConstraint(TableConstraint constraint, string table) => DropConstraint(constraint.Name, table);

        private static SqlStatement DropConstraint(string name, string table) =>
            Statement($"ALTER TABLE {table} DROP CONSTRAINT {Quote(name)};");

        private static string ConstraintBody(TableConstraint c) => c.Kind switch
        {
            ConstraintKind.Unique => $"UNIQUE ({ColumnList(c.Columns)})",
            ConstraintKind.Check => $"CHECK ({c.Expression})",
            _ => throw new InvalidOperationException("default constraint 寫在欄位定義"),
        };

        // ---------- 型別 ----------

        private string TypeOf(Table table, Column column)
        {
            var type = column.DataType;
            if (!Cross || type.Type == GenericType.Other)
            {
                if (Cross)
                {
                    Warn($"{table.Name}.{column.Name}：型別 {type.DbType} 無法換算，照原始型別輸出，請手動確認");
                }

                return NativeType(type);
            }

            if (type.Type is GenericType.Time or GenericType.DateTime or GenericType.DateTimeOffset)
            {
                Warn($"{table.Name}.{column.Name}：{type.DbType} 換算成 SQL Server 的型別，時間精度可能改變");
            }

            return type.Type switch
            {
                GenericType.SmallInt => "smallint",
                GenericType.Int => "int",
                GenericType.BigInt => "bigint",
                GenericType.Decimal => type.Precision is { } p ? $"decimal({p}, {type.Scale ?? 0})" : "decimal(38, 10)",
                GenericType.Float => "real",
                GenericType.Double => "float",
                GenericType.Boolean => "bit",
                GenericType.String => $"{(type.Unicode == false ? "varchar" : "nvarchar")}({Size(type.Length, 4000)})",
                GenericType.Text => type.Unicode == false ? "varchar(max)" : "nvarchar(max)",
                GenericType.Date => "date",
                GenericType.Time => "time",
                GenericType.DateTime => "datetime2",
                GenericType.DateTimeOffset => "datetimeoffset",
                GenericType.Binary => $"varbinary({Size(type.Length, 8000)})",
                GenericType.Guid => "uniqueidentifier",
                GenericType.Json => "nvarchar(max)",
                GenericType.Xml => "xml",
                _ => NativeType(type),
            };
        }

        private static string Size(int? length, int max) => length is { } l and > 0 && l <= max ? l.ToString() : "max";

        /// <summary>SQL Server 讀到的型別：字串與二進位的長度為 null 時是 max。</summary>
        private static string NativeType(ColumnType type)
        {
            var name = type.DbType.ToLowerInvariant();
            if (name is "char" or "varchar" or "nchar" or "nvarchar" or "binary" or "varbinary")
            {
                return $"{name}({(type.Length is { } l and > 0 ? l.ToString() : "max")})";
            }

            if (name is "decimal" or "numeric" && type.Precision is { } p)
            {
                return $"{name}({p}, {type.Scale ?? 0})";
            }

            return name;
        }

        // ---------- 程式物件 ----------

        protected override IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d)
        {
            if (d.Kind == DifferenceKind.Removed)
            {
                return [Statement($"DROP {Keyword(d.ObjectKind)} {ObjectName(d.ObjectName)};")];
            }

            var definition = d.BaseText!.Trim();
            if (Cross || d.Kind == DifferenceKind.Added)
            {
                return [Statement(definition)];
            }

            // type 不能 ALTER：先 DROP 再 CREATE
            if (d.ObjectKind == SchemaObjectKind.Type)
            {
                return [Statement($"DROP TYPE {ObjectName(d.ObjectName)};"), Statement(definition)];
            }

            return [Statement(LeadingCreate().Replace(definition, "${lead}CREATE OR ALTER", 1))];
        }

        private static string Keyword(SchemaObjectKind kind) => kind switch
        {
            SchemaObjectKind.View => "VIEW",
            SchemaObjectKind.Procedure => "PROCEDURE",
            SchemaObjectKind.Function => "FUNCTION",
            SchemaObjectKind.Trigger => "TRIGGER",
            SchemaObjectKind.Type => "TYPE",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }

    private static string ColumnList(IEnumerable<string> columns) => string.Join(", ", columns.Select(Quote));

    /// <summary><c>Customer</c> → <c>[Customer]</c>。</summary>
    private static string Quote(string name) => "[" + name.Replace("]", "]]") + "]";

    private static string Unquote(string quoted) => quoted[1..^1].Replace("]]", "]");

    private static string Literal(string text) => "N'" + text.Replace("'", "''") + "'";

    /// <summary>物件名稱不加 schema（ADR 0006）：<c>dbo.Customer</c> → <c>[Customer]</c>。</summary>
    private static string ObjectName(string name) => Quote(SchemaNames.Unqualified(name));
}
