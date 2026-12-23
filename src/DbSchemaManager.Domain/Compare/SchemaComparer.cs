using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>
/// 比對基準與目標兩份 schema，輸出要把目標更新成基準所需的差異清單。
/// 排序：物件類型 → 物件名稱 → 物件本身的列在前、子項在後（依子項類型、名稱）。
/// </summary>
public static class SchemaComparer
{
    public static IReadOnlyList<SchemaDifference> Compare(DatabaseSchema baseSchema, DatabaseSchema target) =>
        new Comparison(baseSchema.Kind != target.Kind).Run(baseSchema, target);

    /// <summary>型別、大小與 nullable 是否相同，不含描述；<paramref name="cross"/> 為兩邊是不同種類的資料庫。</summary>
    public static bool SameDefinition(Column b, Column t, bool cross) => new Comparison(cross).SameDefinition(b, t);
}

/// <summary>
/// 相同種類的資料庫依 <c>dbType</c> 比對、名稱區分大小寫；不同種類（<paramref name="cross"/>）依通用型別 <c>type</c> 比對，
/// 名稱不分大小寫，物件以不含 schema 前綴的名稱配對（例如 <c>dbo.Customer</c> 對 <c>public.customer</c>）。
/// </summary>
internal sealed class Comparison(bool cross)
{
    private readonly StringComparer _names = cross ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public IReadOnlyList<SchemaDifference> Run(DatabaseSchema baseSchema, DatabaseSchema target)
    {
        var result = new List<SchemaDifference>();

        foreach (var (name, b, t) in PairObjects(baseSchema.Tables, target.Tables, x => x.Name))
        {
            CompareTable(name, b, t, result);
        }

        ComparePrograms(SchemaObjectKind.View, baseSchema.Views.Select(x => (x.Name, x.Definition)), target.Views.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Procedure, baseSchema.Procedures.Select(x => (x.Name, x.Definition)), target.Procedures.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Function, baseSchema.Functions.Select(x => (x.Name, x.Definition)), target.Functions.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Trigger, baseSchema.Triggers.Select(x => (x.Name, x.Definition)), target.Triggers.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Type, baseSchema.Types.Select(x => (x.Name, x.Definition)), target.Types.Select(x => (x.Name, x.Definition)), result);

        return result;
    }

    private void CompareTable(string name, Table? b, Table? t, List<SchemaDifference> result)
    {
        if (t is null)
        {
            result.Add(new SchemaDifference(SchemaObjectKind.Table, name, null, null, DifferenceKind.Added));
            return;
        }

        if (b is null)
        {
            result.Add(new SchemaDifference(
                SchemaObjectKind.Table, name, null, null, DifferenceKind.Removed,
                Restriction: DifferenceRestriction.UnsupportedDrop));
            return;
        }

        var children = new List<SchemaDifference>();
        CompareColumns(name, b, t, children);
        ComparePrimaryKey(name, b, t, children);
        CompareIndexes(name, b, t, children);
        CompareForeignKeys(name, b, t, children);
        CompareConstraints(name, b, t, children);

        if (children.Count > 0)
        {
            result.Add(new SchemaDifference(SchemaObjectKind.Table, name, null, null, DifferenceKind.Modified));
            result.AddRange(children);
        }
    }

