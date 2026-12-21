using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Application.Tests;

public class DiffSelectionOrderTests
{
    private static SchemaDifference Column(string name, DifferenceKind kind = DifferenceKind.Added,
        DifferenceRestriction restriction = DifferenceRestriction.None) =>
        new(SchemaObjectKind.Table, "dbo.Customer", SchemaChildKind.Column, name, kind, "int NULL", null, restriction);

    private static DiffSelection Sample() => new(
    [
        Column("A"),
        Column("B"),
        Column("C"),
        Column("Old", DifferenceKind.Removed, DifferenceRestriction.UnsupportedDrop),
    ]);

    private static DiffItem Item(DiffSelection s, string name) => s.Items.Single(i => i.Difference.ChildName == name);

    private static List<string?> Order(DiffSelection s) => s.Selected.Select(i => i.Difference.ChildName).ToList();

    [Fact]
    public void Move_changes_the_collection_order()
    {
        var s = Sample();
        s.SetRange([Item(s, "A"), Item(s, "B"), Item(s, "C")], true);

        s.Move(2, 0);

        Assert.Equal(["C", "A", "B"], Order(s));
    }

    [Fact]
    public void Move_out_of_range_does_nothing()
    {
        var s = Sample();
        s.SetRange([Item(s, "A"), Item(s, "B")], true);

        s.Move(0, 5);

        Assert.Equal(["A", "B"], Order(s));
    }

    [Fact]
    public void Restore_reapplies_order_by_key_and_counts_missing()
    {
        var first = Sample();
        var keys = new[] { Item(first, "C").Key, Item(first, "A").Key, "Table|dbo.Gone|Column||X|Added" };

        var s = Sample();
        var missing = s.Restore(keys);

        Assert.Equal(["C", "A"], Order(s));
        Assert.Equal(1, missing);
    }

    [Fact]
    public void Restore_does_not_select_items_that_became_blocked()
    {
        var s = Sample();

        var missing = s.Restore([Item(s, "Old").Key]);

        Assert.Empty(s.Selected);
        Assert.Equal(1, missing);
    }
}
