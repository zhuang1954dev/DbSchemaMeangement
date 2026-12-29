using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <summary>明細表的一列；<paramref name="IsDifferent"/> 為 true 時兩邊的值不同。</summary>
public sealed record PropertyRow(string Name, string Base, string Target, bool IsDifferent = false);

public abstract record DiffDetail;

/// <summary>子項的「屬性｜基準｜目標」表；只存在一邊時，另一邊每一列都是 <see cref="DiffDetails.Missing"/>。</summary>
public sealed record PropertyDetail(IReadOnlyList<PropertyRow> Rows) : DiffDetail;

/// <summary>整個新增或刪除的 table：存在那一邊的欄位，以及 key、index、constraint 的摘要。</summary>
public sealed record TableOutlineDetail(IReadOnlyList<PropertyRow> Columns, IReadOnlyList<string> Others) : DiffDetail;

/// <summary>程式物件兩邊的完整定義；不存在的一邊為 null。</summary>
public sealed record DefinitionDetail(string? Base, string? Target) : DiffDetail;

/// <summary>從兩邊的 schema 取出差異項目的完整內容，供明細與差異說明使用。</summary>
public sealed class DiffDetails(DatabaseSchema baseSchema, DatabaseSchema targetSchema)
{
    public const string Missing = "（不存在）";

    private readonly bool _cross = baseSchema.Kind != targetSchema.Kind;

    private readonly SchemaLookup _lookup = new(baseSchema.Kind != targetSchema.Kind);

    private StringComparer Names => _lookup.Names;

    public DiffDetail Of(SchemaDifference d)
    {
        if (d.ChildKind is SchemaChildKind.Definition)
        {
            return new DefinitionDetail(d.BaseText, d.TargetText);
        }

        var b = _lookup.FindTable(baseSchema, d.ObjectName);
        var t = _lookup.FindTable(targetSchema, d.ObjectName);
        if (d.ChildKind is null)
        {
            return Outline((b ?? t)!);
        }

        return new PropertyDetail(Properties(d, b, t));
    }

    /// <summary>
    /// 列在樹節點旁的一句說明：修改時寫出不同的屬性（例如 <c>Length：100 → 200</c>）；
    /// 新增、刪除時寫出存在那一邊的摘要；整個 table 寫出欄位數。
    /// </summary>
    public string Hint(SchemaDifference d)
    {
        if (d.ChildKind is SchemaChildKind.Definition)
        {
            return "";
        }

        if (d.ChildKind is null)
        {
            var table = _lookup.FindTable(baseSchema, d.ObjectName) ?? _lookup.FindTable(targetSchema, d.ObjectName);
            return table is null ? "整個 table" : $"整個 table（{table.Columns.Count} 個欄位）";
        }

        if (d.Kind != DifferenceKind.Modified)
        {
            return d.BaseText ?? d.TargetText ?? "";
        }

        var rows = Properties(d, _lookup.FindTable(baseSchema, d.ObjectName), _lookup.FindTable(targetSchema, d.ObjectName));
        return string.Join("；", rows.Where(r => r.IsDifferent).Select(r => $"{r.Name}：{OneLine(r.Target)} → {OneLine(r.Base)}"));
    }

    /// <summary>描述可能有多行；差異說明只有一行。</summary>
    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    private List<PropertyRow> Properties(SchemaDifference d, Table? b, Table? t)
    {
        var name = d.ChildName ?? "";
        var rows = d.ChildKind switch
        {
            SchemaChildKind.Column => Rows(Find(b?.Columns, name, c => c.Name), Find(t?.Columns, name, c => c.Name), SchemaProperties.Of),
            SchemaChildKind.Index => Rows(Find(b?.Indexes, name, i => i.Name), Find(t?.Indexes, name, i => i.Name), SchemaProperties.Of),
            SchemaChildKind.PrimaryKey => Rows(b?.PrimaryKey, t?.PrimaryKey, SchemaProperties.Of),
            SchemaChildKind.ForeignKey => Rows(Find(b?.ForeignKeys, name, f => f.Name), Find(t?.ForeignKeys, name, f => f.Name), f => SchemaProperties.Of(f, _cross)),
            _ => Rows(
                b is null ? null : _lookup.FindConstraint(b, d),
                t is null ? null : _lookup.FindConstraint(t, d),
                SchemaProperties.Of),
        };
        return d.Part is { } part ? rows.Where(r => SchemaProperties.BelongsTo(r.Name, part)).ToList() : rows;
    }

