using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Domain.Compare;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Browse;

/// <summary>專案 YAML 資料夾還沒有 schema 時，讀取資料庫的結構存成基準版 YAML。</summary>
public sealed class BaselineYamlService(SchemaSourceLoader loader, ISchemaFolderStore folders)
{
    public bool NeedsPassword(ConnectionSettings connection) => loader.NeedsPassword(new DatabaseSource(connection));

    public bool HasPassword(ConnectionSettings connection) => loader.HasPassword(new DatabaseSource(connection));

    public string LastFailedPassword(ConnectionSettings connection) =>
        loader.LastFailedPassword(new DatabaseSource(connection));

    public void ForgetPassword(ConnectionSettings connection) => loader.ForgetPassword(new DatabaseSource(connection));

    /// <param name="password">null 時使用已記住的密碼。</param>
    /// <param name="choose">資料庫有名稱只差大小寫的物件時，選擇要保留的物件；回傳 null 表示取消。</param>
    /// <returns>寫入的 schema；取消時為 null，不寫入任何檔案。</returns>
    /// <exception cref="InvalidOperationException">資料夾已經有 schema。</exception>
    /// <exception cref="NotSupportedException">尚未支援讀取這種資料庫。</exception>
    /// <exception cref="PasswordRequiredException"/>
    public async Task<DatabaseSchema?> CreateAsync(
        string folder, ConnectionSettings connection, string? password,
        Func<DatabaseSchema, IReadOnlyList<CaseConflict>, Task<IReadOnlyList<SchemaObjectKey>?>> choose,
        CancellationToken cancellationToken = default)
    {
        if (await Task.Run(() => folders.Read(folder), cancellationToken) is not null)
        {
            throw new InvalidOperationException("YAML 資料夾已經有 schema，不能建立基準版 YAML");
        }

        var schema = (await loader.LoadAsync(new DatabaseSource(connection), password, cancellationToken))!;
        if (CaseConflicts.Find(schema) is { Count: > 0 } conflicts)
        {
            if (await choose(schema, conflicts) is not { } kept)
            {
                return null;
            }

            schema = CaseConflicts.Keep(schema, kept);
        }

        await Task.Run(() => folders.Write(folder, schema), cancellationToken);
        return schema;
    }
}
