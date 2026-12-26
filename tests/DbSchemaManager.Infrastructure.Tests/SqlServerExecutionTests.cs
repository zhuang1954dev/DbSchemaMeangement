using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.SqlServer;
using Microsoft.Data.SqlClient;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>
/// 需要測試用 SQL Server：環境變數 <c>DBSM_TEST_SQLSERVER</c> 設為連到 master 的連線字串，
/// 例如 <c>Server=localhost,1433;User ID=sa;Password=...;TrustServerCertificate=True</c>。沒有設定時略過。
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrEmpty(SqlServerTestDatabase.ServerConnectionString))
        {
            Skip = "未設定 DBSM_TEST_SQLSERVER";
        }
    }
}

/// <summary>每個實例建立一個空的資料庫，Dispose 時刪除。</summary>
public sealed class SqlServerTestDatabase : IAsyncDisposable
{
    public static string? ServerConnectionString => Environment.GetEnvironmentVariable("DBSM_TEST_SQLSERVER");

    private SqlServerTestDatabase(string name, ConnectionSettings connection, string password)
    {
        Name = name;
        Connection = connection;
        Password = password;
    }

    public string Name { get; }

    public ConnectionSettings Connection { get; }

    public string Password { get; }

    public static async Task<SqlServerTestDatabase> CreateAsync()
    {
        var server = new SqlConnectionStringBuilder(ServerConnectionString);
        var name = "dbsm_test_" + Guid.NewGuid().ToString("N")[..12];
        await ExecuteOnMasterAsync($"CREATE DATABASE [{name}]");

        var parts = server.DataSource.Split(',');
        var connection = new ConnectionSettings
        {
            Name = name,
            Kind = DatabaseKind.SqlServer,
            Host = parts[0],
            Port = parts.Length > 1 ? int.Parse(parts[1]) : null,
            Database = name,
            Username = server.UserID,
            TrustServerCertificate = server.TrustServerCertificate,
        };
        return new SqlServerTestDatabase(name, connection, server.Password);
    }

    public async Task ExecuteAsync(params string[] batches)
    {
        await using var sql = new SqlConnection(SqlServerConnectionTester.BuildConnectionString(Connection, Password));
        await sql.OpenAsync();
        foreach (var batch in batches)
        {
            await using var command = sql.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync();
        }
    }

    public Task<DatabaseSchema> ReadAsync() => new SqlServerSchemaReader().ReadAsync(Connection, Password, CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await ExecuteOnMasterAsync($"ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}]");
    }

    private static async Task ExecuteOnMasterAsync(string text)
    {
        await using var sql = new SqlConnection(ServerConnectionString);
        await sql.OpenAsync();
        await using var command = sql.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }
}

public class SqlServerExecutionTests
{
    private static readonly string[] BaseSql =
    [
        "CREATE TYPE dbo.Phone FROM varchar(30) NULL",
        "CREATE TABLE dbo.Region (Id tinyint NOT NULL CONSTRAINT PK_Region PRIMARY KEY, Code char(2) NOT NULL)",
        """
        CREATE TABLE dbo.Customer (
            Id int NOT NULL CONSTRAINT PK_Customer PRIMARY KEY,
            Name nvarchar(200) NOT NULL,
            Email nvarchar(200) NULL,
            Note nvarchar(max) NULL,
            Status tinyint NOT NULL CONSTRAINT DF_Customer_Status DEFAULT ((0)),
            RegionId tinyint NULL,
            Price decimal(18, 4) NOT NULL,
            CONSTRAINT CK_Customer_Status CHECK (Status >= 0),
            CONSTRAINT UQ_Customer_Email UNIQUE (Email),
            CONSTRAINT FK_Customer_Region FOREIGN KEY (RegionId) REFERENCES dbo.Region (Id))
        """,
        "CREATE INDEX IX_Customer_Name ON dbo.Customer (Name, Id)",
        "CREATE TABLE dbo.OrderHistory (Id int NOT NULL CONSTRAINT PK_OrderHistory PRIMARY KEY, CustomerId int NOT NULL CONSTRAINT FK_OrderHistory_Customer REFERENCES dbo.Customer (Id), CreatedAt datetime2 NOT NULL)",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'客戶''s 編號', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Id'",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'客戶名稱', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Name'",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'客戶電子郵件', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Email'",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'第一行\n第二行', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Price'",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'訂單編號', N'SCHEMA', N'dbo', N'TABLE', N'OrderHistory', N'COLUMN', N'Id'",
        "CREATE VIEW dbo.vCustomer AS SELECT Id, Name, Email FROM dbo.Customer",
        "CREATE PROCEDURE dbo.spCount AS SELECT COUNT(*) FROM dbo.Customer WHERE Status > 0",
    ];

