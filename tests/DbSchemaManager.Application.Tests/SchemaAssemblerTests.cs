using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class SchemaAssemblerTests
{
    private static SchemaRows SqlServerRows() => new()
    {
        Columns =
        [
            new ColumnRow("dbo.Customer", "Email", 2, "nvarchar", 100, 0, 0, true),
            new ColumnRow("dbo.Customer", "Id", 1, "int", 4, 10, 0, false),
            new ColumnRow("dbo.Customer", "Balance", 3, "decimal", 9, 18, 2, false),
            new ColumnRow("dbo.Customer", "Area", 4, "geography", -1, 0, 0, true),
            new ColumnRow("dbo.Region", "Id", 1, "int", 4, 10, 0, false),
        ],
        PrimaryKeys = [new KeyColumnRow("dbo.Customer", "PK_Customer", 1, "Id")],
        UniqueConstraints =
        [
            new KeyColumnRow("dbo.Customer", "UQ_Customer", 2, "Id"),
            new KeyColumnRow("dbo.Customer", "UQ_Customer", 1, "Email"),
        ],
        Indexes =
        [
            new IndexColumnRow("dbo.Customer", "IX_B", false, 1, "Balance"),
            new IndexColumnRow("dbo.Customer", "IX_A", true, 2, "Id"),
            new IndexColumnRow("dbo.Customer", "IX_A", true, 1, "Email"),
        ],
        ForeignKeys =
        [
            new ForeignKeyColumnRow("dbo.Customer", "FK_Region", 2, "Email", "dbo.Region", "Code"),
            new ForeignKeyColumnRow("dbo.Customer", "FK_Region", 1, "Id", "dbo.Region", "Id"),
        ],
        ExpressionConstraints =
        [
            new ExpressionConstraintRow("dbo.Customer", "DF_Email", ConstraintKind.Default, "Email", "('')"),
            new ExpressionConstraintRow("dbo.Customer", "CK_Balance", ConstraintKind.Check, null, "([Balance]>=(0))"),
        ],
        Views = [new DefinitionRow("dbo.vB", "B"), new DefinitionRow("dbo.vA", "A")],
        Procedures = [new DefinitionRow("dbo.pGet", "CREATE PROCEDURE ...")],
        Triggers = [new DefinitionRow("dbo.trCustomer", "CREATE TRIGGER ...")],
        Types = [new DefinitionRow("dbo.Phone", "CREATE TYPE ...")],
    };

    [Fact]
    public void Column_description_is_kept_and_empty_means_none()
    {
        var schema = SchemaAssembler.Build(DatabaseKind.Oracle, new SchemaRows
        {
            Columns =
            [
                new ColumnRow("ORDERS", "ID", 1, "NUMBER", 22, 9, 0, false, "訂單編號"),
                new ColumnRow("ORDERS", "NOTE", 2, "CLOB", null, null, null, true, ""),
                new ColumnRow("ORDERS", "CREATED", 3, "DATE", null, null, null, true),
            ],
        });

        Assert.Equal(["訂單編號", null, null], schema.Tables.Single().Columns.Select(c => c.Description));
    }

    [Fact]
    public void Tables_and_columns_are_ordered_and_types_are_mapped()
    {
        var schema = SchemaAssembler.Build(DatabaseKind.SqlServer, SqlServerRows());

        Assert.Equal(DatabaseKind.SqlServer, schema.Kind);
        Assert.Equal(["dbo.Customer", "dbo.Region"], schema.Tables.Select(t => t.Name));
        var columns = schema.Tables[0].Columns;
        Assert.Equal(["Id", "Email", "Balance", "Area"], columns.Select(c => c.Name));
        Assert.Equal(new ColumnType("int", GenericType.Int), columns[0].DataType);
        Assert.Equal(new ColumnType("nvarchar", GenericType.String, Length: 100, Unicode: true), columns[1].DataType);
        Assert.Equal(new ColumnType("decimal", GenericType.Decimal, Precision: 18, Scale: 2), columns[2].DataType);
        Assert.Equal(GenericType.Other, columns[3].DataType.Type);
        Assert.False(columns[0].IsNullable);
        Assert.True(columns[1].IsNullable);
    }

    [Fact]
    public void Keys_indexes_and_foreign_keys_use_column_order()
    {
        var table = SchemaAssembler.Build(DatabaseKind.SqlServer, SqlServerRows()).Tables[0];

        Assert.Equal("PK_Customer", table.PrimaryKey!.Name);
        Assert.Equal(["Id"], table.PrimaryKey.Columns);
        Assert.Equal(["IX_A", "IX_B"], table.Indexes.Select(i => i.Name));
        Assert.Equal(["Email", "Id"], table.Indexes[0].Columns);
        Assert.True(table.Indexes[0].IsUnique);
        Assert.False(table.Indexes[1].IsUnique);
        var fk = Assert.Single(table.ForeignKeys);
        Assert.Equal(["Id", "Email"], fk.Columns);
        Assert.Equal("dbo.Region", fk.ReferencedTable);
        Assert.Equal(["Id", "Code"], fk.ReferencedColumns);
    }

    [Fact]
    public void Constraints_cover_check_default_and_unique()
    {
        var table = SchemaAssembler.Build(DatabaseKind.SqlServer, SqlServerRows()).Tables[0];

        Assert.Equal(
            [(ConstraintKind.Check, "CK_Balance"), (ConstraintKind.Default, "DF_Email"), (ConstraintKind.Unique, "UQ_Customer")],
            table.Constraints.Select(c => (c.Kind, c.Name)));
        Assert.Equal("([Balance]>=(0))", table.Constraints[0].Expression);
        Assert.Empty(table.Constraints[0].Columns);
        Assert.Equal(["Email"], table.Constraints[1].Columns);
        Assert.Equal("('')", table.Constraints[1].Expression);
        Assert.Equal(["Email", "Id"], table.Constraints[2].Columns);
    }

    [Fact]
    public void Table_without_keys_has_no_primary_key_or_children()
    {
        var region = SchemaAssembler.Build(DatabaseKind.SqlServer, SqlServerRows()).Tables[1];

        Assert.Null(region.PrimaryKey);
        Assert.Empty(region.Indexes);
        Assert.Empty(region.ForeignKeys);
        Assert.Empty(region.Constraints);
    }

    [Fact]
    public void Program_objects_keep_definition_and_are_sorted_by_name()
    {
        var schema = SchemaAssembler.Build(DatabaseKind.SqlServer, SqlServerRows());

        Assert.Equal(["dbo.vA", "dbo.vB"], schema.Views.Select(v => v.Name));
        Assert.Equal("CREATE PROCEDURE ...", Assert.Single(schema.Procedures).Definition);
        Assert.Empty(schema.Functions);
        Assert.Equal("dbo.trCustomer", Assert.Single(schema.Triggers).Name);
        Assert.Equal("dbo.Phone", Assert.Single(schema.Types).Name);
    }

    [Fact]
    public void Oracle_number_columns_map_by_precision()
    {
        var rows = new SchemaRows
        {
            Columns =
            [
                new ColumnRow("ORDERS", "ID", 1, "NUMBER", 22, 9, 0, false),
                new ColumnRow("ORDERS", "AMOUNT", 2, "NUMBER", 22, 12, 2, true),
                new ColumnRow("ORDERS", "CREATED", 3, "TIMESTAMP(6)", 11, null, 6, true),
            ],
        };

        var columns = SchemaAssembler.Build(DatabaseKind.Oracle, rows).Tables[0].Columns;

        Assert.Equal(GenericType.Int, columns[0].DataType.Type);
        Assert.Equal(GenericType.Decimal, columns[1].DataType.Type);
        Assert.Equal(new ColumnType("TIMESTAMP(6)", GenericType.DateTime), columns[2].DataType);
    }

    [Fact]
    public void Empty_rows_produce_empty_schema()
    {
        var schema = SchemaAssembler.Build(DatabaseKind.Oracle, new SchemaRows());

        Assert.Empty(schema.Tables);
        Assert.Empty(schema.Views);
    }
}
