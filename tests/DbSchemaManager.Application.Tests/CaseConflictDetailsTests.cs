using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class CaseConflictDetailsTests
{
    private static Column Col(string name, string type) => new(name, new ColumnType(type, GenericType.Other), true);

    [Fact]
    public void Table_rows_list_columns_then_keys_and_indexes_with_their_marks()
    {
        var schema = new DatabaseSchema(DatabaseKind.Oracle, Tables:
        [
            new Table("ORDERS", [Col("ID", "INT"), Col("TOTAL", "A"), Col("REMARK", "C")], new PrimaryKey("PK", ["ID"])),
            new Table("Orders", [Col("ID", "INT"), Col("TOTAL", "B"), Col("STATUS", "C")], new PrimaryKey("PK2", ["ID"]),
                Indexes: [new TableIndex("IX", ["ID"], true)]),
        ]);

        var rows = CaseConflictDetails.Rows(schema, CaseConflicts.Find(schema)[0]);

        Assert.Equal(
            [
                ("ID", ConflictMark.Same), ("TOTAL", ConflictMark.Different), ("REMARK", ConflictMark.FirstOnly),
                ("STATUS", ConflictMark.SecondOnly), ("Primary Key", ConflictMark.Different), ("Index IX", ConflictMark.SecondOnly),
            ],
            rows.Select(r => (r.Name, r.Mark)));
        Assert.Equal(["（不存在）", "UNIQUE (ID)"], rows[^1].Values);
    }

    [Fact]
    public void Two_definitions_are_aligned()
    {
        var schema = new DatabaseSchema(DatabaseKind.Oracle, Views: [new View("V", "a\nb\nc"), new View("v", "a\nc")]);

        var lines = CaseConflictDetails.Lines(schema, CaseConflicts.Find(schema)[0]);

        Assert.Equal([ConflictMark.Same, ConflictMark.FirstOnly, ConflictMark.Same], lines[0].Select(l => l.Mark));
        Assert.Equal([ConflictMark.Same, ConflictMark.Missing, ConflictMark.Same], lines[1].Select(l => l.Mark));
    }

    [Fact]
    public void Three_objects_mark_every_difference_the_same_way()
    {
        var schema = new DatabaseSchema(DatabaseKind.Oracle,
            Tables: [new Table("AB", [Col("X", "INT")]), new Table("Ab", []), new Table("ab", [])],
            Views: [new View("VW", "a\nb"), new View("Vw", "a\nb"), new View("vw", "a\nc")]);
        var conflicts = CaseConflicts.Find(schema);

        Assert.Equal(ConflictMark.Different, Assert.Single(CaseConflictDetails.Rows(schema, conflicts[0])).Mark);
        Assert.All(CaseConflictDetails.Lines(schema, conflicts[1]),
            pane => Assert.Equal([ConflictMark.Same, ConflictMark.Different], pane.Select(l => l.Mark)));
    }
}
