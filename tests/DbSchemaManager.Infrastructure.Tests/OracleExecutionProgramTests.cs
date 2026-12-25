using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Files.Schemas;
using DbSchemaManager.Infrastructure.Oracle;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>Oracle 的 package 與 sequence；需要測試用 Oracle（見 <see cref="OracleFactAttribute"/>）。</summary>
public class OracleExecutionProgramTests
{
    private const string Spec = "CREATE OR REPLACE PACKAGE PKG_ORDER AS\n  FUNCTION ONE RETURN NUMBER;\nEND;";
    private const string Body = "CREATE OR REPLACE PACKAGE BODY PKG_ORDER AS\n  FUNCTION ONE RETURN NUMBER IS\n  BEGIN\n    RETURN 1;\n  END;\nEND;";

    [OracleFact]
    public async Task Reads_package_with_body_and_writes_it_to_yaml_unchanged()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(Spec, Body, "CREATE OR REPLACE PACKAGE PKG_CONST AS\n  C_ONE CONSTANT NUMBER := 1;\nEND;");

        var schema = await t.ReadAsync();

        Assert.Equal(
            [
                new Package("PKG_CONST", "CREATE OR REPLACE PACKAGE PKG_CONST AS\n  C_ONE CONSTANT NUMBER := 1;\nEND;"),
                new Package("PKG_ORDER", Spec + "\n/\n" + Body),
            ],
            schema.Packages);
        Assert.Equal(schema.Packages, RoundTrip(schema).Packages);
    }

    [OracleFact]
    public async Task Sequence_definition_does_not_change_after_taking_numbers()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(
            "CREATE SEQUENCE SEQ_ORDER START WITH 500",
            "CREATE SEQUENCE SEQ_DOWN INCREMENT BY -2 MINVALUE 1 MAXVALUE 100 CYCLE NOCACHE ORDER",
            "CREATE SEQUENCE \"seqMixed\"");
        var before = await t.ReadAsync();

        await t.ExecuteAsync("DECLARE N NUMBER; BEGIN FOR I IN 1..30 LOOP N := SEQ_ORDER.NEXTVAL; N := SEQ_DOWN.NEXTVAL; END LOOP; END;");
        var after = await t.ReadAsync();

        Assert.Equal(
            [
                new Sequence("SEQ_DOWN", "CREATE SEQUENCE \"SEQ_DOWN\" MINVALUE 1 MAXVALUE 100 INCREMENT BY -2 NOCACHE CYCLE ORDER"),
                new Sequence("SEQ_ORDER", "CREATE SEQUENCE \"SEQ_ORDER\" MINVALUE 1 MAXVALUE 9999999999999999999999999999 INCREMENT BY 1 CACHE 20 NOCYCLE NOORDER"),
                new Sequence("seqMixed", "CREATE SEQUENCE \"seqMixed\" MINVALUE 1 MAXVALUE 9999999999999999999999999999 INCREMENT BY 1 CACHE 20 NOCYCLE NOORDER"),
            ],
            before.Sequences);
        Assert.Equal(before.Sequences, after.Sequences);
        Assert.Equal(before.Sequences, RoundTrip(after).Sequences);
    }

    [OracleFact]
    public async Task Sequences_created_by_identity_columns_are_not_read()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(
            "CREATE TABLE T1 (ID NUMBER GENERATED ALWAYS AS IDENTITY, N NUMBER)",
            "CREATE TABLE T2 (ID NUMBER GENERATED ALWAYS AS IDENTITY, N NUMBER)",
            "DROP TABLE T2");

        Assert.Empty((await t.ReadAsync()).Sequences);
    }

    [OracleFact]
    public async Task Select_all_creates_the_sequence_before_the_trigger_that_uses_it()
    {
        await using var bd = await OracleTestSchema.CreateAsync();
        await using var td = await OracleTestSchema.CreateAsync();
        await bd.ExecuteAsync(
            "CREATE SEQUENCE SEQ_ORDER START WITH 500 MINVALUE 10 MAXVALUE 9000",
            "CREATE SEQUENCE SEQ_DOWN INCREMENT BY -1 MINVALUE 1 MAXVALUE 100 START WITH 50",
            "CREATE TABLE ORDERS (ID NUMBER)",
            "CREATE OR REPLACE TRIGGER TRG_ORDER BEFORE INSERT ON ORDERS FOR EACH ROW\nBEGIN\n  :NEW.ID := SEQ_ORDER.NEXTVAL;\nEND;",
            Spec, Body);
        var (b, t) = (await bd.ReadAsync(), await td.ReadAsync());
        var selection = new DiffSelection(SchemaComparer.Compare(b, t, t.Kind));
        selection.SetRange(selection.Items, true);

        var sql = Generate(selection.Selected.Select(i => i.Difference).ToList(), b, t);
        Assert.Equal(
            ["001_Sequence_SEQ_DOWN.sql", "002_Sequence_SEQ_ORDER.sql", "003_Table_ORDERS.sql", "004_Package_PKG_ORDER.sql", "005_Trigger_TRG_ORDER.sql"],
            sql.Files(false, "").Select(f => f.Name));
        await using var run = await new OracleSqlExecutor().ExecuteAsync(td.Connection, td.UserPassword, sql.Statements, CancellationToken.None);

        Assert.False(run.HasFailed);
        Assert.Empty(SchemaComparer.Compare(b, await td.ReadAsync(), t.Kind));
        // 遞增的從最小值開始，遞減的從最大值開始
        await td.ExecuteAsync(
            "INSERT INTO ORDERS (ID) VALUES (NULL)",
            "DECLARE A NUMBER; D NUMBER := SEQ_DOWN.NEXTVAL; BEGIN SELECT MAX(ID) INTO A FROM ORDERS; IF A <> 10 OR D <> 100 THEN RAISE_APPLICATION_ERROR(-20000, A || ',' || D); END IF; END;");
    }

    [OracleFact]
    public async Task Failed_package_change_is_restored_to_the_target_definition()
    {
        await using var td = await OracleTestSchema.CreateAsync();
        await td.ExecuteAsync(Spec, Body);
        var t = await td.ReadAsync();
        foreach (var broken in new[]
        {
            Spec.Replace("RETURN NUMBER", "RETURN MISSING_TYPE") + "\n/\n" + Body,
            Spec + "\n/\n" + Body.Replace("RETURN 1", "RETURN MISSING"),
        })
        {
            var b = t with { Packages = [new("PKG_ORDER", broken)] };
            await using var run = await new OracleSqlExecutor().ExecuteAsync(
                td.Connection, td.UserPassword, Generate(SchemaComparer.Compare(b, t, t.Kind), b, t).Statements, CancellationToken.None);

            Assert.True(run.HasFailed);
            await run.RestoreAsync(CancellationToken.None);
            Assert.All(run.RestoreResults, r => Assert.Equal(StatementStatus.Succeeded, r.Status));
            Assert.Equal(t.Packages, (await td.ReadAsync()).Packages);
        }
    }

    [OracleFact]
    public async Task Package_body_missing_in_the_base_is_dropped_and_can_be_restored()
    {
        const string constants = "CREATE OR REPLACE PACKAGE PKG_ORDER AS\n  C_ONE CONSTANT NUMBER := 1;\nEND;";
        await using var td = await OracleTestSchema.CreateAsync();
        await td.ExecuteAsync(Spec, Body);
        var t = await td.ReadAsync();
        var b = t with { Packages = [new("PKG_ORDER", constants)] };
        var statements = Generate(SchemaComparer.Compare(b, t, t.Kind), b, t).Statements;

        Assert.Equal([constants, "DROP PACKAGE BODY \"PKG_ORDER\""], statements.Select(s => s.Text));
        await using var run = await new OracleSqlExecutor().ExecuteAsync(
            td.Connection, td.UserPassword, [.. statements, new SqlStatement("DROP TABLE MISSING")], CancellationToken.None);
        Assert.Equal(b.Packages, (await td.ReadAsync()).Packages);
        await run.RestoreAsync(CancellationToken.None);
        Assert.Equal(t.Packages, (await td.ReadAsync()).Packages);
    }

    [Fact]
    public void Removed_package_is_dropped_and_restored_with_its_body()
    {
        var t = new DatabaseSchema(DatabaseKind.Oracle, Packages: [new("PKG_ORDER", Spec + "\n/\n" + Body)]);
        var b = new DatabaseSchema(DatabaseKind.Oracle);

        var statement = Assert.Single(Generate(SchemaComparer.Compare(b, t, t.Kind), b, t).Statements);

        Assert.Equal("DROP PACKAGE \"PKG_ORDER\"", statement.Text);
        Assert.Equal([Spec, Body], statement.Restore);
    }

    private static CollectionSql Generate(IReadOnlyList<SchemaDifference> items, DatabaseSchema b, DatabaseSchema t) =>
        new CollectionSqlService([new OracleSqlGenerator(), new SqlServerSqlGenerator()], [], [], null!)
            .Generate(t.Kind, items, new CompareResult(items, false, b.Kind, t.Kind, b, t));

    private static DatabaseSchema RoundTrip(DatabaseSchema schema)
    {
        var folder = Path.Combine(Path.GetTempPath(), "dbsm-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new YamlSchemaFolderStore();
            store.Write(folder, schema);
            return store.Read(folder)!;
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
