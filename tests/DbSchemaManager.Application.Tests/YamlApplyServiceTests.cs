using DbSchemaManager.Application.Collections;
using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Git;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Tests;

public sealed class YamlApplyServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("dbsm-apply-").FullName;

    private sealed class Folders : ISchemaFolderStore
    {
        public Dictionary<string, DatabaseSchema> Schemas { get; } = [];

        public void Write(string folder, DatabaseSchema schema) => Schemas[folder] = schema;

        public DatabaseSchema? Read(string folder) => Schemas.GetValueOrDefault(folder);

        public string RelativePath(SchemaObjectKind kind, string name) => $"{kind.ToString().ToLowerInvariant()}s/{name}.yaml";
    }

    private sealed class Git(bool inRepository) : IGitService
    {
        public List<string> Commits { get; } = [];

        public bool IsInRepository(string folder) => inRepository;

        public string? RepositoryRoot(string folder) => inRepository ? Path.GetDirectoryName(folder) : null;

        public GitCommitResult Commit(string folder, string message)
        {
            Commits.Add(message);
            return new GitCommitResult("abc1234");
        }

        public GitCommitResult InitAndCommit(string folder, string message) => throw new NotSupportedException();
    }

    private static Column Col(string name) => new(name, new ColumnType("int", GenericType.Int), false);

    private static readonly DatabaseSchema Base = new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.Customer", [Col("Id"), Col("Email")]), new Table("dbo.OrderHistory", [Col("Id")])],
        Views: [new View("dbo.vNew", "CREATE VIEW dbo.vNew AS SELECT 1")]);

    private static readonly DatabaseSchema Target = new(DatabaseKind.SqlServer,
        Tables: [new Table("dbo.Customer", [Col("Id")])],
        Procedures: [new StoredProcedure("dbo.pOld", "CREATE PROCEDURE dbo.pOld AS SELECT 1")]);

    private static readonly CompareResult Compare =
        new(SchemaComparer.Compare(Base, Target), false, DatabaseKind.SqlServer, DatabaseKind.SqlServer, Base, Target);

    private static IReadOnlyList<SchemaDifference> Items =>
        Compare.Differences.Where(d => !(d.ChildKind is null && d.Kind == DifferenceKind.Modified)).ToList();

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void Plan_lists_each_object_file_once_with_its_change()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = Target;
        var service = new YamlApplyService(folders, new Git(true));

        var plan = service.Plan(_folder, Items, Compare);

        Assert.Null(plan.Error);
        Assert.Equal(
            [
                new FileChange("tables/dbo.Customer.yaml", FileChangeKind.Modified),
                new FileChange("tables/dbo.OrderHistory.yaml", FileChangeKind.Added),
                new FileChange("views/dbo.vNew.yaml", FileChangeKind.Added),
                new FileChange("procedures/dbo.pOld.yaml", FileChangeKind.Deleted),
            ],
            plan.Files);
    }

    [Fact]
    public void Apply_writes_the_target_with_collected_items_from_the_base()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = Target;
        var service = new YamlApplyService(folders, new Git(true));

        service.Apply(service.Plan(_folder, Items, Compare));

        Assert.Empty(SchemaComparer.Compare(Base, folders.Schemas[_folder]));
    }

    [Fact]
    public void Empty_folder_is_treated_as_an_empty_schema_of_the_base_kind()
    {
        var folders = new Folders();
        var service = new YamlApplyService(folders, new Git(true));
        var history = Items.Single(d => d.ObjectName == "dbo.OrderHistory");

        var plan = service.Plan(_folder, [history], Compare);
        service.Apply(plan);

        Assert.Equal([new FileChange("tables/dbo.OrderHistory.yaml", FileChangeKind.Added)], plan.Files);
        Assert.Equal(DatabaseKind.SqlServer, folders.Schemas[_folder].Kind);
        Assert.Equal(["dbo.OrderHistory"], folders.Schemas[_folder].Tables.Select(t => t.Name));
    }

    [Fact]
    public void Objects_already_matching_the_base_are_not_listed()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = Base;
        var service = new YamlApplyService(folders, new Git(true));

        var plan = service.Plan(_folder, Items, Compare);

        Assert.Null(plan.Error);
        Assert.Empty(plan.Files);
    }

    private static (YamlApplyService Service, Folders Folders, CompareResult Compare) CaseSetup(string folder)
    {
        var b = new DatabaseSchema(DatabaseKind.Oracle, Tables: [new Table("ORDERS", [Col("ID")])]);
        var t = new DatabaseSchema(DatabaseKind.Oracle);
        var folders = new Folders();
        folders.Schemas[folder] = new DatabaseSchema(DatabaseKind.Oracle, Tables: [new Table("Orders", [])]);
        return (new YamlApplyService(folders, new Git(true)), folders,
            new CompareResult(SchemaComparer.Compare(b, t), false, b.Kind, t.Kind, b, t));
    }

    [Fact]
    public void Names_differing_only_in_case_wait_for_a_choice()
    {
        var (service, _, compare) = CaseSetup(_folder);

        var plan = service.Plan(_folder, compare.Differences, compare);

        Assert.Empty(plan.Files);
        var conflict = Assert.Single(plan.Conflicts);
        Assert.Equal(["ORDERS", "Orders"], conflict.Names);
        Assert.Equal(["tables/ORDERS.yaml", "tables/Orders.yaml"], service.Paths(conflict));
        Assert.Equal([new SchemaObjectKey(SchemaObjectKind.Table, "ORDERS")], plan.Collected);
    }

    [Fact]
    public void Keeping_the_collected_object_replaces_the_existing_file()
    {
        var (service, folders, compare) = CaseSetup(_folder);

        var plan = service.Plan(_folder, compare.Differences, compare, [new(SchemaObjectKind.Table, "ORDERS")]);
        service.Apply(plan);

        Assert.Empty(plan.Conflicts);
        Assert.Equal(
            [new FileChange("tables/ORDERS.yaml", FileChangeKind.Added), new FileChange("tables/Orders.yaml", FileChangeKind.Deleted)],
            plan.Files);
        Assert.Equal(["ORDERS"], folders.Schemas[_folder].Tables.Select(t => t.Name));
    }

    [Fact]
    public void Keeping_the_existing_object_changes_nothing()
    {
        var (service, folders, compare) = CaseSetup(_folder);

        var plan = service.Plan(_folder, compare.Differences, compare, [new(SchemaObjectKind.Table, "Orders")]);
        service.Apply(plan);

        Assert.Empty(plan.Conflicts);
        Assert.Empty(plan.Files);
        Assert.Equal(["Orders"], folders.Schemas[_folder].Tables.Select(t => t.Name));
    }

    [Fact]
    public void Folder_of_another_database_kind_cannot_be_applied()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = new DatabaseSchema(DatabaseKind.Oracle);
        var service = new YamlApplyService(folders, new Git(true));

        var plan = service.Plan(_folder, Items, Compare);

        Assert.Equal("YAML 資料夾的資料庫種類（Oracle）與基準（SqlServer）不同，不能套用", plan.Error);
        Assert.Throws<InvalidOperationException>(() => service.Apply(plan));
    }

    [Fact]
    public void Commit_applies_then_commits_the_folder()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = Target;
        var git = new Git(true);
        var service = new YamlApplyService(folders, git);

        var result = service.ApplyAndCommit(service.Plan(_folder, Items, Compare), "依比對結果更新 schema");

        Assert.Equal("abc1234", result.Hash);
        Assert.Equal(["依比對結果更新 schema"], git.Commits);
        Assert.Empty(SchemaComparer.Compare(Base, folders.Schemas[_folder]));
    }

    [Fact]
    public void Commit_outside_a_repository_writes_nothing()
    {
        var folders = new Folders();
        folders.Schemas[_folder] = Target;
        var service = new YamlApplyService(folders, new Git(false));

        Assert.Throws<NotInGitRepositoryException>(() => service.ApplyAndCommit(service.Plan(_folder, Items, Compare), "m"));
        Assert.Same(Target, folders.Schemas[_folder]);
        Assert.Null(service.RepositoryRoot(_folder));
    }
}
