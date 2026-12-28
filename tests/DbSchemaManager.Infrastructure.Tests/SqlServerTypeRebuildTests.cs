using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>修改 Type 時刪除重建使用它的物件（ADR 0009），在 SQL Server 實際執行。</summary>
public class SqlServerTypeRebuildTests
{
    private const string Users = """
        CREATE USER AppUser WITHOUT LOGIN;
        GRANT EXECUTE ON dbo.P1 TO AppUser WITH GRANT OPTION;
        DENY EXECUTE ON dbo.FCheck TO AppUser;
        GRANT REFERENCES ON TYPE::dbo.Code TO AppUser;
        GRANT EXECUTE ON TYPE::dbo.CodeList TO AppUser;
        INSERT dbo.T (N) VALUES (N'abc');
        """;

    private static string[] Objects(int length, string listColumns = "C dbo.Code, Name nvarchar(10)", string select = "SELECT C, Name FROM @t") =>
    [
        $"CREATE TYPE dbo.Code FROM nvarchar({length}) NULL",
        $"CREATE TYPE dbo.CodeList AS TABLE ({listColumns})",
        $"CREATE PROCEDURE dbo.P1 @t dbo.CodeList READONLY AS {select}",
        "CREATE FUNCTION dbo.FCheck(@c dbo.Code) RETURNS int AS BEGIN RETURN LEN(@c) END",
        "CREATE FUNCTION dbo.FCode() RETURNS dbo.Code AS BEGIN RETURN N'x' END",
        "CREATE VIEW dbo.V1 AS SELECT dbo.FCode() AS C",
        "CREATE TABLE dbo.T (N nvarchar(10), D int CONSTRAINT DF_T DEFAULT dbo.FCheck(N'x'), CONSTRAINT CK_T CHECK (dbo.FCheck(N) > 0))",
        "SET QUOTED_IDENTIFIER OFF",
        "CREATE PROCEDURE dbo.POld @c dbo.Code AS SELECT \"x\"",
        "SET QUOTED_IDENTIFIER ON",
    ];

    private static List<SchemaDifference> Items(DatabaseSchema b, DatabaseSchema t) =>
        SchemaComparer.Compare(b, t, DatabaseKind.SqlServer)
            .Where(d => d.Restriction == DifferenceRestriction.None && d is not { ChildKind: null, Kind: DifferenceKind.Modified }).ToList();

    private static async Task<ITransactionRun> RunAsync(SqlServerTestDatabase db, IEnumerable<ItemSql> items) =>
        await new SqlServerSqlExecutor().ExecuteAsync(
            db.Connection, db.Password, items.Where(i => !i.IsManual).SelectMany(i => i.Statements).ToList(), CancellationToken.None);

    private static void AssertSucceeded(ITransactionRun run) =>
        Assert.False(run.HasFailed, string.Join("\n", run.Results.Where(r => r.Error is not null).Select(r => $"{r.Text}\n→ {r.Error}")));

    private static async Task<(DatabaseSchema Schema, SqlServerTestDatabase Db)> CreateAsync(params string[] sql)
    {
        var db = await SqlServerTestDatabase.CreateAsync();
        await db.ExecuteAsync(sql);
        return (await db.ReadAsync(), db);
    }

    [SqlServerFact]
    public async Task Objects_using_the_type_are_rebuilt_with_their_permissions_and_settings()
    {
        var (b, bdb) = await CreateAsync(Objects(20));
        await using var _ = bdb;
        var (t, tdb) = await CreateAsync([.. Objects(10), Users]);
        await using var __ = tdb;

        var item = Assert.Single(new SqlServerSqlGenerator().Generate(Items(b, t), b, t));
        Assert.StartsWith("會一併重建：", Assert.Single(item.Warnings));
        Assert.All(["dbo.P1", "dbo.POld", "dbo.FCheck", "dbo.FCode", "dbo.V1", "dbo.CodeList", "dbo.T.CK_T", "dbo.T.DF_T"],
            name => Assert.Contains(name, item.Warnings[0]));

        await using var run = await RunAsync(tdb, [item]);

        AssertSucceeded(run);
        var after = await tdb.ReadAsync();
        Assert.Empty(SchemaComparer.Compare(b, after));
        Assert.Equal(t.TypeDependencies!.Permissions, after.TypeDependencies!.Permissions);
        Assert.Equal(t.TypeDependencies.Settings, after.TypeDependencies.Settings);
        // 資料保留、check 仍然有效，而且可以使用新的長度
        await tdb.ExecuteAsync(
            "IF (SELECT COUNT(*) FROM dbo.T WHERE N = N'abc') <> 1 THROW 50000, N'資料遺失', 1",
            "DECLARE @t dbo.CodeList; INSERT @t VALUES (N'123456789012345', N'x'); EXEC dbo.P1 @t");
        await Assert.ThrowsAnyAsync<Exception>(() => tdb.ExecuteAsync("INSERT dbo.T (N) VALUES (N'')"));
    }

