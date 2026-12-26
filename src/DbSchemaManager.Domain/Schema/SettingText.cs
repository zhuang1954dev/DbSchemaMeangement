namespace DbSchemaManager.Domain.Schema;

/// <summary>IDENTITY、運算式、index 與 foreign key 設定在差異摘要與明細中的文字；沒有設定時為空字串。</summary>
public static class SettingText
{
    /// <summary>例如 <c>(1,1)</c>、<c>(1,1) BY DEFAULT</c>。</summary>
    public static string Of(Identity i) =>
        $"({i.Seed},{i.Increment})" + (i.Generation == IdentityGeneration.Always ? "" : " " + Of(i.Generation));

    public static string Of(IdentityGeneration generation) => generation switch
    {
        IdentityGeneration.ByDefault => "BY DEFAULT",
        IdentityGeneration.ByDefaultOnNull => "BY DEFAULT ON NULL",
        _ => "ALWAYS",
    };

    /// <summary>接在型別後面，例如 <c> IDENTITY(1,1)</c>、<c> AS ([Qty]*[Price]) PERSISTED</c>。</summary>
    public static string Of(Column c) =>
        (c.Identity is { } i ? $" IDENTITY{Of(i)}" : "")
        + (c.Computed is { } e ? $" AS {e.Expression}{(e.IsPersisted ? " PERSISTED" : "")}" : "");

    /// <summary>例如 <c>UNIQUE (OrderDate DESC) INCLUDE (Amount) WHERE ([Status]=(1))</c>。</summary>
    public static string Of(TableIndex i) =>
        (i.IsUnique ? "UNIQUE " : "") + (i.IsClustered ? "CLUSTERED " : "") + Columns(i)
        + (i.IncludedColumns.Count == 0 ? "" : $" INCLUDE {Included(i)}")
        + (i.Filter is null ? "" : $" WHERE {i.Filter}");

    /// <summary>例如 <c>(CustomerId, OrderDate DESC)</c>。</summary>
    public static string Columns(TableIndex i) =>
        "(" + string.Join(", ", i.Columns.Select(c => i.DescendingColumns.Contains(c) ? c + " DESC" : c)) + ")";

    /// <summary>例如 <c>(OrderDate, Amount)</c>。</summary>
    public static string Included(TableIndex i) => "(" + string.Join(", ", i.IncludedColumns) + ")";

    /// <summary>接在參照的欄位後面，例如 <c> ON DELETE CASCADE</c>。</summary>
    public static string Of(ForeignKey f) =>
        (f.OnDelete == ReferentialAction.NoAction ? "" : $" ON DELETE {Of(f.OnDelete)}")
        + (f.OnUpdate == ReferentialAction.NoAction ? "" : $" ON UPDATE {Of(f.OnUpdate)}");

    public static string Of(ReferentialAction action) => action switch
    {
        ReferentialAction.Cascade => "CASCADE",
        ReferentialAction.SetNull => "SET NULL",
        ReferentialAction.SetDefault => "SET DEFAULT",
        _ => "NO ACTION",
    };
}
