using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Oracle;
using DbSchemaManager.Infrastructure.SqlServer;

namespace DbSchemaManager.Infrastructure.Tests;

/// <summary>在實際的資料庫執行產生的 SQL；註解的語句以使用者取消註解後的內容執行。</summary>
public class ManualSqlExecutionTests
{
    private static List<SchemaDifference> Items(DatabaseSchema b, DatabaseSchema t) =>
        SchemaComparer.Compare(b, t, t.Kind)
            .Where(d => d.Restriction == DifferenceRestriction.None && d is not { ChildKind: null, Kind: DifferenceKind.Modified })
            .ToList();

    /// <summary>註解中可以取消註解執行的語句。</summary>
    private static IEnumerable<string> Commented(ItemSql item) =>
        item.Comments.Where(c => c.StartsWith("ALTER ") || c.StartsWith("DECLARE ") || c.StartsWith("COMMENT "));

    private static ItemSql Item(IReadOnlyList<ItemSql> all, string name, string table = "Orders") =>
        all.Single(i => i.Difference.ObjectName.EndsWith(table, StringComparison.OrdinalIgnoreCase) && i.Difference.ChildName == name);

    [SqlServerFact]
    public async Task Sql_server_differences_disappear_after_running_the_generated_sql()
    {
        await using var bd = await SqlServerTestDatabase.CreateAsync();
        await using var td = await SqlServerTestDatabase.CreateAsync();
        const string customer = "CREATE TABLE dbo.Customer (Id int NOT NULL CONSTRAINT PK_Customer PRIMARY KEY)";
        await bd.ExecuteAsync(
            customer,
            """
            CREATE TABLE dbo.Orders (
                Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Orders PRIMARY KEY NONCLUSTERED,
                CustomerId int NULL CONSTRAINT FK_Cascade REFERENCES dbo.Customer (Id) ON DELETE CASCADE ON UPDATE CASCADE,
                Qty int NOT NULL,
                OrderDate date NOT NULL,
                Expr AS (Qty * 3),
                ToComputed AS (Qty * 2),
                ToPlain int NULL,
                Kept AS (Qty + 1) PERSISTED)
            """,
            "CREATE CLUSTERED INDEX IX_Clustered ON dbo.Orders (CustomerId)",
            "CREATE INDEX IX_Desc ON dbo.Orders (OrderDate DESC)",
            "CREATE INDEX IX_Filter ON dbo.Orders (Qty) WHERE CustomerId IS NOT NULL",
            "CREATE INDEX IX_Include ON dbo.Orders (Qty) INCLUDE (OrderDate, CustomerId) WHERE Qty > 1",
            "CREATE INDEX IX_IncludeOrder ON dbo.Orders (Qty) INCLUDE (OrderDate, CustomerId)",
            "EXEC sys.sp_addextendedproperty N'MS_Description', N'運算後', N'SCHEMA', N'dbo', N'TABLE', N'Orders', N'COLUMN', N'Expr'",
            // 新 table 都由工具執行
            "CREATE TABLE dbo.Auto (Id int IDENTITY(5, 2) NOT NULL CONSTRAINT PK_Auto PRIMARY KEY, CustomerId int NOT NULL CONSTRAINT FK_Auto REFERENCES dbo.Customer (Id) ON DELETE CASCADE, Twice AS (Id * 2) PERSISTED NOT NULL)",
            "CREATE INDEX IX_Auto ON dbo.Auto (CustomerId) WHERE CustomerId > 1",
            "CREATE TABLE dbo.Hand (Id int NOT NULL CONSTRAINT PK_Hand PRIMARY KEY NONCLUSTERED, D date NOT NULL)",
            "CREATE CLUSTERED INDEX IX_Hand ON dbo.Hand (D DESC)");
        await td.ExecuteAsync(
            customer,
            """
            CREATE TABLE dbo.Orders (
                Id int NOT NULL CONSTRAINT PK_Orders PRIMARY KEY NONCLUSTERED,
                CustomerId int NULL CONSTRAINT FK_Cascade REFERENCES dbo.Customer (Id),
                Qty int NOT NULL,
                OrderDate date NOT NULL,
                Expr AS (Qty * 2),
                ToComputed int NULL,
                ToPlain AS (Qty * 2),
                Kept AS (Qty + 1))
            """,
            "CREATE INDEX IX_Clustered ON dbo.Orders (CustomerId)",
            "CREATE INDEX IX_Desc ON dbo.Orders (OrderDate)",
            "CREATE INDEX IX_Filter ON dbo.Orders (Qty)",
            "CREATE INDEX IX_Include ON dbo.Orders (Qty) INCLUDE (OrderDate) WHERE Qty > 1",
            "CREATE INDEX IX_IncludeOrder ON dbo.Orders (Qty) INCLUDE (CustomerId, OrderDate)",
            "INSERT INTO dbo.Orders (Id, Qty, OrderDate, ToComputed) VALUES (1, 2, '20261225', 9)");
        var bs = await bd.ReadAsync();
        var ts = await td.ReadAsync();
        var generated = new SqlServerSqlGenerator().Generate(Items(bs, ts), bs, ts);

        Assert.Equal(
            ["Expr", "FK_Cascade", "IX_Clustered", "IX_Desc", "IX_IncludeOrder", "Id", "ToComputed", "ToPlain"],
            generated.Where(i => i.IsManual).Select(i => i.Difference.ChildName ?? i.Difference.ObjectName).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["DROP INDEX [IX_Include] ON [Orders];", "CREATE INDEX [IX_Include] ON [Orders] ([Qty]) INCLUDE ([OrderDate], [CustomerId]) WHERE ([Qty]>(1));"],
            Item(generated, "IX_Include").Statements.Select(s => s.Text));
        Assert.Equal("ALTER TABLE [Orders] ALTER COLUMN [Kept] ADD PERSISTED;", Assert.Single(Item(generated, "Kept").Statements).Text);
        Assert.All(["Id", "Expr", "ToComputed", "ToPlain"], n => Assert.Empty(Item(generated, n).Statements));
        Assert.Empty(Commented(Item(generated, "Id")));

        var auto = generated.Where(i => !i.IsManual).SelectMany(i => i.Statements).ToList();
        await using var run = await new SqlServerSqlExecutor().ExecuteAsync(td.Connection, td.Password, auto, CancellationToken.None);
        Assert.False(run.HasFailed, string.Join("\n", run.Results.Select(r => r.Error)));
        foreach (var item in generated.Where(i => i.IsManual))
        {
            await td.ExecuteAsync(Commented(item).Concat(item.Statements.Select(s => s.Text)).ToArray());
        }

        var remaining = Items(bs, await td.ReadAsync());
        Assert.Equal(["Id"], remaining.Select(d => d.ChildName ?? d.ObjectName));
    }

