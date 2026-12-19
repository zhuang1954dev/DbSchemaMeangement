using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace DbSchemaManager.Desktop.Services;

public static class FolderPicker
{
    /// <returns>使用者取消時為 null。</returns>
    public static async Task<string?> PickAsync(TopLevel owner)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "選擇 YAML 資料夾", AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }
}
