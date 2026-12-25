using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Oracle;
using Oracle.ManagedDataAccess.Client;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>
/// 需要測試用 Oracle：環境變數 <c>DBSM_TEST_ORACLE</c> 設為可以建立使用者的連線字串，
/// 例如 <c>User Id=system;Password=...;Data Source=localhost:1521/FREEPDB1</c>。沒有設定時略過。
/// </summary>
public sealed class OracleFactAttribute : FactAttribute
{
    public OracleFactAttribute()
    {
        if (string.IsNullOrEmpty(OracleTestSchema.AdminConnectionString))
        {
            Skip = "未設定 DBSM_TEST_ORACLE";
        }
    }
}

/// <summary>每個實例建立一個空的使用者（schema）。</summary>
public sealed class OracleTestSchema : IAsyncDisposable
{
    private const string Password = "Test_Pass123";

    public static string? AdminConnectionString => Environment.GetEnvironmentVariable("DBSM_TEST_ORACLE");

    private OracleTestSchema(string user, ConnectionSettings connection)
    {
        User = user;
        Connection = connection;
    }

    public string User { get; }

    public ConnectionSettings Connection { get; }

    public string UserPassword => Password;

    public static async Task<OracleTestSchema> CreateAsync()
    {
        await Leftovers.Value;
        var user = "DBSM_T_" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        await ExecuteAsAdminAsync(
            $"CREATE USER {user} IDENTIFIED BY \"{Password}\" QUOTA UNLIMITED ON USERS",
            $"GRANT CREATE SESSION, CREATE TABLE, CREATE VIEW, CREATE PROCEDURE, CREATE TRIGGER, CREATE TYPE, CREATE SEQUENCE TO {user}");

        var dataSource = new OracleConnectionStringBuilder(AdminConnectionString).DataSource;
        var host = dataSource[..dataSource.IndexOf(':')];
        var port = int.Parse(dataSource[(dataSource.IndexOf(':') + 1)..dataSource.IndexOf('/')]);
        var service = dataSource[(dataSource.IndexOf('/') + 1)..];
        return new OracleTestSchema(user, new ConnectionSettings
        {
            Name = user,
            Kind = DatabaseKind.Oracle,
            Host = host,
            Port = port,
            Database = service,
            Username = user,
        });
    }

    public async Task ExecuteAsync(params string[] statements)
    {
        await using var oracle = new OracleConnection(OracleConnectionTester.BuildConnectionString(Connection, Password));
        await oracle.OpenAsync();
        foreach (var text in statements)
        {
            await using var command = oracle.CreateCommand();
            command.CommandText = text;
            await command.ExecuteNonQueryAsync();
        }
    }

    public Task<DatabaseSchema> ReadAsync() => new OracleSchemaReader().ReadAsync(Connection, Password, CancellationToken.None);

    /// <summary>
    /// 測試程式的連線池還佔著 session 時 Oracle 不允許刪除使用者（ORA-01940）；刪不掉的留到下一次建立時清除。
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        OracleConnection.ClearAllPools();
        try
        {
            await ExecuteAsAdminAsync($"DROP USER {User} CASCADE");
        }
        catch (OracleException e) when (e.Number == 1940)
        {
        }
    }

    /// <summary>每次執行測試只做一次：刪除先前幾次留下、已經沒有連線的測試使用者。</summary>
    private static readonly Lazy<Task> Leftovers = new(() => ExecuteAsAdminAsync("""
        BEGIN
            FOR u IN (SELECT username FROM dba_users
                      WHERE username LIKE 'DBSM\_T\_%' ESCAPE '\'
                        AND username NOT IN (SELECT username FROM v$session WHERE username IS NOT NULL)) LOOP
                EXECUTE IMMEDIATE 'DROP USER ' || u.username || ' CASCADE';
            END LOOP;
        END;
        """));

    private static async Task ExecuteAsAdminAsync(params string[] statements)
    {
        await using var oracle = new OracleConnection(AdminConnectionString);
        await oracle.OpenAsync();
        foreach (var text in statements)
        {
            await using var command = oracle.CreateCommand();
            command.CommandText = text;
            await command.ExecuteNonQueryAsync();
        }
    }
}

