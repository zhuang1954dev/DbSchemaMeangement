using System.Text.RegularExpressions;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Oracle;

namespace DbSchemaManager.Infrastructure.Tests;

public class OracleSqlGeneratorTests
{
    private static Column Col(string name, string dbType, int? length = null, bool nullable = false, int? precision = null, int? scale = null) =>
        new(name, ColumnTypeMapper.Map(DatabaseKind.Oracle, dbType, length, precision, scale), nullable);

    private static readonly Table BaseCustomer = new(
        "CUSTOMER",
        [Col("ID", "NUMBER", precision: 10, scale: 0), Col("NAME", "VARCHAR2", 200), Col("EMAIL", "VARCHAR2", 200, nullable: true), Col("STATUS", "NUMBER", precision: 3, scale: 0)],
        new PrimaryKey("PK_CUSTOMER", ["ID"]),
        [new TableIndex("IX_CUSTOMER_NAME", ["NAME"], true)],
        [new ForeignKey("FK_CUSTOMER_REGION", ["STATUS"], "REGION", ["ID"])],
        [
            new TableConstraint("STATUS", ConstraintKind.Default, ["STATUS"], "0"),
            new TableConstraint("CK_CUSTOMER_STATUS", ConstraintKind.Check, [], "STATUS >= 0"),
            new TableConstraint("UQ_CUSTOMER_EMAIL", ConstraintKind.Unique, ["EMAIL"]),
        ]);

    private static readonly Table TargetCustomer = new(
        "CUSTOMER",
        [Col("ID", "NUMBER", precision: 10, scale: 0), Col("NAME", "VARCHAR2", 100, nullable: true), Col("STATUS", "NUMBER", precision: 3, scale: 0), Col("OLD", "NUMBER", nullable: true)],
        new PrimaryKey("PK_CUSTOMER_OLD", ["ID", "NAME"]),
        [new TableIndex("IX_CUSTOMER_NAME", ["NAME", "ID"], false), new TableIndex("IX_OLD", ["OLD"], false)],
        [new ForeignKey("FK_CUSTOMER_REGION", ["STATUS"], "REGION", ["CODE"])],
        [new TableConstraint("STATUS", ConstraintKind.Default, ["STATUS"], "1"), new TableConstraint("CK_CUSTOMER_STATUS", ConstraintKind.Check, [], "STATUS > 0")]);

    private static readonly DatabaseSchema Base = new(DatabaseKind.Oracle,
        Tables: [BaseCustomer],
        Views: [new View("V_CUSTOMER", "CREATE OR REPLACE VIEW V_CUSTOMER AS\nSELECT ID FROM CUSTOMER")],
        Procedures: [new StoredProcedure("SP_GET", "CREATE OR REPLACE PROCEDURE SP_GET AS BEGIN NULL; END;")],
        Types: [new UserType("T_POINT", "CREATE OR REPLACE TYPE T_POINT AS OBJECT (X NUMBER, MEMBER FUNCTION LEN RETURN NUMBER);\n/\nCREATE OR REPLACE TYPE BODY T_POINT AS MEMBER FUNCTION LEN RETURN NUMBER IS BEGIN RETURN X; END; END;")]);

    private static readonly DatabaseSchema Target = new(DatabaseKind.Oracle,
        Tables: [TargetCustomer, new Table("LEGACY", [Col("ID", "NUMBER")])],
        Procedures: [new StoredProcedure("SP_GET", "CREATE OR REPLACE PROCEDURE SP_GET AS BEGIN RAISE_APPLICATION_ERROR(-20000, 'x'); END;")],
        Functions: [new Function("FN_OLD", "CREATE OR REPLACE FUNCTION FN_OLD RETURN NUMBER AS BEGIN RETURN 1; END;")]);

    private static IReadOnlyList<SchemaDifference> Selectable() =>
        SchemaComparer.Compare(Base, Target).Where(d => d.Restriction == DifferenceRestriction.None).ToList();

    private static IReadOnlyList<SqlStatement> One(SchemaChildKind? child, string? name, DifferenceKind kind, string table = "CUSTOMER")
    {
        var d = Selectable().Single(x => x.ObjectName == table && x.ChildKind == child && x.ChildName == name && x.Kind == kind);
        return new OracleSqlGenerator().Generate([d], Base, Target).Single().Statements;
    }

