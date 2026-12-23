using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Infrastructure.Tests;

public class SqlServerSqlGeneratorTests
{
    private static Column Col(string name, string dbType, int? length = null, bool nullable = false, int? precision = null, int? scale = null) =>
        new(name, ColumnTypeMapper.Map(DatabaseKind.SqlServer, dbType, length, precision, scale), nullable);

    private static readonly Table BaseCustomer = new(
        "dbo.Customer",
        [Col("Id", "int"), Col("Name", "nvarchar", 200), Col("Email", "nvarchar", 200, nullable: true), Col("Status", "tinyint")],
        new PrimaryKey("PK_Customer", ["Id"]),
        [new TableIndex("IX_Customer_Name", ["Name"], true)],
        [new ForeignKey("FK_Customer_Region", ["Status"], "dbo.Region", ["Id"])],
        [
            new TableConstraint("DF_Customer_Status", ConstraintKind.Default, ["Status"], "((0))"),
            new TableConstraint("CK_Customer_Status", ConstraintKind.Check, [], "([Status]>=(0))"),
            new TableConstraint("UQ_Customer_Email", ConstraintKind.Unique, ["Email"]),
        ]);

    private static readonly Table TargetCustomer = new(
        "dbo.Customer",
        [Col("Id", "int"), Col("Name", "nvarchar", 100), Col("Status", "tinyint"), Col("Old", "int", nullable: true)],
        new PrimaryKey("PK_Customer_Old", ["Id", "Name"]),
        [new TableIndex("IX_Customer_Name", ["Name", "Id"], false), new TableIndex("IX_Old", ["Old"], false)],
        [new ForeignKey("FK_Customer_Region", ["Status"], "dbo.Region", ["Code"])],
        [new TableConstraint("CK_Customer_Status", ConstraintKind.Check, [], "([Status]>(0))")]);

    private static readonly DatabaseSchema Base = new(DatabaseKind.SqlServer,
        Tables: [BaseCustomer, new Table("dbo.Region", [Col("Id", "tinyint"), Col("Title", "nvarchar", -1, nullable: true)], new PrimaryKey("PK_Region", ["Id"]))],
        Views: [new View("dbo.vCustomer", "CREATE VIEW dbo.vCustomer AS SELECT Id FROM dbo.Customer")],
        Procedures: [new StoredProcedure("dbo.spGet", "-- 取得客戶\nCREATE PROCEDURE dbo.spGet AS SELECT 1")],
        Types: [new UserType("dbo.Phone", "CREATE TYPE [dbo].[Phone] FROM varchar(30) NULL")]);

    private static readonly DatabaseSchema Target = new(DatabaseKind.SqlServer,
        Tables: [TargetCustomer, new Table("dbo.Legacy", [Col("Id", "int")])],
        Procedures: [new StoredProcedure("dbo.spGet", "CREATE PROCEDURE dbo.spGet AS SELECT 0")],
        Functions: [new Function("dbo.fnOld", "CREATE FUNCTION dbo.fnOld() RETURNS int AS BEGIN RETURN 1 END")],
        Types: [new UserType("dbo.Phone", "CREATE TYPE [dbo].[Phone] FROM varchar(20) NULL")]);

    private static IReadOnlyList<SchemaDifference> Selectable() =>
        SchemaComparer.Compare(Base, Target).Where(d => d.Restriction == DifferenceRestriction.None).ToList();

    private static ItemSql One(SchemaChildKind? child, string? name, DifferenceKind kind, string table = "dbo.Customer", IReadOnlyList<SchemaDifference>? items = null)
    {
        var all = items ?? Selectable();
        var d = all.Single(x => x.ObjectName == table && x.ChildKind == child && x.ChildName == name && x.Kind == kind);
        return new SqlServerSqlGenerator().Generate(items ?? [d], Base, Target).Single(i => i.Difference == d);
    }

    private static IReadOnlyList<string> Texts(ItemSql item) => item.Statements.Select(s => s.Text).ToList();