    private static readonly string[] TargetSql =
    [
        "CREATE TYPE dbo.Phone FROM varchar(20) NULL",
        "CREATE TABLE dbo.Region (Id tinyint NOT NULL CONSTRAINT PK_Region PRIMARY KEY, Code char(2) NOT NULL)",
        """
        CREATE TABLE dbo.Customer (
            Id int NOT NULL,
            Name nvarchar(200) NOT NULL,
            Status tinyint NOT NULL,
            RegionId tinyint NULL,
            Price decimal(18, 2) NOT NULL,
            Legacy int NULL,
            CONSTRAINT PK_Customer PRIMARY KEY (Id),
            CONSTRAINT CK_Customer_Status CHECK (Status > 0))
        """,
        "CREATE INDEX IX_Customer_Name ON dbo.Customer (Name)",
        "CREATE INDEX IX_Customer_Legacy ON dbo.Customer (Legacy)",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'名稱', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Name'",
        "EXEC sys.sp_addextendedproperty N'MS_Description', N'要清除的描述', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Status'",
        "CREATE PROCEDURE dbo.spCount AS SELECT COUNT(*) FROM dbo.Customer",
        "CREATE FUNCTION dbo.fnOld() RETURNS int AS BEGIN RETURN 1 END",
    ];

    private static IReadOnlyList<SchemaDifference> Selectable(DatabaseSchema b, DatabaseSchema t) =>
        SchemaComparer.Compare(b, t).Where(d => d.Restriction == DifferenceRestriction.None && !(d.ObjectKind == SchemaObjectKind.Table && d.ChildKind is null && d.Kind == DifferenceKind.Modified)).ToList();

    [SqlServerFact]
    public async Task Executing_generated_sql_leaves_no_table_differences()
    {
        await using var b = await SqlServerTestDatabase.CreateAsync();
        await using var t = await SqlServerTestDatabase.CreateAsync();
        await b.ExecuteAsync(BaseSql);
        await t.ExecuteAsync(TargetSql);
        var baseSchema = await b.ReadAsync();
        var targetSchema = await t.ReadAsync();
        var items = Selectable(baseSchema, targetSchema);
        Assert.Contains(items, d => d.ChildKind == SchemaChildKind.Column && d.Kind == DifferenceKind.Modified);
        Assert.Contains(items, d => d.ChildKind is null && d.Kind == DifferenceKind.Added);

        var statements = new SqlServerSqlGenerator().Generate(items, baseSchema, targetSchema).SelectMany(i => i.Statements).ToList();
        await using var run = await new SqlServerSqlExecutor().ExecuteAsync(t.Connection, t.Password, statements, CancellationToken.None);

        Assert.False(run.HasFailed, string.Join("\n", run.Results.Where(r => r.Error is not null).Select(r => $"{r.Text}\n→ {r.Error}")));
        Assert.True(run.IsCompleted);
        var remaining = SchemaComparer.Compare(baseSchema, await t.ReadAsync());
        // 剩下的只能是程式物件，以及不支援 DROP 的 column（和它所屬 table 的「修改」列）
        Assert.All(remaining, d => Assert.True(
            d.ChildKind == SchemaChildKind.Definition || d.Restriction == DifferenceRestriction.UnsupportedDrop
            || d is { ChildKind: null, Kind: DifferenceKind.Modified },
            $"{d.ObjectName} {d.ChildKind} {d.ChildName} {d.Kind}"));
    }

    [SqlServerFact]
    public async Task Column_descriptions_are_read()
    {
        await using var t = await SqlServerTestDatabase.CreateAsync();
        await t.ExecuteAsync(
            "CREATE TABLE dbo.Customer (Id int NOT NULL, Email nvarchar(200) NULL)",
            "EXEC sys.sp_addextendedproperty N'MS_Description', N'客戶電子郵件', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Email'",
            "EXEC sys.sp_addextendedproperty N'MS_Description', N'客戶', N'SCHEMA', N'dbo', N'TABLE', N'Customer'",
            "EXEC sys.sp_addextendedproperty N'Other', N'其他屬性', N'SCHEMA', N'dbo', N'TABLE', N'Customer', N'COLUMN', N'Id'");

        Assert.Equal([null, "客戶電子郵件"], (await t.ReadAsync()).Tables.Single().Columns.Select(c => c.Description));
    }

