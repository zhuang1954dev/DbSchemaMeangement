using System.Data.Common;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using Microsoft.Data.SqlClient;
using static DbSchemaManager.Infrastructure.SqlServer.SqlServerSchemaReader;

namespace DbSchemaManager.Infrastructure.SqlServer;

/// <summary>
/// 讀取 alias type 與 table type 的定義、使用它們的物件與授權。資料庫沒有保存 Type 的原始定義文字，依 catalog 重組。
/// </summary>
internal static class SqlServerTypeReader
{
    public static async Task<IReadOnlyList<DefinitionRow>> DefinitionsAsync(SqlConnection sql, CancellationToken cancellationToken)
    {
        var aliases = await QueryAsync(sql, AliasTypesSql, r => new DefinitionRow(
            r.GetString(0),
            $"CREATE TYPE {r.GetString(1)} FROM {TypeText(r.GetString(2), Int32(r, 3), Int32(r, 4), Int32(r, 5))} {Nullability(r.GetBoolean(6))}"),
            cancellationToken);

        var columns = await QueryAsync(sql, TableTypeColumnsSql, r => (Type: r.GetString(0), Quoted: r.GetString(1), Text: ColumnText(r)), cancellationToken);
        var indexes = (await QueryAsync(sql, TableTypeIndexesSql, r => new IndexColumn(
                r.GetString(0), r.GetString(1), r.GetBoolean(2), r.GetBoolean(3), r.GetBoolean(4), Int32(r, 5) == 1,
                r.GetBoolean(6), Text(r, 7), r.GetString(8), r.GetBoolean(9), r.GetBoolean(10)), cancellationToken))
            .GroupBy(i => (i.Type, i.Name))
            .ToLookup(g => g.Key.Type, g => IndexText(g.ToList()));
        var checks = (await QueryAsync(sql, TableTypeChecksSql, r => (Type: r.GetString(0), Text: r.GetString(1)), cancellationToken))
            .ToLookup(c => c.Type, c => $"CHECK {c.Text}");

        // primary key、unique、check 的名稱由資料庫自動產生，每個資料庫不同，所以不寫名稱，並依內容排序
        var tables = columns.GroupBy(c => c.Type).Select(g => new DefinitionRow(
            g.Key,
            $"CREATE TYPE {g.First().Quoted} AS TABLE (\n"
            + string.Join(",\n", g.Select(c => c.Text)
                .Concat(indexes[g.Key].Order(StringComparer.Ordinal))
                .Concat(checks[g.Key].Order(StringComparer.Ordinal))
                .Select(l => "    " + l))
            + "\n)"));
        return aliases.Concat(tables).ToList();
    }

    public static async Task<TypeDependencies> DependenciesAsync(SqlConnection sql, CancellationToken cancellationToken)
    {
        var uses = (await QueryAsync(sql, TypeColumnsSql, r => Use(TypeRef(r.GetString(0)), r, 1), cancellationToken))
            .Concat(await QueryAsync(sql, TypeParametersSql, r => Use(TypeRef(r.GetString(0)), r, 1), cancellationToken))
            .Concat(await QueryAsync(sql, ModuleUsesSql, r => Use(new ObjectRef(ModuleKind(r.GetString(4)), r.GetString(0)), r, 1) with
            {
                Blocks = r.GetBoolean(5),
            }, cancellationToken))
            .Distinct()
            .ToList();

        return new TypeDependencies(
            uses,
            await QueryAsync(sql, PermissionsSql, r => new ObjectPermission(
                Owner(r.GetString(0), r.GetString(1), null), r.GetString(2), r.GetString(3),
                r.GetString(4).Trim() switch
                {
                    "D" => PermissionState.Deny,
                    "W" => PermissionState.GrantWithGrantOption,
                    _ => PermissionState.Grant,
                },
                Text(r, 5)), cancellationToken),
            await QueryAsync(sql, NotRebuildableSql, r => Owner(r.GetString(0), r.GetString(1), null), cancellationToken),
            await QueryAsync(sql, SettingsSql, r => new ModuleSettings(
                Owner(r.GetString(0), r.GetString(1), null), r.GetBoolean(2), r.GetBoolean(3)), cancellationToken));
    }

