using System.Text.RegularExpressions;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>
/// 比對基準與目標兩份 schema，輸出要把目標更新成基準所需的差異清單。
/// 排序：物件類型 → 物件名稱 → 物件本身的列在前、子項在後（依子項類型、名稱）。
/// </summary>
public static class SchemaComparer
{
    /// <param name="output">
    /// 差異會產生成哪一種資料庫的 SQL，據此標示需手動處理的項目；null 表示直接寫入 YAML，不標示。
    /// </param>
    public static IReadOnlyList<SchemaDifference> Compare(
        DatabaseSchema baseSchema, DatabaseSchema target, DatabaseKind? output = null) =>
        new Comparison(
            baseSchema.Kind != target.Kind,
            output is { } kind ? new ManualRules(kind, baseSchema.Kind != kind) : null,
            IgnoresIdentityStart(baseSchema.Kind, target.Kind)).Run(baseSchema, target);

    /// <summary>
    /// Oracle 之間不比對 IDENTITY 的起始值：執行 <c>START WITH LIMIT VALUE</c> 後會變成現有最大號碼的下一號，不是結構差異。
    /// </summary>
    public static bool IgnoresIdentityStart(DatabaseKind baseKind, DatabaseKind targetKind) =>
        baseKind == DatabaseKind.Oracle && targetKind == DatabaseKind.Oracle;

    /// <summary>
    /// 把收集的差異換成產生 <paramref name="output"/> 語法時的差異，順序不變：需手動處理的項目加上原因，
    /// 同時有兩種差異的 column 拆成兩項。
    /// </summary>
    public static IReadOnlyList<SchemaDifference> ForOutput(
        IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema target, DatabaseKind output)
    {
        var all = Compare(baseSchema, target, output).ToLookup(Key);
        return items
            .SelectMany(item =>
            {
                var found = all[Key(item)]
                    .Where(d => item.Part is null || d.Part is null || d.Part == item.Part)
                    .Select(d => item with { Part = d.Part, ManualReason = d.ManualReason })
                    .ToList();
                return found.Count == 0 ? [item] : found;
            })
            .Distinct()
            .ToList();

        static object Key(SchemaDifference d) =>
            (d.ObjectKind, d.ObjectName, d.ChildKind, d.ConstraintType, d.ChildName, d.Kind);
    }

    /// <summary>型別、大小與 nullable 是否相同，不含描述；<paramref name="cross"/> 為兩邊是不同種類的資料庫。</summary>
    public static bool SameDefinition(Column b, Column t, bool cross) => new Comparison(cross).SameDefinition(b, t);
}

/// <summary>
/// 相同種類的資料庫依 <c>dbType</c> 比對、名稱區分大小寫；不同種類（<paramref name="cross"/>）依通用型別 <c>type</c> 比對，
/// 名稱不分大小寫，物件以不含 schema 前綴的名稱配對（例如 <c>dbo.Customer</c> 對 <c>public.customer</c>）。
/// </summary>
internal sealed class Comparison(bool cross, ManualRules? manual = null, bool ignoreIdentityStart = false)
{
    private readonly StringComparer _names = SchemaNames.Comparer(cross);

    public IReadOnlyList<SchemaDifference> Run(DatabaseSchema baseSchema, DatabaseSchema target)
    {
        var result = new List<SchemaDifference>();
        CompareSequences(baseSchema, target, result);
        CompareTypes(baseSchema, target, result);

        foreach (var (name, b, t) in PairObjects(baseSchema.Tables, target.Tables, x => x.Name))
        {
            CompareTable(name, b, t, result);
        }

        ComparePrograms(SchemaObjectKind.View, baseSchema.Views.Select(x => (x.Name, x.Definition)), target.Views.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Procedure, baseSchema.Procedures.Select(x => (x.Name, x.Definition)), target.Procedures.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Function, baseSchema.Functions.Select(x => (x.Name, x.Definition)), target.Functions.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Package, baseSchema.Packages.Select(x => (x.Name, x.Definition)), target.Packages.Select(x => (x.Name, x.Definition)), result);
        ComparePrograms(SchemaObjectKind.Trigger, baseSchema.Triggers.Select(x => (x.Name, x.Definition)), target.Triggers.Select(x => (x.Name, x.Definition)), result);

        return result;
    }

