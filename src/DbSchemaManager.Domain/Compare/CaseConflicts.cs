using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Compare;

/// <summary>schema 中的一個物件。</summary>
public readonly record struct SchemaObjectKey(SchemaObjectKind Kind, string Name);

/// <summary>同一類型中名稱只差大小寫的一組物件，例如 <c>ORDERS</c> 與 <c>Orders</c>。</summary>
public sealed record CaseConflict(SchemaObjectKind Kind, IReadOnlyList<string> Names);

/// <summary>找出名稱只差大小寫的物件，並依選擇只保留其中一個。</summary>
public static class CaseConflicts
{
    public static IReadOnlyList<CaseConflict> Find(DatabaseSchema schema) =>
        Enum.GetValues<SchemaObjectKind>()
            .SelectMany(kind => Names(schema, kind)
                .Distinct(StringComparer.Ordinal)
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => new CaseConflict(kind, g.Order(StringComparer.Ordinal).ToList())))
            .ToList();

    /// <summary>移除每一組中沒有選擇的物件；沒有選擇任何一個的組維持不變。</summary>
    public static DatabaseSchema Keep(DatabaseSchema schema, IReadOnlyCollection<SchemaObjectKey> kept)
    {
        var dropped = Find(schema)
            .Where(c => c.Names.Any(n => kept.Contains(new(c.Kind, n))))
            .SelectMany(c => c.Names.Select(n => new SchemaObjectKey(c.Kind, n)))
            .Where(k => !kept.Contains(k))
            .ToHashSet();
        if (dropped.Count == 0)
        {
            return schema;
        }

        return schema with
        {
            Tables = Remaining(schema.Tables, SchemaObjectKind.Table, t => t.Name),
            Views = Remaining(schema.Views, SchemaObjectKind.View, o => o.Name),
            Procedures = Remaining(schema.Procedures, SchemaObjectKind.Procedure, o => o.Name),
            Functions = Remaining(schema.Functions, SchemaObjectKind.Function, o => o.Name),
            Triggers = Remaining(schema.Triggers, SchemaObjectKind.Trigger, o => o.Name),
            Types = Remaining(schema.Types, SchemaObjectKind.Type, o => o.Name),
            Packages = Remaining(schema.Packages, SchemaObjectKind.Package, o => o.Name),
            Sequences = Remaining(schema.Sequences, SchemaObjectKind.Sequence, o => o.Name),
        };

        List<T> Remaining<T>(IReadOnlyList<T> items, SchemaObjectKind kind, Func<T, string> name) =>
            items.Where(x => !dropped.Contains(new(kind, name(x)))).ToList();
    }

    private static IEnumerable<string> Names(DatabaseSchema schema, SchemaObjectKind kind) => kind switch
    {
        SchemaObjectKind.Table => schema.Tables.Select(t => t.Name),
        SchemaObjectKind.View => schema.Views.Select(o => o.Name),
        SchemaObjectKind.Procedure => schema.Procedures.Select(o => o.Name),
        SchemaObjectKind.Function => schema.Functions.Select(o => o.Name),
        SchemaObjectKind.Trigger => schema.Triggers.Select(o => o.Name),
        SchemaObjectKind.Package => schema.Packages.Select(o => o.Name),
        SchemaObjectKind.Sequence => schema.Sequences.Select(o => o.Name),
        _ => schema.Types.Select(o => o.Name),
    };
}
