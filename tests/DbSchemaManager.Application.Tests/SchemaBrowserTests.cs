using DbSchemaManager.Application.Browse;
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
                new Column("Note", new ColumnType("nvarchar", GenericType.String, Length: 100, Unicode: true), true),
                new Column("Price", new ColumnType("decimal", GenericType.Decimal, Precision: 18, Scale: 2), false),
            ],
            new PrimaryKey("PK_OrderLine", ["OrderId", "ProductId"]),
            ForeignKeys: [new ForeignKey("FK_OrderLine_Order", ["OrderId"], "dbo.Orders", ["Id"])]);

        var columns = SchemaBrowser.Columns(table);

        Assert.Equal(
            [
                new BrowseColumn("OrderId", "int", "No", "PK, FK"),
                new BrowseColumn("ProductId", "int", "No", "PK"),
                new BrowseColumn("Note", "nvarchar(100)", "Yes", "-"),
                new BrowseColumn("Price", "decimal(18,2)", "No", "-"),
            ],
            columns);
    }

    [Fact]
    public void Type_name_keeps_db_type_that_already_has_parentheses()
    {
        Assert.Equal("NUMBER(10,0)", SchemaBrowser.TypeName(new ColumnType("NUMBER(10,0)", GenericType.BigInt, Precision: 10, Scale: 0)));
    }
}