    private void CompareTable(string name, Table? b, Table? t, List<SchemaDifference> result)
    {
        if (t is null)
        {
            result.Add(new SchemaDifference(
                SchemaObjectKind.Table, name, null, null, DifferenceKind.Added, ManualReason: manual?.AddedTable(b!)));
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
                    restriction: ColumnRestriction(bc, null), manualReason: manual?.AddedColumn(bc!)));
            }
            else if (bc is null)
            {
                result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Removed, null, Describe(tc),
                    restriction: DifferenceRestriction.UnsupportedDrop));
            }
            else if (!SameColumn(bc, tc))
            {
                foreach (var (part, reason) in Parts(bc, tc, t))
                {
                    result.Add(Child(table, SchemaChildKind.Column, name, DifferenceKind.Modified, Describe(bc), Describe(tc),
                        restriction: ColumnRestriction(bc, tc), part: part, manualReason: reason));
                }
            }
        }
    }

    /// <summary>修改的 column 要列成哪幾項：可以由工具執行的在前，需手動處理的在後。</summary>
    private IEnumerable<(ColumnPart? Part, string? Reason)> Parts(Column b, Column t, Table target)
    {
        if (manual is null || ColumnRestriction(b, t) != DifferenceRestriction.None)
        {
            return [(null, null)];
        }

        var sameDefinition = SameDefinition(b, t);
        var sameDescription = b.Description == t.Description;
        if (b.Computed is not null || t.Computed is not null)
        {
            if (sameDefinition && SameExpression(b.Computed, t.Computed))
            {
                return [(null, null)];
            }

            var (reason, rebuild) = manual.Expression(b, t);
            // 刪除並重建欄位時描述會一起消失，不能先由工具更新描述
            return rebuild || sameDescription
                ? [(null, reason)]
                : [(ColumnPart.Description, null), (ColumnPart.Expression, reason)];
        }

        if (SameIdentity(b.Identity, t.Identity))
        {
            return [(null, null)];
        }

        var identity = manual.Identity(b, t, ignoreIdentityStart);
        // IDENTITY 欄位不能是 NULL：要改成可以是 NULL 時，必須先移除 IDENTITY，不能由工具先修改
        if (sameDefinition && sameDescription
            || !sameDefinition && (IsUsed(target, t.Name) || t.Identity is not null && b.IsNullable))
        {
            return [(null, identity)];
        }

        return [(sameDefinition ? ColumnPart.Description : ColumnPart.Type, null), (ColumnPart.Identity, identity)];
    }

    private bool IsUsed(Table table, string column) =>
        (table.PrimaryKey?.Columns ?? [])
        .Concat(table.Indexes.SelectMany(i => i.Columns.Concat(i.IncludedColumns)))
        .Concat(table.ForeignKeys.SelectMany(f => f.Columns))
        .Concat(table.Constraints.SelectMany(c => c.Columns))
        .Contains(column, _names)
        || table.Constraints.Any(c => c.Kind == ConstraintKind.Check && Mentions(c.Expression, column));

    /// <summary>check constraint 只有運算式，沒有欄位清單。</summary>
    private bool Mentions(string? expression, string column) => expression is not null && Regex.IsMatch(
        expression, $@"(?<!\w){Regex.Escape(column)}(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private bool SameColumn(Column b, Column t) =>
        SameDefinition(b, t) && b.Description == t.Description
        && SameIdentity(b.Identity, t.Identity) && SameComputed(b.Computed, t.Computed);

    private bool SameIdentity(Identity? b, Identity? t) =>
        b is null || t is null ? b == t
        : b.Increment == t.Increment && (ignoreIdentityStart || b.Seed == t.Seed) && (cross || b.Generation == t.Generation);

    private bool SameComputed(ComputedColumn? b, ComputedColumn? t) =>
        SameExpression(b, t) && (cross || b?.IsPersisted == t?.IsPersisted);

    private bool SameExpression(ComputedColumn? b, ComputedColumn? t) =>
        b is null == t is null && _names.Equals(Normalize(b?.Expression), Normalize(t?.Expression));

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
            ? DifferenceRestriction.NotConvertible
            : DifferenceRestriction.None;

    private string Describe(Column c)
    {
        var type = c.DataType;
        var typeName = cross && type.Type != GenericType.Other ? type.Type.ToString().ToLowerInvariant() : type.DbType;
        var size = type.Length is { } l ? $"({l})"
            : type.Precision is { } p ? (type.Scale is { } s ? $"({p},{s})" : $"({p})")
            : "";
        return $"{typeName}{size} {(c.IsNullable ? "NULL" : "NOT NULL")}{SettingText.Of(c)}";
    }

    private void ComparePrimaryKey(string table, Table b, Table t, List<SchemaDifference> result)
    {
        if (b.PrimaryKey is null && t.PrimaryKey is null)
        {
            return;
        }

        if (t.PrimaryKey is null)
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, b.PrimaryKey!.Name, DifferenceKind.Added, Describe(b.PrimaryKey), null,
                manualReason: manual?.PrimaryKey(b.PrimaryKey, null)));
        }
        else if (b.PrimaryKey is null)
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, t.PrimaryKey.Name, DifferenceKind.Removed, null, Describe(t.PrimaryKey)));
        }
        else if (!b.PrimaryKey.Columns.SequenceEqual(t.PrimaryKey.Columns, _names)
            || !cross && b.PrimaryKey.IsNonClustered != t.PrimaryKey.IsNonClustered)
        {
            result.Add(Child(table, SchemaChildKind.PrimaryKey, b.PrimaryKey.Name, DifferenceKind.Modified,
                Describe(b.PrimaryKey), Describe(t.PrimaryKey), manualReason: manual?.PrimaryKey(b.PrimaryKey, t.PrimaryKey)));
        }
    }

    private string Describe(PrimaryKey k) => Columns(k.Columns) + (k.IsNonClustered ? " NONCLUSTERED" : "");

    private void CompareIndexes(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bi, ti) in Pair(b.Indexes, t.Indexes, i => i.Name))
        {
            if (ti is null)
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Added, Describe(bi!), null,
                    manualReason: manual?.Index(bi, null, false)));
            }
            else if (bi is null)
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Removed, null, Describe(ti)));
            }
            else if (!SameIndex(bi, ti))
            {
                result.Add(Child(table, SchemaChildKind.Index, name, DifferenceKind.Modified, Describe(bi), Describe(ti),
                    manualReason: manual?.Index(bi, ti, IsIncludeOrderOnly(bi, ti))));
            }
        }
    }

    private bool SameIndex(TableIndex b, TableIndex t) =>
        b.IsUnique == t.IsUnique
        && b.Columns.SequenceEqual(t.Columns, _names)
        && b.DescendingColumns.SequenceEqual(t.DescendingColumns, _names)
        && (cross || b.IsClustered == t.IsClustered && Normalize(b.Filter) == Normalize(t.Filter)
            && b.IncludedColumns.SequenceEqual(t.IncludedColumns, _names));

    /// <summary>INCLUDE 的欄位相同、只有順序不同，其他設定也都相同。</summary>
    private bool IsIncludeOrderOnly(TableIndex b, TableIndex t) =>
        SameIndex(b, t with { IncludedColumns = b.IncludedColumns })
        && b.IncludedColumns.ToHashSet(_names).SetEquals(t.IncludedColumns);

    private string Describe(TableIndex i) => SettingText.Of(i);

    private void CompareForeignKeys(string table, Table b, Table t, List<SchemaDifference> result)
    {
        foreach (var (name, bf, tf) in Pair(b.ForeignKeys, t.ForeignKeys, f => f.Name))
        {
            if (tf is null)
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Added, Describe(bf!), null,
                    manualReason: manual?.ForeignKey(bf, null)));
            }
            else if (bf is null)
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Removed, null, Describe(tf)));
            }
            else if (!_names.Equals(Describe(bf), Describe(tf)))
            {
                result.Add(Child(table, SchemaChildKind.ForeignKey, name, DifferenceKind.Modified, Describe(bf), Describe(tf),
                    manualReason: manual?.ForeignKey(bf, tf)));
            }
        }
    }

    private string Describe(ForeignKey f) =>
        $"{Columns(f.Columns)} → {(cross ? SchemaNames.Unqualified(f.ReferencedTable) : f.ReferencedTable)}{Columns(f.ReferencedColumns)}"
        + SettingText.Of(cross ? f with { OnUpdate = ReferentialAction.NoAction } : f);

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

    /// <summary>
    /// sequence 只比對是否存在：兩邊都有時，不論號碼與設定是否相同都不列出。
    /// 目標多出來的不能刪除：目標是資料庫時不支援 DROP，是 YAML 時由使用者自行刪除檔案。
    /// </summary>
    private void CompareSequences(DatabaseSchema baseSchema, DatabaseSchema target, List<SchemaDifference> result)
    {
        foreach (var (name, b, t) in PairObjects(baseSchema.Sequences, target.Sequences, x => x.Name))
        {
            if (t is null)
            {
                result.Add(Definition(SchemaObjectKind.Sequence, name, DifferenceKind.Added, b!.Definition, null));
            }
            else if (b is null)
            {
                result.Add(Definition(SchemaObjectKind.Sequence, name, DifferenceKind.Removed, null, t.Definition) with
                {
                    Restriction = manual is null ? DifferenceRestriction.ManualDelete : DifferenceRestriction.UnsupportedDrop,
                });
            }
        }
    }

    /// <summary>
    /// 新增的排在前面、刪除的排在最後；table type 的欄位可以使用 alias type，所以 alias type 先建立、後刪除。
    /// </summary>
    private void CompareTypes(DatabaseSchema b, DatabaseSchema t, List<SchemaDifference> result)
    {
        var types = new List<SchemaDifference>();
        ComparePrograms(SchemaObjectKind.Type, b.Types.Select(x => (x.Name, x.Definition)), t.Types.Select(x => (x.Name, x.Definition)), types);
        result.AddRange(types
            .Select(d => d.Kind == DifferenceKind.Modified ? d with { ManualReason = manual?.ModifiedType(d.ObjectName, t) } : d)
            .OrderBy(d => (d.Kind, IsTableType(d)) switch
            {
                (DifferenceKind.Added, false) => 0,
                (DifferenceKind.Added, true) => 1,
                (DifferenceKind.Modified, _) => 2,
                (_, true) => 3,
                _ => 4,
            }));

        static bool IsTableType(SchemaDifference d) => Regex.IsMatch(
            d.BaseText ?? d.TargetText ?? "", @"^\s*CREATE\s+TYPE\s+\S+\s+AS\s+TABLE\b", RegexOptions.IgnoreCase);
    }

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
        ConstraintKind? constraint = null, DifferenceRestriction restriction = DifferenceRestriction.None,
        ColumnPart? part = null, string? manualReason = null) =>
        new(SchemaObjectKind.Table, table, child, name, kind, b, t, restriction, constraint, part,
            restriction == DifferenceRestriction.None ? manualReason : null);

    private string Columns(IReadOnlyList<string> columns) => "(" + string.Join(", ", columns) + ")";

    /// <summary>換行統一為 \n、去掉結尾空白後再比對，避免只有換行格式不同就被判成修改。</summary>
    private string Normalize(string? text) => (text ?? "").Replace("\r\n", "\n").TrimEnd();

    private IEnumerable<(string Name, T? Base, T? Target)> PairObjects<T>(
        IEnumerable<T> b, IEnumerable<T> t, Func<T, string> name) =>
        Pair(b, t, name, cross ? SchemaNames.Unqualified : x => x);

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
}
