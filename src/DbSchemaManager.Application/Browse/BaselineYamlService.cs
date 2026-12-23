using DbSchemaManager.Application.Compare;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Application.Settings;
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
    /// <exception cref="InvalidOperationException">資料夾已經有 schema。</exception>
    /// <exception cref="NotSupportedException">尚未支援讀取這種資料庫。</exception>
    /// <exception cref="PasswordRequiredException"/>
    public async Task<DatabaseSchema> CreateAsync(
        string folder, ConnectionSettings connection, string? password, CancellationToken cancellationToken = default)
    {
        if (await Task.Run(() => folders.Read(folder), cancellationToken) is not null)
        {
            throw new InvalidOperationException("YAML 資料夾已經有 schema，不能建立基準版 YAML");
        }

        var schema = (await loader.LoadAsync(new DatabaseSource(connection), password, cancellationToken))!;
        await Task.Run(() => folders.Write(folder, schema), cancellationToken);
        return schema;
    }
}
