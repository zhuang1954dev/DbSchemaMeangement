using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Schemas;
using DbSchemaManager.Domain;
using DbSchemaManager.Domain.Schema;

namespace DbSchemaManager.Application.Compare;

/// <summary>把比對來源讀成 schema；資料庫的密碼在讀取成功後記在記憶體中。</summary>
public sealed class SchemaSourceLoader(
    IEnumerable<ISchemaReader> readers,
    ISchemaFolderStore folders,
    PasswordCache passwords)
{
    private readonly Dictionary<DatabaseKind, ISchemaReader> _readers = readers.ToDictionary(r => r.Kind);

    public bool CanRead(DatabaseKind kind) => _readers.ContainsKey(kind);

    /// <summary>資料庫尚未輸入過密碼。</summary>
    public bool NeedsPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => !passwords.TryGet(d.Connection.Id, out _),
        _ => false,
    };

    /// <summary>已輸入過密碼；供畫面顯示「已輸入」。</summary>
    public bool HasPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => passwords.TryGet(d.Connection.Id, out _),
        _ => false,
    };

    /// <summary>上次讀取失敗時使用的密碼；沒有時為空字串。</summary>
    public string LastFailedPassword(SchemaSource source) => source switch
    {
        DatabaseSource d => passwords.LastFailed(d.Connection.Id),
        _ => "",
    };

    /// <summary>清除已記住的密碼，下次讀取時要重新輸入。</summary>
    public void ForgetPassword(SchemaSource source)
    {
        if (source is DatabaseSource d)
        {
            passwords.Remove(d.Connection.Id);
        }
    }

    /// <param name="password">null 時使用已記住的密碼。</param>
    /// <returns>YAML 資料夾沒有 schema（沒有 database.yaml）時為 null。</returns>
    /// <exception cref="NotSupportedException">尚未支援讀取這種資料庫。</exception>
    /// <exception cref="PasswordRequiredException"/>
    public async Task<DatabaseSchema?> LoadAsync(
        SchemaSource source, string? password, CancellationToken cancellationToken = default)
    {
        switch (source)
        {
            case DatabaseSource d:
                return await LoadDatabaseAsync(d, password, cancellationToken);
            case FolderSource f:
                return await Task.Run(() => folders.Read(f.Path), cancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(source));
        }
    }

    private async Task<DatabaseSchema> LoadDatabaseAsync(
        DatabaseSource source, string? password, CancellationToken cancellationToken)
    {
        var connection = source.Connection;
        if (!_readers.TryGetValue(connection.Kind, out var reader))
        {
            throw new NotSupportedException("尚未支援讀取這種資料庫的 schema");
        }

        if (password is null && !passwords.TryGet(connection.Id, out password))
        {
            throw new PasswordRequiredException();
        }

        try
        {
            var schema = await reader.ReadAsync(connection, password, cancellationToken);
            passwords.Set(connection.Id, password);
            return schema;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            passwords.Fail(connection.Id, password);
            throw;
        }
    }
}
