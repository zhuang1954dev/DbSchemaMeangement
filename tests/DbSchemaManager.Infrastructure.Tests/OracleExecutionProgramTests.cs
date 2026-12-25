using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Files.Schemas;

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
