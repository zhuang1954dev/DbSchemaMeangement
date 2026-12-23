using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Schemas;

/// <summary>schema 與 YAML 資料夾之間的讀寫。</summary>
public interface ISchemaFolderStore
{
    /// <summary>
    /// 把 schema 寫入資料夾：每個物件一個 YAML 檔；schema 已沒有的物件，對應的 YAML 檔會被移除。
    /// 資料夾不存在時建立。
    /// </summary>
    /// <exception cref="InvalidOperationException">有名稱只差大小寫的物件；不寫入任何檔案。</exception>
    void Write(string folder, DatabaseSchema schema);

    /// <summary>讀取資料夾裡的 schema；資料夾沒有 database.yaml（例如空資料夾）時回傳 null。</summary>
    DatabaseSchema? Read(string folder);

    /// <summary>物件的 YAML 檔相對於資料夾的路徑，例如 <c>tables/dbo.Customer.yaml</c>。</summary>
    string RelativePath(SchemaObjectKind kind, string name);
}