    [SqlServerFact]
    public async Task Collected_users_are_rebuilt_from_the_base_definition_once()
    {
        var (b, bdb) = await CreateAsync(Objects(20, "C dbo.Code, Qty int", "SELECT C, Qty FROM @t"));
        await using var _ = bdb;
        var (t, tdb) = await CreateAsync([.. Objects(10), Users]);
        await using var __ = tdb;

        var items = new SqlServerSqlGenerator().Generate(Items(b, t), b, t);

        Assert.Equal(["dbo.Code", "dbo.CodeList", "dbo.P1"], items.Select(i => i.Difference.ObjectName));
        Assert.Equal([null, "已併入 Type dbo.Code 的語句", "已併入 Type dbo.Code 的語句"], items.Select(i => i.Note));
        Assert.DoesNotContain("dbo.P1", items[0].Warnings[0]);
        await using var run = await RunAsync(tdb, items);
        AssertSucceeded(run);
        var after = await tdb.ReadAsync();
        Assert.Empty(SchemaComparer.Compare(b, after));
        Assert.Equal(t.TypeDependencies!.Permissions, after.TypeDependencies!.Permissions);
    }

    [SqlServerFact]
    public async Task Uncollected_user_that_no_longer_fits_fails_and_can_be_rolled_back()
    {
        var (b, bdb) = await CreateAsync(Objects(10, "C dbo.Code, Qty int", "SELECT C, Qty FROM @t"));
        await using var _ = bdb;
        var (t, tdb) = await CreateAsync([.. Objects(10), Users]);
        await using var __ = tdb;
        var type = Items(b, t).Where(d => d.ObjectKind == SchemaObjectKind.Type).ToList();

        await using var run = await RunAsync(tdb, new SqlServerSqlGenerator().Generate(type, b, t));

        Assert.True(run.HasFailed);
        if (!run.IsCompleted)
        {
            await run.RollbackAsync(CancellationToken.None);
        }

        var after = await tdb.ReadAsync();
        Assert.Empty(SchemaComparer.Compare(t, after));
        Assert.Equal(t.TypeDependencies!.Permissions, after.TypeDependencies!.Permissions);
    }

    [SqlServerFact]
    public async Task Types_and_their_users_can_be_removed_together()
    {
        var (t, tdb) = await CreateAsync(
            "CREATE TYPE dbo.Code FROM nvarchar(10)", "CREATE TYPE dbo.CodeList AS TABLE (C dbo.Code)",
            "CREATE PROCEDURE dbo.P1 @t dbo.CodeList READONLY AS SELECT 1");
        await using var _ = tdb;
        var b = new DatabaseSchema(DatabaseKind.SqlServer);

        await using var run = await RunAsync(tdb, new SqlServerSqlGenerator().Generate(Items(b, t), b, t));

        AssertSucceeded(run);
        Assert.Empty(SchemaComparer.Compare(b, await tdb.ReadAsync()));
    }

    [SqlServerFact]
    public async Task Type_used_by_a_table_column_is_left_to_the_user()
    {
        const string table = "CREATE TABLE dbo.TC (C dbo.Code)";
        var (b, bdb) = await CreateAsync([.. Objects(20), table]);
        await using var _ = bdb;
        var (t, tdb) = await CreateAsync([.. Objects(10), table]);
        await using var __ = tdb;

        var item = new SqlServerSqlGenerator().Generate(Items(b, t), b, t).Single(i => i.Difference.ObjectKind == SchemaObjectKind.Type);

        Assert.True(item.IsManual);
        Assert.Contains("dbo.TC.C", item.Comments[0]);
        // 依註解先修改欄位後，可以直接執行產生的 SQL
        await tdb.ExecuteAsync(["ALTER TABLE dbo.TC ALTER COLUMN C nvarchar(20)", .. item.Statements.Select(s => s.Text)]);
        await tdb.ExecuteAsync("ALTER TABLE dbo.TC ALTER COLUMN C dbo.Code");
        Assert.Empty(SchemaComparer.Compare(b, await tdb.ReadAsync()));
    }

    [Fact]
    public void Unknown_users_only_recreate_the_type_and_warn()
    {
        var b = new DatabaseSchema(DatabaseKind.SqlServer, Types: [new("dbo.Phone", "CREATE TYPE dbo.Phone FROM varchar(30)")]);
        var t = new DatabaseSchema(DatabaseKind.SqlServer, Types: [new("dbo.Phone", "CREATE TYPE dbo.Phone FROM varchar(20)")]);

        var item = Assert.Single(new SqlServerSqlGenerator().Generate(Items(b, t), b, t));

        Assert.Equal(["DROP TYPE [Phone];", "CREATE TYPE dbo.Phone FROM varchar(30)"], item.Statements.Select(s => s.Text));
        Assert.Equal(["未確認哪些物件使用這個 Type"], item.Warnings);
    }
}
