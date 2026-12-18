namespace DbSchemaManager.Desktop.Services;

public sealed record NewProjectInput(string Name, string YamlFolder);

public interface IDialogService
{
    /// <returns>使用者取消時為 null。</returns>
    Task<string?> AskPasswordAsync(string connectionName);

    Task<bool> ConfirmAsync(string title, string message);

    /// <returns>使用者取消時為 null。</returns>
    Task<NewProjectInput?> AskNewProjectAsync();
}
