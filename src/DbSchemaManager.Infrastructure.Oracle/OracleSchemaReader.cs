using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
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
        var virtuals = await QueryAsync(oracle, VirtualColumnsSql, r => (
            Table: r.GetString(0), Column: r.GetString(1), Computed: new ComputedColumn(r.GetString(2).Trim())), cancellationToken);
        var computed = virtuals.ToDictionary(v => (v.Table, v.Column), v => v.Computed);
        var identities = HasIdentity(oracle)
            ? (await QueryAsync(oracle, IdentitiesSql, r => (
                Table: r.GetString(0), Column: r.GetString(1),
                Identity: ParseIdentity(r.GetString(2), r.GetString(3), r.GetString(4))), cancellationToken))
                .ToDictionary(i => (i.Table, i.Column), i => i.Identity)
            : [];
        var source = await QueryAsync(oracle, SourceSql, r => (Name: r.GetString(0), Type: r.GetString(1), Text: r.GetString(2)), cancellationToken);

        var rows = new SchemaRows
        {
            Columns = await QueryAsync(oracle, ColumnsSql, r => new ColumnRow(
                r.GetString(0), r.GetString(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3),
                Int(r, 4), Int(r, 5), Int(r, 6), r.GetString(7) == "Y", r.IsDBNull(8) ? null : r.GetString(8),
                identities.GetValueOrDefault((r.GetString(0), r.GetString(1))),
                computed.GetValueOrDefault((r.GetString(0), r.GetString(1)))), cancellationToken),
            PrimaryKeys = await QueryAsync(oracle, KeyColumnsSql("P"), KeyColumn, cancellationToken),
            UniqueConstraints = await QueryAsync(oracle, KeyColumnsSql("U"), KeyColumn, cancellationToken),
            Indexes = await QueryAsync(oracle, IndexesSql, r => new IndexColumnRow(
                r.GetString(0), r.GetString(1), r.GetString(2) == "UNIQUE",
                Convert.ToInt32(r.GetValue(3)), IndexColumn(r.GetString(4), r.IsDBNull(6) ? null : r.GetString(6)),
                r.GetString(5) == "DESC"), cancellationToken),
            ForeignKeys = await QueryAsync(oracle, ForeignKeysSql, r => new ForeignKeyColumnRow(
                r.GetString(0), r.GetString(1), Convert.ToInt32(r.GetValue(2)), r.GetString(3),
                r.GetString(4), r.GetString(5), DeleteRule(r.GetString(6))), cancellationToken),
            // DEFAULT NULL（例如還原時移除 default）等同沒有 default；IDENTITY 欄位的 default 是 Oracle 自動產生的 sequence
            ExpressionConstraints = checks.Where(c => !NotNullCheck().IsMatch(c.Expression))
                .Concat(defaults.Where(d => !d.Expression.Equals("NULL", StringComparison.OrdinalIgnoreCase)
                    && !identities.ContainsKey((d.Table, d.Column!)))).ToList(),
            Views = (await QueryAsync(oracle, ViewsSql, r => new DefinitionRow(
                r.GetString(0), $"CREATE OR REPLACE VIEW {r.GetString(0)} AS\n{r.GetString(1).Trim()}"), cancellationToken)),
            Procedures = Definitions(source, "PROCEDURE"),
            Functions = Definitions(source, "FUNCTION"),
            Triggers = Definitions(source, "TRIGGER"),
            Types = DefinitionsWithBody(source, "TYPE"),
            Packages = DefinitionsWithBody(source, "PACKAGE"),
            Sequences = await QueryAsync(oracle, SequencesSql, r => new DefinitionRow(r.GetString(0), SequenceDefinition(
                r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                Convert.ToInt64(r.GetValue(4)), r.GetString(5) == "Y", r.GetString(6) == "Y")), cancellationToken),
            TypeDependencies = source.Any(s => s.Type == "TYPE")
                ? await ReadTypeDependenciesAsync(oracle, cancellationToken)
                : new TypeDependencies([]),
        };

        return SchemaAssembler.Build(Kind, rows);
    }

    /// <summary>
    /// 只有 table 與其他 Type 會擋住 <c>DROP TYPE</c>（ORA-02303），工具都不重建。procedure、function、package、trigger、view
    /// 與 Type body 使用時可以刪除，重建後 Oracle 會自動重新編譯，所以不讀取。
    /// </summary>
    private static async Task<TypeDependencies> ReadTypeDependenciesAsync(OracleConnection oracle, CancellationToken cancellationToken)
    {
        // 分開查詢後在這裡合併：在 SQL 中 join 這些檢視，每次讀取會多花 1 秒以上
        var users = await QueryAsync(oracle, TypeUsersSql, r => (
            Type: r.GetString(0), UserKind: r.GetString(1), User: r.GetString(2)), cancellationToken);
        var columns = (await QueryAsync(oracle, TypeColumnsSql, r => (
            Table: r.GetString(0), Type: r.GetString(1), Column: r.GetString(2)), cancellationToken))
            .ToLookup(c => (c.Table, c.Type), c => c.Column);
        // nested table 的儲存 table 由 Oracle 管理，它的 collection type 已列為使用者
        var nested = (await QueryAsync(oracle, NestedTablesSql, r => r.GetString(0), cancellationToken)).ToHashSet();
        var uses = users
            .Where(u => u.UserKind == "TYPE" || !nested.Contains(u.User))
            .SelectMany(u => UsersOf(u.UserKind, u.User, columns[(u.User, u.Type)].ToList())
                .Select(user => new ObjectUse(TypeRef(u.Type), user)))
            .ToList();
        var permissions = await QueryAsync(oracle, TypePermissionsSql, r => new ObjectPermission(
            TypeRef(r.GetString(0)), r.GetString(1), r.GetString(2),
            r.GetString(3) == "YES" ? PermissionState.GrantWithGrantOption : PermissionState.Grant), cancellationToken);
        return new TypeDependencies(uses, permissions, uses.Select(u => u.User).Distinct().ToList());

        // object table 等沒有對應的欄位，只列出 table
        static IEnumerable<ObjectRef> UsersOf(string kind, string name, IReadOnlyList<string> columns) =>
            kind == "TYPE" ? [TypeRef(name)]
            : columns.Count == 0 ? [new ObjectRef(SchemaObjectKind.Table, name)]
            : columns.Select(c => new ObjectRef(SchemaObjectKind.Table, name, SchemaChildKind.Column, c));

        static ObjectRef TypeRef(string name) => new(SchemaObjectKind.Type, name);
    }

    /// <summary>Oracle 12c 開始才有 IDENTITY；之前的版本沒有 USER_TAB_IDENTITY_COLS。</summary>
    private static bool HasIdentity(OracleConnection oracle) =>
        !int.TryParse(oracle.ServerVersion.Split('.')[0], out var major) || major >= 12;

    /// <param name="options">例如 <c>START WITH: 1, INCREMENT BY: 1, MAX_VALUE: …</c>。</param>
    internal static Identity ParseIdentity(string generationType, string defaultOnNull, string options)
    {
        var generation = generationType == "ALWAYS" ? IdentityGeneration.Always
            : defaultOnNull == "YES" ? IdentityGeneration.ByDefaultOnNull
            : IdentityGeneration.ByDefault;
        return new Identity(
            Number(IdentityStart().Match(options)), Number(IdentityIncrement().Match(options)), generation);

        static decimal Number(Match m) => decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// DESC 的欄位在 USER_IND_COLUMNS 是內部名稱（<c>SYS_NC00004$</c>），原本的欄位名稱在
    /// USER_IND_EXPRESSIONS（<c>"D"</c>）；其他運算式（例如 <c>UPPER("N")</c>）沒有對應的欄位，維持內部名稱。
    /// </summary>
    internal static string IndexColumn(string name, string? expression) =>
        expression is not null && QuotedName().Match(expression) is { Success: true } m ? m.Groups[1].Value : name;

    private static ReferentialAction DeleteRule(string rule) => rule switch
    {
        "CASCADE" => ReferentialAction.Cascade,
        "SET NULL" => ReferentialAction.SetNull,
        _ => ReferentialAction.NoAction,
    };

    /// <summary>USER_SOURCE 的每一行已含換行；合併後去掉結尾空白。</summary>
    private static List<DefinitionRow> Definitions(
        IReadOnlyList<(string Name, string Type, string Text)> source, string type) =>
        source.Where(s => s.Type == type)
            .GroupBy(s => s.Name)
            .Select(g => new DefinitionRow(g.Key, "CREATE OR REPLACE " + Join(g.Select(s => s.Text))))
            .ToList();

    /// <summary>type、package 的定義為規格加上 body（有的話），以 <c>/</c> 分隔。</summary>
    private static List<DefinitionRow> DefinitionsWithBody(
        IReadOnlyList<(string Name, string Type, string Text)> source, string type) =>
        source.Where(s => s.Type == type)
            .GroupBy(s => s.Name)
            .Select(g =>
            {
                var text = "CREATE OR REPLACE " + Join(g.Select(s => s.Text));
                var body = source.Where(s => s.Type == type + " BODY" && s.Name == g.Key).Select(s => s.Text).ToList();
                return new DefinitionRow(
                    g.Key,
                    body.Count == 0 ? text : text + "\n/\nCREATE OR REPLACE " + Join(body));
            })
            .ToList();

    /// <summary>
    /// 不寫 <c>START WITH</c>：目前號碼不是結構，建立時從最小值開始（遞減的從最大值開始）。
    /// </summary>
    internal static string SequenceDefinition(
        string name, string min, string max, string increment, long cache, bool cycle, bool order) =>
        $"CREATE SEQUENCE \"{name}\" MINVALUE {min} MAXVALUE {max} INCREMENT BY {increment} " +
        $"{(cache == 0 ? "NOCACHE" : $"CACHE {cache}")} {(cycle ? "CYCLE" : "NOCYCLE")} {(order ? "ORDER" : "NOORDER")}";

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

    [GeneratedRegex(@"START WITH: (-?\d+)")]
    private static partial Regex IdentityStart();

    [GeneratedRegex(@"INCREMENT BY: (-?\d+)")]
    private static partial Regex IdentityIncrement();

    [GeneratedRegex(@"^\s*""([^""]+)""\s*$")]
    private static partial Regex QuotedName();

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
        SELECT i.table_name, i.index_name, i.uniqueness, ic.column_position, ic.column_name, ic.descend, ie.column_expression
        FROM user_indexes i
        JOIN user_ind_columns ic ON ic.index_name = i.index_name
        LEFT JOIN user_ind_expressions ie ON ie.index_name = ic.index_name AND ie.column_position = ic.column_position
        WHERE i.index_type <> 'LOB' AND i.table_name NOT LIKE 'BIN$%'
          AND i.index_name NOT IN (
              SELECT c.index_name FROM user_constraints c
              WHERE c.constraint_type IN ('P', 'U') AND c.index_name IS NOT NULL)
        """;

    // 被參照的 table 在其他 owner 時，名稱加上 owner 前綴
    private const string ForeignKeysSql = """
        SELECT c.table_name, c.constraint_name, cc.position, cc.column_name,
               CASE WHEN rc.owner = USER THEN rc.table_name ELSE rc.owner || '.' || rc.table_name END,
               rcc.column_name, c.delete_rule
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
        FROM user_tab_cols c
        JOIN user_tables t ON t.table_name = c.table_name
        WHERE c.data_default IS NOT NULL AND c.hidden_column = 'NO' AND c.virtual_column = 'NO'
          AND c.table_name NOT LIKE 'BIN$%'
        """;

    // virtual column 的運算式記錄在 data_default
    private const string VirtualColumnsSql = """
        SELECT c.table_name, c.column_name, c.data_default
        FROM user_tab_cols c
        JOIN user_tables t ON t.table_name = c.table_name
        WHERE c.data_default IS NOT NULL AND c.hidden_column = 'NO' AND c.virtual_column = 'YES'
          AND c.table_name NOT LIKE 'BIN$%'
        """;

    private const string IdentitiesSql = """
        SELECT i.table_name, i.column_name, i.generation_type, c.default_on_null, i.identity_options
        FROM user_tab_identity_cols i
        JOIN user_tab_cols c ON c.table_name = i.table_name AND c.column_name = i.column_name
        WHERE i.table_name NOT LIKE 'BIN$%'
        """;

    private const string ViewsSql = "SELECT view_name, text FROM user_views";

    // 排除 Oracle 為 IDENTITY 欄位自動建立的 sequence（ISEQ$$_…，generated 為 Y）；最大值超過 long，以文字讀取
    private const string SequencesSql = """
        SELECT s.sequence_name, TO_CHAR(s.min_value, 'TM9'), TO_CHAR(s.max_value, 'TM9'), TO_CHAR(s.increment_by, 'TM9'),
               s.cache_size, s.cycle_flag, s.order_flag
        FROM user_sequences s
        JOIN user_objects o ON o.object_name = s.sequence_name AND o.object_type = 'SEQUENCE'
        WHERE o.generated = 'N'
        """;

    private const string TypeUsersSql = """
        SELECT referenced_name, type, name
        FROM user_dependencies
        WHERE referenced_owner = USER AND referenced_type = 'TYPE' AND type IN ('TABLE', 'TYPE')
          AND name <> referenced_name AND name NOT LIKE 'BIN$%'
        ORDER BY referenced_name, type, name
        """;

    private const string TypeColumnsSql = """
        SELECT table_name, data_type, column_name
        FROM user_tab_cols
        WHERE data_type_owner = USER AND hidden_column = 'NO'
        ORDER BY table_name, column_id
        """;

    private const string NestedTablesSql = "SELECT table_name FROM user_nested_tables";

    // 被授權者再授權給其他人時，同一個授權可能有多筆；其中一筆可以再授權就視為可以再授權
    private const string TypePermissionsSql = """
        SELECT table_name, privilege, grantee, MAX(grantable)
        FROM user_tab_privs_made
        WHERE table_name IN (SELECT object_name FROM user_objects WHERE object_type = 'TYPE')
        GROUP BY table_name, privilege, grantee
        ORDER BY table_name, grantee, privilege
        """;

    private const string SourceSql = """
        SELECT name, type, text
        FROM user_source
        WHERE type IN ('PROCEDURE', 'FUNCTION', 'TRIGGER', 'TYPE', 'TYPE BODY', 'PACKAGE', 'PACKAGE BODY')
          AND name NOT LIKE 'BIN$%'
        ORDER BY name, type, line
        """;
}
