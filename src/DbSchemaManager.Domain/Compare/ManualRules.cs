using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>
/// 判斷差異是否需手動處理（ADR 0008）：工具產生 SQL，但「執行更新」不執行。回傳原因；可以由工具執行時為 null。
/// 相同種類的資料庫之間，新增的項目都由工具執行。
/// </summary>
/// <param name="output">產生的 SQL 是哪一種資料庫的語法。</param>
/// <param name="foreign">基準的資料庫種類和 <paramref name="output"/> 不同，設定需要換算。</param>
internal sealed class ManualRules(DatabaseKind output, bool foreign)
{
    private const string Run = "請檢查 SQL 後自行執行";

    private string Computed => output == DatabaseKind.Oracle ? "virtual column" : "computed column";

    public string? AddedTable(Table table)
    {
        if (!foreign)
        {
            return null;
        }

        var settings = table.Columns.Select(ColumnSetting)
            .Concat([table.PrimaryKey is { IsNonClustered: true } pk ? $"{pk.Name} 為 NONCLUSTERED" : null])
            .Concat(table.Indexes.SelectMany(i => IndexSettings(i).Select(s => $"{i.Name} {s}")))
            .Concat(table.ForeignKeys.SelectMany(f => ForeignKeySettings(f).Select(s => $"{f.Name} {s}")))
            .OfType<string>()
            .ToList();
        return settings.Count == 0 ? null : $"{string.Join("、", settings)}，{Run}";
    }

    public string? AddedColumn(Column column) => foreign && ColumnSetting(column) is { } setting ? $"{setting}，{Run}" : null;

    public string? PrimaryKey(PrimaryKey? b, PrimaryKey? t) =>
        b is null || !foreign && t is null ? null
        : !b.IsNonClustered && t is not { IsNonClustered: true } ? null
        : t is null ? $"primary key 使用 NONCLUSTERED，{Run}"
        : "primary key 使用 NONCLUSTERED，要刪除並重建";

    /// <param name="includeOrderOnly">兩邊只有 INCLUDE 欄位的順序不同。</param>
    public string? Index(TableIndex? b, TableIndex? t, bool includeOrderOnly)
    {
        if (b is null || !foreign && t is null)
        {
            return null;
        }

        if (includeOrderOnly)
        {
            return "INCLUDE 順序不同，要刪除並重建 index";
        }

        var settings = IndexSettings(b).ToList();
        if (t is null)
        {
            return settings.Count == 0 ? null : $"index {string.Join("、", settings)}，{Run}";
        }

        settings.AddRange(IndexSettings(t).Where(s => !settings.Contains(s)));
        if (settings.Count == 0)
        {
            return null;
        }

        var reason = !b.DescendingColumns.SequenceEqual(t.DescendingColumns) ? "排序不同"
            : b.IsClustered != t.IsClustered ? "CLUSTERED 不同"
            : $"index {string.Join("、", settings)}";
        return $"{reason}，要刪除並重建 index";
    }

    public string? ForeignKey(ForeignKey? b, ForeignKey? t)
    {
        if (b is null || !foreign && t is null)
        {
            return null;
        }

        var settings = ForeignKeySettings(b).Union(t is null ? [] : ForeignKeySettings(t)).ToList();
        return settings.Count == 0 ? null
            : $"foreign key {string.Join("、", settings)}，{(t is null ? Run : "要刪除並重建")}";
    }

    /// <summary>兩邊都有的 IDENTITY 或只有一邊有 IDENTITY 的欄位。</summary>
    public string Identity(Column b, Column t, bool ignoreStart) =>
        output != DatabaseKind.Oracle ? "IDENTITY 不同，要在 SSMS 重建 table"
        : t.Identity is null ? "一般欄位不能改成 IDENTITY，要重建 table"
        : b.Identity is null ? $"移除 IDENTITY 後無法再加回來，{Run}"
        : !ignoreStart && b.Identity.Seed != t.Identity.Seed ? "IDENTITY 的起始值不同，修改後會重新編號，可能與現有資料重複"
        : $"IDENTITY 不同，{Run}";

    /// <summary>
    /// 任一邊是 computed column、不能只修改 PERSISTED 的欄位。一般欄位與 computed column 互換，以及 SQL Server
    /// 修改運算式時，欄位要刪除並重建。
    /// </summary>
    public (string Reason, bool Rebuild) Expression(Column b, Column t) =>
        t.Computed is null ? ($"一般欄位改成 {Computed}，要刪除並重建欄位，原本的資料會消失", true)
        : b.Computed is null ? ($"{Computed} 改成一般欄位，要刪除並重建欄位，新欄位沒有資料", true)
        : output == DatabaseKind.Oracle ? ($"運算式不同，{Run}", false)
        : ("運算式不同，要刪除並重建欄位", true);

    /// <summary>修改 Type 要刪除並重建；使用它的物件中有工具不能重建的，就需手動處理。</summary>
    public string? ModifiedType(string name, DatabaseSchema target)
    {
        if (foreign || target.Kind != output || target.TypeDependencies is not { } dependencies)
        {
            return null;
        }

        var blockers = dependencies.BlockersOf(new ObjectRef(SchemaObjectKind.Type, name));
        return blockers.Count == 0 ? null
            : $"{string.Join("、", blockers.Select(o => o.DisplayName))} 使用這個 Type，要先處理後才能刪除並重建 Type";
    }

    private string? ColumnSetting(Column c) =>
        c.Identity is not null ? $"{c.Name} 為 IDENTITY"
        : c.Computed is not null ? $"{c.Name} 為 {Computed}"
        : null;

    private IEnumerable<string> IndexSettings(TableIndex i)
    {
        if (i.DescendingColumns.Count > 0)
        {
            yield return "使用 DESC";
        }

        if (i.IsClustered)
        {
            yield return "使用 CLUSTERED";
        }

        if (foreign && i.Filter is not null)
        {
            yield return "使用篩選條件";
        }

        if (foreign && i.IncludedColumns.Count > 0)
        {
            yield return "使用 INCLUDE";
        }
    }

    private IEnumerable<string> ForeignKeySettings(ForeignKey f)
    {
        if (f.OnUpdate != ReferentialAction.NoAction)
        {
            yield return "使用 ON UPDATE";
        }

        if (foreign && f.OnDelete == ReferentialAction.SetDefault)
        {
            yield return "使用 ON DELETE SET DEFAULT";
        }
    }
}
