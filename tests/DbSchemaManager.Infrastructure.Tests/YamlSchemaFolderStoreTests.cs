using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Git;
using DbSchemaManager.Infrastructure.Files.Schemas;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class YamlSchemaFolderStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dbschema-" + Guid.NewGuid().ToString("N"));
    private readonly YamlSchemaFolderStore _store = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static DatabaseSchema Sample() => new(
        DatabaseKind.SqlServer,
        Tables:
        [
            new Table(
                "dbo.Customer",
                [
                    new Column("Id", new ColumnType("int", GenericType.Int), false),
                    new Column("Email", new ColumnType("nvarchar", GenericType.String, Length: 100, Unicode: true), true),
                    new Column("Balance", new ColumnType("decimal", GenericType.Decimal, Precision: 18, Scale: 2), false),
                ],
                new PrimaryKey("PK_Customer", ["Id"]),
                [new TableIndex("IX_Customer_Email", ["Email"], true)],
                [new ForeignKey("FK_Customer_Region", ["Id"], "dbo.Region", ["Id"])],
                [
                    new TableConstraint("CK_Balance", ConstraintKind.Check, [], "Balance >= 0"),
                    new TableConstraint("DF_Email", ConstraintKind.Default, ["Email"], "('')"),
                    new TableConstraint("UQ_Email", ConstraintKind.Unique, ["Email"]),
                ]),
        ],
        Views: [new View("dbo.vCustomer", "CREATE VIEW dbo.vCustomer AS\nSELECT Id,\n       Email\nFROM dbo.Customer;\n")],
        Procedures: [new StoredProcedure("dbo.pGet", "CREATE PROCEDURE dbo.pGet AS\nBEGIN\n    SELECT 1;\nEND")],
        Functions: [new Function("dbo.fOne", "CREATE FUNCTION dbo.fOne() RETURNS int AS BEGIN RETURN 1 END")],
        Triggers: [new Trigger("dbo.trCustomer", "CREATE TRIGGER dbo.trCustomer ON dbo.Customer AFTER INSERT AS\n\n  SELECT 1;")],
        Types: [new UserType("dbo.Phone", "CREATE TYPE dbo.Phone FROM varchar(20) NOT NULL")]);

    private static Dictionary<string, string> Snapshot(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(folder, f), File.ReadAllText);

    [Fact]
    public void Write_then_read_returns_same_schema()
    {
        _store.Write(_root, Sample());

        var read = _store.Read(_root)!;

        Assert.Equal(DatabaseKind.SqlServer, read.Kind);
        var table = Assert.Single(read.Tables);
        Assert.Equal("dbo.Customer", table.Name);
        Assert.Equal(3, table.Columns.Count);
        Assert.Equal(new ColumnType("nvarchar", GenericType.String, Length: 100, Unicode: true), table.Columns[1].DataType);
        Assert.Equal(new ColumnType("decimal", GenericType.Decimal, Precision: 18, Scale: 2), table.Columns[2].DataType);
        Assert.True(table.Columns[1].IsNullable);
        Assert.Equal(["Id"], table.PrimaryKey!.Columns);
        Assert.True(Assert.Single(table.Indexes).IsUnique);
        Assert.Equal("dbo.Region", Assert.Single(table.ForeignKeys).ReferencedTable);
        Assert.Equal([ConstraintKind.Check, ConstraintKind.Default, ConstraintKind.Unique], table.Constraints.Select(c => c.Kind));
        Assert.Equal("Balance >= 0", table.Constraints[0].Expression);
        Assert.Equal("dbo.vCustomer", Assert.Single(read.Views).Name);
        Assert.Equal("dbo.Phone", Assert.Single(read.Types).Name);

        var other = Path.Combine(_root, "again");
        var firstSnapshot = Snapshot(_root);
        _store.Write(other, read);
        Assert.Equal(firstSnapshot.Where(p => !p.Key.StartsWith("again")).OrderBy(p => p.Key), Snapshot(other).OrderBy(p => p.Key));
    }

    [Fact]
    public void Creates_one_file_per_object_in_expected_folders()
    {
        _store.Write(_root, Sample());

        Assert.True(File.Exists(Path.Combine(_root, "database.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "tables", "dbo.Customer.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "views", "dbo.vCustomer.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "procedures", "dbo.pGet.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "functions", "dbo.fOne.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "triggers", "dbo.trCustomer.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "types", "dbo.Phone.yaml")));
    }

    [Fact]
    public void Relative_path_matches_written_file()
    {
        _store.Write(_root, Sample());

        var path = _store.RelativePaths(SchemaObjectKind.View, ["dbo.vCustomer"])["dbo.vCustomer"];

        Assert.Equal("views/dbo.vCustomer.yaml", path);
        Assert.True(File.Exists(Path.Combine(_root, path)));
    }

    [Fact]
    public void Removed_objects_have_their_yaml_files_deleted()
    {
        _store.Write(_root, Sample());

        _store.Write(_root, new DatabaseSchema(DatabaseKind.SqlServer, Tables: [new Table("dbo.Other", [])]));

        Assert.False(File.Exists(Path.Combine(_root, "tables", "dbo.Customer.yaml")));
        Assert.True(File.Exists(Path.Combine(_root, "tables", "dbo.Other.yaml")));
        Assert.False(Directory.Exists(Path.Combine(_root, "views")));
        Assert.Empty(_store.Read(_root)!.Views);
    }

    [Fact]
    public void Definition_is_stored_as_multiline_text()
    {
        _store.Write(_root, Sample());

        var text = File.ReadAllText(Path.Combine(_root, "views", "dbo.vCustomer.yaml"));

        Assert.Contains("CREATE VIEW dbo.vCustomer AS\n", text.Replace("\r\n", "\n"));
        Assert.Contains("SELECT Id,", text);
        Assert.Equal(
            "CREATE VIEW dbo.vCustomer AS\nSELECT Id,\n       Email\nFROM dbo.Customer;\n",
            _store.Read(_root)!.Views[0].Definition);
    }

    [Theory]
    [InlineData("  indented first line\nSELECT 1")]
    [InlineData("line with trailing space \nnext")]
    [InlineData("crlf\r\nline")]
    [InlineData("\n\nleading blank lines\n\n")]
    [InlineData("quote: \"x\" # not comment\n- item\n'single'")]
    public void Awkward_definitions_round_trip_exactly(string definition)
    {
        _store.Write(_root, new DatabaseSchema(DatabaseKind.Oracle, Functions: [new Function("F", definition)]));

        Assert.Equal(definition, _store.Read(_root)!.Functions[0].Definition);
    }

    [Fact]
    public void Object_names_with_invalid_file_characters_round_trip()
    {
        _store.Write(_root, new DatabaseSchema(DatabaseKind.PostgreSql, Tables: [new Table("a/b:c", [])]));

        Assert.Equal("a/b:c", Assert.Single(_store.Read(_root)!.Tables).Name);
    }

    [Fact]
    public void Object_names_differing_only_in_case_round_trip()
    {
        _store.Write(_root, new DatabaseSchema(DatabaseKind.Oracle, Tables: [new Table("Orders", []), new Table("ORDERS", [])]));

        Assert.Equal(["ORDERS", "Orders"], _store.Read(_root)!.Tables.Select(t => t.Name).Order(StringComparer.Ordinal));
    }

    private static DatabaseSchema Tables(params string[] names) =>
        new(DatabaseKind.Oracle, Tables: names.Select(n => new Table(n, [])).ToList());

    private string[] TableFiles() =>
        Directory.GetFiles(Path.Combine(_root, "tables")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void Object_names_differing_only_in_case_get_numbered_files()
    {
        _store.Write(_root, Tables("Orders", "ORDERS", "orders", "Orders%2"));

        Assert.Equal(["ORDERS.yaml", "Orders%2.yaml", "Orders%252.yaml", "orders%3.yaml"], TableFiles());
        Assert.Equal(4, _store.Read(_root)!.Tables.Count);
    }

    [Fact]
    public void Changing_only_the_case_of_a_name_replaces_the_file()
    {
        _store.Write(_root, Tables("Orders"));
        _store.Write(_root, Tables("ORDERS"));

        Assert.Equal(["ORDERS.yaml"], TableFiles());
        Assert.Equal("ORDERS", Assert.Single(_store.Read(_root)!.Tables).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Plan_lists_files_renamed_by_an_added_object(bool renamedObjectAlsoChanges)
    {
        _store.Write(_root, Tables("Orders"));
        var t = Tables("Orders");
        var orders = new Table("Orders", renamedObjectAlsoChanges ? [new Column("Id", new ColumnType("DATE", GenericType.DateTime), false)] : []);
        var b = new DatabaseSchema(DatabaseKind.Oracle, Tables: [orders, new Table("ORDERS", [])]);
        var diffs = SchemaComparer.Compare(b, t);
        var compare = new CompareResult(diffs, false, DatabaseKind.Oracle, DatabaseKind.Oracle, b, t);
        var service = new YamlApplyService(_store, new GitService());

        var plan = service.Plan(_root, diffs, compare);
        service.Apply(plan);

        Assert.Equal(
            [("tables/ORDERS.yaml", FileChangeKind.Added), ("tables/Orders.yaml", FileChangeKind.Deleted), ("tables/Orders%2.yaml", FileChangeKind.Added)],
            plan.Files.Select(f => (f.Path, f.Kind)));
        Assert.Equal(["ORDERS.yaml", "Orders%2.yaml"], TableFiles());
    }

    private static DatabaseSchema WithDescription(string? description) => new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.T", [new Column("Email", new ColumnType("int", GenericType.Int), false, description)])]);

    [Theory]
    [InlineData("客戶電子郵件")]
    [InlineData("第一行\n第二行")]
    [InlineData("第一行\r\n第二行")]
    [InlineData("\n  縮排開頭\n\n結尾換行\n")]
    [InlineData("狀態: 0 # 停用")]
    [InlineData(" 前後空白 ")]
    [InlineData("null")]
    [InlineData("~")]
    [InlineData("123")]
    [InlineData("it's \"quoted\"")]
    public void Column_description_round_trips(string description)
    {
        _store.Write(_root, WithDescription(description));

        Assert.Equal(description, _store.Read(_root)!.Tables.Single().Columns.Single().Description);
    }

    [Fact]
    public void Column_description_is_written_only_when_present()
    {
        _store.Write(_root, WithDescription("客戶電子郵件"));
        Assert.Contains("description: 客戶電子郵件", Snapshot(_root)[Path.Combine("tables", "dbo.T.yaml")]);

        _store.Write(_root, WithDescription(null));
        Assert.DoesNotContain("description", Snapshot(_root)[Path.Combine("tables", "dbo.T.yaml")]);
    }

    [Fact]
    public void Yaml_contains_no_connection_information()
    {
        _store.Write(_root, Sample());

        var all = string.Join("\n", Snapshot(_root).Values).ToLowerInvariant();

        Assert.DoesNotContain("password", all);
        Assert.DoesNotContain("host", all);
        Assert.DoesNotContain("server=", all);
    }

    [Fact]
    public void Read_returns_null_for_folder_without_database_yaml()
    {
        Directory.CreateDirectory(_root);

        Assert.Null(_store.Read(_root));
        Assert.Null(_store.Read(Path.Combine(_root, "missing")));
    }
}