    // 使用者的三個欄位：sys.objects.type、名稱、欄位或 constraint 名稱
    private static ObjectUse Use(ObjectRef used, DbDataReader r, int i) =>
        new(used, Owner(r.GetString(i), r.GetString(i + 1), Text(r, i + 2)));

    private static ObjectRef TypeRef(string name) => new(SchemaObjectKind.Type, name);

    private static ObjectRef Owner(string type, string name, string? child) => type.Trim() switch
    {
        "TT" => TypeRef(name),
        "U" => new ObjectRef(SchemaObjectKind.Table, name, SchemaChildKind.Column, child),
        "C" or "D" => new ObjectRef(SchemaObjectKind.Table, name, SchemaChildKind.Constraint, child),
        _ => new ObjectRef(ModuleKind(type), name),
    };

    private static SchemaObjectKind ModuleKind(string type) => type.Trim() switch
    {
        "P" or "PC" => SchemaObjectKind.Procedure,
        "V" => SchemaObjectKind.View,
        "TR" or "TA" => SchemaObjectKind.Trigger,
        _ => SchemaObjectKind.Function,
    };

    private sealed record IndexColumn(
        string Type, string Name, bool IsPrimaryKey, bool IsUniqueConstraint, bool IsUnique, bool IsClustered,
        bool IgnoreDuplicateKey, string? Filter, string Column, bool IsDescending, bool IsIncluded);

    private static string IndexText(IReadOnlyList<IndexColumn> columns)
    {
        var i = columns[0];
        var keys = string.Join(", ", columns.Where(c => !c.IsIncluded).Select(c => c.Column + (c.IsDescending ? " DESC" : "")));
        var included = string.Join(", ", columns.Where(c => c.IsIncluded).Select(c => c.Column));
        var clustered = i.IsClustered ? "CLUSTERED" : "NONCLUSTERED";
        var kind = i.IsPrimaryKey ? $"PRIMARY KEY {clustered}"
            : i.IsUniqueConstraint ? $"UNIQUE {clustered}"
            : $"INDEX {i.Name} {(i.IsUnique ? "UNIQUE " : "")}{clustered}";
        return $"{kind} ({keys})"
            + (included == "" ? "" : $" INCLUDE ({included})")
            + (i.Filter is null ? "" : $" WHERE {i.Filter}")
            + (i.IgnoreDuplicateKey ? " WITH (IGNORE_DUP_KEY = ON)" : "");
    }

    private static string ColumnText(DbDataReader r)
    {
        var name = r.GetString(2);
        var nullability = Nullability(r.GetBoolean(8));
        if (Text(r, 9) is { } expression)
        {
            return $"{name} AS {expression}" + (r.GetBoolean(10) ? " PERSISTED" + (r.GetBoolean(8) ? "" : " NOT NULL") : "");
        }

        // 使用 alias type 的欄位，長度與精度由 alias type 決定
        var type = r.GetBoolean(4) ? r.GetString(3) : TypeText(r.GetString(3), Int32(r, 5), Int32(r, 6), Int32(r, 7));
        return $"{name} {type}"
            + (Text(r, 11) is { } collation ? $" COLLATE {collation}" : "")
            + (r.IsDBNull(12) ? "" : $" IDENTITY({r.GetDecimal(12)}, {r.GetDecimal(13)})")
            + $" {nullability}"
            + (r.GetBoolean(14) ? " ROWGUIDCOL" : "")
            + (Text(r, 15) is { } @default ? $" DEFAULT {@default}" : "");
    }

    private static string Nullability(bool isNullable) => isNullable ? "NULL" : "NOT NULL";

    // nchar、nvarchar 的 max_length 是 byte 數；-1 表示 max。時間型別的小數秒精度預設為 7
    private static string TypeText(string name, int maxLength, int precision, int scale) => name switch
    {
        "varchar" or "char" or "varbinary" or "binary" => $"{name}({(maxLength == -1 ? "max" : maxLength)})",
        "nvarchar" or "nchar" => $"{name}({(maxLength == -1 ? "max" : maxLength / 2)})",
        "decimal" or "numeric" => $"{name}({precision}, {scale})",
        "datetime2" or "time" or "datetimeoffset" when scale != 7 => $"{name}({scale})",
        _ => name,
    };

