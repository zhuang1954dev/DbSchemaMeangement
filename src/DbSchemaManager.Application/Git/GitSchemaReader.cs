using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Git;

/// <summary>讀出 YAML 資料夾在某個 git 版本時的 schema。</summary>
public sealed class GitSchemaReader(IGitService git, ISchemaFolderStore store)
{
    /// <returns>該版本的資料夾沒有 database.yaml 時為 null。</returns>
    public DatabaseSchema? Read(string folder, string commitHash)
    {
        var temp = Path.Combine(Path.GetTempPath(), "dbschema-version-" + Guid.NewGuid().ToString("N"));
        try
        {
            git.ExportVersion(folder, commitHash, temp);
            return store.Read(temp);
        }
        finally
        {
            if (Directory.Exists(temp))
            {
                Directory.Delete(temp, recursive: true);
            }
        }
    }
}
