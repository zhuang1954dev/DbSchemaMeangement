using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.Services;

public sealed record NewProjectInput(string Name, string YamlFolder);

public interface IDialogService
{
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> AskPasswordAsync(string connectionName, string initialPassword);

    Task<bool> ConfirmAsync(string title, string message);

    /// <param name="create">建立專案；失敗時回傳錯誤訊息，視窗保持開啟。</param>
    /// <returns>使用者取消時為 false。</returns>
    Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create);

    /// <param name="currentPath">已存在時作為選擇視窗的起始位置。</param>
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> PickFolderAsync(string? currentPath);

    /// <summary>用系統的檔案總管開啟資料夾。</summary>
    /// <returns>系統無法開啟時為 false。</returns>
    Task<bool> OpenFolderAsync(string path);

    /// <returns>使用者按「產生檔案」時為 true。</returns>
    Task<bool> ShowSqlFileAsync(ViewModels.SqlFileDialogViewModel dialog);

    /// <returns>使用者按「執行」時為 true。</returns>
    Task<bool> ShowExecuteAsync(ViewModels.ExecuteDialogViewModel dialog);

    /// <returns>使用者按「套用」或「套用並 Commit」時為 true。</returns>
    Task<bool> ShowYamlApplyAsync(ViewModels.YamlApplyDialogViewModel dialog);

    /// <summary>可以在另一個視窗開啟時使用，關閉後回到該視窗。</summary>
    /// <returns>使用者按「確定」時為選擇保留的物件；取消時為 null。</returns>
    Task<IReadOnlyList<SchemaObjectKey>?> AskKeepAsync(ViewModels.KeepObjectsDialogViewModel dialog);

    Task ShowSqlPreviewAsync(ViewModels.SqlPreviewDialogViewModel dialog);

    /// <returns>建立成功時為 true。</returns>
    Task<bool> ShowBaselineYamlAsync(ViewModels.BaselineYamlDialogViewModel dialog);

    /// <returns>git init 並 commit 完成時為 true。</returns>
    Task<bool> ShowGitInitAsync(ViewModels.GitInitDialogViewModel dialog);

    Task CopyAsync(string text);
}
