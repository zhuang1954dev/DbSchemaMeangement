using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class CaseConflictsTests
{
    private static readonly DatabaseSchema Schema = new(DatabaseKind.Oracle,
        Tables: [new Table("Orders", []), new Table("ORDERS", []), new Table("orders", []), new Table("Customer", [])],
        Views: [new View("CUSTOMER", "a"), new View("v_A", "a"), new View("V_A", "b")]);

    [Fact]
    public void Finds_names_differing_only_in_case_within_the_same_kind()
    {
        var conflicts = CaseConflicts.Find(Schema);

        Assert.Equal([SchemaObjectKind.Table, SchemaObjectKind.View], conflicts.Select(c => c.Kind));
        Assert.Equal(["ORDERS", "Orders", "orders"], conflicts[0].Names);
        Assert.Equal(["V_A", "v_A"], conflicts[1].Names);
    }

    [Fact]
    public void Keep_removes_the_other_names_of_the_decided_groups_only()
    {
        var result = CaseConflicts.Keep(Schema, [new(SchemaObjectKind.Table, "Orders")]);

        Assert.Equal(["Orders", "Customer"], result.Tables.Select(t => t.Name));
        Assert.Equal(SchemaObjectKind.View, Assert.Single(CaseConflicts.Find(result)).Kind);
    }
}