    [Fact]
    public void Added_table_creates_columns_keys_constraints_then_indexes()
    {
        var d = new SchemaDifference(SchemaObjectKind.Table, "dbo.Customer", null, null, DifferenceKind.Added);
        var sql = Texts(new SqlServerSqlGenerator().Generate([d], Base, new DatabaseSchema(DatabaseKind.SqlServer)).Single());

        Assert.Equal(
            [
                "CREATE TABLE [Customer] (\n" +
                "    [Id] int NOT NULL,\n" +
                "    [Name] nvarchar(200) NOT NULL,\n" +
                "    [Email] nvarchar(200) NULL,\n" +
                "    [Status] tinyint NOT NULL CONSTRAINT [DF_Customer_Status] DEFAULT ((0)),\n" +
                "    CONSTRAINT [PK_Customer] PRIMARY KEY ([Id]),\n" +
                "    CONSTRAINT [CK_Customer_Status] CHECK (([Status]>=(0))),\n" +
                "    CONSTRAINT [UQ_Customer_Email] UNIQUE ([Email])\n" +
                ");",
                "CREATE UNIQUE INDEX [IX_Customer_Name] ON [Customer] ([Name]);",
                "ALTER TABLE [Customer] ADD CONSTRAINT [FK_Customer_Region] FOREIGN KEY ([Status]) REFERENCES [Region] ([Id]);",
            ],
            sql);
    }

    private const string DescriptionHead = "DECLARE @schema sysname = SCHEMA_NAME(); EXEC sys.sp_";

    private static string DescriptionTail(string column) =>
        "@level0type = N'SCHEMA', @level0name = @schema, @level1type = N'TABLE', @level1name = N'T', @level2type = N'COLUMN', @level2name = N'" + column + "';";

