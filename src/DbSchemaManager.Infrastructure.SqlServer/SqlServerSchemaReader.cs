using System.Data.Common;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using Microsoft.Data.SqlClient;

namespace DbSchemaManager.Infrastructure.SqlServer;

/// <summary>
/// 讀取連線所指資料庫中所有使用者 schema 的物件；物件名稱為 <c>schema.name</c>。
/// 不讀取 table type 與 CLR type；加密的程式物件（沒有定義文字）略過。
/// </summary>
public sealed class SqlServerSchemaReader : ISchemaReader
{
    public DatabaseKind Kind => DatabaseKind.SqlServer;

    public async Task<DatabaseSchema> ReadAsync(
        ConnectionSettings connection, string password, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(SqlServerConnectionTester.BuildConnectionString(connection, password));
        await sql.OpenAsync(cancellationToken);

        var rows = new SchemaRows
        {
            Columns = await QueryAsync(sql, ColumnsSql, r => new ColumnRow(
                r.GetString(0), r.GetString(1), Int32(r, 2), r.GetString(3),
                Int(r, 4), Int(r, 5), Int(r, 6), r.GetBoolean(7), Text(r, 8),
                r.IsDBNull(9) ? null : new Identity(r.GetDecimal(9), r.GetDecimal(10)),
                r.IsDBNull(11) ? null : new ComputedColumn(r.GetString(11), r.GetBoolean(12))), cancellationToken),
            PrimaryKeys = await QueryAsync(sql, PrimaryKeysSql, r => KeyColumn(r) with { IsNonClustered = !r.GetBoolean(4) }, cancellationToken),
            UniqueConstraints = await QueryAsync(sql, UniqueConstraintsSql, KeyColumn, cancellationToken),
            Indexes = await QueryAsync(sql, IndexesSql, r => new IndexColumnRow(
                r.GetString(0), r.GetString(1), r.GetBoolean(2), Int32(r, 3), r.GetString(4),
                r.GetBoolean(5), r.GetBoolean(6), Text(r, 7), r.GetBoolean(8)), cancellationToken),
            ForeignKeys = await QueryAsync(sql, ForeignKeysSql, r => new ForeignKeyColumnRow(
                r.GetString(0), r.GetString(1), Int32(r, 2), r.GetString(3), r.GetString(4), r.GetString(5),
                Action(r, 6), Action(r, 7)), cancellationToken),
            ExpressionConstraints = (await QueryAsync(sql, CheckConstraintsSql, r => new ExpressionConstraintRow(
                    r.GetString(0), r.GetString(1), ConstraintKind.Check, null, r.GetString(2)), cancellationToken))
                .Concat(await QueryAsync(sql, DefaultConstraintsSql, r => new ExpressionConstraintRow(
                    r.GetString(0), r.GetString(1), ConstraintKind.Default, r.GetString(2), r.GetString(3)), cancellationToken))
                .ToList(),
            Views = await ModulesAsync(sql, "V", cancellationToken),
            Procedures = await ModulesAsync(sql, "P", cancellationToken),
            Functions = await ModulesAsync(sql, "FN','IF','TF", cancellationToken),
            Triggers = await QueryAsync(sql, TriggersSql, Definition, cancellationToken),
            Types = await QueryAsync(sql, TypesSql, Definition, cancellationToken),
        };

        return SchemaAssembler.Build(Kind, rows);
    }

    private static Task<IReadOnlyList<DefinitionRow>> ModulesAsync(
        SqlConnection sql, string objectTypes, CancellationToken cancellationToken) =>
        QueryAsync(sql, string.Format(ModulesSql, objectTypes), Definition, cancellationToken);

    private static DefinitionRow Definition(DbDataReader r) => new(r.GetString(0), r.GetString(1));

    private static KeyColumnRow KeyColumn(DbDataReader r) =>
        new(r.GetString(0), r.GetString(1), Int32(r, 2), r.GetString(3));

    // sys 檢視的數字欄位有 tinyint、smallint、int，統一轉成 int
    private static int Int32(DbDataReader r, int i) => Convert.ToInt32(r.GetValue(i));