    private static (string Text, string[] Restore) S(SqlStatement s) => (s.Text, s.Restore.ToArray());

    [Fact]
    public void Added_table_creates_table_and_restore_drops_it()
    {
        var d = new SchemaDifference(SchemaObjectKind.Table, "CUSTOMER", null, null, DifferenceKind.Added);
        var sql = new OracleSqlGenerator().Generate([d], Base, new DatabaseSchema(DatabaseKind.Oracle)).Single().Statements;

        Assert.Equal(
            "CREATE TABLE \"CUSTOMER\" (\n" +
            "    \"ID\" NUMBER(10) NOT NULL,\n" +
            "    \"NAME\" VARCHAR2(200) NOT NULL,\n" +
            "    \"EMAIL\" VARCHAR2(200) NULL,\n" +
            "    \"STATUS\" NUMBER(3) DEFAULT 0 NOT NULL,\n" +
            "    CONSTRAINT \"PK_CUSTOMER\" PRIMARY KEY (\"ID\"),\n" +
            "    CONSTRAINT \"CK_CUSTOMER_STATUS\" CHECK (STATUS >= 0),\n" +
            "    CONSTRAINT \"UQ_CUSTOMER_EMAIL\" UNIQUE (\"EMAIL\")\n" +
            ")",
            sql[0].Text);
        Assert.Equal(["DROP TABLE \"CUSTOMER\" PURGE"], sql[0].Restore);
        Assert.Equal("CREATE UNIQUE INDEX \"IX_CUSTOMER_NAME\" ON \"CUSTOMER\" (\"NAME\")", sql[1].Text);
        Assert.Equal(["DROP INDEX \"IX_CUSTOMER_NAME\""], sql[1].Restore);
        Assert.Equal("ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"FK_CUSTOMER_REGION\" FOREIGN KEY (\"STATUS\") REFERENCES \"REGION\" (\"ID\")", sql[2].Text);
        Assert.Equal(["ALTER TABLE \"CUSTOMER\" DROP CONSTRAINT \"FK_CUSTOMER_REGION\""], sql[2].Restore);
    }

    private static IEnumerable<(string Text, string[] Restore)> ColumnChange(Column b, params Column[] t)
    {
        var bs = new DatabaseSchema(DatabaseKind.Oracle, [new Table("T", [b])]);
        var ts = new DatabaseSchema(DatabaseKind.Oracle, [new Table("T", t)]);
        var d = SchemaComparer.Compare(bs, ts).Single(x => x.ChildName == b.Name);
        return new OracleSqlGenerator().Generate([d], bs, ts).Single().Statements.Select(S);
    }

    [Theory]
    [InlineData("客戶's", null, "客戶''s", "")]
    [InlineData("客戶", "信箱", "客戶", "信箱")]
    [InlineData(null, "信箱", "", "信箱")]
    public void Only_description_changed_writes_the_comment_and_restores_the_old_one(string? b, string? t, string forward, string back)
    {
        Assert.Equal(
            [($"COMMENT ON COLUMN \"T\".\"A\" IS '{forward}'", new[] { $"COMMENT ON COLUMN \"T\".\"A\" IS '{back}'" })],
            ColumnChange(Col("A", "DATE") with { Description = b }, Col("A", "DATE") with { Description = t }));
    }

    [Fact]
    public void Type_and_description_changed_modifies_the_column_then_writes_the_comment()
    {
        Assert.Equal(
            ["ALTER TABLE \"T\" MODIFY (\"A\" VARCHAR2(20))", "COMMENT ON COLUMN \"T\".\"A\" IS '新'"],
            ColumnChange(Col("A", "VARCHAR2", 20) with { Description = "新" }, Col("A", "VARCHAR2", 10)).Select(s => s.Text));
    }

    [Fact]
    public void Added_column_and_added_table_write_comments_that_need_no_restore()
    {
        const string comment = "COMMENT ON COLUMN \"T\".\"A\" IS '編號'";
        var column = Col("A", "DATE") with { Description = "編號" };
        var table = new DatabaseSchema(DatabaseKind.Oracle, [new Table("T", [column, Col("B", "DATE")])]);
        var added = new SchemaDifference(SchemaObjectKind.Table, "T", null, null, DifferenceKind.Added);

        Assert.Equal((comment, Array.Empty<string>()), ColumnChange(column, Col("B", "DATE")).Last());
        Assert.Equal([(comment, Array.Empty<string>())], new OracleSqlGenerator().Generate([added], table, new DatabaseSchema(DatabaseKind.Oracle)).Single().Statements.Skip(1).Select(S));
    }