    private static IReadOnlyList<SqlStatement> ColumnChange(Column b, params Column[] t)
    {
        var bs = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [b])]);
        var ts = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", t)]);
        var d = SchemaComparer.Compare(bs, ts).Single(x => x.ChildName == b.Name);
        return new SqlServerSqlGenerator().Generate([d], bs, ts).Single().Statements;
    }

    [Theory]
    [InlineData("客戶's", null, "addextendedproperty @name = N'MS_Description', @value = N'客戶''s', ")]
    [InlineData("客戶", "信箱", "updateextendedproperty @name = N'MS_Description', @value = N'客戶', ")]
    [InlineData(null, "信箱", "dropextendedproperty @name = N'MS_Description', ")]
    public void Only_description_changed_writes_the_extended_property_without_alter_column(string? b, string? t, string expected)
    {
        var sql = ColumnChange(Col("A", "int") with { Description = b }, Col("A", "int") with { Description = t });

        Assert.Equal([DescriptionHead + expected + DescriptionTail("A")], sql.Select(s => s.Text));
    }

    [Fact]
    public void Type_and_description_changed_alters_the_column_then_writes_the_description()
    {
        var sql = ColumnChange(Col("A", "bigint") with { Description = "新" }, Col("A", "int"));

        Assert.Equal(["ALTER TABLE [T] ALTER COLUMN [A] bigint NOT NULL;", DescriptionHead + "addextendedproperty @name = N'MS_Description', @value = N'新', " + DescriptionTail("A")], sql.Select(s => s.Text));
    }

    [Fact]
    public void Same_description_is_not_written_when_the_type_changes()
    {
        var sql = ColumnChange(Col("A", "bigint") with { Description = "編號" }, Col("A", "int") with { Description = "編號" });

        Assert.Equal(["ALTER TABLE [T] ALTER COLUMN [A] bigint NOT NULL;"], sql.Select(s => s.Text));
    }

    [Fact]
    public void Added_column_and_added_table_write_descriptions()
    {
        var description = DescriptionHead + "addextendedproperty @name = N'MS_Description', @value = N'編號', " + DescriptionTail("A");
        var column = Col("A", "int") with { Description = "編號" };
        var table = new DatabaseSchema(DatabaseKind.SqlServer, [new Table("dbo.T", [column, Col("B", "int")])]);
        var added = new SchemaDifference(SchemaObjectKind.Table, "dbo.T", null, null, DifferenceKind.Added);

        Assert.Equal(["ALTER TABLE [T] ADD [A] int NOT NULL;", description], ColumnChange(column, Col("B", "int")).Select(s => s.Text));
        Assert.Equal([description], Texts(new SqlServerSqlGenerator().Generate([added], table, new DatabaseSchema(DatabaseKind.SqlServer)).Single()).Skip(1));
    }

    [Fact]
    public void Description_containing_keywords_still_runs_in_a_transaction()
    {
        var sql = ColumnChange(Col("A", "int") with { Description = "BACKUP 時間；CREATE DATABASE" }, Col("A", "int"));

        Assert.True(Assert.Single(sql).CanRunInTransaction);
    }

    [Fact]
    public void Max_length_string_is_written_as_max()
    {
        var d = new SchemaDifference(SchemaObjectKind.Table, "dbo.Region", null, null, DifferenceKind.Added);
        var sql = Texts(new SqlServerSqlGenerator().Generate([d], Base, Target).Single());

        Assert.Contains("[Title] nvarchar(max) NULL", sql[0]);
    }

    [Fact]
    public void Added_column()
    {
        Assert.Equal(["ALTER TABLE [Customer] ADD [Email] nvarchar(200) NULL;"], Texts(One(SchemaChildKind.Column, "Email", DifferenceKind.Added)));
    }

    [Fact]
    public void Added_column_with_collected_default_writes_default_inline()
    {
        var b = Base with { Tables = [BaseCustomer with { Constraints = [new TableConstraint("DF_Customer_Email", ConstraintKind.Default, ["Email"], "('')")] }] };
        var t = Target with { Tables = [TargetCustomer with { Constraints = [] }] };
        var items = SchemaComparer.Compare(b, t)
            .Where(d => d.ChildName is "Email" or "DF_Customer_Email").ToList();

        var result = new SqlServerSqlGenerator().Generate(items, b, t);

        Assert.Equal(["ALTER TABLE [Customer] ADD [Email] nvarchar(200) NULL CONSTRAINT [DF_Customer_Email] DEFAULT ('');"],
            Texts(result.Single(r => r.Difference.ChildKind == SchemaChildKind.Column)));
        var merged = result.Single(r => r.Difference.ChildKind == SchemaChildKind.Constraint);
        Assert.Empty(merged.Statements);
        Assert.Equal("已併入新增欄位 Email 的語句", merged.Note);
    }

    [Fact]
    public void Unique_constraint_on_a_column_added_in_the_same_batch_is_not_merged()
    {
        var items = Selectable().Where(d => d.ChildName is "Email" or "UQ_Customer_Email").ToList();

        var unique = new SqlServerSqlGenerator().Generate(items, Base, Target).Single(r => r.Difference.ChildName == "UQ_Customer_Email");

        Assert.Equal(["ALTER TABLE [Customer] ADD CONSTRAINT [UQ_Customer_Email] UNIQUE ([Email]);"], Texts(unique));
    }

    [Fact]
    public void Modified_column_alters_type_and_nullability()
    {
        Assert.Equal(["ALTER TABLE [Customer] ALTER COLUMN [Name] nvarchar(200) NOT NULL;"], Texts(One(SchemaChildKind.Column, "Name", DifferenceKind.Modified)));
    }

    [Fact]
    public void Modified_primary_key_drops_target_then_adds_base()
    {
        Assert.Equal(
            ["ALTER TABLE [Customer] DROP CONSTRAINT [PK_Customer_Old];", "ALTER TABLE [Customer] ADD CONSTRAINT [PK_Customer] PRIMARY KEY ([Id]);"],
            Texts(One(SchemaChildKind.PrimaryKey, "PK_Customer", DifferenceKind.Modified)));
    }

    [Fact]
    public void Primary_key_added_and_removed()
    {
        var b = Base with { Tables = [BaseCustomer] };
        var noPk = Target with { Tables = [TargetCustomer with { PrimaryKey = null }] };
        var added = SchemaComparer.Compare(b, noPk).Single(d => d.ChildKind == SchemaChildKind.PrimaryKey);
        var removed = SchemaComparer.Compare(b with { Tables = [BaseCustomer with { PrimaryKey = null }] }, Target)
            .Single(d => d.ChildKind == SchemaChildKind.PrimaryKey);
        var g = new SqlServerSqlGenerator();

        Assert.Equal(["ALTER TABLE [Customer] ADD CONSTRAINT [PK_Customer] PRIMARY KEY ([Id]);"], Texts(g.Generate([added], b, noPk).Single()));
        Assert.Equal(["ALTER TABLE [Customer] DROP CONSTRAINT [PK_Customer_Old];"], Texts(g.Generate([removed], Base, Target).Single()));
    }

    [Fact]
    public void Index_modified_and_removed()
    {
        Assert.Equal(
            ["DROP INDEX [IX_Customer_Name] ON [Customer];", "CREATE UNIQUE INDEX [IX_Customer_Name] ON [Customer] ([Name]);"],
            Texts(One(SchemaChildKind.Index, "IX_Customer_Name", DifferenceKind.Modified)));
        Assert.Equal(["DROP INDEX [IX_Old] ON [Customer];"], Texts(One(SchemaChildKind.Index, "IX_Old", DifferenceKind.Removed)));
    }

    [Fact]
    public void Foreign_key_modified()
    {
        Assert.Equal(
            [
                "ALTER TABLE [Customer] DROP CONSTRAINT [FK_Customer_Region];",
                "ALTER TABLE [Customer] ADD CONSTRAINT [FK_Customer_Region] FOREIGN KEY ([Status]) REFERENCES [Region] ([Id]);",
            ],
            Texts(One(SchemaChildKind.ForeignKey, "FK_Customer_Region", DifferenceKind.Modified)));
    }

    [Fact]
    public void Constraints_added_and_modified()
    {
        Assert.Equal(["ALTER TABLE [Customer] ADD CONSTRAINT [DF_Customer_Status] DEFAULT ((0)) FOR [Status];"],
            Texts(One(SchemaChildKind.Constraint, "DF_Customer_Status", DifferenceKind.Added)));
        Assert.Equal(["ALTER TABLE [Customer] ADD CONSTRAINT [UQ_Customer_Email] UNIQUE ([Email]);"],
            Texts(One(SchemaChildKind.Constraint, "UQ_Customer_Email", DifferenceKind.Added)));
        Assert.Equal(
            ["ALTER TABLE [Customer] DROP CONSTRAINT [CK_Customer_Status];", "ALTER TABLE [Customer] ADD CONSTRAINT [CK_Customer_Status] CHECK (([Status]>=(0)));"],
            Texts(One(SchemaChildKind.Constraint, "CK_Customer_Status", DifferenceKind.Modified)));
    }

    [Fact]
    public void Program_objects_added_modified_removed()
    {
        Assert.Equal(["CREATE VIEW dbo.vCustomer AS SELECT Id FROM dbo.Customer"],
            Texts(One(SchemaChildKind.Definition, null, DifferenceKind.Added, "dbo.vCustomer")));
        Assert.Equal(["-- 取得客戶\nCREATE OR ALTER PROCEDURE dbo.spGet AS SELECT 1"],
            Texts(One(SchemaChildKind.Definition, null, DifferenceKind.Modified, "dbo.spGet")));
        Assert.Equal(["DROP FUNCTION [fnOld];"],
            Texts(One(SchemaChildKind.Definition, null, DifferenceKind.Removed, "dbo.fnOld")));
        Assert.Equal(["DROP TYPE [Phone];", "CREATE TYPE [dbo].[Phone] FROM varchar(30) NULL"],
            Texts(One(SchemaChildKind.Definition, null, DifferenceKind.Modified, "dbo.Phone")));
    }

    [Fact]
    public void Statements_follow_item_order()
    {
        var items = Selectable().Reverse().ToList();

        var result = new SqlServerSqlGenerator().Generate(items, Base, Target);

        Assert.Equal(items, result.Select(r => r.Difference));
    }

    [Fact]
    public void Never_generates_drop_table_truncate_or_drop_column()
    {
        var all = new SqlServerSqlGenerator().Generate(Selectable(), Base, Target)
            .Concat(new SqlServerSqlGenerator().Generate(
                [new SchemaDifference(SchemaObjectKind.Table, "dbo.Customer", null, null, DifferenceKind.Added)], Base, new DatabaseSchema(DatabaseKind.SqlServer)))
            .SelectMany(i => i.Statements).Select(s => s.Text).ToList();

        Assert.NotEmpty(all);
        Assert.DoesNotContain(all, s => s.Contains("DROP TABLE", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(all, s => s.Contains("TRUNCATE", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(all, s => System.Text.RegularExpressions.Regex.IsMatch(s, @"DROP\s+COLUMN", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    }

    [Fact]
    public void Removed_table_or_column_is_refused()
    {
        var blocked = SchemaComparer.Compare(Base, Target).Where(d => d.Restriction == DifferenceRestriction.UnsupportedDrop).ToList();

        Assert.Contains(blocked, d => d.ChildKind is null);
        Assert.Contains(blocked, d => d.ChildKind == SchemaChildKind.Column);
        Assert.All(blocked, d => Assert.Throws<InvalidOperationException>(() => new SqlServerSqlGenerator().Generate([d], Base, Target)));
    }

    [Theory]
    [InlineData("CREATE FULLTEXT INDEX ON dbo.Product (Name) KEY INDEX PK_Product;", false)]
    [InlineData("ALTER DATABASE CURRENT SET RECOVERY SIMPLE;", false)]
    [InlineData("CREATE INDEX IX_A ON dbo.A (B);", true)]
    [InlineData("-- CREATE FULLTEXT INDEX\nCREATE VIEW dbo.v AS SELECT 1", true)]
    public void Detects_statements_that_cannot_run_in_a_transaction(string sql, bool expected)
    {
        Assert.Equal(expected, SqlServerSqlGenerator.CanRunInTransaction(sql));
    }

    [Fact]
    public void Generated_statement_is_flagged_when_it_cannot_run_in_a_transaction()
    {
        var b = Base with { Procedures = [new StoredProcedure("dbo.spFt", "CREATE FULLTEXT INDEX ON dbo.Customer (Name) KEY INDEX PK_Customer")] };
        var d = new SchemaDifference(SchemaObjectKind.Procedure, "dbo.spFt", SchemaChildKind.Definition, null, DifferenceKind.Added, b.Procedures[0].Definition);

        Assert.False(new SqlServerSqlGenerator().Generate([d], b, Target).Single().Statements.Single().CanRunInTransaction);
    }

    [Fact]
    public void Cross_database_converts_by_generic_type_and_warns_about_time_precision()
    {
        var pg = new DatabaseSchema(DatabaseKind.PostgreSql, Tables:
        [
            new Table("public.orders",
            [
                new Column("id", ColumnTypeMapper.Map(DatabaseKind.PostgreSql, "integer"), false),
                new Column("note", ColumnTypeMapper.Map(DatabaseKind.PostgreSql, "varchar", 50), true),
                new Column("created_at", ColumnTypeMapper.Map(DatabaseKind.PostgreSql, "timestamp"), false),
                new Column("total", ColumnTypeMapper.Map(DatabaseKind.PostgreSql, "numeric", precision: 18, scale: 2), false),
            ]),
        ],
        Views: [new View("public.v_orders", "CREATE OR REPLACE VIEW public.v_orders AS SELECT id FROM orders")]);
        var table = new SchemaDifference(SchemaObjectKind.Table, "public.orders", null, null, DifferenceKind.Added);
        var view = new SchemaDifference(SchemaObjectKind.View, "public.v_orders", SchemaChildKind.Definition, null, DifferenceKind.Added, pg.Views[0].Definition);

        var result = new SqlServerSqlGenerator().Generate([table, view], pg, new DatabaseSchema(DatabaseKind.SqlServer));

        Assert.Equal(
            "CREATE TABLE [orders] (\n    [id] int NOT NULL,\n    [note] nvarchar(50) NULL,\n    [created_at] datetime2 NOT NULL,\n    [total] decimal(18, 2) NOT NULL\n);",
            result[0].Statements.Single().Text);
        Assert.Equal(["public.orders.created_at：timestamp 換算成 SQL Server 的型別，時間精度可能改變"], result[0].Warnings);
        Assert.Equal("CREATE OR REPLACE VIEW public.v_orders AS SELECT id FROM orders", result[1].Statements.Single().Text);
    }

    [Fact]
    public void Cross_database_modified_column_uses_the_target_table_name()
    {
        var pg = new DatabaseSchema(DatabaseKind.PostgreSql, Tables:
            [new Table("public.customer", [new Column("name", ColumnTypeMapper.Map(DatabaseKind.PostgreSql, "varchar", 200), false)])]);
        var ss = new DatabaseSchema(DatabaseKind.SqlServer, Tables: [new Table("dbo.Customer", [Col("Name", "nvarchar", 100)])]);
        var d = SchemaComparer.Compare(pg, ss).Single(x => x.ChildKind == SchemaChildKind.Column);

        var sql = new SqlServerSqlGenerator().Generate([d], pg, ss).Single().Statements.Single().Text;

        Assert.Equal("ALTER TABLE [Customer] ALTER COLUMN [Name] nvarchar(200) NOT NULL;", sql);
    }

    [Fact]
    public void Script_separates_statements_with_go()
    {
        var script = new SqlServerSqlGenerator().Script(
            [new SqlStatement("ALTER TABLE [dbo].[A] ADD [B] int NULL;"), new SqlStatement("CREATE VIEW [dbo].[V] AS SELECT 1\n")]);

        Assert.Equal("ALTER TABLE [dbo].[A] ADD [B] int NULL;\nGO\nCREATE VIEW [dbo].[V] AS SELECT 1\nGO\n", script);
    }
}
