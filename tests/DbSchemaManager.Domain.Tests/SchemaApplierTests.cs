using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class SchemaApplierTests
{
    private static Column Col(string name, string dbType = "int", bool nullable = false, int? length = null) =>
        new(name, ColumnTypeMapper.Map(DatabaseKind.SqlServer, dbType, length), nullable);

    private static readonly DatabaseSchema Base = new(DatabaseKind.SqlServer,
        Tables:
        [
            new Table("dbo.Customer",
                [Col("Id"), Col("Name", "nvarchar", length: 200), Col("Email", "nvarchar", true, 200), Col("Status")],
                new PrimaryKey("PK_Customer", ["Id"]),
                [new TableIndex("IX_Customer_Name", ["Name"], false)],
                Constraints: [new TableConstraint("DF_Customer_Status", ConstraintKind.Default, ["Status"], "0")]),
            new Table("dbo.OrderHistory", [Col("Id")]),
        ],
        Views: [new View("dbo.vCustomer", "CREATE VIEW dbo.vCustomer AS SELECT Id, Email FROM dbo.Customer")]);

    private static readonly DatabaseSchema Target = new(DatabaseKind.SqlServer,
        Tables:
        [
            new Table("dbo.Customer",
                [Col("Id"), Col("Name", "nvarchar", length: 100), Col("Status"), Col("Old")],
                new PrimaryKey("PK_Customer", ["Id"]),
                [new TableIndex("IX_Customer_Old", ["Old"], false)]),
            new Table("dbo.Gone", [Col("Id")]),
        ],
        Views: [new View("dbo.vCustomer", "CREATE VIEW dbo.vCustomer AS SELECT Id FROM dbo.Customer")],
        Procedures: [new StoredProcedure("dbo.pOld", "CREATE PROCEDURE dbo.pOld AS SELECT 1")]);

    private static IReadOnlyList<SchemaDifference> Selectable() =>
        SchemaComparer.Compare(Base, Target)
            .Where(d => d.Restriction == DifferenceRestriction.None && !(d.ChildKind is null && d.Kind == DifferenceKind.Modified))
            .ToList();

    [Fact]
    public void Applying_every_selectable_difference_leaves_only_unsupported_drops()
    {
        var applied = SchemaApplier.Apply(Base, Target, Selectable());

        var left = SchemaComparer.Compare(Base, applied).Where(d => !(d.ChildKind is null && d.Kind == DifferenceKind.Modified));
        Assert.All(left, d => Assert.Equal(DifferenceRestriction.UnsupportedDrop, d.Restriction));
        Assert.Equal(["dbo.Customer.Old", "dbo.Gone"], left.Select(d => d.ChildName is null ? d.ObjectName : $"{d.ObjectName}.{d.ChildName}"));
    }

    [Fact]
    public void Uncollected_differences_keep_the_target_content()
    {
        var email = Selectable().Single(d => d.ChildName == "Email");

        var applied = SchemaApplier.Apply(Base, Target, [email]);

        var customer = applied.Tables.Single(t => t.Name == "dbo.Customer");
        Assert.Equal(["Id", "Name", "Email", "Status", "Old"], customer.Columns.Select(c => c.Name));
        Assert.Equal(100, customer.Columns.Single(c => c.Name == "Name").DataType.Length);
        Assert.Equal(["IX_Customer_Old"], customer.Indexes.Select(i => i.Name));
        Assert.DoesNotContain(applied.Tables, t => t.Name == "dbo.OrderHistory");
        Assert.Equal(Target.Views, applied.Views);
    }

    [Fact]
    public void Collected_description_is_applied()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("Email") with { Description = "客戶電子郵件" }])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("Email") with { Description = "信箱" }])]);

        var applied = SchemaApplier.Apply(b, t, SchemaComparer.Compare(b, t).Where(d => d.ChildKind == SchemaChildKind.Column));

        Assert.Equal("客戶電子郵件", applied.Tables.Single().Columns.Single().Description);
    }

    [Fact]
    public void Removed_program_object_and_index_are_removed_from_the_target()
    {
        var removed = Selectable().Where(d => d.Kind == DifferenceKind.Removed).ToList();

        var applied = SchemaApplier.Apply(Base, Target, removed);

        Assert.Empty(applied.Procedures);
        Assert.Empty(applied.Tables.Single(t => t.Name == "dbo.Customer").Indexes);
    }

    [Fact]
    public void Different_database_kinds_cannot_be_applied()
    {
        Assert.Throws<ArgumentException>(() => SchemaApplier.Apply(Base, new DatabaseSchema(DatabaseKind.Oracle), []));
    }

    [Fact]
    public void Unsupported_drop_cannot_be_applied()
    {
        var gone = SchemaComparer.Compare(Base, Target).Single(d => d.ObjectName == "dbo.Gone");

        Assert.Throws<InvalidOperationException>(() => SchemaApplier.Apply(Base, Target, [gone]));
    }
}
