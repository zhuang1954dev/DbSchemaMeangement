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

    private static readonly SchemaDifference Gone =
        new(SchemaObjectKind.Table, "dbo.Gone", null, null, DifferenceKind.Removed, Restriction: DifferenceRestriction.UnsupportedDrop);

    private static readonly SchemaDifference Manual =
        new(SchemaObjectKind.Table, "dbo.Customer", SchemaChildKind.Column, "Geo", DifferenceKind.Added, Restriction: DifferenceRestriction.ManualHandling);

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

        Assert.Equal(["001_dbo.Customer_Email.sql", "002_dbo.OrderHistory.sql", "003_dbo.vOld.sql"], names);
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

        Assert.Equal([Path.Combine("out", "001_dbo.Customer_Email.sql"), Path.Combine("out", "002_dbo.OrderHistory.sql")], paths);
        Assert.Equal(paths, writer.Written.Select(w => w.Path));
    }

    [Fact]
    public void Warnings_cover_precision_drop_non_transactional_and_items_not_collected()
    {
        var service = Service().Service;
        var all = new DiffSelection([Email, OldView, FullText, Gone, Manual]);
        var sql = service.Generate(DatabaseKind.SqlServer, [Email, OldView, FullText], Compare);

        var warnings = CollectionSqlService.Warnings(sql, all.Items);

        Assert.Collection(warnings,
            w => Assert.Equal(("注意：時間精度可能改變。請確認基準與目標資料庫的時間型別精度。", false), (w.Text, w.IsSevere)),
            w => Assert.Equal(("包含 DROP 語句：dbo.vOld。", true), (w.Text, w.IsSevere)),
            w =>
            {
                Assert.True(w.IsSevere);
                Assert.EndsWith("請移出清單後改用「產生 SQL 檔案」手動執行：dbo.Product.FT_Product。", w.Text);
            },
            w => Assert.StartsWith("有 1 個刪除 table 或 column 的差異未收集", w.Text),
            w => Assert.Equal("有 1 個需手動處理的項目未收集：dbo.Customer.Geo。", w.Text));
    }

    [Fact]
    public void No_warnings_for_a_plain_list()
    {
        var service = Service().Service;
        var sql = service.Generate(DatabaseKind.SqlServer, [History], Compare);

        Assert.Empty(CollectionSqlService.Warnings(sql, new DiffSelection([History]).Items));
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
