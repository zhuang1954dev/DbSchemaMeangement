using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class PackageAndSequenceTests
{
    private static DatabaseSchema Schema(IReadOnlyList<Sequence>? sequences = null, IReadOnlyList<Package>? packages = null) =>
        new(DatabaseKind.Oracle, Sequences: sequences, Packages: packages);

    [Theory]
    [InlineData(null)]
    [InlineData(DatabaseKind.Oracle)]
    public void Sequences_with_the_same_name_are_never_listed(DatabaseKind? output)
    {
        Assert.Empty(SchemaComparer.Compare(
            Schema([new("SEQ", "CREATE SEQUENCE \"SEQ\" INCREMENT BY 1")]),
            Schema([new("SEQ", "CREATE SEQUENCE \"SEQ\" INCREMENT BY 10")]), output));
    }

    [Fact]
    public void Sequence_missing_in_the_target_is_added()
    {
        var d = Assert.Single(SchemaComparer.Compare(Schema([new("SEQ", "X")]), Schema(), DatabaseKind.Oracle));

        Assert.Equal((SchemaObjectKind.Sequence, DifferenceKind.Added, DifferenceRestriction.None), (d.ObjectKind, d.Kind, d.Restriction));
    }

    [Theory]
    [InlineData(DatabaseKind.Oracle, DifferenceRestriction.UnsupportedDrop)]
    [InlineData(null, DifferenceRestriction.ManualDelete)]
    public void Extra_sequence_in_the_target_cannot_be_selected(DatabaseKind? output, DifferenceRestriction expected)
    {
        var d = Assert.Single(SchemaComparer.Compare(Schema(), Schema([new("SEQ_OLD", "X")]), output));

        Assert.Equal((DifferenceKind.Removed, expected), (d.Kind, d.Restriction));
    }

    [Fact]
    public void Packages_compare_the_definition()
    {
        var result = SchemaComparer.Compare(
            Schema(packages: [new("A_NEW", "1"), new("B_CHANGED", "1"), new("D_SAME", "1\r\n")]),
            Schema(packages: [new("B_CHANGED", "2"), new("C_OLD", "1"), new("D_SAME", "1")]));

        Assert.Equal(
            [("A_NEW", DifferenceKind.Added), ("B_CHANGED", DifferenceKind.Modified), ("C_OLD", DifferenceKind.Removed)],
            result.Select(d => (d.ObjectName, d.Kind)));
        Assert.All(result, d => Assert.Equal((SchemaObjectKind.Package, DifferenceRestriction.None), (d.ObjectKind, d.Restriction)));
    }

    [Fact]
    public void Objects_are_listed_in_the_order_they_depend_on_each_other()
    {
        var all = new DatabaseSchema(DatabaseKind.Oracle,
            [new("T", [])], [new("V", "")], [new("P", "")], [new("F", "")], [new("TR", "")], [new("TY", "")], [new("PK", "")], [new("S", "")]);
        SchemaObjectKind[] expected =
        [
            SchemaObjectKind.Sequence, SchemaObjectKind.Table, SchemaObjectKind.View, SchemaObjectKind.Procedure,
            SchemaObjectKind.Function, SchemaObjectKind.Package, SchemaObjectKind.Trigger, SchemaObjectKind.Type,
        ];

        Assert.Equal(expected, SchemaComparer.Compare(all, new(DatabaseKind.Oracle)).Select(d => d.ObjectKind));
        Assert.Equal(expected, Enum.GetValues<SchemaObjectKind>());
    }

    [Fact]
    public void Apply_writes_packages_and_sequences_to_the_target()
    {
        var b = Schema([new("SEQ", "S")], [new("P_NEW", "1")]);
        var t = Schema([new("SEQ_KEEP", "K")], [new("P_OLD", "0")]);

        var applied = SchemaApplier.Apply(b, t, SchemaComparer.Compare(b, t).Where(d => d.Restriction == DifferenceRestriction.None));

        Assert.Equal(["SEQ_KEEP", "SEQ"], applied.Sequences.Select(s => s.Name));
        Assert.Equal(["P_NEW"], applied.Packages.Select(p => p.Name));
    }
}
