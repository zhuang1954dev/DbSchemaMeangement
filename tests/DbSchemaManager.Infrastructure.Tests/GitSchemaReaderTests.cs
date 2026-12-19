using DbSchemaManager.Application.Git;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;
using DbSchemaManager.Infrastructure.Files.Schemas;
using DbSchemaManager.Infrastructure.Git;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class GitSchemaReaderTests : IDisposable
{
    private readonly GitTestRepo _repo = new();
    private readonly GitService _git = new();
    private readonly YamlSchemaFolderStore _store = new();

    public GitSchemaReaderTests()
    {
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Test");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "test@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Test");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "test@example.com");
    }

    public void Dispose() => _repo.Dispose();

    private static DatabaseSchema Schema(params string[] columns) => new(
        DatabaseKind.SqlServer,
        Tables: [new Table("dbo.T", columns.Select(c => new Column(c, new ColumnType("int", GenericType.Int), false)).ToList())],
        Views: [new View("dbo.v", "SELECT 1\nFROM dbo.T")]);

    private string Commit(string folder, DatabaseSchema schema, string message)
    {
        _store.Write(folder, schema);
        return _git.Commit(folder, message).Hash!;
    }

    [Fact]
    public void Reads_each_version_as_it_was_committed()
    {
        var folder = _repo.Folder("schema");
        var first = Commit(folder, Schema("A"), "first");
        var second = Commit(folder, Schema("A", "B"), "second");
        var reader = new GitSchemaReader(_git, _store);

        var v1 = reader.Read(folder, first)!;
        var v2 = reader.Read(folder, second)!;

        Assert.Equal(["A"], v1.Tables[0].Columns.Select(c => c.Name));
        Assert.Equal(["A", "B"], v2.Tables[0].Columns.Select(c => c.Name));
        Assert.Equal("SELECT 1\nFROM dbo.T", v2.Views[0].Definition);
    }

    [Fact]
    public void Working_tree_changes_do_not_affect_a_past_version()
    {
        var folder = _repo.Folder("schema");
        var first = Commit(folder, Schema("A"), "first");
        _store.Write(folder, Schema("A", "B", "C"));

        var v1 = new GitSchemaReader(_git, _store).Read(folder, first)!;

        Assert.Equal(["A"], v1.Tables[0].Columns.Select(c => c.Name));
    }

    [Fact]
    public void History_lists_only_commits_that_changed_the_folder_newest_first()
    {
        var folder = _repo.Folder("schema");
        var first = Commit(folder, Schema("A"), "schema one");
        File.WriteAllText(Path.Combine(_repo.Root, "readme.txt"), "unrelated");
        GitTestRepo.Git(_repo.Root, "add", "readme.txt");
        GitTestRepo.Git(_repo.Root, "commit", "-q", "-m", "unrelated");
        var second = Commit(folder, Schema("A", "B"), "schema two");

        var history = _git.GetHistory(folder);

        Assert.Equal([second, first], history.Select(h => h.Hash));
        Assert.Equal(["schema two", "schema one"], history.Select(h => h.Subject));
        Assert.Equal("Test", history[0].Author);
    }

    [Fact]
    public void History_of_folder_outside_repository_throws()
    {
        using var plain = new GitTestRepo(init: false);

        Assert.Throws<NotInGitRepositoryException>(() => _git.GetHistory(plain.Root));
    }

    [Fact]
    public void Version_without_database_yaml_reads_as_null()
    {
        var folder = _repo.Folder("schema");
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "x");
        var hash = _git.Commit(folder, "notes").Hash!;

        Assert.Null(new GitSchemaReader(_git, _store).Read(folder, hash));
    }
}
