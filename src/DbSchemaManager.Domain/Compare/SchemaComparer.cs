using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>
/// 比對基準與目標兩份 schema，輸出要把目標更新成基準所需的差異清單。
/// 排序：物件類型 → 物件名稱 → 物件本身的列在前、子項在後（依子項類型、名稱）。
/// </summary>
public static class SchemaComparer
{
    public static IReadOnlyList<SchemaDifference> Compare(DatabaseSchema baseSchema, DatabaseSchema target)
    {
        var result = new List<SchemaDifference>();

        foreach (var (name, b, t) in Pair(baseSchema.Tables, target.Tables, x => x.Name))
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

    private static void CompareTable(string name, Table? b, Table? t, List<SchemaDifference> result)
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

    private static void CompareColumns(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bc, tc) in Pair(b.Columns, t.Columns, c => c.Name))
        {
            if (tc is null)
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Added, Describe(bc!), null));
            }
            else if (bc is null)
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Removed, null, Describe(tc),
                    restriction: DifferenceRestriction.UnsupportedDrop));
            }
            else if (!SameColumn(bc, tc))
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Modified, Describe(bc), Describe(tc)));
            }
        }
    }

    private static bool SameColumn(Column b, Column t) =>
        string.Equals(b.DataType.DbType, t.DataType.DbType, StringComparison.OrdinalIgnoreCase)
        && b.DataType.Length == t.DataType.Length
        && b.DataType.Precision == t.DataType.Precision
        && b.DataType.Scale == t.DataType.Scale
        && b.DataType.Unicode == t.DataType.Unicode
        && b.IsNullable == t.IsNullable;

    private static string Describe(Column c)
    {
        var type = c.DataType;
        var size = type.Length is { } l ? $"({l})"
            : type.Precision is { } p ? (type.Scale is { } s ? $"({p},{s})" : $"({p})")
            : "";
        return $"{type.DbType}{size} {(c.IsNullable ? "NULL" : "NOT NULL")}";
    }

    private static void ComparePrimaryKey(string table, Table b, Table t, List<SchemaDifference> result)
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
        else if (!b.PrimaryKey.Columns.SequenceEqual(t.PrimaryKey.Columns))
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, b.PrimaryKey.Name, DifferenceKind.Modified,
                Columns(b.PrimaryKey.Columns), Columns(t.PrimaryKey.Columns)));
        }
    }

    private static void CompareIndexes(string table, Table b, Table t, List<SchemaDifference> result)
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
            else if (bi.IsUnique != ti.IsUnique || !bi.Columns.SequenceEqual(ti.Columns))
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Modified, Describe(bi), Describe(ti)));
            }
        }
    }

    private static string Describe(TableIndex i) => (i.IsUnique ? "UNIQUE " : "") + Columns(i.Columns);

    private static void CompareForeignKeys(string table, Table b, Table t, List<SchemaDifference> result)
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
            else if (Describe(bf) != Describe(tf))
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Modified, Describe(bf), Describe(tf)));
            }
        }
    }

    private static string Describe(ForeignKey f) =>
        $"{Columns(f.Columns)} → {f.ReferencedTable}{Columns(f.ReferencedColumns)}";

    private static void CompareConstraints(string table, Table b, Table t, List<SchemaDifference> result)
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
                else if (Describe(bc) != Describe(tc))
                {
                    result.Add(Child(table, SchemaChildKind.Constraint, name, DifferenceKind.Modified, Describe(bc), Describe(tc), kind));
                }
            }
        }
    }

    private static string Describe(TableConstraint c) => c.Kind switch
    {
        ConstraintKind.Unique => Columns(c.Columns),
        ConstraintKind.Default => $"{Columns(c.Columns)} = {Normalize(c.Expression)}",
        _ => Normalize(c.Expression),
    };

    private static void ComparePrograms(
        SchemaObjectKind kind,
        IEnumerable<(string Name, string Definition)> b,
        IEnumerable<(string Name, string Definition)> t,
        List<SchemaDifference> result)
    {
        foreach (var (name, bd, td) in Pair(b, t, x => x.Name))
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

    private static SchemaDifference Definition(
        SchemaObjectKind kind, string name, DifferenceKind difference, string? b, string? t) =>
        new(kind, name, SchemaChildKind.Definition, null, difference, b, t);

    private static SchemaDifference Child(
        string table, SchemaChildKind child, string name, DifferenceKind kind, string? b, string? t,
        ConstraintKind? constraint = null, DifferenceRestriction restriction = DifferenceRestriction.None) =>
        new(SchemaObjectKind.Table, table, child, name, kind, b, t, restriction, constraint);

    private static string Columns(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";

    /// <summary>換行統一為 \n、去掉結尾空白後再比對，避免只有換行格式不同就被判成修改。</summary>
    private static string Normalize(string? text) => (text ?? "").Replace("\r\n", "\n").TrimEnd();

    /// <summary>依名稱配對；回傳的 (名稱, 基準, 目標) 依名稱排序，名稱取基準的（基準沒有時取目標的）。</summary>
    private static IEnumerable<(string Name, T? Base, T? Target)> Pair<T>(
        IEnumerable<T> b, IEnumerable<T> t, Func<T, string> name)
    {
        var bm = b.ToDictionary(name, StringComparer.Ordinal);
        var tm = t.ToDictionary(name, StringComparer.Ordinal);
        return bm.Keys.Union(tm.Keys)
            .OrderBy(k => k, StringComparer.Ordinal)
            .Select(k => (k, bm.GetValueOrDefault(k), tm.GetValueOrDefault(k)))
            .ToList();
    }
}