public class OracleExecutionTests
{
    private static readonly string[] BaseSql =
    [
        "CREATE TABLE REGION (ID NUMBER(3) NOT NULL CONSTRAINT PK_REGION PRIMARY KEY, CODE CHAR(2) NOT NULL)",
        """
        CREATE TABLE CUSTOMER (
            ID NUMBER(10) NOT NULL CONSTRAINT PK_CUSTOMER PRIMARY KEY,
            NAME VARCHAR2(200) NOT NULL,
            EMAIL VARCHAR2(200),
            STATUS NUMBER(3) DEFAULT 0 NOT NULL,
            REGION_ID NUMBER(3),
            PRICE NUMBER(18, 4) NOT NULL,
            CONSTRAINT CK_CUSTOMER_STATUS CHECK (STATUS >= 0),
            CONSTRAINT UQ_CUSTOMER_EMAIL UNIQUE (EMAIL),
            CONSTRAINT FK_CUSTOMER_REGION FOREIGN KEY (REGION_ID) REFERENCES REGION (ID))
        """,
        "CREATE INDEX IX_CUSTOMER_NAME ON CUSTOMER (NAME, ID)",
        "CREATE TABLE ORDER_HISTORY (ID NUMBER(10) NOT NULL CONSTRAINT PK_ORDER_HISTORY PRIMARY KEY, CUSTOMER_ID NUMBER(10) NOT NULL CONSTRAINT FK_ORDER_HISTORY_CUSTOMER REFERENCES CUSTOMER (ID), CREATED_AT TIMESTAMP NOT NULL)",
        "COMMENT ON COLUMN CUSTOMER.ID IS '客戶''s 編號'",
        "COMMENT ON COLUMN CUSTOMER.NAME IS '客戶名稱'",
        "COMMENT ON COLUMN CUSTOMER.EMAIL IS '客戶電子郵件'",
        "COMMENT ON COLUMN CUSTOMER.PRICE IS '第一行\n第二行'",
        "COMMENT ON COLUMN ORDER_HISTORY.ID IS '訂單編號'",
        "CREATE OR REPLACE VIEW V_CUSTOMER AS SELECT ID, NAME, EMAIL FROM CUSTOMER",
        "CREATE OR REPLACE PROCEDURE SP_TOUCH AS BEGIN UPDATE CUSTOMER SET STATUS = STATUS WHERE STATUS > 0; END;",
    ];

    private static readonly string[] TargetSql =
    [
        "CREATE TABLE REGION (ID NUMBER(3) NOT NULL CONSTRAINT PK_REGION PRIMARY KEY, CODE CHAR(2) NOT NULL)",
        """
        CREATE TABLE CUSTOMER (
            ID NUMBER(10) NOT NULL CONSTRAINT PK_CUSTOMER PRIMARY KEY,
            NAME VARCHAR2(200) NOT NULL,
            STATUS NUMBER(3) DEFAULT 1 NOT NULL,
            REGION_ID NUMBER(3),
            PRICE NUMBER(18, 2),
            LEGACY NUMBER(10),
            CONSTRAINT CK_CUSTOMER_STATUS CHECK (STATUS > 0))
        """,
        "CREATE INDEX IX_CUSTOMER_NAME ON CUSTOMER (NAME)",
        "CREATE INDEX IX_CUSTOMER_LEGACY ON CUSTOMER (LEGACY)",
        "COMMENT ON COLUMN CUSTOMER.NAME IS '名稱'",
        "COMMENT ON COLUMN CUSTOMER.STATUS IS '要清除的描述'",
        "CREATE OR REPLACE PROCEDURE SP_TOUCH AS BEGIN NULL; END;",
        "CREATE OR REPLACE FUNCTION FN_OLD RETURN NUMBER AS BEGIN RETURN 1; END;",
    ];

    private static IReadOnlyList<SchemaDifference> Selectable(DatabaseSchema b, DatabaseSchema t) =>
        SchemaComparer.Compare(b, t).Where(d => d.Restriction == DifferenceRestriction.None).ToList();

