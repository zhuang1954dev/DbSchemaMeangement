using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class SchemaNamesTests
{
    [Theory]
    [InlineData("dbo.Customer", "Customer")]
    [InlineData("Customer", "Customer")]
    [InlineData("db.dbo.Customer", "Customer")]
    public void Unqualified_removes_the_schema_prefix(string name, string expected) =>
        Assert.Equal(expected, SchemaNames.Unqualified(name));

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Comparer_ignores_case_only_across_databases(bool cross, bool expected) =>
        Assert.Equal(expected, SchemaNames.Comparer(cross).Equals("Customer", "CUSTOMER"));
}