    private const string AliasTypesSql = """
        SELECT s.name + '.' + t.name, QUOTENAME(s.name) + '.' + QUOTENAME(t.name), bt.name,
               t.max_length, t.precision, t.scale, t.is_nullable
        FROM sys.types t
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.types bt ON bt.user_type_id = t.system_type_id
        WHERE t.is_user_defined = 1 AND t.is_table_type = 0 AND t.is_assembly_type = 0
        """;

    // COLLATE 只在和資料庫的預設不同時才寫
    private const string TableTypeColumnsSql = """
        SELECT s.name + '.' + tt.name, QUOTENAME(s.name) + '.' + QUOTENAME(tt.name), QUOTENAME(c.name),
               CASE WHEN ty.is_user_defined = 1 THEN QUOTENAME(SCHEMA_NAME(ty.schema_id)) + '.' + QUOTENAME(ty.name) ELSE ty.name END,
               ty.is_user_defined, c.max_length, c.precision, c.scale, c.is_nullable,
               cc.definition, cc.is_persisted,
               CASE WHEN c.collation_name <> CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS sysname) THEN c.collation_name END,
               CAST(ident.seed_value AS decimal(28, 0)), CAST(ident.increment_value AS decimal(28, 0)),
               c.is_rowguidcol, dc.definition
        FROM sys.table_types tt
        JOIN sys.schemas s ON s.schema_id = tt.schema_id
        JOIN sys.columns c ON c.object_id = tt.type_table_object_id
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id
        LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
        LEFT JOIN sys.identity_columns ident ON ident.object_id = c.object_id AND ident.column_id = c.column_id
        LEFT JOIN sys.default_constraints dc ON dc.parent_object_id = c.object_id AND dc.parent_column_id = c.column_id
        WHERE tt.is_user_defined = 1 AND tt.is_memory_optimized = 0
        ORDER BY s.name, tt.name, c.column_id
        """;

    private const string TableTypeIndexesSql = """
        SELECT s.name + '.' + tt.name, QUOTENAME(i.name), i.is_primary_key, i.is_unique_constraint, i.is_unique, i.type,
               i.ignore_dup_key, i.filter_definition, QUOTENAME(c.name), ic.is_descending_key, ic.is_included_column
        FROM sys.table_types tt
        JOIN sys.schemas s ON s.schema_id = tt.schema_id
        JOIN sys.indexes i ON i.object_id = tt.type_table_object_id AND i.type IN (1, 2)
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE tt.is_user_defined = 1 AND tt.is_memory_optimized = 0
        ORDER BY i.object_id, i.index_id, ic.is_included_column, ic.key_ordinal, ic.index_column_id
        """;

    private const string TableTypeChecksSql = """
        SELECT s.name + '.' + tt.name, cc.definition
        FROM sys.table_types tt
        JOIN sys.schemas s ON s.schema_id = tt.schema_id
        JOIN sys.check_constraints cc ON cc.parent_object_id = tt.type_table_object_id
        WHERE tt.is_user_defined = 1 AND tt.is_memory_optimized = 0
        """;

    // 欄位使用 Type：table、table type，以及 view、function 的輸出欄位
    private const string TypeColumnsSql = """
        SELECT ts.name + '.' + ty.name, o.type,
               CASE WHEN tt.user_type_id IS NULL THEN os.name + '.' + o.name ELSE SCHEMA_NAME(tt.schema_id) + '.' + tt.name END,
               CASE WHEN o.type = 'U' THEN c.name END
        FROM sys.columns c
        JOIN sys.types ty ON ty.user_type_id = c.user_type_id AND ty.is_user_defined = 1 AND ty.is_assembly_type = 0
        JOIN sys.schemas ts ON ts.schema_id = ty.schema_id
        JOIN sys.objects o ON o.object_id = c.object_id
        JOIN sys.schemas os ON os.schema_id = o.schema_id
        LEFT JOIN sys.table_types tt ON tt.type_table_object_id = c.object_id
        """;

    // 參數與回傳值使用 Type；只在內容中宣告變數時，不影響刪除 Type
    private const string TypeParametersSql = """
        SELECT ts.name + '.' + ty.name, o.type, os.name + '.' + o.name, CAST(NULL AS sysname)
        FROM sys.parameters p
        JOIN sys.types ty ON ty.user_type_id = p.user_type_id AND ty.is_user_defined = 1 AND ty.is_assembly_type = 0
        JOIN sys.schemas ts ON ts.schema_id = ty.schema_id
        JOIN sys.objects o ON o.object_id = p.object_id
        JOIN sys.schemas os ON os.schema_id = o.schema_id
        """;

