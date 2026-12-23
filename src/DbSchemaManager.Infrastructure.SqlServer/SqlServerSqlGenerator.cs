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
    {
        private readonly bool _cross = baseSchema.Kind != DatabaseKind.SqlServer;
        private readonly List<string> _warnings = [];

        private StringComparer Names => _cross ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        public IReadOnlyList<ItemSql> Generate() => items.Select(One).ToList();

        private ItemSql One(SchemaDifference d)
        {
            if (d.Restriction != DifferenceRestriction.None)
            {
                throw new InvalidOperationException($"{d.ObjectName} {d.ChildName}：這個差異不能產生 SQL（{d.Restriction}）");
            }

            _warnings.Clear();
            if (d.ObjectKind == SchemaObjectKind.Table && d.ChildKind is SchemaChildKind.Constraint
                && d.ConstraintType == ConstraintKind.Default && d.Kind == DifferenceKind.Added
                && DefaultMergedIntoColumn(d) is { } column)
            {
                return new ItemSql(d, [], [], $"已併入新增欄位 {column} 的語句");
            }

            var statements = d.ObjectKind == SchemaObjectKind.Table ? TableSql(d) : ProgramSql(d);
            return new ItemSql(
                d,
                statements.Select(s => new SqlStatement(s, CanRunInTransaction(s))).ToList(),
                _warnings.ToList());
        }

        // ---------- table ----------

        private IReadOnlyList<string> TableSql(SchemaDifference d)
        {
            var b = FindTable(baseSchema, d.ObjectName);
            var t = FindTable(targetSchema, d.ObjectName);
            var name = ObjectName(t?.Name ?? d.ObjectName);

            switch (d.ChildKind)
            {
                case null when d.Kind == DifferenceKind.Added:
                    return CreateTable(b!, ObjectName(d.ObjectName));
                case null:
                    // 「修改」的 table 本身沒有語句，差異在子項；刪除 table 已在 One 擋下
                    return [];
                case SchemaChildKind.Column:
                    return ColumnSql(d, b!, t, name);
                case SchemaChildKind.PrimaryKey:
                    return Replace(d, name,
                        () => $"ALTER TABLE {name} ADD CONSTRAINT {Quote(b!.PrimaryKey!.Name)} PRIMARY KEY ({ColumnList(b.PrimaryKey.Columns)});",
                        () => $"ALTER TABLE {name} DROP CONSTRAINT {Quote(t!.PrimaryKey!.Name)};");
                case SchemaChildKind.Index:
                    return Replace(d, name,
                        () => CreateIndex(b!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)), name),
                        () => $"DROP INDEX {Quote(t!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)).Name)} ON {name};");
                case SchemaChildKind.ForeignKey:
                    return Replace(d, name,
                        () => AddForeignKey(b!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName)), name),
                        () => DropConstraint(name, t!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName)).Name));
                case SchemaChildKind.Constraint:
                    return Replace(d, name,
                        () => AddConstraint(FindConstraint(b!, d)!, name),
                        () => DropConstraint(name, FindConstraint(t!, d)!.Name));
                default:
                    throw new InvalidOperationException($"不支援的子項：{d.ChildKind}");
            }
        }

        /// <summary>新增只建立基準的；刪除只移除目標的；修改先移除目標的再建立基準的。</summary>
        private static IReadOnlyList<string> Replace(SchemaDifference d, string table, Func<string> add, Func<string> drop) => d.Kind switch
        {
            DifferenceKind.Added => [add()],
            DifferenceKind.Removed => [drop()],
            _ => [drop(), add()],
        };

        private IReadOnlyList<string> ColumnSql(SchemaDifference d, Table b, Table? t, string table)
        {
            var column = b.Columns.First(c => Names.Equals(c.Name, d.ChildName));
            if (d.Kind == DifferenceKind.Added)
            {
                var sql = $"ALTER TABLE {table} ADD {ColumnDefinition(b, column, CollectedDefault(d.ObjectName, column.Name))};";
                return [sql, .. DescriptionSql(table, column.Name, column.Description, null)];
            }

            // 跨 DB 時名稱不分大小寫配對，用目標的欄位名稱
            var old = t?.Columns.FirstOrDefault(c => Names.Equals(c.Name, column.Name));
            var name = old?.Name ?? column.Name;
            var description = DescriptionSql(table, name, column.Description, old?.Description);
            return old is not null && SchemaComparer.SameDefinition(column, old, baseSchema.Kind != targetSchema.Kind)
                ? description
                : [$"ALTER TABLE {table} ALTER COLUMN {Quote(name)} {TypeOf(b, column)} {Nullability(column)};", .. description];
        }

        /// <summary>把欄位的 extended property <c>MS_Description</c> 從 <paramref name="old"/> 改成 <paramref name="description"/>；相同時沒有語句。</summary>
        private static IReadOnlyList<string> DescriptionSql(string table, string column, string? description, string? old)
        {
            if (description == old)
            {
                return [];
            }

            var action = description is null ? "drop" : old is null ? "add" : "update";
            var value = description is null ? "" : $"@value = {Literal(description)}, ";
            return
            [
                $"{DescriptionPrefix}{action}extendedproperty @name = N'MS_Description', {value}" +
                $"@level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = {Literal(Unquote(table))}, " +
                $"@level2type = N'COLUMN', @level2name = {Literal(column)};",
            ];
        }

        private IReadOnlyList<string> CreateTable(Table table, string name)
        {
            var lines = new List<string>();
            foreach (var column in table.Columns)
            {
                var @default = table.Constraints.FirstOrDefault(c =>
                    c.Kind == ConstraintKind.Default && c.Columns.Count == 1 && Names.Equals(c.Columns[0], column.Name));
                lines.Add(ColumnDefinition(table, column, @default));
            }

            if (table.PrimaryKey is { } pk)
            {
                lines.Add($"CONSTRAINT {Quote(pk.Name)} PRIMARY KEY ({ColumnList(pk.Columns)})");
            }

            foreach (var c in table.Constraints.Where(c => c.Kind != ConstraintKind.Default))
            {
                lines.Add($"CONSTRAINT {Quote(c.Name)} {ConstraintBody(c)}");
            }

            var create = new StringBuilder($"CREATE TABLE {name} (\n");
            create.Append(string.Join(",\n", lines.Select(l => "    " + l)));
            create.Append("\n);");

            var result = new List<string> { create.ToString() };
            result.AddRange(table.Indexes.Select(i => CreateIndex(i, name)));
            result.AddRange(table.ForeignKeys.Select(f => AddForeignKey(f, name)));
            result.AddRange(table.Columns.SelectMany(c => DescriptionSql(name, c.Name, c.Description, null)));
            return result;
        }

        private string ColumnDefinition(Table table, Column column, TableConstraint? @default)
        {
            var sql = $"{Quote(column.Name)} {TypeOf(table, column)} {Nullability(column)}";
            return @default is null ? sql : $"{sql} CONSTRAINT {Quote(@default.Name)} DEFAULT {@default.Expression}";
        }

        private static string Nullability(Column column) => column.IsNullable ? "NULL" : "NOT NULL";

        private static string CreateIndex(TableIndex index, string table) =>
            $"CREATE {(index.IsUnique ? "UNIQUE " : "")}INDEX {Quote(index.Name)} ON {table} ({ColumnList(index.Columns)});";

        private string AddForeignKey(ForeignKey f, string table) =>
            $"ALTER TABLE {table} ADD CONSTRAINT {Quote(f.Name)} FOREIGN KEY ({ColumnList(f.Columns)}) " +
            $"REFERENCES {ObjectName(ReferencedName(f.ReferencedTable))} ({ColumnList(f.ReferencedColumns)});";

        private static string DropConstraint(string table, string name) => $"ALTER TABLE {table} DROP CONSTRAINT {Quote(name)};";

        private static string AddConstraint(TableConstraint c, string table) => c.Kind == ConstraintKind.Default
            ? $"ALTER TABLE {table} ADD CONSTRAINT {Quote(c.Name)} DEFAULT {c.Expression} FOR {Quote(c.Columns[0])};"
            : $"ALTER TABLE {table} ADD CONSTRAINT {Quote(c.Name)} {ConstraintBody(c)};";

        private static string ConstraintBody(TableConstraint c) => c.Kind switch
        {
            ConstraintKind.Unique => $"UNIQUE ({ColumnList(c.Columns)})",
            ConstraintKind.Check => $"CHECK ({c.Expression})",
            _ => throw new InvalidOperationException("default constraint 寫在欄位定義"),
        };

        private TableConstraint? FindConstraint(Table table, SchemaDifference d) =>
            table.Constraints.FirstOrDefault(c => c.Kind == d.ConstraintType && Names.Equals(c.Name, d.ChildName));

        /// <summary>同一批也收集了這個 column 的 default constraint：寫進 ADD 欄位的語句。</summary>
        private TableConstraint? CollectedDefault(string tableName, string column)
        {
            var b = FindTable(baseSchema, tableName);
            return items
                .Where(i => i.ObjectKind == SchemaObjectKind.Table && Names.Equals(i.ObjectName, tableName)
                    && i.ChildKind == SchemaChildKind.Constraint && i.ConstraintType == ConstraintKind.Default
                    && i.Kind == DifferenceKind.Added)
                .Select(i => b is null ? null : FindConstraint(b, i))
                .FirstOrDefault(c => c is not null && c.Columns.Count == 1 && Names.Equals(c.Columns[0], column));
        }

        private string? DefaultMergedIntoColumn(SchemaDifference d)
        {
            var b = FindTable(baseSchema, d.ObjectName);
            var constraint = b is null ? null : FindConstraint(b, d);
            if (constraint is null || constraint.Columns.Count != 1)
            {
                return null;
            }

            var column = constraint.Columns[0];
            var added = items.Any(i => i.ObjectKind == SchemaObjectKind.Table && Names.Equals(i.ObjectName, d.ObjectName)
                && i.ChildKind == SchemaChildKind.Column && i.Kind == DifferenceKind.Added && Names.Equals(i.ChildName, column));
            return added ? column : null;
        }

        private string ReferencedName(string name)
        {
            if (!_cross)
            {
                return name;
            }

            return FindTable(targetSchema, name)?.Name ?? name;
        }

        private Table? FindTable(DatabaseSchema schema, string name)
        {
            var exact = schema.Tables.FirstOrDefault(t => Names.Equals(t.Name, name));
            if (exact is not null || !_cross)
            {
                return exact;
            }

            var bare = Unqualified(name);
            return schema.Tables.FirstOrDefault(t => Names.Equals(Unqualified(t.Name), bare));
        }

        // ---------- 型別 ----------

        private string TypeOf(Table table, Column column)
        {
            var type = column.DataType;
            if (!_cross || type.Type == GenericType.Other)
            {
                if (_cross)
                {
                    _warnings.Add($"{table.Name}.{column.Name}：型別 {type.DbType} 無法換算，照原始型別輸出，請手動確認");
                }

                return NativeType(type);
            }

            if (type.Type is GenericType.Time or GenericType.DateTime or GenericType.DateTimeOffset)
            {
                _warnings.Add($"{table.Name}.{column.Name}：{type.DbType} 換算成 SQL Server 的型別，時間精度可能改變");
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

        private IReadOnlyList<string> ProgramSql(SchemaDifference d)
        {
            if (d.Kind == DifferenceKind.Removed)
            {
                return [$"DROP {Keyword(d.ObjectKind)} {ObjectName(d.ObjectName)};"];
            }

            var definition = d.BaseText!.Trim();
            if (_cross || d.Kind == DifferenceKind.Added)
            {
                return [definition];
            }

            // type 不能 ALTER：先 DROP 再 CREATE
            if (d.ObjectKind == SchemaObjectKind.Type)
            {
                return [$"DROP TYPE {ObjectName(d.ObjectName)};", definition];
            }

            return [LeadingCreate().Replace(definition, "${lead}CREATE OR ALTER", 1)];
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
    private static string ObjectName(string name) => Quote(Unqualified(name));

    private static string Unqualified(string name) => name[(name.LastIndexOf('.') + 1)..];
}
