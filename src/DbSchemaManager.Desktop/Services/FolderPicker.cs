using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace DbSchemaManager.Desktop.Services;

public static class FolderPicker
{
    /// <param name="currentPath">已存在時作為起始位置；空白或不存在時使用系統預設位置。</param>
    /// <returns>使用者取消時為 null。</returns>
    public static async Task<string?> PickAsync(TopLevel owner, string? currentPath)
    {
        IStorageFolder? start = null;
        if (!string.IsNullOrWhiteSpace(currentPath) && Directory.Exists(currentPath.Trim()))
        {
            start = await owner.StorageProvider.TryGetFolderFromPathAsync(currentPath.Trim());
        }

        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "選擇 YAML 資料夾",
            AllowMultiple = false,
            SuggestedStartLocation = start,
        });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
