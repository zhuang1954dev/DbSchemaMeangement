namespace DbSchemaManager.Application.Git;

/// <summary>YAML 資料夾不在 git repo 內。</summary>
public sealed class NotInGitRepositoryException(string folder)
    : Exception($"資料夾不在 git repo 內：{folder}");

/// <summary>git 指令執行失敗（包含電腦上找不到 git）。</summary>
public sealed class GitCommandException(string message) : Exception(message);

/// <summary><paramref name="Hash"/> 為 null 表示資料夾沒有任何異動，沒有建立 commit。</summary>
public sealed record GitCommitResult(string? Hash);

/// <summary>工具只提供 commit，不提供 pull、push、merge。</summary>
public interface IGitService
{
    bool IsInRepository(string folder);

    /// <summary>資料夾所在 git repo 的根目錄；不在 git repo 內時為 null。</summary>
    string? RepositoryRoot(string folder);

    /// <summary>只 commit <paramref name="folder"/> 內的檔案（含新增與刪除），其他已暫存的檔案不受影響。</summary>
    /// <exception cref="NotInGitRepositoryException"/>
    /// <exception cref="GitCommandException"/>
    GitCommitResult Commit(string folder, string message);

    /// <summary>在 <paramref name="folder"/> 執行 <c>git init</c>，並 commit 資料夾內所有檔案。</summary>
    /// <exception cref="InvalidOperationException">資料夾已經在 git repo 內。</exception>
    /// <exception cref="GitCommandException"/>
    GitCommitResult InitAndCommit(string folder, string message);
}

public static class GitRepositoryText
{
    public const string NotInRepository = "YAML 資料夾不在 git repo 內";

    /// <summary>專案設定頁「Git Repository」顯示的文字，例如「D:\Projects\ERP\Schema（YAML：.）」。</summary>
    public static string Of(string? repositoryRoot, string yamlFolder) =>
        repositoryRoot is null
            ? NotInRepository
            : $"{repositoryRoot}（YAML：{Path.GetRelativePath(repositoryRoot, Path.GetFullPath(yamlFolder))}）";
}