    [OracleFact]
    public async Task Oracle_differences_disappear_after_running_the_generated_sql()
    {
        await using var bd = await OracleTestSchema.CreateAsync();
        await using var td = await OracleTestSchema.CreateAsync();
        const string customer = "CREATE TABLE CUSTOMER (ID NUMBER(10) NOT NULL CONSTRAINT PK_CUSTOMER PRIMARY KEY)";
        await bd.ExecuteAsync(
            customer,
            """
            CREATE TABLE ORDERS (
                ID NUMBER(10) GENERATED BY DEFAULT AS IDENTITY (START WITH 1 INCREMENT BY 10),
                CUSTOMER_ID NUMBER(10) CONSTRAINT FK_CUSTOMER REFERENCES CUSTOMER (ID) ON DELETE CASCADE,
                QTY NUMBER(5) NOT NULL,
                D DATE,
                EXPR NUMBER(12, 2) GENERATED ALWAYS AS (QTY * 3) VIRTUAL,
                TO_VIRTUAL NUMBER(12, 2) GENERATED ALWAYS AS (QTY * 2) VIRTUAL,
                TO_PLAIN NUMBER(12, 2))
            """,
            "COMMENT ON COLUMN ORDERS.EXPR IS '運算後'",
            "COMMENT ON COLUMN ORDERS.TO_VIRTUAL IS '兩倍'",
            "CREATE INDEX IX_D ON ORDERS (D DESC)",
            "CREATE TABLE NO_IDENTITY (ID NUMBER(10) NOT NULL)",
            "CREATE TABLE KEY_NO_IDENTITY (ID NUMBER(12) NOT NULL PRIMARY KEY)",
            "CREATE TABLE NULL_NO_IDENTITY (ID NUMBER(10))",
            "CREATE TABLE NEW_START (ID NUMBER(10) GENERATED BY DEFAULT AS IDENTITY (START WITH 171), N NUMBER)",
            "CREATE TABLE ONLY_START (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY (START WITH 171))",
            "CREATE TABLE TO_IDENTITY (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY)",
            "CREATE TABLE ADDED (ID NUMBER(10) GENERATED BY DEFAULT ON NULL AS IDENTITY (START WITH 5) CONSTRAINT PK_ADDED PRIMARY KEY, D DATE, NEXT_ID NUMBER GENERATED ALWAYS AS (ID + 1) VIRTUAL NOT NULL)",
            "CREATE INDEX IX_ADDED ON ADDED (NEXT_ID, D DESC)");
        await td.ExecuteAsync(
            customer,
            """
            CREATE TABLE ORDERS (
                ID NUMBER(10) GENERATED ALWAYS AS IDENTITY,
                CUSTOMER_ID NUMBER(10) CONSTRAINT FK_CUSTOMER REFERENCES CUSTOMER (ID) ON DELETE SET NULL,
                QTY NUMBER(5) NOT NULL,
                D DATE,
                EXPR NUMBER(12, 2) GENERATED ALWAYS AS (QTY * 7) VIRTUAL,
                TO_VIRTUAL NUMBER(12, 2),
                TO_PLAIN NUMBER(12, 2) GENERATED ALWAYS AS (QTY * 5) VIRTUAL)
            """,
            "INSERT INTO ORDERS (QTY) VALUES (1)",
            "CREATE INDEX IX_D ON ORDERS (D)",
            "CREATE TABLE NO_IDENTITY (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY)",
            "CREATE TABLE KEY_NO_IDENTITY (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY PRIMARY KEY)",
            "CREATE TABLE NULL_NO_IDENTITY (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY)",
            "CREATE TABLE NEW_START (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY, N NUMBER)",
            "INSERT INTO NEW_START (N) VALUES (1)",
            "CREATE TABLE ONLY_START (ID NUMBER(10) GENERATED ALWAYS AS IDENTITY)",
            "CREATE TABLE TO_IDENTITY (ID NUMBER(10) NOT NULL)");
        var bs = await bd.ReadAsync();
        var ts = await td.ReadAsync();
        var generated = new OracleSqlGenerator().Generate(Items(bs, ts), bs, ts);

        Assert.False(generated.Single(i => i.Difference.ObjectName == "ADDED").IsManual);
        Assert.All(["TO_VIRTUAL", "TO_PLAIN"], n => Assert.Empty(Item(generated, n).Statements));
        Assert.DoesNotContain(generated, i => i.Difference.ObjectName == "ONLY_START");
        Assert.DoesNotContain("START WITH", Assert.Single(Item(generated, "ID", "NEW_START").Statements).Text);
        Assert.Empty(Item(generated, "ID", "TO_IDENTITY").Statements);
        Assert.Empty(Commented(Item(generated, "ID", "TO_IDENTITY")));

        var auto = generated.Where(i => !i.IsManual).SelectMany(i => i.Statements).ToList();
        Assert.Contains(auto.SelectMany(s => s.Restore), r => r.EndsWith("ON DELETE SET NULL"));
        await using (var run = await new OracleSqlExecutor().ExecuteAsync(td.Connection, td.UserPassword, auto, CancellationToken.None))
        {
            Assert.False(run.HasFailed, string.Join("\n", run.Results.Select(r => r.Error)));
        }

        foreach (var item in generated.Where(i => i.IsManual))
        {
            await td.ExecuteAsync(Commented(item).Select(c => c.TrimEnd(';')).Concat(item.Statements.Select(s => s.Text)).ToArray());
        }

        var remaining = Items(bs, await td.ReadAsync());
        Assert.Equal(["TO_IDENTITY"], remaining.Select(d => d.ObjectName));
        // 起始值不同也不會重新編號：第二筆資料接續原本的號碼
        await td.ExecuteAsync(
            "INSERT INTO NEW_START (N) VALUES (2)",
            "DECLARE N NUMBER; BEGIN SELECT COUNT(DISTINCT ID) INTO N FROM NEW_START WHERE ID < 100; IF N <> 2 THEN RAISE_APPLICATION_ERROR(-20000, 'NUMBER'); END IF; END;");
    }

