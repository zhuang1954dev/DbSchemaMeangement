using DbSchemaManager.Application.Git;
using DbSchemaManager.Infrastructure.Git;

namespace DbSchemaManager.Infrastructure.Tests;

public sealed class GitServiceCommitTests : IDisposable
{
    private readonly GitTestRepo _repo = new();
    private readonly GitService _git = new();

    public GitServiceCommitTests()
    {
        // commit 時需要作者資訊；測試環境不一定有全域設定
        Environment.SetEnvironmentVariable("GIT_AUTHOR_NAME", "Test");
        Environment.SetEnvironmentVariable("GIT_AUTHOR_EMAIL", "test@example.com");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_NAME", "Test");
        Environment.SetEnvironmentVariable("GIT_COMMITTER_EMAIL", "test@example.com");
    }

    public void Dispose() => _repo.Dispose();

    [Fact]
    public void Repository_root_is_found_from_sub_folder()
    {
        var folder = _repo.Folder("schema");

        Assert.Equal(Path.GetFullPath(_repo.Root), _git.RepositoryRoot(folder));
    }

    [Fact]
    public void Repository_root_is_null_outside_repository()
    {
        using var outside = new GitTestRepo(init: false);

        Assert.Null(_git.RepositoryRoot(outside.Folder("schema")));
    }

    [Fact]
    public void Commit_includes_only_files_in_the_folder()
    {
        var folder = _repo.Folder("schema");
        File.WriteAllText(Path.Combine(folder, "database.yaml"), "dbKind: sqlServer\n");
        Directory.CreateDirectory(Path.Combine(folder, "tables"));
        File.WriteAllText(Path.Combine(folder, "tables", "dbo.A.yaml"), "name: dbo.A\n");
        File.WriteAllText(Path.Combine(_repo.Root, "other.txt"), "not part of the commit");
        GitTestRepo.Git(_repo.Root, "add", "other.txt");

        var result = _git.Commit(folder, "feat: schema");

        Assert.NotNull(result.Hash);
        var files = GitTestRepo.Git(_repo.Root, "show", "--name-only", "--format=", "HEAD").Split('\n');
        Assert.Equal(["schema/database.yaml", "schema/tables/dbo.A.yaml"], files.OrderBy(f => f));
        Assert.Equal("feat: schema", GitTestRepo.Git(_repo.Root, "log", "-1", "--format=%s"));
        Assert.Equal("A  other.txt", GitTestRepo.Git(_repo.Root, "status", "--porcelain"));
    }

    [Fact]
    public void Commit_records_modified_and_deleted_files()
    {
        var folder = _repo.Folder("schema");
        var a = Path.Combine(folder, "a.yaml");
        var b = Path.Combine(folder, "b.yaml");
        File.WriteAllText(a, "1");
        File.WriteAllText(b, "1");
        _git.Commit(folder, "first");

        File.WriteAllText(a, "2");
        File.Delete(b);
        _git.Commit(folder, "second");

        var changes = GitTestRepo.Git(_repo.Root, "show", "--name-status", "--format=", "HEAD").Split('\n').OrderBy(l => l);
        Assert.Equal(["D\tschema/b.yaml", "M\tschema/a.yaml"], changes);
    }

    [Fact]
    public void Commit_without_changes_creates_no_commit()
    {
        var folder = _repo.Folder("schema");
        File.WriteAllText(Path.Combine(folder, "a.yaml"), "1");
        _git.Commit(folder, "first");

        var result = _git.Commit(folder, "second");

        Assert.Null(result.Hash);
        Assert.Equal("1", GitTestRepo.Git(_repo.Root, "rev-list", "--count", "HEAD"));
    }

    [Fact]
    public void Folder_outside_a_repository_throws_identifiable_error_and_creates_no_commit()
    {
        using var plain = new GitTestRepo(init: false);
        File.WriteAllText(Path.Combine(plain.Root, "a.yaml"), "1");

        Assert.False(_git.IsInRepository(plain.Root));
        Assert.Throws<NotInGitRepositoryException>(() => _git.Commit(plain.Root, "x"));
        Assert.False(Directory.Exists(Path.Combine(plain.Root, ".git")));
    }

    [Fact]
    public void Missing_folder_is_not_in_repository()
    {
        Assert.False(_git.IsInRepository(Path.Combine(_repo.Root, "missing")));
    }

    [Fact]
    public void Init_and_commit_creates_repository_in_the_folder_with_all_files()
    {
        using var plain = new GitTestRepo(init: false);
        var folder = plain.Folder("schema");
        File.WriteAllText(Path.Combine(folder, "database.yaml"), "dbKind: sqlServer\n");
        Directory.CreateDirectory(Path.Combine(folder, "tables"));
        File.WriteAllText(Path.Combine(folder, "tables", "dbo.A.yaml"), "name: dbo.A\n");

        var result = _git.InitAndCommit(folder, "建立 schema YAML");

        Assert.NotNull(result.Hash);
        Assert.Equal(Path.GetFullPath(folder), _git.RepositoryRoot(folder));
        Assert.Equal("建立 schema YAML", GitTestRepo.Git(folder, "log", "-1", "--format=%s"));
        Assert.Equal(
            ["database.yaml", "tables/dbo.A.yaml"],
            GitTestRepo.Git(folder, "ls-files").Split('\n').Order());
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Multi_line_message_is_committed_completely(string newLine)
    {
        var folder = _repo.Folder("schema");
        File.WriteAllText(Path.Combine(folder, "database.yaml"), "a");

        _git.Commit(folder, $"更新 schema{newLine}{newLine}# 第一點{newLine}第二點");

        Assert.Equal("更新 schema\n\n# 第一點\n第二點", GitTestRepo.Git(folder, "log", "-1", "--format=%B").Trim());
    }

    [Fact]
    public void Init_and_commit_inside_a_repository_throws()
    {
        var folder = _repo.Folder("schema");

        Assert.Throws<InvalidOperationException>(() => _git.InitAndCommit(folder, "x"));
        Assert.False(Directory.Exists(Path.Combine(folder, ".git")));
    }
}
