using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Domain.Tests;

public class SchemaComparerTests
{
    private static Column Col(string name, string dbType = "int", bool nullable = false, int? length = null) =>
        new(name, ColumnTypeMapper.Map(DatabaseKind.SqlServer, dbType, length), nullable);

    private static DatabaseSchema Schema(
        IEnumerable<Table>? tables = null,
        IEnumerable<View>? views = null,
        IEnumerable<StoredProcedure>? procedures = null,
        IEnumerable<Function>? functions = null,
        IEnumerable<Trigger>? triggers = null,
        IEnumerable<UserType>? types = null) =>
        new(DatabaseKind.SqlServer, tables?.ToList(), views?.ToList(), procedures?.ToList(),
            functions?.ToList(), triggers?.ToList(), types?.ToList());

    private static Table Customer(params Column[] columns) => new("dbo.Customer", columns);

    [Fact]
    public void Identical_schemas_have_no_differences()
    {
        var table = Customer(Col("Id"));

        Assert.Empty(SchemaComparer.Compare(Schema([table]), Schema([table])));
    }

    [Theory]
    [InlineData("客戶電子郵件", "信箱")]
    [InlineData("客戶電子郵件", null)]
    [InlineData(null, "信箱")]
    public void Column_with_only_a_different_description_is_modified_and_selectable(string? b, string? t)
    {
        var result = SchemaComparer.Compare(
            Schema([Customer(Col("Email") with { Description = b })]),
            Schema([Customer(Col("Email") with { Description = t })]));

        var column = result.Single(d => d.ChildKind == SchemaChildKind.Column);
        Assert.Equal((DifferenceKind.Modified, DifferenceRestriction.None), (column.Kind, column.Restriction));
    }

    [Fact]
    public void Table_only_in_base_is_added()
    {
        var diff = Assert.Single(SchemaComparer.Compare(Schema([Customer(Col("Id"))]), Schema()));

        Assert.Equal(SchemaObjectKind.Table, diff.ObjectKind);
        Assert.Equal("dbo.Customer", diff.ObjectName);
        Assert.Null(diff.ChildKind);
        Assert.Equal(DifferenceKind.Added, diff.Kind);
        Assert.Equal(DifferenceRestriction.None, diff.Restriction);
    }

    [Fact]
    public void Table_only_in_target_is_removed_and_unsupported()
    {
        var diff = Assert.Single(SchemaComparer.Compare(Schema(), Schema([Customer(Col("Id"))])));

        Assert.Equal(DifferenceKind.Removed, diff.Kind);
        Assert.Equal(DifferenceRestriction.UnsupportedDrop, diff.Restriction);
    }

    [Fact]
    public void New_column_makes_table_modified_and_column_added()
    {
        var result = SchemaComparer.Compare(
            Schema([Customer(Col("Id"), Col("Email", "nvarchar", true, 100))]),
            Schema([Customer(Col("Id"))]));

        Assert.Equal(2, result.Count);
        Assert.Equal((SchemaObjectKind.Table, (SchemaChildKind?)null, DifferenceKind.Modified), (result[0].ObjectKind, result[0].ChildKind, result[0].Kind));
        Assert.Equal(SchemaChildKind.Column, result[1].ChildKind);
        Assert.Equal("Email", result[1].ChildName);
        Assert.Equal(DifferenceKind.Added, result[1].Kind);
        Assert.Equal("nvarchar(100) NULL", result[1].BaseText);
        Assert.Null(result[1].TargetText);
    }

    [Fact]
    public void Missing_column_in_base_is_removed_and_unsupported()
    {
        var result = SchemaComparer.Compare(
            Schema([Customer(Col("Id"))]),
            Schema([Customer(Col("Id"), Col("Old"))]));

        var column = result[1];
        Assert.Equal(DifferenceKind.Removed, column.Kind);
        Assert.Equal(DifferenceRestriction.UnsupportedDrop, column.Restriction);
        Assert.Equal("int NOT NULL", column.TargetText);
    }