    [Fact]
    public void Added_column_restore_drops_only_that_column()
    {
        Assert.Equal(
            [("ALTER TABLE \"CUSTOMER\" ADD (\"EMAIL\" VARCHAR2(200) NULL)", new[] { "ALTER TABLE \"CUSTOMER\" DROP COLUMN \"EMAIL\"" })],
            One(SchemaChildKind.Column, "EMAIL", DifferenceKind.Added).Select(S));
    }

    [Fact]
    public void Object_names_are_written_without_schema()
    {
        var table = new Table("HR.ORDERS", [Col("ID", "NUMBER", precision: 10, scale: 0)]);
        var b = new DatabaseSchema(DatabaseKind.Oracle, Tables: [table]);
        var t = new DatabaseSchema(DatabaseKind.Oracle,
            Functions: [new Function("HR.FN_OLD", "CREATE OR REPLACE FUNCTION HR.FN_OLD RETURN NUMBER AS BEGIN RETURN 1; END;")]);
        var items = new[]
        {
            new SchemaDifference(SchemaObjectKind.Table, "HR.ORDERS", null, null, DifferenceKind.Added),
            new SchemaDifference(SchemaObjectKind.Function, "HR.FN_OLD", SchemaChildKind.Definition, null, DifferenceKind.Removed,
                TargetText: "CREATE OR REPLACE FUNCTION HR.FN_OLD RETURN NUMBER AS BEGIN RETURN 1; END;"),
        };

        var result = new OracleSqlGenerator().Generate(items, b, t);

        Assert.Equal("CREATE TABLE \"ORDERS\" (\n    \"ID\" NUMBER(10) NOT NULL\n)", result[0].Statements[0].Text);
        Assert.Equal("DROP FUNCTION \"FN_OLD\"", result[1].Statements[0].Text);
        Assert.Equal(["CREATE OR REPLACE FUNCTION HR.FN_OLD RETURN NUMBER AS BEGIN RETURN 1; END;"], result[1].Statements[0].Restore);
    }

    [Fact]
    public void Modified_column_restores_the_target_definition()
    {
        Assert.Equal(
            [("ALTER TABLE \"CUSTOMER\" MODIFY (\"NAME\" VARCHAR2(200) NOT NULL)", new[] { "ALTER TABLE \"CUSTOMER\" MODIFY (\"NAME\" VARCHAR2(100) NULL)" })],
            One(SchemaChildKind.Column, "NAME", DifferenceKind.Modified).Select(S));
    }

    [Fact]
    public void Modified_column_without_nullability_change_omits_null_clause()
    {
        var b = Base with { Tables = [BaseCustomer with { Columns = [Col("STATUS", "NUMBER", precision: 5, scale: 0)] }] };
        var t = Target with { Tables = [TargetCustomer with { Columns = [Col("STATUS", "NUMBER", precision: 3, scale: 0)] }] };
        var d = SchemaComparer.Compare(b, t).Single(x => x.ChildKind == SchemaChildKind.Column);

        Assert.Equal(
            [("ALTER TABLE \"CUSTOMER\" MODIFY (\"STATUS\" NUMBER(5))", new[] { "ALTER TABLE \"CUSTOMER\" MODIFY (\"STATUS\" NUMBER(3))" })],
            new OracleSqlGenerator().Generate([d], b, t).Single().Statements.Select(S));
    }

    [Fact]
    public void Modified_primary_key_drop_restores_target_key()
    {
        Assert.Equal(
            [
                ("ALTER TABLE \"CUSTOMER\" DROP CONSTRAINT \"PK_CUSTOMER_OLD\"", new[] { "ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"PK_CUSTOMER_OLD\" PRIMARY KEY (\"ID\", \"NAME\")" }),
                ("ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"PK_CUSTOMER\" PRIMARY KEY (\"ID\")", new[] { "ALTER TABLE \"CUSTOMER\" DROP CONSTRAINT \"PK_CUSTOMER\"" }),
            ],
            One(SchemaChildKind.PrimaryKey, "PK_CUSTOMER", DifferenceKind.Modified).Select(S));
    }

