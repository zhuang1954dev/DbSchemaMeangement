using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class SqlGenerationRunTests
{
    /// <summary>每個動作只輸出名稱，用來檢查共用流程呼叫了哪些動作與順序。</summary>
    private sealed class FakeRun(IReadOnlyList<SchemaDifference> items, DatabaseSchema b, DatabaseSchema t)
        : SqlGenerationRun(DatabaseKind.PostgreSql, items, b, t)
    {
        protected override string TableName(string name) => name;

        protected override IReadOnlyList<SqlStatement> CreateTable(Table table, string name) => [new($"create {name}")];

        protected override IReadOnlyList<SqlStatement> AddColumn(Table source, Column column, TableConstraint? @default, string table)
        {
            Warn($"warn {column.Name}");
            return [new($"add column {table}.{column.Name} default {@default?.Expression ?? "none"}")];
        }

        protected override IReadOnlyList<SqlStatement> ModifyColumn(Table source, Column column, Column? old, string table) =>
            [new($"modify column {table}.{old?.Name} to {column.Name}")];

        protected override IReadOnlyList<SqlStatement> ManualColumn(ManualColumnChange change)
        {
            Comment("line 1\nline 2");
            return [new($"manual column {change.TableSql}.{change.Old.Name}")];
        }

        protected override SqlStatement AddPrimaryKey(PrimaryKey key, string table) => new($"add pk {key.Name}");

        protected override SqlStatement DropPrimaryKey(PrimaryKey key, string table) => new($"drop pk {key.Name}");

        protected override SqlStatement CreateIndex(TableIndex index, string table) => new($"add index {index.Name}");

        protected override SqlStatement DropIndex(TableIndex index, string table) => new($"drop index {index.Name}");

        protected override SqlStatement AddForeignKey(ForeignKey key, string table) => new($"add fk {key.Name} to {ReferencedName(key.ReferencedTable)}");

        protected override SqlStatement DropForeignKey(ForeignKey key, string table) => new($"drop fk {key.Name}");

        protected override SqlStatement AddConstraint(TableConstraint constraint, string table) => new($"add constraint {constraint.Name}");

        protected override SqlStatement DropConstraint(TableConstraint constraint, string table) => new($"drop constraint {constraint.Name}");

        protected override IReadOnlyList<SqlStatement> ProgramSql(SchemaDifference d) => [new($"program {d.ObjectName}")];
    }

    private static Column Col(string name) => new(name, new ColumnType("int", GenericType.Int), false);

    private static readonly Table BaseTable = new(
        "public.t",
        [Col("id"), Col("status")],
        new PrimaryKey("pk_new", ["id"]),
        [new TableIndex("ix", ["id"], true)],
        [new ForeignKey("fk", ["id"], "public.other", ["id"])],
        [new TableConstraint("df", ConstraintKind.Default, ["status"], "0"), new TableConstraint("ck", ConstraintKind.Check, [], "id > 0")]);

    private static readonly Table TargetTable = new(
        "public.t",
        [Col("id")],
        new PrimaryKey("pk_old", ["id"]),
        [new TableIndex("ix", ["id"], false)],
        [new ForeignKey("fk", ["id"], "public.old", ["id"])],
        [new TableConstraint("ck", ConstraintKind.Check, [], "id > 1")]);

    private static SchemaDifference Child(SchemaChildKind child, string name, DifferenceKind kind, ConstraintKind? constraint = null) =>
        new(SchemaObjectKind.Table, "public.t", child, name, kind, ConstraintType: constraint);

    private static readonly SchemaDifference AddedStatus = Child(SchemaChildKind.Column, "status", DifferenceKind.Added);

    private static readonly SchemaDifference AddedDefault =
        Child(SchemaChildKind.Constraint, "df", DifferenceKind.Added, ConstraintKind.Default);

    private static IReadOnlyList<ItemSql> Generate(params SchemaDifference[] items) =>
        new FakeRun(items, new(DatabaseKind.PostgreSql, [BaseTable]), new(DatabaseKind.PostgreSql, [TargetTable])).Generate();

    private static string[] Texts(ItemSql item) => item.Statements.Select(s => s.Text).ToArray();

    [Theory]
    [InlineData(SchemaChildKind.PrimaryKey, "pk_new", null, "add pk pk_new", "drop pk pk_old")]
    [InlineData(SchemaChildKind.Index, "ix", null, "add index ix", "drop index ix")]
    [InlineData(SchemaChildKind.ForeignKey, "fk", null, "add fk fk to public.other", "drop fk fk")]
    [InlineData(SchemaChildKind.Constraint, "ck", ConstraintKind.Check, "add constraint ck", "drop constraint ck")]
    public void Modified_child_is_dropped_before_it_is_created(
        SchemaChildKind child, string name, ConstraintKind? constraint, string add, string drop)
    {
        Assert.Equal([add], Texts(Generate(Child(child, name, DifferenceKind.Added, constraint)).Single()));
        Assert.Equal([drop], Texts(Generate(Child(child, name, DifferenceKind.Removed, constraint)).Single()));
        Assert.Equal([drop, add], Texts(Generate(Child(child, name, DifferenceKind.Modified, constraint)).Single()));
    }

    [Fact]
    public void Collected_default_is_merged_into_the_added_column_in_either_order()
    {
        foreach (var items in new[] { new[] { AddedStatus, AddedDefault }, [AddedDefault, AddedStatus] })
        {
            var result = Generate(items);

            Assert.Equal(["add column public.t.status default 0"], Texts(result.Single(r => r.Difference == AddedStatus)));
            var merged = result.Single(r => r.Difference == AddedDefault);
            Assert.Empty(merged.Statements);
            Assert.Equal("已併入新增欄位 status 的語句", merged.Note);
        }
    }

    [Fact]
    public void Default_and_column_collected_alone_are_not_merged()
    {
        Assert.Equal(["add column public.t.status default none"], Texts(Generate(AddedStatus).Single()));
        Assert.Equal(["add constraint df"], Texts(Generate(AddedDefault).Single()));
    }

    [Fact]
    public void Items_keep_their_order_and_warnings_stay_with_their_item()
    {
        var view = new SchemaDifference(SchemaObjectKind.View, "public.v", SchemaChildKind.Definition, null, DifferenceKind.Added);

        var result = Generate(view, AddedStatus, Child(SchemaChildKind.Index, "ix", DifferenceKind.Added));

        Assert.Equal(["program public.v", "add column public.t.status default none", "add index ix"], result.SelectMany(Texts));
        Assert.Equal([[], ["warn status"], []], result.Select(r => r.Warnings.ToArray()));
    }

    [Fact]
    public void Cross_database_uses_the_names_of_the_target()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer,
            [new Table("dbo.T", [Col("ID")], ForeignKeys: [new ForeignKey("FK", ["ID"], "dbo.Other", ["ID"])])]);
        var t = new DatabaseSchema(DatabaseKind.PostgreSql, [new Table("public.t", [Col("id")]), new Table("public.other", [Col("id")])]);

        var result = new FakeRun(
            [
                new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.Column, "ID", DifferenceKind.Modified),
                new(SchemaObjectKind.Table, "dbo.T", SchemaChildKind.ForeignKey, "FK", DifferenceKind.Added),
            ], b, t).Generate();

        Assert.Equal(["modify column public.t.id to ID", "add fk FK to public.other"], result.SelectMany(Texts));
    }

    [Fact]
    public void Restricted_item_is_refused() =>
        Assert.Throws<InvalidOperationException>(() =>
            Generate(AddedStatus with { Restriction = DifferenceRestriction.NotConvertible }));
}