    [Theory]
    [InlineData("int", false, null, "bigint", false, null)]
    [InlineData("int", false, null, "int", true, null)]
    [InlineData("nvarchar", false, 50, "nvarchar", false, 100)]
    public void Changed_column_is_modified_with_both_sides(
        string bType, bool bNull, int? bLen, string tType, bool tNull, int? tLen)
    {
        var result = SchemaComparer.Compare(
            Schema([Customer(Col("A", bType, bNull, bLen))]),
            Schema([Customer(Col("A", tType, tNull, tLen))]));

        Assert.Equal(DifferenceKind.Modified, result[0].Kind);
        var column = result[1];
        Assert.Equal(DifferenceKind.Modified, column.Kind);
        Assert.NotNull(column.BaseText);
        Assert.NotNull(column.TargetText);
        Assert.NotEqual(column.BaseText, column.TargetText);
    }

    [Fact]
    public void Primary_key_added_removed_and_modified()
    {
        var withKey = new Table("T", [Col("A"), Col("B")], new PrimaryKey("PK", ["A"]));
        var otherKey = new Table("T", [Col("A"), Col("B")], new PrimaryKey("PK", ["A", "B"]));
        var noKey = new Table("T", [Col("A"), Col("B")]);

        Assert.Equal(DifferenceKind.Added, Child(withKey, noKey, SchemaChildKind.PrimaryKey).Kind);
        Assert.Equal(DifferenceKind.Removed, Child(noKey, withKey, SchemaChildKind.PrimaryKey).Kind);
        var modified = Child(withKey, otherKey, SchemaChildKind.PrimaryKey);
        Assert.Equal(DifferenceKind.Modified, modified.Kind);
        Assert.Equal("(A)", modified.BaseText);
        Assert.Equal("(A, B)", modified.TargetText);
    }

    [Fact]
    public void Index_added_removed_and_modified()
    {
        var a = new Table("T", [Col("A")], Indexes: [new TableIndex("IX", ["A"], false)]);
        var b = new Table("T", [Col("A")], Indexes: [new TableIndex("IX", ["A"], true)]);
        var none = new Table("T", [Col("A")]);

        Assert.Equal(DifferenceKind.Added, Child(a, none, SchemaChildKind.Index).Kind);
        Assert.Equal(DifferenceKind.Removed, Child(none, a, SchemaChildKind.Index).Kind);
        Assert.Equal(DifferenceKind.Modified, Child(a, b, SchemaChildKind.Index).Kind);
    }

    [Fact]
    public void Foreign_key_added_removed_and_modified()
    {
        var a = new Table("T", [Col("A")], ForeignKeys: [new ForeignKey("FK", ["A"], "R", ["Id"])]);
        var b = new Table("T", [Col("A")], ForeignKeys: [new ForeignKey("FK", ["A"], "Other", ["Id"])]);
        var none = new Table("T", [Col("A")]);

        Assert.Equal(DifferenceKind.Added, Child(a, none, SchemaChildKind.ForeignKey).Kind);
        Assert.Equal(DifferenceKind.Removed, Child(none, a, SchemaChildKind.ForeignKey).Kind);
        Assert.Equal(DifferenceKind.Modified, Child(a, b, SchemaChildKind.ForeignKey).Kind);
    }

    [Theory]
    [InlineData(ConstraintKind.Check, "A > 0", "A > 1")]
    [InlineData(ConstraintKind.Default, "(0)", "(1)")]
    public void Expression_constraint_added_removed_and_modified(ConstraintKind kind, string x, string y)
    {
        Table With(string expr) => new("T", [Col("A")], Constraints: [new TableConstraint("C", kind, ["A"], expr)]);
        var none = new Table("T", [Col("A")]);

        var added = Child(With(x), none, SchemaChildKind.Constraint);
        Assert.Equal(DifferenceKind.Added, added.Kind);
        Assert.Equal(kind, added.ConstraintType);
        Assert.Equal(DifferenceKind.Removed, Child(none, With(x), SchemaChildKind.Constraint).Kind);
        Assert.Equal(DifferenceKind.Modified, Child(With(x), With(y), SchemaChildKind.Constraint).Kind);
    }

