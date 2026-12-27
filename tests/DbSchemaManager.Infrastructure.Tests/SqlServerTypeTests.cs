using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Infrastructure.Tests;

public class SqlServerTypeTests
{
    private const string OrderList = """
        CREATE TYPE [dbo].[OrderList] AS TABLE (
            [Id] int IDENTITY(1, 1) NOT NULL,
            [Code] [dbo].[Code] NOT NULL,
            [Name] nvarchar(50) COLLATE Latin1_General_BIN NULL,
            [Price] decimal(18, 2) NOT NULL DEFAULT ((0)),
            [Qty] int NOT NULL,
            [Amount] AS ([Qty]*[Price]) PERSISTED,
            [At] datetime2(3) NULL,
            [Note] varchar(max) NULL,
            INDEX [IX_Name] NONCLUSTERED ([Name] DESC, [Qty]),
            PRIMARY KEY CLUSTERED ([Id]),
            UNIQUE NONCLUSTERED ([Code]) WITH (IGNORE_DUP_KEY = ON),
            CHECK ([Qty]>(0))
        )
        """;

    private static readonly string[] Objects =
    [
        "CREATE USER AppUser WITHOUT LOGIN",
        "CREATE TYPE dbo.Code FROM nvarchar(10) NOT NULL",
        "CREATE TYPE dbo.At FROM datetime2(3) NULL",
        OrderList,
        "CREATE PROCEDURE dbo.P1 @t dbo.OrderList READONLY AS SELECT Qty FROM @t",
        "CREATE PROCEDURE dbo.PLocal AS DECLARE @t dbo.OrderList; SELECT Qty FROM @t",
        "CREATE FUNCTION dbo.FCheck(@c dbo.Code) RETURNS int AS BEGIN RETURN LEN(@c) END",
        "CREATE FUNCTION dbo.FCode() RETURNS dbo.Code AS BEGIN RETURN N'x' END",
        "CREATE VIEW dbo.V1 AS SELECT dbo.FCode() AS C",
        "CREATE TABLE dbo.T (N nvarchar(10), D int CONSTRAINT DF_T DEFAULT dbo.FCheck(N'x'), L AS dbo.FCheck(N), CONSTRAINT CK_T CHECK (dbo.FCheck(N) > 0))",
        "CREATE TABLE dbo.TAt (A dbo.At)",
        "CREATE PROCEDURE dbo.PSecret @c dbo.Code WITH ENCRYPTION AS SELECT @c",
        "SET QUOTED_IDENTIFIER OFF",
        "CREATE PROCEDURE dbo.POld @c dbo.Code AS SELECT \"x\"",
        "GRANT EXECUTE ON dbo.P1 TO AppUser WITH GRANT OPTION; DENY EXECUTE ON dbo.FCheck TO AppUser; GRANT SELECT (C) ON dbo.V1 TO AppUser; GRANT REFERENCES ON TYPE::dbo.Code TO AppUser",
    ];

    private static ObjectRef Type(string name) => new(SchemaObjectKind.Type, name);

    [SqlServerFact]
    public async Task Table_type_definition_recreates_the_same_type()
    {
        await using var source = await SqlServerTestDatabase.CreateAsync();
        await source.ExecuteAsync(Objects);
        var types = (await source.ReadAsync()).Types;

        Assert.Equal(["dbo.At", "dbo.Code", "dbo.OrderList"], types.Select(t => t.Name));
        Assert.Equal("CREATE TYPE [dbo].[At] FROM datetime2(3) NULL", types[0].Definition);
        Assert.Equal(OrderList.ReplaceLineEndings("\n"), types[2].Definition);

        await using var copy = await SqlServerTestDatabase.CreateAsync();
        await copy.ExecuteAsync(types.Select(t => t.Definition).ToArray());
        Assert.Equal(types, (await copy.ReadAsync()).Types);
    }

    [SqlServerFact]
    public async Task Users_and_permissions_of_types_are_read()
    {
        await using var db = await SqlServerTestDatabase.CreateAsync();
        await db.ExecuteAsync(Objects);
        var d = (await db.ReadAsync()).TypeDependencies!;

        string[] Users(string type) => d.Uses.Where(u => u.Used == Type(type)).Select(u => u.User.DisplayName).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["dbo.P1"], Users("dbo.OrderList"));
        Assert.Equal(["dbo.TAt.A"], Users("dbo.At"));
        Assert.Equal(["dbo.FCheck", "dbo.FCode", "dbo.OrderList", "dbo.POld", "dbo.PSecret", "dbo.V1"], Users("dbo.Code"));

        var all = d.DropOrder([Type("dbo.Code")]).Select(o => o.DisplayName).ToList();
        Assert.Superset(new HashSet<string> { "dbo.T.CK_T", "dbo.T.DF_T", "dbo.T.L", "dbo.P1" }, all.ToHashSet());
        Assert.True(all.IndexOf("dbo.V1") < all.IndexOf("dbo.FCode"));
        Assert.Equal(["dbo.PSecret", "dbo.T.L"], d.BlockersOf(Type("dbo.Code")).Select(o => o.DisplayName).Order(StringComparer.Ordinal));

        Assert.Equal(
            [
                new(new(SchemaObjectKind.Type, "dbo.Code"), "REFERENCES", "AppUser", PermissionState.Grant),
                new(new(SchemaObjectKind.Function, "dbo.FCheck"), "EXECUTE", "AppUser", PermissionState.Deny),
                new(new(SchemaObjectKind.Procedure, "dbo.P1"), "EXECUTE", "AppUser", PermissionState.GrantWithGrantOption),
                new(new(SchemaObjectKind.View, "dbo.V1"), "SELECT", "AppUser", PermissionState.Grant, "C"),
            ],
            d.Permissions);
        Assert.Equal([new ModuleSettings(new(SchemaObjectKind.Procedure, "dbo.POld"), true, false)], d.Settings);
    }
}