    [SqlServerFact]
    public async Task Table_settings_are_read()
    {
        await using var t = await SqlServerTestDatabase.CreateAsync();
        await t.ExecuteAsync(
            "CREATE TABLE dbo.Customer (Id int NOT NULL CONSTRAINT PK_Customer PRIMARY KEY)",
            """
            CREATE TABLE dbo.Orders (
                Id int IDENTITY(1000, 5) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY NONCLUSTERED,
                CustomerId int NULL CONSTRAINT FK_Orders_Customer REFERENCES dbo.Customer (Id) ON DELETE CASCADE ON UPDATE SET NULL,
                Qty int NOT NULL,
                Amount AS (Qty * 2) PERSISTED,
                Total AS (Qty + 1))
            """,
            "CREATE CLUSTERED INDEX IX_Clustered ON dbo.Orders (CustomerId, Qty DESC)",
            "CREATE INDEX IX_Filter ON dbo.Orders (Qty) INCLUDE (Total, CustomerId) WHERE CustomerId IS NOT NULL",
            // columnstore index 沒有索引鍵，不讀取
            "CREATE NONCLUSTERED COLUMNSTORE INDEX IX_Column ON dbo.Orders (Qty, CustomerId)");

        var tables = (await t.ReadAsync()).Tables;

        var orders = tables.Single(x => x.Name == "dbo.Orders");
        Assert.Equal([new Identity(1000, 5), null, null, null, null], orders.Columns.Select(c => c.Identity));
        Assert.Equal(
            [null, null, null, new ComputedColumn("([Qty]*(2))", true), new ComputedColumn("([Qty]+(1))")],
            orders.Columns.Select(c => c.Computed));
        Assert.True(orders.PrimaryKey!.IsNonClustered);
        Assert.False(tables.Single(x => x.Name == "dbo.Customer").PrimaryKey!.IsNonClustered);
        var clustered = orders.Indexes.Single(i => i.Name == "IX_Clustered");
        Assert.True(clustered.IsClustered);
        Assert.Equal(["Qty"], clustered.DescendingColumns);
        var filter = orders.Indexes.Single(i => i.Name == "IX_Filter");
        Assert.False(filter.IsClustered);
        Assert.Equal(["Qty"], filter.Columns);
        Assert.Equal(["Total", "CustomerId"], filter.IncludedColumns);
        Assert.Empty(clustered.IncludedColumns);
        Assert.DoesNotContain(orders.Indexes, i => i.Name == "IX_Column");
        Assert.Equal("([CustomerId] IS NOT NULL)", filter.Filter);
        var key = Assert.Single(orders.ForeignKeys);
        Assert.Equal((ReferentialAction.Cascade, ReferentialAction.SetNull), (key.OnDelete, key.OnUpdate));
    }

    [SqlServerFact]
    public async Task Rollback_after_failure_restores_the_structure()
    {
        await using var t = await SqlServerTestDatabase.CreateAsync();
        await t.ExecuteAsync(TargetSql);
        var before = await t.ReadAsync();
        SqlStatement[] statements =
        [
            new("ALTER TABLE [dbo].[Customer] ADD [Email] nvarchar(200) NULL;"),
            new("CREATE VIEW dbo.vNew AS SELECT Id FROM dbo.Customer"),
            new("ALTER TABLE [dbo].[Missing] ADD [X] int NULL;"),
            new("ALTER TABLE [dbo].[Customer] ADD [Other] int NULL;"),
        ];

        await using var run = await new SqlServerSqlExecutor().ExecuteAsync(t.Connection, t.Password, statements, CancellationToken.None);

        Assert.True(run.HasFailed);
        Assert.Equal(
            [StatementStatus.Succeeded, StatementStatus.Succeeded, StatementStatus.Failed, StatementStatus.NotRun],
            run.Results.Select(r => r.Status));
        Assert.NotNull(run.Results[2].Error);
        Assert.False(run.IsCompleted);

        await run.RollbackAsync(CancellationToken.None);

        Assert.Equal(
            [StatementStatus.RolledBack, StatementStatus.RolledBack, StatementStatus.Failed, StatementStatus.NotRun],
            run.Results.Select(r => r.Status));
        Assert.Empty(SchemaComparer.Compare(before, await t.ReadAsync()));
    }

    [SqlServerFact]
    public async Task Commit_after_failure_keeps_the_succeeded_statements()
    {
        await using var t = await SqlServerTestDatabase.CreateAsync();
        await t.ExecuteAsync(TargetSql);
        SqlStatement[] statements =
        [
            new("ALTER TABLE [dbo].[Customer] ADD [Email] nvarchar(200) NULL;"),
            new("ALTER TABLE [dbo].[Missing] ADD [X] int NULL;"),
        ];

        await using var run = await new SqlServerSqlExecutor().ExecuteAsync(t.Connection, t.Password, statements, CancellationToken.None);
        Assert.True(run.CanCommit);
        await run.CommitAsync(CancellationToken.None);

        var customer = (await t.ReadAsync()).Tables.Single(x => x.Name == "dbo.Customer");
        Assert.Contains(customer.Columns, c => c.Name == "Email");
        Assert.Equal([StatementStatus.Succeeded, StatementStatus.Failed], run.Results.Select(r => r.Status));
    }

    [SqlServerFact]
    public async Task Statement_that_cannot_run_in_a_transaction_is_refused_before_connecting()
    {
        await using var t = await SqlServerTestDatabase.CreateAsync();
        var ft = new SqlStatement("CREATE FULLTEXT CATALOG ftc;", SqlServerSqlGenerator.CanRunInTransaction("CREATE FULLTEXT CATALOG ftc;"));

        await Assert.ThrowsAsync<NonTransactionalStatementException>(() =>
            new SqlServerSqlExecutor().ExecuteAsync(t.Connection, t.Password, [ft], CancellationToken.None));
    }
}
