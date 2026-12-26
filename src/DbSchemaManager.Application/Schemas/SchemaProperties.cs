using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>子項明細的「屬性｜值」；比對頁的明細與專案 Schema 頁共用。</summary>
public static class SchemaProperties
{
    public const string None = "—";
    public const string Description = "描述";
    public const string NoSetting = "無";

    private const string Identity = "IDENTITY";
    private const string Expression = "運算式";
    private const string Persisted = "PERSISTED";
    private const string Clustered = "CLUSTERED";
    private const string NonClustered = "NONCLUSTERED";
    private const string Include = "INCLUDE";
    private const string Filter = "篩選條件";
    private const string OnDelete = "ON DELETE";
    private const string OnUpdate = "ON UPDATE";

    private static readonly HashSet<string> SqlServerOnly = [Persisted, Clustered, NonClustered, Include, Filter, OnUpdate];

    /// <summary>只有 SQL Server 有的設定；跨資料庫種類時不算差異。</summary>
    public static bool IsSqlServerOnly(string name) => SqlServerOnly.Contains(name);

    /// <summary>沒有使用的設定（值為「無」）不需要顯示。</summary>
    public static IReadOnlyList<(string Name, string Value)> Used(IReadOnlyList<(string Name, string Value)> properties) =>
        properties.Where(p => p.Value != NoSetting).ToList();

    /// <summary>屬於 column 的哪一部分；拆成兩項的差異只顯示該部分的屬性。</summary>
    public static bool BelongsTo(string name, ColumnPart part) => name switch
    {
        Identity => part == ColumnPart.Identity,
        Expression or Persisted => part == ColumnPart.Expression,
        Description => part is ColumnPart.Description or ColumnPart.Type,
        _ => part is ColumnPart.Type or ColumnPart.Expression,
    };

    public static IReadOnlyList<(string Name, string Value)> Of(Column c) =>
    [
        ("dbType", c.DataType.DbType),
        ("type", c.DataType.Type.ToString().ToLowerInvariant()),
        ("Length", c.DataType.Length?.ToString() ?? None),
        ("Precision", c.DataType.Precision?.ToString() ?? None),
        ("Scale", c.DataType.Scale?.ToString() ?? None),
        ("Unicode", c.DataType.Unicode switch { true => "是", false => "否", null => None }),
        ("Nullable", c.IsNullable ? "NULL" : "NOT NULL"),
        (Identity, c.Identity is { } i ? SettingText.Of(i) : NoSetting),
        (Expression, c.Computed?.Expression ?? NoSetting),
        (Persisted, Flag(c.Computed is { IsPersisted: true })),
        (Description, c.Description ?? None),
    ];

    public static IReadOnlyList<(string Name, string Value)> Of(TableIndex i) =>
    [
        ("Columns", SettingText.Columns(i)),
        ("Unique", i.IsUnique ? "是" : "否"),
        (Clustered, Flag(i.IsClustered)),
        (Include, i.IncludedColumns.Count == 0 ? NoSetting : SettingText.Included(i)),
        (Filter, i.Filter ?? NoSetting),
    ];

    public static IReadOnlyList<(string Name, string Value)> Of(PrimaryKey k) =>
        [("Columns", Columns(k.Columns)), (NonClustered, Flag(k.IsNonClustered))];

    /// <param name="withoutSchema">true 時參照 table 不顯示 schema（跨資料庫比對）。</param>
    public static IReadOnlyList<(string Name, string Value)> Of(ForeignKey f, bool withoutSchema = false) =>
    [
        ("Columns", Columns(f.Columns)),
        ("參照 table", withoutSchema ? SchemaNames.Unqualified(f.ReferencedTable) : f.ReferencedTable),
        ("參照欄位", Columns(f.ReferencedColumns)),
        (OnDelete, Action(f.OnDelete)),
        (OnUpdate, Action(f.OnUpdate)),
    ];

    private static string Flag(bool value) => value ? "是" : NoSetting;

    private static string Action(ReferentialAction action) =>
        action == ReferentialAction.NoAction ? NoSetting : SettingText.Of(action);

    public static IReadOnlyList<(string Name, string Value)> Of(TableConstraint c) =>
    [
        ("種類", c.Kind.ToString()),
        ("Columns", c.Columns.Count == 0 ? None : Columns(c.Columns)),
        ("運算式", string.IsNullOrWhiteSpace(c.Expression) ? None : c.Expression.Replace("\r\n", "\n").TrimEnd()),
    ];

    public static string Columns(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";
}
