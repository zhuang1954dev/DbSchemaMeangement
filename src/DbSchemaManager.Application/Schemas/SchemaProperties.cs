using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>子項明細的「屬性｜值」；比對頁的明細與專案 Schema 頁共用。</summary>
public static class SchemaProperties
{
    public const string None = "—";
    public const string Description = "描述";

    public static IReadOnlyList<(string Name, string Value)> Of(Column c) =>
    [
        ("dbType", c.DataType.DbType),
        ("type", c.DataType.Type.ToString().ToLowerInvariant()),
        ("Length", c.DataType.Length?.ToString() ?? None),
        ("Precision", c.DataType.Precision?.ToString() ?? None),
        ("Scale", c.DataType.Scale?.ToString() ?? None),
        ("Unicode", c.DataType.Unicode switch { true => "是", false => "否", null => None }),
        ("Nullable", c.IsNullable ? "NULL" : "NOT NULL"),
        (Description, c.Description ?? None),
    ];

    public static IReadOnlyList<(string Name, string Value)> Of(TableIndex i) =>
        [("Columns", Columns(i.Columns)), ("Unique", i.IsUnique ? "是" : "否")];

    public static IReadOnlyList<(string Name, string Value)> Of(PrimaryKey k) => [("Columns", Columns(k.Columns))];

    /// <param name="withoutSchema">true 時參照 table 不顯示 schema（跨資料庫比對）。</param>
    public static IReadOnlyList<(string Name, string Value)> Of(ForeignKey f, bool withoutSchema = false) =>
    [
        ("Columns", Columns(f.Columns)),
        ("參照 table", withoutSchema ? Unqualified(f.ReferencedTable) : f.ReferencedTable),
        ("參照欄位", Columns(f.ReferencedColumns)),
    ];

    public static IReadOnlyList<(string Name, string Value)> Of(TableConstraint c) =>
    [
        ("種類", c.Kind.ToString()),
        ("Columns", c.Columns.Count == 0 ? None : Columns(c.Columns)),
        ("運算式", string.IsNullOrWhiteSpace(c.Expression) ? None : c.Expression.Replace("\r\n", "\n").TrimEnd()),
    ];

    public static string Columns(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";

    public static string Unqualified(string name) => name[(name.LastIndexOf('.') + 1)..];
}
