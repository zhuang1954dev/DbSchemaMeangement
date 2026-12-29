using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class DiffDetailsTests
{
    private static Column Col(string name, string dbType, GenericType type, int? length = null, bool nullable = true) =>
        new(name, new ColumnType(dbType, type, length), nullable);

    private static (DiffDetails Details, IReadOnlyList<SchemaDifference> Differences) Compare(DatabaseSchema b, DatabaseSchema t) =>
        (new DiffDetails(b, t), SchemaComparer.Compare(b, t));

    [Fact]
    public void Modified_column_lists_every_property_and_marks_the_different_ones()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "nvarchar", GenericType.String, 200, false)])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "nvarchar", GenericType.String, 100)])]);
        var (details, diffs) = Compare(b, t);
        var column = diffs.Single(d => d.ChildKind == SchemaChildKind.Column);

        var rows = Assert.IsType<PropertyDetail>(details.Of(column)).Rows;

        Assert.Equal(["dbType", "type", "Length", "Precision", "Scale", "Unicode", "Nullable", "描述"], rows.Select(r => r.Name));
        Assert.Equal(["Length", "Nullable"], rows.Where(r => r.IsDifferent).Select(r => r.Name));
        Assert.Equal("Length：100 → 200；Nullable：NULL → NOT NULL", details.Hint(column));
    }

    [Fact]
    public void Changed_description_is_marked_and_hinted_on_one_line()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "int", GenericType.Int) with { Description = "客戶\n電子郵件" }])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "int", GenericType.Int) with { Description = "信箱" }])]);
        var (details, diffs) = Compare(b, t);
        var column = diffs.Single(d => d.ChildKind == SchemaChildKind.Column);

        var row = Assert.Single(Assert.IsType<PropertyDetail>(details.Of(column)).Rows, r => r.IsDifferent);

        Assert.Equal(("描述", "客戶\n電子郵件", "信箱"), (row.Name, row.Base, row.Target));
        Assert.Equal("描述：信箱 → 客戶 電子郵件", details.Hint(column));
    }

    [Fact]
    public void Split_column_hints_and_lists_only_its_own_part()
    {
        var column = Col("V", "int", GenericType.Int);
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [column with { Description = "編號", Identity = new Identity(1, 1) }])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [column])]);
        var details = new DiffDetails(b, t);

        var parts = SchemaComparer.Compare(b, t, DatabaseKind.SqlServer).Where(d => d.ChildKind == SchemaChildKind.Column).ToList();

        Assert.Equal(["描述：— → 編號", "IDENTITY：無 → (1,1)"], parts.Select(details.Hint));
        Assert.Equal(new PropertyRow("IDENTITY", "(1,1)", "無", true), Assert.Single(Assert.IsType<PropertyDetail>(details.Of(parts[1])).Rows));
    }

    [Fact]
    public void Oracle_identity_start_is_listed_but_not_a_difference()
    {
        static DatabaseSchema With(Identity i, string description) => new(DatabaseKind.Oracle,
            [new Table("T", [Col("ID", "NUMBER(10)", GenericType.Int) with { Identity = i, Description = description }])]);
        var (details, diffs) = Compare(With(new Identity(171, 1), "編號"), With(new Identity(1, 1), "舊"));

        var column = diffs.Single(d => d.ChildKind == SchemaChildKind.Column);
        Assert.Equal("描述：舊 → 編號", details.Hint(column));
        Assert.Contains(new PropertyRow("IDENTITY", "(171,1)", "(1,1)", false), Assert.IsType<PropertyDetail>(details.Of(column)).Rows);
    }

    [Fact]
    public void Settings_are_listed_only_when_one_side_uses_them()
    {
        static DatabaseSchema With(TableIndex i, ForeignKey f) =>
            new(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("A", "int", GenericType.Int)], Indexes: [i], ForeignKeys: [f])]);
        var index = new TableIndex("IX", ["A"], false);
        var key = new ForeignKey("FK", ["A"], "dbo.P", ["Id"]);
        var (details, diffs) = Compare(
            With(index with { DescendingColumns = ["A"], Filter = "([A]>(1))", IncludedColumns = ["B", "C"] }, key with { OnDelete = ReferentialAction.Cascade }),
            With(index, key));

        Assert.Equal("Columns：(A) → (A DESC)；INCLUDE：無 → (B, C)；篩選條件：無 → ([A]>(1))", details.Hint(diffs.Single(d => d.ChildKind == SchemaChildKind.Index)));
        Assert.Equal("ON DELETE：無 → CASCADE", details.Hint(diffs.Single(d => d.ChildKind == SchemaChildKind.ForeignKey)));
        var rows = Assert.IsType<PropertyDetail>(details.Of(diffs.Single(d => d.ChildKind == SchemaChildKind.ForeignKey))).Rows;
        Assert.Equal(["Columns", "參照 table", "參照欄位", "ON DELETE"], rows.Select(r => r.Name));
    }

    [Fact]
    public void Cross_database_description_differing_only_in_case_is_marked()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "int", GenericType.Int) with { Description = "Email" }])]);
        var t = new DatabaseSchema(DatabaseKind.Oracle, [new Table("T", [Col("V", "NUMBER", GenericType.Int) with { Description = "EMAIL" }])]);
        var (details, diffs) = Compare(b, t);

        Assert.Equal("描述：EMAIL → Email", details.Hint(diffs.Single(d => d.ChildKind == SchemaChildKind.Column)));
    }

    [Fact]
    public void Added_child_shows_missing_on_the_target_side_and_hints_its_summary()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("A", "int", GenericType.Int)], Indexes: [new TableIndex("IX_A", ["A"], true)])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("A", "int", GenericType.Int)])]);
        var (details, diffs) = Compare(b, t);
        var index = diffs.Single(d => d.ChildKind == SchemaChildKind.Index);

        var rows = Assert.IsType<PropertyDetail>(details.Of(index)).Rows;

        Assert.All(rows, r => Assert.Equal(DiffDetails.Missing, r.Target));
        Assert.All(rows, r => Assert.False(r.IsDifferent));
        Assert.Equal(["(A)", "是"], rows.Select(r => r.Base));
        Assert.Equal(index.BaseText, details.Hint(index));
    }

    [Fact]
    public void Whole_new_table_outlines_its_columns_and_keys()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer,
            [new Table("dbo.LOG", [Col("ID", "bigint", GenericType.BigInt, nullable: false) with { Description = "編號" }, Col("NO", "varchar", GenericType.String, 20)], new PrimaryKey("PK_LOG", ["ID"]))]);
        var (details, diffs) = Compare(b, new DatabaseSchema(DatabaseKind.SqlServer));
        var table = Assert.Single(diffs);

        var outline = Assert.IsType<TableOutlineDetail>(details.Of(table));

        Assert.Equal([("ID", "bigint NOT NULL，描述：編號"), ("NO", "varchar(20) NULL")], outline.Columns.Select(c => (c.Name, c.Base)));
        Assert.Equal(["Primary Key：PK_LOG (ID)"], outline.Others);
        Assert.Equal("整個 table（2 個欄位）", details.Hint(table));
    }

    [Fact]
    public void Cross_database_does_not_mark_dbtype_as_different()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "nvarchar", GenericType.String, 200)])]);
        var t = new DatabaseSchema(DatabaseKind.PostgreSql, [new Table("public.t", [Col("v", "varchar", GenericType.String, 100)])]);
        var (details, diffs) = Compare(b, t);
        var column = diffs.Single(d => d.ChildKind == SchemaChildKind.Column);

        var rows = Assert.IsType<PropertyDetail>(details.Of(column)).Rows;

        Assert.Equal(["Length"], rows.Where(r => r.IsDifferent).Select(r => r.Name));
        Assert.Equal(("nvarchar", "varchar"), (rows[0].Base, rows[0].Target));
    }

    [Fact]
    public void Program_object_detail_is_both_definitions()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, Views: [new View("dbo.V", "SELECT 1")]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, Views: [new View("dbo.V", "SELECT 2")]);
        var (details, diffs) = Compare(b, t);

        Assert.Equal(new DefinitionDetail("SELECT 1", "SELECT 2"), details.Of(Assert.Single(diffs)));
    }

    [Fact]
    public void Hint_is_searchable()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "nvarchar", GenericType.String, 200)])]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [Col("V", "nvarchar", GenericType.String, 100)])]);
        var (details, diffs) = Compare(b, t);
        var selection = new DiffSelection(diffs, details.Hint);

        Assert.Single(selection.Items, new DiffFilter("100 → 200").Matches);
    }
}
