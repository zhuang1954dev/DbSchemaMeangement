using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Application.Tests;

public class DiffSelectionOrderAndHideTests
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
    public void Group_with_a_selected_item_cannot_be_hidden()
    {
        var s = Sample();
        s.Set(Item(s, "A"), true);

        Assert.False(s.Hide(s.Items));
        Assert.All(s.Items, i => Assert.False(i.IsHidden));
    }

    [Fact]
    public void Hidden_items_are_not_selectable_and_filtered_out_unless_shown()
    {
        var s = Sample();
        var b = Item(s, "B");

        Assert.True(s.Hide([b]));
        s.SetRange(s.Items, true);

        Assert.False(b.IsSelected);
        Assert.Equal(1, s.HiddenCount);
        Assert.DoesNotContain(b, s.Items.Where(new DiffFilter().Matches));
        Assert.Contains(b, s.Items.Where(new DiffFilter(ShowHidden: true).Matches));
    }

    [Fact]
    public void Hidden_items_do_not_count_in_group_state()
    {
        var s = Sample();
        s.Hide([Item(s, "C")]);
        s.SetRange([Item(s, "A"), Item(s, "B")], true);

        Assert.True(DiffSelection.StateOf(s.Items));
    }

    [Fact]
    public void Unhide_makes_items_selectable_again()
    {
        var s = Sample();
        var b = Item(s, "B");
        s.Hide([b]);

        s.Unhide([b]);
        s.Set(b, true);

        Assert.True(b.IsSelected);
    }

    [Fact]
    public void Restore_reapplies_order_and_hidden_state_by_key_and_counts_missing()
    {
        var first = Sample();
        var keys = new[] { Item(first, "C").Key, Item(first, "A").Key, "Table|dbo.Gone|Column||X|Added" };
        var hidden = new[] { Item(first, "B").Key };

        var s = Sample();
        var missing = s.Restore(keys, hidden);

        Assert.Equal(["C", "A"], Order(s));
        Assert.True(Item(s, "B").IsHidden);
        Assert.Equal(1, missing);
    }

    [Fact]
    public void Restore_does_not_select_items_that_became_blocked()
    {
        var s = Sample();

        var missing = s.Restore([Item(s, "Old").Key], []);

        Assert.Empty(s.Selected);
        Assert.Equal(1, missing);
    }
}
