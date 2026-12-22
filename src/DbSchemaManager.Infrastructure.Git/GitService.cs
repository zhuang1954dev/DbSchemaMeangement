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

    public string? RepositoryRoot(string folder)
    {
        if (!IsInRepository(folder))
        {
            return null;
        }

        return Path.GetFullPath(GitCli.Run(folder, "rev-parse", "--show-toplevel"));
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

    public GitCommitResult InitAndCommit(string folder, string message)
    {
        if (IsInRepository(folder))
        {
            throw new InvalidOperationException($"資料夾已經在 git repo 內：{folder}");
        }

        GitCli.Run(folder, "init");
        return Commit(folder, message);
    }

    private void EnsureInRepository(string folder)
    {
        if (!IsInRepository(folder))
        {
            throw new NotInGitRepositoryException(folder);
        }
    }
}
