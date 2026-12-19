using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Browse;

/// <summary>瀏覽頁 table 欄位表的一列；<paramref name="Key"/> 為 PK、FK、「PK, FK」或「-」。</summary>
public sealed record BrowseColumn(string Name, string Type, string Nullable, string Key);

public static class SchemaBrowser
{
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
                keys.Count == 0 ? "-" : string.Join(", ", keys));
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
