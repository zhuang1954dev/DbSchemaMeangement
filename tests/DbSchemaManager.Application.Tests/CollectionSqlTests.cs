using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public class CollectionSqlTests
{
    private static readonly SchemaDifference Email =
        new(SchemaObjectKind.Table, "dbo.Customer", SchemaChildKind.Column, "Email", DifferenceKind.Added);

    private static readonly SchemaDifference History =
        new(SchemaObjectKind.Table, "dbo.OrderHistory", null, null, DifferenceKind.Added);

    private static readonly SchemaDifference OldView =
        new(SchemaObjectKind.View, "dbo.vOld", SchemaChildKind.Definition, null, DifferenceKind.Removed);

    private static readonly SchemaDifference FullText =
        new(SchemaObjectKind.Table, "dbo.Product", SchemaChildKind.Index, "FT_Product", DifferenceKind.Added);

    private sealed class FakeGenerator : ISqlGenerator
    {
        public DatabaseKind Kind => DatabaseKind.SqlServer;

        public IReadOnlyList<ItemSql> Generate(
            IReadOnlyList<SchemaDifference> items, DatabaseSchema baseSchema, DatabaseSchema targetSchema) =>
            items.Select(d => d == FullText
                ? new ItemSql(d, [new SqlStatement("CREATE FULLTEXT INDEX", false)], [])
                : d.ObjectName == "dbo.Customer" && d.ChildName == "Email"
                    ? new ItemSql(d, [new SqlStatement("ALTER TABLE dbo.Customer ADD Email")], ["Email 的時間精度可能改變"])
                    : new ItemSql(d, [new SqlStatement($"-- {d.ObjectName}")], [])).ToList();

        public string Script(IEnumerable<SqlStatement> statements) =>
            string.Concat(statements.Select(s => s.Text + "\nGO\n"));
    }

    private sealed class Writer : ISqlFileWriter
    {
        public List<(string Path, string Content)> Written { get; } = [];

        public void Write(string path, string content) => Written.Add((path, content));
    }

    private static readonly CompareResult Compare = new([], false, DatabaseKind.SqlServer, DatabaseKind.SqlServer);

    private static (CollectionSqlService Service, Writer Writer) Service()
    {
        var writer = new Writer();
        return (new CollectionSqlService([new FakeGenerator()], [], [], writer), writer);
    }

    [Fact]
    public void Preview_has_one_section_per_item_in_list_order()
    {
        var sql = Service().Service.Generate(DatabaseKind.SqlServer, [History, Email], Compare);

        Assert.Equal(
            "-- dbo.OrderHistory\n-- dbo.OrderHistory\nGO\n\n-- dbo.Customer.Email\nALTER TABLE dbo.Customer ADD Email\nGO\n",
            sql.Preview);
    }

    [Fact]
    public void Files_one_per_item_are_prefixed_with_list_order()
    {
        var sql = Service().Service.Generate(DatabaseKind.SqlServer, [Email, History, OldView], Compare);

        var names = sql.Files(false, "update.sql").Select(f => f.Name);

        Assert.Equal(["001_Table_dbo.Customer_Column_Email.sql", "002_Table_dbo.OrderHistory.sql", "003_View_dbo.vOld.sql"], names);
    }

    [Fact]
    public void Single_file_holds_the_whole_preview()
    {
        var sql = Service().Service.Generate(DatabaseKind.SqlServer, [Email, History], Compare);

        var file = Assert.Single(sql.Files(true, "update_20261221.sql"));

        Assert.Equal("update_20261221.sql", file.Name);
        Assert.Equal(sql.Preview, file.Content);
    }

    [Fact]
    public void Save_writes_each_file_into_the_folder()
    {
        var (service, writer) = Service();
        var sql = service.Generate(DatabaseKind.SqlServer, [Email, History], Compare);

        var paths = service.Save(sql.Files(false, "x.sql"), "out");

        Assert.Equal([Path.Combine("out", "001_Table_dbo.Customer_Column_Email.sql"), Path.Combine("out", "002_Table_dbo.OrderHistory.sql")], paths);
        Assert.Equal(paths, writer.Written.Select(w => w.Path));
    }

    [Fact]
    public void Warnings_group_reasons_by_object_in_list_order()
    {
        var service = Service().Service;
        var sql = service.Generate(DatabaseKind.SqlServer, [Email, OldView, FullText], Compare);

        var warnings = CollectionSqlService.Warnings(sql.Items);

        Assert.Collection(warnings,
            g =>
            {
                Assert.Equal("dbo.Customer", g.ObjectName);
                Assert.False(g.IsSevere);
                Assert.Equal([("Email：時間精度可能改變", false)], g.Reasons.Select(r => (r.Text, r.IsSevere)));
            },
            g =>
            {
                Assert.Equal("dbo.vOld", g.ObjectName);
                Assert.True(g.IsSevere);
                Assert.Equal([("包含 DROP 語句", true)], g.Reasons.Select(r => (r.Text, r.IsSevere)));
            },
            g =>
            {
                Assert.Equal("dbo.Product", g.ObjectName);
                Assert.True(g.IsSevere);
                Assert.Equal(
                    [("FT_Product：不能在交易中執行，無法「執行更新」到 SQL Server / PostgreSQL，請移出清單後改用「產生 SQL 檔案」", true)],
                    g.Reasons.Select(r => (r.Text, r.IsSevere)));
            });
    }

    [Fact]
    public void Reasons_of_the_same_object_share_one_block_and_make_it_red()
    {
        var removedIndex = new SchemaDifference(SchemaObjectKind.Table, "dbo.Customer", SchemaChildKind.Index, "IX_Old", DifferenceKind.Removed);
        var sql = Service().Service.Generate(DatabaseKind.SqlServer, [Email, History, removedIndex], Compare);

        var group = Assert.Single(CollectionSqlService.Warnings(sql.Items));

        Assert.Equal("dbo.Customer", group.ObjectName);
        Assert.True(group.IsSevere);
        Assert.Equal(["Email：時間精度可能改變", "IX_Old：包含 DROP 語句"], group.Reasons.Select(r => r.Text));
    }

    [Theory]
    [InlineData("MINVALUE 1 MAXVALUE 99999 INCREMENT BY 1 CACHE 20", "1")]
    [InlineData("MINVALUE -50 MAXVALUE 99999 INCREMENT BY 10 NOCACHE", "-50")]
    [InlineData("MINVALUE 1 MAXVALUE 100 INCREMENT BY -1 NOCACHE", "100")]
    public void Added_sequence_warns_about_its_first_number(string options, string start)
    {
        var d = new SchemaDifference(SchemaObjectKind.Sequence, "SEQ_ORDER", SchemaChildKind.Definition, null,
            DifferenceKind.Added, $"CREATE SEQUENCE \"SEQ_ORDER\" {options}");

        var group = Assert.Single(CollectionSqlService.Warnings([new ItemSql(d, [], [])]));

        Assert.Equal(("SEQ_ORDER", false), (group.ObjectName, group.IsSevere));
        Assert.Equal([$"sequence 從 {start} 開始，目標已有資料時請先調整"], group.Reasons.Select(r => r.Text));
    }

    [Theory]
    [InlineData(CollectionSqlService.RebuiltWithType + "dbo.P1、dbo.F1")]
    [InlineData(CollectionSqlService.UnknownTypeUsers)]
    public void Modified_type_warns_about_its_users(string warning)
    {
        var d = new SchemaDifference(SchemaObjectKind.Type, "dbo.Phone", SchemaChildKind.Definition, null, DifferenceKind.Modified);

        var group = Assert.Single(CollectionSqlService.Warnings([new ItemSql(d, [], [warning])]));

        Assert.Equal(("dbo.Phone", false), (group.ObjectName, group.IsSevere));
        Assert.Equal([warning], group.Reasons.Select(r => r.Text));
    }

    [Fact]
    public void No_warnings_for_a_plain_list()
    {
        var service = Service().Service;
        var sql = service.Generate(DatabaseKind.SqlServer, [History], Compare);

        Assert.Empty(CollectionSqlService.Warnings(sql.Items));
    }

    [Fact]
    public void Execution_mode_follows_the_registered_executor()
    {
        var service = new CollectionSqlService([new FakeGenerator()], [], [], new Writer());

        Assert.True(service.CanGenerate(DatabaseKind.SqlServer));
        Assert.False(service.CanGenerate(DatabaseKind.Oracle));
        Assert.False(service.CanExecute(DatabaseKind.SqlServer));
        Assert.Equal([DatabaseKind.SqlServer], service.GeneratorKinds);
    }

    [Fact]
    public void Restore_text_uses_the_generator_script_format()
    {
        var sql = Service().Service.Generate(DatabaseKind.SqlServer, [History], Compare);

        Assert.Equal("DROP TABLE a\nGO\nDROP TABLE b\nGO\n", sql.RestoreText(["DROP TABLE a", "DROP TABLE b"]));
    }
}
