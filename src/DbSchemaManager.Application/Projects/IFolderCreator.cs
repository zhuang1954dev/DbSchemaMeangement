namespace DbSchemaManager.Application.Projects;

public interface IFolderCreator
{
    /// <summary>資料夾不存在時建立，包含缺少的上層資料夾。</summary>
    void EnsureExists(string path);
}
