using DbSchemaManager.Application.Browse;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class SchemaBrowserTests
{
    [Fact]
    public void Columns_show_type_with_size_nullability_and_keys()
    {
        var table = new Table(
            "dbo.OrderLine",
            [
                new Column("OrderId", new ColumnType("int", GenericType.Int), false),
                new Column("ProductId", new ColumnType("int", GenericType.Int), false),
                new Column("Note", new ColumnType("nvarchar", GenericType.String, Length: 100, Unicode: true), true, "備註"),
                new Column("Price", new ColumnType("decimal", GenericType.Decimal, Precision: 18, Scale: 2), false),
            ],
            new PrimaryKey("PK_OrderLine", ["OrderId", "ProductId"]),
            ForeignKeys: [new ForeignKey("FK_OrderLine_Order", ["OrderId"], "dbo.Orders", ["Id"])]);

        var columns = SchemaBrowser.Columns(table);

        Assert.Equal(
            [
                new BrowseColumn("OrderId", "int", "No", "PK, FK", "-"),
                new BrowseColumn("ProductId", "int", "No", "PK", "-"),
                new BrowseColumn("Note", "nvarchar(100)", "Yes", "-", "備註"),
                new BrowseColumn("Price", "decimal(18,2)", "No", "-", "-"),
            ],
            columns);
    }

    [Fact]
    public void Type_name_keeps_db_type_that_already_has_parentheses()
    {
        Assert.Equal("NUMBER(10,0)", SchemaBrowser.TypeName(new ColumnType("NUMBER(10,0)", GenericType.BigInt, Precision: 10, Scale: 0)));
    }

    private static readonly DatabaseSchema Schema = new(
        DatabaseKind.SqlServer,
        Tables:
        [
            new Table(
                "dbo.Orders",
                [
                    new Column("Id", new ColumnType("int", GenericType.Int), false),
                    new Column("Email", new ColumnType("nvarchar", GenericType.String, Length: 200, Unicode: true), true),
                ],
                new PrimaryKey("PK_Orders", ["Id"]),
                [new TableIndex("IX_Orders_Email", ["Email"], false)],
                [new ForeignKey("FK_Orders_Customer", ["Id"], "dbo.Customer", ["Id"])],
                [new TableConstraint("CK_Orders_Id", ConstraintKind.Check, [], "([Id]>(0))")]),
        ],
        Views: [new View("dbo.vw_Order", "CREATE VIEW dbo.vw_Order AS\nSELECT Total FROM Orders")]);

    [Fact]
    public void Objects_list_table_children_by_category_with_kind_after_key_and_constraint_names()
    {
        var table = SchemaBrowser.Objects(Schema).Single(o => o.Kind == SchemaObjectKind.Table);

        Assert.Equal(
            [
                (BrowseCategory.Columns, "Column", "Id"),
                (BrowseCategory.Columns, "Column", "Email"),
                (BrowseCategory.Keys, "Key", "PK_Orders（Primary Key）"),
                (BrowseCategory.Keys, "Key", "FK_Orders_Customer（Foreign Key）"),
                (BrowseCategory.Indexes, "Index", "IX_Orders_Email"),
                (BrowseCategory.Constraints, "Constraint", "CK_Orders_Id（Check）"),
            ],
            table.Children.Select(c => (c.Category, c.Type, c.Name)));
    }

    [Fact]
    public void Column_child_shows_property_values()
    {
        var email = SchemaBrowser.Objects(Schema).Single(o => o.Kind == SchemaObjectKind.Table).Children[1];

        Assert.Contains(new BrowseProperty("dbType", "nvarchar"), email.Properties);
        Assert.Contains(new BrowseProperty("Nullable", "NULL"), email.Properties);
    }

    [Fact]
    public void Program_object_keeps_definition_and_has_no_children()
    {
        var view = SchemaBrowser.Objects(Schema).Single(o => o.Kind == SchemaObjectKind.View);

        Assert.Equal("CREATE VIEW dbo.vw_Order AS\nSELECT Total FROM Orders", view.Definition);
        Assert.Empty(view.Children);
    }

    [Theory]
    [InlineData("orders", SchemaObjectKind.Table)]
    [InlineData("ix_orders_email", SchemaObjectKind.Table)]
    [InlineData("nvarchar", SchemaObjectKind.Table)]
    [InlineData("select total", SchemaObjectKind.View)]
    public void Search_matches_name_and_content_ignoring_case(string search, SchemaObjectKind expected)
    {
        var matched = SchemaBrowser.Objects(Schema).Where(o => o.Matches(search)).Select(o => o.Kind).Distinct();

        Assert.Contains(expected, matched);
    }

    [Fact]
    public void Search_without_match_returns_nothing()
    {
        Assert.DoesNotContain(SchemaBrowser.Objects(Schema), o => o.Matches("not-exists"));
    }
}