    private void CompareColumns(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bc, tc) in Pair(b.Columns, t.Columns, c => c.Name))
        {
            if (tc is null)
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Added, Describe(bc!), null,
                    restriction: ColumnRestriction(bc, null)));
            }
            else if (bc is null)
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Removed, null, Describe(tc),
                    restriction: DifferenceRestriction.UnsupportedDrop));
            }
            else if (!SameColumn(bc, tc))
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Modified, Describe(bc), Describe(tc),
                    restriction: ColumnRestriction(bc, tc)));
            }
        }
    }

    private bool SameColumn(Column b, Column t) => SameDefinition(b, t) && b.Description == t.Description;

    public bool SameDefinition(Column b, Column t)
    {
        if (b.IsNullable != t.IsNullable)
        {
            return false;
        }

        // 通用型別為 other 時無法換算，只能比對原始型別
        var sameType = cross && b.DataType.Type != GenericType.Other && t.DataType.Type != GenericType.Other
            ? b.DataType.Type == t.DataType.Type
            : string.Equals(b.DataType.DbType, t.DataType.DbType, StringComparison.OrdinalIgnoreCase);
        return sameType
            && b.DataType.Length == t.DataType.Length
            && b.DataType.Precision == t.DataType.Precision
            && b.DataType.Scale == t.DataType.Scale
            && b.DataType.Unicode == t.DataType.Unicode;
    }

    private DifferenceRestriction ColumnRestriction(Column? b, Column? t) =>
        cross && (b?.DataType.Type == GenericType.Other || t?.DataType.Type == GenericType.Other)
            ? DifferenceRestriction.ManualHandling
            : DifferenceRestriction.None;

    private string Describe(Column c)
    {
        var type = c.DataType;
        var typeName = cross && type.Type != GenericType.Other ? type.Type.ToString().ToLowerInvariant() : type.DbType;
        var size = type.Length is { } l ? $"({l})"
            : type.Precision is { } p ? (type.Scale is { } s ? $"({p},{s})" : $"({p})")
            : "";
        return $"{typeName}{size} {(c.IsNullable ? "NULL" : "NOT NULL")}";
    }

    private void ComparePrimaryKey(string table, Table b, Table t, List<SchemaDifference> result)
    {
        if (b.PrimaryKey is null && t.PrimaryKey is null)
        {
            return;
        }

        if (t.PrimaryKey is null)
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, b.PrimaryKey!.Name, DifferenceKind.Added, Columns(b.PrimaryKey.Columns), null));
        }
        else if (b.PrimaryKey is null)
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, t.PrimaryKey.Name, DifferenceKind.Removed, null, Columns(t.PrimaryKey.Columns)));
        }
        else if (!b.PrimaryKey.Columns.SequenceEqual(t.PrimaryKey.Columns, _names))
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, b.PrimaryKey.Name, DifferenceKind.Modified,
                Columns(b.PrimaryKey.Columns), Columns(t.PrimaryKey.Columns)));
        }
    }

    private void CompareIndexes(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bi, ti) in Pair(b.Indexes, t.Indexes, i => i.Name))
        {
            if (ti is null)
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Added, Describe(bi!), null));
            }
            else if (bi is null)
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Removed, null, Describe(ti)));
            }
            else if (bi.IsUnique != ti.IsUnique || !bi.Columns.SequenceEqual(ti.Columns, _names))
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Modified, Describe(bi), Describe(ti)));
            }
        }
    }

    private string Describe(TableIndex i) => (i.IsUnique ? "UNIQUE " : "") + Columns(i.Columns);

    private void CompareForeignKeys(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bf, tf) in Pair(b.ForeignKeys, t.ForeignKeys, f => f.Name))
        {
            if (tf is null)
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Added, Describe(bf!), null));
            }
            else if (bf is null)
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Removed, null, Describe(tf)));
            }
            else if (!_names.Equals(Describe(bf), Describe(tf)))
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Modified, Describe(bf), Describe(tf)));
            }
        }
    }

    private string Describe(ForeignKey f) =>
        $"{Columns(f.Columns)} → {(cross ? Unqualified(f.ReferencedTable) : f.ReferencedTable)}{Columns(f.ReferencedColumns)}";

    private void CompareConstraints(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var kind in Enum.GetValues<ConstraintKind>())
        {
            var bs = b.Constraints.Where(c => c.Kind == kind);
            var ts = t.Constraints.Where(c => c.Kind == kind);
            foreach (var (name, bc, tc) in Pair(bs, ts, c => c.Name))
            {
                if (tc is null)
                {
                    result.Add(Child(table, SchemaChildKind.Constraint, name, DifferenceKind.Added, Describe(bc!), null, kind));
                }
                else if (bc is null)
                {
                    result.Add(Child(table, SchemaChildKind.Constraint, name, DifferenceKind.Removed, null, Describe(tc), kind));
                }
                else if (!_names.Equals(Describe(bc), Describe(tc)))
                {
                    result.Add(Child(table, SchemaChildKind.Constraint, name, DifferenceKind.Modified, Describe(bc), Describe(tc), kind));
                }
            }
        }
    }

    private string Describe(TableConstraint c) => c.Kind switch
    {
        ConstraintKind.Unique => Columns(c.Columns),
        ConstraintKind.Default => $"{Columns(c.Columns)} = {Normalize(c.Expression)}",
        _ => Normalize(c.Expression),
    };

    private void ComparePrograms(
        SchemaObjectKind kind,
        IEnumerable<(string Name, string Definition)> b,
        IEnumerable<(string Name, string Definition)> t,
        List<SchemaDifference> result)
    {
        foreach (var (name, bd, td) in PairObjects(b, t, x => x.Name))
        {
            if (td == default)
            {
                result.Add(Definition(kind, name, DifferenceKind.Added, bd.Definition, null));
            }
            else if (bd == default)
            {
                result.Add(Definition(kind, name, DifferenceKind.Removed, null, td.Definition));
            }
            else if (Normalize(bd.Definition) != Normalize(td.Definition))
            {
                result.Add(Definition(kind, name, DifferenceKind.Modified, bd.Definition, td.Definition));
            }
        }
    }

    private SchemaDifference Definition(
        SchemaObjectKind kind, string name, DifferenceKind difference, string? b, string? t) =>
        new(kind, name, SchemaChildKind.Definition, null, difference, b, t);

    private SchemaDifference Child(
        string table, SchemaChildKind child, string name, DifferenceKind kind, string? b, string? t,
        ConstraintKind? constraint = null, DifferenceRestriction restriction = DifferenceRestriction.None) =>
        new(SchemaObjectKind.Table, table, child, name, kind, b, t, restriction, constraint);

    private string Columns(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";

    /// <summary>換行統一為 \n、去掉結尾空白後再比對，避免只有換行格式不同就被判成修改。</summary>
    private string Normalize(string? text) => (text ?? "").Replace("\r\n", "\n").TrimEnd();

    private IEnumerable<(string Name, T? Base, T? Target)> PairObjects<T>(
        IEnumerable<T> b, IEnumerable<T> t, Func<T, string> name) =>
        Pair(b, t, name, cross ? Unqualified : x => x);

    private IEnumerable<(string Name, T? Base, T? Target)> Pair<T>(IEnumerable<T> b, IEnumerable<T> t, Func<T, string> name) =>
        Pair(b, t, name, x => x);

    /// <summary>依 key 配對（同 key 取第一個）；回傳依 key 排序，名稱取基準的（基準沒有時取目標的）。</summary>
    private IEnumerable<(string Name, T? Base, T? Target)> Pair<T>(
        IEnumerable<T> b, IEnumerable<T> t, Func<T, string> name, Func<string, string> key)
    {
        var bm = Index(b, name, key);
        var tm = Index(t, name, key);
        return bm.Keys.Union(tm.Keys, _names)
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select(k => (
                bm.TryGetValue(k, out var bv) ? name(bv) : name(tm[k]),
                bm.GetValueOrDefault(k),
                tm.GetValueOrDefault(k)))
            .ToList();
    }

    private Dictionary<string, T> Index<T>(IEnumerable<T> items, Func<T, string> name, Func<string, string> key)
    {
        var map = new Dictionary<string, T>(_names);
        foreach (var item in items)
        {
            map.TryAdd(key(name(item)), item);
        }

        return map;
    }

    private static string Unqualified(string name) => name[(name.LastIndexOf('.') + 1)..];
}
