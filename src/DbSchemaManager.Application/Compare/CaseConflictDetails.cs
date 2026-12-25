using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

public enum ConflictMark
{
    Same,
    Different,

    /// <summary>兩個物件對照時，只有第一個有。</summary>
    FirstOnly,

    /// <summary>兩個物件對照時，只有第二個有。</summary>
    SecondOnly,

    /// <summary>程式物件的對照中，這個物件沒有對應的行。</summary>
    Missing,
}

/// <summary>table 對照的一列；<see cref="Values"/> 依 <see cref="CaseConflict.Names"/> 的順序。</summary>
public sealed record ConflictRow(string Name, IReadOnlyList<string> Values, ConflictMark Mark);

/// <summary>程式物件定義的一行；沒有對應的行時 <see cref="Number"/> 為 null。</summary>
public sealed record ConflictLine(int? Number, IReadOnlyList<TextSegment> Segments, ConflictMark Mark);

/// <summary>名稱只差大小寫的物件，左右對照的內容。</summary>
public static class CaseConflictDetails
{
    /// <summary>table 的欄位，接著是 primary key、index、foreign key 與 constraint。</summary>
    public static IReadOnlyList<ConflictRow> Rows(DatabaseSchema schema, CaseConflict conflict)
    {
        var tables = conflict.Names.Select(n => Parts(schema.Tables.First(t => t.Name == n))).ToList();
        return Enumerable.Range(0, tables[0].Length)
            .SelectMany(section => tables.SelectMany(t => t[section].Select(p => p.Name)).Distinct().Select(name =>
            {
                var values = tables.Select(t => t[section].FirstOrDefault(p => p.Name == name).Value).ToList();
                return new ConflictRow(name, values.Select(v => v ?? DiffDetails.Missing).ToList(), MarkOf(values));
            }))
            .ToList();
    }

    /// <summary>每個物件的定義。兩個物件時對齊相同的行；三個以上時不對齊，標出與任一個物件不同的行。</summary>
    public static IReadOnlyList<IReadOnlyList<ConflictLine>> Lines(DatabaseSchema schema, CaseConflict conflict)
    {
        var texts = conflict.Names.Select(n => Definition(schema, new(conflict.Kind, n))).ToList();
        if (texts.Count == 2)
        {
            var lines = LineDiff.Compute(texts[0], texts[1]).Lines;
            return
            [
                lines.Select(l => Line(l.Change, l.BaseNumber, l.BaseSegments, ConflictMark.FirstOnly)).ToList(),
                lines.Select(l => Line(l.Change, l.TargetNumber, l.TargetSegments, ConflictMark.SecondOnly)).ToList(),
            ];
        }

        return texts.Select(IReadOnlyList<ConflictLine> (text, i) =>
        {
            var different = texts.Where((_, other) => other != i)
                .SelectMany(other => LineDiff.Compute(text, other).Lines)
                .Where(l => l.Change != LineChange.Same)
                .Select(l => l.BaseNumber)
                .ToHashSet();
            return LineDiff.Compute(text, text).Lines
                .Select(l => new ConflictLine(l.BaseNumber, l.BaseSegments,
                    different.Contains(l.BaseNumber) ? ConflictMark.Different : ConflictMark.Same))
                .ToList();
        }).ToList();
    }

    private static ConflictLine Line(LineChange change, int? number, IReadOnlyList<TextSegment> segments, ConflictMark side) =>
        new(number, segments, number is null ? ConflictMark.Missing : change == LineChange.Same ? ConflictMark.Same : side);

    private static ConflictMark MarkOf(IReadOnlyList<string?> values) => values switch
    {
        _ when values.Distinct().Count() == 1 => ConflictMark.Same,
        [_, null] => ConflictMark.FirstOnly,
        [null, _] => ConflictMark.SecondOnly,
        _ => ConflictMark.Different,
    };

    private static (string Name, string? Value)[][] Parts(Table t) =>
    [
        t.Columns.Select(c => (c.Name, (string?)OneLine(DiffDetails.Describe(c)))).ToArray(),
        t.PrimaryKey is { } pk ? [("Primary Key", $"{pk.Name} {SchemaProperties.Columns(pk.Columns)}")] : [],
        t.Indexes.Select(i => ($"Index {i.Name}", (string?)$"{(i.IsUnique ? "UNIQUE " : "")}{SchemaProperties.Columns(i.Columns)}")).ToArray(),
        t.ForeignKeys.Select(f => ($"Foreign Key {f.Name}",
            (string?)$"{SchemaProperties.Columns(f.Columns)} → {f.ReferencedTable}{SchemaProperties.Columns(f.ReferencedColumns)}")).ToArray(),
        t.Constraints.Select(c => ($"Constraint ({c.Kind}) {c.Name}",
            (string?)OneLine($"{(c.Columns.Count == 0 ? "" : SchemaProperties.Columns(c.Columns))} {c.Expression}".Trim()))).ToArray(),
    ];

    /// <summary>描述與運算式可能有多行；對照表一列只有一行。</summary>
    private static string OneLine(string text) => text.ReplaceLineEndings(" ");

    private static string Definition(DatabaseSchema schema, SchemaObjectKey key) => key.Kind switch
    {
        SchemaObjectKind.View => schema.Views.First(o => o.Name == key.Name).Definition,
        SchemaObjectKind.Procedure => schema.Procedures.First(o => o.Name == key.Name).Definition,
        SchemaObjectKind.Function => schema.Functions.First(o => o.Name == key.Name).Definition,
        SchemaObjectKind.Trigger => schema.Triggers.First(o => o.Name == key.Name).Definition,
        SchemaObjectKind.Package => schema.Packages.First(o => o.Name == key.Name).Definition,
        SchemaObjectKind.Sequence => schema.Sequences.First(o => o.Name == key.Name).Definition,
        _ => schema.Types.First(o => o.Name == key.Name).Definition,
    };
}
