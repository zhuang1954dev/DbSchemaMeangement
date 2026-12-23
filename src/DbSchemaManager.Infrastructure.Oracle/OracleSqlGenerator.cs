using System.Text;
using System.Text.RegularExpressions;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Infrastructure.Oracle;

/// <summary>
/// 產生 Oracle 的更新語句，每條語句附上依目標目前結構產生的還原語句（ADR 0002）。
/// 更新語句不產生 DROP TABLE、TRUNCATE TABLE、DROP COLUMN；還原語句的 DROP TABLE、DROP COLUMN
/// 只用於撤銷本次新建的 table、column（ADR 0001）。語句不含結尾的 <c>;</c>，可直接以 OracleCommand 執行。
/// </summary>
public sealed partial class OracleSqlGenerator : ISqlGenerator
{
    public DatabaseKind Kind => DatabaseKind.Oracle;

    public IReadOnlyList<ItemSql> Generate(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema) =>
        new Run(items, baseSchema, targetSchema).Generate();

    /// <summary>一般 DDL 以 <c>;</c> 結尾；PL/SQL（程式物件、type）以單獨一行的 <c>/</c> 結尾，SQL*Plus、SQL Developer 都能執行。</summary>
    public string Script(IEnumerable<SqlStatement> statements) =>
        string.Concat(statements.Select(s => IsPlSql(s.Text) ? s.Text.TrimEnd() + "\n/\n" : s.Text.TrimEnd() + ";\n"));

    private static bool IsPlSql(string text) => PlSql().IsMatch(text);