    [Fact]
    public void Unique_constraint_added_removed_and_modified()
    {
        Table With(params string[] cols) => new("T", [Col("A"), Col("B")], Constraints: [new TableConstraint("UQ", ConstraintKind.Unique, cols)]);
        var none = new Table("T", [Col("A"), Col("B")]);

        Assert.Equal(DifferenceKind.Added, Child(With("A"), none, SchemaChildKind.Constraint).Kind);
        Assert.Equal(DifferenceKind.Removed, Child(none, With("A"), SchemaChildKind.Constraint).Kind);
        Assert.Equal(DifferenceKind.Modified, Child(With("A"), With("A", "B"), SchemaChildKind.Constraint).Kind);
    }

    [Fact]
    public void Same_name_but_different_constraint_kind_are_different_constraints()
    {
        var a = new Table("T", [Col("A")], Constraints: [new TableConstraint("C", ConstraintKind.Check, [], "A > 0")]);
        var b = new Table("T", [Col("A")], Constraints: [new TableConstraint("C", ConstraintKind.Unique, ["A"])]);

        var result = SchemaComparer.Compare(Schema([a]), Schema([b]));

        Assert.Equal([DifferenceKind.Added, DifferenceKind.Removed], result.Skip(1).Select(d => d.Kind));
    }

    private static SchemaDifference Child(Table b, Table t, SchemaChildKind kind) =>
        SchemaComparer.Compare(Schema([b]), Schema([t])).Single(d => d.ChildKind == kind);

    [Fact]
    public void View_added_removed_and_modified_with_both_definitions()
    {
        var a = new View("dbo.v", "SELECT 1");
        var b = new View("dbo.v", "SELECT 2");

        var added = Assert.Single(SchemaComparer.Compare(Schema(views: [a]), Schema()));
        Assert.Equal((SchemaObjectKind.View, SchemaChildKind.Definition, DifferenceKind.Added), (added.ObjectKind, added.ChildKind!.Value, added.Kind));
        Assert.Equal("SELECT 1", added.BaseText);
        Assert.Equal(DifferenceKind.Removed, Assert.Single(SchemaComparer.Compare(Schema(), Schema(views: [a]))).Kind);
        var modified = Assert.Single(SchemaComparer.Compare(Schema(views: [a]), Schema(views: [b])));
        Assert.Equal(DifferenceKind.Modified, modified.Kind);
        Assert.Equal("SELECT 1", modified.BaseText);
        Assert.Equal("SELECT 2", modified.TargetText);
    }

    [Fact]
    public void Procedure_function_trigger_and_type_are_compared_by_definition()
    {
        var result = SchemaComparer.Compare(
            Schema(
                procedures: [new StoredProcedure("p", "A")],
                functions: [new Function("f", "A")],
                triggers: [new Trigger("tr", "A")],
                types: [new UserType("ty", "A")]),
            Schema(
                procedures: [new StoredProcedure("p", "B")],
                functions: [new Function("f", "B")],
                triggers: [new Trigger("tr", "B")],
                types: [new UserType("ty", "B")]));

        Assert.Equal(
            [SchemaObjectKind.Procedure, SchemaObjectKind.Function, SchemaObjectKind.Trigger, SchemaObjectKind.Type],
            result.Select(d => d.ObjectKind));
        Assert.All(result, d => Assert.Equal(DifferenceKind.Modified, d.Kind));
    }

    [Fact]
    public void Definitions_differing_only_in_line_endings_or_trailing_whitespace_are_equal()
    {
        var result = SchemaComparer.Compare(
            Schema(views: [new View("v", "SELECT 1\r\nFROM t\r\n")]),
            Schema(views: [new View("v", "SELECT 1\nFROM t")]));

        Assert.Empty(result);
    }
}
