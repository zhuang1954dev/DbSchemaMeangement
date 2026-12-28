using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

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
}