    // 使用 function、view 的物件；schema-bound（包含 constraint 與 computed column）時不能刪除被使用的物件
    private const string ModuleUsesSql = """
        SELECT us.name + '.' + u.name, o.type,
               COALESCE(ps.name + '.' + po.name, os.name + '.' + o.name),
               CASE WHEN o.type = 'U' THEN c.name WHEN o.type IN ('C', 'D') THEN o.name END,
               u.type, d.is_schema_bound_reference
        FROM sys.sql_expression_dependencies d
        JOIN sys.objects u ON u.object_id = d.referenced_id AND u.type IN ('FN', 'IF', 'TF', 'V')
        JOIN sys.schemas us ON us.schema_id = u.schema_id
        JOIN sys.objects o ON o.object_id = d.referencing_id
        JOIN sys.schemas os ON os.schema_id = o.schema_id
        LEFT JOIN sys.objects po ON po.object_id = o.parent_object_id AND o.type IN ('C', 'D')
        LEFT JOIN sys.schemas ps ON ps.schema_id = po.schema_id
        LEFT JOIN sys.columns c ON o.type = 'U' AND c.object_id = o.object_id AND c.column_id = d.referencing_minor_id
        WHERE d.referenced_class = 1 AND d.referencing_class = 1 AND d.referenced_id <> d.referencing_id
        """;

    private const string PermissionsSql = """
        SELECT o.type, s.name + '.' + o.name, p.permission_name, g.name, p.state, c.name
        FROM sys.database_permissions p
        JOIN sys.objects o ON o.object_id = p.major_id AND o.type IN ('P', 'FN', 'IF', 'TF', 'V')
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        JOIN sys.database_principals g ON g.principal_id = p.grantee_principal_id
        LEFT JOIN sys.columns c ON c.object_id = p.major_id AND c.column_id = p.minor_id AND p.minor_id > 0
        WHERE p.class = 1 AND p.state <> 'R' AND o.is_ms_shipped = 0
        UNION ALL
        SELECT 'TT', s.name + '.' + t.name, p.permission_name, g.name, p.state, NULL
        FROM sys.database_permissions p
        JOIN sys.types t ON t.user_type_id = p.major_id
        JOIN sys.schemas s ON s.schema_id = t.schema_id
        JOIN sys.database_principals g ON g.principal_id = p.grantee_principal_id
        WHERE p.class = 6 AND p.state <> 'R'
        ORDER BY 2, 4, 3
        """;

    // 沒有定義文字（加密、CLR）、natively compiled、trigger，以及有 index 或 trigger 的 view：重建後無法恢復原狀
    private const string NotRebuildableSql = """
        SELECT o.type, s.name + '.' + o.name
        FROM sys.objects o
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        LEFT JOIN sys.sql_modules m ON m.object_id = o.object_id
        WHERE o.is_ms_shipped = 0
          AND (o.type IN ('PC', 'FS', 'FT', 'AF', 'TR', 'TA')
               OR o.type IN ('P', 'FN', 'IF', 'TF', 'V') AND (m.definition IS NULL OR m.uses_native_compilation = 1)
               OR o.type = 'V' AND (EXISTS (SELECT 1 FROM sys.indexes i WHERE i.object_id = o.object_id)
                                    OR EXISTS (SELECT 1 FROM sys.triggers t WHERE t.parent_id = o.object_id)))
        UNION ALL
        SELECT 'TT', s.name + '.' + tt.name
        FROM sys.table_types tt
        JOIN sys.schemas s ON s.schema_id = tt.schema_id
        WHERE tt.is_memory_optimized = 1
        """;

    private const string SettingsSql = """
        SELECT o.type, s.name + '.' + o.name, m.uses_ansi_nulls, m.uses_quoted_identifier
        FROM sys.sql_modules m
        JOIN sys.objects o ON o.object_id = m.object_id AND o.type IN ('P', 'FN', 'IF', 'TF', 'V')
        JOIN sys.schemas s ON s.schema_id = o.schema_id
        WHERE o.is_ms_shipped = 0 AND (m.uses_ansi_nulls = 0 OR m.uses_quoted_identifier = 0)
        """;
}