    private static readonly DatabaseSchema SqlServerOrders = new(DatabaseKind.SqlServer,
    [
        new Table("dbo.Orders",
            [
                new Column("Id", new ColumnType("int", GenericType.Int), false, "訂單編號", new Identity(1, 1)),
                new Column("Qty", new ColumnType("int", GenericType.Int), false),
                new Column("Amount", new ColumnType("int", GenericType.Int), true, Computed: new ComputedColumn("([Qty]*(2))", true)),
            ],
            new PrimaryKey("PK_Orders", ["Id"], IsNonClustered: true),
            [
                new TableIndex("IX_Clustered", ["Qty"], false, IsClustered: true),
                new TableIndex("IX_Filter", ["Amount", "Qty"], false, ["Qty"], Filter: "([Qty]>(1))", IncludedColumns: ["Id"]),
            ],
            [new ForeignKey("FK_Self", ["Qty"], "dbo.Orders", ["Id"], ReferentialAction.SetDefault, ReferentialAction.Cascade)]),
    ]);

    [Fact]
    public void Sql_server_table_converted_to_oracle_lists_what_cannot_be_converted()
    {
        var target = new DatabaseSchema(DatabaseKind.Oracle);

        var item = new OracleSqlGenerator().Generate(Items(SqlServerOrders, target), SqlServerOrders, target).Single();

        Assert.True(item.IsManual);
        Assert.Contains("Id NUMBER(10) GENERATED ALWAYS AS IDENTITY (START WITH 1 INCREMENT BY 1) NOT NULL", item.Statements[0].Text);
        Assert.Contains("Amount NUMBER(10) GENERATED ALWAYS AS ((Qty*(2))) VIRTUAL", item.Statements[0].Text);
        Assert.Equal("CREATE INDEX IX_Filter ON Orders (Amount, Qty DESC)", item.Statements[2].Text);
        Assert.Equal(
            [
                "Amount：運算式照原始內容輸出，請確認語法可以在 Oracle 執行",
                "IX_Clustered：Oracle 沒有 CLUSTERED index，改為一般 index",
                "IX_Filter：Oracle 沒有篩選條件 ([Qty]>(1))，改為包含全部資料的 index",
                "IX_Filter：Oracle 沒有 INCLUDE (Id)，不輸出這個設定",
                "FK_Self：Oracle 沒有 ON UPDATE CASCADE，不輸出這個設定",
                "FK_Self：Oracle 沒有 ON DELETE SET DEFAULT，不輸出這個設定",
            ], item.Comments);
    }

