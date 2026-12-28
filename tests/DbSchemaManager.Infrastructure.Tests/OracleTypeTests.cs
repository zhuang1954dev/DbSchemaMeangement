using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Oracle;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>讀取 Oracle Type 的使用情況與授權，並判斷是否需手動處理。</summary>
public class OracleTypeTests
{
    private static readonly string[] Objects =
    [
        "CREATE TYPE T_COL AS OBJECT (X NUMBER)",
        "CREATE TABLE TB_COL (ID NUMBER, C T_COL)",
        "CREATE TYPE T_ROW AS OBJECT (X NUMBER)",
        "CREATE TABLE TB_ROW OF T_ROW",
        "CREATE TYPE T_ITEM AS OBJECT (X NUMBER)",
        "CREATE TYPE T_LIST AS TABLE OF T_ITEM",
        "CREATE TABLE TB_LIST (L T_LIST) NESTED TABLE L STORE AS TB_LIST_STORE",
        "CREATE TYPE T_BASE AS OBJECT (X NUMBER) NOT FINAL",
        "CREATE TYPE T_SUB UNDER T_BASE (Y NUMBER)",
        "CREATE TYPE T_FREE AS OBJECT (X NUMBER)",
        "CREATE TYPE T_CODE AS OBJECT (X NUMBER)",
        "CREATE PROCEDURE P1 (A T_CODE) IS BEGIN NULL; END;",
        "CREATE FUNCTION F1 (A T_CODE) RETURN NUMBER IS BEGIN RETURN A.X; END;",
        "CREATE PACKAGE PK1 IS PROCEDURE P (A T_CODE); END;",
        "CREATE TABLE TB_TRG (ID NUMBER)",
        "CREATE TRIGGER TR1 BEFORE INSERT ON TB_TRG FOR EACH ROW DECLARE V T_CODE; BEGIN V := T_CODE(1); END;",
        "CREATE VIEW V1 AS SELECT T_CODE(1) O FROM DUAL",
        "CREATE TYPE T_BODY AS OBJECT (X NUMBER, MEMBER FUNCTION F RETURN NUMBER)",
        "CREATE TYPE BODY T_BODY AS MEMBER FUNCTION F RETURN NUMBER IS V T_CODE; BEGIN V := T_CODE(1); RETURN V.X; END; END;",
    ];

    [OracleFact]
    public async Task Types_used_by_tables_or_other_types_are_manual()
    {
        await using var oracle = await OracleTestSchema.CreateAsync();
        await oracle.ExecuteAsync(Objects);
        var target = await oracle.ReadAsync();
        var types = target.Types.Select(t => t with { Definition = t.Definition + " -- 不同" }).ToList();

        var reasons = SchemaComparer.Compare(target with { Types = types }, target, DatabaseKind.Oracle)
            .ToDictionary(d => d.ObjectName, d => d.ManualReason?.Split(" 使用這個 Type")[0]);

        Assert.Equal("TB_COL.C", reasons["T_COL"]);
        Assert.Equal("TB_ROW", reasons["T_ROW"]);
        Assert.Equal("TB_LIST.L、T_LIST", reasons["T_ITEM"]);
        Assert.Equal("TB_LIST.L", reasons["T_LIST"]);
        Assert.Equal("T_SUB", reasons["T_BASE"]);
        Assert.All(["T_FREE", "T_CODE", "T_BODY", "T_SUB"], name => Assert.Null(reasons[name]));
    }

    [OracleFact]
    public async Task Type_permissions_are_read()
    {
        await using var oracle = await OracleTestSchema.CreateAsync();
        await using var other = await OracleTestSchema.CreateAsync();
        await oracle.ExecuteAsync(
            "CREATE TYPE T_CODE AS OBJECT (X NUMBER) NOT FINAL",
            "CREATE TABLE TB (ID NUMBER)",
            $"GRANT EXECUTE ON T_CODE TO {other.User} WITH GRANT OPTION",
            $"GRANT UNDER ON T_CODE TO {other.User}",
            "GRANT SELECT ON TB TO PUBLIC");
        await other.ExecuteAsync($"GRANT EXECUTE ON {oracle.User}.T_CODE TO PUBLIC");

        var permissions = (await oracle.ReadAsync()).TypeDependencies!.Permissions;

        var type = new ObjectRef(SchemaObjectKind.Type, "T_CODE");
        Assert.Equal(
            [
                new ObjectPermission(type, "EXECUTE", other.User, PermissionState.GrantWithGrantOption),
                new ObjectPermission(type, "UNDER", other.User, PermissionState.Grant),
                new ObjectPermission(type, "EXECUTE", "PUBLIC", PermissionState.Grant),
            ],
            permissions);
    }

    private const string OldSpec = "CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER, MEMBER FUNCTION F RETURN NUMBER)";
    private const string OldBody = "CREATE OR REPLACE TYPE BODY T_CODE AS MEMBER FUNCTION F RETURN NUMBER IS BEGIN RETURN X; END; END;";
    private const string User = "CREATE OR REPLACE FUNCTION F1 RETURN NUMBER IS V T_CODE; BEGIN V := T_CODE(7); RETURN V.X; END;";

