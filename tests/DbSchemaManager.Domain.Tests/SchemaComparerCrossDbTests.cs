using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class SchemaComparerCrossDbTests
{
    private static Column Col(DatabaseKind kind, string name, string dbType, int? length = null, int? precision = null, int? scale = null, bool nullable = true) =>
        new(name, ColumnTypeMapper.Map(kind, dbType, length, precision, scale), nullable);

    private static DatabaseSchema SqlServer(params Table[] tables) => new(DatabaseKind.SqlServer, tables);

    private static DatabaseSchema Postgres(params Table[] tables) => new(DatabaseKind.PostgreSql, tables);

    [Fact]
    public void Nvarchar_200_and_postgres_varchar_200_are_the_same()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("dbo.Customer", [Col(DatabaseKind.SqlServer, "Name", "nvarchar", 200)])),
            Postgres(new Table("public.customer", [Col(DatabaseKind.PostgreSql, "name", "character varying", 200)])));

        Assert.Empty(result);
    }

    [Fact]
    public void Same_database_kind_still_compares_by_db_type()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("dbo.T", [Col(DatabaseKind.SqlServer, "A", "int")])),
            SqlServer(new Table("dbo.T", [Col(DatabaseKind.SqlServer, "A", "bigint")])));

        Assert.Equal(DifferenceKind.Modified, result[1].Kind);
    }

    [Fact]
    public void Cross_db_length_difference_is_modified_and_described_with_generic_type()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("dbo.T", [Col(DatabaseKind.SqlServer, "A", "nvarchar", 200)])),
            Postgres(new Table("public.t", [Col(DatabaseKind.PostgreSql, "a", "varchar", 100)])));

        var column = result[1];
        Assert.Equal(DifferenceKind.Modified, column.Kind);
        Assert.Equal("string(200) NULL", column.BaseText);
        Assert.Equal("string(100) NULL", column.TargetText);
        Assert.Equal(DifferenceRestriction.None, column.Restriction);
    }

    [Fact]
    public void Cross_db_unicode_difference_is_modified()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "varchar", 10)])),
            new DatabaseSchema(DatabaseKind.Oracle, [new Table("T", [Col(DatabaseKind.Oracle, "A", "NVARCHAR2", 10)])]));

        Assert.Equal(DifferenceKind.Modified, result[1].Kind);
    }

    [Fact]
    public void Cross_db_decimal_precision_is_compared()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "decimal", precision: 18, scale: 2)])),
            Postgres(new Table("T", [Col(DatabaseKind.PostgreSql, "A", "numeric", precision: 18, scale: 4)])));

        Assert.Equal(DifferenceKind.Modified, result[1].Kind);
    }

    [Fact]
    public void Cross_db_description_is_compared()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "int") with { Description = "編號" }])),
            Postgres(new Table("T", [Col(DatabaseKind.PostgreSql, "A", "integer")])));

        Assert.Equal(DifferenceKind.Modified, result.Single(d => d.ChildKind == SchemaChildKind.Column).Kind);
    }

    [Fact]
    public void Other_type_column_added_is_marked_manual()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("dbo.T", [Col(DatabaseKind.SqlServer, "Id", "int"), Col(DatabaseKind.SqlServer, "Area", "geography")])),
            Postgres(new Table("public.t", [Col(DatabaseKind.PostgreSql, "id", "integer")])));

        var column = result.Single(d => d.ChildKind == SchemaChildKind.Column);
        Assert.Equal(DifferenceKind.Added, column.Kind);
        Assert.Equal(DifferenceRestriction.NotConvertible, column.Restriction);
    }

    [Fact]
    public void Other_type_on_target_side_modified_column_is_marked_manual()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "int")])),
            Postgres(new Table("T", [Col(DatabaseKind.PostgreSql, "A", "tsvector")])));

        var column = result.Single(d => d.ChildKind == SchemaChildKind.Column);
        Assert.Equal(DifferenceKind.Modified, column.Kind);
        Assert.Equal(DifferenceRestriction.NotConvertible, column.Restriction);
    }

    [Fact]
    public void Other_type_on_both_sides_compares_raw_db_type()
    {
        var same = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "geography")])),
            Postgres(new Table("T", [Col(DatabaseKind.PostgreSql, "A", "geography")])));
        var different = SchemaComparer.Compare(
            SqlServer(new Table("T", [Col(DatabaseKind.SqlServer, "A", "geography")])),
            Postgres(new Table("T", [Col(DatabaseKind.PostgreSql, "A", "tsvector")])));

        Assert.Empty(same);
        Assert.Equal(DifferenceRestriction.NotConvertible, different.Single(d => d.ChildKind == SchemaChildKind.Column).Restriction);
    }

    [Fact]
    public void Cross_db_names_are_matched_ignoring_case_and_schema_prefix()
    {
        var result = SchemaComparer.Compare(
            SqlServer(new Table("dbo.Customer", [Col(DatabaseKind.SqlServer, "Id", "int"), Col(DatabaseKind.SqlServer, "Email", "nvarchar", 50)])),
            Postgres(new Table("public.customer", [Col(DatabaseKind.PostgreSql, "id", "integer")])));

        Assert.Equal("dbo.Customer", result[0].ObjectName);
        Assert.Equal(DifferenceKind.Modified, result[0].Kind);
        var column = result[1];
        Assert.Equal("Email", column.ChildName);
        Assert.Equal(DifferenceKind.Added, column.Kind);
    }

    [Fact]
    public void Cross_db_program_objects_are_compared_by_definition_text()
    {
        var result = SchemaComparer.Compare(
            new DatabaseSchema(DatabaseKind.SqlServer, Views: [new View("dbo.v", "SELECT 1")]),
            new DatabaseSchema(DatabaseKind.PostgreSql, Views: [new View("public.v", "SELECT 2")]));

        var diff = Assert.Single(result);
        Assert.Equal(DifferenceKind.Modified, diff.Kind);
        Assert.Equal("SELECT 1", diff.BaseText);
        Assert.Equal("SELECT 2", diff.TargetText);
    }
}