    [Fact]
    public void Index_removed_restore_recreates_it()
    {
        Assert.Equal(
            [("DROP INDEX \"IX_OLD\"", new[] { "CREATE INDEX \"IX_OLD\" ON \"CUSTOMER\" (\"OLD\")" })],
            One(SchemaChildKind.Index, "IX_OLD", DifferenceKind.Removed).Select(S));
    }

    [Fact]
    public void Foreign_key_and_check_modified()
    {
        Assert.Equal(
            [
                ("ALTER TABLE \"CUSTOMER\" DROP CONSTRAINT \"FK_CUSTOMER_REGION\"",
                 new[] { "ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"FK_CUSTOMER_REGION\" FOREIGN KEY (\"STATUS\") REFERENCES \"REGION\" (\"CODE\")" }),
                ("ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"FK_CUSTOMER_REGION\" FOREIGN KEY (\"STATUS\") REFERENCES \"REGION\" (\"ID\")",
                 new[] { "ALTER TABLE \"CUSTOMER\" DROP CONSTRAINT \"FK_CUSTOMER_REGION\"" }),
            ],
            One(SchemaChildKind.ForeignKey, "FK_CUSTOMER_REGION", DifferenceKind.Modified).Select(S));
        Assert.Equal(
            "ALTER TABLE \"CUSTOMER\" ADD CONSTRAINT \"CK_CUSTOMER_STATUS\" CHECK (STATUS >= 0)",
            One(SchemaChildKind.Constraint, "CK_CUSTOMER_STATUS", DifferenceKind.Modified)[1].Text);
    }

    [Fact]
    public void Default_is_a_column_property()
    {
        Assert.Equal(
            [("ALTER TABLE \"CUSTOMER\" MODIFY (\"STATUS\" DEFAULT 0)", new[] { "ALTER TABLE \"CUSTOMER\" MODIFY (\"STATUS\" DEFAULT 1)" })],
            One(SchemaChildKind.Constraint, "STATUS", DifferenceKind.Modified).Select(S));
    }

    [Fact]
    public void Program_objects_restore_the_target_definition()
    {
        Assert.Equal(
            [("CREATE OR REPLACE VIEW V_CUSTOMER AS\nSELECT ID FROM CUSTOMER", new[] { "DROP VIEW \"V_CUSTOMER\"" })],
            One(SchemaChildKind.Definition, null, DifferenceKind.Added, "V_CUSTOMER").Select(S));
        Assert.Equal(
            [("CREATE OR REPLACE PROCEDURE SP_GET AS BEGIN NULL; END;", new[] { Target.Procedures[0].Definition })],
            One(SchemaChildKind.Definition, null, DifferenceKind.Modified, "SP_GET").Select(S));
        Assert.Equal(
            [("DROP FUNCTION \"FN_OLD\"", new[] { Target.Functions[0].Definition })],
            One(SchemaChildKind.Definition, null, DifferenceKind.Removed, "FN_OLD").Select(S));
    }

    [Fact]
    public void Type_with_body_is_split_into_two_statements()
    {
        var sql = One(SchemaChildKind.Definition, null, DifferenceKind.Added, "T_POINT");

        Assert.Equal(2, sql.Count);
        Assert.StartsWith("CREATE OR REPLACE TYPE T_POINT AS OBJECT", sql[0].Text);
        Assert.StartsWith("CREATE OR REPLACE TYPE BODY T_POINT", sql[1].Text);
        Assert.Equal(["DROP TYPE \"T_POINT\""], sql[0].Restore);
        Assert.Empty(sql[1].Restore);
    }

