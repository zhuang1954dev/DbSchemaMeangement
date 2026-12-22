using DbSchemaManager.Application.Git;

namespace DbSchemaManager.Application.Tests;

public class GitRepositoryTextTests
{
    [Fact]
    public void Folder_at_repository_root_shows_dot()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "erp"));

        Assert.Equal($"{root}（YAML：.）", GitRepositoryText.Of(root, root));
    }

    [Fact]
    public void Sub_folder_shows_relative_path()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "erp"));
        var folder = Path.Combine(root, "db", "schema");

        Assert.Equal($"{root}（YAML：{Path.Combine("db", "schema")}）", GitRepositoryText.Of(root, folder));
    }

    [Fact]
    public void Outside_repository_says_so()
    {
        Assert.Equal("YAML 資料夾不在 git repo 內", GitRepositoryText.Of(null, "/any"));
    }
}
