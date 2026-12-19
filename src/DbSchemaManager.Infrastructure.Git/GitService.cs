using DbSchemaManager.Application.Git;

namespace DbSchemaManager.Infrastructure.Git;

public sealed class GitService : IGitService
{
    public bool IsInRepository(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return false;
        }

        try
        {
            return GitCli.Run(folder, "rev-parse", "--is-inside-work-tree") == "true";
        }
        catch (GitCommandException)
        {
            return false;
        }
    }

    public GitCommitResult Commit(string folder, string message)
    {
        EnsureInRepository(folder);

        // 先暫存資料夾內的新增、修改、刪除；再以路徑限定 commit，不帶入資料夾外已暫存的檔案
        GitCli.Run(folder, "add", "-A", "--", ".");
        if (GitCli.Run(folder, "status", "--porcelain", "--", ".") == "")
        {
            return new GitCommitResult(null);
        }

        GitCli.Run(folder, "commit", "-m", message, "--", ".");
        return new GitCommitResult(GitCli.Run(folder, "rev-parse", "HEAD"));
    }

    public IReadOnlyList<GitCommitInfo> GetHistory(string folder)
    {
        EnsureInRepository(folder);
        var output = GitCli.Run(folder, "log", "--format=%H%x1f%an%x1f%aI%x1f%s%x1e", "--", ".");
        return output.Split('\u001e', StringSplitOptions.RemoveEmptyEntries)
            .Select(record => record.Trim('\n', '\r').Split('\u001f'))
            .Select(f => new GitCommitInfo(f[0], f[1], DateTimeOffset.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture), f[3]))
            .ToList();
    }

    public void ExportVersion(string folder, string commitHash, string destination)
    {
        EnsureInRepository(folder);
        var names = GitCli.Run(folder, "ls-tree", "-r", "-z", "--name-only", commitHash, "--", ".")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in names)
        {
            var target = Path.Combine(destination, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, GitCli.RunBytes(folder, "show", $"{commitHash}:./{name}"));
        }
    }

    private void EnsureInRepository(string folder)
    {
        if (!IsInRepository(folder))
        {
            throw new NotInGitRepositoryException(folder);
        }
    }
}
