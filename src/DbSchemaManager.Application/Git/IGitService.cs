namespace DbSchemaManager.Application.Git;

/// <summary>YAML 資料夾不在 git repo 內。</summary>
public sealed class NotInGitRepositoryException(string folder)
    : Exception($"資料夾不在 git repo 內：{folder}");

/// <summary>git 指令執行失敗（包含電腦上找不到 git）。</summary>
public sealed class GitCommandException(string message) : Exception(message);

/// <summary><paramref name="Hash"/> 為 null 表示資料夾沒有任何異動，沒有建立 commit。</summary>
public sealed record GitCommitResult(string? Hash);

public sealed record GitCommitInfo(string Hash, string Author, DateTimeOffset Date, string Subject);

/// <summary>工具只提供 commit 與讀取歷史，不提供 pull、push、merge。</summary>
public interface IGitService
{
    bool IsInRepository(string folder);

    /// <summary>只 commit <paramref name="folder"/> 內的檔案（含新增與刪除），其他已暫存的檔案不受影響。</summary>
    /// <exception cref="NotInGitRepositoryException"/>
    /// <exception cref="GitCommandException"/>
    GitCommitResult Commit(string folder, string message);

    /// <summary>列出有修改 <paramref name="folder"/> 內檔案的 commit，新的在前。</summary>
    /// <exception cref="NotInGitRepositoryException"/>
    IReadOnlyList<GitCommitInfo> GetHistory(string folder);

    /// <summary>把 <paramref name="folder"/> 在指定 commit 時的檔案內容寫到 <paramref name="destination"/>。</summary>
    /// <exception cref="NotInGitRepositoryException"/>
    /// <exception cref="GitCommandException"/>
    void ExportVersion(string folder, string commitHash, string destination);
}
