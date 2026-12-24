namespace DbSchemaManager.Domain.Schema;

/// <summary>物件名稱的配對規則。</summary>
public static class SchemaNames
{
    /// <summary>去掉 schema 前綴：<c>dbo.Customer</c> → <c>Customer</c>。</summary>
    public static string Unqualified(string name) => name[(name.LastIndexOf('.') + 1)..];

    /// <summary>不同種類的資料庫（<paramref name="cross"/>）名稱不分大小寫，相同種類區分大小寫。</summary>
    public static StringComparer Comparer(bool cross) => cross ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