    private static async Task<(OracleTestSchema Base, OracleTestSchema Target, List<SqlStatement> Statements, DatabaseSchema BaseSchema, DatabaseSchema Before)> PrepareAsync()
    {
        var b = await OracleTestSchema.CreateAsync();
        var t = await OracleTestSchema.CreateAsync();
        await b.ExecuteAsync(BaseSql);
        await t.ExecuteAsync(TargetSql);
        var baseSchema = await b.ReadAsync();
        var before = await t.ReadAsync();
        var statements = new OracleSqlGenerator().Generate(Selectable(baseSchema, before), baseSchema, before)
            .SelectMany(i => i.Statements).ToList();
        return (b, t, statements, baseSchema, before);
    }

    [OracleFact]
    public async Task Executing_generated_sql_leaves_no_table_differences()
    {
        var (b, t, statements, baseSchema, _) = await PrepareAsync();
        await using var _b = b;
        await using var _t = t;

        await using var run = await new OracleSqlExecutor().ExecuteAsync(t.Connection, t.UserPassword, statements, CancellationToken.None);

        Assert.False(run.HasFailed, string.Join("\n", run.Results.Where(r => r.Error is not null).Select(r => $"{r.Text}\n→ {r.Error}")));
        Assert.True(run.IsCompleted);
        var remaining = SchemaComparer.Compare(baseSchema, await t.ReadAsync());
        Assert.All(remaining, d => Assert.True(
            d.ChildKind == SchemaChildKind.Definition || d.Restriction == DifferenceRestriction.UnsupportedDrop
            || d is { ChildKind: null, Kind: DifferenceKind.Modified },
            $"{d.ObjectName} {d.ChildKind} {d.ChildName} {d.Kind}"));
    }

    [OracleFact]
    public async Task Column_descriptions_are_read()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(
            "CREATE TABLE CUSTOMER (ID NUMBER(10) NOT NULL, EMAIL VARCHAR2(200))",
            "COMMENT ON COLUMN CUSTOMER.EMAIL IS '客戶電子郵件'");

