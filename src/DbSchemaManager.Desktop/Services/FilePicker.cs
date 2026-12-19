using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace DbSchemaManager.Desktop.Services;

public static class FilePicker
{
    /// <param name="currentPath">已存在的檔案時，以它所在的資料夾作為起始位置。</param>
    /// <returns>使用者取消時為 null。</returns>
    public static async Task<string?> PickAsync(TopLevel owner, string? currentPath)
    {
        IStorageFolder? start = null;
        var directory = string.IsNullOrWhiteSpace(currentPath) ? null : Path.GetDirectoryName(currentPath.Trim());
        if (directory is not null && Directory.Exists(directory))
        {
            start = await owner.StorageProvider.TryGetFolderFromPathAsync(directory);
        }

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "選擇匯出檔",
            AllowMultiple = false,
            SuggestedStartLocation = start,
            FileTypeFilter =
            [
                new FilePickerFileType("匯出檔（YAML）") { Patterns = ["*.yaml", "*.yml"] },
                FilePickerFileTypes.All,
            ],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    /// <returns>使用者取消時為 null。</returns>
    public static async Task<string?> PickSaveAsync(TopLevel owner, string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "匯出此來源",
            SuggestedFileName = suggestedName,
            DefaultExtension = "yaml",
            FileTypeChoices = [new FilePickerFileType("匯出檔（YAML）") { Patterns = ["*.yaml", "*.yml"] }],
        });
        return file?.TryGetLocalPath();
    }
}
