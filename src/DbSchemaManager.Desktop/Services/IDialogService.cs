namespace DbSchemaManager.Desktop.Services;

public sealed record NewProjectInput(string Name, string YamlFolder);

/// <param name="Password">null 時不加密。</param>
public sealed record ExportOptions(string? Password);

public interface IDialogService
{
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> AskPasswordAsync(string connectionName);

    Task<bool> ConfirmAsync(string title, string message);

    /// <param name="create">建立專案；失敗時回傳錯誤訊息，視窗保持開啟。</param>
    /// <returns>使用者取消時為 false。</returns>
    Task<bool> AskNewProjectAsync(Func<NewProjectInput, string?> create);

    /// <param name="currentPath">已存在時作為選擇視窗的起始位置。</param>
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> PickFolderAsync(string? currentPath);

    /// <param name="currentPath">已存在時作為選擇視窗的起始位置。</param>
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> PickFileAsync(string? currentPath);

    /// <summary>詢問匯出時是否加密與密碼。</summary>
    /// <returns>使用者取消時為 null。</returns>
    Task<ExportOptions?> AskExportOptionsAsync(string sourceName);

    /// <returns>使用者取消時為 null。</returns>
    Task<string?> PickSaveFileAsync(string suggestedName);
}