        Assert.Equal([null, "客戶電子郵件"], (await t.ReadAsync()).Tables.Single().Columns.Select(c => c.Description));
    }

    [OracleFact]
    public async Task Table_settings_are_read()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(
            "CREATE TABLE CUSTOMER (ID NUMBER(10) GENERATED BY DEFAULT ON NULL AS IDENTITY CONSTRAINT PK_CUSTOMER PRIMARY KEY)",
            """
            CREATE TABLE ORDERS (
                ID NUMBER(10) GENERATED ALWAYS AS IDENTITY (START WITH 1000 INCREMENT BY 5),
                CUSTOMER_ID NUMBER(10) CONSTRAINT FK_ORDERS REFERENCES CUSTOMER (ID) ON DELETE CASCADE,
                D DATE DEFAULT SYSDATE,
                QTY NUMBER(5),
                AMOUNT NUMBER(12, 2) GENERATED ALWAYS AS (QTY * 2) VIRTUAL)
            """,
            "CREATE INDEX IX_D ON ORDERS (QTY, D DESC)");

        var tables = (await t.ReadAsync()).Tables;

        Assert.Equal(
            new Identity(1, 1, IdentityGeneration.ByDefaultOnNull),
            tables.Single(x => x.Name == "CUSTOMER").Columns.Single().Identity);
        var orders = tables.Single(x => x.Name == "ORDERS");
        Assert.Equal([new Identity(1000, 5), null, null, null, null], orders.Columns.Select(c => c.Identity));
        Assert.Equal([null, null, null, null, new ComputedColumn("\"QTY\"*2")], orders.Columns.Select(c => c.Computed));
        Assert.Equal("D", Assert.Single(orders.Constraints).Name);
        var index = Assert.Single(orders.Indexes);
        Assert.Equal(["QTY", "D"], index.Columns);
        Assert.Equal(["D"], index.DescendingColumns);
        Assert.Equal(ReferentialAction.Cascade, Assert.Single(orders.ForeignKeys).OnDelete);
    }

    [OracleFact]
    public async Task Restore_after_failure_returns_the_structure_to_before()
    {
        var (b, t, statements, _, before) = await PrepareAsync();
        await using var _b = b;
        await using var _t = t;
        statements.Add(new SqlStatement("ALTER TABLE MISSING ADD (X NUMBER)"));

        await using var run = await new OracleSqlExecutor().ExecuteAsync(t.Connection, t.UserPassword, statements, CancellationToken.None);

        Assert.True(run.HasFailed);
        Assert.Equal(StatementStatus.Failed, run.Results[^1].Status);
        Assert.False(run.IsCompleted);

        await run.RestoreAsync(CancellationToken.None);

        Assert.All(run.RestoreResults, r => Assert.True(r.Status == StatementStatus.Succeeded, $"{r.Text}\n→ {r.Error}"));
        Assert.All(run.Results.SkipLast(1), r => Assert.Equal(StatementStatus.Restored, r.Status));
        var after = await t.ReadAsync();
        var changed = SchemaComparer.Compare(before, after);
        Assert.True(changed.Count == 0, string.Join("\n", changed.Select(d => $"{d.ObjectName} {d.ChildKind} {d.ChildName} {d.Kind}: {d.BaseText} / {d.TargetText}")));
    }

    [OracleFact]
    public async Task Restore_of_an_added_default_leaves_no_default()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync("CREATE TABLE ITEM (ID NUMBER(10) NOT NULL, QTY NUMBER(5) NOT NULL)");
        var before = await t.ReadAsync();
        var withDefault = before with
        {
            Tables = [before.Tables[0] with { Constraints = [new TableConstraint("QTY", ConstraintKind.Default, ["QTY"], "0")] }],
        };
        var d = SchemaComparer.Compare(withDefault, before).Single(x => x.ChildKind == SchemaChildKind.Constraint);
        var statements = new OracleSqlGenerator().Generate([d], withDefault, before).Single().Statements
            .Append(new SqlStatement("ALTER TABLE MISSING ADD (X NUMBER)")).ToList();

        await using var run = await new OracleSqlExecutor().ExecuteAsync(t.Connection, t.UserPassword, statements, CancellationToken.None);
        await run.RestoreAsync(CancellationToken.None);

        Assert.Equal("ALTER TABLE \"ITEM\" MODIFY (\"QTY\" DEFAULT NULL)", Assert.Single(run.RestoreResults).Text);
        Assert.Empty(SchemaComparer.Compare(before, await t.ReadAsync()));
    }

    [OracleFact]
    public async Task Keep_after_failure_leaves_the_succeeded_statements()
    {
        await using var t = await OracleTestSchema.CreateAsync();
        await t.ExecuteAsync(TargetSql);
        SqlStatement[] statements =
        [
            new("ALTER TABLE CUSTOMER ADD (EMAIL VARCHAR2(200) NULL)", Restore: ["ALTER TABLE CUSTOMER DROP COLUMN EMAIL"]),
            new("ALTER TABLE MISSING ADD (X NUMBER)"),
            new("ALTER TABLE CUSTOMER ADD (OTHER NUMBER)"),
        ];

        await using var run = await new OracleSqlExecutor().ExecuteAsync(t.Connection, t.UserPassword, statements, CancellationToken.None);
        run.Keep();

        Assert.Equal([StatementStatus.Succeeded, StatementStatus.Failed, StatementStatus.NotRun], run.Results.Select(r => r.Status));
        Assert.True(run.IsCompleted);
        Assert.Contains((await t.ReadAsync()).Tables.Single(x => x.Name == "CUSTOMER").Columns, c => c.Name == "EMAIL");
    }

    [OracleFact]
    public async Task Program_object_with_compile_error_is_reported_as_failed()
    {
        await using var t = await OracleTestSchema.CreateAsync();

        await using var run = await new OracleSqlExecutor().ExecuteAsync(t.Connection, t.UserPassword,
            [new SqlStatement("CREATE OR REPLACE PROCEDURE SP_BAD AS BEGIN NO_SUCH_THING; END;", Restore: ["DROP PROCEDURE \"SP_BAD\""])],
            CancellationToken.None);

        Assert.True(run.HasFailed);
        Assert.Contains("編譯錯誤", run.Results[0].Error);
        await run.RestoreAsync(CancellationToken.None);
        Assert.Empty((await t.ReadAsync()).Procedures);
    }
}