    private static int? Int(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));

    private static string? Text(DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);

    // sys.foreign_keys 的 referential_action：0 NO ACTION、1 CASCADE、2 SET NULL、3 SET DEFAULT
    private static ReferentialAction Action(DbDataReader r, int i) => Int32(r, i) switch
    {
        1 => ReferentialAction.Cascade,
        2 => ReferentialAction.SetNull,
        3 => ReferentialAction.SetDefault,
        _ => ReferentialAction.NoAction,
    };

    private static async Task<IReadOnlyList<T>> QueryAsync<T>(
        SqlConnection sql, string text, Func<DbDataReader, T> map, CancellationToken cancellationToken)
    {
        await using var command = sql.CreateCommand();
        command.CommandText = text;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var list = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(map(reader));
        }

        return list;
    }

    // nchar、nvarchar 的 max_length 是 byte 數，換算成字元數；-1 表示 max。欄位描述是 extended property MS_Description
    private const string ColumnsSql = """
        SELECT s.name + '.' + t.name, c.name, c.column_id, bt.name,
               CASE WHEN bt.name IN ('nchar', 'nvarchar') AND c.max_length > 0 THEN c.max_length / 2 ELSE c.max_length END,
               c.precision, c.scale, c.is_nullable, CAST(ep.value AS nvarchar(4000)),
               CAST(ident.seed_value AS decimal(28, 0)), CAST(ident.increment_value AS decimal(28, 0)),
               cc.definition, cc.is_persisted
        FROM sys.tables t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.columns c ON c.object_id = t.object_id
        JOIN sys.types bt ON bt.user_type_id = c.system_type_id
        LEFT JOIN sys.extended_properties ep ON ep.class = 1 AND ep.major_id = c.object_id
                                            AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
        LEFT JOIN sys.identity_columns ident ON ident.object_id = c.object_id AND ident.column_id = c.column_id
        LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
        WHERE t.is_ms_shipped = 0
        """;

    // i.type：1 為 CLUSTERED
    private const string PrimaryKeysSql = """
        SELECT s.name + '.' + t.name, i.name, ic.key_ordinal, c.name, CAST(CASE WHEN i.type = 1 THEN 1 ELSE 0 END AS bit)
        FROM sys.indexes i
        JOIN sys.tables t ON t.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.is_primary_key = 1 AND ic.is_included_column = 0 AND t.is_ms_shipped = 0
        """;

    private const string UniqueConstraintsSql = """
        SELECT s.name + '.' + t.name, i.name, ic.key_ordinal, c.name
        FROM sys.indexes i
        JOIN sys.tables t ON t.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.is_unique_constraint = 1 AND ic.is_included_column = 0 AND t.is_ms_shipped = 0
        """;

    // 一般索引：排除主鍵與 unique constraint 對應的索引；讀索引鍵欄位，以及 NONCLUSTERED index（i.type 為 2）的 INCLUDE 欄位
    private const string IndexesSql = """
        SELECT s.name + '.' + t.name, i.name, i.is_unique,
               CASE WHEN ic.is_included_column = 1 THEN ic.index_column_id ELSE ic.key_ordinal END, c.name,
               ic.is_descending_key, CAST(CASE WHEN i.type = 1 THEN 1 ELSE 0 END AS bit), i.filter_definition,
               ic.is_included_column
        FROM sys.indexes i
        JOIN sys.tables t ON t.object_id = i.object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.type > 0 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
          AND (ic.key_ordinal > 0 OR ic.is_included_column = 1 AND i.type = 2) AND t.is_ms_shipped = 0
        """;

    private const string ForeignKeysSql = """
        SELECT s.name + '.' + t.name, fk.name, fkc.constraint_column_id, c.name,
               rs.name + '.' + rt.name, rc.name, fk.delete_referential_action, fk.update_referential_action
        FROM sys.foreign_keys fk
        JOIN sys.tables t ON t.object_id = fk.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.foreign_key_columns fkc ON fkc.constraint_object_id = fk.object_id
        JOIN sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
        JOIN sys.tables rt ON rt.object_id = fkc.referenced_object_id
        JOIN sys.schemas rs ON rs.schema_id = rt.schema_id
        JOIN sys.columns rc ON rc.object_id = fkc.referenced_object_id AND rc.column_id = fkc.referenced_column_id
        WHERE t.is_ms_shipped = 0
        """;

    private const string CheckConstraintsSql = """
        SELECT s.name + '.' + t.name, cc.name, cc.definition
        FROM sys.check_constraints cc
        JOIN sys.tables t ON t.object_id = cc.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
        """;

    private const string DefaultConstraintsSql = """
        SELECT s.name + '.' + t.name, dc.name, c.name, dc.definition
        FROM sys.default_constraints dc
        JOIN sys.tables t ON t.object_id = dc.parent_object_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
        WHERE t.is_ms_shipped = 0
        """;

    // {0}：sys.objects.type 清單（V、P、FN／IF／TF）
    private const string ModulesSql = """
        SELECT s.name + '.' + o.name, m.definition
        FROM sys.sql_modules m
        JOIN sys.objects o ON o.object_id = m.object_id
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE o.type IN ('{0}') AND o.is_ms_shipped = 0 AND m.definition IS NOT NULL
        """;

    // trigger 的 schema 取自所屬 table；database 層級的 DDL trigger（parent_class = 0）不讀
    private const string TriggersSql = """
        SELECT s.name + '.' + tr.name, m.definition
        FROM sys.triggers tr
        JOIN sys.sql_modules m ON m.object_id = tr.object_id
        JOIN sys.objects po ON po.object_id = tr.parent_id
        JOIN sys.schemas s ON s.schema_id = po.schema_id
        WHERE tr.parent_class = 1 AND tr.is_ms_shipped = 0 AND m.definition IS NOT NULL
        """;

    // 沒有原始定義文字，依 alias type 的基底型別重組 CREATE TYPE ... FROM
    private const string TypesSql = """
        SELECT s.name + '.' + t.name,
               'CREATE TYPE ' + QUOTENAME(s.name) + '.' + QUOTENAME(t.name) + ' FROM ' + bt.name
               + CASE
                   WHEN bt.name IN ('varchar', 'char', 'varbinary', 'binary')
                       THEN '(' + CASE WHEN t.max_length = -1 THEN 'max' ELSE CAST(t.max_length AS varchar(10)) END + ')'
                   WHEN bt.name IN ('nvarchar', 'nchar')
                       THEN '(' + CASE WHEN t.max_length = -1 THEN 'max' ELSE CAST(t.max_length / 2 AS varchar(10)) END + ')'
                   WHEN bt.name IN ('decimal', 'numeric')
                       THEN '(' + CAST(t.precision AS varchar(10)) + ', ' + CAST(t.scale AS varchar(10)) + ')'
                   ELSE ''
                 END
               + CASE WHEN t.is_nullable = 1 THEN ' NULL' ELSE ' NOT NULL' END
        FROM sys.types t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.types bt ON bt.user_type_id = t.system_type_id
        WHERE t.is_user_defined = 1 AND t.is_table_type = 0 AND t.is_assembly_type = 0
        """;
}
