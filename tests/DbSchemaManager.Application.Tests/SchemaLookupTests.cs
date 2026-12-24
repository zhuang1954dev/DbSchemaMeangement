using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class SchemaLookupTests
{
    private static DatabaseSchema Schema(params string[] tables) =>
        new(DatabaseKind.SqlServer, tables.Select(t => new Table(t, [])).ToList());

    [Theory]
    [InlineData("dbo.Customer", "dbo.Customer")]
    [InlineData("DBO.CUSTOMER", null)]
    [InlineData("Customer", null)]
    public void Same_database_matches_only_the_exact_table_name(string name, string? expected) =>
        Assert.Equal(expected, new SchemaLookup(cross: false).FindTable(Schema("dbo.Customer"), name)?.Name);

    [Theory]
    [InlineData("DBO.CUSTOMER")]
    [InlineData("CUSTOMER")]
    [InlineData("public.customer")]
    public void Cross_database_ignores_case_and_schema_prefix(string name) =>
        Assert.Equal("dbo.Customer", new SchemaLookup(cross: true).FindTable(Schema("dbo.Customer"), name)?.Name);

    [Fact]
    public void Cross_database_prefers_the_full_name() =>
        Assert.Equal("dbo.Customer", new SchemaLookup(cross: true).FindTable(Schema("sales.Customer", "dbo.Customer"), "DBO.CUSTOMER")?.Name);

    [Fact]
    public void Constraint_is_matched_by_kind_and_name()
    {
        var unique = new TableConstraint("C1", ConstraintKind.Unique, ["A"]);
        var table = new Table("T", [], Constraints: [new TableConstraint("C1", ConstraintKind.Check, [], "A > 0"), unique]);
        var d = new SchemaDifference(
            SchemaObjectKind.Table, "T", SchemaChildKind.Constraint, "c1", DifferenceKind.Added, ConstraintType: ConstraintKind.Unique);

        Assert.Same(unique, new SchemaLookup(cross: true).FindConstraint(table, d));
        Assert.Null(new SchemaLookup(cross: false).FindConstraint(table, d));
    }
}