    [Fact]
    public void Update_sql_never_drops_tables_or_columns_and_restore_drops_only_what_this_run_created()
    {
        var items = Selectable().Append(new SchemaDifference(SchemaObjectKind.Table, "CUSTOMER", null, null, DifferenceKind.Added)).ToList();
        var statements = items.SelectMany(i => new OracleSqlGenerator()
            .Generate([i], Base, i.ChildKind is null ? new DatabaseSchema(DatabaseKind.Oracle) : Target).Single().Statements).ToList();

        Assert.DoesNotContain(statements, s => Regex.IsMatch(s.Text, @"DROP\s+TABLE|TRUNCATE|DROP\s+COLUMN", RegexOptions.IgnoreCase));
        foreach (var s in statements)
        {
            foreach (var r in s.Restore.Where(r => Regex.IsMatch(r, @"DROP\s+TABLE", RegexOptions.IgnoreCase)))
            {
                Assert.StartsWith("CREATE TABLE", s.Text);
            }

            foreach (var r in s.Restore.Where(r => Regex.IsMatch(r, @"DROP\s+COLUMN", RegexOptions.IgnoreCase)))
            {
                Assert.Matches(@"^ALTER TABLE \S+ ADD \(", s.Text);
            }
        }

        Assert.Contains(statements, s => s.Restore.Any(r => r.Contains("DROP TABLE")));
        Assert.Contains(statements, s => s.Restore.Any(r => r.Contains("DROP COLUMN")));
    }

    [Fact]
    public void Removed_table_or_column_is_refused()
    {
        var blocked = SchemaComparer.Compare(Base, Target).Where(d => d.Restriction == DifferenceRestriction.UnsupportedDrop).ToList();

        Assert.Contains(blocked, d => d.ChildKind is null);
        Assert.Contains(blocked, d => d.ChildKind == SchemaChildKind.Column);
        Assert.All(blocked, d => Assert.Throws<InvalidOperationException>(() => new OracleSqlGenerator().Generate([d], Base, Target)));
    }

    [Fact]
    public void Restore_script_runs_succeeded_statements_in_reverse_order()
    {
        SqlStatement[] statements = [new("A", Restore: ["undo A"]), new("B", Restore: ["undo B1", "undo B2"]), new("C", Restore: ["undo C"])];
        StatementResult[] results = [new("A", StatementStatus.Succeeded), new("B", StatementStatus.Succeeded), new("C", StatementStatus.Failed, "x")];

        Assert.Equal(["undo B1", "undo B2", "undo A"], RestoreScript.For(statements, results));
        Assert.Equal(["undo C", "undo B1", "undo B2", "undo A"], RestoreScript.Preview(statements));
    }

    [Fact]
    public void Cross_database_converts_types_without_quoting_names()
    {
        var ss = new DatabaseSchema(DatabaseKind.SqlServer, Tables:
        [
            new Table("dbo.Orders",
            [
                new Column("Id", ColumnTypeMapper.Map(DatabaseKind.SqlServer, "int"), false),
                new Column("Note", ColumnTypeMapper.Map(DatabaseKind.SqlServer, "nvarchar", 50), true),
                new Column("CreatedAt", ColumnTypeMapper.Map(DatabaseKind.SqlServer, "datetime2"), false),
            ], new PrimaryKey("PK_Orders", ["Id"])),
        ]);
        var d = new SchemaDifference(SchemaObjectKind.Table, "dbo.Orders", null, null, DifferenceKind.Added);

        var item = new OracleSqlGenerator().Generate([d], ss, new DatabaseSchema(DatabaseKind.Oracle)).Single();

        Assert.Equal(
            "CREATE TABLE Orders (\n    Id NUMBER(10) NOT NULL,\n    Note NVARCHAR2(50) NULL,\n    CreatedAt TIMESTAMP NOT NULL,\n    CONSTRAINT PK_Orders PRIMARY KEY (Id)\n)",
            item.Statements[0].Text);
        Assert.Equal(["dbo.Orders.CreatedAt：datetime2 換算成 Oracle 的型別，時間精度可能改變"], item.Warnings);
    }

    [Fact]
    public void Script_ends_ddl_with_semicolon_and_plsql_with_slash()
    {
        var script = new OracleSqlGenerator().Script(
        [
            new SqlStatement("ALTER TABLE \"CUSTOMER\" ADD (\"EMAIL\" VARCHAR2(200))"),
            new SqlStatement("CREATE OR REPLACE PROCEDURE \"P\" AS BEGIN NULL; END;"),
            new SqlStatement("CREATE OR REPLACE VIEW \"V\" AS SELECT 1 FROM DUAL"),
        ]);

        Assert.Equal(
            "ALTER TABLE \"CUSTOMER\" ADD (\"EMAIL\" VARCHAR2(200));\n" +
            "CREATE OR REPLACE PROCEDURE \"P\" AS BEGIN NULL; END;\n/\n" +
            "CREATE OR REPLACE VIEW \"V\" AS SELECT 1 FROM DUAL;\n",
            script);
    }
}
