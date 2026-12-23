using System.Data.Common;
using System.Text;
using System.Text.RegularExpressions;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using Oracle.ManagedDataAccess.Client;

namespace DbSchemaManager.Infrastructure.Oracle;

/// <summary>
/// 讀取連線使用者自己的 schema（USER_* 檢視）；物件名稱不含 owner，讓不同 owner 的 schema 可以互相比對。
/// 程式物件的定義由 USER_SOURCE（view 為 USER_VIEWS）重組成 <c>CREATE OR REPLACE ...</c>；
/// Oracle 沒有具名的 default constraint，default 以欄位名稱當作 constraint 名稱。
/// </summary>
public sealed partial class OracleSchemaReader : ISchemaReader
{
    public DatabaseKind Kind => DatabaseKind.Oracle;

    public async Task<DatabaseSchema> ReadAsync(
        ConnectionSettings connection, string password, CancellationToken cancellationToken)
    {
        await using var oracle = new OracleConnection(OracleConnectionTester.BuildConnectionString(connection, password));
        await oracle.OpenAsync(cancellationToken);

        var checks = await QueryAsync(oracle, CheckConstraintsSql, r => new ExpressionConstraintRow(
            r.GetString(0), r.GetString(1), ConstraintKind.Check, null, r.GetString(2).Trim()), cancellationToken);
        var defaults = await QueryAsync(oracle, DefaultsSql, r => new ExpressionConstraintRow(
            r.GetString(0), r.GetString(1), ConstraintKind.Default, r.GetString(1), r.GetString(2).Trim()), cancellationToken);
        var source = await QueryAsync(oracle, SourceSql, r => (Name: r.GetString(0), Type: r.GetString(1), Text: r.GetString(2)), cancellationToken);

        var rows = new SchemaRows
        {
            Columns = await QueryAsync(oracle, ColumnsSql, r => new ColumnRow(
                r.GetString(0), r.GetString(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3),
                Int(r, 4), Int(r, 5), Int(r, 6), r.GetString(7) == "Y", r.IsDBNull(8) ? null : r.GetString(8)), cancellationToken),
            PrimaryKeys = await QueryAsync(oracle, KeyColumnsSql("P"), KeyColumn, cancellationToken),
            UniqueConstraints = await QueryAsync(oracle, KeyColumnsSql("U"), KeyColumn, cancellationToken),
            Indexes = await QueryAsync(oracle, IndexesSql, r => new IndexColumnRow(
                r.GetString(0), r.GetString(1), r.GetString(2) == "UNIQUE",
                Convert.ToInt32(r.GetValue(3)), r.GetString(4)), cancellationToken),
            ForeignKeys = await QueryAsync(oracle, ForeignKeysSql, r => new ForeignKeyColumnRow(
                r.GetString(0), r.GetString(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3),
                r.GetString(4), r.GetString(5)), cancellationToken),
            // DEFAULT NULL（例如還原時移除 default）等同沒有 default
            ExpressionConstraints = checks.Where(c => !NotNullCheck().IsMatch(c.Expression))
                .Concat(defaults.Where(d => !d.Expression.Equals("NULL", StringComparison.OrdinalIgnoreCase))).ToList(),
            Views = (await QueryAsync(oracle, ViewsSql, r => new DefinitionRow(
                r.GetString(0), $"CREATE OR REPLACE VIEW {r.GetString(0)} AS\n{r.GetString(1).Trim()}"), cancellationToken)),
            Procedures = Definitions(source, "PROCEDURE"),
            Functions = Definitions(source, "FUNCTION"),
            Triggers = Definitions(source, "TRIGGER"),
            Types = TypeDefinitions(source),
        };

        return SchemaAssembler.Build(Kind, rows);
    }

    /// <summary>USER_SOURCE 的每一行已含換行；合併後去掉結尾空白。</summary>
    private static List<DefinitionRow> Definitions(
        IReadOnlyList<(string Name, string Type, string Text)> source, string type) =>
        source.Where(s => s.Type == type)
            .GroupBy(s => s.Name)
            .Select(g => new DefinitionRow(g.Key, "CREATE OR REPLACE " + Join(g.Select(s => s.Text))))
            .ToList();

    /// <summary>type 的定義為 TYPE（規格）加上 TYPE BODY（有的話），以 <c>/</c> 分隔。</summary>
    private static List<DefinitionRow> TypeDefinitions(IReadOnlyList<(string Name, string Type, string Text)> source) =>
        source.Where(s => s.Type == "TYPE")
            .GroupBy(s => s.Name)
            .Select(g =>
            {
                var text = "CREATE OR REPLACE " + Join(g.Select(s => s.Text));
                var body = source.Where(s => s.Type == "TYPE BODY" && s.Name == g.Key).Select(s => s.Text).ToList();
                return new DefinitionRow(
                    g.Key,
                    body.Count == 0 ? text : text + "\n/\nCREATE OR REPLACE " + Join(body));
            })
            .ToList();