    [GeneratedRegex(@"^\s*CREATE\s+(OR\s+REPLACE\s+)?(EDITIONABLE\s+|NONEDITIONABLE\s+)?(PROCEDURE|FUNCTION|TRIGGER|TYPE|PACKAGE)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex PlSql();

    private sealed class Run(IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema)
    {
        private readonly bool _cross = baseSchema.Kind != DatabaseKind.Oracle;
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
            if (d is { ObjectKind: SchemaObjectKind.Table, ChildKind: SchemaChildKind.Constraint, ConstraintType: ConstraintKind.Default, Kind: DifferenceKind.Added }
                && DefaultMergedIntoColumn(d) is { } column)
            {
                return new ItemSql(d, [], [], $"已併入新增欄位 {column} 的語句");
            }

            var statements = d.ObjectKind == SchemaObjectKind.Table ? TableSql(d) : ProgramSql(d);
            return new ItemSql(d, statements, _warnings.ToList());
        }

        // ---------- table ----------

        private IReadOnlyList<SqlStatement> TableSql(SchemaDifference d)
        {
            var b = FindTable(baseSchema, d.ObjectName);
            var t = FindTable(targetSchema, d.ObjectName);
            var name = TableName(t?.Name ?? d.ObjectName);

            switch (d.ChildKind)
            {
                case null when d.Kind == DifferenceKind.Added:
                    return CreateTable(b!, TableName(d.ObjectName));
                case null:
                    return [];
                case SchemaChildKind.Column:
                    return ColumnSql(d, b!, t, name);
                case SchemaChildKind.PrimaryKey:
                    return Replace(d,
                        () => AddConstraint(name, b!.PrimaryKey!.Name, $"PRIMARY KEY ({ColumnList(b.PrimaryKey.Columns)})"),
                        () => DropConstraint(name, t!.PrimaryKey!.Name, $"PRIMARY KEY ({ColumnList(t.PrimaryKey.Columns)})"));
                case SchemaChildKind.Index:
                    return Replace(d,
                        () => CreateIndex(b!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)), name),
                        () => DropIndex(t!.Indexes.First(i => Names.Equals(i.Name, d.ChildName)), name));
                case SchemaChildKind.ForeignKey:
                    return Replace(d,
                        () => AddConstraint(name, d.ChildName!, ForeignKeyBody(b!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName)))),
                        () =>
                        {
                            var f = t!.ForeignKeys.First(f => Names.Equals(f.Name, d.ChildName));
                            return DropConstraint(name, f.Name, ForeignKeyBody(f));
                        });
                case SchemaChildKind.Constraint when d.ConstraintType == ConstraintKind.Default:
                    return [DefaultSql(d, b, t, name)];
                case SchemaChildKind.Constraint:
                    return Replace(d,
                        () =>
                        {
                            var c = FindConstraint(b!, d)!;
                            return AddConstraint(name, c.Name, ConstraintBody(c));
                        },
                        () =>
                        {
                            var c = FindConstraint(t!, d)!;
                            return DropConstraint(name, c.Name, ConstraintBody(c));
                        });
                default:
                    throw new InvalidOperationException($"不支援的子項：{d.ChildKind}");
            }
        }

        private static IReadOnlyList<SqlStatement> Replace(SchemaDifference d, Func<SqlStatement> add, Func<SqlStatement> drop) => d.Kind switch
        {
            DifferenceKind.Added => [add()],
            DifferenceKind.Removed => [drop()],
            _ => [drop(), add()],
        };

        private IReadOnlyList<SqlStatement> ColumnSql(SchemaDifference d, Table b, Table? t, string table)
        {
            var column = b.Columns.First(c => Names.Equals(c.Name, d.ChildName));
            if (d.Kind == DifferenceKind.Added)
            {
                var @default = CollectedDefault(d.ObjectName, column.Name);
                return
                [
                    new SqlStatement(
                        $"ALTER TABLE {table} ADD ({ColumnDefinition(b, column, @default?.Expression)})",
                        Restore: [$"ALTER TABLE {table} DROP COLUMN {Name(column.Name)}"]),
                    .. NewDescriptionSql(table, column),
                ];
            }

            var old = t!.Columns.First(c => Names.Equals(c.Name, column.Name));
            var name = Name(old.Name);
            IReadOnlyList<SqlStatement> description = column.Description == old.Description
                ? []
                : [new SqlStatement(DescriptionSql(table, name, column.Description), Restore: [DescriptionSql(table, name, old.Description)])];
            if (SchemaComparer.SameDefinition(column, old, baseSchema.Kind != targetSchema.Kind))
            {
                return description;
            }

            var nullChanged = old.IsNullable != column.IsNullable;
            var forward = $"{name} {TypeOf(b, column)}" + (nullChanged ? " " + Nullability(column) : "");
            var back = $"{name} {NativeType(old.DataType)}" + (nullChanged ? " " + Nullability(old) : "");
            return [new SqlStatement($"ALTER TABLE {table} MODIFY ({forward})", Restore: [$"ALTER TABLE {table} MODIFY ({back})"]), .. description];
        }

        /// <summary>新建欄位的描述；還原時欄位或 table 會被 DROP，不需要還原語句。</summary>
        private IReadOnlyList<SqlStatement> NewDescriptionSql(string table, Column column) =>
            column.Description is null ? [] : [new SqlStatement(DescriptionSql(table, Name(column.Name), column.Description))];

        /// <summary>Oracle 以空字串清除欄位描述。</summary>
        private static string DescriptionSql(string table, string column, string? description) =>
            $"COMMENT ON COLUMN {table}.{column} IS '{description?.Replace("'", "''")}'";

        /// <summary>Oracle 的 default 是欄位的屬性：新增、修改都用 MODIFY；移除時設成 DEFAULT NULL。</summary>
        private SqlStatement DefaultSql(SchemaDifference d, Table? b, Table? t, string table)
        {
            var column = (FindConstraint(b ?? t!, d) ?? FindConstraint(t ?? b!, d))!.Columns[0];
            var name = Name(t?.Columns.FirstOrDefault(c => Names.Equals(c.Name, column))?.Name ?? column);
            var newDefault = d.Kind == DifferenceKind.Removed ? "NULL" : FindConstraint(b!, d)!.Expression;
            var oldDefault = d.Kind == DifferenceKind.Added ? "NULL" : FindConstraint(t!, d)!.Expression;
            return new SqlStatement(
                $"ALTER TABLE {table} MODIFY ({name} DEFAULT {newDefault})",
                Restore: [$"ALTER TABLE {table} MODIFY ({name} DEFAULT {oldDefault})"]);
        }

        private IReadOnlyList<SqlStatement> CreateTable(Table table, string name)
        {
            var lines = new List<string>();
            foreach (var column in table.Columns)
            {
                var @default = table.Constraints.FirstOrDefault(c =>
                    c.Kind == ConstraintKind.Default && c.Columns.Count == 1 && Names.Equals(c.Columns[0], column.Name));
                lines.Add(ColumnDefinition(table, column, @default?.Expression));
            }

            if (table.PrimaryKey is { } pk)
            {
                lines.Add($"CONSTRAINT {Name(pk.Name)} PRIMARY KEY ({ColumnList(pk.Columns)})");
            }

            foreach (var c in table.Constraints.Where(c => c.Kind != ConstraintKind.Default))
            {
                lines.Add($"CONSTRAINT {Name(c.Name)} {ConstraintBody(c)}");
            }

            var create = new StringBuilder($"CREATE TABLE {name} (\n");
            create.Append(string.Join(",\n", lines.Select(l => "    " + l)));
            create.Append("\n)");

            var result = new List<SqlStatement> { new(create.ToString(), Restore: [$"DROP TABLE {name} PURGE"]) };
            result.AddRange(table.Indexes.Select(i => CreateIndex(i, name)));
            result.AddRange(table.ForeignKeys.Select(f => AddConstraint(name, f.Name, ForeignKeyBody(f))));
            result.AddRange(table.Columns.SelectMany(c => NewDescriptionSql(name, c)));
            return result;
        }

        /// <summary>Oracle 的順序是 <c>型別 DEFAULT 值 NOT NULL</c>。</summary>
        private string ColumnDefinition(Table table, Column column, string? @default) =>
            $"{Name(column.Name)} {TypeOf(table, column)}{(@default is null ? "" : " DEFAULT " + @default)} {Nullability(column)}";

        private static string Nullability(Column column) => column.IsNullable ? "NULL" : "NOT NULL";

        private SqlStatement CreateIndex(TableIndex index, string table) => new(
            $"CREATE {(index.IsUnique ? "UNIQUE " : "")}INDEX {Name(index.Name)} ON {table} ({ColumnList(index.Columns)})",
            Restore: [$"DROP INDEX {Name(index.Name)}"]);

        private SqlStatement DropIndex(TableIndex index, string table) => new(
            $"DROP INDEX {Name(index.Name)}",
            Restore: [$"CREATE {(index.IsUnique ? "UNIQUE " : "")}INDEX {Name(index.Name)} ON {table} ({ColumnList(index.Columns)})"]);

        private SqlStatement AddConstraint(string table, string name, string body) => new(
            $"ALTER TABLE {table} ADD CONSTRAINT {Name(name)} {body}",
            Restore: [$"ALTER TABLE {table} DROP CONSTRAINT {Name(name)}"]);

        private SqlStatement DropConstraint(string table, string name, string body) => new(
            $"ALTER TABLE {table} DROP CONSTRAINT {Name(name)}",
            Restore: [$"ALTER TABLE {table} ADD CONSTRAINT {Name(name)} {body}"]);

        private string ForeignKeyBody(ForeignKey f) =>
            $"FOREIGN KEY ({ColumnList(f.Columns)}) REFERENCES {TableName(ReferencedName(f.ReferencedTable))} ({ColumnList(f.ReferencedColumns)})";

        private string ConstraintBody(TableConstraint c) => c.Kind switch
        {
            ConstraintKind.Unique => $"UNIQUE ({ColumnList(c.Columns)})",
            ConstraintKind.Check => $"CHECK ({c.Expression})",
            _ => throw new InvalidOperationException("default 寫在欄位定義"),
        };

        private TableConstraint? FindConstraint(Table table, SchemaDifference d) =>
            table.Constraints.FirstOrDefault(c => c.Kind == d.ConstraintType && Names.Equals(c.Name, d.ChildName));

        private TableConstraint? CollectedDefault(string tableName, string column)
        {
            var b = FindTable(baseSchema, tableName);
            return items
                .Where(i => i is { ObjectKind: SchemaObjectKind.Table, ChildKind: SchemaChildKind.Constraint, ConstraintType: ConstraintKind.Default, Kind: DifferenceKind.Added }
                    && Names.Equals(i.ObjectName, tableName))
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
            var added = items.Any(i => i is { ObjectKind: SchemaObjectKind.Table, ChildKind: SchemaChildKind.Column, Kind: DifferenceKind.Added }
                && Names.Equals(i.ObjectName, d.ObjectName) && Names.Equals(i.ChildName, column));
            return added ? column : null;
        }

        private string ReferencedName(string name) => _cross ? FindTable(targetSchema, name)?.Name ?? name : name;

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

        // ---------- 名稱 ----------

        /// <summary>
        /// 同為 Oracle 時名稱照讀到的大小寫加上雙引號；跨 DB 時去掉 schema 前綴、不加引號，由 Oracle 轉成大寫。
        /// </summary>
        private string Name(string name) => _cross ? Unqualified(name) : "\"" + name.Replace("\"", "\"\"") + "\"";

        /// <summary>物件名稱不加 schema（ADR 0006）。</summary>
        private string TableName(string name) => Name(Unqualified(name));

        private string ColumnList(IEnumerable<string> columns) => string.Join(", ", columns.Select(Name));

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
                _warnings.Add($"{table.Name}.{column.Name}：{type.DbType} 換算成 Oracle 的型別，時間精度可能改變");
            }

            return type.Type switch
            {
                GenericType.SmallInt => "NUMBER(5)",
                GenericType.Int => "NUMBER(10)",
                GenericType.BigInt => "NUMBER(19)",
                GenericType.Decimal => type.Precision is { } p ? $"NUMBER({p}, {type.Scale ?? 0})" : "NUMBER",
                GenericType.Float => "BINARY_FLOAT",
                GenericType.Double => "BINARY_DOUBLE",
                GenericType.Boolean => "NUMBER(1)",
                GenericType.String when type.Length is > 4000 or null or <= 0 => type.Unicode == false ? "CLOB" : "NCLOB",
                GenericType.String => type.Unicode == true ? $"NVARCHAR2({type.Length})" : $"VARCHAR2({type.Length} CHAR)",
                GenericType.Text => type.Unicode == true ? "NCLOB" : "CLOB",
                GenericType.Date => "DATE",
                GenericType.Time => "TIMESTAMP",
                GenericType.DateTime => "TIMESTAMP",
                GenericType.DateTimeOffset => "TIMESTAMP WITH TIME ZONE",
                GenericType.Binary => type.Length is { } l and > 0 and <= 2000 ? $"RAW({l})" : "BLOB",
                GenericType.Guid => "RAW(16)",
                GenericType.Json => "CLOB",
                GenericType.Xml => "XMLTYPE",
                _ => NativeType(type),
            };
        }

        /// <summary>Oracle 讀到的型別：字元與 RAW 加長度，NUMBER 加精度；TIMESTAMP(6) 等已含括號的照原樣。</summary>
        private static string NativeType(ColumnType type)
        {
            var name = type.DbType.ToUpperInvariant();
            if (name.Contains('('))
            {
                return name;
            }

            if (name is "VARCHAR2" or "NVARCHAR2" or "CHAR" or "NCHAR" or "VARCHAR" or "RAW" && type.Length is { } l)
            {
                return $"{name}({l})";
            }

            if (name == "NUMBER" && type.Precision is { } p)
            {
                return type.Scale is { } s and not 0 ? $"NUMBER({p}, {s})" : $"NUMBER({p})";
            }

            if (name == "NUMBER" && type.Scale == 0)
            {
                return "NUMBER(*, 0)";
            }

            return name;
        }

        // ---------- 程式物件 ----------

        private IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d)
        {
            var drop = $"DROP {Keyword(d.ObjectKind)} {TableName(d.ObjectName)}";
            var targetDefinition = d.TargetText is null ? [] : Split(d.TargetText);
            if (d.Kind == DifferenceKind.Removed)
            {
                return [new SqlStatement(drop, Restore: targetDefinition)];
            }

            var parts = Split(d.BaseText!);
            if (d.Kind == DifferenceKind.Added)
            {
                // 規格與 body 分兩條；還原時 DROP 一次就會一起移除
                return parts.Select((p, i) => new SqlStatement(p, Restore: i == 0 ? [drop] : [])).ToList();
            }

            return parts.Select((p, i) => new SqlStatement(p, Restore: i == 0 ? targetDefinition : [])).ToList();
        }

        /// <summary>type 的定義為規格與 body，以單獨一行的 <c>/</c> 分隔。</summary>
        private static IReadOnlyList<string> Split(string definition) =>
            definition.Replace("\r\n", "\n").Split("\n/\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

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

    private static string Unqualified(string name) => name[(name.LastIndexOf('.') + 1)..];
}