    private static ItemSql Rebuild(string definition, DatabaseSchema target, out DatabaseSchema b)
    {
        b = target with { Types = [new("T_CODE", definition)] };
        return Assert.Single(new OracleSqlGenerator().Generate(SchemaComparer.Compare(b, target, DatabaseKind.Oracle), b, target));
    }

    private static async Task<DatabaseSchema> CreateTargetAsync(OracleTestSchema oracle, OracleTestSchema other)
    {
        await oracle.ExecuteAsync(OldSpec, OldBody, User,
            $"GRANT EXECUTE ON T_CODE TO {other.User} WITH GRANT OPTION", "GRANT EXECUTE ON T_CODE TO PUBLIC");
        return await oracle.ReadAsync();
    }

    private static Task<IRestorableRun> RunAsync(OracleTestSchema oracle, params IEnumerable<SqlStatement> statements) =>
        new OracleSqlExecutor().ExecuteAsync(oracle.Connection, oracle.UserPassword, statements.ToList(), CancellationToken.None);

    [OracleFact]
    public async Task Modified_type_is_rebuilt_without_the_old_body_and_keeps_its_permissions()
    {
        await using var oracle = await OracleTestSchema.CreateAsync();
        await using var other = await OracleTestSchema.CreateAsync();
        var target = await CreateTargetAsync(oracle, other);
        var item = Rebuild("CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER(5))", target, out var b);

        Assert.Empty(item.Warnings);
        await using var run = await RunAsync(oracle, item.Statements);

        Assert.All(run.Results, r => Assert.Null(r.Error));
        var after = await oracle.ReadAsync();
        Assert.Empty(SchemaComparer.Compare(b, after, DatabaseKind.Oracle));
        Assert.Equal(2, after.TypeDependencies!.Permissions.Count);
        Assert.Equal(target.TypeDependencies!.Permissions, after.TypeDependencies.Permissions);
        // 使用它的 function 自動重新編譯
        await oracle.ExecuteAsync("BEGIN IF F1 <> 7 THEN RAISE_APPLICATION_ERROR(-20000, 'F1'); END IF; END;");
    }

    [OracleFact]
    public async Task Failed_rebuild_is_restored_with_the_body_and_permissions()
    {
        await using var oracle = await OracleTestSchema.CreateAsync();
        await using var other = await OracleTestSchema.CreateAsync();
        var target = await CreateTargetAsync(oracle, other);
        foreach (var definition in new[]
        {
            "CREATE OR REPLACE TYPE T_CODE AS OBJECT (X MISSING_TYPE)",
            OldSpec + "\n/\n" + OldBody.Replace("RETURN X", "RETURN MISSING"),
            "CREATE OR REPLACE TYPE T_CODE AS TABLE OF NUMBER",
        })
        {
            var item = Rebuild(definition, target, out _);
            // 最後一種是 Type 重建成功，之後的語句才失敗
            await using var run = await RunAsync(oracle, [.. item.Statements, new SqlStatement("DROP TABLE MISSING")]);

            Assert.True(run.HasFailed);
            await run.RestoreAsync(CancellationToken.None);
            Assert.All(run.RestoreResults, r => Assert.Null(r.Error));
            var after = await oracle.ReadAsync();
            Assert.Equal(target.Types, after.Types);
            Assert.Equal(target.TypeDependencies!.Permissions, after.TypeDependencies!.Permissions);
        }
    }

    [OracleFact]
    public async Task Manual_type_lists_what_to_handle_first_and_dropping_it_fails_without_changes()
    {
        await using var oracle = await OracleTestSchema.CreateAsync();
        await using var other = await OracleTestSchema.CreateAsync();
        await CreateTargetAsync(oracle, other);
        await oracle.ExecuteAsync("CREATE TABLE TB (C T_CODE)");
        var target = await oracle.ReadAsync();
        var item = Rebuild("CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER(5))", target, out _);

        Assert.True(item.IsManual);
        Assert.Contains(item.Comments, c => c == "執行前要先處理：TB.C");
        Assert.Equal(
            ["DROP TYPE \"T_CODE\"", "CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER(5))",
                $"GRANT EXECUTE ON \"T_CODE\" TO \"{other.User}\" WITH GRANT OPTION", "GRANT EXECUTE ON \"T_CODE\" TO \"PUBLIC\""],
            item.Statements.Select(s => s.Text));

        await using var run = await RunAsync(oracle, item.Statements);
        Assert.Contains("ORA-02303", run.Results[0].Error);
        Assert.Equal(target.Types, (await oracle.ReadAsync()).Types);

        // 先移除使用它的欄位，再執行產生的 SQL
        await oracle.ExecuteAsync("DROP TABLE TB PURGE");
        await using var second = await RunAsync(oracle, item.Statements);
        Assert.False(second.HasFailed);
    }

    [Fact]
    public void Yaml_target_warns_that_the_users_are_unknown()
    {
        var target = new DatabaseSchema(DatabaseKind.Oracle, Types: [new("T_CODE", OldSpec + "\n/\n" + OldBody)]);
        var item = Rebuild("CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER(5))", target, out _);

        Assert.False(item.IsManual);
        Assert.Equal([CollectionSqlService.UnknownTypeUsers], item.Warnings);
        Assert.Equal(["DROP TYPE \"T_CODE\"", "CREATE OR REPLACE TYPE T_CODE AS OBJECT (X NUMBER(5))"], item.Statements.Select(s => s.Text));
    }
}