    private static string Join(IEnumerable<string> lines)
    {
        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            sb.Append(line);
        }

        return sb.ToString().TrimEnd();
    }

    private static KeyColumnRow KeyColumn(DbDataReader r) =>
        new(r.GetString(0), r.GetString(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3));

    private static int? Int(DbDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i));

    private static async Task<IReadOnlyList<T>> QueryAsync<T>(
        OracleConnection oracle, string text, Func<DbDataReader, T> map, CancellationToken cancellationToken)
    {
        await using var command = oracle.CreateCommand();
        command.CommandText = text;
        command.InitialLONGFetchSize = -1; // search_condition、data_default、text 是 LONG 欄位
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var list = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(map(reader));
        }

        return list;
    }

    // Oracle 自動產生的 NOT NULL check（"COL" IS NOT NULL）已由 column 的 nullable 表達
    [GeneratedRegex(@"^\s*""[^""]+""\s+IS\s+NOT\s+NULL\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex NotNullCheck();

    // 字元型別的長度取字元數（char_length）；其餘型別取 data_length
    private const string ColumnsSql = """
        SELECT c.table_name, c.column_name, c.column_id, c.data_type,
               CASE WHEN c.data_type IN ('VARCHAR2', 'NVARCHAR2', 'CHAR', 'NCHAR') THEN c.char_length ELSE c.data_length END,
               c.data_precision, c.data_scale, c.nullable, cc.comments
        FROM user_tab_columns c
        JOIN user_tables t ON t.table_name = c.table_name
        LEFT JOIN user_col_comments cc ON cc.table_name = c.table_name AND cc.column_name = c.column_name
        WHERE c.table_name NOT LIKE 'BIN$%'
        """;

    private static string KeyColumnsSql(string constraintType) => $"""
        SELECT c.table_name, c.constraint_name, cc.position, cc.column_name
        FROM user_constraints c
        JOIN user_cons_columns cc ON cc.constraint_name = c.constraint_name
        WHERE c.constraint_type = '{constraintType}' AND c.table_name NOT LIKE 'BIN$%'
        """;

    // 排除主鍵與 unique constraint 自動建立的索引，以及 LOB 索引
    private const string IndexesSql = """
        SELECT i.table_name, i.index_name, i.uniqueness, ic.column_position, ic.column_name
        FROM user_indexes i
        JOIN user_ind_columns ic ON ic.index_name = i.index_name
        WHERE i.index_type <> 'LOB' AND i.table_name NOT LIKE 'BIN$%'
          AND i.index_name NOT IN (
              SELECT c.index_name FROM user_constraints c
              WHERE c.constraint_type IN ('P', 'U') AND c.index_name IS NOT NULL)
        """;

    // 被參照的 table 在其他 owner 時，名稱加上 owner 前綴
    private const string ForeignKeysSql = """
        SELECT c.table_name, c.constraint_name, cc.position, cc.column_name,
               CASE WHEN rc.owner = USER THEN rc.table_name ELSE rc.owner || '.' || rc.table_name END,
               rcc.column_name
        FROM user_constraints c
        JOIN user_cons_columns cc ON cc.constraint_name = c.constraint_name
        JOIN all_constraints rc ON rc.owner = c.r_owner AND rc.constraint_name = c.r_constraint_name
        JOIN all_cons_columns rcc ON rcc.owner = rc.owner AND rcc.constraint_name = rc.constraint_name
                                 AND rcc.position = cc.position
        WHERE c.constraint_type = 'R' AND c.table_name NOT LIKE 'BIN$%'
        """;

    private const string CheckConstraintsSql = """
        SELECT table_name, constraint_name, search_condition
        FROM user_constraints
        WHERE constraint_type = 'C' AND table_name NOT LIKE 'BIN$%'
        """;

    private const string DefaultsSql = """
        SELECT c.table_name, c.column_name, c.data_default
        FROM user_tab_columns c
        JOIN user_tables t ON t.table_name = c.table_name
        WHERE c.data_default IS NOT NULL AND c.table_name NOT LIKE 'BIN$%'
        """;

    private const string ViewsSql = "SELECT view_name, text FROM user_views";

    private const string SourceSql = """
        SELECT name, type, text
        FROM user_source
        WHERE type IN ('PROCEDURE', 'FUNCTION', 'TRIGGER', 'TYPE', 'TYPE BODY')
          AND name NOT LIKE 'BIN$%'
        ORDER BY name, type, line
        """;
}