    private List<PropertyRow> Rows<T>(T? b, T? t, Func<T, IReadOnlyList<(string Name, string Value)>> props)
        where T : class
    {
        var bp = b is null ? null : props(b);
        var tp = t is null ? null : props(t);
        var names = (bp ?? tp ?? []).Select(p => p.Name).ToList();
        return names.Select((n, i) =>
        {
            var bv = bp?[i].Value ?? Missing;
            var tv = tp?[i].Value ?? Missing;
            var different = bp is not null && tp is not null && IsDifferent(n, bv, tv, b, t);
            return new PropertyRow(n, bv, tv, different);
        }).Where(r => !IsUnused(r)).ToList();

        // 兩邊都沒有使用的設定（IDENTITY、運算式等）不列出
        static bool IsUnused(PropertyRow r) =>
            (r.Base, r.Target) is (SchemaProperties.NoSetting or Missing, SchemaProperties.NoSetting or Missing);
    }

    private bool IsDifferent<T>(string name, string b, string t, T? bo, T? to)
    {
        // 跨 DB 依通用型別比對，原始型別不同不算差異；通用型別為 other 時才比原始型別
        if (_cross && name == "dbType" && bo is Column bc && to is Column tc)
        {
            return (bc.DataType.Type == GenericType.Other || tc.DataType.Type == GenericType.Other)
                   && !string.Equals(b, t, StringComparison.OrdinalIgnoreCase);
        }

        if (_cross && SchemaProperties.IsSqlServerOnly(name))
        {
            return false;
        }

        if (name == SchemaProperties.Description && bo is Column { Description: var bd } && to is Column { Description: var td })
        {
            return bd != td;
        }

        if (name == SchemaProperties.Identity && bo is Column { Identity: { } bi } && to is Column { Identity: { } ti }
            && SchemaComparer.IgnoresIdentityStart(baseSchema.Kind, targetSchema.Kind))
        {
            return bi with { Seed = ti.Seed } != ti;
        }

        return !Names.Equals(b, t);
    }

    private static TableOutlineDetail Outline(Table table)
    {
        var columns = table.Columns
            .Select(c => new PropertyRow(c.Name, Describe(c), ""))
            .ToList();
        var others = new List<string>();
        if (table.PrimaryKey is { } pk)
        {
            others.Add($"Primary Key：{pk.Name} {Columns(pk.Columns)}{(pk.IsNonClustered ? " NONCLUSTERED" : "")}");
        }

        others.AddRange(table.Indexes.Select(i => $"Index：{i.Name} {SettingText.Of(i)}"));
        others.AddRange(table.ForeignKeys.Select(f => $"Foreign Key：{f.Name} {Columns(f.Columns)} → {f.ReferencedTable}{Columns(f.ReferencedColumns)}{SettingText.Of(f)}"));
        others.AddRange(table.Constraints.Select(c => $"Constraint ({c.Kind})：{c.Name} {c.Expression}".TrimEnd()));
        return new TableOutlineDetail(columns, others);
    }

    internal static string Describe(Column c)
    {
        var type = c.DataType;
        var size = type.Length is { } l ? $"({l})"
            : type.Precision is { } p ? (type.Scale is { } s ? $"({p},{s})" : $"({p})")
            : "";
        var name = type.DbType.Contains('(') ? type.DbType : type.DbType + size;
        var description = c.Description is null ? "" : $"，描述：{c.Description}";
        return $"{name} {(c.IsNullable ? "NULL" : "NOT NULL")}{SettingText.Of(c)}{description}";
    }

    private T? Find<T>(IEnumerable<T>? items, string name, Func<T, string> key) where T : class =>
        items?.FirstOrDefault(x => Names.Equals(key(x), name));

    private static string Columns(IReadOnlyList<string> columns) => SchemaProperties.Columns(columns);
}