    [OracleFact]
    public async Task Sql_server_table_converted_to_oracle_can_be_created()
    {
        await using var td = await OracleTestSchema.CreateAsync();
        var target = await td.ReadAsync();
        // 自我參照且目標欄位不是 key 的 foreign key 不在這裡驗證
        var source = SqlServerOrders with { Tables = [SqlServerOrders.Tables[0] with { ForeignKeys = [] }] };

        var item = new OracleSqlGenerator().Generate(Items(source, target), source, target).Single();
        await td.ExecuteAsync(item.Statements.Select(s => s.Text).ToArray());

        var orders = Assert.Single((await td.ReadAsync()).Tables);
        Assert.Equal(new Identity(1, 1), orders.Columns[0].Identity);
        Assert.NotNull(orders.Columns[2].Computed);
    }

    [Fact]
    public void Sql_server_identity_steps_describe_the_whole_column()
    {
        static DatabaseSchema Schema(Column c) => new(DatabaseKind.SqlServer, [new Table("dbo.Customer", [c], new PrimaryKey("PK", ["Id"]))]);
        var b = Schema(new Column("Id", new ColumnType("bigint", GenericType.BigInt), false, "客戶編號", new Identity(1, 1)));
        var t = Schema(new Column("Id", new ColumnType("int", GenericType.Int), false));

        var item = Assert.Single(new SqlServerSqlGenerator().Generate(Items(b, t), b, t));

        Assert.Empty(item.Statements);
        Assert.Equal(
            [
                "1. 在 SSMS 對 Customer 按右鍵，選「設計」",
                "2. 選 Id，將「識別規格」改為「是」，識別值種子 1、識別值增量 1",
                "3. 將「資料類型」改為 bigint，「允許 Null」改為「否」",
                "4. 將「描述」改為：客戶編號",
                "5. 按右鍵選「產生變更指令碼」，確認內容後再儲存",
            ], item.Comments);
    }

    [Fact]
    public void Manual_items_are_kept_out_of_execution_and_written_to_their_own_files()
    {
        static DatabaseSchema Schema(Column id, params Column[] more) => new(DatabaseKind.SqlServer, [new Table("dbo.Customer", [id, .. more])]);
        var type = new ColumnType("int", GenericType.Int);
        var b = Schema(new Column("Id", type, false, "編號", new Identity(1, 1)), new Column("Email", type, true));
        var t = Schema(new Column("Id", type, false));
        // 目標是 YAML 時比對不標示，產生 SQL 時仍然分開
        var items = SchemaComparer.Compare(b, t).Where(d => d.ChildKind is not null).ToList();
        var service = new CollectionSqlService([new SqlServerSqlGenerator()], [], [], null!);

        var sql = service.Generate(DatabaseKind.SqlServer, items,
            new CompareResult(items, false, DatabaseKind.SqlServer, DatabaseKind.SqlServer, b, t));

        Assert.Equal(2, items.Count);
        Assert.Equal(
            ["001_Table_dbo.Customer_Column_Email.sql", "002_Table_dbo.Customer_Column_Id_Description.sql"],
            sql.Files(false, "").Select(f => f.Name));
        Assert.Equal(["update.sql"], sql.Files(true, "update.sql").Select(f => f.Name));
        var manual = Assert.Single(sql.ManualFiles);
        Assert.Equal("001_Table_dbo.Customer_Column_Id_IDENTITY.sql", manual.Name);
        Assert.StartsWith("-- 需手動處理：IDENTITY 不同，要在 SSMS 重建 table\n-- 1. ", manual.Content);
        Assert.DoesNotContain("識別規格", sql.Preview);
        Assert.Equal(2, sql.Statements.Count);
    }
}
