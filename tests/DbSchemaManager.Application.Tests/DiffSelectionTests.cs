using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Application.Tests;

public class DiffSelectionTests
{
    private static SchemaDifference Column(string table, string name, DifferenceKind kind, DifferenceRestriction restriction = DifferenceRestriction.None) =>
        new(SchemaObjectKind.Table, table, SchemaChildKind.Column, name, kind, "int NULL", null, restriction);

    private static DiffSelection Sample() => new(
    [
        new SchemaDifference(SchemaObjectKind.Table, "dbo.Customer", null, null, DifferenceKind.Modified),
        Column("dbo.Customer", "Email", DifferenceKind.Added),
        Column("dbo.Customer", "Phone", DifferenceKind.Added),
        Column("dbo.Customer", "Old", DifferenceKind.Removed, DifferenceRestriction.UnsupportedDrop),
        new SchemaDifference(SchemaObjectKind.Table, "dbo.Gone", null, null, DifferenceKind.Removed, Restriction: DifferenceRestriction.UnsupportedDrop),
        new SchemaDifference(SchemaObjectKind.Table, "dbo.New", null, null, DifferenceKind.Added),
        new SchemaDifference(SchemaObjectKind.View, "dbo.v", SchemaChildKind.Definition, null, DifferenceKind.Modified, "A\nB", "A\nC"),
        Column("dbo.Odd", "Area", DifferenceKind.Added, DifferenceRestriction.NotConvertible),
    ]);

    private static DiffItem Item(DiffSelection s, string label) => s.Items.Single(i => i.Label == label);

    [Fact]
    public void Modified_table_header_is_not_an_item_but_sets_the_object_kind()
    {
        var s = Sample();

        Assert.DoesNotContain(s.Items, i => i.Difference is { ObjectName: "dbo.Customer", ChildKind: null });
        Assert.Equal(DifferenceKind.Modified, s.ObjectKinds[(SchemaObjectKind.Table, "dbo.Customer")]);
        Assert.Equal(DifferenceKind.Added, s.ObjectKinds[(SchemaObjectKind.Table, "dbo.New")]);
    }

    [Fact]
    public void Dropped_table_and_column_cannot_be_selected_and_say_why()
    {
        var s = Sample();
        var column = Item(s, "Column · Old");
        var table = s.Items.Single(i => i.Difference.ObjectName == "dbo.Gone");

        s.SetRange(s.Items, true);

        Assert.All([column, table], i =>
        {
            Assert.True(i.IsBlocked);
            Assert.False(i.IsSelected);
            Assert.Equal("不支援 DROP", i.BlockedTag);
        });
        Assert.Contains("DROP COLUMN", column.BlockedReason);
        Assert.Contains("DROP TABLE", table.BlockedReason);
    }

    [Theory]
    [InlineData(DifferenceRestriction.UnsupportedDrop, "不支援 DROP", null, 1, 0)]
    [InlineData(DifferenceRestriction.ManualDelete, null, "工具不會刪除 sequence，請自行刪除 sequences/SEQ_OLD.yaml", 0, 1)]
    public void Extra_sequence_cannot_be_selected_and_says_why(
        DifferenceRestriction restriction, string? blockedTag, string? manualReason, int blocked, int manual)
    {
        var s = new DiffSelection([new SchemaDifference(
            SchemaObjectKind.Sequence, "SEQ_OLD", SchemaChildKind.Definition, null, DifferenceKind.Removed, null, "X", restriction)]);

        s.SetRange(s.Items, true);

        Assert.Empty(s.Selected);
        Assert.Equal((blockedTag, manualReason), (s.Items[0].BlockedTag, s.Items[0].ManualReason));
        Assert.Equal((blocked, manual), (s.BlockedCount, s.ManualCount));
    }

    [Fact]
    public void Manual_handling_item_cannot_be_selected()
    {
        var s = Sample();
        var odd = Item(s, "Column · Area");

        s.Set(odd, true);

        Assert.Equal("無法轉換", odd.BlockedTag);
        Assert.False(odd.IsSelected);
        Assert.Empty(s.Selected);
        Assert.Equal(3, s.BlockedCount);
    }

    [Fact]
    public void Selected_items_keep_selection_order_and_reselecting_moves_to_the_end()
    {
        var s = Sample();
        var email = Item(s, "Column · Email");
        var phone = Item(s, "Column · Phone");
        var view = Item(s, "定義");

        s.Set(phone, true);
        s.Set(email, true);
        s.Set(view, true);
        Assert.Equal([phone, email, view], s.Selected);

        s.Set(phone, false);
        s.Set(phone, true);
        Assert.Equal([email, view, phone], s.Selected);
    }

    [Fact]
    public void Group_state_is_full_partial_or_none_ignoring_blocked_items()
    {
        var s = Sample();
        var customer = s.Items.Where(i => i.Difference.ObjectName == "dbo.Customer").ToList();

        Assert.False(DiffSelection.StateOf(customer));
        s.Set(Item(s, "Column · Email"), true);
        Assert.Null(DiffSelection.StateOf(customer));
        s.Set(Item(s, "Column · Phone"), true);
        Assert.True(DiffSelection.StateOf(customer));
        Assert.False(DiffSelection.StateOf(s.Items.Where(i => i.IsBlocked)));
    }

    [Fact]
    public void Counts_by_difference_kind()
    {
        var s = Sample();

        Assert.Equal(4, s.Count(DifferenceKind.Added));
        Assert.Equal(2, s.Count(DifferenceKind.Removed));
        Assert.Equal(1, s.Count(DifferenceKind.Modified));
    }

    [Fact]
    public void Filters_combine_search_kind_and_object_kind()
    {
        var s = Sample();

        Assert.Equal(["Column · Email"], s.Items.Where(new DiffFilter("EMAIL").Matches).Select(i => i.Label));
        Assert.Equal(4, s.Items.Count(new DiffFilter(Kind: DifferenceKind.Added).Matches));
        Assert.Equal(["定義"], s.Items.Where(new DiffFilter(ObjectKind: SchemaObjectKind.View).Matches).Select(i => i.Label));
        Assert.Equal(
            ["Column · Phone"],
            s.Items.Where(new DiffFilter("phone", DifferenceKind.Added, SchemaObjectKind.Table).Matches).Select(i => i.Label));
        var viewFilter = new DiffFilter("email", ObjectKind: SchemaObjectKind.View);
        Assert.DoesNotContain(s.Items, viewFilter.Matches);
    }

    [Fact]
    public void Search_also_looks_in_the_definition_text()
    {
        var s = Sample();

        Assert.Single(s.Items, new DiffFilter("A\nC").Matches);
    }
}
