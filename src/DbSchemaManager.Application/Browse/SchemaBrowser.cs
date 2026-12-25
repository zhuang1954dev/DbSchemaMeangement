using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Browse;

/// <summary>瀏覽頁 table 欄位表的一列；<paramref name="Key"/> 為 PK、FK、「PK, FK」或「-」。</summary>
public sealed record BrowseColumn(string Name, string Type, string Nullable, string Key, string Description);

/// <summary>table 底下的分類：Columns、Keys、Indexes、Constraints。</summary>
public enum BrowseCategory
{
    Columns,
    Keys,
    Indexes,
    Constraints,
}

public sealed record BrowseProperty(string Name, string Value);

/// <summary>
/// table 底下的一個子項；<paramref name="Name"/> 為樹上顯示的名稱，key 與 constraint 後面註明種類，
/// 例如「FK_Orders_Customer（Foreign Key）」；<paramref name="Type"/> 為明細標題的類型（Column、Key、Index、Constraint）。
/// </summary>
public sealed record BrowseChild(BrowseCategory Category, string Type, string Name, IReadOnlyList<BrowseProperty> Properties);

/// <summary>專案 Schema 頁的一個物件：table 有 <paramref name="Table"/> 與子項，程式物件有 <paramref name="Definition"/>。</summary>
public sealed record BrowseObject(
    SchemaObjectKind Kind, string Name, Table? Table, string? Definition, IReadOnlyList<BrowseChild> Children)
{
    /// <summary>搜尋比對名稱與內容（定義、子項名稱與屬性值），不分大小寫。</summary>
    public bool Matches(string search) =>
        search.Length == 0
        || Contains(Name, search)
        || (Definition is not null && Contains(Definition, search))
        || Children.Any(c => Contains(c.Name, search) || c.Properties.Any(p => Contains(p.Value, search)));

    private static bool Contains(string text, string search) => text.Contains(search, StringComparison.OrdinalIgnoreCase);
}

public static class SchemaBrowser
{
    /// <summary>依物件類型列出 schema 的所有物件。</summary>
    public static IReadOnlyList<BrowseObject> Objects(DatabaseSchema schema) =>
    [
        .. schema.Sequences.Select(s => Program(SchemaObjectKind.Sequence, s.Name, s.Definition)),
        .. schema.Tables.Select(t => new BrowseObject(SchemaObjectKind.Table, t.Name, t, null, Children(t))),
        .. schema.Views.Select(v => Program(SchemaObjectKind.View, v.Name, v.Definition)),
        .. schema.Procedures.Select(p => Program(SchemaObjectKind.Procedure, p.Name, p.Definition)),
        .. schema.Functions.Select(f => Program(SchemaObjectKind.Function, f.Name, f.Definition)),
        .. schema.Packages.Select(p => Program(SchemaObjectKind.Package, p.Name, p.Definition)),
        .. schema.Triggers.Select(t => Program(SchemaObjectKind.Trigger, t.Name, t.Definition)),
        .. schema.Types.Select(t => Program(SchemaObjectKind.Type, t.Name, t.Definition)),
    ];

    private static BrowseObject Program(SchemaObjectKind kind, string name, string definition) =>
        new(kind, name, null, definition, []);

    private static List<BrowseChild> Children(Table table)
    {
        var children = new List<BrowseChild>();
        children.AddRange(table.Columns.Select(c => Child(BrowseCategory.Columns, "Column", c.Name, SchemaProperties.Used(SchemaProperties.Of(c)))));
        if (table.PrimaryKey is { } pk)
        {
            children.Add(Child(BrowseCategory.Keys, "Key", $"{pk.Name}（Primary Key）", SchemaProperties.Used(SchemaProperties.Of(pk))));
        }

        children.AddRange(table.ForeignKeys.Select(f =>
            Child(BrowseCategory.Keys, "Key", $"{f.Name}（Foreign Key）", SchemaProperties.Used(SchemaProperties.Of(f)))));
        children.AddRange(table.Indexes.Select(i => Child(BrowseCategory.Indexes, "Index", i.Name, SchemaProperties.Used(SchemaProperties.Of(i)))));
        children.AddRange(table.Constraints.Select(c =>
            Child(BrowseCategory.Constraints, "Constraint", $"{c.Name}（{c.Kind}）", SchemaProperties.Used(SchemaProperties.Of(c)))));
        return children;
    }

    private static BrowseChild Child(BrowseCategory category, string type, string name, IReadOnlyList<(string Name, string Value)> properties) =>
        new(category, type, name, properties.Select(p => new BrowseProperty(p.Name, p.Value)).ToList());

    public static IReadOnlyList<BrowseColumn> Columns(Table table)
    {
        var primary = table.PrimaryKey?.Columns.ToHashSet(StringComparer.Ordinal) ?? [];
        var foreign = table.ForeignKeys.SelectMany(f => f.Columns).ToHashSet(StringComparer.Ordinal);
        return table.Columns.Select(c =>
        {
            var keys = new List<string>();
            if (primary.Contains(c.Name))
            {
                keys.Add("PK");
            }

            if (foreign.Contains(c.Name))
            {
                keys.Add("FK");
            }

            return new BrowseColumn(c.Name, TypeName(c.DataType), c.IsNullable ? "Yes" : "No",
                keys.Count == 0 ? "-" : string.Join(", ", keys), c.Description ?? "-");
        }).ToList();
    }

    /// <summary>原始型別加上長度或精度，例如 <c>nvarchar(100)</c>、<c>decimal(18,2)</c>；原始型別已含括號時照原樣。</summary>
    public static string TypeName(ColumnType type)
    {
        if (type.DbType.Contains('('))
        {
            return type.DbType;
        }

        var size = type.Length is { } l ? $"({l})"
            : type.Precision is { } p ? (type.Scale is { } s ? $"({p},{s})" : $"({p})")
            : "";
        return type.DbType + size;
    }
}
