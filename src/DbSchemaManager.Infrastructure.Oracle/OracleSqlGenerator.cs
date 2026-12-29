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

    [GeneratedRegex(@"\[([^\]]+)\]")]
    private static partial Regex BracketedName();

    private sealed class Run(IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema)
        : SqlGenerationRun(DatabaseKind.Oracle, items, baseSchema, targetSchema)
    {
        // ---------- table ----------

        protected override IReadOnlyList<SqlStatement> AddColumn(Table source, Column column, TableConstraint? @default, string table) =>
        [
            new SqlStatement(
                $"ALTER TABLE {table} ADD ({ColumnDefinition(source, column, @default?.Expression)})",
                Restore: [$"ALTER TABLE {table} DROP COLUMN {Name(column.Name)}"]),
            .. NewDescriptionSql(table, column),
        ];

        protected override IReadOnlyList<SqlStatement> ModifyColumn(Table source, Column column, Column? old, string table)
        {
            var name = Name(old!.Name);
            IReadOnlyList<SqlStatement> description = column.Description == old.Description
                ? []
                : [new SqlStatement(DescriptionSql(table, name, column.Description), Restore: [DescriptionSql(table, name, old.Description)])];
            if (SameDefinition(column, old))
            {
                return description;
            }

            var nullChanged = old.IsNullable != column.IsNullable;
            var forward = $"{name} {TypeOf(source, column)}" + (nullChanged ? " " + Nullability(column) : "");
            var back = $"{name} {NativeType(old.DataType)}" + (nullChanged ? " " + Nullability(old) : "");
            return [new SqlStatement($"ALTER TABLE {table} MODIFY ({forward})", Restore: [$"ALTER TABLE {table} MODIFY ({back})"]), .. description];
        }

        protected override IReadOnlyList<SqlStatement> ManualColumn(ManualColumnChange change)
        {
            var (source, column, _, old, table, part) = change;
            var name = Name(old.Name);
            var renamed = column with { Name = old.Name };
            if (column.Computed is null != old.Computed is null)
            {
                CommentRebuild(change,
                [
                    $"ALTER TABLE {table} DROP COLUMN {name};",
                    $"ALTER TABLE {table} ADD ({ColumnDefinition(source, renamed, null)});",
                    .. NewDescriptionSql(table, renamed).Select(s => s.Text + ";"),
                ]);
                return [];
            }

            if (column.Computed is not null)
            {
                var nullable = old.IsNullable == column.IsNullable ? "" : " " + Nullability(column);
                return
                [
                    new SqlStatement($"ALTER TABLE {table} MODIFY ({name} {TypeOf(source, column)} {VirtualBody(column)}{nullable})"),
                    .. part is null && column.Description != old.Description
                        ? [new SqlStatement(DescriptionSql(table, name, column.Description))]
                        : Array.Empty<SqlStatement>(),
                ];
            }

            if (column.Identity is not { } identity)
            {
                // DROP IDENTITY 會一併移除 NOT NULL；primary key 的欄位維持 NOT NULL
                var isKey = change.Target.PrimaryKey?.Columns.Contains(old.Name) == true;
                return
                [
                    new SqlStatement($"ALTER TABLE {table} MODIFY ({name} DROP IDENTITY)"),
                    .. part is null
                        ? ModifyColumn(source, column, old with { IsNullable = column.IsNullable }, table)
                        : [],
                    .. column.IsNullable || isKey
                        ? Array.Empty<SqlStatement>()
                        : [new SqlStatement($"ALTER TABLE {table} MODIFY ({name} NOT NULL)")],
                ];
            }

            // 拆成兩項時，型別與描述由另一項處理
            return
            [
                .. part is null ? ModifyColumn(source, column, old, table) : [],
                .. IdentitySql(identity, old.Identity, name, table),
            ];
        }

        private IReadOnlyList<SqlStatement> IdentitySql(Identity identity, Identity? old, string name, string table)
        {
            if (old is null)
            {
                Comment("Oracle 不能把一般欄位改成 IDENTITY（ORA-30673），請重建 table：");
                Comment($"1. 建立結構相同的新 table，{name} 使用 {IdentityBody(identity, identity.Seed)}");
                Comment("2. 複製資料，並把 IDENTITY 的下一個號碼調整到現有資料之後");
                Comment("3. 移除原本的 table，把新 table 改成原本的名稱，再重建 key、index、trigger 與權限");
                return [];
            }

            if (identity.Seed != old.Seed && !SchemaComparer.IgnoresIdentityStart(BaseSchema.Kind, TargetSchema.Kind))
            {
                Comment($"修改起始值會從 {identity.Seed} 重新編號，可能與現有資料重複");
                Comment("確認後取消以下 1 行的註解再執行");
                Comment($"ALTER TABLE {table} MODIFY ({name} {IdentityBody(identity, identity.Seed)});");
                return [];
            }

            return [new SqlStatement($"ALTER TABLE {table} MODIFY ({name} {IdentityBody(identity, null)})")];
        }

        /// <param name="start">null 時不寫 <c>START WITH</c>，保留目前的號碼。</param>
        private static string IdentityBody(Identity identity, decimal? start) =>
            $"GENERATED {SettingText.Of(identity.Generation)} AS IDENTITY " +
            $"({(start is { } s ? $"START WITH {s} " : "")}INCREMENT BY {identity.Increment})";

        private string VirtualBody(Column column)
        {
            var expression = column.Computed!.Expression;
            if (Cross)
            {
                Comment($"{column.Name}：運算式照原始內容輸出，請確認語法可以在 Oracle 執行");
                // 跨 DB 的名稱不加引號：[Qty] → Qty
                expression = BracketedName().Replace(expression, "$1");
            }

            return $"GENERATED ALWAYS AS ({expression}) VIRTUAL";
        }

        /// <summary>新建欄位的描述；還原時欄位或 table 會被 DROP，不需要還原語句。</summary>
        private IReadOnlyList<SqlStatement> NewDescriptionSql(string table, Column column) =>
            column.Description is null ? [] : [new SqlStatement(DescriptionSql(table, Name(column.Name), column.Description))];

        /// <summary>Oracle 以空字串清除欄位描述。</summary>
        private static string DescriptionSql(string table, string column, string? description) =>
            $"COMMENT ON COLUMN {table}.{column} IS '{description?.Replace("'", "''")}'";

        protected override IReadOnlyList<SqlStatement> ConstraintSql(SchemaDifference d, Table? b, Table? t, string table) =>
            d.ConstraintType == ConstraintKind.Default ? [DefaultSql(d, b, t, table)] : base.ConstraintSql(d, b, t, table);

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

        protected override IReadOnlyList<SqlStatement> CreateTable(Table table, string name)
        {
            var lines = new List<string>();
            foreach (var column in table.Columns)
            {
                lines.Add(ColumnDefinition(table, column, DefaultOf(table, column)?.Expression));
            }

            if (table.PrimaryKey is { } pk)
            {
                lines.Add($"CONSTRAINT {Name(pk.Name)} {PrimaryKeyBody(pk)}");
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
            result.AddRange(table.ForeignKeys.Select(f => AddForeignKey(f, name)));
            result.AddRange(table.Columns.SelectMany(c => NewDescriptionSql(name, c)));
            return result;
        }

        /// <summary>Oracle 的順序是 <c>型別 DEFAULT 值 NOT NULL</c>；IDENTITY 與 virtual column 不能寫 <c>NULL</c>。</summary>
        private string ColumnDefinition(Table table, Column column, string? @default) =>
            column.Identity is { } identity
                ? $"{Name(column.Name)} {TypeOf(table, column)} {IdentityBody(identity, identity.Seed)} NOT NULL"
            : column.Computed is not null
                ? $"{Name(column.Name)} {TypeOf(table, column)} {VirtualBody(column)}{(column.IsNullable ? "" : " NOT NULL")}"
            : $"{Name(column.Name)} {TypeOf(table, column)}{(@default is null ? "" : " DEFAULT " + @default)} {Nullability(column)}";

        private static string Nullability(Column column) => column.IsNullable ? "NULL" : "NOT NULL";

        protected override SqlStatement CreateIndex(TableIndex index, string table)
        {
            if (index.IsClustered)
            {
                Comment($"{index.Name}：Oracle 沒有 CLUSTERED index，改為一般 index");
            }

            if (index.Filter is not null)
            {
                Comment($"{index.Name}：Oracle 沒有篩選條件 {index.Filter}，改為包含全部資料的 index");
            }

            if (index.IncludedColumns.Count > 0)
            {
                Comment($"{index.Name}：Oracle 沒有 INCLUDE {SettingText.Included(index)}，不輸出這個設定");
            }

            return new(CreateIndexText(index, table), Restore: [$"DROP INDEX {Name(index.Name)}"]);
        }

        private string CreateIndexText(TableIndex index, string table) =>
            $"CREATE {(index.IsUnique ? "UNIQUE " : "")}INDEX {Name(index.Name)} ON {table} " +
            $"({string.Join(", ", index.Columns.Select(c => Name(c) + (index.DescendingColumns.Contains(c) ? " DESC" : "")))})";

        protected override SqlStatement DropIndex(TableIndex index, string table) => new(
            $"DROP INDEX {Name(index.Name)}",
            Restore: [CreateIndexText(index, table)]);

        protected override SqlStatement AddPrimaryKey(PrimaryKey key, string table) => AddConstraint(table, key.Name, PrimaryKeyBody(key));

        protected override SqlStatement DropPrimaryKey(PrimaryKey key, string table) => DropConstraint(table, key.Name, PrimaryKeyBody(key));

        protected override SqlStatement AddForeignKey(ForeignKey key, string table)
        {
            if (key.OnUpdate != ReferentialAction.NoAction)
            {
                Comment($"{key.Name}：Oracle 沒有 ON UPDATE {SettingText.Of(key.OnUpdate)}，不輸出這個設定");
            }

            if (key.OnDelete == ReferentialAction.SetDefault)
            {
                Comment($"{key.Name}：Oracle 沒有 ON DELETE SET DEFAULT，不輸出這個設定");
            }

            return AddConstraint(table, key.Name, ForeignKeyBody(key));
        }

        protected override SqlStatement DropForeignKey(ForeignKey key, string table) => DropConstraint(table, key.Name, ForeignKeyBody(key));

        protected override SqlStatement AddConstraint(TableConstraint constraint, string table) =>
            AddConstraint(table, constraint.Name, ConstraintBody(constraint));

        protected override SqlStatement DropConstraint(TableConstraint constraint, string table) =>
            DropConstraint(table, constraint.Name, ConstraintBody(constraint));

        private SqlStatement AddConstraint(string table, string name, string body) => new(
            $"ALTER TABLE {table} ADD CONSTRAINT {Name(name)} {body}",
            Restore: [$"ALTER TABLE {table} DROP CONSTRAINT {Name(name)}"]);

        private SqlStatement DropConstraint(string table, string name, string body) => new(
            $"ALTER TABLE {table} DROP CONSTRAINT {Name(name)}",
            Restore: [$"ALTER TABLE {table} ADD CONSTRAINT {Name(name)} {body}"]);

        private string PrimaryKeyBody(PrimaryKey key) => $"PRIMARY KEY ({ColumnList(key.Columns)})";

        private string ForeignKeyBody(ForeignKey f) =>
            $"FOREIGN KEY ({ColumnList(f.Columns)}) REFERENCES {TableName(ReferencedName(f.ReferencedTable))} ({ColumnList(f.ReferencedColumns)})" +
            (f.OnDelete is ReferentialAction.Cascade or ReferentialAction.SetNull ? $" ON DELETE {SettingText.Of(f.OnDelete)}" : "");

        private string ConstraintBody(TableConstraint c) => c.Kind switch
        {
            ConstraintKind.Unique => $"UNIQUE ({ColumnList(c.Columns)})",
            ConstraintKind.Check => $"CHECK ({c.Expression})",
            _ => throw new InvalidOperationException("default 寫在欄位定義"),
        };

        // ---------- 名稱 ----------

        /// <summary>
        /// 同為 Oracle 時名稱照讀到的大小寫加上雙引號；跨 DB 時去掉 schema 前綴、不加引號，由 Oracle 轉成大寫。
        /// </summary>
        private string Name(string name) => Cross ? SchemaNames.Unqualified(name) : "\"" + name.Replace("\"", "\"\"") + "\"";

        /// <summary>物件名稱不加 schema（ADR 0006）。</summary>
        protected override string TableName(string name) => Name(SchemaNames.Unqualified(name));

        private string ColumnList(IEnumerable<string> columns) => string.Join(", ", columns.Select(Name));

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
                Warn($"{table.Name}.{column.Name}：{type.DbType} 換算成 Oracle 的型別，時間精度可能改變");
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

        protected override IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d)
        {
            var drop = $"DROP {Keyword(d.ObjectKind)} {TableName(d.ObjectName)}";
            var targetDefinition = d.TargetText is null ? [] : Split(d.TargetText);
            if (d.Kind == DifferenceKind.Removed)
            {
                return [new SqlStatement(drop, Restore: targetDefinition)];
            }

            var parts = Split(d.BaseText!);
            if (d is { ObjectKind: SchemaObjectKind.Type, Kind: DifferenceKind.Modified } && !Cross)
            {
                return RebuildType(d, drop, parts, targetDefinition);
            }

            if (d.ObjectKind == SchemaObjectKind.Package && parts.Count < targetDefinition.Count)
            {
                // CREATE OR REPLACE 規格不會移除目標原本的 body
                parts = [.. parts, $"DROP PACKAGE BODY {TableName(d.ObjectName)}"];
            }

            if (d.Kind == DifferenceKind.Added)
            {
                // 規格與 body 分兩條；還原時 DROP 一次就會一起移除
                return parts.Select((p, i) => new SqlStatement(p, Restore: i == 0 ? [drop] : [])).ToList();
            }

            return parts.Select((p, i) => new SqlStatement(p, Restore: i == 0 ? targetDefinition : [])).ToList();
        }

        /// <summary>
        /// 先刪除再建立 Type 並加回授權（ADR 0009）；<c>CREATE OR REPLACE</c> 會留下基準沒有的 body。使用它的程式物件不會擋住刪除，
        /// Oracle 會自動重新編譯。
        /// </summary>
        private IReadOnlyList<SqlStatement> RebuildType(
            SchemaDifference d, string drop, IReadOnlyList<string> definition, IReadOnlyList<string> targetDefinition)
        {
            var type = new ObjectRef(SchemaObjectKind.Type, d.ObjectName);
            var dependencies = TargetSchema.TypeDependencies;
            if (d.ManualReason is not null && dependencies is not null)
            {
                Comment($"執行前要先處理：{string.Join("、", dependencies.BlockersOf(type).Select(o => o.DisplayName))}");
                Comment("這些欄位、table 或 Type 要先移除，重建 Type 後再加回；移除欄位或 table 會使資料消失，請先備份");
            }
            else if (dependencies is null)
            {
                Warn(CollectionSqlService.UnknownTypeUsers);
            }

            var grants = (dependencies?.Permissions ?? []).Where(p => p.Object == type).Select(GrantSql).ToList();
            return
            [
                new SqlStatement(drop, Restore: [.. targetDefinition, .. grants]),
                // object type 與 collection type 不能互相取代，還原時先刪除新的 Type
                .. definition.Select((p, i) => new SqlStatement(p, Restore: i == 0 ? [drop] : [])),
                .. grants.Select(g => new SqlStatement(g)),
            ];
        }

        private string GrantSql(ObjectPermission p) =>
            $"GRANT {p.Permission} ON {TableName(p.Object.Name)} TO {Name(p.Grantee)}" +
            (p.State == PermissionState.GrantWithGrantOption ? " WITH GRANT OPTION" : "");

        /// <summary>type、package 的定義為規格與 body，以單獨一行的 <c>/</c> 分隔。</summary>
        private static IReadOnlyList<string> Split(string definition) =>
            definition.Replace("\r\n", "\n").Split("\n/\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

        private static string Keyword(SchemaObjectKind kind) => kind switch
        {
            SchemaObjectKind.View => "VIEW",
            SchemaObjectKind.Procedure => "PROCEDURE",
            SchemaObjectKind.Function => "FUNCTION",
            SchemaObjectKind.Trigger => "TRIGGER",
            SchemaObjectKind.Type => "TYPE",
            SchemaObjectKind.Package => "PACKAGE",
            SchemaObjectKind.Sequence => "SEQUENCE",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
    }
}
